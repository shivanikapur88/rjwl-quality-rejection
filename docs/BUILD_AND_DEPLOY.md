# Build, configure and deploy

## 1. Toolchain

| Item | Version used for the evidence in this repository |
|---|---|
| .NET SDK | 10.0.404 (`global.json`: 10.0.100 or a later 10.0 feature band) |
| Target frameworks | `net10.0` (Core, Data, Api, Mobile.Core, tests), `net10.0-android` (Mobile) |
| MAUI workload | `maui-android` 10.0.110 manifest, `Microsoft.Maui.Controls` 10.0.130 |
| Android | SDK platform 36, build-tools 36.0.0, JDK 21; minimum device Android 7.0 (API 24) |
| Packages | EF Core SqlServer 10.0.15, JwtBearer 10.0.15, Swashbuckle 10.3.1, xUnit v3 4.0.3 (central versions in `src/Directory.Packages.props`) |
| SQL Server | tests run on SQL Server 2022 (16.0.4325, CU28) |

Windows: Visual Studio 2026 (or 2022 17.14+) with *ASP.NET and web development* and *.NET Multi-platform App UI development*, or the .NET 10 SDK plus `dotnet workload install maui-android`. Run builds and tests only where IT has approved them: earlier test runs on the developer PC were blocked by Windows Application Control, which must not be bypassed.

## 2. Build and test

```bash
dotnet build src/QualityRejection.sln
```
The Android project needs the workload; without it, build the other projects individually.
```bash
dotnet test --project src/Quality.Tests.Unit
```
Integration tests need a SQL Server where the test login may create and drop databases. They create `QRIT_<timestamp>_*` databases and drop them afterwards. Never point them at production.
```bash
export QR_TEST_SQL="Server=localhost,14333;User Id=sa;Password=<pwd>;TrustServerCertificate=True"
dotnet test --project src/Quality.Tests.Integration
```
PowerShell: `$env:QR_TEST_SQL="…"`. Optional: `QR_TEST_RCSI=OFF` (default ON), `QR_TEST_KEEP=1` (keep the databases).

A throw-away SQL Server for testing (Docker):
```bash
docker run -d --name qr-sql -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD='<strong pwd>' -p 14333:1433 mcr.microsoft.com/mssql/server:2022-latest
```

Reference data check (Python 3 + `openpyxl`):
```bash
python3 -I tools/import_excel.py --check
```

## 3. API configuration

No secrets are in source. The API refuses to start without these settings (user-secrets in development, environment variables with `__` in production, e.g. `ConnectionStrings__Master`):

| Setting | Value |
|---|---|
| `ConnectionStrings:Master` | QualityMasterDB |
| `ConnectionStrings:GdcEntries` / `CncEntries` | GDC_AndonDB / MachineShopDB |
| `ConnectionStrings:PreEntries` / `FinalEntries` | **same as Master** (PRE/FINAL entries live there) |

