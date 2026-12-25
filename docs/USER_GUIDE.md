# User guide

The app works the same on Android phones and, once RJWL builds it on a Mac, on iPhones and iPads (iOS 15 or later). On iOS the first QR scan asks for camera access: tap **Allow**. If you tapped "Don't Allow", turn it on in **Settings → Quality Rejection → Camera**.

## Everyone

* **Sign in** with your username **or** employee code and your password. After several wrong passwords, sign-in for that name pauses for a few minutes ("Too many attempts. Wait a minute and try again."); wait, or ask an administrator to reset your password.
* **First start on a device:** tap **Server settings**, enter the address your IT team gives you (it starts with `https://`), tap **Test connection**.
* **Session expired:** you are taken back to sign-in. Sign in again. If an administrator reset your password, changed your role or deactivated you, older sign-ins on every device end immediately.
* **Settings** shows the app version and lets you sign out.

## Quality inspector: recording a rejection

1. **Home** → tap your shop. You only see shops assigned to you.
2. **Stage** is skipped automatically when the shop has only one stage (true for all four shops today).
3. **Machine** → choose the machine (only active machines are listed).
4. **Rejection entry**, in two steps:
   * **Choose the phenomenon:** the list fills the screen; type in the search box to narrow it, then tap the phenomenon.
   * **Quantity and save:** the chosen phenomenon is shown at the top (tap **Change** to pick another), set the quantity (1-9,999; type it or use + / −), tap **+ Add remarks** if needed (up to 500 characters), then tap **Save entry** once. **Clear** asks before it empties the form.
   * If the list cannot be loaded, a red message with **Try again** appears.
5. **Confirmation** shows what the server saved: shop, stage, machine, phenomenon, quantity, remarks and server time. Tap **Record another** for the next one (or **Home**). Until you do, the app treats the save as not yet seen: if the app closes before the confirmation appears, entering the same details again asks whether it is the same rejection. A confirmation opened after another inspector signed in shows nothing of the entry; its owner gets a note on Home.

**If something goes wrong**

| You see | What it means | What to do |
|---|---|---|
| "…may not have been saved. Tap Save again - it will not create a duplicate." | The network failed and the app does not know if the server got it | Tap **Save entry** again (the form is still filled). It can never create two entries. |
| "Already saved earlier – no duplicate created" on the confirmation | Your earlier attempt did reach the server | Nothing; it is saved once. If you were recording a **new** rejection that happens to look the same, tap **Record another** and save it again. |
| "Your save at 10:05 was recorded as entry #123…" when you open a machine again | An earlier save on this machine got no answer, but the server confirms it was recorded | Nothing to re-send. The form is empty for a **new** rejection. |
| "Your save at 10:05 is not recorded (yet)…" | The server has no entry from that save | The form shows its details again. Tap **Save entry** to send it; it cannot create a duplicate. |
| "Your save at 10:05 has had no answer… the server cannot be asked right now" | No connection to check | The details are shown again with the same save id. Tap **Save entry** when the network is back (no duplicate). For a **different** rejection on this machine, tap **Start a new rejection**: the earlier save stays on the phone (Home lists it) and is finished later; it is never dropped. |
| "Not sent: the app could not store this entry safely on the phone" | The phone could not record the save before sending it (storage full) | Nothing was sent. Free some space or restart the app, then tap **Save entry** again. |

After an app update, an unanswered save from the previous version may ask: "Was it made on this server?" Answer **Yes** only if you are sure. If you answer **No or not sure**, a second question asks whether it was made on another server: **Yes, another server** keeps it for that server and it is not offered here again; **Cancel** (or closing the question) decides nothing, sends nothing, and you are asked again when you save. A rejection cannot be saved on that machine until one of the answers is given, so ask your supervisor if you do not know. If the server already has it, the app settles it without asking.

Unanswered saves stay with the server they were made on. The server address cannot be changed in Settings while this phone has saves that have not reached the current server. Finish them first (Home lists them), or ask an administrator. An administrator can still change the server; the saves are then kept for the old server and settled when it is selected again.

