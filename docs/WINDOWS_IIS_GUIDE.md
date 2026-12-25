# Windows Server and IIS: installation, upgrade and rollback

**Status: written from the documentation of IIS and ASP.NET Core and from the settings this application reads. No step of this guide has been carried out: the project has no Windows Server or IIS, so nothing here is certified.** What was exercised is the same release folder under `dotnet Quality.Api.dll` on Linux with SQL Server 2022. The first use of this guide must be a supervised rehearsal on an isolated Windows server with copies of the databases. Correct the guide there before anybody relies on it.

Plant installation, parallel running and live capture stay on hold. This guide does not authorise them.

Names used below. Replace them with your own: site and application pool `QualityRegister`, release folders under `D:\QualityRegister\releases`, host name `quality.example.local`. Run the commands in an elevated PowerShell window.

## 1. What the server needs

1. Windows Server with the **Web Server (IIS)** role. No ASP.NET 3.5 or 4.x feature is needed.
2. **WebDAV Publishing** must not be installed. It answers `PUT` and `DELETE` requests itself, and the application uses them. If another site needs it, switch it off for this site.
3. The **ASP.NET Core Hosting Bundle 10.0** (the current 10.0 update), installed after IIS. It brings the runtime and the IIS module `AspNetCoreModuleV2`. Then restart IIS:

        net stop was /y
        net start w3svc

4. A certificate the PCs and tablets trust, for the host name they will use. The register's offline storage works only over HTTPS.
5. The server clock synchronised with the plant's time source. Bookings from a tablet whose clock differs from the server are refused.

Check: `dotnet --list-runtimes` shows `Microsoft.AspNetCore.App 10.0.x`, and *Modules* in IIS Manager shows `AspNetCoreModuleV2`.

## 2. The release folder