| `Jwt:Key` | random, at least 32 bytes. Changing it signs everybody out. |
| `Jwt:Issuer` / `Audience` / `ExpiryMinutes` | defaults in `appsettings.json` (480 min) |
| `Bootstrap:AdminEmployeeCode` / `AdminUsername` / `AdminPassword` / `AdminDisplayName` | only for the very first start (empty Users table); password at least 12 characters; **remove after the first start** |
| `LoginThrottle:RequestsPerMinutePerClient` | optional, default 300 |
| `ReverseProxy:KnownProxies` | optional, list of proxy IP addresses; set it when behind IIS ARR / nginx / a load balancer so login throttling sees the real client address |
| `Swagger:Enabled` | optional, default off outside Development |
| `Plant:TimeZoneId` | optional, default `Asia/Kolkata`; time zone of the shift times in `qa.ShiftDefinitions` |
| `Corrections:MaxAgeDays` | optional, default 30; inspectors cannot request corrections of older production days |
| `Health:RequestsPerMinutePerClient` | optional, default 60; limit of `/api/health/ready` per address |
| `Register:Enabled` | optional, default **false** (B7, Astra H7). The shop-floor register (`/register/`, `/api/register/*`) refuses every operation until this is `true`; the rest of the API is unaffected |
| `Register:Participants` | optional; employee codes (comma, semicolon or space separated) of the people of a supervised trial. When set, only they may use the register. On a server with `Register:SyntheticData` off and no `Register:Cutover`, the register refuses everyone until this list is set |
| `Register:SyntheticData` | optional, default false; `true` only on a test server with synthetic data (screens show "Synthetic data – not plant figures") |
| `Register:Cutover` | optional; the date from which the register's approved entries count as plant figures in reports. A reporting rule only: it does not decide who may record (`docs/register/README.md` in the source repository, *Migration*) |
| `Register:ApprovalLevels` | Set explicitly to **2** for confirmed rules. The packaged configuration ships with 2 and the register off. The missing-key fallback of 1 is for legacy regression only. Keep the register disabled pending approval. See the installation guide of this release (`INSTALL.md`). |

Connection strings: add `Connect Timeout=5` so that, while a database is down, requests fail after about 5 seconds instead of the default 15 per attempt (a report touches several databases). After a database restart the API recovers by itself; readiness clears the connection pools when a database could not be reached (measured: "ok" again within about 10 seconds of the databases being online).

Connection pool: a PRE/FINAL save holds one master connection and opens a second one from the same pool for the entry insert. With many simultaneous saves the default pool (100) can run out; add `Max Pool Size=200` to the Master/PRE/FINAL connection strings if more than about 50 inspectors save at once. Admin deletes of a machine or phenomenon that is being used by saves at that moment give up after 3 seconds with "in use … try again" instead of waiting.

Template (no secrets): `src/Quality.Api/appsettings.json`. Development example:
```bash
dotnet user-secrets set "ConnectionStrings:Master" "Server=<I>;Database=QualityMasterDB;Trusted_Connection=True;TrustServerCertificate=True" --project src/Quality.Api
```
Set the other connection strings, `Jwt:Key` and the `Bootstrap:*` values the same way.

## 4. Deploy the API