**From Save onwards, a rejection is never lost or stored twice.** Once you tap **Save entry**, the details are kept on the phone until the server has them, even if the network fails, the app is closed, or someone else signs in. Text typed but never saved is kept when it can be, but only a saved entry is guaranteed.
* **"Checking an earlier save on this machine…"**: the form is read-only for a moment while the app asks the server about an earlier save. Wait for the answer; typing is not possible until then.
* **"An entry kept for you on this machine is still on the phone"**: you typed a new entry while an earlier kept one was waiting to be shown. Your typing is never replaced; save or clear this entry and the kept one is shown again.
* **Discarding a kept entry:** if a kept entry's defect has been retired (it no longer appears in the list), the form shows it without a defect and a **Discard this kept entry** button. On Home, **Check or discard these** (under the note about saves kept on this phone) goes through each of your saves and kept entries. A save the server already has is marked recorded; a save it does not have, or a kept entry, can be discarded there. Use it when a machine has been taken out of use.
  * **"Not found yet"** means the server had no entry from that save when it was asked. A save whose answer was lost can still arrive later. If you discard it, the phone remembers it for 14 days: entering the same details again asks whether it is the same rejection. Answer **No** (the same wheel) and the app either finds it recorded or sends it under the earlier save's number, so it is never recorded twice. Answer **Different** for a genuinely new wheel.
  * **"Recorded with other details"**: the server has another entry under that save, so your details were not stored. Open the machine to send them as a new entry, or discard them.
  * **"Not found on this server"** (a save kept by an older version of the app): discard it, or keep it. If you keep it, the app asks whether it was made on **another server** (it is then no longer counted on this server) or you are **not sure** (it stays counted here).
  * A save you discarded is asked about again if you change the details on its form and then type the same details back: the form treats that as a possibly different wheel.
* **Machine setting:** following the plant's rule, machine-setting rejections count in CR (GDC shop), not in machining. The day summary and the web dashboard's shop table say how many were moved.
  * Leaving Home ends the check; nothing is changed by an answer given after that.
* **Signing out keeps saved entries.** A rejection you tapped **Save entry** on stays on the phone through sign-out until it reaches the server. Text you typed but never saved is cleared at sign-out.
* **If you change a refused entry and then type the same details again**, the app asks whether it is a different rejection, instead of assuming it is the same one. Answer honestly: equal details do not prove it is the same wheel.
* **After a timeout, the form keeps the same save id.** Typing the same details again (even after Clear) re-sends that save, never a duplicate. For a genuinely **new** wheel with the same details, tap **Start a new rejection** first.
* **"Already recorded as entry #N"** when you save: the same rejection is already on the server. Tap **No** if you were entering it again; then you can discard the form. Tap **Different: save it** only for a genuinely new rejection with the same details.
* **"Finishing the previous inspector's save…"**: the phone was handed over while a save was on its way. The previous inspector's details are hidden at once; you can enter rejections when that save ends (its result goes to its owner's Home).
* **Home notices:** a save that is answered after you handed the phone over is shown on **your** Home next time you sign in ("Entry #N … was saved", or why it was not). The next inspector never sees it.
* **"Could not check saved entries"** on Home: the phone could not read its saved entries. Nothing is sent on a machine with an unanswered save until it can. Restart the app; if this stays, call the administrator.
| "The selected rejection phenomenon is no longer active" | An administrator just deactivated it | The list reloads; choose again |
| "Machine no longer active" | An administrator just deactivated the machine | You are taken back to the refreshed machine list |
| Session expired while saving | Your sign-in ended during the save | Sign in again as the **same** user; the entry reopens with the same details. Tap **Save entry**; it cannot duplicate. |
| "An earlier attempt of this entry may already be saved with different details" | You changed the form after an uncertain save | Check **My entries**. Your new details are kept on the form with a new save id; tap **Save entry** to send them. |

**Closing the app:** anything you tapped **Save entry** for is kept on the phone and offered again when you open that machine (Home lists it). Text typed but never saved may be lost. A kept entry stays until it is sent, or until you clear it with **Clear**.

**My entries** lists your own entries, newest first. Pull down to refresh; tap **Load more** at the bottom for older ones. If a box says some shops' entries "could not be loaded right now", the list is **incomplete**; try again later.

**Fixing a mistake:** entries are never edited. Open **My entries**, tap the entry, then **Request correction**. Give a reason, and either choose **Remove this entry** or **Correct the details** (phenomenon, machine, quantity, remarks). Your supervisor approves or rejects it. Until then the entry stays as it is and shows "Correction requested". **My correction requests** on Home shows your requests; you can withdraw one while it is waiting. Entries from more than 30 production days ago cannot be corrected from the app.

**Scan machine QR** (Home): point the camera at the label on the machine and the entry form opens for it. Allow camera access the first time. If a label is damaged or not recognised, choose the machine from the list as before.

**Shift:** every entry belongs to a production day and shift (A 06:00–14:00, B 14:00–22:00, C 22:00–06:00). Night-shift entries after midnight count for the previous day. The confirmation screen and My entries show it.