1. Compare the SHA-256 of the archive with the digest you received separately: `Get-FileHash .\QualityRejection_R129.zip`.
2. Extract it into a new, empty folder, `D:\QualityRegister\releases\R129`. Never extract over an older release.
3. Check every file against the list inside it. The commands print nothing when all agree and nothing else is in the folder. The second one names a file that is not on the list; do not install a folder with one:

        cd D:\QualityRegister\releases\R129
        Get-Content SHA256SUMS.txt | ForEach-Object { $h, $f = $_ -split '  ', 2; if ((Get-FileHash $f).Hash -ne $h) { "DIFFERENT $f" } }
        $listed = Get-Content SHA256SUMS.txt | ForEach-Object { ($_ -split '  ', 2)[1] }
        Get-ChildItem -Recurse -File | ForEach-Object { './' + $_.FullName.Substring($PWD.Path.Length + 1).Replace('\', '/') } | Where-Object { $_ -ne './SHA256SUMS.txt' -and $_ -notin $listed } | ForEach-Object { "EXTRA $_" }

4. The web site is the `api` folder inside it. `db`, `docs` and `INSTALL.md` stay outside the site.

## 3. The database

Follow [DATABASE_RUNBOOK.md](DATABASE_RUNBOOK.md) and the script order in `INSTALL.md`. A database administrator runs the scripts under his own login. The application never runs them and its login cannot.

The application's login is one of these. Give it only what script 15 grants, in each of the three databases:

* a domain account that is also the application pool's identity (preferred: no password in the connection strings, `Trusted_Connection=True`);
* a SQL Server login (`User Id=...;Password=...`). Its password is then one of the secrets of section 5.

## 4. The application pool and the site

1. *Application Pools*, *Add*. Name `QualityRegister`, .NET CLR version **No Managed Code**, pipeline *Integrated*. "No Managed Code" is right: the application brings its own runtime, and the pool must not load the old .NET Framework.
2. *Advanced Settings* of the pool:

    | Setting | Value | Why |
    |---|---|---|
    | Enable 32-Bit Applications | False | the package is 64-bit |
    | Identity | the domain account of section 3, or `ApplicationPoolIdentity` with a SQL login | one stable identity, used for nothing else |
    | **Load User Profile** | **True** | without it the Data Protection keys (section 7) are kept in memory only |
    | Maximum Worker Processes | 1 | sign-in limits and the allocation file have one writer |
    | Disable Overlapped Recycle | True | two processes never run side by side during a recycle |
    | Start Mode | AlwaysRunning | the first person of the shift does not wait |
    | Idle Time-out | 0 | the application is not stopped at night |

3. *Sites*, *Add Website*. Name `QualityRegister`, the pool above, physical path `D:\QualityRegister\releases\R129\api`, binding **https**, port 443, your host name and certificate. Remove a plain `http` binding, or keep it only to redirect.
4. The `web.config` in the package starts the application inside IIS (`hostingModel="inprocess"`). Do not edit it: an upgrade replaces it.
5. IIS refuses request bodies above 30,000,000 bytes by itself. Comparing a very large DPR workbook may need the application's own limit of 42,000,000:

        & $env:windir\system32\inetsrv\appcmd.exe set config "QualityRegister" -section:system.webServer/security/requestFiltering /requestLimits.maxAllowedContentLength:42000000 /commit:apphost

## 5. Settings and secrets

Settings are environment variables of the **application pool**. They stay when the files are replaced. Never write a secret into `web.config`, `appsettings.json` or any file of the release folder.

IIS Manager: *Configuration Editor*, section `system.applicationHost/applicationPools`, the pool, `environmentVariables`. A colon in a setting's name is written as two underscores.

| Variable | Value |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__Master`, `ConnectionStrings__PreEntries`, `ConnectionStrings__FinalEntries` | the master database, the same text three times |
| `ConnectionStrings__GdcEntries`, `ConnectionStrings__CncEntries` | the two entry databases |
| `Jwt__Key` | a random text of at least 32 bytes, made on this server and used nowhere else |
| `Bootstrap__AdminEmployeeCode`, `Bootstrap__AdminUsername`, `Bootstrap__AdminPassword` | for the very first start only. Remove all three afterwards and recycle the pool |
| `Register__...` | leave unset. The package has the register off, two approval levels and no synthetic data |

IIS keeps these values in `C:\Windows\System32\inetsrv\config\applicationHost.config`, in plain text and readable by administrators only. Treat that file, its history folder and its backups as secret. Do not send it to anybody. A key may be made with:

    $b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)

Changing `Jwt__Key` signs everybody out. Entries waiting on the tablets stay there and are sent after the next sign-in.

## 6. Folder rights

The application reads its folder and writes nothing into it. In the commands, `IIS AppPool\QualityRegister` is the pool's own identity. With a domain account, use that account.

    icacls D:\QualityRegister\releases /inheritance:r /grant "Administrators:(OI)(CI)F" "SYSTEM:(OI)(CI)F" "IIS AppPool\QualityRegister:(OI)(CI)RX"

* No write or modify right for the pool on the release folder. No right at all for ordinary users.
* The diagnostic log of the IIS module is off. To find out why the application does not start, make a folder outside the release, for example `D:\QualityRegister\logs`, give the pool *Modify* on it, and set `stdoutLogEnabled` and `stdoutLogFile` for the time of the search only. Switch it off again: the file grows without limit.
* A private folder for the daily allocation file is needed only if publishing is authorised. See "R116 allocation storage" in `INSTALL.md`.

## 7. Data Protection keys folder

The preview of a daily allocation is signed with ASP.NET Core Data Protection keys. The application has **no setting for the folder**. With *Load User Profile* on, Windows keeps the keys in the profile of the pool's identity:

    C:\Users\<pool identity>\AppData\Local\ASP.NET\DataProtection-Keys

They are encrypted for that identity (DPAPI).

1. Start the application once. Look for one or more `key-....xml` files in that folder.
2. Recycle the pool. The same file must still be there and no new one is made. A new key at every start means that the profile is not loaded: go back to section 4.
3. Only the pool's identity, SYSTEM and administrators may read the folder.
4. Back the folder up together with the account's profile. Copied files alone cannot be opened by another account.
5. Never delete a key to "clean up". Never copy keys into a release or a review package.

If the keys are lost, nothing that was booked is lost. An allocation preview that is open has to be made again. The same applies after an upgrade or a rollback: a release in another folder does not accept a preview made by the one before.

## 8. First start and checks

1. Start the pool and the site.
2. `https://quality.example.local/api/health` answers 200.
3. `https://quality.example.local/api/health/ready` answers 200 with every component `ok` and `"register": "off"`. A 503 names the script to run.
4. `/dashboard/` shows the sign-in page. Sign in as the first administrator, create the real accounts, remove the `Bootstrap__` variables, recycle, sign in again.
5. `/register/` answers, and the tablet version in `/register/sw.js` is the one in the review document of the release.

| What you see | Usual cause |
|---|---|
| 500.19 | `AspNetCoreModuleV2` is missing: install the Hosting Bundle after IIS |
| 500.30 or 500.31 | the application stopped at start, or the runtime is missing. Read *Windows Logs, Application* |
| 502.5 | `dotnet` was not found: restart IIS after installing the bundle |
| 403.14 or a file list | the site points at the release folder and not at its `api` folder |
| 405 on saving a user or a machine | WebDAV answers instead of the application (section 1) |
| 404.13 on a large workbook | the IIS request limit (section 4) |
| 503 from `/api/health/ready` | read the answer: it names the database or the script |

## 9. Upgrade: R128 to R129, or R127 to R129

R129 changes no table and no script. The databases of R127 and R128 are used as they are. From R127: the shipped `appsettings.json` no longer logs every database command. Read the section "R129 upgrade" in `INSTALL.md` for what changes in the figures and what has to be published again.

1. Announce the stop. On each tablet, wait until no entry is waiting to be sent, or note which tablet still holds entries. They stay on the tablet.
2. Back up the three databases (runbook, section 5). Note the present physical path of the site: it is the way back.
3. Extract and check the new release in its own folder (section 2). Set the folder rights (section 6).
4. Stop the application pool and wait until its worker process has ended.
5. Point the site at the new folder:

        & $env:windir\system32\inetsrv\appcmd.exe set vdir "QualityRegister/" /physicalPath:"D:\QualityRegister\releases\R129\api"

6. Start the pool. Do the checks of section 8. The settings of section 5 are kept.
7. Open the register on each tablet once while it is connected. The page takes over the new version by itself. Never clear the browser's data: entries waiting to be sent are kept there.
8. Keep the old release folder until the new one has been accepted.

If you must replace files inside one folder instead: put a file named `app_offline.htm` into the site's folder first. IIS then stops the application and frees its files. Empty the folder completely before copying the new files, so that no file of the old release is left. Remove `app_offline.htm` last. A copy that stopped half way is repaired by emptying the folder and copying again, never by copying over it.

## 10. Rollback to R127 or R126

1. Stop the pool.
2. Point the site at the old release's `api` folder, as in step 5 above.
3. Start the pool and do the checks of section 8 again.
4. Open the register on each tablet once while it is connected and check that the version is the old one.

The databases stay as they are: **do not restore a backup to go back one release.** Entries made with R129 stay valid and are read by R128 and R127. Restoring would lose them. The shared entry databases are never restored whole (runbook, section 4a).

R126 does not know the stage-wise basis of the DPR. After going back to R126, publish again each register month that R127, R128 or R129 published.

If the server was switched off or stopped in the middle of an upgrade: nothing is half changed in the databases, because R129 runs no script. Look at the site's physical path, choose one of the two folders, check it against its `SHA256SUMS.txt` and go on from step 4 of the upgrade or step 1 of the rollback.

## 11. What the rehearsal on Windows must show

Not one of these has been shown yet:

* installation, start and restart under IIS, under the chosen identity and folder rights;
* the Data Protection key surviving a recycle and a restart of the server, its backup, and its recovery under the same identity;
* the register on a real tablet over HTTPS with the plant's certificate, offline and online again;
* the upgrade and both rollbacks with the site's folder switched, with entries waiting on a tablet;
* backup and restore of the databases with the plant's own tools.