1. Database: [DATABASE_RUNBOOK.md](DATABASE_RUNBOOK.md) (fresh install or upgrade), with backups first.
2. Publish:
```bash
dotnet publish src/Quality.Api -c Release -o out/api
```
To hand over a complete release (the API, the plant's database scripts, the guides and their checksums), build it from a commit and check it:
```bash
python3 tools/register/verify.py package ../release-folder
```
```bash
python3 tools/register/verify.py release ../release-folder
```
Host behind HTTPS (IIS with the ASP.NET Core Hosting Bundle **10.0**, or Kestrel as a Windows service). [WINDOWS_IIS_GUIDE.md](WINDOWS_IIS_GUIDE.md) has the steps for IIS: site, application pool, secrets, folder rights, keys, replacing files and going back. It has not been carried out on Windows yet. Set `ASPNETCORE_ENVIRONMENT=Production`. `Directory.Build.props` sets `UseAppHost=false`, so there is no `.exe`; IIS and `dotnet Quality.Api.dll` work, or remove that line.
3. Check: `GET /api/health` → 200; `GET /api/health/ready` → 200 with every component `ok` (`register` reads `off` while `Register:Enabled` is not set; when it is set, `ok` only if the API login holds the register's grants); `https://<server>/dashboard/` shows the sign-in page.
4. Sign in as the bootstrap administrator in the app, create the real users, then remove the `Bootstrap:*` settings and restart.
5. **Run one instance.** The login throttle counters are in memory per instance. With several instances behind a load balancer the limits apply per instance; move them to a shared store first if that matters.

**Rollback (Astra review):** **never restore GDC_AndonDB or MachineShopDB as whole databases.** Other systems keep writing to them after your backup, and a whole-database restore would erase their work. Instead:
1. Stop the new API.
2. Redeploy the previous build on the upgraded schema. The schema changes are additive.
   * **The `qa.TR_Users_KeepActiveAdministrator` trigger (Astra second recheck):** Decide by the **target build's data model**: if its `src/Quality.Data/Contexts.cs` declares `HasTrigger("TR_Users_KeepActiveAdministrator")`, keep the trigger. If it does not (the application as originally supplied, and repository build `58247be`), drop it first. The target's user saves fail while the trigger exists. See [DATABASE_RUNBOOK.md §4](DATABASE_RUNBOOK.md).
   * In the rollback rehearsal, include **a user save** (for example, change a user's display name) on the target build.
3. Only if this application's data itself must be rewound, follow the table-level procedure in DATABASE_RUNBOOK §4a:
   * QualityMasterDB belongs to this application only and may be restored whole;
   * in the shared databases only `qa.QualityRejectionEntries` is put back, with their owners.

**Before the pilot, rehearse it on copies.** The database owners should show that a record written by each of the other applications after the backup survives the rollback.

## 4a. Dashboard desktop app (Windows, supervisors and administrators)

The dashboard is an installable web app (PWA): `wwwroot/dashboard/manifest.webmanifest`, `sw.js` and `icons/`. Nothing is built or packaged separately: deploying the API deploys the desktop app, and every installed copy picks up the new version from the server.

* **HTTPS is required.** Edge and Chrome install a web app only from a secure origin. Use a certificate the PCs trust (the company CA is fine). Plain `http://` works only on the server itself (`localhost`).
* **Installing per user:** see [USER_GUIDE.md](USER_GUIDE.md) (Supervisor → Desktop app).
* **Installing for many PCs (IT):** use the Edge or Chrome policy `WebAppInstallForceList`, for example through Group Policy or Intune:
  ```json
  [{"url": "https://<server>/dashboard/", "default_launch_container": "window", "create_desktop_shortcut": true}]
  ```
  The browser installs the app for the targeted users at their next sign-in and keeps it until the policy is removed.
* **Icons:** `icons/icon.svg` is placeholder artwork (a bar chart with a tick). Replace it and the PNGs (192, 512, maskable 512, 180 apple-touch, 32 favicon) with RJWL's artwork, keeping the file names.
* **Cache version:** after changing the dashboard files, raise `VERSION` in `sw.js` so installed copies drop their old saved files at once. The offline helper fetches from the network first anyway, so the old files are used only when the server cannot be reached.
* **Data on the PC:** the offline helper saves only the dashboard's own files (pages, styles, scripts, icons). It never saves `/api` responses, so no rejection data stays on the PC. The sign-in token is in the window's session storage and is gone when the window closes.

## 5. Android app

### Debug APK (testing)
```bash
dotnet build src/Quality.Mobile -f net10.0-android -c Debug
```
Output: `src/Quality.Mobile/bin/Debug/net10.0-android/com.yourcompany.qualityrejection-Signed.apk`, signed with the **debug** key. For testing only: it cannot be upgraded by a release-signed build, and it accepts the development certificate for `10.0.2.2`/`localhost`.

### Signed release APK
1. Decide the package id (`docs/BUSINESS_DECISIONS.md` in the source repository, #3) and set `ApplicationId` in `src/Quality.Mobile/Quality.Mobile.csproj`. Bump `ApplicationVersion` for every release.
2. Create a keystore once and **back it up**. Losing it means installed apps can never be updated.
```bash
keytool -genkey -v -keystore qualityrejection.keystore -alias qr -keyalg RSA -keysize 2048 -validity 10000
```
3. Set `QR_KEYSTORE_PATH`, `QR_KEY_ALIAS`, `QR_STORE_PASS` and `QR_KEY_PASS` as environment variables (never commit them), then publish:
```bash
dotnet publish src/Quality.Mobile -f net10.0-android -c Release
```
The signed APK is under `bin/Release/net10.0-android/`.
4. Replace the placeholder icon SVGs in `src/Quality.Mobile/Resources/AppIcon/` first.

### Server address and certificates
The app has no built-in server address. On first launch: **Server settings** → `https://<host>:<port>` → **Test connection**. `http://` is refused. Release builds validate certificates normally; Android does not trust user-installed CAs. Use a public-CA certificate, an internal CA with an Android network-security configuration (a small code change), or MDM-installed CAs. Never disable certificate checks.

### Emulator and phone (development)
Emulator: API address `https://10.0.2.2:<port>`. Phone over USB: `adb reverse tcp:<port> tcp:<port>`, then `https://localhost:<port>`.

## 6. iOS app (iPhone and iPad)

The app is .NET MAUI, so the same screens and logic run on iOS. **Apple allows iOS apps to be built and signed only on a Mac with Xcode**, so the iOS build has **not** been compiled or run in this project's environment (Linux). What is in the repository: the iOS target (added automatically on macOS), `Platforms/iOS` (start-up, `Info.plist` with the camera reason and no plain-HTTP exceptions, Keychain entitlement for the sign-in token), a launch screen, and signing settings read from environment variables. Unit tests check those iOS settings statically.

### What RJWL needs
* A **Mac** with the current Xcode required by .NET 10 MAUI (`dotnet workload install maui-ios` tells you if Xcode is too old), the .NET 10 SDK, and the `maui-ios` workload. Visual Studio on Windows can also build iOS when paired with that Mac (set `QR_ENABLE_IOS=true`).
* An **Apple Developer account** in RJWL's name, an **App ID** equal to the app's `ApplicationId` (decide the final id first: decision #10), and a way to put the app on company devices: **TestFlight** (simple, test builds expire after 90 days), **Apple Business Manager custom app** (private App Store distribution), or the **Apple Developer Enterprise Program** (in-house distribution; Apple restricts eligibility). See `docs/BUSINESS_DECISIONS.md` in the source repository, #20.
* iPhones or iPads with **iOS 15 or later**.

### Build on the Mac
```bash
dotnet workload install maui-ios
```
```bash
dotnet build src/Quality.Mobile -f net10.0-ios -c Debug
```
Run on the simulator from Visual Studio Code (C# Dev Kit + .NET MAUI extension) or with `dotnet build -t:Run -f net10.0-ios`. The simulator reaches an API running on the same Mac as `https://localhost:<port>` (debug builds accept the development certificate for localhost only).

Release, signed (values come from the Apple Developer account; never commit them):
```bash
QR_IOS_CODESIGN_KEY="Apple Distribution: <team>" QR_IOS_PROVISION="<profile name>" dotnet publish src/Quality.Mobile -f net10.0-ios -c Release
```
The `.ipa` is uploaded to App Store Connect (Transporter app) for TestFlight or Business Manager distribution.

**Privacy manifest:** `Platforms/iOS/PrivacyInfo.xcprivacy` is bundled with the app. App Store Connect, including TestFlight and custom apps, requires it. It declares no tracking and no collected data, and the "required reason" APIs: user defaults (settings), file timestamps, system boot time and disk space (the last three are used by .NET). Update it if the app starts using other such APIs.

### First-device checklist (iOS)
1. The app starts and shows **Server settings**; enter `https://<server>:<port>` and **Test connection**. The server's certificate must be trusted by iOS (public CA, or an internal CA installed and **enabled for full trust** by MDM).
2. Sign in as an inspector; close and reopen the app: still signed in (Keychain).
3. Record an entry; double-tap Save → one entry; airplane mode → Save → message; reconnect → Save → "already saved".
4. **Scan machine**: iOS asks for the camera with the reason text; scanning a printed label opens the entry form for that machine; Back does not reopen it at once.
5. Rotate the device; iPad split view; dark mode.
6. Sign out; sign in as a supervisor: shift summary and corrections.
7. Repeat steps 3-4 on the oldest supported device.