## Supervisor

* **Entries** shows all entries of your assigned shops (all inspectors), newest first, with **Load more** and the same "incomplete" notice.
* Supervisors do not record entries and cannot change master data.
* **Correction requests:** approve (the entry is reversed, and the corrected entry is saved if one was proposed) or reject (give a reason; the inspector sees it). Tick "Also show decided requests" for history.
* **Shift summary:** rejected parts for today's production day and the current shift. Use ‹ › to change the day and the picker to change the shift. Shows totals by shop, top phenomena and top machines. Pull down to refresh: this also moves on to the new day or shift if the screen was left open on "today".
* **Web dashboard:** open `https://<server>/dashboard/` in a browser and sign in with your app username and password.
  * It shows trends by day and shift, top phenomena and machines, and totals per shop for any period up to 92 days, with a table view of the chart.
  * **Drill down:** click a day in the chart (or a day button in "Show as table"), a phenomenon in the Pareto, or a machine or shop row. Everything filters to it, and the entries behind it are listed at the bottom. Chips above the tiles show the active filters; click × to remove one. You can copy the address to share the same view.
  * **Comparison:** the tiles and the "vs prev." columns compare with the previous period of the same length (for example the 7 days before).
  * **Pareto:** phenomena from most to fewest rejected parts, with the cumulative share and a line where 80% of rejected parts is reached. These are the few causes worth attacking first.
  * **On a phone:** the same page works; tables show fewer columns and each entry is a small card. Turn the phone sideways for a wider chart.
  * **"⚠ 40% covered" next to a rate:** that machine's or shop's rate is based on only 40% of its rejected parts. The hover text says why: machine-shifts with no production count, or machine-shifts counted as 0 produced. Treat it with care.
  * **"⚠ 40/63 counts" next to a rate:** production counts arrived for only 40 of the 63 machine-shifts expected. A machine-shift is expected for every active machine, every shift and every completed day in the selection. Missing counts make the rate look higher or lower than it is.
  * **Rejection rate:** rejected ÷ produced parts. It appears only where production counts have been loaded. The note under it says:
    * how many rejected parts it is based on;
    * "no rejected parts" for a clean selection, which is a real 0.00%;
    * "Counts received for N of M machine-shifts". "(machine list partly uncertain)" means the history before an older bulk load is not known, so M may be too high.
* **Desktop app (Windows):** the dashboard can be installed as an app with its own window, Start-menu entry and taskbar icon.
  1. Open `https://<server>/dashboard/` in **Microsoft Edge** or **Google Chrome**.
  2. Click **Install app** in the dashboard header. If that button is not shown, use the browser menu instead: Edge **⋯ → Apps → Install this site as an app**; Chrome **⋮ → Cast, save and share → Install page as app**.
  3. Confirm **Install**. Pin it to the taskbar if you like. It opens with its own window from then on.
  * It is the same dashboard: same sign-in, same data, same updates (a new version from the server is used automatically).
  * It needs the server; it does not work offline. With no connection the window opens but shows the sign-in or a connection message with **Try again** (it also retries by itself when the network comes back).
  * The line under the filters says which production day and shift it is and when the numbers were loaded ("Numbers as of 14:05"). A window left open moves on to the new day and shift when you next show numbers, and reloads them when you come back to it after more than 5 minutes.
  * Sign-in lasts while the window is open. Closing the window signs you out, which is safer on a shared PC.
  * The app keeps only its own pages and pictures on the PC, never rejection data.
  * To remove it: Start menu → right-click **Quality Rejections** → Uninstall (or Edge `edge://apps`, Chrome `chrome://apps`).
  * The **Install app** button appears only over HTTPS (or on the server itself) and only in browsers that support installing. It is hidden once installed.

* **Analysis screens (pilot, workbook dataset):** the tabs under the dashboard header. See `docs/ANALYSIS_DATASETS.md` in the source repository for every formula.
  * **Overview → Casting loss breakdown:** warm-up + casting defects (GDC Stage) + machine setting = CR for the Overview's dates, with warm-up per day against 60 shots and as a share of that day's casting. Click a day for its breakdown and a link to its reconciliation. The live app's GDC row (with setting from the machining shops) is shown under it with **Open GDC**.
  * **Analysis → Model & Defect:** switch **Most rejects** / **Highest rejection rate**. The rate is shown with its numerator and denominator; "per machining piece (not a PT inspection rate)" means the PT-tested quantity is not recorded. Select a row or model to see that model's defects; the dates and stage stay. *Found at* is where the defect was found, not its cause.
  * **Analysis → Air Leakage:** choose the model and the casting period (cohort). The headline is *known failures per 100 wheels cast, tests through <date>*: failures from wheels cast in that period only. Failures found in the test period include wheels cast earlier (shown apart). Casting dates near the last test are **provisional**; later ones **await tests**. Test days show a run with no failures (✓), not run (–) and no record (?) differently. **Unknown machine** means no machine was recorded for the die that day; **attribution withheld** means the tracker's sheets disagree for that die.
  * **Analysis → Rework Workload** (operations by cause, date and model) and **Casting WIP & Late Detection** (stock movement and rejects found at PT and final). A view whose source is missing says which sheet would unlock it.
  * **Supervisor → Daily Reconciliation:** pick a production day (or tap a day in the month chart). Each measure shows register, calculated, **difference = calculated − register**, a status and its sources. Tap **View rows** to see the rows behind a figure; **Back to all measures** (or the browser's Back) returns to the same day. A **no-casting** day shows "No casting" and the plant's 0% in grey; its rejects still count in the month. The register is daily: a shift you pick applies only to the **Live app records** table below it.
  * **In the app:** Shift summary → **Plant register** → **Compare with plant register** shows the same comparison for the day and shift on screen; **Open daily reconciliation** opens this screen in the browser for that day and shift (sign in there once).
  * **Charts:** every column fits the card. Tap, focus or hover a column to read it, or use **‹ ›** under the chart to step through the days (and **Open** to open the stepped day). Dashed line: the 5% target.
  * **Statuses:** *Data missing* (a day without CR, MR or CRAM is never shown as 0%), *Not compared* (only the register gives the figure), *No test evidence* (a casting date with no recorded test for that model: no rate).
  * Inspectors cannot open these screens. A supervisor must be assigned to every shop the dataset covers.

## Administrator

* **Analysis data (Overview, bottom):** publish the month's analysis dataset as one JSON file (`docs/ANALYSIS_DATASETS.md` in the source repository). **Check file** lists rows per table and every problem; **Publish dataset** makes it visible only if the whole file is valid. If another administrator published meanwhile, or the period differs, you are asked to check again or confirm. Plant workbooks and row-level plant data stay out of the repository.

Home shows an **Administration** card with **Rejection phenomena**, **Machines** and **Users**.

**Rejection phenomena:** filter by shop, search, add, rename, activate/deactivate, delete.
* Names keep their exact spelling. A name that differs only in spaces or upper/lower case from an existing one in the same stage is refused.
* Codes (`GDC_SHOP-026` …) are assigned automatically.
* **Delete** works only for a phenomenon never used in an entry; otherwise **deactivate** it. Old entries keep the name they were saved with.

**Machines:** filter by shop, add (code unique within the shop), edit code and name, activate/deactivate, delete (only if never used). For a long list, IT can load it with `db/10_load_production_machines.sql`.

**Users:** add (employee code 2-30 characters, username 2-50, display name, role, shops, initial password of at least 10 characters), edit name/role/shops, activate/deactivate, **reset password**.
* A username can never equal another person's employee code, or the other way round (both are used to sign in).
* You cannot deactivate yourself or change your own role, and the last active administrator cannot be removed.
* Users are never deleted; deactivate them instead.
* Resetting a password, deactivating a user or changing a role signs that user out everywhere.

**"This record was changed by someone else after you opened it"**: another administrator saved the same record while you had it open. Go back, let the list reload, and make your change again.

**Production counts (for the rejection rate):** on the dashboard, in the "Production counts" box, choose a CSV file with the columns `shop,machine,date,shift,produced` ("Download a template" gives an example). Press **Check file**: nothing is saved yet, and any wrong rows are listed. Then press **Save counts**. Uploading the same machine, day and shift again replaces the earlier number. Write numbers without a thousands separator (`1200`, not `1,200`): a row with more or fewer fields than the header is refused with its line number. Upload a **0** for a machine that did not run in a shift, so the dashboard knows the count is not missing.

**Machine QR labels:** in a browser, open `https://<server>/dashboard/labels.html`, choose the shop, then **Print**. Stick each label on its machine. Labels stay valid when a machine is renamed. Administrators can also approve or reject correction requests, and use the shift summary and dashboard for all shops.

Every administrative change is recorded in the audit log (who, what, when, before and after). Passwords are never recorded. There is no screen to browse the log; IT can query `qa.AuditLog`.
