## R132 engineering review

Read [R130](R130_REVIEW.md), [R131](R131_REVIEW.md), [R132](R132_REVIEW.md) and the [rehearsal guide](INSTALL.md). The register and assistance remain off in the release. In the synthetic allocation upload an idle machine has model 0 and cavity 0 together. Do not omit the machine or use only one zero. A machine total cannot be distributed among cavities.

# Paperless shop-floor register (Stages B1 to B11)

## Round R129

Read the [R129 review guide](R129_REVIEW.md). This round corrects what two deep checks of R128 found: older requests, copies, cancelled rejections, formulas with a fixed condition and the wording of reports. The [calculations](R128_CALCULATIONS.md) and the [requirements with the open plant decisions](R128_TRACEABILITY.md) of R128 stay valid. No formula, table or script changes.

## Round R128

Read the [R128 review guide](R128_REVIEW.md), the [calculations](R128_CALCULATIONS.md) and the [requirements with the open plant decisions](R128_TRACEABILITY.md). This round makes one submission number stand for one complete action, checks percentages, headings and formulas of a DPR workbook, and corrects what our own check of every screen found. No formula, table or script changes.

## Round R127

Read the [R127 review guide](R127_REVIEW.md), the [calculations](R127_CALCULATIONS.md) and the [requirements with the open plant decisions](R127_TRACEABILITY.md). This round states the plant's stage-wise rejection calculation once for every report, adds the daily management report, the cavity report and the stage-wise DPR layout, and tests eighteen cases of people working at the same moment. No open plant decision is settled.

## Round R126

Read the [R126 review guide](R126_REVIEW.md), the [calculations](R126_CALCULATIONS.md) and the [requirements with the open plant decisions](R126_TRACEABILITY.md). This round corrects a lock conflict between decisions and makers' saves, names the rejects on days without a count in the summary, and adds a comparison of a private review page with the plant's lists. No plant rule changes.

## Round R125

Read the [R125 review guide](R125_REVIEW.md), the [calculations](R125_CALCULATIONS.md) and the [requirements with the open plant decisions](R125_TRACEABILITY.md). This round corrects the seven findings of the independent R124 review: safeguards that a setting could switch off, cavity warnings the summary missed, two rates shown without an explanation, Post Operations under GDC, checks that passed without testing, the development-only script in the release, and two wrong quantities in the requirements. No plant rule changes.

## Round R123

Read the [R123 review guide](R123_REVIEW.md). This round corrects the unresolved-binding diagnostic under snapshot isolation, states the shop or stages on each sheet of the management report, corrects the tablet and report faults found by two independent checks, and makes the older test helpers read complete queues. No plant rule changes.

## Round R122

Read the [R122 review guide](R122_REVIEW.md) for the journal, report and test-isolation corrections.

## Round R121

See [the review controls](R121_REVIEW.md) for continuous Excel tables, journal migration and release verification.

## Round R120

Read the [R120 review controls](R120_REVIEW.md) and [recovery instructions](INSTALL.md). This round covers daily allocation review, history recovery, reporting, printing and bilingual practice checks. The plant decisions are still open. Keep the register off in the release.

## Round R119

Read the [R119 review and release controls](R119_REVIEW.md). This round limits tablet allocation data, checks assignment sheets, explains roster gaps, validates configuration and aligns zero-output audit details. No plant deployment or change to the approved calculation basis.


## Round R118

[Allocation checks, HOLD, output exceptions, device controls and pending decisions](R118_REVIEW.md). Previous release notes are historical.

## Round R117

[Current operating boundaries, reporting checks and unresolved decisions](R117_REVIEW.md). Earlier round notes are historical. The allocation update window does not grant permission to use an earlier roster.

## Round R116

[Publication, review controls and open decisions](R116_REVIEW.md) and [installation and recovery](INSTALL.md). Current guidance supersedes earlier allocation and reporting drafts.

## Round R115

[Allocation review, release checks and open plant decisions](R115_REVIEW.md) and [installation and recovery](INSTALL.md). The dated publication screen is available only in a configured synthetic rehearsal.

## Round R114

[Corrections and open decisions](R114_REVIEW.md) and [installation and recovery](INSTALL.md). Keep the register disabled outside authorised isolated testing.

## Round R113

[Release review and unresolved rules](R113_REVIEW.md). R113 supersedes earlier approval and allocation guidance. See [installation and recovery](INSTALL.md).


## Round R102

[Rework amendment checks, destination casting age, durable Close and casting-cell recovery](R102_REVIEW.md). Isolated review only.

## Round R101

[Maker workflow, daily combinations, test profile and open decisions](R101_REVIEW.md). Retain the R99 and R100 safeguards. Isolated review only.

## Round R100

[Confirmed recording rules, reporting calculations, limits and open decisions](R100_REVIEW.md). This section supersedes earlier gross or net questions.

## Round R99

[Unconfirmed Start, draft revisions and pending HOLD recovery](R99_REVIEW.md). Synthetic review only.

## Round R98

[Draft conflict handling and shift attendance checks](R98_REVIEW.md). Local review only.

## Round R97

[Handover, station changes, earlier drafts and retired options](R97_REVIEW.md). All plant restrictions remain in place.

## Round R96

[Operator recovery, shift checks, management reconciliation and review limits](R96_REVIEW.md). Private review materials stay outside Git.

## Round R94

[Management reporting, calculation definitions and review evidence](R94_REVIEW.md). Internal synthetic review only.

## Round R93

[Operator confirmations, HOLD filters, clock checks, reconciliation and verification](R93_REVIEW.md). Internal synthetic review only.

## Round R92

[Detection in both profiles, HOLD, reporting and test guidance](R92_REVIEW.md). This supersedes the R91 detection settings.

## Round R91

[Review the R91 corrections, trial settings and private sample instructions](R91_REVIEW.md). This supersedes earlier defaults and manual time entry.

## Round R90

See [R90 corrections and trial checks](R90_REVIEW.md) for HOLD ownership, casting chronology, count corrections, MR coverage, worked-shift validation, private staging and the separate connected profiles.


See [R89 production, traceability and reporting](R89_REVIEW.md) for the current review profile and private master handling.

Stage B1 added the server side: schema `db/19`, Core rules, the API and tests. Stage B2 adds the screens for operators, Quality Managers and management, the tablet outbox, Hindi, several machines per station, and a synthetic two-day walkthrough through the real screens. Stage B3 fixes Astra's B2 findings (H1–H9, M1–M6) and adds:
- reconciliation with the plant's DPR sheets, which stay in use (no sheet is retired);
- the register month as a DPR workbook for the morning dashboard, and as the app's analysis dataset;
- plant set-up from one list (dry run first);
- the tablet trial kit (*This tablet* panel, `TABLET_TRIAL.md`, Hindi review list).

Stage B4 fixes Astra's B3 findings (High 1–9 and the seven Medium findings) and brings the register into the Quality web dashboard: a *Shop-floor register* tab group with one sign-in (see *The Quality web dashboard*).

Stage B5 fixes Astra's B4 findings (High 1–7, Medium 1–5); see *Stage B5* below.

Stage B6 fixes Astra's B5 findings (High 1–8, Medium 1–3) and adds three cases to the tablet trial; see *Stage B6* below.

Stage B7 fixes Astra's B6 findings (High 1–7, Medium 1–4), adds four cases to the tablet trial (T16–T19), and switches the register **off** on any server that is not configured for it; see *Stage B7* below.

All tests use synthetic data. Nothing is deployed, and nothing connects to the live plant.

## Screens (`/register`)

The screens are served by the API at `/register/`. They are plain HTML, CSS and JavaScript with no outside libraries or fonts, under a strict content security policy. Each role sees its own home:
- **Operator:** start the shift (station, shift, production day, machines), then punch what the station offers. The machine board shows each machine's count, rejects and state in words. Entries list with their state. *Hand over / close my shift*.
- **Quality Manager / plant QM:** *To review*, *Returned*, *Posted*, *Handover & close*, *Morning*, *Period* for a chosen shop, day and shift. The plant QM also has *Sheets* (B4: a shop Quality Manager does not). The review tab names waiting entries in the day's other shifts, one tap away.
- **Management:** *Morning*, *Period* and *Sheets*, read only.
- **Everyone:** *This tablet* in the header (B3) shows the app version, the network, whether the browser keeps the saved entries (with a button to ask it to), the storage used, entries waiting (yours and other people's), and whether the app opens without the network.

A screen can be named in the address: `/register/#view=morning` (also `review`, `returned`, `posted`, `handover`, `period`, `sheets`), when the person's role has it.

See `docs/register/COVERAGE_MATRIX.md` (Screens) for the journeys and the screenshots that show them.

## The Quality web dashboard (B4)

The dashboard (`/dashboard/`) has a **Shop-floor register** tab group after *Supervisor*. It shows only the screens of the signed-in person's register role (from `GET /api/register/me`):

| Dashboard login | Register role | Register tabs on the dashboard |
|---|---|---|
| Supervisor | Quality Manager | To review, Handover & close, Morning, Period |
| Administrator | none | none (the group stays hidden) |

(Plant QM and Management do not sign in to the dashboard today; if that changes, the plant QM gets the same tabs plus Sheets, and Management gets Morning, Period and Sheets.)

**One sign-in, in the same browser tab.** A tab opens the register already signed in, on that screen, with **Back to dashboard** in its header. A supervisor who signs in at the register is signed in to the dashboard too. Signing out of either, or a session that has ended, signs out of both. An operator's sign-in at the register never opens the dashboard. The API still checks every permission on every call.

**Signing out ends every tab (B5).** The browser keeps a sign-out counter for the device (localStorage `qr.device.signout`). Each session records the counter at sign-in; signing out of the dashboard or the register in any tab raises it. Every other tab of either app checks it when it regains focus, is shown again from the back/forward cache, sees the storage change, or makes an API call, and returns to the sign-in screen ("You were signed out on this device"). Going back after a sign-out shows no screen of the earlier session. B6: the sign-out is also announced on a `BroadcastChannel` (`qr.device`), so other tabs end even when the counter cannot be written (the tab that signed out then says so); a counter that cannot be read ends the session; a sign-in or any answer that arrives after a sign-out is dropped. B7: sign-outs are ordered by their counter value, never by the tablet's clock. Each sign-in records the sign-out values the tab knew of when it started; a broadcast of any other value ends the session, and also a sign-in still on its way. An answer is checked again once its body has arrived, so a late body (a 401 too) can neither draw the earlier person's screen nor end the next person's session.

**Deployment: the API is root-relative.** Both apps call the API at `/api/...` from the site root, and the dashboard links to the register at `../register/`. Serve `/dashboard/`, `/register/` and `/api/` from the same origin at the root. A path base (for example `https://host/quality/`) is not supported: the API calls would miss it. The two service workers each keep only their own cache (`qr-dashboard-*`, `qr-register-*`) and never delete the other's.

### Android tablets

The screens are built for Android tablets in portrait and landscape. They also work on phones and desktops:
- touch targets of at least 48 px;
- states written in words, never colour alone;
- no sideways scrolling at 390 px;
- two columns from 900 px (punch on the left, entries on the right).

Chrome on the tablet installs the register as an app (*Add to home screen*), with `manifest.webmanifest`. The service worker (`sw.js`) keeps only the register's own files so the app opens without the network. It never stores anything under `/api`.

### Hindi

A button in the header switches the screens between English and हिन्दी. The choice is kept on the tablet. Every screen text, server refusal and state is translated (`i18n.js`). Defect, model, die and machine names stay as on the sheets. The plant should review the Hindi wording before cutover (readiness table).

### The tablet outbox

Every entry is saved on the tablet (IndexedDB) **before** it is sent, under an id chosen on the tablet, and it shows one of these states:
- **Saved on this tablet:** the tablet is offline, or the entry has not been sent yet.
- **Awaiting server confirmation:** the entry was sent and no answer has come back. It is sent again with the same id; the server answers a repeat with "already submitted", so a lost answer never makes a second entry. The card shows the entry number (B7), so the Quality Manager can find it. If a later send of it is refused, the tablet asks the server to settle the number (B7): the server either holds the entry (it is received) or retires the number, so the earlier send is refused whenever it arrives. Only then is the entry offered for correction (under a new number) or discarding. No clock on the tablet decides this. B8: the same settle runs before a correction or a discard of any refused entry an earlier send of which was unconfirmed, also one saved by an earlier version of the app; the correction then uses the entry's one replacement number, so two tabs cannot correct it twice.
- **Submitted for approval:** the server has the entry. From then on, the server's state is shown (returned, approved, voided).
- **Not accepted:** the server refused the entry, for example a second production count for the machine-shift or a late entry into a closed shift. The reason is shown, and the operator corrects and resends it or discards it.

Each entry belongs to the person who saved it, the server it was saved for and their shift visit. It is sent only while that person is signed in to that server. The sign-in screen says how many entries wait on the tablet. A shift cannot be closed while one of its entries is still on the tablet. Since B9 the count is taken again, in one tablet transaction, when *Close my shift* is pressed, and a save of that shift in another tab is refused, with its values kept on screen, until the close has its answer (at most two minutes). A correction names the entry it replaces, and the server stores one correction per entry. The register app and the tablet's database carry a version: an entry from an older screen is refused until the register is reloaded, and an older tab cannot write to the queue once the new app has opened it.

### Several machines per station

Each machine is mapped to one station (`qa.RegisterStationMachines`, set with `PUT /api/register/admin/stations/{code}/machines`), for example:
- two GDC casting machines at GDC-CAST;
- two machining machines at MC-LINE;
- two leak testers at LEAK.

Once a shop's machines are mapped, a station offers only its own machines. Only machines at production stations need a count each shift, so leak testers never show as "count missing". A machine counts as in service on a production day if it was in service at any time that day.

## Roles and logins

Every person has their own account. Nobody picks a name from a list. The API checks scope on every call; hiding a button on the screen is never the control.

| Existing role (kept, same id) | Register role | Can do |
|---|---|---|
| QualityInspector (2) | **Operator** | Start their shift at an assigned station with their machines. Punch the actions that station offers, from its own defect list. Correct their own entry until it is decided. Close their shift. |
| Supervisor (3) | **Quality Manager** | Ratify & approve, return or void entries in their shops (or in a shift they cover). Record amendments and reversals with a reason. Close a shift. Hand a shift to an alternate. |
| PlantQualityManager (4, new) | **Plant QM** | All Quality Manager rights in every shop. Approves amendments and reversals. Reopens a closed shift, with a reason. |
| Management (5, new) | **Management** | Read-only: posted (approved) facts, the morning screen and period reports. |
| Administrator (1) | none | Users, stations and masters only. No register rights. |

No self-approval: nobody decides on an entry they created or changed. The API refuses it, and so does a database CHECK.

## Shift attendance

At the start of a shift, each operator signs in with their own ID and PIN and starts the shift at a station, choosing the machines they run. A Quality Manager starts their shift too. Handover, or "Close my shift", ends the stint. Entries are refused until the shift is started (`shift_not_started`). This gives a shift-wise record of who ran which machines. An operator-efficiency report can be built on it once the plant agrees the definition, since die, machine and material drive reject rates.

## Defect options

The operator only chooses. Free text is never a defect. Each station offers exactly its own stage's list (table `qa.RegisterDefects`, 169 options), and each option keeps the sheet and column it replaces:
- GDC-CAST: Warm-up, and the 25 casting defects of *GDC Stage* (F:AD).
- MC-LINE:
  - the 19 MR defects of *Machine shop MR* (E:X);
  - SETTING: machine setting usage, which adds 0 from 7 Dec (R59 revised; before that it was booked once under CR);
  - the 34 casting defects of *Machine shop CRAM* (E:AL).
- PT-INSP and FI-INSP: the 34 casting defects of the *PT* and *FI* sheets.
- REWORK: the operations of *Detailed Rework Data*, by stage:
  - RCM: welding;
  - M/C: bearing bore U/S;
  - PT: welding and runout;
  - Final: casting rework with 5 causes, and paint rework with 11 causes.

"Others" needs a remark. Every option is linked to the existing app's phenomenon of the same stage and name. An administrator retires an option with `IsActive = 0`, and a used option is never deleted.

## Models and dies

Die = model + cavity no., as in the die-wise rejection workbook. The rules:
- Casting production that ran, warm-up, casting and CRAM rejects name the model and the die that cast the wheel.
- Machining production, MR and setting name the model.
- A confirmed 0 (an idle machine) names neither.
- The die must be one of the model's and still active.
- A machine that changes die within a shift has one count per die, and the machine's output is their sum.

The administrator loads the master from the workbook:
```
python3 -I tools/die_master_from_workbook.py <die-wise.xlsx> <outside-the-repo>/dies.json
```
Then post the JSON to `POST /api/register/admin/dies`. The load is safe to repeat: it adds only what is missing. A die is retired with `PUT /api/register/admin/dies/{id}/active`. The master is plant data and is never committed. The tool refuses to write inside the repository and prints only counts.

## Workflow

Punch → **Submitted** (durable id from the phone; a retry with the same id and content gets the same answer, `200 alreadySubmitted`) → review:
- **Approve:** signed with SHA-256 over id, version, payload, approver and time.
- **Return:** a note is required. The owner corrects it, which makes a new version with a field-by-field diff.
- **Void as duplicate:** a link to the entry it repeats is required.

The first valid decision wins. A concurrent decision gets `decided_meanwhile` and the state that won.

Posted entries never change. A Quality Manager records an amendment or a reversal with a reason, linked to the original, and the plant QM approves it. Reports show the amended view, or the view as it stood at a given time (for example the shift close) with `asOf`.

One production count per machine-shift (`production_already_recorded`). A blank count is refused, and 0 is a confirmed zero.

## Shift close

The handover lists what is pending, returned, missing (machines without a count) and unconfirmed (a machine ran with no rejects punched and none confirmed), what is still on the phone, and the last sync. Each machine-shift has one of four states:
- ran with rejects;
- ran with confirmed zero rejects;
- confirmed zero production;
- count missing.

With anything open, the shift is **"Shift ended — exceptions open"**; otherwise **Closed**. A late entry into a closed shift is refused until the plant QM reopens the shift with a reason, or records an amendment.

## Reports

The morning screen answers five questions:
1. Rates, with the working shown.
2. Open shifts.
3. Top 3 defects.
4. What awaits approval or was returned.
5. Leakage and rework.

Figures from open shifts are marked provisional. Every report states its source:
- live approved register entries from the cutover date (`Register:Cutover`);
- the historical workbook period, where the register gives no figures;
- synthetic data (`Register:SyntheticData`).

Rejects on a machine-shift whose production count is missing are left out of CR and MR and named, never counted against other machines' production.

## The plant's DPR sheets (B3)

The plant's sheets stay in use beside the register. The **Sheets** tab:
- **Reconcile a DPR workbook** (plant QM, plant-wide; B4). Choose the month and upload the plant's workbook for it (.xlsx or .xlsm, up to 40 MB); a workbook for another month is refused. The register compares it day by day, model by model, defect by defect and by rework operation. Every date of the month is listed with its coverage; a date on one side only is compared against blanks. While any date is not final the result says **Interim result: monthly reconciliation incomplete**. Failed workbook checks (a Rej. Qty that is not its defects, a formula with no saved value, merged cells in the data area, an ambiguous name, and others) are listed, and any of them withholds the all-clear. Each run is kept with who ran it, the file name, its SHA-256, the scope (Plant), whether the month was complete and the number of failed checks; the workbook is not stored.
- **For the morning dashboard** (plant QM, Management). Download the register month as a DPR workbook. The morning dashboard's *Upload sheets* reads it unchanged. It counts rejects as the morning screen does; rejects with no production count are in their own Rej. Trends column (T) and named beside the download, as is RCM welding (question 13). An export that cannot hold every row is refused with the reasons.
- **Earlier reconciliations**, newest first, each one can be opened again.

The administrator can publish the register month to the app's Analysis screens (dashboard, *Analysis data*, *From the shop-floor register*): check first, then publish; the same checks as a dataset file apply. B4: the publish is bound to the fingerprint of the checked bundle, so a register that changed in between is refused (`register_changed`).

Column by column, see `COVERAGE_MATRIX.md` (Reconciliation with the plant's sheets). The workbook reader and writer (`Xlsx.cs`) need no outside library; the reader refuses a file that is not a workbook and one that unpacks beyond its limits.

## Migration

1. Run `db/19_upgrade_master_shopfloor_register.sql` on the master database after db/18, then apply the grants in `db/15_api_permissions.sql`. Both are idempotent.
2. Assign the new roles to the plant QM and management accounts. Existing accounts keep their ids and history.
3. Assign operators to stations and machines to stations from one list: `tools/register/setup.js` (operators by username, machines by code) calls `POST /api/register/admin/setup`. It is a dry run unless `--apply` is given, and any problem refuses the whole list. Single changes still work: `PUT /api/register/admin/users/{id}/stations` and `PUT /api/register/admin/stations/{code}/machines`.
4. A machine belongs to one station; mapping it to another moves it, and the move is recorded with who and when.
5. Set `Register:Cutover` only when a sheet family's replacement has been reconciled and signed off. Before cutover the register gives no figures.

## Stage B5 (Astra's B4 review)

| Finding | Fix |
|---|---|
| H1 a send cut off (app closed, or a 5xx after the server stored the entry) could be offered for correction and entered twice | The outbox marks an entry *uncertain* before each send. A refusal while the id look-up is down keeps an uncertain entry *Awaiting server confirmation*, with no correction offered; once the look-up answers, the stored entry is found and nothing is sent twice. A 5xx now says "The server did not confirm it yet. It is sent again automatically; do not enter it again." |
| H2 a sign-out in one tab left other tabs signed in | Device sign-out counter (see *Signing out ends every tab*) |
| H3 the dashboard's service worker deleted the register's cache | Each worker deletes only its own older caches (dashboard `qr-dashboard-v32`, register `qr-register-v6`) |
| H4 quantities the reconciliation did not read could pass | Every number in a read area is accounted for: Rej. Trends footer rows (a total must equal the sum of the days; %, average, target and PPM rows are calculated and skipped; any other figure is a failed check), stage-sheet rows below the last day block and columns right of Rej. Qty (except calculated ones such as "Rej. %"), and every rework column (known, %, a category's Rework Qty, which must equal its causes, an overall total, which must equal the known columns; any other column with figures is a failed check) |
| H5 a month that starts before cutover could be called complete | The register-covered period is reconciled on its own ("Register-covered period reconciled (2–31 May)"); dates before cutover or not selected are *Workbook only*, listed, and the month is never complete while any exist |
| H6 the dashboard's register publish did not carry the checked fingerprint | `analysis.js` sends the fingerprint from the check; a month amended between check and publish is refused (`register_changed`) |
| H7 the snapshot stamp missed inputs to the figures | The stamp now also covers shift definitions, shops, machines (and their audit log), stations and models |
| M1 the administrator could run a reconciliation | Plant QM only; Management and the administrator read runs |
| M2 merges outside the counted cells were failed checks | Only merges over a counted cell are reported |
| M3 a number in a date cell that is not a date was ignored | A failed check names it ("the date cell holds N, which is not a date") |
| M4 a backdated station move could slip in between the check and the write | The sequence check runs inside the serializable transaction; a move dated before a machine's latest change is refused (`409 out_of_sequence`; set-up: "Nothing was applied") |
| M5 the dashboard's tab strip scrolled the page sideways on a tablet | The tab strip scrolls inside itself |

Still open from B3: **the morning dashboard's rework total still leaves out RCM welding** (B3 M5, plant question 13). The register names RCM welding beside the download with its count; the dashboard is unchanged until the plant answers.

## Stage B6 (Astra's B5 review)

| Finding | Fix |
|---|---|
| H1 a second tab could resend an entry whose first send was still on its way, be refused, find nothing in the look-up and offer *Correct and send again* (two entries) | One tab of the browser sends at a time (Web Locks `qr.register.outbox`; the lock is released when its tab closes). Without Web Locks, each send marks the entry as in flight and other tabs leave it alone for two minutes. An "absent" look-up within two minutes of an earlier send of the same id settles nothing: the entry stays *Awaiting server confirmation*. Every send is cut off after 60 seconds. A correction of a refused entry keeps its id (a new id only when the server holds a different entry under it) |
| H2 a late answer (the start-up context, a sign-in) could draw the previous person's screen or sign in under a newer sign-out | Each sign-in is a new *visit*; an answer for an earlier visit is dropped unread. A sign-in records the sign-out counter before it is sent and is not completed if the counter moved meanwhile ("You were signed out on this device while signing in. Sign in again.") |
| H3 storage failures: the sign-out counter could not be written (other tabs stayed signed in), or the queue could not be read at sign-out (the tab stayed signed in) | The sign-out is also broadcast to the other tabs (`BroadcastChannel`); if the counter could not be written the tab says so ("…could not tell its other tabs. Close any other register or dashboard tab."). A counter that cannot be read counts as a sign-out, and sign-in is refused in a browser that blocks site storage. An unreadable queue at sign-out asks "The tablet could not check its saved entries" and *Sign out anyway* still signs out; the sign-in screen and the shift screen say the queue could not be checked, never "nothing waiting" |
| H4 an unreadable rework control (text, an error, a formula with no saved value) could give "agrees", and text figures right of Rej. Qty were ignored | A control cell that cannot be read is a failed check; numeric text counts as a figure wherever figures are scanned |
| H5 figures just outside the read area (stage sheets beyond the last column read, rework below the month total row or beyond its columns, Rej. Trends past row 600) were ignored | Every populated cell beyond the read area is scanned and a figure there is a failed check naming the cell |
| H6 a snapshot retry did not re-read model names and shops | Names, shops and their casting/machining split are read inside each attempt |
| H7 a shift reopened after *Not worked* with no entries did not show as open | Any close record that is not final is an open shift ("GDC A: Reopened"); the reconciliation reports the day as *Open in the register* |
| H8 deactivating a shop removed its past months from the export and reconciliation | Past figures keep every shop; a retired shop is only no longer expected to have shifts. There is no effective date for a retirement: a shop retired mid-month is no longer listed as *Awaiting first entry* for any day of that month |
| M1 a "Sign out anyway" question left open could sign out the next person | Any open question is closed unanswered when the person on the tablet changes |
| M2 a footer row was classified from any text in the row, TOTAL before % | Only the label cell is read; a %/average/target/PPM/rate label is calculated before a TOTAL label is considered; a TOTAL label must be the whole label (for example "Total", "Grand total", "Total Qty", "MTD") |
| M3 "1–31 May" was shown for the two dates 1 and 31 May | The headline names the dates: "2 selected dates reconciled (1 and 31 May)"; a gap in the covered dates is never written as a range. Dates not selected are listed as *Not selected for this run, not compared*, apart from those before cutover |

**Staff names and shift cover.** A shop Quality Manager sees register operators and reviewers assigned to at least one of their shops. Inactive staff retain their names for history. Only active reviewers other than the signed-in person appear in the alternate picker. The plant QM sees these roles across the plant. Management and operators receive no staff directory. An authorised shop supervisor can still hand a specific shift to a known supervisor in another shop by username or employee ID. The current shift-cover permission and expiry rules apply. Historical entries outside the directory show a user ID.

The [one-wheel acceptance case](WORKED_WHEEL.md) traces a synthetic PT finding through two welding operations and either FI disposition to workbook cells and dashboard totals.

## Stage B7 (Astra's B6 review)

| Finding | Fix |
|---|---|
| H1 an uncertain send could become discardable while its original request could still arrive (two numbers, one entry) | The server settles an entry number (`POST submissions/{id}/retire`): under the same per-number lock as a submit, it answers with the entry it holds, or records the number as retired (`qa.RegisterRetiredIds`). A submit of a retired number is refused (`409 id_retired`) and never stored. The tablet asks for this when a send of an entry whose earlier send is unknown is refused, and before discarding such an entry. A correction of a retired or once-uncertain entry gets a new number. The old two-minute quiet window is gone |
| H2 a held screen refresh after a send could keep the browser's send lock, so the next person's entries were never sent | The lock is released before the screen is refreshed. Nothing that a sign-out can drop is awaited while it is held: sends (60 s) and look-ups (20 s) carry their owner's token and a time limit |
| H3 the visit check ended before the answer's body arrived (a late 401 signed the next person out; a late handover answer drew the earlier operator's message) | The register's and the dashboard's API helpers check the person again after reading the body, before a 401 is handled and before anything is drawn. The handover screen checks after every wait. A 401 ends only the session that asked (also on the dashboard's machine labels) |
| H4 a broadcast could miss a sign-in on its way, or end a newer session (clock order) | See *Signing out ends every tab*: sign-outs are ordered by their counter value; a broadcast ends a sign-in on its way, and a session ends only for a sign-out it did not know of |
| H5 three workbook edits got a complete monthly all-clear: a footer labelled with a quantity and a "%", a number written "1 234" as text, a figure under a Rej. Trends heading the register does not count | Calculated footers are recognised by the whole label; numeric text with grouping or a unit is a figure; every populated Rej. Trends column is classified from its heading, and a figure under one the register does not count is a failed check (see `COVERAGE_MATRIX.md`, *Stage B7*) |
| H6 deactivating a shift definition made a reopened day complete | Close records, attendance and entries keep their shift codes: a day's finality and its missing counts are decided from every shift that has any of them; only *expected* shifts come from active definitions. *Not worked* works on an inactive shift that has a close record |
| H7 the production package did not limit the register to the trial | `Register:Enabled` (default **off**) and `Register:Participants` (employee codes). With the register off, every register operation is refused (`register_off`); with a list, only listed people may use it (`not_participant`); on a server with real data and no cutover, an empty list refuses everyone (`register_trial_unlisted`). The screens show the server's sentence at sign-in. Cutover stays a reporting rule. The trial runs on a separate instance with its own fresh databases (`TABLET_TRIAL.md`, step 1) |
| M1 automatic retries could keep a refused entry awaiting indefinitely | Settled by the server (H1) at the first refusal after an unknown outcome; an awaiting card shows its entry number and "If it stays waiting while the network works, show this entry number to the Quality Manager" |
| M2 two tabs without Web Locks could both send | Claiming an entry for a send is one IndexedDB read-write transaction in every browser (read, check another tab's claim, mark it awaiting, write the claim); every change after the send is made only while the tab still holds the claim. A claim lasts two minutes; with Web Locks each tab also holds a lock of its own while it is open, so the claim of a tab closed or discarded during its send is taken over at once (in a browser without Web Locks, after two minutes). The server's same-id rule stays |
| M3 the runbook's install sequences stopped at 18; readiness did not check the register | `DATABASE_RUNBOOK.md`: both sequences run through 19, then 15 in all three databases, also where 15 ran before. Readiness has a `register` component: `off`, or `ok` only when the API login holds every grant the register needs (503 otherwise) |
| M4 an empty final selection read "does not agree" | "No figures to compare" when nothing was compared and nothing differs or failed |

**Trial cases added (`TABLET_TRIAL.md`):** T16 a late answer body across a handover, T17 a held refresh and the next person's sends, T18 a send that arrives more than two minutes late, T19 a sign-in under way while another tab cannot write its sign-out note (and an earlier sign-out with the clock set back).

**Roster scope (Astra, B6 review): still open.** Acceptable for a trial with synthetic accounts only. Before real staff accounts are used, Astra recommends returning only the people of the reader's shops plus the authors and deciders of the records they can see; the plant QM can keep the plant-wide list. Not changed in B7.

## Stage B8 (Astra's B7 review)

| Finding | Fix |
|---|---|
| H1 an uncertain entry refused by the B6 app, still on the tablet at the upgrade, was corrected under a new number without settling the old one (two entries) | Before a refused entry is corrected under a new number or discarded, the tablet has the server settle its old number when any earlier send of it was unconfirmed (*ever uncertain*, or an unconfirmed send recorded by an earlier version). The server answers with the entry (shown as received) or retires the number; while it cannot answer, nothing opens and the entry stays as it is. This applies to entries saved by earlier versions too |
| H2 two tabs could correct the same retired entry twice (two new numbers) | A refused entry has **one** replacement number, made once in an IndexedDB transaction and kept on the entry, so every form opened on it uses the same number. The correction replaces the refused entry only while it is still that refused entry (same revision), in one transaction; a second form finds the correction already saved, saves nothing and keeps Save off |
| H3 a late tablet-queue read put the previous operator's entry on the next operator's screen | The queue is read into a local list and kept only while the same person's visit is on screen (both reads of the screen refresh and the read after a save). The visible list also keeps only the signed-in person's own tablet entries |
| H4 three workbook edits still got a complete monthly all-clear: a renamed Dispatch or left-out column, a figure on a calculated footer, scientific notation | Rej. Trends P and T are informational only under their own headings (dispatch; "Rejects left out of the rate…"); a calculated footer is still scanned for figures in uncounted columns; numeric text in scientific notation ("1e3") is a figure. Each control names its cell (see `COVERAGE_MATRIX.md`, *Stage B8*) |
| M1 a late answer could rewrite an entry another tab had already retired | Every claim carries its own attempt token; a send completes its entry only while the entry still carries that token. A late answer of an earlier claim (or after a settle) changes nothing |
| M2 a delayed broadcast of a sign-out the tab had already seen refused a sign-in begun after it | A broadcast of a sign-out this tab already learnt of (storage key, its own, an earlier broadcast) is ignored, by the register and the dashboard; a sign-out it never saw still ends a sign-in on its way |
| M3 any register role could retire a number; a retirement was not bound to its author | Only an operator (the role whose entries wait in a tablet outbox) settles a number (`retire_not_allowed` otherwise). A retirement belongs to the operator who made it: another person's request for the same number is refused (`submission_id_reused`) |
| M4 readiness missed seven column grants | Every column of every column grant is checked (approval: `CurrentVersion`, `ApprovedVersion`, `ApprovedBy`, `ApprovedAt`; attendance: `EndedAt`, `HandoverBy`, `HandoverNote`). A test compares the check with `db/15` line by line |
| M5 a B6 database showed 19 as applied without the B7 table | `db/19` records a second marker, `19b_register_retired_ids`, once `qa.RegisterRetiredIds` exists. The runbook (upgrade step 7a) says to rerun 19 when that marker or the table is missing, then 15 in all three databases |

Also: a shift whose definition was removed altogether keeps its shift through its close record (the morning screen still lists it as reopened, and the export leaves the day out). Two possible false alarms Astra noted are treated as follows: a "Rejection % of production" heading is now a calculated heading; a space-grouped part number under "Part number" right of Rej. Qty is still named (as *unknown*, not *fails*) and is to be checked at the first supervised reconciliation.

**Trial cases added (`TABLET_TRIAL.md`):** T20 an entry refused by the B6 app still on the tablet at the upgrade, T21 one retired entry corrected in two tabs, T22 a late queue read after the next operator opens and cancels a form.

**Roster scope: still open** (as in B7): acceptable for synthetic accounts; to be narrowed before real staff accounts.

## Stage B9 (Astra's B8 review)

| Finding | Fix |
|---|---|
| H1 a correction form opened by the B7 or B8 app could store a second correction of one entry | The **server** now keeps one correction per entry. A correction names the number it replaces (`replacesSubmissionId`); the server links it to that number once, under the number's lock, and only when the number was retired by the same operator (`qa.RegisterRetiredIds.ReplacedBy`). A second correction of the same number is refused (`already_corrected`); a correction of a number that was never retired is refused (`replaces_not_retired`). An operator's entry must come from the current app (`app` ≥ 9); an older screen's entry is refused (`app_out_of_date`) and stays on the tablet, and the new app sends it again. The tablet's database moves to version 3, so an older tab still open closes its database and cannot save; it shows nothing new until reloaded, and the new app shows *A newer version of the register was opened on this tablet* in any tab that is out of date |
| H2 an old *Discard* question removed a newer offline correction; *Send again* wrote the screen's old copy | *Discard* and *Send again* act only on the entry as it was when the card was drawn (same revision, owner and state), in one IndexedDB transaction. If it changed in the meantime nothing is removed or rewritten, and the tablet says so |
| H3 the handover could report nothing waiting while a second tab had just saved an entry | *Close my shift* counts the tablet again when pressed, and in the same transaction marks the shift as closing. While the mark is fresh (under two minutes), a save or a correction of that shift in another tab is refused with its values kept (*Your shift is being closed in another tab…*). An entry found keeps the shift open; the close sends `unsyncedOnDevice` only after that count |
| H4 A's held Save, completing after B signed in, erased B's open form | The form's save checks, after the tablet has stored the entry, that the same person's visit is still on screen; if not, it draws nothing. A's entry stays on the tablet as A's |
| H5 a Rej. Trends heading that names the left-out rejects together with another measure got an all-clear | The left-out heading is matched as a whole heading only (`Rejects left out of the rate`, optionally `(no production count)`); a longer heading is a counted column |
| M1 an entry marked only *uncertain* was discarded without settling; a retire answer of `200 {}` gave a mismatch and a new number | An entry marked *uncertain* is settled first like one *ever uncertain*. A retire answer must say `retired: true` (and nothing held) or `retired: false` with the complete entry held; anything else is *could not confirm*, and nothing opens or changes |
| M2 "Total rejection %" on a Stage sheet footer with a figure threw an error | A calculated footer on a Stage sheet is skipped like the Rej. Trends footer; figures right of Rej. Qty are still named |
| M3 the *This tablet* panel could show A's counts over B | The panel reads both counts in one read and is shown only while the same person's visit is on screen |
| M4 a storage event of a sign-out the tab already knew cancelled a sign-in | Storage events and broadcasts go through one check: a sign-out already learnt of is old news; an unseen one still ends a sign-in on its way (register and dashboard) |
| M5 a merged "Total Dispatch Nos." heading over P and Q was a false flag, and a merge covering a counted column could hide one | A merged heading is read through its anchor. A merge that spans P/T and a counted column, or both P and T, is not an informational heading; a merge within one informational column is |
| L1 the runbook's upgrade check | Step 7a checks the three markers (19, 19b, 19c), the table and the `ReplacedBy` column; rerun 19 when any is missing, check again, then run 15 in all three databases |

**Trial cases added (`TABLET_TRIAL.md`):** T23 a correction form of the older app left open while the new app corrects the same entry, T24 a *Discard* question left open while another tab corrects the entry offline, T25 a Save completing after the next operator opened a form, T26 a second tab punching after the handover screen opened. Each step records the tablet entry numbers and the server's rows.

**Upgrade:** run `db/19` on **QualityMasterDB only** (it adds `ReplacedBy` and the `19c_register_replacements` marker), then `db/15` in **each of the three databases** (it grants `UPDATE (ReplacedBy)`). (Corrected in B10, Astra L1; `DATABASE_RUNBOOK.md` step 7a was already right.) Update every tablet's register at the same time: entries punched on an older screen are refused until the register is reloaded, then sent.

## Stage B10 (Astra's B9 review)

| Finding | Fix |
|---|---|
| H1 two corrections of one entry saved by B7 and B8 screens **before** the B9 app opened the tablet's database were both sent as ordinary entries | The tablet's database moves to version 4. In the upgrade from version 1 or 2 (B8 or older) every entry still on the tablet is kept as it was and marked *held* (`held: 'inherited'`): nothing is merged, changed, collapsed or dropped, and no held entry is sent on its own. Its card says *Check before sending*, shows its entry number, and warns when another held entry has the same action, machine, day and shift. The operator (or the Quality Manager) checks each one: *Send* (sent as stored, under its own number), *Correct and send again* (an entry the server refused for its content) or *Discard* (settled with the server first when an earlier send may have arrived) |
| H2 a second *Close my shift* overwrote and then removed the first Close's mark; a clock moved back 121 s saved against an active mark | One Close of a person at a time on a tablet: a Close holds a Web Lock (`qr.register.close.<person>`) for as long as it runs, and a second Close finds it taken and does nothing (*Your shift is already being closed in another tab*). A Close's mark is never overwritten (`beginClose` answers *busy*) and has **no time limit**. It is removed by its own Close, or taken over by a later Close only once the earlier one is over (its lock is free). A save that finds a mark whose Close is over (its tab gone, or its answer lost) asks the server first: the save goes ahead only while that stint is still open there; otherwise nothing is saved and the values stay on screen. A Close with no answer keeps its mark, so the next save asks the server |
| H3 a form opened before the handover saved after it; the server accepted a punch after the operator handed over | **Tablet:** a successful Close records the handed-over stint; a new entry of that stint (a form left open in any tab) is refused (*You handed over this shift at this station…*), values kept. **Server:** inside the shift's lock, a punch is refused `409 stint_ended` when the operator's stints at that station are all over and the last one was handed over, unless the plant QM reopened the shift after that handover (the B3 recovery of a late entry still works). A stint ended only by starting at another station still takes its entries. A refused entry stays on the tablet with *Send again* (after starting the shift again) |
| H4 a submit answered `201 {}` (stored on the server) led to *Correct* and a second entry | A 2xx answer to a submit must carry the complete stored entry (number, person, action, station, day, shift and first version). Anything less keeps the entry **awaiting confirmation under the same number**; the next send is answered with the stored entry. *Correct* is never offered on such an answer |
| H5 "Rejection % of production" merged over P40:R40 with 23 at P41 got an all-clear | A merged heading that may cover two measures is decided before either exemption: a column under a merge spanning a counted column is neither informational nor calculated, so P41 is named. "Total Dispatch Nos." merged over O40:P40 stays quiet |
| M1 a correction of a correction sent only the intermediate number; the original lost its one-correction link | The tablet keeps the **original** number on every later correction (`replacesSubmissionId`) and names the retired intermediate one (`replacesAttemptId`). The server links both to the new entry in one transaction: one stored correction per original entry; the intermediate numbers stay for the audit |
| M2 a repeated `savedAt` (clock) let a stale *Discard* remove a newer revision | Every save gets its own revision token (`rev`); *Discard*, *Send again*, settle and correction compare the token, never the time. `savedAt` is only shown |
| M3 a duplicate-key race consumed the predecessor link | The proposed number is read again under its lock before anything is linked (a stored entry is answered as a retry); a losing insert rolls back the whole transaction, links included. Integration test: six concurrent plain/correction pairs under one number |
| M4 a replay ignored the predecessor; an amendment could also name a tablet correction | A repeat of a stored entry must name the same predecessors (`replacesSubmissionId`, `replacesAttemptId`) to be answered as the same entry, else `submission_id_reused`. An amendment with either field is refused `400 replaces_invalid` |
| L1 README upgrade note | `db/19` on QualityMasterDB only, then `db/15` in each of the three databases (above) |

**Trial cases added (`TABLET_TRIAL.md`):** T27 two corrections of one entry saved before the upgrade, T28 two Closes at once, T29 a form saved after the handover, T30 a stored POST answered with an incomplete receipt. Each records the tablet entry numbers, the predecessor number and the server's row. The trial kit also has a **cutover checklist** for the plant-server install.

**Upgrade:** no schema change in B10 (`db/19` and `db/15` as for B9). The register app is `app` 10 (`RegisterApp.Current`), so entries from B9 screens are refused `app_out_of_date` and stay on the tablet until the register is reloaded. Before the plant-server install, follow the cutover checklist in `TABLET_TRIAL.md`.

## Stage B11 (Astra's B10 review)

| Finding | Fix |
|---|---|
| H1 a B8 queue opened once by the B9 app (tablet database version 3) and then by B10 sent both older copies | The tablet's database moves to version 5. In the upgrade from **any** older version (1 to 4: B8, B9 or B10) every entry still on the tablet is kept as it was and marked *held*: none is sent on its own, whatever version last opened the queue. Entries saved from B11 on carry `origin: 11`. The cutover checklist (`TABLET_TRIAL.md`) no longer asks anyone to send waiting entries before the update: the old queue is written down and reconciled with the Quality Manager's list first, and nothing is sent until each entry is decided |
| H2 a `201` with the right number, person, place, day, shift and version but `payload {}` led to *different entry*, *Correct* and a second row | A 2xx receipt must also carry, in its first version, each field the entry's kind requires that the tablet sent (a reject: machine, category, quantity, defect, model, die; a production count: machine, produced, model, die; and so on for each kind). A 2xx receipt that is incomplete **or names different content** is never treated as a refusal: the tablet asks the server about that number first (held: done; a stored entry with other content: refused, kept for a person; anything else: stays *Awaiting server confirmation* under the same number). *Correct* is offered only after the server itself answered with a refusal |
| H3 a second Close without Web Locks sent another request, and a save got in during a Close; with locks, a lost answer plus an "open" context let a save in | Each Close has a **close number** (the mark's token), bound to the stint it closes, sent with it (`closeId`, `attendanceId`) and recorded on the server (`qa.RegisterCloseOps`). The mark stays on the tablet until that Close is **settled**: answered, or checked or cancelled with the server (`POST shifts/close/{closeId}/settle`: *Closed*, *Cancelled* or *Unknown*; a cancelled number can never close later, `409 close_cancelled`). Until then no entry of that person is saved on the tablet (*Your shift's Close has no answer from the server yet*, values kept) and a second Close sends nothing; pressed again by its own tab it resends the **same** number, and the server answers a repeat without closing twice. The shift screen shows the open Close with *Check the Close* and *Cancel the Close* |
| H4 a delayed Close for stint A ended stint B (the server ended every open stint of the person) | An operator's Close must name its stint (`attendanceId`, else `400 attendance_required`); the server ends **only** that stint, and refuses a stint of another shop or shift (`attendance_mismatch`). A Close that names a stint already ended while a later stint of the person is open in that shop-shift (the screen was opened before the shift was started again) closes nothing (`409 stint_changed`); the handover screen reads the shift from the server again when it opens, and again after that refusal. The Quality Manager's handover confirmation now also ends the stints it confirms |
| H5 "Rejection % of production" merged over P40:R40, P41 empty, 4 at R41 got an all-clear | A populated counted column whose own heading (merged or not) reads as a calculated figure is named, with the merge and the cell (*a figure in counted column R under "Rejection % of production" (merged P40:R40)…*). "Total Dispatch Nos." merged over O40:P40 with 23 at P41 still agrees |
| M1 a sign-out during a Close left the Close's Web Lock held | The Close's request runs through the outbox's own call (token and time limit), so it is never dropped; its lock is always released, whatever happens to the session meanwhile. The screen is drawn after the lock is released |
| M2 handover, start again, punch, move: a punch of the new stint was refused `stint_ended` | Each punch carries the stint it was made in (`attendanceId`); the server checks that stint (`attendance_mismatch` for a stint that is not the person's at that station and shift) and refuses only when that stint was handed over |
| M3 after a QM-confirmed handover the context said the shift was open while a punch got `stint_ended` | One rule for both: the context's open stint and the punch check use the same predicate (`OpenStint`). After a handover the start screen says the Quality Manager ended the shift and offers to start it again |
| L1 a replay that swapped the original and the attempt was accepted | Each link records its role (`ReplacedRole`: *Original* or *Attempt*); a repeat is answered as the same entry only when each role names the same number |
| L2 T23 and the sign-in note promised automatic sending | The sign-in note now separates entries waiting for the network from entries held for a person; T23 says held entries are checked and sent by a person |

**Trial cases added (`TABLET_TRIAL.md`):** T27 adds the B8 → B9 → B11 upgrade; T28 adds a Close whose answer is lost (before and after reaching the server), a sign-out during a Close and a browser without Web Locks; T30 adds a receipt with an empty payload and one naming different content. Each records the tablet's entry and close numbers beside the server's rows.

**Upgrade:** `db/19` on **QualityMasterDB only** (it adds `ReplacedRole` to `qa.RegisterRetiredIds` and the table `qa.RegisterCloseOps`, marker `19d_register_close_ops`), then `db/15` in **each of the three databases** (it grants `UPDATE (ReplacedBy, ReplacedRole)` and `SELECT, INSERT` on `qa.RegisterCloseOps`). The register app is `app` 11 (`RegisterApp.Current`): entries from B10 screens are refused `app_out_of_date` and stay on the tablet, held, until a person decides them. Before the plant-server install, follow the revised cutover checklist in `TABLET_TRIAL.md`.

## Stage B12 (Astra's B11 review)

| Finding | Fix |
|---|---|
| H1 a partly updated tablet (the new screen beside the old worker's saved copy of `outbox.js`) sent two older copies with `app: 11` | The register's three scripts are **one build**. `outbox.js` and `i18n.js` name their build (`B12`); `register.js` checks both before it touches the tablet's queue, and `outbox.js` refuses to open the queue until a screen of its own build attaches (`Outbox.attach`). A mix stops on *The register did not finish updating on this tablet*, names the file that is out of step, and reads, upgrades, changes and sends nothing; sign-in and sending stay off until the files agree. The worker (`qr-register-v13`) installs only when every file downloads. The server now accepts operator entries from `app` 12 only (`RegisterApp.Current`), so a B11 screen over an older queue file cannot store anything (`app_out_of_date`) |
| H2 a receipt and look-up that left out only the remark were read as a different entry; *Correct* stored the punch twice | A receipt or look-up is complete only when its first version carries **every** field the tablet sent (not only the required ones). One that leaves any of them out keeps the entry *Awaiting server confirmation* under its own number; only a complete stored entry with different values is *different entry* |
| H3 a Close answered `200 {}` removed the mark although the stint was open; a settle answer naming another close number cleared the mark | A Close's answer carries its **receipt** (`close`: `closeId`, `attendanceId`, `outcome`, shop, day, shift), also on a repeat. The tablet removes its mark only on a receipt naming its own number and stint; any other `200` keeps the mark (*answered without confirming this Close*) and the Close is checked by its number. A settle answer must name the same number (and, for *Closed*, the same stint); otherwise nothing is settled (*about another Close*) |
| H4 a delayed Close of the first stint also handed over a later stint that had already ended | The handover covers the named stint and the person's **earlier** stints of the shop-shift that already ended (started at or before it); a later stint is never acknowledged by that Close, and a delayed punch of it is still accepted |
| H5 a counted column headed "Total Dispatch Nos." or "Additional casting rejects" (no merge) got an all-clear | A populated counted column needs a heading that names **its own** measure (GDC production, CR, machining production, MR, CRAM, warm-up, machine setting: the export's wording and plain variants, `CountedHead`), on its own column. Any other heading, no heading, a calculated heading or a merge across columns names each figure (*a figure in counted column R under "Total Dispatch Nos.", a heading that does not name its measure (warm-up)…*) and withholds the all-clear. The export and the O40:P40 dispatch merge still agree. New wordings met at the first supervised reconciliation are added to `CountedHead` after review |
| M1 a B10 correction linked to an original and an attempt (no roles stored) made a replay throw | Links stored before B11 are read as `Legacy` (role unknown), never guessed. A replay of such a correction is answered when it names exactly the linked numbers (as B10 checked), and refused `submission_id_reused` otherwise; never an exception |
| M2 the offline inventory asked for details the panel did not show; the steps contradicted each other | *This tablet* lists every held entry, of every person, offline and without signing in (*Held entries: cutover inventory*: number, person's id, saved, action, station, day, shift, machine, model and die ids, quantity, database version; no remarks or names) and confirms the app's files are one build. The cutover checklist is rewritten: stage the complete app with the register **switched off**, verify the files and database version 5 on each tablet, inventory offline, give each number one decision (**Send**, **Confirmed duplicate: discard**, **Keep for the QM**), and only then switch the register on. T27d rehearses it on the test instance |
| L1 a Close repeat naming the same number and stint but another shift answered with that shift's view | A repeat must also name the Close's shop, day and shift (`close_id_reused` otherwise) |

**Trial cases added (`TABLET_TRIAL.md`):** T27c (an update that stops part-way, with the service worker), T27d (the cutover rehearsal), T28e (a Close answered without its receipt, and a settle answer naming another Close), T30c (a receipt that leaves out the remark).

**Upgrade:** no schema change (`db/19` and `db/15` as for B11). The register app is `app` 12 (`RegisterApp.Current`): entries from B11 screens are refused `app_out_of_date` and stay on the tablet. App version `B12 · qr-register-v13`. Follow the B12 cutover checklist in `TABLET_TRIAL.md`.

## Stage B13 (Astra's B12 review)

| Finding | Fix |
|---|---|
| H1 entries a B11 screen saved were not held by B12 (both used tablet database version 5); a B11 form left open over the queue could still save after the inventory | The B13 queue is tablet database **version 6** (`ORIGIN` 13). Opening it upgrades the database once and holds **every** entry left by versions 1–5 (B12's entries and B11's alike) for *Check before sending*; signing in sends none of them. An older tab still holding the database is told a newer version opened it and closes its connection: its next save fails before anything is stored or sent (the browser refuses the old version, `VersionError`) |
| H2 a partial update still ran an old screen with an old queue file | The service worker (`qr-register-v14`) serves **one complete bundle**: it installs only when every file downloads fresh (`cache: 'reload'`) and the page is of its own build (`data-build="B13"`), and once installed serves the page and its scripts from that bundle only. The scripts live in a folder named after their build (`b13/`), so no older worker has a saved copy of them; the old names (`i18n.js`, `outbox.js`, `register.js`) are now served as `stale.js`, a guard that closes the tablet's database and the network to an older page and shows *The register did not finish updating on this tablet*. A page whose scripts do not arrive shows the same note instead of a sign-in. *This tablet* asks the worker which build it serves: *Opens without the network: Yes: version B13 is kept on this tablet (N of N files)*; the cutover checklist checks it again after an offline reload |
| M1 a Close receipt for another day and shift settled the Close | A Close's receipt, on the Close and on a *Closed* settle answer, must name all six fields of this Close: number, stint, outcome, shop, day and shift. Anything else keeps the mark (*answered without confirming this Close*, or *about another Close*) |
| M2 when the server settled a Close but the tablet could not record it, the screen said only one of the two | The tablet says both: what the server did (*closed*, or *cancelled: your shift stays open*) and that it could not record it, so nothing of that shift is saved until it does. The Close keeps its number and *Check the Close*; the next check records it |
| M3 a heading anywhere above a counted column (a sheet title in row 1) passed; a heading in two rows ("Warm-up" over "Nos.") did not | A counted column's heading is read only from the **two heading rows** above the Rej. Trends table (`TrendsHeadRows`), joined top to bottom ("Warm-up Nos."), each merge read once from its anchor. A title elsewhere never names a column |
| M4 the cutover inventory showed rework without its unit, stage or operation | Each held entry shows its quantity with its unit (*pieces*, or *operations* for rework) and its details: rework stage, operation and cause; reject category and defect; transfer route; WIP location; leak-test wheel, casting date and result. Remarks and names are still not shown |
| M5 two stints starting at the same instant: a Close of the first also handed over the second | A Close hands over the named stint and the person's stints that started **strictly before** it and already ended; a tied start is never acknowledged by that Close |
| L1 the app version was a lower bound only | The server accepts exactly the current app (`RegisterApp.Current` 13): an older one is refused `app_out_of_date`, a newer or unknown one `app_not_supported`; either stays on the tablet. Tested with 11, 12 and 14 |
| Checklist: the QM's comparison list could not be read once the register was switched off | The cutover checklist secures the QM's list (the server's rows) **after the last punch and before** the register is switched off (new step 2); the reconciliation (step 5) compares against it |

**Trial cases added or rewritten (`TABLET_TRIAL.md`):** T27c (rewritten: the scripts or the page do not arrive, the old worker's saved page and scripts, the complete bundle, an offline reload, a next version that does not download), T27d (on two tablets, with an offline reload), T27e (entries saved by B11 and then by B12), T27f (a B11 form left open), T28f (a Close receipt for another day and shift), T28g (the tablet cannot record the server's answer).

**Upgrade:** no schema change (`db/19` and `db/15` as for B11). The register app is `app` 13 (`RegisterApp.Current`, exact). App version `B13 · qr-register-v14`; tablet database version 6. Follow the B13 cutover checklist in `TABLET_TRIAL.md`.

## Stage B14 (Astra's B13 review)

The proposed next rounds are in the [defect punching plan](BOOKING_ROUND_PLAN.md). It maps the six booking sheets and identifies the decisions for the plant reviewer and plant Quality.

| Finding | Fix |
|---|---|
| H1 a Close whose answer was lost, retried after the operator moved to another shop, was sent again for the new shop under the old number; the refusal then erased the mark while the first Close's outcome was unknown | An earlier Close is sent again under its number **only when it is the same Close**: the same shop, day, shift and stint. Any other (another shop, a stint since started again, a mark kept from before B13 without its shop) is **settled by its number with its own stored details**; its outcome is said (*An earlier Close on this tablet (day, shift) was settled: it was done / not done and cancelled*), and the current shift stays open until *Close my shift* is pressed again (a new Close, new number). Not seen yet: *no answer yet*, the mark stays, nothing is sent for the new shift. A resumed Close that is refused is settled by its number with cancel, so its mark goes only when its outcome is known |
| H2 the worker reported 14 of 14 files with an empty-body 200 | Every file of the offline app is checked against a **SHA-256 content hash** written into `sw.js` when the release is built (`tools/register/bundle.js --write`; `--check` fails a build whose hashes are stale and runs before the walkthrough). A file that is empty, cut off, of another version or answered with an error stops the install: nothing of that version is kept and the tablet keeps the version it had. The file and the reason are recorded (cache `qr-status`), told to the open page, and shown on *This tablet* (*Last offline update: Did not finish: version B14, file b14/register.js (it is not the file of this version)*). *Repair the offline app* downloads the bundle again, checks it the same way and saves it only when every file passes; it never touches the saved entries (IndexedDB). The cache name carries the bundle's id, so changed content is a new version. Scripts moved to `register/b14/`; B13's script names now get the guard (`stale.js`) |
| M1 a wholly cached older app could still close a stint | `shift/start` and `shifts/close` carry `app`; an operator’s shift start or **any new** operator or reviewer Close from an older app (or none) is `409 app_out_of_date`, any other version `409 app_not_supported`, and nothing changes (*This screen is an older version of the register, so nothing was changed. Reload the register…*). A repeat of a Close that was already done is still answered, and `shifts/close/{id}/settle` takes no version, so an earlier Close is always settled by its number |
| M2 the install stalled behind a proxy allowing few HTTP/1.1 connections | The worker downloads the files **one at a time** and reads and checks each body as it arrives (the walkthrough measures at most one download in flight) |
| M3 an upgrade blocked by another window left *This tablet* waiting | The queue's upgrade waits at most **4 s** for another window; then the register shows *This version of the register cannot open the entries saved on this tablet yet…* with what to do: close every other tab or window of the register, close and reopen the register, try again, and **do not clear the browser's data for this site**. Only one upgrade request is kept while it waits, so nothing queues behind it; the version probe answers within 3 s; *This tablet* says *Not open yet: another window of the register is holding them*. When the other window lets go the queue opens on its own and the note goes |
| M4 a save that found an unrecorded Close outcome said "the server could not be reached" | The save says what the server did (*says your Close of this shift was done* / *was cancelled*) and that the tablet could not record it; the values stay in the form and the person is sent to *Check the Close*. An answer about another Close says so too |
| L1 *Check · Yes: … (13 of 14 files)* | *Yes: version B14 is kept on this tablet, all 14 files checked* only when every file is present and matches its hash; otherwise *Offline app incomplete — 13 of 14 files saved · missing or damaged: b14/i18n.js*, never "Yes" |

**Trial cases added (`TABLET_TRIAL.md`):** T27g (an interrupted cold install through the plant proxy, an empty file, a proxy's stale copy, repair, an offline reload, a damaged saved file), T27h (an upgrade held by another window), T28h (a lost Close followed by a shop change), T28i (a save that finds an unrecorded Close outcome), T28j (a wholly cached older app presses Close).

**Follow-up to the B14 review.** A controlled page verifies every shell response, including home-page aliases and online recovery. A failed worker-only update preserves the active bundle. The worker sets the served media type from the checked file's extension. If a critical file is unavailable offline, reconnect and use the bilingual retry link. A database open queued behind another upgrade also shows the waiting notice. Close receipts retain their number on an unconfirmed success; the banner and save messages identify the original shop-shift. Every new QM or operator Close checks the app version. A historical operator replay and settlement remain available across upgrades.

**Upgrade:** no schema change (`db/19` and `db/15` as for B11). The register app is `app` 14 (`RegisterApp.Current`, exact, now also on shift start and Close). App version `B14 · qr-register-v15`; tablet database version 7 (every entry left by versions 1–6 is held for checking). Run `node tools/register/bundle.js --check --wwwroot "<extracted API>/wwwroot"` on the extracted release before installing. Follow the B14 cutover checklist in `TABLET_TRIAL.md`.

## Round R55 (the plant's replies of 7 Dec, the plant reviewer's feedback, Astra's outline)

The plant's decisions, the placeholders and the 22 open questions (each with *My assumption for now*) are in [PLANT_DECISIONS_R55.md](PLANT_DECISIONS_R55.md). That file also holds the requirement → implementation → test table. The plant's replies and worksheets stay outside Git; only the confirmed business rules are summarised there.

**Two-level review (`Register:ApprovalLevels` = 2, needs `db/20`).** With 1 (legacy, used by the earlier test servers and walkthrough) the earlier one-level review is unchanged.

| Role (plant name) | Register role | What changes |
|---|---|---|
| Maker: Process Engineer | operator | Date and shift come from the clock and the shift calendar. No wheel reference. The field reads *Operation*. A reject found at PT or FI records the **casting date and shift** and no machine. *Save and book the next* clears the form only after the entry is saved on the tablet. *My bookings: summary* shows Date, Model, Booking, Qty and State |
| Verifier: Section Incharge | QM (first level) | *To verify* opens a **summary** by Date, Shift, Station, Model and Defect with Qty and the number of bookings, with filters (shop, from, to, state, model, defect). Each row opens to its single entries. Each entry gets **Correct Entry** (decision `Verify`, state `Verified`) or **Wrong Entry** with a reason (`WrongDefect`, `WrongQuantity`, `WrongModel`, `WrongStage`, `WrongDateShift`, `Other` with a note). A wrong entry goes back to its maker **on its own**; the rest of the row is untouched. Group confirm is shown in the rehearsal only |
| Approver: HOD | PQM | *To approve* shows only `Verified` entries. Approve or Return for the exact verified version. The person who verified an entry cannot approve it (API and database). Amendments skip verification and wait under the summary |
| Management | read-only | *The three figures* card on the morning report: rejected wheels approved, rejected wheels awaiting sign-off, and rework operations approved. Warm-up and setting wheels, RCM operations and what waits to be verified, approved or corrected are shown on a line below |

Three separate decisions are kept per version (`Verify`, `Approve` and `Return`), one of each kind at most (`db/20` unique index). The payload adds `castingShift`; a null field is not written, so the content hashes of earlier entries do not change.

**Shifts.** The plant runs two 12-hour shifts, S1 and S2 (the plant reviewer, 7 Dec: A, B and C are 8-hour shifts; S2 runs overnight like C). `db/21_shifts_s1_s2_TEMPLATE.sql` holds them with **placeholder** times S1 06:00–18:00 and S2 18:00–06:00. It is not run by any install step.

**Worked example.** [WORKED_WHEEL.md](WORKED_WHEEL.md): *PT → FI · one wheel, two welds*. The rehearsal screens are in `tools/register/booking-preview/`, and the round plan is in [BOOKING_ROUND_PLAN.md](BOOKING_ROUND_PLAN.md).

**Upgrade:** run `db/20` after `db/19`, then `db/15` again ([DATABASE_RUNBOOK.md](../DATABASE_RUNBOOK.md)). The readiness `register` check reports `qa.RegisterDecisions ReasonCode (db/20)` until it has run. The app version is unchanged (`app` 14). The offline bundle hashes are rewritten (`tools/register/bundle.js --write`).

**Not done (plant decisions):** whether the HOD approves summary rows or single entries; a Hold state; group verify on the live screens; Post Ops booking; switching S1/S2 on. See questions 1–22.

## Round R56 (Astra's review of R55)

Astra's verdict on R55: fit for an isolated synthetic rehearsal; plant-server install, parallel run and live capture stay on hold. R56 fixes the five High, three Medium and one Low finding. Each has a server test (`RegisterR56Tests`) or a screen check (`tools/register/e2e/r56_workflow.js`) that fails on R55 and passes on R56.

| Finding | Fix | Test |
|---|---|---|
| H1: a reviewer could not see what they signed ("Production count × 1" for a count of 247) | The verifier's and the HOD's drill-down shows the version's own contents, written by the same `describe` used everywhere else (count, machine, model and die, casting date and shift, "no rejects confirmed", remarks). The Wrong Entry, Return and Approve dialogs repeat it with the version number | `signedContents` |
| H2: a booking on the wrong station, day or shift could not be put right (Correct cannot change them) | New `POST submissions/{id}/rebook`: the maker books a **returned** entry again at the right station, day or shift. The station, day and shift of an entry never change, so the server writes a **new** entry (state `Submitted`, through verification and approval like any other) and closes the original with the maker's own `Void` decision naming the new entry ("Rebooked at …"). Both are written in one transaction under the target shift's lock. The original keeps its versions and decisions and reads "Rebooked as a new entry". The new number comes from the tablet, so a retry after a lost answer gets the same entry. No stint is needed in the target shift; every other rule of a new entry applies, and a closed target shift is refused. Screen: *Wrong station, day or shift?* on a returned booking | `R56_H2_…` (2), `rebook` |
| H3: a pending reversal or amendment inflated "awaiting sign-off" | The approved figure changes only when the HOD approves an adjustment. Awaiting figures count new bookings only. `adjustmentsAwaitingApproval` is a separate figure, shown under *The three figures* | `R56_H3_…`, `adjustments` |
| H4: the HOD could miss an amendment (oldest 1000 read, then filtered in the browser; the summary capped before excluding amendments) | `submissions` and `submissions/counts` take `amendments=true|false`, applied in SQL before the limit; `submissions` also takes `skip` for pages. The HOD's queue reads its own count and pages of 200. The summary leaves amendments out in SQL before its cap and returns `total` | `R56_H4_…` (1000 older bookings), `amendmentQueue` |
| H5: verifier ≠ approver was not enforced by the database | `db/20` adds trigger `qa.TR_RegisterDecisions_Signers`: a `Verify` or `Approve` by the maker or by anyone who submitted a version is refused (51905), and so is an `Approve` and `Verify` of one version by the same person (51906). Readiness reports the trigger if it is missing | `R56_H5_…` (direct SQL inserts) |
| M1: PT/FI casting date and shift | Two-level mode: required on the server too (`casting_required`), on submit and on correction. Any mode: the casting shift must be a defined shift (`casting_shift_unknown`) and the casting date not after the day found (`casting_after_detection`). Screen: a correction of a PT/FI reject booked against a machine keeps the machine | `R56_M1_…` (2), `machineKept` |
| M2: a model or defect filter left from another day hid every booking under "All models" | A filter value not among the new summary's options is dropped | `filterReset` |
| M3: `db/19` after `db/20` brought back the old index; `db/20` could stop half-way | `db/19` does not create `UX_RegisterDecisions_Version` once `UX_RegisterDecisions_VersionDecision` exists. `db/20` checks the data first (50021 duplicate decisions, 50022 unknown status, 50023 unknown decision) in the same batch as the change, and makes the change in one transaction | `R56_M3_…` (scratch database: drift stops cleanly, then 19→20→19→20 over verified and approved data) |
| L1: "Correction sent for approval" in two-level mode | "Correction sent for verification." for an ordinary booking | `correctionToast` |

**Upgrade:** run `db/20` again (it adds the trigger; safe to run again), then `db/15`. No new table or column. The app version is unchanged (`app` 14); the offline bundle hashes are rewritten.

## Round R57 (Astra's review of R56)

Astra's verdict on R56: fit for an isolated synthetic rehearsal and a supervised diagnostic tablet trial; plant-server install, parallel run and live capture stay on hold. R57 fixes the three High, six Medium and one Low finding. Each has a server test (`RegisterR57Tests`) or a screen check (`tools/register/e2e/r57_workflow.js`) that fails on R56 and passes on R57. Rebooking stays with the original maker, as Astra recommends.

| Finding | Fix | Test |
|---|---|---|
| H1: a rebook retry could confirm the wrong destination | The new entry number is bound to its request: the original, the version it was made from, the target station, day and shift, and the payload (its signature hash). The same request again returns the stored entry. A changed request under that number is refused `409 rebook_differs` with where the entry already is (station, day, shift, entry). A second rebook of an original already rebooked under another number is `409 already_rebooked`, also with the place. The tablet keeps an unanswered request (number, place, values, note) in its storage until the server answers it, also across a reload. The booking shows "got no answer"; pressing *Wrong station, day or shift?* offers that same place and sends the same request again. The confirmation is built from the server's receipt, never from what was asked | `R57_H1_…`, `rebookLost`, `rebookDiffers` |
| H2: the rebook dialog could not move a reject to another kind of station (MC→PT) | Rebook is now two steps. First the place (station, day, shift). Then the **target station's own form** opens, with the values that fit there. Quantity, model and die are kept. A machine not at the target, a defect not in the target's list, and a category the target does not book are asked again. PT/FI ask for the casting date and shift and book no machine. Same checks as any booking at that station | `rebookToPt` |
| H3: a booking returned after handover disappeared from the maker's screen | *Returned to me* lists every returned booking of the signed-in maker (`submissions?status=Returned&order=oldest`, the server lists only their own). It shows on Start (no shift open) and under the active shift (bookings of other days and shifts). Each booking can be corrected or booked again from there without starting the old shift again. A station no longer assigned says so | `R57_H3_…`, `returnedToMe` |
| M1: HOD amendment pages by position skipped an entry when one on an earlier page was decided | `submissions` takes `afterAt` and `afterId`: the page follows the last entry shown by (`CreatedAt`, `SubmissionId`). The HOD's queue uses it (Previous and Next); `skip` is no longer used by the screens | `R57_M1_…`, `amendCursor` |
| M2: booking 2001 of one day could not be reached in the summary | `review/summary` takes `shift` (filtered in SQL) and `afterAt`/`afterId`. A capped page returns `nextAt`, `nextId`, `total` and `before`. The screen shows "Showing bookings X–Y of Z" with Previous and Next, and a Shift filter. The model and defect filters apply to the page shown, and the screen says so | `R57_M2_…` (2000 older bookings), `summaryPages` |
| M3: the morning figures could leave out a wheel being approved between two reads | The register stamp is read before and after all the figures. If it moved, the report reads them again, up to three times. If it never settles, the report is marked provisional with a refresh note. A test hook pauses between the reads and approves an entry there | `R57_M3_…` |
| M4: the handover counted a pending adjustment as "awaiting verification" | Same classification as the morning screen. With two levels, amendments and reversals are "awaiting the HOD's approval"; only ordinary bookings are "awaiting verification" | `R57_M4_…` |
| M5: `db/20` accepted stored signer conflicts; readiness did not see a disabled trigger | Preflight 50024 lists the entries where a stored `Verify`/`Approve` is by the maker, by a version's submitter, or by someone who also made the other decision on that version. `db/20` enables the trigger and adds the filtered unique index `UX_RegisterDecisions_Signer` (`SubmissionId, VersionNo, DecidedBy` where `Decision IN ('Verify','Approve')`). It rebuilds `UX_RegisterDecisions_VersionDecision` if its shape is wrong. Readiness reports a missing or disabled trigger, a missing signer index, and a version index with the wrong keys or filter | `R57_M5_…` (scratch database) |
| M6: a 500-character rebook note overflowed the Void note column | The note is checked once (`note_too_long`, 500). It is stored on the new entry's version only. The original's `Void` reads "Rebooked at {place}." | `R57_H1_…` |
| L1: the reviewer's card showed the remark twice | Shown once | `remarkOnce` |

**Upgrade:** run `db/20` again (it adds the signer index and enables the trigger; safe to run again), then `db/15`. If it stops with 50024, nothing was changed: resolve the listed entries with the database owner first. No new table or column. The app version is unchanged (`app` 14); the offline bundle hashes are rewritten.

## Round R58 (Astra's review of R57)

Astra's verdict on R57: fit for a synthetic two-level rehearsal and a supervised synthetic tablet trial; plant-server install, parallel run and live capture stay on hold. R58 fixes the five High, seven Medium and one Low finding. Each has a server test (`RegisterR58Tests`) or a screen check (`tools/register/e2e/r58_workflow.js`). The server tests fail on R57's server code and the screen checks fail on R57's screens (`c3fe78c`); all pass on R58. One caveat: `R58_M4` drives the race through a test hook that R57 does not have, so on R57 it fails for want of the hook rather than by showing the wrong replay.

| Finding | Fix | Test |
|---|---|---|
| H1: a kept rebook request could be sent again after the booking changed | The kept request holds the version it was made from (`expectedVersion`) and sends it. When the booking is now at another version, *Wrong station, day or shift?* shows "This booking changed": the request's version and quantity beside the booking's current version and quantity. It offers only *Start again from this booking*, which opens the dialog with the current values; nothing is sent until *Book again* is pressed | `versionChanged` |
| H2: a kept request was dropped when the booking left the returned list | The request stays on the tablet until a receipt matches it: the same entry number, made by this maker, at the place asked, with the same first-version values and note. A receipt that does not match keeps the request and says so. *Check rebook* asks the server: the original is read; still returned at the request's version means not booked yet ("send the same request again"); returned at another version means it can never be booked; closed and linked to this request's number means that entry is read and checked like a receipt; closed otherwise means it can no longer be booked. Without an answer the request stays | `receiptCheck` |
| H3: rebooking to a station that books several categories picked one | When the target station books the defect under more than one category, the form asks for it ("Choose what was rejected…") and *Book again* needs a choice. The die is kept. A category is filled in only when the target books exactly one | `categoryAsked` |
| H4: *Returned to me* could show a booking twice and stopped at one page | The list leaves out the entries actually shown under the shift (by their ids, not by day and shift). It has its own pages: *Show more returned bookings* reads the next page after the last one shown (`afterAt`, `afterId`) | `returnedPaged` |
| H5: a covering QM's covered shifts were applied after the limit | The cover condition is part of the SQL filter (`ShiftCovers` subquery), before order, count and limit; the list and counts no longer add covered shops afterwards | `R58_H5_…` (2001 bookings before the covered one) |
| M1: the request was sent even when the tablet could not keep it | The request is written to storage and read back before anything is sent. If either fails: "Not sent: this tablet could not keep the request…", and nothing goes to the server | `storageFails` |
| M2: a late rebook answer took the maker away from the form they had moved to | The answer navigates only if the rebook form is still on screen; otherwise the returned list is read again in place. The correction screen does the same | `lateAnswer` |
| M3: the target station's machines came from today's roster | `GET stations/{code}/machines?date=&shift=` gives the station's machines in service on the booking's own day and shift. The form opens with those; if they cannot be read the form does not open | `R58_M3_…`, `backdatedRoster` |
| M4: a rebook that lost a race could not be replayed, and the note was not compared | One replay rule (version, place, payload hash and the normalized note: trimmed, blank as none) is used before the lock and again after a race is lost: the winner's entry is read and, if it matches, returned as the answer. A changed or missing note is `rebook_differs` | `R58_M4_…` (race through a test hook) |
| M5: work that entered behind a later page was not shown | `review/summary` answers `readAt`. A later page sends the first page's time as `since`; the answer's `arrivedBehind` counts bookings decided or submitted since then that sit before the cursor. The screen shows "New work arrived on an earlier page (N)" with *Refresh from the first page*. The HOD's amendment pages do the same through `submissions/counts` (`enteredSince`, `upToAt`, `upToId`) | `R58_M5_…`, `arrivedBehind` |
| M6: readiness accepted a signer index by name | Readiness checks the index's keys in order (`SubmissionId, VersionNo, DecidedBy`), its filter (Verify and Approve, in any of the four equivalent spellings) and that it is enabled; the version-decision index must be enabled too. `db/20` rebuilds a wrong or disabled index in its transaction with the same checks. The API login reads the filter only with `VIEW DEFINITION` on `qa.RegisterDecisions`, which `db/15` now grants (that table only); without it readiness reports the index | `R58_M6_…` (wrong keys, Approve-only filter, disabled; checked as a user with and without `VIEW DEFINITION`) |
| M7: a maker could correct a booking at a station no longer assigned | The server refuses `403 station_not_assigned`; the screen says so on the booking and offers no Correct | `R58_M7_…` |
| L1: one-level mode said "goes to verification" | "goes for approval" in the dialog and the confirmation | `oneLevelWords` |

**Upgrade:** run `db/20` again (it rebuilds a wrong or disabled signer index; safe to run again), then `db/15` (adds `VIEW DEFINITION` on `qa.RegisterDecisions`). No new table or column. The app version is unchanged (`app` 14); the offline bundle hashes are rewritten.

## Round R59 (Astra's review of R58, the revised sheets and the rework matrix)

Release position at the start of R59: the isolated synthetic rehearsal and the supervised diagnostic tablet trial may proceed; plant-server installation, parallel running and live capture stay on hold. R59 comes in three reviewable parts. **Part 1** fixes what R58 left in rebooking, recovery, the reviewer queues and database readiness. Server tests are `RegisterR59Tests`; screen checks are `tools/register/e2e/r59_workflow.js`. The R57 and R58 checks were updated where they read the old single-map storage.

| Finding | Implementation | Test | Result |
|---|---|---|---|
| A request kept by R57 has no source version, and R58 gave it the version on screen | Such a request is "version unknown". It is never sent. *Wrong station, day or shift?* and *Check rebook* show its saved quantity beside the booking's current version and quantity, and offer only *Start again from this booking*, which opens with the current values. The server is asked about the original and any linked replacement; a Void link to the request's number with a matching replacement settles it | `legacyUnknown`: R57 record for quantity 4; the booking is now at version 2 with quantity 7; a reload follows. Nothing sends 4, and starting again opens 7 | pass |
| A lookup accepted any answer | The original must be this booking (id), this maker's and the request's kind, with a version. Confirming needs the maker's Void naming the request's number, at the request's version, and a replacement with that number made by this maker. An empty `200 {}`, another maker's or an unrelated original or replacement, or a failed read keep the request ("the server's answer was not about this booking…") | `lookupGuards` (six cases kept, one settled) | pass |
| Two tabs overwrote one map | One storage record per request: `rjwl.register.rb2.<server>.<maker>.<original>`, written under one Web Lock, with an immutable request id (the new entry number) and a revision. A completion removes the record only while it is still the request and revision it settled. Records in the R57/R58 map are moved over and leave the old map only when their record reads back. **Pending rebooks** lists every kept request on its own, whether or not its booking is in *Returned to me*, and survives sign-out, a shift change and an upgrade | `twoTabs` (A's check held, B keeps a newer request, A's answer settles nothing of B's; two originals settle independently), `reloadMidSend` (reload between the durable write and the answer: listed, not resent on its own, sent again only on purpose), `storageFails` (R58: a failed write sends nothing) | pass |
| Receipts were compared loosely, and differently later | One comparison for the immediate answer and every later check: number, kind, maker, station, day, shift, every first-version payload field in both directions, and the note. Missing, `null` and text empty after trimming are equivalent; text is trimmed with runs of white space as one; numbers and true/false compare by value and type. Not compared: the server's own fields (status, times, decisions, later versions, shop). A receipt that differs keeps the request; when the server holds the number with other values, the request stays in view, marked, until the maker confirms *I have checked that entry* | `receiptRules`: an unrequested remark, a changed quantity, a removed field and another kind do not confirm; a blank note and an explicit empty field do; the conflict stays visible | pass |
| A replay could read an inconsistent original/replacement pair | When the replacement exists, the original is read again before the replay rule; the rule runs before any conflict, also after a competitor commits between the two reads. The atomic insert and the conditional Void are unchanged | `R59_P1_…`: the competitor commits through a hook between the reads. An identical request gets the same stored receipt, a changed one gets `rebook_differs`, and exactly one live replacement remains | pass |
| Late answers moved the screen | Roster reads, *Check rebook*, resends and corrections are bound to the screen and visit that asked. Their storage is settled in the background (the sweep of kept requests no longer holds up the list), and they navigate only while that screen is current | `lateAnswers`: held roster and held check; another form with 17 stays. R58 `lateAnswer` also passes | pass |
| Correction and rebook targets used different rules | A correction uses the screen's rule exactly: an active station, assigned to the maker, in a shop assigned to them (`403 station_not_assigned`). A retired model or die stays on the entry as history, and a correction must name one in service ("This die (cavity) is retired") | `R59_E1_…` (shop removed while the correction is open; retired die), `R59_E2_…` (a backdated rebook across a machine move is checked against that day's station) | pass |
| Earlier-page warning decided by the clock | `db/22` adds `RowVer rowversion` and `RowVerNum` to `qa.RegisterSubmissions`. The summary takes `MIN_ACTIVE_ROWVERSION()` **before** reading page one and returns it as `watermark`. A later page sends `fromWatermark`, and the server lists the bookings at or before the cursor that changed at or after it (`arrivedBehind`, `behind` with number and version, at most 200). The screen leaves out those it already showed at that version. The HOD's amendment pages use `submissions/behind` the same way. When the check cannot be made, the screen says "Earlier pages could not be checked…" with **Retry**, never "nothing arrived" | `R59_Q1_…`: a booking committed before page one's read but visible only afterwards is reported; one visible on page one with the read's timestamp is not; the old clock rule gives the wrong item. `pagesUnchecked`, and R58 `arrivedBehind` on watermarks | pass |
| Cover filter for another shop's night shift | Unchanged R58 SQL filter. Now tested for a supervisor covering only shift B (night) of another shop, on the last covered day: list, counts and summary agree, and the day after the cover is refused | `R59_Q2_…` | pass |
| Signer index check accepted lookalikes | `db/20`, readiness and `db/20`'s final message share one check for both indexes: enabled, unique, ordered keys (descending keys are reported), and the exact filter. The filter is compared after removing spaces, tabs, line breaks and brackets **outside** the quoted values, with exactly two quoted literals `N'Verify'` and `N'Approve'`. So `N'Ver ify'` does not pass. `VIEW DEFINITION` stays scoped to `qa.RegisterDecisions` | `R59_S1_…` on a scratch database: fresh install, rerun (the index is kept: fill factor unchanged), drift (`N'Ver ify'`, `N'App rove'`, `VersionNo DESC`) reported and repaired | pass |

**Upgrade (part 1):** run `db/20` again, then the new `db/22_upgrade_master_register_r59.sql`, then `db/15`. `db/22` is safe to run again; it stops with 50031 if `db/19` or `db/20` has not run. Readiness reports `qa.RegisterSubmissions RowVerNum (db/22)` until it has run.

### R59 part 2: six booking points, the revised rejection sheets and the rework matrix

The plant's workbooks of 8 Dec define **six booking points**. The register now books, reviews and reports by them:

| Point | Sheet | Stage and categories | Reviewed in | Rework group |
|---|---|---|---|---|
| 1 | GDC | GDC: Warm-Up, casting defects | GDC+PO | 1–2 (`G12`) |
| 2 | Post Operations | PO: casting defects (no Warm-Up, no machine) | GDC+PO | 1–2 (`G12`) |
| 3A | Machining MR | MC: MR, SETTING | MR+CRAM | 3A (`G3A`) |
| 3B | Machining CRAM | MC: CRAM (Air Leakage here) | MR+CRAM | 3B–4 (`G3B4`) |
| 4 | PT CRAM | PT: CRAM (Porosity here; casting day and shift, no machine) | PT+FI | 3B–4 (`G3B4`) |
| 5 | FI CRAM | FI: CRAM (Paint Peel Off, Over DFT here; casting day and shift) | PT+FI | 5 (`G5`) |

The table is configuration (`BookingPoints`, sent with the context as `layout`). `BookingPointRules.Problems` refuses a table with a point listed twice, an unknown stage or group, or a stage and category booked at two points.

| Workbook requirement | Implementation | Test | Result |
|---|---|---|---|
| A distinct Post Operations booking point | `db/22` adds station `PO-INSP` (stage `PO`, kinds Rejection, Rework, Transfer) with its own list. Warm-Up is refused there; no machine | `A2_warm_up_only_at_GDC_…`, `R59_B3_…`, r59_screens (Warm-Up at PO refused) | pass |
| Each reject belongs to exactly one booking point | The server derives the point from stage and category and refuses a different one (`A MR reject at MC is booked at booking point 3A, not 3B`) | `A4_every_reject_has_one_booking_point` (10 cases), `R59_B1_…` | pass |
| Stage-specific CRAM defects | Air Leakage only at MC (3B); Porosity only at PT (4), retired from MC; Paint Peel Off and Over DFT only at FI (5). A retired option is refused by name ("was retired from the …") | `A5_stage_specific_CRAM_defects_…`, catalogue asserts in `RegisterTests`, `R59_B1_…`, r59_screens (Air Leakage at PT refused) | pass |
| Rework matrix: group → operation → phenomenon, with local numbering | `qa.RegisterDefects` rows `ReworkOperation` and `ReworkCause` per group, `OptionNo` restarting in each group and each operation, a `StableKey`, `CatalogueVersion`. The server checks point → group → operation → phenomenon, the count of operations (1 or more) and the work location. The screen offers only the station's groups, then that group's numbered operations, then their phenomena | `A6_every_allowed_rework_pair_…` (67 pairs and a disallowed pair per group), `R59_B1_…` (six refusals), r59_screens (cause picker) | pass |
| Rework counted in operations beside bookings | The rework report lists operations and bookings per point, operation and phenomenon, with its DPR column or "unmapped" | `A7_rework_counts_operations_…`, `R59_B2_…`, `R59_B4_…` | pass |
| Six revised rejection sheets | `GET sheets/views?from=&to=` (31 days at most; Quality Managers, Management and the administrator) returns the six views by model and cavity, the rework report and the bridge. The GDC printed Total leaves Warm-Up out (shown beside it); the MR Total leaves SETTING out (usage that adds 0, R59 revised). *Booking points* tab for Quality Managers (shop and plant) and Management | `A2_warm_up_3_and_casting_2_…`, `A8_MR_printed_Total_…`, `R59_B2_…`, r59_screens | pass |
| Cavity and shift kept apart; unreadable cavity explicit | `cavityUnreadable` is a state with no die, never inferred from the shift. A row "cavity cannot be read" on the sheet | `A3_…` (two tests), r59_screens (PO unreadable row) | pass |
| Incomplete ranges named | A range with waiting bookings, a removed source or an unmapped operation is `incomplete`. Each item is named once, with the right plural ("4 bookings awaiting approval", "1 booking returned to its maker") | `A11_an_incomplete_range_…`, `R59_B2_…`, r59_screens | pass |
| Bridge to the headline and the DPR | Separate lines for Warm-Up, GDC and PO casting defects, Setting, MR, CR, CRAM at MC/PT/FI, RCM and rework operations, each naming its DPR measure and whether it agrees | `R59_B2_…`, r59_screens | pass |
| Review by group | `review/summary` takes `reviewGroup` (`GDC+PO`, `MR+CRAM`, `PT+FI`); an unknown group is `400 review_group_invalid`. The verifier's screen has a *Review group* filter | `R59_B1_…`, r59_screens (MR+CRAM and GDC+PO screenshots) | pass |
| Historical compatibility | Stored bookings keep their stage, category and label. The DPR layout v1 keeps the machining headings; v2 uses the PT and FI lists. `db/22` retires exactly the options the stage rules remove | `A10_…` (two tests), walkthrough (286) | pass |
| A private approved catalogue | `tools/register/catalogue/catalogue_sql.js` turns a private JSON file into idempotent SQL; only the synthetic file and its SQL are in Git ([CATALOGUE.md](CATALOGUE.md)) | `R59_B3_…` (seed run twice, census unchanged), `A9_a_choice_retired_between_save_and_sync_…` | pass |

**Upgrade (part 2):** `db/22` (run again: it adds the PO station, the booking-point columns and the catalogue columns, and retires the moved options), then the plant's private catalogue SQL. On a test database, `db/seed/register_catalogue_synthetic.sql` instead.

### R59 part 3: Section 9 acceptance tests

| # | Acceptance test | Where | Result |
|---|---|---|---|
| 1 | Stage and role assignment; the night cover sees the exact list, count and summary | `A1_…`, `R59_B1_…` (summary by review group), `R59_Q2_…` (cover of another shop's night shift) | pass |
| 2 | Warm-Up 3 + casting 2 → GDC sheet shows 3 and 2, Total 2; no Warm-Up at PO | `A2_…` (two), r59_screens (real screens, two levels) | pass |
| 3 | Cavity apart from shift | `A3_…` (two) | pass |
| 4 | The 12 directed moves among GDC, MC, PT and FI, and PO and MR/CRAM | `A4_…` (server: one point per stage and category); `directedMoves` in `r59_workflow.js` runs the screen's own `fitFor` from `register.js` for all 12 moves, the PO moves, MR/CRAM and rework group moves | pass |
| 5 | Stage-specific defects; a rework phenomenon is not a reject choice | `A5_…`, `R59_B1_…`, r59_screens refusals | pass |
| 6 | Rework matrix: every pair, a disallowed pair per group, local numbering, client and server | `A6_…`, `R59_B1_…`, r59_screens (picker numbered 1–4, seven phenomena) | pass |
| 7 | Two operations · one booking → returned → corrected to one → verified → approved; report shows one; history kept | `R59_B4_…` (two levels; the HOD can approve neither before verification nor the returned version) | pass |
| 8 | Across shifts: S2 after midnight, G-shift verifier, HOD approves the exact version; shifts survive export | Partly. The exact-version approval: `R59_B4_…`, `RegisterVerificationTests`. The night-shift cover: `R59_Q2_…`. The production-day convention for night shifts (A/B/C) is in the walkthrough. **Not tested:** S1/S2 with the plant's times, since those are still a template (`db/21`) | partial |
| 9 | Catalogue change between save and sync; offline recovery | `A9_…` (a retired choice is named), recovery checks R55–R59 | pass |
| 10 | Historical compatibility | `A10_…` (two), walkthrough | pass |
| 11 | Incomplete reconciliation, then resolved | `A11_…`, `R59_B2_…`, r59_screens (incomplete with the count, then complete) | pass |
| 12 | Accessibility and language: roles in EN/HI at phone and tablet | axe on the new maker, verifier and management screens; Hindi for the *Booking points* view at phone width; `i18n_check.js` | pass |

`tools/register/e2e/r59_screens.js` runs after the walkthrough in `run.sh`. It restarts the API with `Register:ApprovalLevels = 2` on the same synthetic databases, then:
- books at all six points on its own synthetic model `SYN-MODEL-R59`, so the walkthrough's bookings on the same day do not disturb its totals;
- drives the maker's cause picker, the verifier's summary by review group, and the Section Incharge → HOD flow;
- checks the sheets;
- writes `r59_reconciliation.json` and `r59_screens.json`.

The decisions still open, with the plant's answers received after R59 was written, are in [DECISIONS_R59.md](DECISIONS_R59.md).

### R59 revised: the plant's answers of 7 Dec, built (brief of 8 Dec)

What each answer became, where it is enforced, its setting and its test are in [DECISIONS_R59.md](DECISIONS_R59.md), section D. The seven decisions the plant still has to make, and the register's behaviour until then, are in section C.

Acceptance test 8 (S1/S2 with the plant's times) is now covered by the shared resolver: unit `RegisterPlantShiftTests` checks 05:59/06:00, 17:59/18:00, midnight, 02:00 (S2 of the day before), month-end and year-end. The S1/S2 start date is still the plant's decision 1.

**Upgrade (revised round):**
1. Run `db/22` again. It widens `CK_RegisterDecisions_Decision` to accept `ReworkPass` and `ReworkFail`. Readiness reports `qa.RegisterDecisions CK_RegisterDecisions_Decision ReworkPass/ReworkFail (db/22)` until it has run. `db/20` run again accepts the two new decisions.
2. Settings, all off or empty unless set:
   - `Register:MonthEndLockDays`
   - `Register:ReciprocalCover:n:ShopA`, `:ShopB`, `:From`, `:To`
   - `Register:ShiftCutover`
   - `Register:HistoricalShifts` (R63; default `A,B,C`: the shifts of the schedule in force before the cutover)
   - `Register:CastingShiftsBeforeCutover` (R84; the casting shifts offered for a casting date before the cutover; default: `Register:HistoricalShifts`). A plant decision: confirm the historical casting schedule before installation
   - `Register:ShiftMap:<old shift>` = `S1` or `S2`
   - `Register:OneWheelPerPunch`, `Register:CavityRequired`, `Register:UnreadableCavityAllowed`, `Register:LeakNoRetest`

   A shift map entry that does not map an old shift to `S1` or `S2` stops the API at start-up, naming the entry.
3. S1/S2 itself: `db/21` at 06:00 on the agreed day, once the plant names it.

## Round R60 (Astra's review of R59 revised)

Astra found R59 revised fit for an isolated synthetic rehearsal and a supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold. R60 fixes the findings; what each became is in [DECISIONS_R59.md](DECISIONS_R59.md), section E.

| Finding | What R60 does | Test |
|---|---|---|
| H1 PASS and FAIL at the same moment | One result per version of a rework booking, whoever records it. `db/23` adds the unique index `UX_RegisterDecisions_OneOutcome`. The second press is refused (`outcome_recorded`) and shown the stored result | `R60_PASS_and_FAIL_pressed_at_once_…` (also a direct SQL insert, refused 2601/2627) |
| H2 result after approval | The Section Incharge records the first PASS/FAIL after the HOD has approved. The approval and the booked operations stay exactly as signed. `GET /api/register/submissions?awaitingOutcome=true` lists rework bookings with no result; the Section Incharge's screen shows that list (100 a page) | `R60_the_Section_Incharge_records_the_first_result_after_the_HOD_approved_…`, mocked `outcomeList` |
| H3 returned booking in a closed month | After the month-end lock the HOD corrects a returned booking, with a reason ("Correct after month-end"). Another HOD signs it; no Section Incharge verifies it, and the correcting HOD cannot sign it | `R60_after_month_end_the_HOD_corrects_a_returned_booking_…` |
| H3 amendment after the cutover | An approved booking of a switched-off A/B/C shift is amended under its own shift. A new booking under that shift is still refused | `R60_an_approved_booking_of_a_retired_shift_…` |
| H4 group number | `qa.RegisterDecisionGroups` (db/23) keeps each group decision: signer, decision, note and the exact entries with their versions. The same press again is answered from that record. Another note, version, set, signer or decision with that number is refused, and a signer who no longer reviews the shop is not shown the entries | `R60_a_group_number_is_answered_from_its_record_…` |
| H5 legacy exception | Correct and rebook keep the legacy (several-wheel, no-cavity) exception only for the same category. Setting usage cannot be turned into a several-wheel MR reject without a cavity | `R60_correct_and_rebook_cannot_turn_setting_usage_…`, unit `RegisterR60RuleTests` |
| H6 leak bookings in two shifts | The leak no-retest check takes a lock on the wheel number for any shift or station. Two bookings of one wheel at once book it once | `R60_two_leak_bookings_of_one_wheel_at_once_…` |
| H7 lost answer to a group decision | The screen keeps the group number until the server answers. After a lost answer or a reload it shows "Confirmation pending" and offers "Check the pending group". The same press is answered from the record | mocked `groupPending`, `groupRefused`; real API in `r59_screens.js` |
| M1 setting in the legacy reports | From `Reports:SettingNotRejectionFrom` (default 2026-12-07), machine-setting usage leaves every figure of `/api/reports` and is returned apart as `settingUsage`. Earlier days keep the 30 Nov treatment | `Setting_usage_on_and_after_the_plant_rule_date_…` |
| M2 large groups | A row of more than 200 bookings is offered as an explicit batch of 200 ("Correct Entry for the next 200 bookings", with the number that remain); each batch is its own group with its own number | mocked `groupBatches` |
| M3 cover end date | The shop picker drops a covered shop on the day after the cover ends | `R60_the_shop_picker_drops_a_covered_shop_…` |
| M4 reconciliation status | The sheet views report three checks apart (`stageSheets`, `leak`, `dprCoverage`). With the sheets agreeing but a leak difference or unmapped rework, the status is `awaiting_reconciliation`, not `complete` | unit `RegisterR59RuleTests`, `R59_B2`, `R59_B4` |
| M5 S1/S2 cutover | `db/21` checks its own times and order and the result (50210–50212, rolled back). The calendar cache expires at `Register:ShiftCutover`. After the cutover, readiness reports `shifts: not_s1_s2` (503) until `db/21` has run | `Db21_…`, `R60_readiness_reports_the_shift_calendar_not_ready_…`, unit `RegisterR60RuleTests` |
| L1 shift-map keys | Every `Register:ShiftMap` entry is kept and checked: a key that is not A, B or C (upper case), a blank value, or a value other than S1/S2 stops the API at start-up, naming the key. Nothing is dropped silently | unit `RegisterR60RuleTests` |
| L2 accessibility | axe runs on the open group Correct Entry, rework PASS and group approval dialogs at phone and tablet widths, and on the populated shift-map table at desktop and phone widths. The phone check found that tables scrolling sideways could not be reached from the keyboard; each scrolling table is now focusable and named by its card's heading | `r59_screens.js` |

**Upgrade (R60):**
1. Run `db/23` after `db/22`, then `db/15` again. Readiness reports `qa.RegisterDecisions UX_RegisterDecisions_OneOutcome (db/23)` until it has run. It stops with 50040 (db/22 not run) or 50041 (a version already carries two results) before any change.
2. Setting: `Reports:SettingNotRejectionFrom` (default `2026-12-07`).
3. `db/21` is still a template run only at the agreed cutover, on separate authorization.

**Known limits:** the legacy dashboard screens do not show `settingUsage` yet (the figures already leave it out). The entries drill-down of the legacy reports still lists setting entries. *(Both done in R61.)*

## Round R61 (Astra's review of R60, and the setting-usage figure on the old dashboard)

Astra found R60 fit for an isolated synthetic rehearsal and a supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold. R61 fixes the findings and, at the owner's request, shows the machine-setting usage figure on the old dashboard screens. What each finding became is in [DECISIONS_R59.md](DECISIONS_R59.md), section F.

| Finding | What R61 does | Test |
|---|---|---|
| Owner request: setting usage on the old dashboard | A "Machine setting usage (not a rejection)" tile beside the rejection figures: wheels, entries, shops and the rule date. "Show these entries" lists them on their own; "Back to the rejections" returns to the drill-down | `r61_usage_screens.js` (real API, the synthetic rows of `r61_usage_rows.sql`), screenshots `r61/90_r61_*`, `r61/91_r61_*` |
| M6 drill-down | The setting rule is applied in SQL before the drill-down limit, so usage can never fill a page and hide a rejection. `GET /api/reports/entries?settingUsage=true` lists usage alone, with the same filters, matching the figure | `R61_M6_drill_down_leaves_setting_usage_out_before_the_limit_…` |
| H1 group receipt | The server's group answer names its group number, decision and frozen membership (`members`); a group recorded for a signer who has since lost the shop answers `outOfScope: true` without entries. The tablet clears the pending group only on that receipt or on the register's own refusal; any other 200, 5xx, 401, 408, 429 or network failure keeps it | `R60_a_group_number_is_answered_…` (updated), mocked `receiptUnidentified`, `receiptOutOfScope`, `refusedReused`, `transientKept` |
| H2 two tabs | The pending slot is reserved under one Web Lock per signer before the send; a busy slot or a failed write sends nothing. Only the same signer and group clear it. Amendment decisions wait for (and send first) a pending group; unreadable storage decides nothing | mocked `tabsNoOverwrite`, `tabsNoCrossClear`, `storageWriteFails`, `amendmentWaits`, `amendmentUnreadable` |
| H3 second HOD | A month-end correction by an HOD waits for ANOTHER HOD (`awaiting: another_hod`). It is listed for the HODs (`status=Submitted&hodRoute=true`) with Approve and Return, left out of verification groups, and counted apart in the handover, the three figures and the morning report. The correction toast follows the server's state | `R61_H3_H4_…`, mocked `hodQueue` (two HODs) |
| H4 recorded route | The route is recorded on the version when it is made (`qa.RegisterVersions.Route`, db/24); a later role change of the correcting HOD does not change it | `R61_H3_H4_…` |
| H5 leak amendment | An amendment that moves a leak result to another wheel meets the no-retest rule for that wheel when made, and again under the wheel's lock when approved | `R61_H5_…` |
| H6 month-end lock in the write | Correction, rebook and submit check the month-end lock again inside the shift lock; a rebook already stored is still answered as stored | `R61_H6_…` (synthetic clock moved between the check and the write) |
| M1 one rework-result rule | One rule for the awaiting list and the write: a rework booking, not an amendment or reversal row, not reversed by an approved reversal | `R61_M1_…` |
| M2 awaiting-result pages | The Section Incharge's list pages with Next and Previous (oldest first, after the last booking shown) | mocked `outcomePaged` |
| M3 db/21 | Checks run before any change; the change is one transaction; a failure leaves rows, constraints and indexes as they were, also under a runner that carries on | `R61_M3_db21_…` |
| M4 cutover instant | Readiness and the calendar cache use the S1 start (06:00 plant time) of `Register:ShiftCutover`; a shift read that spans it is read again, not cached | `R61_M4_…`, unit `RegisterR61ReadinessTests` |
| M5 db/23 | Prerequisites, change and check in one batch; readiness and the repair check the index keys (`SubmissionId, VersionNo`, ascending) and its exact filter | `R61_M5_…` (8 wrong index forms, missing db/22 with a runner that carries on) |
| M7 retired shift window | A retired A/B/C shift keeps its historical hours (the calendar A, B and C formed) for the machine check of an amendment | unit `A_retired_A_B_C_shift_keeps_its_own_historical_window_…` |
| M8 group numbers before db/23 | db/24 reserves every group number named on decisions recorded before db/23 (`qa.RegisterReservedGroupIds`, append-only); such a number is refused for a new group | `R61_M8_…` |
| L1 / L2 | Scroll wrappers drawn later are regions named by their card's heading; `b14_recovery.js` runs R60 and R61 | mocked `summaryRegion`; `b14_recovery.js` |
| Note: setting date | A `Reports:SettingNotRejectionFrom` that is not `yyyy-MM-dd` stops start-up (absent or blank keeps 2026-12-07) | `R61_a_malformed_SettingNotRejectionFrom_…`, unit |

**Upgrade (R61):**
1. Run `db/24` after `db/23`, then `db/15` again. Readiness reports `qa.RegisterVersions Route CK_RegisterVersions_Route (db/24)` until it has run. It stops with 50240 before any change if 19, 20, 22 or 23 has not run.
2. `db/23` can be run again on a database where it has run: it keeps a correct index and repairs a wrong one.
3. `db/21` is still a template run only at the agreed cutover, on separate authorization.
4. Check `Reports:SettingNotRejectionFrom`: unset, or `yyyy-MM-dd`.

## Round R62 (Astra's review of R61)

Astra found R61 fit for the rehearsal and for a tablet trial on the isolated test instance. Plant-server installation, parallel running and live capture stay on hold. R62 fixes the findings. What each finding became is in [DECISIONS_R59.md](DECISIONS_R59.md), section G.

| Finding | What R62 does | Test |
|---|---|---|
| H1 group refusal | Every refusal of a group names its group (the last of `args` is `group:<number>`). The tablet clears a pending group only on a receipt or on a 4xx refusal (not 401, 408 or 429) that names it. A refusal is final: the server closes the number (`qa.RegisterReservedGroupIds`), so a late or repeated copy can never record it. The group record is read before the signer's role, so a recorded group is answered as recorded after a role change. `POST decisions/group/{groupId}/settle` answers `recorded` (with the receipt) or `not_recorded` (and closes the number) | `R62_H1_…`; mocked `h1_proxy403_keeps_slot`, `h1_marker_refusal_clears`, `h1_role_change_receipt` (the pending group shows on every screen, so a signer who lost the reviewer role can still check it) |
| H2 next person's session | The session is captured when the group is confirmed. A request bound to it is sent only while that very session is current, with its own token (checked again once the Web Lock is held). Another person's pending group stays in its signer's slot and is never shown or sent | mocked `h2_signer_change_during_lock` |
| H3 damaged pending record | The slot reads as empty, a group, or damaged. A damaged record is never overwritten and blocks that signer's decisions. If its group number can be read, "Check the damaged group" asks the settle endpoint; otherwise the signer checks with the HOD and may set it aside. The exact text is first copied aside and read back. Without Web Locks, groups are paused (single decisions still work) | mocked `h3_damaged_record_blocks_and_settles`, `h3_no_weblocks_pauses_group` |
| H4 group and amendments | A group refuses an amendment (`400 group_amendment`, the whole group, nothing recorded). An amendment is approved alone, where the leak no-retest check runs | `R62_H4_…` |
| H5 month-end in the write | The month-end lock is checked after the wheel and leak locks, at the time stamped on the version, for punch, correction and rebook. A write that crosses month-end while it waits is refused | `R62_H5_…` (synthetic clock moved at the wheel lock) |
| M1 dashboard detail race | Each request for the entries list is numbered; a late answer is drawn only if its number and list kind are still current | mocked `m1_dashboard_delayed_usage_rows` |
| M2 GDC view and CNC usage | Setting usage from the rule date on is shown only in views that include the shop it was booked in. The historical transfer of other shops' setting rows into a view's figures (counted in CR) applies only to production days before the rule, so a GDC-only view has no CNC usage after it | `R62_M2_…`; `R61_M6_…` updated |
| M3 reversal through amendments | A reversal is traced up the amendment chain to the original rework booking, however many amendments lie between. That booking leaves the awaiting-result list, and the result write refuses it | `R62_M3_…` |
| M4 corrected leak FAIL | The barred wheel is the one in the latest approved version of the booking; an approved reversal removes the bar. An approved correction moves the bar to the corrected wheel and frees the old one | `R62_M4_…` |
| M5 db/24 | The change, the check of the result and the SchemaVersions row are one transaction. Repairable drift is repaired first; anything else rolls back with 50242 and writes no row. Readiness also checks the route check's rule (`VIEW DEFINITION` on `qa.RegisterVersions`, db/15) | `R62_M5_…` (7 tests, 6 fail on R61's script); `R59_S1_…` extended |
| M6 retired shift hours | A retired A/B/C shift takes its hours from the schedule it belonged to, when that schedule can be established. Otherwise a machine booking on it is refused with `shift_hours_unknown` instead of getting a whole-day window | unit `R62_M6_…` |
| M7 HOD return | The HOD's return of a month-end correction requires and stores its reason code. Its status is "Returned to the HODs for correction (month closed)" (`awaiting: hod_correction`), not "Return to the maker" | `R62_M7_…`; mocked `m7_hod_return_label_and_reason` |
| L1 HOD queue | No Approve or Return for an HOD who made the booking or wrote any version of it; a note says which | mocked `l1_earlier_contributor_no_actions` |
| L2 exactly 100 | The HOD queue and the awaiting-result list ask for 101 rows and show 100; "more are waiting" only if the 101st came back | mocked `l2_exactly_100`; `r61` `outcomePaged` updated |

**Upgrade (R62):**
1. Run `db/24` again (it now checks its own result), then `db/15` again. db/15 grants `INSERT` on `qa.RegisterReservedGroupIds` and `VIEW DEFINITION` on `qa.RegisterVersions`; readiness reports both until it has run. Without the `INSERT` grant, a refused group answers 500.
2. If `db/24` stops with 50241 or 50242, nothing was changed: see the message and the script header.
3. A machine booking on a retired shift whose hours cannot be established is refused with `shift_hours_unknown`.
4. `db/21` is still a template, run only at the agreed cutover on separate authorization.

## Round R63 (Astra's review of R62)

Astra found R62 fit for the rehearsal (with one historical group included) and for a tablet trial on the isolated test instance. Plant-server installation, parallel running and live capture stay on hold. R63 fixes the findings. What each finding became is in [DECISIONS_R59.md](DECISIONS_R59.md), section H.

| Finding | What R63 does | Test |
|---|---|---|
| H1 historical group | A group number used on decisions recorded before db/23 is never answered "not recorded" (which would close the number and let the tablet clear a group that was in fact recorded). The settle, the lookup and a retry rebuild it from the decisions it tagged: when they establish one group of the signer, the receipt is answered (`historical: true`) and a retry of exactly that group is answered as recorded; otherwise the answer is `reconcile` and nothing is decided again | `R63_H1_…`; mocked `historical_recorded_clears` |
| H2 incomplete receipt | The tablet clears a pending group only on a receipt whose membership matches the group it sent, in full; an incomplete or different receipt keeps the record and says so | mocked `h2_incomplete_receipt_keeps_damaged`, `h2_entries_mismatch_keeps_pending`, `h2_valid_receipt_clears` |
| H3 another signer's damaged record | A damaged record is checked with the read-only lookup (`GET decisions/group/{id}`), which never closes the number: `open` keeps the record (a request on its way may still be recorded). A record of another signer ("Group record of another signer") is never sent, settled or looked up from this sign-in; it can be set aside only after its exact text is copied aside and read back | `R63_H3_…`; mocked `h3_owner_mismatch_no_settle`, `h3_damaged_uses_readonly_lookup`, `reconcile_keeps_copy` |
| H4 second leak amendment | A leak-test amendment is judged against the booking as it stands (its latest approved amendment), at submit and at approval; the booking's own chain is not an earlier test. A second amendment cannot put a result back on a wheel that has since failed | `R63_H4_…` |
| M1 damaged group number | A record that is valid JSON but whose group number is not a valid number is treated as damaged without a readable number: the signer checks with the HOD and may set it aside | mocked `m1_bad_guid_goes_damaged` |
| M2 usage list race | Each request of the usage list, including the retry after an unavailable shop, is numbered with its list kind; a late answer of another list is never drawn | mocked `m2_dashboard_usage_retry_race` |
| M3 reinstated rework | Whether a rework booking awaits its PASS/FAIL follows the last approved row below it: a later amendment after a reversal puts it back in the queue | `R63_M3_…` (approvals stamped at the same instant keep the order they were recorded in) |
| M4 db/24 literal | db/24 and readiness compare the route check with the text SQL Server keeps, exactly (binary collation, no spaces removed): `N'Hod Resolution'` is another rule, replaced and reported | `R63_M4_…` |
| M5 historical schedule | The schedule in force before the cutover is named (`Register:HistoricalShifts`, default `A,B,C`), not inferred from distinct start times. It applies only to dates before `Register:ShiftCutover` | unit `R63_M5_…`; unit `R62_M6_…` updated |
| M6 PT/FI without a machine | A PT or FI rejection booked without a machine needs no shift hours and is not refused with `shift_hours_unknown`. The refusal now carries the shift and the date, so the tablet shows it in Hindi too | `R63_M6_…` |
| M7 leak chain depth | The chain of amendments is read to its end (no 64-level cut) | `R63_M7_…` (70 levels) |
| L1 "Returned to me" | The maker's count leaves out returns owned by the HODs (month-end corrections) | mocked `l1_returned_to_hods_heading` |
| L2 HOD return note | The API requires the note on another HOD's return for every reason, as the dialog does | `R63_L2_…`; mocked `l2_hod_return_needs_note` |

**Upgrade (R63):**
1. Run `db/24` again. It now replaces a route check whose literal differs in any way; readiness reports one until it has run.
2. If the shifts in force before the S1/S2 cutover were not `A`, `B` and `C`, set `Register:HistoricalShifts` (a comma list of their codes). Until the named shifts are all in the table with distinct start times, a machine booking on a retired shift is refused with `shift_hours_unknown`.
3. Groups recorded before db/23: the settle answers them from their decisions. A `reconcile` answer is for the HOD to check; nothing is decided again.
4. The HOD's return of a month-end correction needs a note for every reason, at the API as on the tablet.
5. Reload the register and the dashboard on each tablet (new service-worker versions).

## Round R64 (Astra's review of R63)

Astra found R63 fit for an isolated synthetic rehearsal and a supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold. R64 fixes the findings; what each became is in [DECISIONS_R59.md](DECISIONS_R59.md), section I.

| Finding | What R64 does | Test |
|---|---|---|
| H1 historical lookup | Decisions under one number establish one group only with the same complete note, the same decision time, one signer and decision, distinct entries, the count named and at most 200 (the batch limit since R59 revised). Two approvals whose notes differ after "(2 entries)", or the same note at two times, answer `reconcile`. Every historical answer carries `basis: decision_notes`; a new ordinary note in the group form is refused (`note_group_form`) | `R64_H1_…`; unit `RegisterR64HistoricalGroupTests` (8) |
| H2 lookup and retry agree | A retry under a number carrying the signer's own decisions, not exactly the group they establish, is refused `409 group_reconcile` (marked with the group). The tablet keeps the group number and membership and says that earlier decisions were found and the check made no new decision | `R64_H2_…`; `R63_H1_…` updated; mocked `h2_lookup_reconcile_keeps`, `h2_retry_group_reconcile_keeps` |
| H3 contradictory receipts | The tablet matches every field it can still read in a damaged record (decision, signer, id:version pairs, count) and, for a receipt in scope, finds the signed decision and version in each entry's history. `not_recorded`, `open` and `reconcile` are each accepted only in their exact shape; anything else keeps the record and the Check button | mocked `h3_contradictory_receipts_kept`, `h3_receipt_versions_checked`; `r63_workflow` case 881323 corrected |
| H4 reinstated production | The one-count rule resolves each count through its whole chain (as the posted figures do): 42 → approved reversal → approved amendment of the reversal stands, and a second count is refused at submit, correction and rebook | `R64_H4_…` |
| M1 quoted signer | A record cut off right after `"uid":"44"` names signer 44: the foreign-signer banner, no request | mocked `m1_quoted_owner_is_foreign` |
| M2 empty number | An all-zero group or member number is a damaged record (its text kept; no lookup, no send) | mocked `m2_empty_guid_damaged` |
| M3 correcting a leak amendment | A pending amendment A → B can be corrected back to A (its own booking's wheel); a correction onto another booking's failed wheel is still refused | `R64_M3_…` |
| M4 rework as amended | The awaiting-result list carries `effective` (the amendment in force: number, version, payload); the tablet shows it and sends `effectiveId`; a result naming another is `409 outcome_booking_changed` and the list is read again. Amendment approval and the result take one chain lock | `R64_M4_…`; `R63_M3_…` updated; mocked `m4_effective_rework_shown` |
| M5 exact route value | db/24's preflight (50241) and the route check compare `HodResolution` binary and by length; R61–R63's rule is replaced and reported by readiness | `R64_M5_…` (3 values); `R62_M5_…`, `R63_M4_…` updated |
| M6 fallback calendar | With the fallback calendar, a booking naming a machine is refused `shift_calendar_unavailable` (shift, date; Hindi on the tablet); one calendar read serves the check and the window; PT/FI without a machine is unchanged | `R64_M6_…` |

**Upgrade (R64):**
1. Run `db/24` again. It replaces the route check with the exact-value rule; it stops with 50241 (nothing changed) if a stored route is `HodResolution` only to a case-insensitive comparison or with spaces: settle those rows with the database owner first (query in the script header).
2. Reload the register on each tablet (new service-worker version). A rework PASS/FAIL from an older tablet is refused for an amended booking until it is reloaded.
3. Groups recorded before db/23 that were answered `recorded` by R63 from differing notes now answer `reconcile`: the HOD checks them against the review list.

## Round R65 (Astra's review of R64)

Astra found R64 fit for an isolated synthetic rehearsal and a supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold. R65 fixes the findings; what each became is in [DECISIONS_R59.md](DECISIONS_R59.md), section J. Before and after: `docs/evidence/register-b14/r65_before_after.txt`.

| Finding | What R65 does | Test |
|---|---|---|
| H1 late approval of a reinstatement | Approving a production amendment (not a reversal) takes the shop-shift lock new counts take and checks again for production recorded since on that machine, shift and die. If another count is in force, nothing is approved: `409 approval_production_clash` (Hindi on the tablet). 42 → reversal approved → reinstatement pending → new 42 approved → the reinstatement is refused; the total stays 42 | `R65_H1_…` (2: late approval, and a count booked while the approval waits on the lock) |
| H2 signer-matched receipt | The tablet accepts a group receipt (send, settle or lookup) only when every entry holds this group's decision at the member's version, signed by the pending record's signer, with the group note exactly as the server writes it; an out-of-scope receipt must carry no entries. Anything else keeps the record and the Check button | mocked `h2_receipt_needs_this_groups_decision`, `h2_lookup_needs_this_groups_decision` |
| H3 reconciliation completed | A pending group answered `reconcile` offers "Reconciliation completed" (after a confirmation). Under the slot lock the record is copied to the tablet's damaged-record archive with `disposition: reconciled by HOD` and the time, read back, and the slot is freed; nothing is decided. New decisions are then allowed | mocked `h3_reconciliation_completed` |
| H4 rework result binding | A PASS/FAIL names the amendment shown and its version (`effectiveId` + `effectiveVersion`; one without the other `400 outcome_effective_version`). The result stores that binding (db/25). A repeat is a replay only with the same signer, result and booking, and answers with the stored binding; otherwise `409 outcome_recorded` (args: result, bound number, bound version). A request for a booking no longer in force is `409 outcome_booking_changed` (args: shown number, shown version, in-force number, in-force version). The tablet re-reads the list on either | `R65_H4_…`; `R64_M4_…` updated; mocked `h4_effective_version_bound` (an amendment approved while the dialog is open), `approval_production_clash_said` |
| M1 receipt token parser | A damaged pending record is read only by complete JSON tokens (a number ends at `,` `}` or `]`, a string at its closing quote; a key repeated with another value is a contradiction), so `"uid":44 ` cut off names nobody. Each answer state carries only its own fields: `not_recorded` and `open` nothing more; `reconcile` `historical: true` and `basis: decision_notes`; `recorded` a basis only when historical | mocked `m1_complete_tokens_only` |
| M2 historical note grammar | Decisions recorded before db/23 establish a group only with exactly the writer's note: count without leading zeros (1–9999), "entry" for 1 and "entries" otherwise, the group's own note after ": ". Anything else answers `reconcile`. The tablet says a historical answer was found from the decision notes and is for the HOD to confirm against the review list, never "Confirmed" | unit `RegisterR65Tests` (12 cases); mocked `m2_historical_basis_shown` |
| M3 retryable calendar outage | A machine check that cannot be made because the shift table could not be read is `503 shift_calendar_unavailable`; the tablet keeps the entry (or the rebook) under its own number and sends it again; the same number books once | `R65_M3_M4_…`; `R64_M6_…` now expects 503; mocked `m3_shift_calendar_outbox_retry` ([503, 201]), `m3_shift_calendar_rebook_retry` ([503, 200]) |
| M4 stale calendar | A calendar kept after a failed read is marked stale; for a booking on or after the S1/S2 cutover, a calendar read before the cutover is not current. Both refuse a machine booking (503 above). A named shift without hours of its own has no window (`shift_hours_unknown`) | `R65_M4_…` (provider on SQL); unit calendar snapshot and window tests |
| M5 amender records the result | The author of the amendment in force (its maker and anyone who submitted a version) cannot record its rework result: `403 outcome_amender`. The list's `effective.authors` names them and the tablet disables PASS/FAIL for them with the reason | `R65_M5_…`; `R63_M3_…` updated (another Section Incharge makes the reinstatement); mocked `m5_amender_cannot_record` |
| M6 rework form | PASS/FAIL is offered only when the booking shown (as amended or as booked) names its rework stage and operation and a whole number of operations above 0; otherwise the buttons are disabled with the reason | mocked `m6_operation_required` |
| db/24 readiness shape | Readiness checks `Route` as nvarchar(20) NULL, the reserved-group table's columns and its primary key of exactly (GroupId), and (db/25) the two binding columns and the exact check | `R59_S1_…` updated (Route widened, primary key dropped, each reported and repaired) |
| Leak correction race | A correction of a leak amendment holds the amendment chain's lock before reading the wheel in force; approvals of the chain's amendments and reversals take it first too (chain before wheel everywhere) | `R65_leak_correction_…` |
| Low: B3 H4 walkthrough | The walkthrough waits (up to 15 s) for the close card to show "Shop-shift: Closed" with no Close button before checking it; on failure it saves the card | walkthrough `b3_h4` |

**Upgrade (R65):**
1. Run `db/25` after `db/24`, then `db/15` (grants). It adds `qa.RegisterDecisions.EffectiveSubmissionId` and `EffectiveVersion` with `CK_RegisterDecisions_Effective`. It stops with 50250 (db/24 not run) or 50251 (columns of another shape, or rows the rule would refuse) before changing anything; a rerun changes nothing. Readiness reports it until it has run.
2. Reload the register on each tablet (new service-worker version). An older tablet's rework PASS/FAIL on an amended booking is refused (`outcome_effective_version`) until reloaded.
3. A calendar outage now answers 503 for machine bookings; the tablet retries them. Nothing else to set.

## Round R66 (Astra's review of R65)

Astra found R65 fit for an isolated synthetic rehearsal and one supervised synthetic tablet trial. Plant-server installation, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. R66 fixes the findings; what each became is in [DECISIONS_R59.md](DECISIONS_R59.md), section K. Before and after: `docs/evidence/register-b14/r66_before_after.txt`.

| Finding | What R66 does | Test |
|---|---|---|
| H1 old PASS read against a later amendment | A result is attributed to a booking only when the link can be shown. A result recorded before db/25 (no stored binding) belongs to the booking as booked, at its version, only if no amendment or reversal of the booking's chain had been approved when it was recorded; otherwise its binding is **unknown**. A stored binding is trusted only when db/26's rule holds for it (M6). Only a result with a trusted stored binding is answered as a replay. A result established as the booking as booked is answered `409 outcome_recorded` "…against the booking as booked (version N)" (args: result, "", ""), whichever booking the request names. An unknown binding is never reported against any booking: `409 outcome_binding_unknown` (args: result, version), shown as "Binding unknown" for the HOD to reconcile. GET `submissions/{id}` now returns `outcome` (version, decision, signer, time, `binding` = `booking`, `amendment` or `unknown`, bound number and version); the review list carries `outcomeBinding`, `outcomeBoundId`, `outcomeBoundVersion` | `R66_H1_…` (a PASS recorded before an amendment was approved: never the amendment, no replay; one recorded after: `outcome_binding_unknown`; nothing new recorded) |
| H2 tablet success only on a confirmed result | The tablet says "Rework PASS/FAIL recorded." only when the reply is this booking's result: the booking pressed, the booking shown (`effective`: none for the booking itself, else the same amendment and version), a decision with the pressed result at the version sent, signed by the signed-in inspector and bound to the booking shown, and an `outcome` that says the same. Anything else (another version, signer, result or binding, a missing or cut-off reply) refreshes the list and shows **"Result not confirmed"** with "Check the stored decision", which reads the booking and says the stored result, version, signer, time and binding ("against the booking as booked vN", "against amendment … vN" or "Binding unknown — HOD reconciles"), and whether it is what was pressed. The review list shows the binding of each recorded result; `outcome_binding_unknown` has its own wording (Hindi too) | mocked `h2_success_needs_confirmation` (26 unconfirming replies), `h2_check_stored_decision` (7 answers), `h2_binding_unknown_said`, `h2_review_entry_binding` |
| H3 approval receipt must match the saved request | A pending group is cleared only by a receipt whose note is exactly what the server writes for the saved request (its member count and its own note), carried alike by every entry, with the same members, decision and signer. A historical answer must also say its basis (`decision_notes`) and is worded as historical. Conflicting notes keep the group pending with the Check button | mocked `h3_contradictory_notes_kept`, `h3_matching_receipt_clears` |
| H4 contradictory saved group | A saved group record is read from its text by complete tokens before anything else. A key repeated with another value, two signers anywhere in it, an entry at two versions, or members that are not its items make it **damaged**: it says it contradicts itself and is for the HOD to reconcile, offers only "Set the damaged record aside", and is never sent or looked up, under either sign-in | mocked `h4_duplicate_uid_damaged`, `h4_duplicate_member_version_damaged` (owner 43, sign-in as 44, then 43 again: no request at any point) |
| M5 number and version together | `effectiveId` and `effectiveVersion` are both present or both absent, and an empty number is refused: `400 outcome_effective_version` for every mixed or empty pair, before anything is read | `R66_M5_…` (four bad pairs; then a PASS with neither, bound to the booking) |
| M6 the binding must belong to the booking | `db/26` adds the trigger `qa.TR_RegisterDecisions_EffectiveBinding` (AFTER INSERT, UPDATE): a bound result must name the booking itself at the result's version, or an amendment in that booking's chain (followed through `AmendsSubmissionId`) with that version recorded; anything else is refused (50263). The API applies the same rule when it reads a result and treats a row that breaks it (written before db/26, or with the trigger switched off) as Binding unknown | `R66_M6_…` (trigger refuses both shapes; a row inserted with the trigger off reads as unknown; the API's own amendment-bound write passes) |
| M7 unique reconciliation archive | Each archived record gets its own key (signer, time and 32 random hex characters); a key already in use is never written (a new identity is drawn), and the archive is read back and compared before the pending slot is cleared. If it cannot be written the record stays pending | mocked `m7_two_archives_kept` (two reconciliations and a set-aside at the same moment: three archives), `m7_archive_never_overwrites` |
| M8 calendar and freshness together | The shift-calendar provider publishes the calendar, when it was read and whether the last read failed as one immutable snapshot in a single assignment. A failed read publishes the kept calendar already marked stale; no caller can see the old calendar as current between the failed read and the stale mark | `R66_M8_…` (provider on SQL: good, failed (stale and not current), held for 15 s, recovered) |
| L9 exported production total | Both R65 approval-order scenarios now close the shop-shift and export the month's DPR; the exported GDC production for the day is asserted as 42 (not 84 and not 0), which is the denominator of the rejection rate on that row | `R65_H1_…` (both), `R66_…` helper `ExportedGdcProductionAsync` |

**Upgrade (R66):**
1. Run `db/26` after `db/25`, then `db/15` (grants). It adds the trigger `qa.TR_RegisterDecisions_EffectiveBinding`. It stops with 50260 (db/25 not run) before changing anything and checks its own result (50262). A rerun before `db/27` changes nothing. After `db/27`, a rerun puts back this script's trigger, so run `db/27` again. It prints how many stored results break the rule; those are not changed and read as "Binding unknown" for the HOD to reconcile (query in the script header). Readiness reports it until it has run.
2. Reload the register on each tablet (bundle `6833a5b4a3443feb`). An older tablet may still say a rework result was recorded without checking the reply; reload before the trial.

## Round R67 (Astra's review of R66)

Astra found R66 fit for the isolated synthetic rehearsal and one supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. The 42-wheel export condition is satisfied. R67 fixes the findings; what each became is in [DECISIONS_R59.md](DECISIONS_R59.md), section L. Before and after: `docs/evidence/register-b14/r67_before_after.txt`.

| Finding | What R67 does | Test |
|---|---|---|
| H1 lost PASS/FAIL reply | When a PASS/FAIL gets no usable answer (no reply, a server error, an unreadable reply), the tablet keeps what was pressed for that signer (booking number, version, result, signer, the amendment shown) and shows **"Result not confirmed"** with "Check the stored decision". It survives a reload on the same signer's account and is never shown to another signer. It clears only when the check settles it | mocked `h1_network_failure_panel`, `h1_storage_failure_in_memory`, `h1_server_error_panel` (503, 500, a cut-off 200, a 404 with no code, a timeout), `h1_reload_same_signer_only` |
| H2 "Check the stored decision" can say the opposite | GET `submissions/{id}` now returns `outcomes`: every rework result recorded on a booking, one per version, each with its own binding (`outcome` stays: the result at the current version). The check looks up the version that was pressed in that list and cross-checks it against the decision history (decision, version, signer) and the binding shown; when the two disagree it stays unconfirmed. A PASS on v1 after a correction to v2 is said as "PASS was recorded on v1. Version 2 is awaiting a result." | `R67_H2_…` (PASS on v1, correction to v2: `outcome` empty, `outcomes` has v1; FAIL on v2: two entries; a rejection has none), mocked `h2_case_a_v1_pass_then_v2`, `h2_case_b_outcome_without_history`, `h2_outcomes_decisions_disagree`, `h2_recorded_differently_said` |
| H3 one binding everywhere | History, the review row and the dialog show the binding the server resolved (`outcomes`, `outcomeBinding`); a stored number is never formatted on its own. With no matching resolved entry the tablet says "Binding not confirmed" | mocked `h3_history_server_binding` |
| H4 binding by the work in force when recorded | A result belongs to the booking as booked, or to the amendment whose approval was the last one recorded before it. The order is the recorded order of the decisions, cross-checked against the recorded times: when they disagree or the order is missing, the binding is unknown (`order_unclear`). An amendment approved after the result, or already replaced by a later approval, is never trusted (`not_in_force`), whatever its approval is now. Legacy results (no stored binding) follow the same order | `R67_H4_…` (amendment pending at the result and approved the next day; amendment replaced by a later approval; legacy result whose time disagrees with the recorded order; the API's own write still bound to the amendment) |
| M1 damaged group members, receipt signer and digest | Every group receipt (first answer, replay, settle, historical, out of scope) carries `decidedBy` and `digest`, the lower-case hex SHA-256 of `"{groupId:N}\n{decision}\n{members}\n{note}\n{signer}"`. The tablet reads a saved group's members from both `members` and `items` (any disagreement makes it damaged) and accepts an out-of-scope receipt only when the signer and digest match the frozen request | `R67_M1_…` (digest computed independently; replay and settle out of scope keep both), mocked `m1_members_vs_items`, `m1_receipt_signer_digest`, `sha256_vectors` |
| M2 depth limit in the db/26 trigger | `db/27` replaces the trigger with an unbounded, cycle-safe walk of the booking's own amendment chain, the same rule as the API | `R67_M2_…` (results bound to amendments 50 and 51 links down are recorded; the 51st link stored on an unrelated booking is refused with 50263) |
| M3 upgrade count missed rows | `db/27` adds the read-only procedure `qa.RegisterUnresolvedBindings`, which applies the API's rule (history, version, recorded order) to every stored result and lists those whose binding cannot be established, with the reason. The upgrade prints the count from that procedure | `R67_M3_…` (a binding to another booking's amendment and a legacy result after an amendment are listed; the printed count matches) |
| M4 archive for the wrong record | Reconcile and set-aside compare the exact text of the record the HOD reviewed with the kept record under the lock; if it changed nothing is archived and it is shown again. "Already archived" is said only after the matching archive is found. The group ID stays inside the archive; the archive key stays random | mocked `m4_slot_changed_during_confirmation`, `m4_empty_slot_archive` |
| L1 binding-unknown wording | `outcome_binding_unknown` says the booking and version the result was recorded against could not be established, and adds why only when known; its third argument is the reason (`outside_history`, `not_in_force`, `before_binding`, `order_unclear`), also returned as `reason` on each `outcomes` entry and `outcomeBindingReason` on the review row. English and Hindi | `R67_H4_…`, `R67_M3_…`, `R66_H1_…` (args), mocked `l1_reason_wording` |

**Upgrade (R67):**
1. Run `db/27` after `db/26`, then `db/15` (grants). It stops with 50270 (db/25 not run) before changing anything, replaces the trigger `qa.TR_RegisterDecisions_EffectiveBinding`, adds `qa.RegisterUnresolvedBindings` and checks both (50272). A rerun changes nothing. It prints how many stored results cannot be bound; list them with `EXEC qa.RegisterUnresolvedBindings;`. Readiness reports the trigger until it has run.
2. Reload the register on each tablet (bundle `f280ea8df34a5ad4`). An older tablet does not keep a result whose answer was lost and may misread the stored decision after a correction; reload before the trial.

## Round R68 (separate days for the walkthrough and the R59 screens)

The owner asked for this after R67's evidence showed a GDC total of 106 in `r59_reconciliation.json` (earlier rounds: 2). The walkthrough (`walkthrough.js`) books its synthetic shifts on the current production day and the day before; `r59_screens.js` used to book on the current production day too, so when a run fell in the shift R59 used, the R59 sheets, rework report and bridge also counted the walkthrough's bookings. The figures still agreed between register and DPR; only the evidence mixed the two scripts.

| What | R68 |
|---|---|
| R59 day | `r59_screens.js` books on the production day **after** the current one. A shift starts only on the day before, the day or the day after (`StartShiftAsync`), and the walkthrough uses the other two, so the next day is the only one free. Casting dates stay two days before the booking day |
| Screens | The review, approval and rejection-sheet screens open on the current production day, and Period on the week to it; the script sets From and To to the R59 day (Period: the week to it) in each session, also after the reload in the lost-answer check |
| New checks | Before booking, nothing is booked on the R59 day (`submissions/counts` for that day is 0). After approval, every row of the six sheets on that day is the R59 model's |
| Evidence | `r59_reconciliation.json` names the R59 day and the walkthrough's two days (`walkthroughDays`) |

No server, database or tablet code changed in R68; there is no upgrade step and the bundle stays `f280ea8df34a5ad4`.

## Round R69 (Astra's review of R67 and R68)

| Finding | R69 |
|---|---|
| H1 empty lookup | When the stored-decision check finds nothing on the version pressed and the booking is still at that version, the press is **kept**: "No result is visible yet. Check again." with **Check again** and **Send the same result again**. The resend confirms under the lock that the slot still holds exactly that press, then sends the identical request (version, result, booking shown, note, press number); the register keeps one result per version, so it records it or confirms the one recorded. The press clears only on a stored state, a later version with nothing on the pressed one, a confirming answer or a register refusal |
| H2 storage failure | PASS/FAIL reserves the press when OK is pressed: written and read back in storage before anything is sent. If that fails: "Could not save this request on this tablet. Nothing sent." and the dialog stays open (the in-memory fallback is gone) |
| H3 two tabs | Each press has its own number (128 random bits) and is reserved, checked and cleared under a per-signer Web Lock; a press is cleared only when the slot holds exactly its saved text. A second press while one is waiting (or unreadable text in the slot) sends nothing: "A result is already waiting" with **Check the stored decision**. Without Web Locks the tablet does not send |
| H4 group slot | The group's exact saved text goes with the send; the slot is cleared under the lock only if it still holds that text, otherwise it is kept: "The kept record changed while it was being sent. It was left on this tablet as it is now. Review it again." An intact group under another number in the slot means ours is already settled |
| M1 binding | One validator for the stored decision, History and the review row: contradictory binding fields read as "Still not confirmed" / "Binding not confirmed" |
| M2 refusals | Only a 4xx other than 401, 408 and 429 carrying a known register code settles a press; a coded 429 or a 401 keeps it (shown again after sign-in). `outcome_recorded` and `outcome_binding_unknown` read "A rework result is already stored" with **Check the stored decision** |
| M3 group lookup | `not_recorded`, `open` and `reconcile` answers must carry no `decidedBy` and no `digest`; otherwise the answer is incomplete |
| L1 db/27 listing | `qa.RegisterUnresolvedBindings` lists a result whose recorded order is 0 or less, or a related approval with no order or an order of 0 or less, as `order_unclear`, as the API reads it. **Rerun `db/27_upgrade_master_register_r67.sql`** on a server that ran R67's version: it replaces the procedure when its text differs (synthetic test `R69_L1_…`: fails on R68's procedure, passes on R69's) |
| M4 R59 day | Before writing, the plant QM account (every shop, every status) counts and lists the R59 day; an occupied day stops the run. The 14 fixture booking IDs are kept; only those are verified and approved, any other entry on the day stops the run, and after approval the entries on the day are exactly those 14, all approved (`bookingIds` in `r59_reconciliation.json`) |
| L2 walkthrough days | `walkthrough.js` writes `walkthrough_days.json` (D1, D2) when it chooses them; `r59_screens.js` reads that file, stops when it is missing or the R59 day is one of them, and writes those days into the evidence. Period opens on the R59 day alone and the S1/S2 table must equal the API's shift-map rows for that day, 14 bookings in all |

The tablet bundle is now `8e707d627467ee52`. Upgrade: rerun `db/27_upgrade_master_register_r67.sql` (no rows change); no other script and no API change. Before and after: `docs/evidence/register-b14/r69_before_after.txt`.

## Round R70 (Astra's review of R69)

| Finding | R70 |
|---|---|
| H1 refused resend | Server: a result already stored for the version pressed answers a request for that earlier version before `outcome_closed` / `stale_version` (replay or `outcome_recorded`), so a lost reply, a correction to v2 and a delayed resend of the v1 press read the stored v1 result (synthetic real-API test `R70_H1_…`: `stale_version` on R69, the stored result on R70). Tablet: only the first send's register refusal clears a press; a refusal of a later send keeps it until a lookup of the pressed version decides (stored as pressed, stored otherwise, nothing on it and the booking moved on, or kept). After `not_reviewer` or `not_found` (a Section Incharge who lost the shop gets 404 from both the send and the lookup) the press is kept "for the HOD to reconcile" and is not sent again. `register_off`, `register_trial_unlisted` and `not_participant` still keep a sent press pending. A replay is confirmed from the `outcomes` entry of the version pressed |
| M1 note | Server: the replay compares the note as stored (trimmed, empty = none); the same press with another note is `409 outcome_recorded` with a 4th value `note` ("… by you, but with a different note …"), and each `outcomes` entry carries `note`. Tablet: "recorded as pressed" needs the same note; a different note is said in the refusal and in the lookup, with both notes. `pressId` stays on the tablet (never sent) |
| M2 earlier presses | A press kept by R67/R68 (no press number or note) is lookup-only: the banner says why, "Send the same result again" is not offered, and it stays until a lookup settles it (found recorded: "the note was not compared") |
| M3 one lock | Presses and groups share one per-signer lock; a new press and a resend both send a waiting group first; every holder of the lock reads and writes storage synchronously, so it is never taken twice |
| M4 late group answer | After every awaited step in a group send (and in the group lookup and set-aside dialogs) the tablet says nothing unless the same person is still signed in; the sender's kept group is cleared whoever is viewing |
| L1 R59 preflight | `r59_screens.js` reads the walkthrough's days, the calendar and the day's entries before any fixture write, signed in as the existing plant QM only; a missing, unreadable or malformed days file (not `{synthetic: true, D1, D2}` with real dates) stops it before any request |
| L2 Period row | Besides screen = API, the S1/S2 table on the R59 day must equal the fixture's own row: Unresolved, 11 wheels, 4 operations, 14 bookings |

Changed expectation: an earlier test (`R59rev_the_Section_Incharge_records_rework_PASS_or_FAIL_…`) resent a press without its note and expected a replay; it now resends the same note, and the press without the note is `outcome_recorded`. The tablet bundle is now `8685cea0d72298e9`. Upgrade: no script and no schema change. Before and after: `docs/evidence/register-b14/r70_before_after.txt`. The plant's answers of 10 Dec are summarised in [DECISIONS_R59.md](DECISIONS_R59.md) section D (not built in R70).

## Round R71 (Astra's review of R70)

| Finding | R71 |
|---|---|
| H1 late first refusal after a second send | Before "Send the same result again" sends anything, the tablet marks the kept press `resent` in its slot, in the same locked step that checks the slot still holds that press (not kept: nothing is sent). The refusal of the **first** send clears the press only while the slot still holds its exact first text (a single attempt); otherwise the stored decision of the version pressed decides, as for a refused second send ("The register refused this send, but meanwhile the result was sent again or checked …"). A confirmation, or a check that finds what is stored, clears the same press whatever it records (`ocSettle`). Astra's two-tab case is `r71_workflow.js h1_late_first_404_after_resend` (R70: the press cleared in both tabs; R71: kept, held for the HOD, a FAIL in the other tab not sent) |
| M1 a stored PASS answered as closed | Server: the stored result of the version **pressed** answers the request whatever the booking's version or status now, before `outcome_closed` / `stale_version`, and again under the chain's lock (a correction between the two reads no longer hides it). Test `R71_M1_…`: v1 PASS stored, the booking returned and still at v1, the same press again: 200 replay (R70: `outcome_closed`); a returned booking with nothing stored is still `outcome_closed` |
| M2 contradictory notes | The tablet confirms a result only when every copy of its note agrees: the `outcomes` entry, its signed decision row and the current `outcome` (an older reply with no note in `outcomes` still falls back to the decision row). Otherwise the press is kept and the check says "Still not confirmed" |
| M3 "kept for the HOD" lasted one dialog | A second send refused `not_reviewer` or `not_found` with nothing stored records `hold` in the kept press: "Send the same result again" is not offered after Check again, from the banner (which says why) or in another tab, and a resend is refused under the lock; a check that finds the result still settles it |
| L1 different trims | One whitespace set on both sides (`RegisterService.NoteSpace`, `register.js OC_SPACE`): U+0009–U+000D, U+0020, U+0085, U+00A0, U+1680, U+2000–U+200A, U+2028, U+2029, U+202F, U+205F, U+3000, U+FEFF; case and inner spaces kept. Tests `R71_L1_…` and `r71_workflow.js l1_note_trimmed_like_the_server` (U+0085 SYN U+0085) |

Changed expectations: `r69_workflow.js` (`h1_send_same_again_confirms`: the same press marked `resent`; `h3_two_tabs_distinct_press`: A's first-send refusal, after its press was settled in B, shows the stored decision instead of "Rework result not recorded", and B's press stays exactly) and `r70_workflow.js` (the kept press now records `resent`, and `hold` after a `not_reviewer` refusal). The tablet bundle is now `e0f2501c8157a8c7`. Upgrade: no script and no schema change; a press kept by R70 reads as before (no marks). The plant's answers in [DECISIONS_R59.md](DECISIONS_R59.md) section D are corrected after Astra's review (what is confirmed, what is still to confirm, the build order). Before and after: `docs/evidence/register-b14/r71_before_after.txt`.

## Round R72 (Astra's review of R71)

| Finding | R72 |
|---|---|
| H1 an open R70 tab resends an R71 press without marking it | A press is now kept under a new field, `pid`, and never under `pressId`. R70 and R71 read a press without `pressId` as one kept by an earlier app: they only offer "Check again", never "Send the same result again", so an older tab can no longer send an R72 press a second time unmarked. R72 still reads presses kept by R71 (`pressId`) and keeps them in its own format when it rewrites them. Test `r72_workflow.js h1_r70_tab_cannot_resend_new_press` loads R70's `register.js` into a second tab beside an R72 tab (R71: the R70 tab sent the press again and a late 404 then cleared it in both tabs) and `h1_r70_press_sent_again_here_kept` (an R70 press sent again from the R72 tab stays kept until a check settles it). For the trial: reload every register tab after installing a build and confirm the bundle on the tablet's About line |
| M1 notes compared in pairs | For each version, every note the reply carries is collected (the `outcomes` entry if present, the signed decision row's note, and the current `outcome` for the current version); each must be text or empty, and all must agree, so an omitted entry note no longer lets a decision note A and an `outcome` note B pass. An older reply with no note in `outcomes` still falls back to the decision row. The unknown-binding reason in `outcome` must equal its `outcomes` entry. Test `m1_three_notes_disagree` (three cases: notes A/B with no entry note, reasons that differ, and a control where the same reason shows the binding as unknown) |
| M2 lookup refusals and a failed hold write | A check refused by the register `not_found` or `not_reviewer` now keeps the press for the HOD (`hold`), as a refused second send already did. A 403 or 404 that is not a register refusal (a proxy or gateway) assigns no reason: the press stays kept and can be checked again. The hold is written under the signer's lock and the result of that write is read: if storage refuses it, the tablet says so ("This tablet could not save that this result is kept for the HOD …"), keeps it lookup-only in memory for this page, and never says it was saved. "Send the same result again" now marks the press `sending` together with `resent` before anything is sent; the mark is removed only when an answer is handled, so after a reload a send whose answer was never recorded is offered only "Check again" ("A second send of this result was not answered on this tablet …"). Tests `m2_check_404_holds` (register 404 holds; gateway 404 does not) and `m2_hold_write_refused` (storage refuses the hold: the message, no resend, and after a reload still no resend) |
| Wording | A replay that confirms a result after the booking was returned, voided or moved to a later version says "Rework PASS was already recorded on version 1." (`wording_already_recorded`) |
| Evidence | The R71 evidence README credited U+0085 for the server difference; R70's .NET `Trim()` already removed U+0085, and U+FEFF is what distinguishes the two server versions. Corrected there; `r71_before_after.txt` was already right |

Remaining risk, stated for the trial: a press that was **never** sent a second time and whose hold could not be saved is held only in memory; if storage recovers and the app is reloaded, that press is again offered "Send the same result again". A second send always carries the `sending` mark first, so this cannot happen after a resend. The HOD reconciles such a press from the register.

Changed expectations: `r70_workflow.js` (`h1_retry_not_found_kept` now also records `hold: 'not_found'`; `h1_retry_200_later_version` says "already recorded"; the no-identity check looks at `pid` too) and `r69_workflow.js` (two reads of the press identity use `pid`). The tablet bundle is now `939170237fe3dcbd`. Upgrade: no script, no server or schema change. During a mixed window an R70 or R71 tab shows an R72 press with the earlier-app wording and offers only "Check again". The plant answers in [DECISIONS_R59.md](DECISIONS_R59.md) section D gain the ordinary-return rule, two acceptance examples, three questions and a shift-crossing test. Before and after: `docs/evidence/register-b14/r72_before_after.txt`.

## Round R73 (Astra's review of R72)

| Finding | R73 |
|---|---|
| H1 an R70 or R71 tab can still settle an R72 press through a lookup | A press is now kept as `{ "oc": 3, "press": { … } }` under the same storage key. R70, R71 and R72 read only a press kept flat, so they read this one as a kept record they cannot read: it stays in its slot, blocks another press of that booking version, is shown as unreadable ("A rework result kept on this tablet cannot be read …"), and they never check, settle, clear or send it. R73 still reads a press kept flat by R70–R72 and rewrites it in the new form when it marks it. Test `r73_workflow.js h1_old_tabs_leave_press` loads R70's, R71's and R72's `register.js` (commits `9609d45`, `8573174`, `fb1e058`) into a second tab beside an R73 tab, each with a contradictory lookup (another signer's FAIL) and with the register's 404: the old tab offers no check and no second send, refuses another press without a request, and the exact text survives in both tabs. On R72's code the R70 tab checked the press on the contradictory lookup and cleared it in both tabs |
| H2 a third POST after both replies were lost and the hold could not be saved | Before a check that could need a hold, the check writes its own marker (`check`, a random token) into the press's slot under the signer's lock and reads it back. A press with a `check`, `sending` or `hold` mark is never sent again, in any tab. If the register then refuses the check 404 and the hold cannot be saved, the marker stays in place of the hold, so every tab still treats the press as checked only ("Another check of this result on this tablet is under way, or did not finish …"); the dialog says "could not save why … but it did save that it can only be checked". `sending` now stays after a second send until a check settles the press: a lost reply, a timeout or an unreadable answer leaves it, and nothing re-enables "Send the same result again" (no recovery transition exists; the HOD reconciles). If storage cannot hold even the marker, the dialog no longer promises that other tabs honour the hold ("… another open tab of the register, or the app after a reload, may offer to: do not send it again from anywhere"). Test `h2_two_tabs_hold_refused`: two already-open tabs, storage refusing the hold, (a) before any second send: 1 POST, (b) after a second send lost its reply: 2 POSTs, no stored decision, no "Send the same result again" in either tab after access is restored or after a reload; (c) storage refusing every write: the message without the promise. On R72's code (a) the other tab offered "Send the same result again" and sent it (2 POSTs) |
| M1 a note only in `outcome` | The stored note of a version is resolved once and used for the reply, the check and what is shown. It is established only by the signed decision row (servers since R65 always send its `note`, `null` for none); a note carried only by the entry or by `outcome` leaves it **unknown**, and unknown is never confirmed and never said as "a different note". Missing and `null` stay different. Test `m1_note_only_in_outcome` (Astra's case, the same with no note anywhere, and a control where every copy says `null`, which is confirmed). On R72's code Astra's case said "Rework PASS recorded." |
| M2 a 400 with `not_found` cleared a first press | The register now names the request it refused: every refusal of `POST submissions/{id}/decision` carries `request: { action: "decision", submissionId, version, decision }`, and of `GET submissions/{id}` carries `request: { action: "read", submissionId }`. A refusal settles a press only with the register's status for its code (404 `not_found`, 403 `outcome_section_incharge`, 409 `stale_version`, …) **and** that echo of this very request. A 400 `not_found`, a 404 without the echo (a gateway), or an echo of another booking, version or action leaves the press pending. A second send refused 403 `outcome_section_incharge` keeps the press for the HOD ("You can no longer record rework results for this booking …"), with no third send; a 401 leaves it pending. Tests `m2_refusal_needs_echo` (six first-send cases and two second-send cases) and integration `RegisterR73Tests.R73_M2_a_refusal_names_the_request_it_refused` (the echo on 403, 404 for a decision and for a read, 409 `stale_version` and `outcome_recorded`; none on success) |
| L1 `decidedAt: "not-a-date"` in all three copies | A decision time must be an ISO 8601 date-time (`YYYY-MM-DDThh:mm:ss`, optional fraction and zone); two times match only as the same valid instant (the equal-text shortcut is gone). A malformed time makes the reply unreadable: the press stays pending. Test `l1_malformed_time` |
| Section D | Rule 5: "who may close the shift" moved out of the confirmed column until Quality names the role; the reply only establishes that bookings still awaiting verification go to the general-shift verifier's list. Per-weld booking and selected review are the next work (section Q) |
| Test helper | R72's check that the second tab ran R70 read `typeof ocSettle` from the page; the register runs inside a closure, so that read was `undefined` for every build and proved nothing (the served text did). R72's and R73's mixed-build checks now test the text served |

Changed expectations: `r69_workflow.js` (the mock register echoes the request in a coded 4xx unless the answer says `noEcho`; `kept` texts are read through `unwrap`; `h1_send_same_again_confirms` now expects no third send after a lost second send, and settles by the check that finds the result), `r70_workflow.js` and `r71_workflow.js` (`sending: true` stays beside `resent`), `r72_workflow.js` (the R70 tab shows the press as unreadable; `sending` stays after a lost reply; the reworded sentences), and the mocked register servers of `r64_workflow.js`, `r65_workflow.js`, `r66_workflow.js` and `r67_workflow.js`, which now echo the refused request through the shared helper `tools/register/e2e/echo.js` (`r67_workflow.js` also reads kept presses through the envelope). The tablet bundle is now `94cb8972857a88ce`. Upgrade: no script and no schema change; the server change adds `request` to refusal bodies only. During a mixed window an R70, R71 or R72 tab shows an R73 press as unreadable and cannot act on it; reload every tab. A press marked `check` by a tab that was closed mid-check stays lookup-only until a check settles it. Before and after: `docs/evidence/register-b14/r73_before_after.txt`.

## Round R74 (Astra's review of R73; per-weld booking; selected verification and approval)

**Part 1: R73 review fixes**

| Finding | R74 |
|---|---|
| H1 one tab's lookup undid another tab's HOD hold | Only one lookup of a kept rework press runs at a time on the tablet: a Web Lock per signer, booking and version is held across the network wait (bounded by the 60 s request timeout). A second tab's check waits, then reads the slot as the first left it. An open answer withdraws its "Send the same result again" when another tab's check or send has changed the kept press. Test `r74_workflow.js h1_lookup_owns_press` |
| M1 "corrected" said without a genuine later version | A later current version is believed only when the booking's own history holds both the version pressed and the current version, the current one being the latest. Test `m1_later_version_shown` |
| M2 the server result and the tablet's reminder cleanup were said as one | Said apart: what the register holds, then whether this tablet cleared its reminder (a later check clears it without sending; another press in the slot is kept exactly). `self_approval` and `outcome_amender` name "another eligible Section Incharge". Test `m2_cleanup_said_apart` |
| L1 impossible dates; time precision | Impossible calendar dates (31 Feb, hour 24) are refused before conversion; times are compared to the full 7-digit precision the server stores. Test `l1_exact_times` |
| Section D rule 5 | Ending a stint is separated from final shift closure; who may close the shift stays unconfirmed |

**Part 2: per-weld booking** (rules: [DECISIONS_R59.md](DECISIONS_R59.md) section R)

- **One welding operation is one booking.** A new welding punch carries exactly one operation, on the form and on the server. The same wheel welded twice is two punches, each with its own PASS or FAIL by the Section Incharge (the existing rework-result machinery: one result per version, bound to the booking shown, replay-safe). Other rework (Machining, Filling, Grinding, Paint …) keeps its operation count.
- **What counts as welding** is the same on the tablet and the server: the matrix operation codes in `Register:WeldingOperations` (default `["WELD"]`, which the synthetic catalogue uses at G12/RCM, G3B4 and G5) and the legacy operation `Welding`. The rule is `Register:OneWeldPerBooking` (on with two approval levels). The context sends both to the tablet (`oneWeldPerBooking`, `weldingOperations`).
- **Every entry point that creates welding work is checked**: a new booking (matrix 3B and point 4, RCM at G12, legacy Welding at REWORK), a correction, a rebook and an HOD amendment. Two or more welds are refused `400 weld_one_operation` with the count sent as `args[0]`. **Nothing is ever turned from 2 into 1 silently**: the server saves nothing, and the tablet's outbox shows the refused entry ("Each welding operation is now its own booking. Correct this entry to one weld and send it, then punch each other weld as a new booking.") with *Correct and send again*. The form then says "This entry said 2 welding operations … this one is saved as one weld" before anything is sent, and Save sends 1. An older tablet's queued request of 3 welds, sent twice by its outbox, is refused both times and saves nothing.
- **Historical bookings of several welds stay as booked** (one booking, one result for all its operations; the rework report counts their operations and their bookings apart). A correction of such a booking may keep that count or go to 1 (`400 weld_aggregate_count`, args the stored count, for any other number); a correction that newly makes a booking welding, or raises a weld count, is one weld. Aggregates are shown on the tablet as "Earlier booking of {n} welding operations in one booking (before per-weld booking)".
- **The next weld is a distinct booking; a retried save after a lost reply is one booking** (the same submission id is a replay).
- **Telling two punches apart**: the Section Incharge's list of rework awaiting PASS/FAIL says "Welding punch 1 of 2 … tell them apart by the punch time and entry number" and each card shows "Entry {first 8 characters}". The maker screen has **no wheel-number field** (unchanged).
- **A later FI scrap** of the same wheel is a separate rejection, booked once at FI on FI's date; it alters no weld result and adds no second scrap (acceptance A).
- **Plant question (physical wheel association):** the register cannot tell whether two weld punches were the same physical wheel, nor link a weld to the FI scrap of that wheel, because there is no wheel identity on the floor. Should a wheel number (or tag) be recorded at welding and at FI, or is the punch-per-weld count with time and entry number enough for the Section Incharge?

**Part 3: selected verification and approval**

- `GET review/rows` returns the summary rows (date, shift, booking point, station, kind, model, defect) with **each row's bookings of every status**, counted in bookings: `total`, `pendingVerification`, `verified` (every booking a Section Incharge confirmed, approved or not), `approved`, `awaitingApproval`, `returned`, plus `otherRoute` (HOD-resolution bookings) and `approvedUnverified` (one-level history). `verified = approved + awaitingApproval` (18 = 15 + 3). More than 2,000 bookings in the range: `partial: true` with `inRange`; the screen says the rows are not the totals.
- **The tablet starts from those rows** (two levels; the server sends `selectedReview`). Section Incharge columns: Model, Defect, Total entries, Verified OK, Returned NG, Pending. HOD columns: Model, Defect, Total, Verified, Approved, Pending approval, Returned, and the open row says "20 bookings: 18 verified (15 approved, 3 awaiting approval), 1 returned, 1 not verified yet." The earlier per-status lists stay under *Show*.
- **Selection**: an opened row lists its bookings; each one this person may decide has a checkbox labelled by the booking (entry, contents, maker, time, version). The Section Incharge can tick Submitted bookings made by others; the HOD can tick Verified bookings neither made nor verified by them. "Selected: n of m" is announced. Wrong Entry stays one booking at a time with its mandatory reason; an unticked booking stays pending.
- **Nothing is added or substituted**: refresh, filters, paging or an incoming booking never add a member, and a chosen booking keeps the version it was chosen at. If a chosen booking changed or was decided meanwhile, it is named, confirming is disabled, and *Take the changed bookings out* removes it.
- **Confirmation freezes** the exact `{submissionId, version}` set and lists it with the final count ("Exactly these n bookings are decided; a booking that arrives after this is not included"). It is sent through the existing group machinery (`POST decisions/group`: group number, the durable pending record on the tablet, receipt validation); a retry reuses the group number and members. Any stale, out-of-scope or ineligible member means **zero decisions**, with the reason on the row and a fresh selection; at most 200 bookings per confirmation, each further batch chosen and confirmed separately. Focus moves to the result or refusal; keyboard, English and Hindi, phone and tablet widths are tested.
- **Acceptance B** (`RegisterR74SelectedTests`, real API, synthetic): 20 bookings → Approved 15, awaiting approval 3, Returned 1, Pending verification 1; the returned and the unchecked booking are refused for approval; a member changed after the selection was frozen gives no decisions; a lost reply resent gives one approval per member and none for unselected bookings; the returned booking corrected to version 2 is verified, its version 1 and reason kept; a booking arriving after a frozen selection is untouched.

Upgrade: no schema change and no script. The tablet bundle changes (see the evidence README). During a mixed window an R73 tablet still shows the per-status lists and can still send two welds; the server refuses them (`weld_one_operation`) and the R73 tablet shows the server's sentence. Deferred to later rounds: cavity handling, new cover roles, leak-to-scrap automation, month-end policy, historical shift mapping and the machining denominator. Before and after: `docs/evidence/register-b14/r74_before_after.txt`.

## Round R75 (Astra's review of R74)

| Finding | R75 |
|---|---|
| H1 an amendment could restore a superseded several-weld count | The weld rule is applied to the booking **in force** (the latest approved amendment of the chain, or the row itself), when an amendment is made or corrected, and again **at approval** inside the transaction under the chain's lock. An amendment that would put back a superseded count is refused `409 approval_weld_count` (args: the count asked, the count in force) and nothing is posted. Test `RegisterR75Tests.R75_H1_an_amendment_cannot_restore_a_superseded_several_weld_count` |
| H2 the review rows could omit a booking and still look complete | `GET review/rows` leaves voided bookings out in SQL **before** any limit, counts the whole range (keyset pages), refuses a range above `Register:ReviewRows:Max` (`range_too_large`) instead of showing part of it, and pages each row's bookings with a stable cursor (`rowKey`, `after`). The tablet shows "Show the next bookings of this row (n not shown yet)", keeps the pages it has loaded (and the chosen bookings) across a refresh, and says the selection count among the bookings shown while a row has more. Tests `R75_H2_the_rows_count_every_booking_and_page_each_row_by_cursor`, `r75_workflow.js h2_row_pages` |
| H3 an R73 tab could undo R74's lookup protection | A kept rework press is now written as `{ oc: 4, press }`. R73 and R74 read only `{ oc: 3 }`, so an open R73/R74 tab lists an `oc: 4` press as a kept record it cannot read: it offers no check and sends nothing. On first load (and before a check of an old press) this build rewrites `{ oc: 3 }` presses under the signer's lock; a press whose R74 check was under way keeps that check's marker, marked `upg`, and is said as "A check … of the previous register version"; this build's next check waits for the R74 lookup (the same Web Lock), then takes the marker over. R67/R68 presses (no press id) are left exactly as they are. Tests `r75_workflow.js h3_old_tab_cannot_use_press` (R73 and R74 tabs), `h3_upgrade_takes_over_check` |
| M1 sign-out during a lookup stranded the lookup lock | Signing out aborts the check's request; the lookup settles (no answer drawn) and releases its lock while the tab stays open. The same signer, signed in again in another tab, checks at once. Test `m1_signout_releases_lookup` |
| M2 a direct HOD approval distorted Verified/Approved | Counted apart by the route recorded with the decisions: `approvedDirectHod` (with `approvalRoute` on each entry); Verified = Approved + Pending approval holds. The open row says "n booking(s) … approved directly by another HOD (no Section Incharge verification); not in these columns" (English and Hindi). Tests `R75_M2_a_direct_HOD_approval_is_counted_apart_by_its_recorded_route`, `m2_direct_hod_said` |
| M3 no stable reference to tell two welds apart | Every card, the PASS/FAIL confirmation, the selection list and the "Result not confirmed" note name the booking by a reference of its id's first 8 and last 4 characters (`abcd1234…0002`) and, for rework, its punch time to the second. "Welding punch n of N on this page" is gone. Test `m3_same_minute_welds` |
| L1 a moved member was not named | Each chosen booking that changed is listed by its frozen reference and version, its punch time and why, with its own **Take out** button; *Take the changed bookings out* stays for all of them. Test `l1_moved_member_named` |
| L2 years 0–99 and +14:30 | The exact-time comparison builds the date with `setUTCFullYear` (no 1900 remap) and refuses an offset of 14 hours with minutes. Test `l2_exact_times` |
| Layout | Every expected control of the open row (checkboxes, selection buttons, Take out, Show the next bookings) has a positive size, lies on screen and takes the focus at phone and tablet widths, English and Hindi (Confirm is checked to stay off while a changed booking is chosen). Test `layout_controls_focusable` |

**Rehearsal (synthetic, real API):** the plant's literal example, 20 MR rejections in one row: one returned with its reason, one left unchecked, 18 verified in **one** group and 15 of them approved in one group. Each of the 18 holds exactly one verification written by that group at version 1, each of the 15 one approval, the returned and unchecked bookings none; the row reads Total 20, Verified 18 (Approved 15 + Pending approval 3), Returned 1, Pending 1 for both roles (`R75_plant_example_20_rejections_one_group_of_18_verified_then_15_approved`). **Workbook export inspection:** while that day is not final the DPR export leaves its row blank and names it as not final (no partial 15); once every booking is decided, the counts confirmed and the shift closed, the day's MR cell holds 20 (`R75_plant_example_workbook_export_counts_the_day_only_when_final`). Same-minute welds, sign-out during a lookup and the R73/R74 mixed case are the tablet checks above.

**Configuration:** `Register:ReviewRows:ReadPage` (default 2000), `Register:ReviewRows:RowPage` (default 100), `Register:ReviewRows:Max` (default 20000), each at least 1.

**Upgrade:** no schema change and no script. The tablet bundle changes. During a mixed window an R73 or R74 tab lists a press kept by R75 as unreadable and cannot check or send it (by design); the R75 tab checks it. An R74 tab still shows rows without paging: it sees each row's first page of bookings only, and its counts are the whole row's.

## Round R76 (Astra's review of R75)

| Finding | R76 |
|---|---|
| H1 the upgrade could turn a failed HOD-hold write back into permission to resend | A kept press is now `{ oc: 5, press }`. Every press migrated from `{ oc: 3 }` or `{ oc: 4 }` that carries a check marker of an earlier build (a check under way, or one whose hold write failed) is marked **lookup-only** (`lo`) as well as `upg`, for good. An empty read never takes that away: the dialog says "It can only be checked, never sent again. If nothing is recorded on it, the HOD reconciles it." and offers no *Send the same result again*. A stored decision that matches the press still settles it (Recorded, slot cleared). No route in this build turns a lookup-only press back into one that sends; that would need evidence stronger than an empty read, and none is used. Test `r76_workflow.js h1_failed_hold_stays_lookup_only` (an R74 tab whose storage refuses the hold, two empty checks, then a stored PASS) |
| H2 a booking moving behind the row cursor could vanish from a "complete" drill-down | **Server:** `GET review/rows` reads the range between two stamps of the range's bookings and reads it again (up to 3 times) when they differ; a range still changing is refused `503 rows_changing` (try again) rather than shown as a mixture. Each row carries `digest`, 32 hex characters of SHA-256 over every booking's number, version and status, the same on every page of that row while the row is unchanged. **Tablet:** a page whose row digest differs from the first page's is not merged: the row is read again from its first booking, says so (`#rowRestarted`), keeps every choice at the version it was chosen, and names each chosen booking that changed or left the row. Tests `RegisterR76Tests.R76_H2_*` (3), `r76_workflow.js h2_row_restarts_on_change` |
| M1 an R74 tab could strand an R75 lookup after sign-out | The wait for the lookup lock is registered with the session's aborts, so signing out cancels it, and it is bounded (`OC_LOCK_WAIT_MS`, 75 s). On timeout nothing is read or sent, the press stays lookup-only, and the signer is told to close or reload every other tab of the register and check again. Test `m1_r74_signed_out_lock_owner` (an R74 tab signed out in the middle of its check; the wait shortened to 3 s in the test) |
| M2 the `range_too_large` screen removed its filters | Shop, From, To, Show, Shift (and Review group, where configured) are drawn **before** the rows are read and stay usable when the read is refused; the refusal is shown below them. Test `m2_filters_after_refusal`: a range refused, then narrowed on that same screen to a valid row of 2 bookings |
| M3 Refresh could call an unchanged chosen booking moved or voided | The chosen bookings of the open row are looked up by number with `POST review/rows/resolve` (at most 400, `400 selected_invalid`), whatever pages are loaded; each is judged against its current row and version. When the last page shown cannot be read again within the bound (50 pages), the tablet says so ("Before Refresh this row was shown further than the n bookings read again now…") and calls nothing changed because of it. Tests `R76_M3_chosen_bookings_are_resolved_by_number_with_their_current_row_and_version`, `m3_selected_beyond_loaded_pages` (52 one-booking pages; an unchanged booking 52 stays chosen and is sent at version 1; a really corrected one is named "now at version 2") |
| L1 an R73/R74 dialog already open could still GET after the migration | Documented as a distinction, not changed (old code cannot be changed): such a dialog still issues its one GET when pressed; its *Send the same result again* then sends nothing, because neither R73 nor R74 reads `{ oc: 5 }`, and the migrated press is left exactly as it was (observed in `l1_old_dialog_get`). This build stops before the GET when `ocCheckStart` reports the press `gone` **and** the slot now holds another press: "This result is no longer kept on this tablet as this screen showed it… Nothing was read or sent." A slot emptied meanwhile (settled or cleared, here or in another tab) is still read when asked, since a read sends nothing and an earlier round's late-reply lookup depends on it |

**Rehearsal (synthetic, real API):** the two-weld, next-day FI scrap fixture. Two welds at PT on 11 Jun 2035 (weld 1 FAIL, weld 2 PASS, one booking each), the same wheel scrapped at FI as CRAM on 12 Jun; every booking decided, the counts confirmed and every shift closed or marked not worked. The DPR export lists both days. On the weld's detection date there is no FI rejection and no CRAM; the two weld operations are in the export's "Unmapped rework" note (PT welding 3B–4 has no Detailed Rework Data column yet: an open plant decision since R59) and in no workbook cell. On the scrap's detection date FI rejected 1 and CRAM 1. The scrap is counted once, on its own date, and the welds are not counted again on it (`R76_rehearsal_two_welds_and_next_day_FI_scrap_exported_on_both_detection_dates`; `docs/evidence/register-b14/r76_two_weld_fi_scrap_export.json`).

**Upgrade:** no schema change and no script. The tablet bundle changes. **Before the upgrade, close every R74 tab that has a check outstanding** (a "Result not confirmed" dialog whose *Check the stored decision* is on its way), on every tablet; then upgrade, then open the register in one tab. An R73 or R74 dialog left open across the upgrade can still read once; it cannot send. A press that such a check may have kept for the HOD is lookup-only after the upgrade and is settled only by a stored decision or by the HOD.

**Decision (Astra, R75 review):** isolated rehearsal, yes. One supervised release-signed tablet with synthetic data, for diagnosis, yes. Plant-server installation, parallel running and live capture: **on hold**.

## Round R77 (Astra's review of R76)

| Finding | R77 |
|---|---|
| H1 a failed migration let the check takeover drop `lo` | Every rewrite of an old checked press keeps it lookup-only. A press read from an earlier format (`{ oc: 3 }`, `{ oc: 4 }` or flat) that carries a check marker is read as `lo: true` **in memory**, whether or not its migration could be written; and `ocRewrite` carries `lo` into every record it writes (the check takeover, the marker cleared by an empty answer, the hold). When the rewrite cannot be stored, the original bytes stay exactly as they were and the press is still read as lookup-only, so no read of it can make it sendable. Test `r77_workflow.js h1_capped_migration_keeps_lo` (storage capped at the R75 record's length, where the takeover fits, and two characters below it, where nothing fits): two checks each, never *Send the same result again*, one POST in all |
| H2 page 52, then Refresh, confirmed "1 bookings, 0 wheels" | The confirmation is built only from the **resolved** entry of every chosen booking at the version it was chosen (`members`): the count, the wheel or operation total and each member's line (entry, version, what, maker and time). A chosen booking without those details (`memberKnown`: number, version, quantity, booking, time) keeps Confirm off and is said ("… could not be shown in full… Press Refresh."); `groupDecide` refuses to send if any member is missing from that set. The R76 page-52 check now asserts the actual total ("1 bookings, 1 wheel, each at the version shown."). Test `h2_page52_confirmation_total` (bookings 1 and 52 chosen, Refresh: "2 bookings, 2 wheels…", both makers named; the variant with booking 52's details missing: Confirm off) |
| M1 a card still on screen won over the lookup's answer | For a chosen booking included in the lookup, its resolution is used first: absent, in another row, at another version or no longer eligible is said as such, even while its old card is still on screen. A lookup that failed says "could not be checked just now. Press Refresh." for each choice and keeps Confirm off. Test `m1_resolution_before_card` (the lookup leaves out a booking still on screen; the lookup fails with 500) |
| M2 the row digest left out result identity and binding | `digest` is now SHA-256 over the whole card of every booking (its JSON as sent: number, version, status, decisions, rework result and its binding, maker, times), so a page whose cards differ in anything shown has another digest and the tablet reads the row again. Test `RegisterR77Tests.R77_M2_a_rework_result_changes_the_row_digest_on_every_page` |
| M3 the two stamps missed cover changes and were spent on other shops | One scope is fixed per attempt and read with a **scoped change stamp** before and after the count, the pages and the projection: the scope's bookings (number and row version), the count and last number of their decisions, their versions and amendments, and the signer's shift-cover rows. After the read the scope is worked out again (shop assignments and cover); a different scope or stamp reads the range again (at most 3 times, then `503 rows_changing`). Bookings in shops outside the scope no longer cause a read again. Tests `R77_M3_a_cover_granted_between_pages_reads_the_range_again`, `R77_M3_a_booking_in_an_unrelated_shop_does_not_read_the_range_again` |
| L1 a held press could be compared after a marker-specific return | Right after the "gone" test and before any marker-specific return, the slot is compared with the press this screen holds (`ocSlotState`: same, empty, other, unknown). Another press in the slot: "This result is no longer kept on this tablet as this screen showed it…", nothing read. Storage that cannot be read is unknown occupancy: "This tablet cannot read what it keeps for this result just now, so nothing was read or sent…". Test `l1_held_press_slot_replaced` (slot replaced; `getItem` throwing): no further GET |
| L2 Web Locks without AbortController waited without bound | In that combination the lookup lock is tried once (`ifAvailable`); when another tab holds it the check stops at once: "Another tab is checking this result now. This browser cannot wait for it safely, so nothing was read or sent from here…". With AbortController the bounded wait stays at 75 s; measured once at its real length: **75.3 s**, 0 GETs. Tests `l2_no_abortcontroller_stops` (stopped after 58 ms, no lock request left pending), `l2_lock_wait_real_duration` |

**Rehearsal (synthetic, real API, `Register:ApprovalLevels` = 2):** the third phase of `tools/register/e2e/run.sh` restarts the API with `Register:ReviewRows:RowPage` = 1 and `ReadPage` = 7 and runs `r77_rehearsal.js` on a model, maker and Section Incharge of its own. **Page 52:** 52 MR CHATTERING bookings in one row; the Section Incharge reads it to page 52, chooses the first and the 52nd, presses Refresh and confirms. The signer saw "2 bookings, 2 wheels, each at the version shown." with both members (entry, version 1, maker); the server stored exactly two verifications, on those two bookings, at version 1, by that Section Incharge, with one group number; one group POST. **Failed migration:** a lost rework PASS rewritten as R75 kept it during a carried-over check (`{ oc: 4 }`, `check`, `upg`, no `lo`), the tablet's storage capped at its length and two characters below; after a reload and two checks each: never *Send the same result again*, lookup-only kept (format 5 with `lo`, or the original bytes), one POST attempted (it never reached the server) and no result stored. What the signer saw and what was stored are written side by side in `r77_rehearsal.json`. The mixed-build and storage-limit cases on the supervised tablet are run separately from the all-R77 run, recording the POST count, the stored decision count, the reminder in each tab and the actual lock-wait duration.

**Upgrade:** no schema change and no script. The tablet bundle changes. The R76 upgrade note stands (close every R74 tab with a check outstanding before the upgrade).

**Decision (Astra, R76 review):** isolated synthetic rehearsal with two levels, yes; one supervised release-signed tablet on the isolated instance, for diagnosis, yes. Plant-server installation, parallel running and live capture: **on hold** (parallel running waits on the DPR mapping of unmapped rework, the machining denominator and reconciliation of a worked shift). The two-date workbook evidence is accepted; physical identification of a wheel between PT and FI remains a plant decision.

## Round R78 (Astra's review of R77)

| Finding | R78 |
|---|---|
| M1 a visible v1 card overrode a lookup that said v2 | When the lookup answers for a chosen booking at another version, or says it can no longer be chosen, while the card on screen still shows the old version or state, the choice is marked **changed**: "version 1 on this screen, version 2 in the register now: choose it again" (or "decided meanwhile"). Confirm stays off and the booking must be chosen again from a fresh selection; the card is never preferred to the lookup's answer. Test `r78_workflow.js m1_lookup_newer_than_card` (two modes: v2 in the lookup, decided in the lookup) |
| M2 `memberKnown` did not check the fields it shows | A resolved member counts only when the fields shown on the confirmation agree with each other: the same booking number and version as the choice; a maker named; a booking time that parses; a payload that is an object (not a list); an integer quantity of 0 or more. By kind: a rejection needs a category and its payload quantity equals the booked wheels; a rework needs its stage and its payload operations equal the booked operations; every other kind counts one. Anything else keeps Confirm off with "could not be shown in full… Press Refresh." Test `m2_member_contradiction`: one agreeing case (Confirm on, "1 bookings, 1 wheel") and six contradictions (quantity 0 beside payload 1, fractional quantity, list payload, empty booking time, no maker, a lookup with quantity 0 that the card agrees with): all keep Confirm off |
| M3 the size check ran after the stamp; resolve read the whole range | The count and its `range_too_large` refusal come **before** the scope stamp, so a refused range never stamps or reads pages (test `R78_M3_a_range_over_the_limit_is_refused_before_its_stamp`, hook `ScopeStamped`: 0 calls). `review/rows/resolve` reads only the chosen booking numbers (`RegisterQuery.Ids`) under the same scope, filters and stamp, so a lookup reads one page however large the range (test `R78_M3_a_lookup_reads_only_the_chosen_bookings`: at most 2 pages, all in attempt 1; an id outside the scope is absent). Review rows load the amendment chains of every booking with a rework or leak result in batches (`ChainsAsync`, 500 roots per query) instead of four queries per booking. **Measured** (`R78_M3_a_range_of_20000_bookings_measured`, synthetic: 10,000 MR CHATTERING rejections and 10,000 reworks each with a PASS): see `r78_measure.json` |
| M4 the cover stamp read every cover; the amendment stamp one level | The cover part of the stamp reads only covers of the requested covered shops that overlap the requested dates and shift (`CoversOf`); a cover on another day is granted during the read and the read stays at attempt 1 (`R78_M4_a_cover_on_another_day_does_not_read_the_range_again`). The amendment part stamps the **whole chain**, level by level with a seen set (`R78_M4_an_amendment_of_an_amendment_reads_the_range_again`: a second-level amendment between pages starts attempt 2). After the second stamp the signer's access is read again (`ReadAccessAsync`, no tracking: active, role); a change refuses the read `403 access_changed` "Your access to the register changed while this range was read, so nothing is shown. Sign in again." (`R78_M4_a_role_removed_during_the_read_is_refused`) |
| L1 without AbortController, a free lock with an unanswered GET was stranded | The lookup's GET is raced with a one-minute bound (`OUTCOME_TIMEOUT_MS`); when it expires the check ends, the lock is released and the signer is told "the register did not answer within a minute. This check has ended, and a late answer will not be used. Check again." The late answer is swallowed and never read. Test `l1_free_lock_bounded` (real 60 s): ended after 60.3 s, the lock free, a second check reads at once, the late PASS unused (stored record unchanged), 2 GETs, 1 POST |
| L2 phase three reused the R59 evidence database | `run.sh` phase three creates its own `QRR77_*` databases, seeds them with `seed.js` and runs `r77_rehearsal.js` there; `r77_rehearsal.json` names its database (`QRR77_Master`) |

**Also:** `i18n_check.js` now finds server refusals whose result type has nested generics; it found two without Hindi (the new `access_changed` and "Only operators punch at a station."), both added.

**Upgrade:** no schema change and no script. The tablet bundle changes (R78 bundle in `sw.js`). The R76 upgrade note stands.

**Supervised tablet trial (plan, not run here):** run the mixed-build and storage-limit cases apart from the all-R78 run; add the same-row v1/v2 disagreement (two tabs, one approves version 2 of a booking while the other still shows version 1 chosen): the second tab must say "choose it again" and send nothing. Record for every case the POST count, the stored decision count, the reminder in each tab and the actual lock wait.

**Decision (Astra, R77 review):** one supervised release-signed tablet on the isolated synthetic instance, **yes, for diagnosis** (mixed builds run separately). Plant-server installation, parallel running and live capture: **on hold**. The plant sheets and the DPR stay in use.

## Round R79 (Astra's review of R78)

| Finding | R79 |
|---|---|
| H1 a leak test with no result counted on the confirmation and read as Pass | A resolved member counts only when its payload meets the server's own rules for its kind (`payloadKnown`). **Rejection:** a known category, a defect where the category needs one (Casting, MR, CRAM), and a positive whole quantity equal to the booked wheels. **Rework:** positive whole operations equal to the booked operations; a booking-point stage needs its point, operation and defect, and any other stage must be one of the earlier stages and operations. **Leak test:** one wheel, a wheel number, and a result of Pass or Fail. **Production:** one booking, a machine, and a whole count from 0 to 99,999. **Transfer:** a direction of Transfer or Return, two different known places, and a positive whole quantity. **WIP count:** area HT or MC, opening, closing or none, and a count from 0 to 999,999. An unknown kind never counts. A leak test with no result reads "Leak test · wheel … · result not recorded", never Pass. Test `r79_workflow.js h1_every_kind_checked`: one valid case per kind (Confirm on) and fourteen incomplete or contradictory ones (Confirm off, "could not be shown in full") |
| M1 the card and lookup at the same version were not compared | The details shown on the confirmation (quantity, payload in canonical form, maker, booked by, time, station, machine, casting date) are compared between the card and the lookup. When they differ at the same version, the choice is marked changed: "The details on this screen differ from the register's for the same version {0}. Take this booking out…". When the same booking is answered twice in one lookup with different row, version, details or eligibility, the lookup counts as failed. The drill shows the looked-up entry wherever it is the same row, version and details. Test `m1_same_version_details` |
| L1 "choose it again" left the v1 card on screen | The wording is now: "This screen shows version 1. The register now holds version 2. Take this booking out (the list is then read again), check the corrected entry and choose it again." "Take out" and "Take the changed bookings out" read the list again when a removed choice was changed or disputed, so the corrected entry replaces the old card. When the open row is gone from the list but choices remain, the tablet says so (`#rowGone`) and offers "Clear these choices". Test `l1_reselect_corrected_entry`: taken out, read again, v2 chosen, one group POST at version 2. Screenshots `l1_v1_card_v2_register`, `l1_row_gone` |
| M2 a deep-page refresh re-read the whole range for each page | **Server:** a row page (`rowKey`) reads only that row's station, day, shift and kind (`RowKeyScope`; a key outside the dates, shift or stations asked for answers no rows and reads nothing). The new `through=<booking id>` returns the row from its first booking up to and including that one in one answer, at most 51 pages (`ThroughPages`), with the row's digest and the cursor after it. `through` needs `rowKey` and cannot come with `after` (`cursor_invalid`). **Tablet:** a refresh that must restore page *n* makes one `through` read. On a digest change it starts the row again. When the booking is beyond 51 pages, the answer stops there and no page is read after it. The R76 note then says the row was shown further than the bookings read again (`r76_workflow.js m3_selected_beyond_loaded_pages`, 52 bookings of one a page). A server without `through` answers only its first page, and the tablet then falls back to the page loop. Tests `R79_M2_a_row_page_reads_only_that_rows_bookings`, `R79_M2_through_reads_a_row_up_to_a_booking_in_one_answer`, `r79_workflow.js m2_refresh_one_read` (2 reads with `through`, 5 without). **Measured** on 20,000 synthetic bookings (`R79_M2_a_deep_page_refresh_of_20000_bookings_measured`, `r79_measure.json`); the before and after figures are below |
| M3 a late answer of an ended check still acted | A check that has ended (bounded at one minute, or aborted) ignores its own late answer completely. A late 401 does not end the session. A late failure does not mark the tablet Offline. A late success does not mark it Online. The signer is told "The answer came after this check had ended, so it was not used." Tests `m3_late_401_after_bound`, `m3_late_failure_after_newer`, `m3_abort_at_bound_online`, `m3_late_401_after_new_signin` |
| M4 access taken away after the second stamp was not seen | After the second stamp the server works out the signer's scope again (shops, covers, stations) and reads the account again. A different scope, an inactive account or another role refuses the read: `403 access_changed`. The tablet shows the server's sentence (`#accessChanged`, role alert) instead of "Press Refresh". Tests `R79_M4_a_shop_taken_away_during_the_final_stamp_is_refused`, `R79_M4_a_lookup_whose_shop_is_taken_away_during_the_final_stamp_is_refused` (hook `FinalStamped`), `r79_workflow.js m4_access_changed_said` |

**Measurement (synthetic, one machine; in-process API and SQL Server in Docker; logging as in `appsettings.json`):**

| Read | R78 (`3eb89c5`) | R79 |
|---|---|---|
| Rows of the range (first read) | 4,708 ms, 11 SQL pages, 1,301 MB allocated, 100 bookings | 5,454 ms, 11 SQL pages, 1,302 MB allocated, 100 bookings |
| One further page of the rework row | 4,603 ms, 11 SQL pages, 1,243 MB allocated, 100 bookings | 5,095 ms, 6 SQL pages, 1,137 MB allocated, 100 bookings |
| Refresh to page 51 by 50 page reads | 230,054 ms, 550 SQL pages, 59,775 MB allocated, 5,100 bookings | 197,358 ms, 300 SQL pages, 54,245 MB allocated, 5,100 bookings |
| Refresh to page 51 by one `through` read | 4,550 ms, 11 SQL pages, 1,180 MB allocated, 100 bookings | 3,828 ms, 6 SQL pages, 1,126 MB allocated, 5,100 bookings |
| Two reviewers refresh to page 51 at once | 5,629 ms, 22 SQL pages, 2,431 MB allocated, 200 bookings | 4,433 ms, 12 SQL pages, 2,469 MB allocated, 10,200 bookings |
| Peak working set (whole process, highest so far) | 1,814 MB | 1,625 MB |
| Bookings made meanwhile in an unrelated shop; reads started again | 63; 0 | 137; 0 |

The rework row holds 10,000 bookings, and every read of it still reads the whole row to work out its digest, so one page costs about as much as the row. R79 makes two changes. A row page reads 6 SQL pages instead of 11, because it skips the other row. A refresh needs one `through` read instead of 50 page reads: 3.8 s against 230 s on R78. R78 ignores `through` and answers one page of 100. Timings on this shared machine vary by about a fifth between runs; the first read is the same work in both builds.

**Astra's answers, recorded:**
- Treating a booking moved to another row as changed (M1, R78): accepted.
- The quantity rules (M2, R78): accepted.
- Loading amendment chains in batches (`ChainsAsync`, R78): accepted. Equivalence tests against the per-booking read are welcome where feasible. None was added this round; the R78 chain tests still cover the batched read.
- Reading only the covers that overlap the dates asked for (`CoversOf`): accepted.
- The 60 s lookup and 75 s lock limits stay as they are.

**Upgrade:** no schema change and no script. The tablet bundle changes (R79 bundle in `sw.js`). An R78 server ignores `through`, so an R79 tablet against it falls back to page reads. An R78 tablet against an R79 server is unchanged.

**Supervised tablet trial (plan, not run here):** run each case below on the isolated synthetic instance and record the POST count, the stored decision count, the reminder in each tab and the actual lock wait.

| # | Case | Expected |
|---|---|---|
| 1 | All tablets on R79 (baseline) | Choose, confirm and send as usual; one POST per confirmation |
| 2 | The same row corrected v1 → v2 in a second tab | First tab: "This screen shows version 1. The register now holds version 2…"; Take out reads the list again; choosing v2 sends at version 2 |
| 3 | A chosen booking moved to another row | Marked changed; nothing sent until it is taken out and chosen again |
| 4 | A leak test with no result recorded | "result not recorded"; Confirm off |
| 5 | A result whose reply is lost | Kept and looked up, never sent twice |
| 6 | A lookup that does not answer within a minute | The check ends; a late answer is not used and changes nothing |
| 7 | A late 401 after the check ended, or after signing in again | The session stays |
| 8 | The tablet's storage refuses a write | The R72–R78 storage behaviour, unchanged |
| 9 | Mixed R76, R77, R78 and R79 tabs on one tablet | Run apart from the all-R79 run; record what each tab says and sends |
| 10 | Calendar outage and recovery | Retryable note; reads resume after recovery |
| 11 | A selection on page 52 or deeper | Refresh restores it in one `through` read |
| 12 | The largest range | Measured separately, not during the trial |

**Decision (Astra, R78 review):** R78 is fit for the supervised diagnostic tablet trial, and R79 keeps it so. One supervised release-signed tablet on the isolated synthetic instance: **yes, for diagnosis**. Plant-server installation, parallel running and live capture: **on hold**. The plant sheets and the DPR stay in use.

## Round R80 (the owner's review of R79)

The owner tested R79 (`de1fb99`) on synthetic data and a disposable SQL Server: unit 641/641, integration 263/264, R79 browser tests 9/9, register asset checks 14/14, Hindi passed. Three issues were to be resolved before approving R79.

| Issue | R80 |
|---|---|
| 1. The tablet accepted a transfer of 100,000; the server's limit is 99,999 | **Confirmation of chosen bookings** (`payloadKnown`): a booking counts only within the server's own bounds (`RegisterRules`): a rejection's wheels, a rework's operations and a transfer's quantity 1 to 99,999 (`posQty`, was any positive whole number up to 2,147,483,647); a production count 0 to 99,999; a WIP count 0 to 999,999. A leak test also needs its casting date (a real `yyyy-mm-dd` day), as the server requires; R79 did not check it. Outside these bounds the choice reads "could not be shown in full" and Confirm stays off. **Operator form:** the browser already stopped Save at the input's `max` (99,999), with its own English message. The tablet's own check now holds the same bounds where the browser does not check: "Enter a number of 99999 or less." for produced, rejected, reworked and moved quantities, and "Enter a number of 999999 or less." for a WIP count (both with Hindi). The WIP count's input now allows 999,999, as the server does (it allowed 99,999). Tests `r80_workflow.js q1_bounds_in_confirmation` (13 cases: 99,999 and 999,999 confirmable, 100,000 and 1,000,000 not, a leak test without or with an unreadable casting date not) and `q1_form_bounds` (100,000 not sent by either check; 99,999 sent). The server was already right: `RegisterRules.Pos` refuses 100,000 |
| 2. A 32-day inclusive range passed the stated 31-day limit | "Up to 31 days" counts both ends. The review summary, the review rows, the resolve of chosen bookings and the sheet views refused only from 33 days (`to − from > 31`); they now refuse from 32 (`> 30`), with the same `range_invalid` and "Choose a range of up to 31 days." The period reports (93 days) and `ReportService` were already inclusive. **Tablet:** on the review screen and the rejection sheets, moving one date more than 31 days from the other moves the other with it (From + 30, or To − 30), and the screen says "A range can be up to 31 days, so the other date was moved." (Hindi added). Tests `R80_a_range_is_up_to_31_days_counting_both_ends_on_every_review_and_sheet_read` (31 and 1 days read, 32 and 40 refused, on all four reads) and `r80_workflow.js q2_range_31_days` |
| 3. A pagination test failed because another test populated the same date | Found by listing every integration test's days (literal dates and their offsets) and checking which reads are not narrowed to the test's own rows. **`R57_M1_a_page_after_the_last_entry_shown…`** pages every station's Submitted bookings of its day, 2033-04-04. **`R57_H3_a_booking_returned_after_handover…`** books again onto 2033-04-04 (its day + 1) at the same station. Run after H3, M1's first page began with H3's booking. Reproduced on R79 by running H3 and then M1 in one database: `Expected [84c0…, 2b42…] Actual [3612…, 84c0…]`. M1 now has a day of its own (2033-04-14, used by no other test). The same order then passes. The other overlaps found were checked and do not change what the tests read: R56_H4 and R56_M1 (M1 books on 03-06; 03-04 is only a casting date); R79's row-page test (its date + 3 is a key outside the range asked for, which reads nothing); R60, R61 and R62 (R60 and R61 read by their own machine; R62's GDC-wide read still passed with 250 extra GDC rows put into its range first) |

**Not mirrored on the tablet, stated as it is:** the rejection rules that tie the category to the detection and source stages (warm-up at GDC only, casting defects at GDC or Post Operations, and so on) and the rework work location are checked by the server only. The tablet sets the stages from the station and the category; a booking that breaks a stage rule is refused by the server, and the form shows the server's sentence.

**Upgrade:** no schema change and no script. The tablet bundle changes (R80 bundle in `sw.js`). An R80 server refuses a 32-day range from an R79 tablet with `range_invalid` and its sentence; the R80 tablet never asks for one.

**Decision (Astra, R78 review), unchanged:** one supervised release-signed tablet on the isolated synthetic instance: **yes, for diagnosis**. Plant-server installation, parallel running and live capture: **on hold**. The plant sheets and the DPR stay in use.

## Round R81 (Astra's review of R80)

Astra's decision on R80: R80 resolves the owner's three R79 issues, and the combined R79/R80 build is approved for one supervised release-signed tablet on the isolated synthetic instance, for diagnosis only. Plant-server installation, parallel running, live capture and retiring the plant sheets or the DPR stay **on hold**. R81 carries Astra's M1, L1 and L2 and the range-note suggestion.

| Finding | R81 |
|---|---|
| M1. Invalid casting dates remained confirmable | `isoDay` now takes exactly `yyyy-mm-dd` and a real day: year 1 to 9999 (as the server's `DateOnly`), month 1 to 12, and a day that month has. R80 read the first ten characters through `Date.parse`, which rolls 2031-02-29 over to 1 March, takes year 0 and ignored trailing text. The calendar rule is one helper, `realDate`, now used by both the casting date and the server-time reader (`timeOf`), which had its own copy. On the operator form, a casting date that is not a real day is refused with "Enter the wheel's casting date.". Test `r81_workflow.js m1_casting_dates_in_confirmation`: 2032-02-29 is confirmable; 2031-02-29, 2032-04-31, 0000-01-01, 2032-01-01junk, 2032-02-29T00:00:00 and "soon" are not, and nothing is sent |
| L1. Keep native validation enabled | The browser's own checks stay on. They are not turned off, and the `novalidate` property name is left as it is. Each control the browser finds wrong is given the tablet's sentence (`setCustomValidity` on the `invalid` event) before the browser shows it, so its message is in the tablet's words and language: "Enter a whole number.", "Enter a number of 99999 or less." (or 999999, or another highest number), "Enter a number of {0} or more.", "Choose a date on or before {0}." (the latest casting date), "Choose a date on or after {0}.", "Enter the complete date.", "Fill in this field.". The sentence is cleared on the next input, so the browser judges a changed value afresh. The tablet's own check (`check()`) now also refuses fractions ("Enter a whole number.") for parts made, rejected, reworked, moved and counted. Test `r81_workflow.js l1_form_messages`, in English and in Hindi: 1.5 and 100,000 are stopped by the browser with the tablet's sentence; 1.5 is refused by the tablet's own check with the browser's check off; a casting date after the production day is stopped with the latest date named; 2 is sent |
| Range note (Astra's suggestion) | The note names the date that moved and its new value: "The maximum range is 31 days. To date changed to 21 February 2032." (or "From date changed to …"). A From chosen after To, or a To before From, now says so too: "To date changed to {0}, so it is not before the From date." / "From date changed to {0}, so it is not after the To date.". In R80 that case moved the date silently. All with Hindi. Test `r81_workflow.js l1_range_notes` |
| L2. Timing-sensitive browser assertions | Walkthrough check 09 waits (bounded, 30 s) for either valid state of the handover view (the *Close shift* button, or the shift already Closed with who worked it), then for the closed state, instead of network idle plus 150 ms. The R59 weld-row step waits for the recorded line or either state of the row's button (*Open* or *Close*), opens the row only when it is closed, then waits for the recorded line. R80 waited only for *Open*, which a redrawn open row never shows. The business assertions are unchanged |
| Isolation (Astra's recommendation) | `R61_H3_H4_a_month_end_HOD_correction…` reads exact handover totals of its shop and shift (1 awaiting another HOD, 1 awaiting verification). It shared 29 May 2034 with R60, R61_H6 and R62, and now has a month-end day of its own, 27 July 2034, with July closed on 5 August. The other shared days Astra listed assert specific booking identities or outcomes and are left as they are |

**Older checks changed:** `r80_workflow.js q2_range_31_days` accepts the new note wording as well as R80's.

**Upgrade:** no schema change and no script. The tablet bundle changes (R81 bundle in `sw.js`). Mixed builds are not affected: the server is unchanged.

**Decision (Astra, R80 review):** the combined R79/R80 build is approved for one supervised release-signed tablet on the isolated synthetic instance, for diagnosis, with mixed builds run separately. Physical tablet acceptance is still required. Plant-server installation, parallel running, live capture and retiring the plant sheets or the DPR: **on hold**. The plant sheets and the DPR stay in use.

## Round R82 (Astra's review of R81)

Astra's decision on R81: the combined R79/R80/R81 build is approved for one supervised release-signed tablet on the isolated synthetic instance, for diagnosis, with mixed-build cases run separately. Physical tablet acceptance is pending. Plant-server installation, parallel running, live capture and retiring the plant sheets or the DPR stay **on hold**. R82 carries Astra's M1, M2, L1 and L2, the shorter wording for a range turned round, and the two maintenance points on the browser's checks.

| Finding | R82 |
|---|---|
| M1. Impossible rejection casting dates remained confirmable | The confirmation of chosen bookings (`payloadKnown`) now refuses, for every kind, a casting date that the booking carries and that is not a real day written exactly (`isoDay`). This covers both the payload's casting date and the booking's own. A casting date that is absent (no key, or null) keeps each kind's rule: optional on a rejection, required on a leak test. R81 checked only the leak test's. The date formatters (`fmtDate`, `fmtShort`, `fmtLongDate`) now format only a real day. Anything else is shown as written ("Cast on 2031-02-29"), never rolled over by `Date` to "Sat, Mar 1 2031". A missing day reads "–". An empty casting date is refused in the confirmation, because the form never sends one (it sends none). Test `r82_workflow.js m1_rejection_casting_date`: a CRAM rejection found at PT with 2031-02-29, 2032-04-31, 0000-01-01, 2032-01-01junk or "" in its payload, or 2031-02-29 on the booking, is not confirmable and nothing is sent. 2032-02-29, null and no casting date are confirmable |
| M2. Booking timestamps bypassed the strict calendar | `memberKnown` reads the booking time with `timeOf`, the strict reader already used for every other server time (a real day, a time of day, a real offset), instead of `Date.parse`. Test `r82_workflow.js m2_booking_time`: 2031-02-29T07:02:00Z, 2032-02-30T07:02:00Z and 25 o'clock are not confirmable. A time without an offset and a time with seven decimal places are confirmable |
| Answer 2. Maintenance of the browser's checks | The whole-number sentence is given to number inputs only (another control keeps the browser's message). The tablet now clears only a sentence it set itself (a `WeakSet` of the controls it gave one to). A custom error set by any other check stays, and is what the browser says, until that check clears it. Test `r82_workflow.js l1_validity_ownership` |
| Answer 3. Range turned round | "To date changed to {0} to match the From date." / "From date changed to {0} to match the To date.". The Hindi is as Astra proposed: "“तक” की तारीख “से” के बराबर कर दी गई। नई तारीख {0} है।" (and the From form). The 31-day notes are unchanged. Test `r82_workflow.js l1_range_order_wording`, in English and Hindi |
| L1. Bounded waits could pass on an unrelated state | Walkthrough check 09 now waits (bounded, 30 s) until five things hold together: the filters show GDC, day 1, shift A; the server's answer for exactly that shift has arrived; the card's own chip reads "Shop-shift: Closed"; its row of who worked has the operator at GDC-CAST, handed over; and that answer says Closed, with that operator's handover. The R59 weld row captures the booking the dialog decided, from the decision the tablet sends (number and version). It then waits for that booking's card, by its reference, to carry "Rework PASS recorded by", opening the row again if a redraw closed it. It also reads that booking from the server: a PASS at that version, still Submitted. In both checks a timeout is a FAIL that says what was on screen, with a capture `FAILED_*.jpg` |
| L2. Another handover assertion read too early | B3 H4 presses Close only once the card for GDC, day 2, shift B shows its Close button. It then waits (bounded) for the answer after the close and the card drawn from it: chip "Shop-shift: Shift ended — exceptions open", the exception "Handover not confirmed: Synthetic Operator GDC at GDC-CAST", the operator listed under *Handover not confirmed*, their row "Not handed over", and the server's answer listing their pending handover. Astra's failed run is kept in the evidence record (the R82 evidence section quotes it) |

**Older checks changed:** `r81_workflow.js l1_range_notes` accepts R81's or R82's wording for a range turned round. `b14_recovery.js` runs `r82_workflow.js` after `r81_workflow.js`.

**Upgrade:** no schema change and no script. The tablet bundle changes (R82 bundle in `sw.js`). The server is unchanged. An R81 tablet still confirms an impossible rejection casting date or booking time that a server answer carries; the server's typed fields keep such values out of normal answers.

**Decision (Astra, R81 review):** the combined R79/R80/R81 build is approved for one supervised release-signed tablet on the isolated synthetic instance, for diagnosis, with mixed-build cases run separately. Physical tablet acceptance is pending. Plant-server installation, parallel running, live capture and retiring the plant sheets or the DPR: **on hold**. The plant sheets and the DPR stay in use.

### R82 review follow-up

The tablet checks the production day, booking time, casting dates and payload before a positive decision. This applies to individual decisions as well as selected groups. If a booking and its payload both give a casting date, the days must agree. Reviewers can still return an unreadable booking for correction. A missing rejection casting date remains optional in the confirmation. A leak test still needs one.

Cards and confirmations use the same timestamp reader as receipts. An explicit offset is applied once, and time ordering includes the fractional digits after milliseconds. If another validator replaces a tablet message, the tablet leaves the replacement alone.

The synthetic checks in `r82_workflow.js` cover individual decisions, disagreement between dates, invalid production days, offsets across midnight and both orders of custom validation. Run `node tools/register/e2e/r82_workflow.js` with Playwright and Chromium available. The recovery suite includes these checks. The R64 and R65 synthetic machining fixtures use booking point 3A and group G3A for their named operations.

For the real-API checks, run SQL integration separately from the register walkthrough. The handover checks match fresh answers to the shift and operator, including the final B3 close. The period and R77 checks wait for the report rows. R59 compares the selected weld and version with the decision request, visible receipt and stored result. The R77 storage fixture installs the old record and its simulated cap in one browser task.

A submission card needs exactly one record for the current version. If it is missing or ambiguous, the tablet asks for a refresh and leaves other cards usable. A malformed submission time blocks approval. Return remains available for an unreadable booking only when its ID and version identify it unambiguously.

Void as duplicate requires two readable bookings. The reviewer compares the references, versions, stations, times, makers and quantities, explicitly selects the original and gives a reason. The tablet excludes repeated IDs and candidates outside the shop, production day, shift or booking kind. The server still receives the original booking ID only. The `current_versions` and `duplicate_decisions` checks exercise these paths, bringing the R82 workflow to seven checks.

This update changes the tablet bundle. No schema or server upgrade is required. The supervised physical tablet trial and plant holds remain unchanged.

### R82 Fable check

A Fable check of the follow-up found no High issue. It found two Medium issues and seven Low ones, all fixed on the tablet:

- **Repeated booking ID (M1).** The same booking ID can appear twice in one list, in any letter case. Neither card can then be decided: Approve, Verify, Correct Entry, Return and Void are all held. This covers the review rows, the summary drill-down, the amendments list, the HOD queues and the operator's list. Other cards stay usable. As first delivered (`791c297`), this was checked within one row only; Astra's R82 review below widens it to the whole answer.
- **Unreadable cards (M2, L4, L5, L7).** A reviewer's unreadable card now has a **Refresh** button beside the note. Each held decision button points to the note (`aria-describedby`), and a held Void is explained the same way. The note appears only where something is held. The operator, who decides nothing, sees "This booking could not be shown in full."
- **Production day (L1, L2).** When the production day cannot be read, the screen says "The production day could not be read. Press Try again." After a retry, the focus returns to **Try again**.
- **Void dialog (L3, L4).** The dialog labels both bookings: "Booking to void: …" and "Original: …". If no original is chosen, the list is marked invalid and takes the focus. The request to choose clears once an original is chosen.
- **Validity message (L6).** A validity message the tablet set on a field is cleared once it no longer applies.

The Fable check brought the R82 workflow to eight checks:

- `repeated_ids` is new.
- `current_versions` and `duplicate_decisions` now also check the Refresh button, the labels and the focus.

The change touches the tablet bundle only. There is no schema or server change.

### Astra's R82 reviews (M1, L1, M1 paging, M1 refresh)

Astra kept PR #81 in draft for M1, then for its paging case, then for its refresh case (twice: a current server, then an older one). All of them are fixed on the tablet:

- **M1. A repeated ID across rows.** Astra reproduced one booking ID under two defects of one summary answer. Approve, Return and the row's group approval stayed available, and the group was sent. The tablet now marks repeated IDs over the whole answer as soon as it arrives, before grouping or filtering:
  - every entry of the summary answer;
  - every row of the paged row answer, together with the further pages shown of the open row (each copy kept; see the paging case below).

  In both views, a booking whose ID is repeated anywhere in that answer cannot be decided from any card. It is never a group member and cannot be selected for a group. Its card says it could not be shown in full. In the summary view, the row's group bar also says how many bookings were left out ("1 booking in this row could not be shown in full and is not included."). The other bookings of each row are decided as before. The marking stays within one answer: the HOD queue, the amendments list and the rework list are separate answers, and each is checked on its own.
- **L1. A quantity changed without an input event.** A script or an assistive tool can set a field's value without an input event. Save then failed, for two reasons: the form's values were updated only on input, and the tablet's own sentence ("Enter a whole number.") stayed on the field. Now, at Save and at Save and book the next:
  - every number field is read as it is on screen;
  - the tablet's own sentences are taken off first, so the browser judges each value afresh and the sentence returns only where the value is still wrong.

  A custom error set by another check is still kept. Text fields (wheel number, remarks, notes) are still read on input only.
- **M1, paging. A repeated ID on a later page.** Astra's second review found the same gap across the pages of one row. Two bookings with the same ID and version but different quantities (1 and 9) came on successive pages. When the tablet joined a further page to the row, it dropped every booking whose ID an earlier page had shown. So the second copy never reached the repeated-ID check, and Verify was sent for the first. This joining had been in place since R75.
  - A further page now keeps every booking it brings. Both copies are then marked as repeated, and neither can be decided.
  - A booking ticked for the group before its repeat arrived keeps one box, so it can be taken out. Until then, Confirm is held and the bar says the chosen booking could not be shown in full. Once it is taken out, it has no box, and the other bookings can be confirmed.
  - A booking ID never has more than one selection box, even when two cards show it.
- **M1, refresh. A repeated ID shown last, then Refresh.** Astra's third review found the same gap after Refresh. A refresh reads the open row again as far as it was shown, and the tablet kept how far as the ID of the last booking shown. With the repeated copy shown last, page 1 already held that ID. So only page 1 was read again, the later copy was gone, nothing was marked, and Correct Entry sent Verify for the first copy. This stopping point dated from R76.
  - How far is now the number of bookings shown, which a repeated ID cannot make ambiguous. The ID is still what the tablet asks the server for (`through`).
  - Only a `through` answer longer than the first page shows that the server knows `through`. An answer as long as the first page is read on page by page. It may come from an older server that ignores `through`, or from one that stopped at an earlier copy on the first page. As first delivered (`bba52a9`), the tablet treated an answer that merely contained the ID as the whole re-read. Astra's fourth review found the result: with pages [A, B] and [A] on a server that ignores `through`, the second A was lost again and Verify was sent.
  - A longer answer that ends at a booking with that ID, short of the number shown, stopped at an earlier copy. The tablet keeps it and reads on, page by page, within the same bound of 50 pages.
  - A longer answer that ends elsewhere short of the number is the capped re-read (51 pages). As before, no page is read after it, and the screen says the row was shown further.

New checks: `repeated_across_rows`, `l1_programmatic_value`, `repeated_across_pages` and `repeated_after_refresh`. The last runs two layouts, pages [A] [A] [B] and pages [A, B] [A], each on a server with `through` and on one that ignores it. The R82 workflow now has twelve checks. On `65991b8` only `repeated_across_pages` and `repeated_after_refresh` fail. On `7cb0375` and `bba52a9`, the commits Astra reviewed third and fourth, only `repeated_after_refresh` fails (11 of 12); on `bba52a9` only its [A, B] [A] case on a server that ignores `through` fails. The change touches the tablet bundle only, with no schema or server change.

### R82 final Fable and Sonnet check (all pages: data and formulas, fonts and layout, Hindi)

A complete Fable check and a complete Sonnet check read every page, the server's figures and the screenshots. No rate arithmetic was wrong (Σ rejects ÷ Σ production, rounded to two places, never an average of daily rates). The findings below were confirmed in the code before fixing; synthetic data only.

**Figures (server).**
- **Die rates (Fable H1).** The Period screen's die table counted every approved reject, while the rate tiles beside it leave out the rejects of a machine-shift with no production count. A die with a missing count kept those rejects with no wheels to divide them, so it could be ranked worst. Die rows are now read on the rate basis (`PeriodFacts.Kept`); the left-out rejects stay listed under "Left out of the rates".
- **Top 3 defects (Fable H2, Sonnet M4).** The morning list could be headed by machine setting usage, which adds 0 to rejection (plant rule, 7 Dec). Setting is now left out (`RejectCategory.CountsAsRejection`), and categories are shown by their labels ("Warm-up", not `WarmUp`).
- **Machine state (Fable H3).** A machine with only setting usage showed "Ran with rejects" and was never asked to confirm zero rejects. Setting is no longer counted as rejects, on the server (`MachineShiftRules.Classify`) and on the operator's machine board; such a machine needs its zero confirmed like any other.
- **Old dashboard setting note (Fable M4).** A viewer who cannot see the machining shops was shown the 30 Nov sentence "Machine setting counts in CR" for a period entirely on or after 7 Dec. No transfer note is made for such a period now.

**Booking points screen.**
- **Hindi (Sonnet M1, Fable M2, M3).** The sheet rules, the bridge's cells and notes, the server's notes and the CR working line were in English in Hindi mode. They now have Hindi, including the composed sentences (patterns for values such as "Bridge "…": the sheet shows 4, the register 3."). The CR working key now matches the server's current sentence ("setting usage adds 0").
- **Bridge column (Fable M1).** "Agrees" sat beside a DPR figure that differs by rule (setting 0, unmapped rework). The column is now "Sheet = register"; the notes say why the DPR figure differs.
- **Phone layout (Sonnet M2).** On a phone the bridge reads as one card per measure: the measure, then each figure under its label.
- A real 0 Total prints 0, not a dash (Fable L2).

**Other pages.**
- **Refresh and Try again (Sonnet M5, Fable L6).** Morning and Period have a Refresh button (the provisional note asks for one). A screen that cannot be read offers Try again.
- **Dashboard links (Sonnet M3, Fable L5).** The Quality web dashboard offers Booking points to the roles the register offers it to. "To review" matches the register's own tab.
- **Layout (Fable M5, M6, L8, L9, L11; Sonnet L1, L3, L4).** On a phone the header scrolls away instead of covering about 200 px. A focused heading or field is never left under the header (`scroll-padding-top`). Filters are wide enough to read their values (14 rem). Header buttons and `details` summaries are 48 px, and text links have a taller tap area. Hindi headings have room for vowel signs (line height 1.45). The morning rework table has column headings.
- Stale comments and README lines that still described setting as counted in CR are corrected (Fable L4, Sonnet L5).

**Not changed, with the reason.** "1 wheels" in the three-figures sentence (Fable L3) needs singular templates for three counts in one sentence; left for a wording round. Fable L7 (today taken as the UTC date in the DPR month build) depends on the plant's time zone, which is not configured; it is noted for the plant set-up. The register stays light while the dashboard follows dark mode (Fable L12): a design decision for the owner. The verifier's summary table on a phone (Fable M7) still scrolls sideways to its counts, with the scroll hint.

Tests: unit `Setting_usage_alone_is_not_rejects_in_the_machine_state` and `Die_rates_leave_out_rejects_of_a_machine_shift_with_no_count`; integration: the R59 revised headline test also checks that the Top 3 leaves setting out, and the R60 setting-usage test checks a GDC-only viewer gets no transfer note after 7 Dec. The walkthrough expects Booking points among the dashboard's register tabs. There is no schema change.

### R82 second check: a complete Sonnet check, then a complete Fable check

After the fixes above, a second complete Sonnet check and then a second complete Fable check read every page, the server's figures, the DPR export and about 40 screenshots each. Each finding was confirmed in the code before fixing; synthetic data only.

**Sonnet check.**
- **Operator summary (A).** "My bookings: summary" added machine setting usage to "Rejected wheels" (CRAM 2 + MR 1 + setting 1 printed 4). Setting usage now has its own line, "Setting usage (adds 0)".
- **Post Operations casting day (B).** Post Operations books no machine and no casting day (booking point 2), yet the server's sentence and the sheet flag said its casting day and shift are recorded. Only PT and FI record them now, on the server (`RegisterValidation`), on the sheet (`SheetView.CastingDayShift`) and in the tablet's payload.
- **Hindi (M1, M2, C).** The period's "8 Dec S1 GDC: 2 machine counts missing, left out" line and 45 entry checks (`RegisterValidation`, `RegisterMasterRules`: warm-up at GDC only, retired model or die, the booking-point and matrix rules) had no Hindi. They have it now, as entries or patterns. A refusal made of several checks is translated sentence by sentence, and a known message of two sentences is found whole. `tools/register/i18n_check.js` now also reads `RegisterRules.cs`, so a new check without Hindi fails the check (187 server sentences, up from 142).
- **Dashboard rounding.** The dashboard printed rates with `toFixed`, which works on the binary value (29 ÷ 20,000 printed 0.14%; the register prints 0.15%). Rates now round half away from zero, as the register does. The By-shop setting note says "from 7 Dec setting usage adds 0".
- **Screens (L3–L9, G, J).** WIP headings sit right-aligned over their figures. Unnamed headings have a screen-reader name. A heading cell is a column heading unless it heads a row. Each rejection-sheet row has its model as the row heading. Tooltips are translated. "Left out" is said once under the morning tiles instead of on every tile. A cleared date box shows the date still in use. Close shift, Reopen and Record as not worked send one request per tap. Text links have a 48 px tap area.

**Fable check.**
- **Hindi labels in composed lines (1).** The stage, category, kind and rework-stage labels were chosen after translating, so "Reject · Warm-up × 2" and "Found at GDC (casting)" stayed English in Hindi. The chosen label is translated now.
- **Page width (2).** A screen-reader-only heading inside a wide table could widen the whole page on a phone. Each scrolling table is now its own positioning box.
- **Focus (3), dates (5).** After a cancelled dialog, focus returns to its button. Every date box (shop and day, booking points, review range) shows the date still in use when cleared.
- **Confirmed zero (4).** The operator's machine board said "Ran, no rejects (confirmed)" when only one of two counts was ticked; the handover (server) asks for every count that ran. The board now follows the server.
- **Hindi source line (6).** "Historical workbook period: …" has Hindi.
- **Category codes (7).** The review tables showed `WarmUp` and `Setting` as the defect. They show the labels now, and setting reads "Machine setting usage".
- **Period tiles (8).** The left-out count was the same on every tile; it is shown once, in the "Left out of the rates" card. The last empty heading (Earlier reconciliations) has a name (9). A die with no wheels cast says so instead of "Provisional".

**Not changed, with the reason.** Dates inside the server's composed lines stay in the English short form ("8 Dec") in Hindi; they are written by the server and read the same on the plant sheets. At tablet portrait width the verifier summary and Earlier reconciliations tables scroll sideways to their Open button, as on phones (scroll hint). The dashboard keeps its brand line as the page title (no `h1` change). A UncountedRejects gap for a machine that is off the producing roster but has rejects and no count could not be built from the tablet (it offers only the station's machines in service); it stays noted.

Tests: unit tests check the Post Operations rule and that only PT and FI sheets carry the casting day; the Hindi check covers every entry check; the mocked workflows r60–r82 and the full real-API run cover the screens.

### Astra's fifth R82 review (queue boundary, capped Refresh, operator figures, text at Save)

Astra's review of `e2817d4` kept PR #81 in draft and passed the basic checks. Four Medium findings, three Low items and one Hindi line were fixed together, each with a mocked regression check in `r82_workflow.js`. Each new check fails on the `e2817d4` tablet and passes now. Synthetic data only. The server and its figures are unchanged.

- **M1, queue boundary.** The HOD queue and the rework queue ask for 101 bookings to learn whether more are waiting. The tablet cut the answer to 100 before looking for repeated IDs, so booking 101 repeating booking 1 left booking 1 decidable: Approve and Rework PASS were sent. The whole answer is checked for repeats first, then cut to the page. Check: `queue_boundary`.
- **M2, capped Refresh.** In a row of 53 pages whose page 52 repeats page 1, a Refresh reads again only 51 pages (the bound is kept). The repeat it no longer saw was forgotten, and Correct Entry sent Verify for booking 1. An ID found repeated in a row is now remembered for that row and those filters, and stays held until a read covers the row again: the whole row (no further page) or a Refresh that read again everything shown before. A row read whole without the copy makes the booking decidable again. Check: `capped_refresh`, on a server with and without `through`.
- **M3, operator screens.** (A booking counts as readable when its ID is listed once and it has exactly one current-version record with a payload; the reviewers' stricter field check is not applied to the operator's own list, which takes no decision.)
  - "Show more returned bookings" now keeps every booking a page brings. If a page repeats an ID shown earlier, both copies are held and neither can be corrected.
  - The operator's own bookings are judged before any figure is made from them. A booking listed twice, or without exactly one current-version record, is shown as "This booking could not be shown in full." It counts in no figure.
  - The machine board and "My bookings: summary" say how many bookings are left out. With quantities 1 and 9 on two copies of one booking and a valid 2, the board shows 2, not 12.
  - A booking with no current-version record no longer leaves the screen blank.
  - Check: `operator_summaries`.
- **M4, text at Save.** Save reads the wheel number, casting date, remarks, correction note and amendment reason from the form as they are on screen. A value set without an input event (a script, an assistive tool, autofill) was sent stale: SYN-W-0002 shown, SYN-W-0001 sent. Check: `m4_text_at_save`.
- **Hindi.** The server's booking-point sentences now name the stage and category in the tablet's Hindi labels. Before: "PO पर 8 Dec को मिला Casting रिजेक्ट". After: "पोस्ट ऑपरेशंस पर 8 Dec को मिला कास्टिंग डिफ़ेक्ट रिजेक्ट". This covers the five composed patterns: the station's stage, the booking point, "not booked at", "no booking point" and "choose from the list". The date stays in the server's short form, as noted earlier. Check: `hindi_composed_labels`.
- **Low items.**
  - Earlier reconciliations show the day from the same local time as the clock time. Before, the day was taken from the first ten characters of the UTC stamp, so it could disagree with the time.
  - Repeated cards of one ID get distinct element IDs (`card-<id>-2`, …), so focus after "Show more" lands on the right copy.
  - The operator's start screen checks the production day before any calendar arithmetic. If the day cannot be read, it says so with Try again.

**Answers recorded.** One checkbox stays. Return stays possible when the ID and version are unambiguous. Void needs two readable bookings. A repeated ID gets neither Return nor Void.

**Limit (since closed).** At `00bc7af` a drop-down list changed by a script without a change event was not read again at Save. Astra's sixth review (below) closed it: Save reads every control.

**Release.** Approved: the supervised diagnostic tablet on the isolated synthetic instance, with mixed-build cases run separately. Held: PR merge, plant-server installation, parallel running, live capture and retiring the sheets. All plant gates are unchanged.

### Astra's sixth R82 review (form at Save, hidden repeats, duplicates before filtering, operator numbers)

Astra's review of `00bc7af` kept PR #81 in draft. It confirmed the earlier fixes and the basic checks. It found four remaining areas, each now fixed and covered by a mocked check in `r82_workflow.js`. Each new check fails on the `00bc7af` tablet and passes now. Synthetic data only. The server and its figures are unchanged.

- **M1, Save sends what the form shows.** Save now reads every control of the form as it is on screen, before anything is redrawn: numbers, text, dates, radio buttons, drop-down lists and tick boxes. That includes a value changed without its input or change event (a script, an assistive tool).
  - Before: a leak-test result shown as Fail was sent as Pass (and the reverse), a transfer shown going to FI was sent to PT, and a count put to 0 redrew the form before the remarks were read, so the remarks of the last input event were sent.
  - A choice that other choices depend on (what was rejected, the rework stage, operation or booking point, the model, the unreadable-cavity box) changed without its event is not sent. Its dependent choices are cleared, as its own event clears them, the form is drawn again with that choice, and the person is asked to check the form and press Save again.
  - A radio group or drop-down list whose value was never one of its own options is left as it was (the field checks still apply).
  - Check: `form_at_save`.
- **M2, hidden repeats in a selection.** A booking ID found repeated in a row is remembered for that row and those filters (R82 follow-up). The remembered set now also applies to chosen bookings that are not on screen: after a Refresh capped at 51 pages, a booking chosen on page 52 whose copy was on page 53 stays held, with its reason ("listed more than once in this row") and its own Take out. Confirm checks the set again at the moment it is pressed, and sends nothing if a chosen booking is in it. The 51-page bound and the single checkbox are unchanged. Check: `hidden_repeat_member`, on a server with and without `through`.
- **M3, repeats found before anything is filtered or removed.**
  - The one-level review list marks the whole answer before filtering it by status. One ID answered as Submitted and as Returned is held in either list: no Ratify & approve. Check: `one_level_status`.
  - A booking kept on the tablet is matched with the server's answer only when its ID is listed once there. Two server copies of the ID, agreeing or not, are ambiguous: the tablet copy is kept for reconciliation, whatever the order of the answer. One matching copy still removes it, as before. Check: `outbox_ambiguous`.
- **M4, operator numbers.** The operator's readability rule (one ID, one current-version record with a payload) now also checks the fields the figures use, by kind and within the server's bounds: a count or quantity is a whole number (a production count 0 to 99999, a rejection, transfer or rework 1 to 99999, a WIP count 0 to 999999), and a machine is a whole number or none. A quantity sent as the text "9" beside a valid 2 is left out (the board shows 2, never 92 or 29). Check: `operator_numbers`.
- **Wording (answer 4).** Records left out are counted as entries: "{0} entry could not be shown in full and is not counted." and "{0} entries could not be shown in full and are not counted.", with Hindi. Two copies of one booking are two entries, not two bookings.

**Limit.** The form is read at Save. A value changed without its event is not seen before Save, so a dependent part of the form (for example the list of dies under a model) follows the last event until Save redraws it.

**Release.** Unchanged: approved for the supervised diagnostic tablet on the isolated synthetic instance, with mixed-build cases run separately. Held: PR merge, plant-server installation, parallel running, live capture and retiring the sheets or the DPR.

### Astra's seventh R82 review (shifted repeats, version-1 history, returned letter case, machine board)

Astra's review of `1259cd9` kept PR #81 in draft. It confirmed the four earlier cases and the basic checks, and answered the six questions:
- sending the visible leak result needs no extra confirmation;
- the "entries" wording is accepted in English and Hindi;
- a production count of 0 is valid;
- a missing machine is valid only where the server allows it;
- the tablet is fit for the supervised diagnostic run.

It reproduced four more cases with synthetic fixtures. All four are inconsistent or malformed answers that the normal server is not known to produce. Each is now fixed and covered by a mocked check in `r82_workflow.js`, which fails on the `1259cd9` tablet and passes now. The server is unchanged.

- **M1, a repeat moved to the next page.** A repeated ID remembered in a row is released only by a read of the **whole** row (no further page). A Refresh that read as many bookings as were shown is no longer taken as proof.
  - Astra's case: the row `[A, B, C, A, E]` is shown to 4 bookings, so A is held. The row then becomes `[A, B, C, D, A, E]` with an unchanged digest, and Refresh reads `[A, B, C, D]`. R82 released A, although its copy was on the next page.
  - A hold that comes only from the remembered set is taken off the card before each whole-row judgement, so a row read to its end with "Show the next bookings" is judged afresh. A copy in the answer itself is marked again.
  - The 51-page bound is unchanged.
  - Check: `shifted_repeat`, on a server with and without `through`.
- **M2, two original records.** A tablet entry is removed only when the server's submission has exactly one version-1 record and it matches. Two version-1 records are an ambiguous history, so the entry is kept for reconciliation in either order. R82 compared the first listed: with quantities 3 and 8, the tablet entry of 3 was removed. Check: `outbox_history`.
- **M3, returned bookings in any letter case.** Repeats are found in the whole returned answer, all pages, before the IDs shown in the list above are left out. IDs are compared in lower case.
  - The copies of an ID repeated in the returned answer stay listed and held, even when the list above shows the ID. That copy in the list above is held too.
  - Astra's case: one ID in lower and upper case, quantities 1 and 9. No Correct is offered on any copy.
  - Check: `returned_case`.
- **M4, the machine board.** The operator's figures follow the server's machine rules (`RegisterValidation`):
  - a production count names its machine;
  - a reject found at GDC or in machining names its machine, while PO, PT and FI book none;
  - `noRejectsConfirmed` is `true`, `false` or absent, never text.
  - A booking that breaks these rules is left out with the usual explanation. The board says "Ran, no rejects (confirmed)" only for a tick that is exactly `true`. Even then, while an entry of the shift is left out, it says "Ran; cannot be confirmed while an entry is not shown in full" (with Hindi).
  - Astra's case: a count of 50 confirmed beside a machining reject of 3 with no machine. The board no longer confirms, and the reject is said to be left out. The text "false" is no confirmation.
  - Check: `machine_board_confirm`.

**Limit.** A row longer than the 51-page bound keeps a remembered repeat held until it is read to its end with "Show the next bookings". This holds rather than guesses.

**Release.** Unchanged:
- approved: one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis;
- pending: physical tablet acceptance;
- held: PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

### Astra's eighth R82 review (ambiguous history, row totals, incomplete board coverage, walkthrough waits)

Astra's review of `d9d117d` kept PR #81 in draft and kept the supervised diagnostic approval. It confirmed the seventh-review cases and the basic checks. Its additional cases passed 1 of 7 on `d9d117d`. Each finding is now fixed and covered by a mocked check in `r82_workflow.js`. The five new checks fail on the `d9d117d` tablet and pass now. The server and the schema are unchanged.

- **M1 and M2, one history assessment.** The tablet now judges the server's history of an entry in one place (`historyOf`). The send's receipt, the look-up, the settlement (retire) and the operator's refresh all use it. A history is clear only when it has:
  - exactly one original record (version 1);
  - exactly one record of the current version (`currentVersion`);
  - a payload on each.

  Anything else is an ambiguous history.
  - **M1, an ambiguous receipt.** A receipt or look-up with an ambiguous history is no answer either way. The entry stays awaiting under its own number. It is checked again automatically, and the card says: "The server lists more than one original or current version of this entry, so it cannot be confirmed. It stays here under its own number and is checked again automatically; do not enter it again." (with Hindi). No "Correct and send again" and no Discard are offered.
    - Astra's case: production 3, with a receipt and look-up that both list version-1 records 3 and 8. R82 recorded "a different entry" and offered Correct; pressing it booked the count again under a new number (2 POSTs, 2 IDs).
    - A copy that an earlier build left refused as "a different entry" is looked up again. If its history is ambiguous, it goes back to awaiting under its own number.
    - "Correct and send again" and Discard on such a copy look it up first. They act only while the server still holds a complete entry that differs.
    - Check: `receipt_ambiguous`.
  - **M2, the current version.** The tablet copy is removed only when the history is clear and the one original matches what the tablet sent.
    - A legitimate amendment (one version 2 that differs) still removes the copy, because the tablet sent the original.
    - Two version-2 records keep it. R82 compared only version 1 and removed it.
    - Check: `amended_history`.
- **M3, a contradictory last page.** A remembered repeat in a row is released only when two things hold:
  - the last page has arrived;
  - the bookings read are exactly the row's declared total (the server's `total`, which counts every booking of the row).

  A last page short of that total keeps the hold. The row then says "This row counts {0} bookings, but {1} were read. Bookings found repeated earlier stay held until the row is read in full: press Refresh." (with Hindi).
  - Astra's case: `[A, B, C, A, E]` shown to 4 bookings, then a row that counts 6 but sends `[A, B, C, D]` with no further page. R82 released A.
  - Check: `row_total`, on a server with and without `through`. A Refresh where 4 of 4 bookings are read releases A.
  - The 51-page bound is unchanged.
- **M4, incomplete coverage on the machine board.** The rule stays shift-wide, as Astra asked. While an entry of the shift is not shown in full, or the shift list is cut at its limit (the latest 1,000 of 1,001), the board shows no affirmative confirmation:
  - no "Ran, no rejects (confirmed)": it shows "Ran; cannot be confirmed while an entry is not shown in full" or "Ran; cannot be confirmed while not every entry of the shift is listed";
  - no "Confirmed zero production": it shows "Count 0; cannot be confirmed while an entry is not shown in full" or "Count 0; cannot be confirmed while not every entry of the shift is listed".

  The readable counts are still shown. A cut list adds the note "Only the latest {0} entries of this shift are listed, so no count of 0 and no "no rejects" is shown as confirmed." All of these have Hindi. Checks: `board_capped` (count 50 confirmed, and count 0) and `zero_unreadable` (a count of 0 beside an unreadable count of the same machine).
- **Returned bookings, the hint (answer 3).** Every returned copy stays listed and held. When a copy cannot be shown in full, the hint now reads "Correct the entries that have a Correct button. If an entry cannot be shown in full, refresh or ask the Quality Manager.", with Astra's Hindi.
- **Walkthrough waits (low).** Two checks that failed on Astra's first run now wait, with a time limit, for the state they check, as check 09 does:
  - "the Quality Manager records being on the shift" waits for "You are on shift here since";
  - "Machining shop day 1, shift A, closed" waits for the Close button, or for the shift already Closed. It closes the shift, then waits until the card's own chip and the server's answer for that shift both say Closed.

  A timeout is a FAIL with what was on screen and a capture.

**Release.** Unchanged:
- approved: one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis;
- pending: physical tablet acceptance;
- held: PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

### Astra's ninth R82 review (one ambiguous entry, independent bookings, one visible card)

Astra's review of `2a88bb0` kept PR #81 in draft and kept the supervised diagnostic approval. It accepted the eighth-review corrections (the history assessment, the row-total release rule and the board coverage rule) and confirmed the basic checks. Its eight additional cases passed 6 of 8. The two that failed are fixed below. Each is covered by a mocked check in `r82_workflow.js` that fails on the `2a88bb0` tablet and passes now. The server and the schema are unchanged.

- **M1, one ambiguous entry no longer holds up the others.** An ambiguous history belongs to one entry, not to the server or the network. When a send's receipt or look-up finds one:
  - the entry stays awaiting under its own number;
  - it is checked again later, with backoff;
  - the entries after it in the queue are still sent.

  A receipt that says nothing (`201 {}`), no answer, or a server error still stops the batch, as before. Handover and Close still wait while any entry is on the tablet.
  - Astra's case: A (production 3) with a receipt listing version-1 records 3 and 8, and B (5) saved one second later. R82 at `2a88bb0` sent `[A, A]`, and B never left the tablet. Now A, then B; B is cleared and A is kept.
  - Check: `later_booking`.
- **M2, the ambiguous entry stays visible with its explanation.** The tablet marks such an entry (`ambiguous`) until the server answers it either way. It is shown once, as the tablet's own card, with:
  - its entry number ("Show the whole number");
  - the explanation, in Astra's wording: "This entry cannot be confirmed because its version history is unclear. It is saved on this tablet and will be checked again. Do not enter it again. Show this entry number to the Quality Manager." (with Astra's Hindi).

  Every server copy of that number is left out of the operator's list and the returned card, so it is never shown or counted twice. The entry is in no figure. The board and the summary say "1 entry awaits a check of its version history and is not counted." While it waits, no machine is shown as confirmed: "Ran; cannot be confirmed while an entry awaits a check of its version history" and "Count 0; cannot be confirmed while an entry awaits a check of its version history" (all with Hindi). The card offers only "Check now", with no Correct and no Discard.
  - Astra's case: the ambiguous booking is in its receipt, its look-up and the shift list. R82 at `2a88bb0` hid the tablet card behind a generic "could not be shown in full" server card.
  - Check: `visible_hold`.
- **Returned bookings, the hint's opening (low).** When a returned copy is held, the hint opens "Bookings that a reviewer sent back to you." on every screen. It never says "not in the list above", because a held ID repeated in the returned answer is shown in both lists.
- **Walkthrough, the final Close of GDC day 2 shift B (intermittent).** `approveAll` stops as soon as no "Ratify & approve" button is drawn, and a redraw can cause that too. Before the final Close, the walkthrough now approves until the server lists nothing of that shift awaiting a decision, redrawing the review list between rounds (bounded at 30 s). The strict Close assertion is unchanged; if bookings are still awaiting, its failure says how many.
- **R70 `m3_group_first_under_one_lock` (intermittent, still open).** I could not reproduce it: 25 isolated runs under CPU load passed. A separate experiment (700 trials: a storage write in one tab, then a Web Lock released to another tab) never read stale storage. The tablet checks the group slot under the same signer lock as the reservation of a press. If the check fails again, it now says how many presses and groups were sent and whether this tab could see the other tab's group record. The cause is not established.

**Release.** Unchanged:
- approved: one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis;
- pending: physical tablet acceptance;
- held: PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

### Astra's tenth R82 review (no action on an ambiguous booking, one held card, neutral waiting wording)

Astra's review of `443a062` kept PR #81 in draft and kept the supervised diagnostic approval. It accepted the ninth-review corrections, then found three presentation and action paths that still treated an ambiguous booking as an ordinary one, plus a gap in the walkthrough's final-Close guard. Each tablet path is covered by a mocked check in `r82_workflow.js` that fails on the `443a062` tablet and passes now. The server and the schema are unchanged.

- **M1, no correction or rebook of an ambiguous booking from any screen.** The tablet now works out the operator's ambiguous entry numbers from its own outbox (`ambiguousIds()`), whatever the screen. It no longer relies on the shift screen having drawn them.
  - The returned card on the start screen ("Change station") leaves them out, as the shift screen already did.
  - Before a correction form or a rebook opens, and again before either is sent, the tablet reads its outbox again (`ambiguousNow()`). If the entry has become ambiguous meanwhile, nothing is sent and the operator sees the ambiguous-history explanation.
  - Checks: `change_station` (no Correct and no rebook on the shift and start screens; nothing sent) and `correct_recheck` (a correction opened before the entry was marked ambiguous is refused at Save; no `POST /versions`).
- **M2, a booking returned twice is still one held card.** When the server's returned list carries the same number twice (for example in lower and upper case), the ambiguous exclusion now comes first. The one-card rule for repeated returned copies still applies to every other booking.
  - Check: `returned_twice` (one tablet card; no "Returned to me (n)" and no missing-entry note, on the shift and start screens).
- **M3, no "(confirmed)" while confirmation is pending.** The held card of a production entry no longer says "No rejects on this machine this shift (confirmed)". It says "No rejects was selected when this entry was saved. Confirmation is pending." (Astra's wording).
  - Check: `held_confirmation`.
- **Waiting chips (answer 2).** The machine chips use Astra's shorter labels: "Ran — confirmation pending" / "चली — पुष्टि बाकी है" and "Count 0 — confirmation pending" / "गिनती 0 — पुष्टि बाकी है". The count-present checks are unchanged.
  - Check: `waiting_chips` (English and Hindi, a count of 50 and of 0, at 800×1280, with no sideways scroll).
- **Hindi for review.** The Hindi of the M3 sentence is mine: "इस एंट्री को सेव करते समय 'कोई रिजेक्ट नहीं' चुना गया था। पुष्टि बाकी है।" It needs Astra's or the plant's check.
- **L1, walkthrough final Close.** `approveQueue` now applies its 30 s deadline to every inner step (approval, list read and filter). A read that fails or times out counts as not done, and the result is `ok: false`. The final Close of GDC day 2 shift B runs only when the queue is `ok`; otherwise the check fails with the count still awaiting. The remaining immediate reads of the approval lists in the GDC correction sequence (seven to review, the returned note, the operator's change, the reviewer's version 2, the corrected and amended approvals, machining and day 2) are now bounded state checks.
- **R70 `m3_group_first_under_one_lock` (diagnostic only).** As Astra asked, the check now records, at the locked decision point, what the second tab read of the group slot (relative to the first tab's write and release), and the order of the group and individual requests. The assertion stays strict. IndexedDB is not scheduled.
- **Headings in Title Case (owner's request).** English headings on the register screens (h1 to h3, dialog titles) are now in Title Case, for example "My Entries This Shift", "Returned to Me (2)" and "Hand Over / Close My Shift". The change applies only when the headings are shown: the translation keys and the Hindi are unchanged. Short words (a, the, of, to, with, …) stay in lower case except at the start, codes and words with a capital or a digit are left alone, a phrasal particle after sign, log, hand, check, start, book or set is capitalised ("Sign In"), and data written into a heading as it was given (a workbook's file name, an address, a code such as `v1.2`) is kept exactly as written. Tests that compared heading text now expect Title Case or match it without regard to case.

**Release.** Unchanged:
- approved: one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis;
- pending: physical tablet acceptance;
- held: PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

### Astra's eleventh R82 review (a fresh check before every send, exact identifiers in headings)

Astra's review of `e525311` kept PR #81 in draft and kept the supervised diagnostic approval. The tenth-review cases and the concurrent walkthrough passed on Astra's side (286 of 286). Astra found two remaining decision-safety gaps, two display gaps and one test-maintenance gap. Each is now covered by a check in `r82_workflow.js`: the five tablet checks fail on the `e525311` tablet and pass now; the helper check fails on the `e525311` walkthrough helpers. The server and the schema are unchanged.

- **M1, a rebook that waited for another tab's lock.** Keeping a rebook request can wait for another tab's rebook lock. If the booking became ambiguous during that wait, the request was still sent. The tablet now checks its outbox again after the request is kept, immediately before `POST /rebook`. If the booking is now held (or the check fails, below), nothing is sent. The kept request stays on the tablet under "Pending rebooks" with its own new number and version, so a later send, once the booking is clear, is the same request. The earlier checks (before the form opens, and before the request is kept) stay.
  - Check: `during_lock` (nothing sent while held; the form says why; once clear, Book again sends the same number).
- **M2, a failed read no longer counts as "clear".** The fresh check now has three outcomes (`ambiguityNow`): `clear` only from a successful read, `ambiguous` (the Quality Manager explanation, as before), and `unknown` when the tablet could not read its saved entries. On `unknown` nothing is sent, the form and its values stay, and the tablet says Astra's sentence: "This tablet could not check the saved entry. Nothing was sent. Try again or ask the Quality Manager." (Hindi: Astra's). A Correct or rebook pressed while reads fail opens nothing and says the same. The outbox read earlier is still used to show what was known; it is never taken as proof that a booking is still clear.
  - Checks: `read_error_correct` and `read_error_rebook` (the booking becomes ambiguous and every fresh read fails after the form opened: no `POST /versions`, no `POST /rebook`).
- **M3, identifiers keep their spelling in Title Case headings.** A heading now carries the values that identify something (`keep`): wheel numbers, machine codes, operation codes, booking references and person names in dialog titles. Each place such a value occurs in the heading is left exactly as supplied; only the surrounding interface words are put in Title Case. Any word that mixes letters and digits across a hyphen is also kept as written. A leak test now reads "Leak Test · Wheel syn-abc-007 · Fail". Defect, station and operation names from the catalogue are labels and stay in Title Case, as Astra's table allows. Explanatory text stays in sentence case; Hindi is unchanged.
  - Check: `heading` (a hyphenated wheel number and a letters-only one, both shown as stored).
- **Answer 3, the quoted option.** The held production card now says: '"No rejects" was selected when this entry was saved. Confirmation is pending.' The Hindi is unchanged (Astra accepted it).
- **L1, the first Start screen after a fresh load.** With no open shift, the tablet reads the operator's saved entries before it draws the Start screen (as the shift screen already did), so its "Returned to me" card never offers Correct or rebook for an entry held as ambiguous. A failed read keeps what was read before; every action still checks again when pressed.
  - Check: `fresh_start` (an ambiguous A and a clear B returned: Correct and rebook for B only).
- **L2, walkthrough approval deadline.** `approveQueue` now passes its deadline into the steps themselves. `approveAll` and `dialogOk` check it immediately before each approval click, and a dialog reached after the deadline is cancelled, never approved. When the time is up, the helper waits for every step it started to stop before it returns, so no approval carries on into the next test step. The final-Close gate (`queueB.ok`) and the strict server-and-screen Close assertion are unchanged. The walkthrough now exports these helpers (its run starts only when it is run directly).
  - Check: `approval_deadline` (a 1.5 s deadline and an approval dialog that opens after 2.5 s: the helper returns with the queue unproven, and no OK is clicked afterwards). On the `e525311` helpers the dialog's OK was clicked after the helper returned.
- **R70 `m3_group_first_under_one_lock` (diagnostic only).** The diagnostic is now collected on every failure of the sequence: a timeout waiting for the lock, for the group or for the press; a missing group request; an unexpected individual press; and the checks after them. The assertion stays strict, and IndexedDB is not scheduled.

**Release.** Unchanged:
- approved: one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis;
- pending: physical tablet acceptance (Astra asks that the rebook-during-lock, failed-read and identifier-display cases be part of it);
- held: PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

### Astra's twelfth R82 review (Cancel during a wait, bounded approval clicks, the inserted identifier only)

Astra's review of `17d87b4` kept PR #81 in draft and kept the supervised diagnostic approval. Astra ran the `e525311` regression package (52 of 52) and the basic suite against `17d87b4`, and found one Medium and three Low items. M1, L1 and L2 are now covered by checks in `r82_workflow.js`: the three tablet checks fail on the `17d87b4` tablet and pass now, and the helper check fails on the `17d87b4` walkthrough helpers. L3 is a change to the diagnostic in `r70_workflow.js`. A complete Fable check of the result followed; its findings are fixed below. The server and the schema are unchanged.

- **M1, Cancel during a wait.** A correction or rebook could still be sent after Cancel:
  - Book again waiting for another tab's rebook lock;
  - a correction waiting for the tablet's read of its saved entries.

  In both cases the form disappeared, and the request was sent once the wait ended. Cancel now ends the submission at once. The form's send is allowed only while the form is shown and Cancel has not been pressed, and this is checked after every wait. Nothing is awaited between the last check and the send.
  - A rebook cancelled before its request was written keeps nothing new and sends nothing. The write itself asks, inside the rebook lock and immediately before it writes, whether the send was cancelled (Fable check). A Cancel while the request waits for another tab's lock therefore leaves nothing behind. A request kept by an earlier press stays exactly as it was.
  - A rebook cancelled after its request was kept sends nothing. The request keeps its number and version under "Pending rebooks", and the tablet says: 'Cancelled. Nothing was sent. The request is kept on this tablet under "Pending rebooks".' (Hindi: 'रद्द किया गया। कुछ भी नहीं भेजा गया। अनुरोध इस टैबलेट पर "लंबित दोबारा बुकिंग" में रखा गया है।').
    Only the "Pending rebooks" card is drawn again (or put in before "Returned to me"); an open dialog and the choices on the Start screen stay (Fable check).
  - A correction cancelled during its read sends nothing.
  - An ordinary Save is saved once pressed (the entry is the tablet's record). If Cancel is pressed while it is being saved, the screen the person moved to stays: no next form is opened over it (Fable check). A failure after the person left the form is shown as a message where they are now.
  - "Send the same request again" and "Check rebook" are unchanged: they are not form sends.
  - Checks:
    - `cancel_during_lock`, two parts:
      - Cancel while waiting for the lock: nothing kept, nothing sent;
      - Cancel after the request was kept, during the second check: no `POST /rebook`; the request keeps its number under "Pending rebooks".
    - `cancel_during_read`: no `POST /versions`, after the held read has completed.
- **L2, only the inserted identifier is kept.** R82 (eleventh) protected every occurrence of an identifier's text in a heading, so wheel number `wheel` left the label before it in lower case ("Leak Test · wheel wheel · Fail").
  - Each identifying value (wheel number, known machine code, rework operation code, booking reference, the person in the handover dialog) is now marked where it is put into the heading text (`idText`). It becomes a text node of its own, which Title Case never changes. Nothing else is protected by its spelling, and the `keep` lists are gone.
  - `describe()` returns `heading` (marked) and `title` (plain). Text that is not a heading never shows the marks. Data without marks is shown exactly as stored (Fable check).
  - The text after an identifier is treated as the middle of the heading, so a joining word there stays lower case.
  - The hyphen rule (letters and digits across a hyphen) stays as a second guard.
  - Check: `heading_label` ("Leak Test · Wheel wheel · Fail" and "Leak Test · Wheel fail · Fail").
- **L1, walkthrough approval clicks bounded by the deadline.** Playwright waits for a button to become usable before it clicks. R82 (eleventh) checked the deadline before that wait, so an OK enabled only after the deadline was still clicked. Now:
  - the "Ratify & approve" click and the dialog's OK click are each given the time left as their timeout; a click that cannot be made in time is not made, and the dialog is cancelled;
  - after an OK pressed in time, the waits for the server's answer and for the page to settle are bounded by the deadline as well. The field fill is bounded and cancelled the same way. A dialog that opens just after the deadline is waited for briefly and cancelled, never left open (Fable check);
  - without a deadline (the walkthrough's own calls), a dialog that never opens or an OK that can never be pressed still fails the step, as before (Fable check);
  - the server read in `approveQueue` is a fetch aborted at the deadline (`listBy`);
  - every action and wait of the review filter (`qmFilter`) is bounded by the deadline.

  The final Close gate is unchanged. The wait for running steps can outlast the deadline only by a step's clean-up (cancelling a dialog, at most about 2.5 s).
  - Check: `approval_actionable`. The dialog opens at once with OK disabled for 1.8 s; the deadline is 1 s. The helper returns soon after the deadline (the check allows 1.5 s; about 40 ms here), the dialog is cancelled, and no OK is clicked. A read from a server that never answers stops at its 0.8 s deadline. The filter stops at its 0.7 s deadline.
- **L3, R70 diagnostic.** The two waits that end `m3_group_first_under_one_lock` (the two-booking approval confirmation and the group slot clearing) are now inside the diagnostic block. The diagnostic also reports the message shown and the group slots left. The assertion stays strict, and IndexedDB is not scheduled.

**Release.** Unchanged:
- approved: one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis;
- pending: physical tablet acceptance. Astra asks that both Cancel-during-wait cases be added, alongside the rebook-during-lock, failed-read and identifier-display cases;
- held: PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

### Astra's thirteenth R82 review (a failed Save after Cancel, stored codes and stored characters kept)

Astra's review of `dd113c8` closed the twelfth review's M1, L1, L2 and L3, kept PR #81 in draft and kept the supervised diagnostic approval. Astra found one Medium and two Low items in independent testing. Each is covered by a new check in `r82_workflow.js` that fails on the `dd113c8` tablet and passes now. The server and the schema are unchanged.

- **M1, a failed ordinary Save after Cancel.** Save was pressed, then Cancel while the tablet stored the entry. When the store succeeded, the entry was kept and sent and the screen stayed, which was right. When the store failed, the tablet said "Your values are still here. Try Save again…", but the form had closed and the values were gone.
  - While the form is open, the message is unchanged.
  - Once the person has left the form, a failure that shows nothing was recorded gives a separate message:
    - 'This entry was not saved or sent. Please enter it again. If the problem continues, write it on the paper slip and inform the Quality Manager.' (Hindi: 'यह एंट्री सेव नहीं हुई और न ही भेजी गई। कृपया इसे दोबारा दर्ज करें। यदि समस्या बनी रहती है, तो इसे कागज़ की पर्ची पर लिखें और क्वालिटी मैनेजर को सूचित करें।', Astra's wording);
    - a correction of an entry this tablet refused: the entry it corrects is still on the tablet, so it is to be corrected again;
    - a refusal because the shift was being closed, was handed over or changed: enter it again only in the shift it belongs to;
    - a page a newer version of the register has taken over: reload, then enter it again.
  - These failures show that nothing was recorded: the tablet's store refused the entry (its transaction was not committed), or the save was refused before it was written. A correction already saved elsewhere (`stale`) is not such a failure, and nothing that reaches the server is changed: an uncertain receipt keeps its reconciliation.
  - The message is shown on the screen the person is on, and a note "An entry was not saved" stays at the top of the shift and Start screens. It names the entry, for example "Production · SYN-M1: 47 · Save pressed at 10:42", and stays until the person presses "I have entered it again". The note is kept in the page's memory for that person and visit only; a reload or a sign-out clears it.
  - Check: `save_failed_after_cancel`. A production entry of 47; Save; Cancel while the store waits. (a) The store succeeds: kept, sent once, the shift screen stays. (b) The store fails: the new message, the note on the shift screen (still there when the screen is drawn again, gone after "I have entered it again"), nothing sent or kept. At `dd113c8` (b) said "Your values are still here. Try Save again".
- **L1, an operation code the catalogue no longer lists.** A grouped rework operation not in the current catalogue was shown by its code and then put in Title Case ("Rework · Bore × 1 Operation"). The code is now an identifier kept as stored ("Rework · bore × 1 Operation"); a name found in the catalogue is still a label in Title Case.
  - Check: `operation_fallback` ("Rework · bore × 1 Operation" and "Rework · Grind and Polish × 2 Operations").
- **L2, stored marker characters.** R82 (twelfth) marked an identifier with the private-use characters U+E000 and U+E001 inside the text. A wheel number or a remark holding those characters lost them. An identifier is now an object (`Ident`), never a character in the text. A sentence that holds one is a `Marked` text, made of the pieces of the translated sentence and the identifiers themselves (`T`), so no character of the data is ever read as a mark. Without an identifier, `T` returns the same string as before.
  - Check: `marker_data` (wheel numbers and remarks with U+E000, U+E001 and both, shown exactly as stored).

**Release.** Unchanged:
- approved: one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis;
- pending: physical tablet acceptance. Astra asks that the failed ordinary-Save-after-Cancel case be added, alongside the Cancel-during-wait, rebook-during-lock, failed-read and identifier-display cases;
- held: PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

### Astra's fourteenth R82 review (failed-entry warnings keep their shift, survive a reload and hold the handover)

Astra's review of `0d13082` closed the thirteenth review's M1, L1 and L2, kept PR #81 in draft and kept the supervised diagnostic approval. Astra found two Medium and two Low items about the warning for an entry the tablet failed to save. Each is covered by a check in `r82_workflow.js` that fails on the `0d13082` tablet and passes now. The server and the schema are unchanged.

- **M1, the warning lost its shift and disappeared.**
  - At `0d13082` the warning named only the entry ("Production · SYN-M1: 47"). After a change to shift S2 it still said "Please enter it again", without saying it belonged to S1. A language switch reloads the page, and the warning was gone. The handover screen did not show it, and "Close my shift" stayed on: the queue check could not see an entry that was never stored.
  - Each warning is now a separate exception record. It holds:
    - the entry's kind and values, shown by its heading, for example "Production · SYN-M1: 47";
    - "New entry" or "Correction of an entry on this tablet";
    - the station, production day and shift it was opened for, for example "Machining · Tue, Mar 2 2032 · shift S1", and its stint;
    - "Save pressed at …".
  - A new entry's instruction: 'This entry was not saved or sent. Enter it again only in the shift shown here. If that shift has ended, or the problem continues, write it on the paper slip and inform the Quality Manager.' The shift and newer-version variants say the same about the shift.
  - **Kept on the tablet (best effort).** The record is kept in the browser's local storage under `rjwl.register.ns1.<host>.<user>`: for this person on this server only.
    - A language switch, a reload, or the same person signing in again shows it again.
    - Another person signed in on the tablet never sees it.
    - It never makes a booking, never enters the outbox and is never sent or retried.
    - When the tablet cannot keep it (storage refused), the card says 'This tablet could not keep this note: it goes when the page is reloaded. Write the entry on the paper slip now.', and the warning is held in the page's memory only.
  - **Two outcomes.** Each warning offers two buttons. Either one removes it, from the tablet too:
    - "I have entered it again" (for a correction, "I have corrected it again"; for a changed entry, "I have checked my entries");
    - "Recorded on paper and informed the Quality Manager".
  - **Handover.** The handover screen shows the warnings above the Close card. When one belongs to the shift being closed (same production day, shift and shop), it says "1 entry of this shift was not saved on this tablet (shown above). Enter it again, or record it on the paper slip and inform the Quality Manager, before you close your shift.", and "Close my shift" stays off.
    - The Close button checks again when pressed, and after a refused Close.
    - Close is on again once every warning of that shift is resolved.
  - Checks:
    - `failed_entry_context`: shift S1, the store fails after Cancel. The card names Machining, the day and shift S1. The shift then changes to S2 and the language is switched English → Hindi → English (two reloads); the warning stays, naming S1, while the shift open is S2. Another person signed in sees no warning; the same person again does. At `0d13082` the card had no day or shift.
    - `failed_entry_handover`: the warning on the handover screen, the note, and Close off. After "Recorded on paper and informed the Quality Manager", Close is on and nothing is kept. At `0d13082` the handover showed nothing.
    - `failed_entry_not_kept`: storage refuses the record, and the card says so.
- **M2, the instructions after a failed correction.** A refused entry of 40 on the tablet was corrected to 47. The tablet's replace was held, then Cancel was pressed.
  - **The original was removed meanwhile (another tab).** The replace finds no refused entry of that revision and writes nothing. At `0d13082` the tablet said "This correction was already saved (in another tab or earlier)". That answer only says the entry is no longer that refused revision: it changed, went, or was already corrected.
    - After the form was left, it now says (Astra's wording): 'This entry has changed or is no longer on this tablet. Your correction was not saved. Check your entries before trying again. If you are unsure, ask the Quality Manager.'
    - With the form still open, the same in its own words, with "Press Cancel and check your entries".
    - The entries on screen are read again, so the list shows what the tablet holds now.
  - **A newer version of the register took over.** It now says 'This correction was not saved. Reload the register, find the original entry and correct it again. If you cannot find it, ask the Quality Manager.' (at `0d13082`: "Reload this page, then enter it again"). With the form open: "Note your values, reload the register, find the original entry and correct it again".
  - **The shift was being closed or handed over.** It now says 'This correction was not saved or sent, because the shift of the entry was being closed or was handed over while it was saved. Find the original entry on this tablet and correct it again. If you cannot find it, write it on the paper slip and inform the Quality Manager.'
  - **An ordinary storage failure** keeps its correction instruction (Astra: PASS).
  - None of these tells the person to make a fresh entry.
  - Check: `failed_correction_variants`. In all three cases nothing is sent, and the 40 is kept where it still exists. At `0d13082` the "removed" and "newer version" cases fail with the old sentences.
- **L1, the time.** The time is taken when Save is pressed (`pressedAt`), before anything waits. In `failed_entry_context` the browser's clock moves on 10 minutes while the store waits; the card shows the press time. At `0d13082` it showed the failure time.
- **L2, sign-out.** `resetPersonState()` now also clears `notSaved` and the set of warnings resolved on this page. A warning kept on the tablet stays there for its own person only.

Hindi: 16 new sentences; four sentences of the thirteenth review were replaced (the three new-entry instructions now name the shift, and "{0} · Save pressed at {1}" became "Save pressed at {0}"). The i18n check counts 1,063 screen sentences (1,051 − 4 + 16) and 187 server sentences, all with Hindi.

**Release.** Unchanged:
- approved: one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis;
- pending: physical tablet acceptance. Astra adds six cases:
  - a failed Save followed by a shift change;
  - a failed Save followed by an English/Hindi switch;
  - a failed Save followed by handover;
  - a failed correction after the original changed or disappeared;
  - a failed correction during a register upgrade;
  - actual low-storage behaviour and the paper-slip escalation;
- held: PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

## Round R83 (the plant's answers of 14 Dec and the review of the R82 screens)

The confirmed rules and what was built are in [DECISIONS_R59.md](DECISIONS_R59.md), section S. In short:

- **Start without a machine list** (`Register:MachinesAtStart`, off with two levels): Quality names the machine on each entry.
- **Machine Shop MR and CRAM need the casting date** (`Register:CastingDateAtMachining`, on with two levels); never after the detection day, no casting shift there. The form shows the detection day and shift; the time is taken at Save.
- **Unreadable cavity → HOLD**: nothing is booked as "cavity unreadable"; the Section Incharge confirms the cavity first (`Register:UnreadableCavityAllowed` stays false).
- **"Pending For Verification"** is the status text of a booking awaiting the verifier, and the handover lists "*n* pending for verification".
- **Month-end**: `Register:MonthEndHodDays` (with `Register:MonthEndLockDays`) ends the HOD's correction days; after them the month is final (`month_final`). With 0 and 2, December is corrected by the HOD only on 1 and 2 January and is final from 3 January: no booking, correction, amendment or decision (verify, approve, return, single or group) changes it after that, so a booking still pending then stays pending. The API refuses to start if `MonthEndHodDays` is set without `MonthEndLockDays` or below it.
- **Machining rejection formula** (plant, 14 Dec): final rejection % = (B − C) ÷ (A − C) × 100, with A the total production, B the total rejection (setting included) and C the setting rejection. The register's MR count already leaves setting out (B − C); it divides by machining production net of setting, which equals A − C only if the Machine Shop count excludes the setting wheels. That question is with the plant; the calculation is unchanged until it answers.
- **Plant profile** for the walkthrough screenshots: `tools/register/e2e/r83_plant.js`, run by `run.sh` on its own databases (QRR83_*) with db/21 (S1/S2) and the settings above. The two-level R59 screens now also run on S1/S2. The one-level walkthrough keeps A/B/C and quantities above 1 as the old-data regression checks.

## Round R83 follow-up (Astra's review of R83 and the Fable check)

Details in [DECISIONS_R59.md](DECISIONS_R59.md), section S.1. In short:

- **HOLD holds on older records too**: a correction, rebook or amendment cannot newly declare a cavity unreadable; only a record already booked that way keeps it.
- **Start takes the shift's roster from the server** when no machines are asked at Start; the tablet sends none, so an older list never blocks the start.
- **Detection time** is the server's receipt time, and the form says so (question to the plant: is the time found needed?).
- **A final month** is refused for rebook (both days), reopen and not-worked as well (`403 month_final`); Close stays allowed. A negative `MonthEndLockDays` stops the API at start-up.
- **The casting shift** at PT/FI must be in force on the casting date (`casting_shift_not_in_force`); a casting date over 366 days old is refused (`casting_too_old`, `Register:CastingDateMaxAgeDays`).
- **Open plant decisions**: approval of an HOD amendment on the 3rd, late offline punches of the month's last shift, and decisions during the HOD's days.

## Round R84 (Astra's review of the R83 follow-up, and the worked shift)

Details in [DECISIONS_R59.md](DECISIONS_R59.md), section S.2. In short:

- **A stale amendment cannot be approved.** At approval the amendment is checked again, under the chain lock, against the booking in force at that moment. Approval is refused `409 approval_rules` if the amendment would now restore an unreadable cavity or a missing casting date, or break another punch or casting rule. A correction of a pending amendment is judged against the booking in force too.
- **An empty roster means no machine.** With `Register:MachinesAtStart` off, the shift board and the reject form offer no machine and say why. Save of an entry that needs a machine is stopped. The handover reads "All machines in service at this station for the shift".
- **The casting shift follows the casting date** on the server and the tablet:
  - before `Register:ShiftCutover`, the shifts worked then (new `Register:CastingShiftsBeforeCutover`, else `Register:HistoricalShifts`);
  - from the cutover, S1/S2.
  
  The tablet refreshes the choices when the date changes and clears a choice that no longer applies. **Confirm the historical casting schedule with the plant before installation.** The plant has said its earlier records are under S1/S2, so the setting would be `S1,S2`.
- **Reopen and Mark Not Worked** check `month_final` at the instant they write, after every read. Reopen holds the shift lock.
- **A rebook** checks both days for `month_final` before either for `month_closed`, outside and inside the transaction.
- **Worked shift for the plant:** [WORKED_SHIFT.md](WORKED_SHIFT.md) has one synthetic S1 shift, with the Machine Shop MR sheet in the plant's layout and the machining formula A to E. The workbook is written by `tools/register/worked_shift/worked_shift.py`, which checks it against the register's own figures (`RegisterWorkedShiftTests`).

## API (`/api/register`)

| Method | Endpoint |
|---|---|
| GET | `me`, `models`, `context` (who is signed in, their stations and machines, open shift; with the shift calendar); R74: `oneWeldPerBooking`, `weldingOperations` and `selectedReview`) |
| GET | `catalogue` |
| POST | `shift/start` (B14: an operator's start carries `app`, exactly the current one: `409 app_out_of_date` / `app_not_supported`), `shift/end` |
| POST | `submissions` (B9: an operator's entry carries `app` (exactly the current app, 14 since B14: an older one `409 app_out_of_date`, any other `409 app_not_supported`); B11: it also carries `attendanceId`, the stint it was punched in (`attendance_mismatch`); a correction carries `replacesSubmissionId`, linked once (`already_corrected`, `replaces_not_retired`, `replaces_invalid`, `submission_id_reused`). B10: `replacesAttemptId`, the retired intermediate number of a correction of a correction (only with `replacesSubmissionId`); a repeat must name the same predecessors; an amendment may name neither (`replaces_invalid`); `409 stint_ended` after the operator handed over at the station, unless the plant QM reopened the shift since; R74: a welding booking (matrix operation in `Register:WeldingOperations`, or legacy `Welding`) of two or more operations is refused `400 weld_one_operation` with the count as `args[0]`, also for a correction, a rebook and an amendment; a correction of an earlier several-weld booking keeps its count or goes to 1, otherwise `400 weld_aggregate_count`) |
| GET | `submissions`, `submissions/{id}` (R56: `amendments=true|false` selects amendments or ordinary bookings in SQL before the limit; `skip` pages; `submissions/counts` takes `amendments` too. R57: `afterAt` and `afterId` together page after that entry, by (`CreatedAt`, `SubmissionId`), in the list's order. R58: `submissions/counts` also takes `order`, `enteredSince` (a version submitted or a decision made at or after that time) and `upToAt`/`upToId` (entries up to and including that one, in the list's order); a covering QM's covered shifts are filtered in SQL. R59: `submissions/counts` takes `changedFrom`, a commit watermark. R66: `submissions/{id}` of a rework booking answers `outcome` (the result at its current version: `versionNo`, `decision`, `decidedBy`, `decidedAt`, `binding` = `booking`, `amendment` or `unknown`, `boundId`, `boundVersion`)) R67: `submissions/{id}` answers `outcomes`, every rework result recorded on the booking (one per version, in recorded order), each `{versionNo, decision, decidedBy, decidedAt, binding, boundId, boundVersion, reason}`; `outcome` is the entry for the current version. The review list carries `outcomeBindingReason`. |
| GET | R61: `submissions` and `submissions/counts` take `hodRoute=true|false` (month-end corrections by an HOD awaiting another HOD, or every entry but those); each submission answers `awaiting` (`verification`, `approval`, `another_hod`). R64: with `awaitingOutcome=true` each answers `effective`, the approved amendment in force (`submissionId`, `version`, `payload`) or null. R65: `effective.authors`, the user numbers who made or submitted a version of it |
| GET | `submissions/watermark` (R59): the commit watermark (`MIN_ACTIVE_ROWVERSION`) a screen keeps with the first page of a list; `submissions/behind?…&changedFrom=&upToAt=&upToId=&order=` (R59): the entries (number and current version, at most 200) at or before that cursor that changed at or after the watermark |
| GET | `stations/{code}/machines?date=&shift=` (R58): the station's machines in service on that day and shift |
| GET | `review/summary?shopId=&from=&to=&status=` (R55): the verifier's and approver's summary by date, shift, station, model and defect, each row with its entries. In two-level mode amendments are left out (they skip verification). R57: `shift` filters in SQL; `afterAt`/`afterId` read the page after that entry; a capped page returns `truncated`, `nextAt`, `nextId`, `total` and `before` (bookings before this page). R58: the answer carries `readAt`; a later page with `since` (the first page's `readAt`) also answers `arrivedBehind`, the bookings that entered before its cursor since then. R59: the answer carries `watermark`, taken before the read; a later page with `fromWatermark` answers `arrivedBehind` and `behind` (number and version), decided by commit, not by the clock (`since` still works. R66: each entry with a rework result carries `outcomeBinding`, `outcomeBoundId`, `outcomeBoundVersion`) |
| GET | `review/rows?shopId=&from=&to=&shift=&reviewGroup=` (R74): the summary rows with each row's bookings of every status (Submitted, Verified, Approved, Returned; voided duplicates and, with two levels, amendments left out), counted in bookings: `total`, `pendingVerification`, `verified` (= `approved` + `awaitingApproval`), `approved`, `awaitingApproval`, `returned`, `otherRoute`, `approvedUnverified`, `quantity` (wheels or operations, context only) and `entries`. R75 (Astra R74 H2): voided bookings are left out in the query itself, every booking of the range is read (keyset pages of `Register:ReviewRows:ReadPage`, default 2,000), so the counts are always the whole range's and `partial` is always false; a range of more than `Register:ReviewRows:Max` bookings (default 20,000) is refused `400 range_too_large` (args: the count and the limit). Each row sends at most `Register:ReviewRows:RowPage` entries (default 100) with `more` and `nextAfter`; `&rowKey=<key>&after=<nextAfter>` reads that row's next page (a stable cursor of creation time and id; `400 cursor_invalid`). R75 (Astra R74 M2): `approvedDirectHod` counts the bookings approved by a second HOD after an HOD's month-end correction (no Section Incharge verification); they are in neither `verified` nor `approved`, and each entry carries its `approvalRoute` (`verified`, `hod_direct`, `one_level`). Verifiers and approvers only (`403 not_reviewer`); `400 range_invalid`, `400 review_group_invalid`. R76 (Astra R75 H2): the range is read between two stamps and read again (at most 3 times) when it changed meanwhile; still changing: `503 rows_changing`. Each row carries `digest` (SHA-256 of every booking's number, version and status, 32 hex characters), the same on each page of an unchanged row. R77 (Astra R76 M2, M3): `digest` covers every field of each booking's card (result and binding included); the range is read between two scoped change stamps (the scope's bookings, decisions, versions, amendments and the signer's cover) with the scope worked out again afterwards, so changes in other shops no longer cause a read again |
| POST | `review/rows/resolve` (R76, Astra R75 M3): `{shopId, from, to, shift, reviewGroup, selected:[id…]}` answers `entries` (each `{rowKey, entry}` as the range holds it now; a booking voided, out of the range or filtered out is absent) and `readAt`. 1 to 400 numbers, no empty number (`400 selected_invalid`, args the limit); verifiers and approvers only |
| POST | `submissions/{id}/rebook` (R56): `{submissionId, expectedVersion, stationCode, productionDate, shiftCode, payload, note}`. The maker's own returned entry is booked again as a new entry at another station, day or shift; the original is closed by the maker's `Void` naming it. Refusals: `not_owner`, `not_rebookable`, `stale_version`, `month_closed` and (R83 follow-up) `month_final` for either day, `rebook_same_place`, `station_not_assigned`, `action_not_at_station`, `shift_unknown`, `future_date`, `shift_closed`, `submission_id_reused`. R57: the same request again returns the stored entry; a changed request under that number is `409 rebook_differs`, a second rebook under another number `409 already_rebooked` (both with `args` [station, day, shift, entry]); `note_too_long` (over 500). R58: the replay compares the normalized note too, also after a lost race |
| POST | `submissions/{id}/versions`, `submissions/{id}/decision` (R55: decision `Verify` in two-level mode; `Return` carries `reasonCode`, one of `ReturnReasons`, and `Other` needs a note; R59 revised: `ReworkPass` / `ReworkFail` on a rework entry, by its Section Incharge, one per version, with no change of status or figures. R64: a rework result carries `effectiveId`, the amendment in force it was shown (null: none); another in force is `409 outcome_booking_changed`; a Verify/Approve note in the group form is `400 note_group_form`. R65: a rework result also carries `effectiveVersion` with `effectiveId` (`400 outcome_effective_version`); the result keeps that binding and a repeat replays only with the same signer, result and booking (`409 outcome_recorded`, args result, number, version; `outcome_booking_changed` args shown and in-force number and version); `403 outcome_amender` for an author of the amendment in force; approving a production amendment whose count would double one recorded since is `409 approval_production_clash`; a machine booking without a current shift calendar is `503 shift_calendar_unavailable` (retry). R66: `effectiveId` and `effectiveVersion` both or neither, never the empty number (`400 outcome_effective_version`); a result recorded before bindings were kept, or with a binding outside the booking's own history, is never a replay: `409 outcome_binding_unknown` (args result, version) when its booking cannot be established, `outcome_recorded` "against the booking as booked" when it can; the answer to a recorded result carries `outcome`) R67: the binding is the work in force when the result was recorded (recorded order, cross-checked against the times); `outcome_binding_unknown` args are `[result, version, reason]`, the reason empty when not known. R70: a result already stored for the version pressed answers a request for that earlier version before `outcome_closed` and `stale_version` (a replay for the same signer, result, booking and note; otherwise `409 outcome_recorded`), so a delayed resend after a correction to a new version is never read as "not recorded"; `not_reviewer`, `not_found` and the role check still come first. The replay compares the note as stored (trimmed, empty = none): the same press with another note is `409 outcome_recorded` ("… with a different note …"); `note_too_long` is checked before the stored result. Each `outcomes` entry carries `note`. R71: the stored result of the version pressed answers whatever the booking's version **or status** now (a returned booking still at that version included), and again under the chain's lock; the note is trimmed of the characters listed in `RegisterService.NoteSpace` (the tablet trims the same).. R73: each refusal of a decision names the request it refused, `request: {action: "decision", submissionId, version, decision}` (and a refusal of `GET submissions/{id}` names `{action: "read", submissionId}`); the tablet settles a press only on that echo |
| POST | `decisions/group` (R59 revised): `{groupId, decision, items:[{submissionId, version}], note}`. Verify or Approve several entries as shown on the summary; each is checked again at its version, all or none, and each keeps its own decision record naming the group. The same group again is answered as done; a group number reused for other entries is `409 group_id_reused`. R61: the answer carries `groupId`, `decision`, `members` (the frozen membership, `id:version` sorted) and `outOfScope`; a number reserved by db/24 is `409 group_id_reused`. R62: every refusal ends its `args` with `group:<number>` and closes that number for good; a group with an amendment is `400 group_amendment`. R63: exactly the group recorded before db/23 under that number, sent again by its signer, is answered as recorded (`replayed: true`). R64: `historical` and `basis` on such a replay; any other request under a number that carries the signer's own decisions is `409 group_reconcile` (nothing decided; marked with the group) R67: every receipt carries `decidedBy` and `digest` (SHA-256 of group id, decision, members, written note and signer). |
| POST | `decisions/group/{groupId}/settle` (R62): what became of a group whose answer was lost. `settled: recorded` with the receipt (`decision`, `members`, `entries`, `outOfScope`, `replayed`), or `settled: not_recorded`, after which the number is closed and can never record. A number recorded by another signer is `409 group_id_reused`. R63: a number used before db/23 answers `recorded` with `historical: true` (the receipt rebuilt from its decisions) or `settled: reconcile` (decisions exist but do not establish one group of this signer; nothing is decided again), never `not_recorded`. R64: one group needs one complete note and one decision time on every decision; historical answers carry `basis: decision_notes` R67: the receipt carries `decidedBy` and `digest`, out of scope too. |
| GET | `decisions/group/{groupId}` (R63): the read-only lookup, for a damaged record the tablet cannot bind to its signer. The same answers as the settle, but nothing is closed: `settled: open` when nothing is recorded under the number and it is not closed (a request on its way may still be recorded); `not_recorded` only for a number already closed |
| POST | `submissions/{id}/retire` (B7): settle an entry number; answers `{retired, held}`. B8: operators only (`retire_not_allowed`); a number retired by another person, or held by another person's entry, is `409 submission_id_reused` |
| GET | `shifts/handover` |
| POST | `shifts/close` (B11: an operator's Close carries `attendanceId`, the stint it closes (`400 attendance_required`, `attendance_mismatch`, `stint_changed`), and `closeId`, its close number: a repeat is answered without closing again; `close_cancelled`, `close_id_reused`. B12: the answer carries `close`, the Close's receipt (`closeId`, `attendanceId`, `outcome`, `shopId`, `productionDate`, `shiftCode`; `null` for a Close without a number); a repeat must name the same stint, shop, day and shift. B14: a new Close carries `app`, exactly the current one (`409 app_out_of_date` / `app_not_supported`); a repeat of a Close that was done is answered whatever the version), `shifts/reopen`, `shifts/cover` |
| POST | `shifts/close/{closeId}/settle` `{cancel}` (B11, operators): what became of a Close: `Closed`, `Cancelled` or `Unknown`, with its `closeId` (B12: the tablet accepts only an answer naming its own number and, for `Closed`, its stint; B13: and its shop, day and shift; B14: no app version needed); with `cancel: true` a Close the server has not seen is recorded as cancelled and can never close later |
| GET | `reports/morning`, `reports/period`, `reports/shift-map?from=&to=` (R59 revised: approved wheels, operations and bookings by booked and by reported shift, with the **Unresolved** bucket; 93 days at most) |
| POST | `admin/dies` |
| PUT | `admin/users/{id}/stations`, `admin/stations/{code}/machines`, `admin/dies/{id}/active` |
| POST | `shifts/not-worked`, `shifts/handover/confirm` (B3) |
| GET | `export/dpr?month=` (plant QM, Management): the register month as a DPR workbook (B3) |
| POST | `reconcile` (multipart, plant QM only since B5): reconcile the plant's workbook (B3) |
| GET | `reconciliations?month=`, `reconciliations/{id}` (B3) |
| POST | `admin/setup`, `admin/analysis-dataset` (administrator; dry run by default) (B3) |

## Tests

| Suite | Result |
|---|---|
| Unit: register rules, and (B3–B13) the DPR workbook writer and reader, reconciliation and the analysis bundle (`RegisterSheetsTests`, 37; B13 adds headings read from the two heading rows only) | 535 unit tests, all pass (R58) |
| Integration on SQL Server through the real API and the low-privilege login (`RegisterTests`, 27, including the B3–B6 export, reconciliation, set-up, plant scope, month binding, snapshot, station-move sequence, (B6) the snapshot retry re-reading names, a reopened shift and a retired shop, and (B7) retired entry numbers under concurrent sends, a reopened shift with its definition deactivated, the register switch and its readiness check, and (B8) the retirement scope and owner, and every readiness column grant, and (B9) one correction per retired number and the older-app refusal, and (B10) the handed-over stint, the original number and the earlier attempt of a correction, a losing insert rolling its link back, a replay with other predecessors and an amendment naming a correction, and (B11) a delayed Close of one stint while another is open, a Close naming an ended stint (`stint_changed`), close numbers answered once, checked and cancelled, the punch's own stint after a handover and a restart, the QM-confirmed handover in the context, and a replay with the roles swapped, and (B12) the Close's receipt and its repeat, a repeat naming another shift, a delayed Close of an earlier stint beside a later ended one, and a replay of a B10 correction without roles, and (B13) stints starting at the same instant and the exact app version, and (B14) the current app version required to start a shift and for a new Close, with its repeat and the settle left open to every version; 38 in all) | pass |
| Whole integration suite | 138 pass (R55 adds `RegisterVerificationTests`, 4; R56 adds `RegisterR56Tests`, 8; R57 adds `RegisterR57Tests`, 7; R58 adds `RegisterR58Tests`, 6) |
| Die master tool (`tools/tests`, synthetic workbooks) | 2 pass |
| Synthetic walkthrough through the screens (`tools/register/e2e`, Chromium, 90 screenshots, axe on 15 screens; B5 adds the send cut off by a closed page and by a 502, sign-out across tabs, the tab strip on a tablet, both service workers, and the dashboard's register publish; B6 adds a second tab while a send is on its way (with and without Web Locks), late answers across a sign-out, storage failures at sign-out, and a question left open at handover; B7 adds T16–T19 and two tabs claiming at once; B8 adds T20–T22, the attempt token and a sign-out seen before a sign-in; B9 adds T23–T26, an empty retire answer, the tablet panel across a sign-in and a known sign-out as a storage event; B10 adds T27–T30, a correction of a correction and a discard against a same-time revision; B11 adds a queue opened by B9, receipts with an empty or other payload, Closes whose answer is lost (network down and up), a sign-out during a Close, Closes without Web Locks, and a check for stray "null" text on every screenshot; B12 adds an update that stops part-way with the service worker on, the cutover inventory, an app-11 entry, a receipt without the remark, and a Close answered without its receipt with a settle naming another Close; B13 replaces the part-way update with the one-bundle cases (scripts missing, the old worker's page stopped by the guard, the complete bundle, an offline reload, a next version that does not download), and adds entries saved by B11 and B12, a B11 form left open, app versions 11, 12 and 14, a Close receipt for another shift, and a Close the tablet could not record; B14 adds the offline bundle checked file by file (an empty file, a download cut off, a proxy's stale copy, a repair one file at a time, an offline reload, a damaged saved file), an upgrade held by another window, a lost Close followed by a shop change (stored and not stored), a save that meets an unrecorded Close outcome, and a wholly cached B13 app pressing Close) | 281 of 281 checks pass (`docs/evidence/register-b14/`) |
| The register's DPR export through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build, store mocked) | read without error, every check agrees, daily figures match, publish completes (`docs/evidence/register-b14/dashboard_upload.json`) |
| Hindi coverage (`tools/register/i18n_check.js`) | every screen sentence and server refusal has Hindi |
| Mutation | not run (owner, 3 Dec: basic tests only) |

The integration tests cover:
- the two-day walkthrough (return, correct and approve; leak clean and failed; two rework operations; transfer and return; HT and machining counts);
- lost acknowledgement and server restart;
- concurrent approvals;
- self-approval (API and database);
- void with a duplicate link;
- a retired machine;
- a late entry, a close and a reopen;
- handover and an alternate supervisor;
- scope refusals;
- amendment and reversal views;
- blank vs zero production;
- the catalogue.

## Readiness (stage B14)

| Item | State | Evidence or what is missing |
|---|---|---|
| Server rules, API, schema `db/19` with the station-machine map | Ready for review | Unit and integration suites (Tests above) |
| Operator, Quality Manager and Management screens (phone, Android tablet, desktop) | Ready for review | Synthetic walkthrough through the real screens, with screenshots at four widths (`docs/evidence/register-b2/`) |
| Tablet outbox: save first, same-id resend, recovery after closing the app, close blocked while entries wait | Ready for review in Chromium | Walkthrough failure cases (lost answer, offline save, reopen and sign-in, close blocked) |
| Hindi screens (operator and Quality Manager) | Translated; **plant review needed** | Hindi screenshots; `hindi_review.csv` for the reviewer; plant question 12 |
| Reconciliation with the plant's DPR sheets; register export for the morning dashboard; analysis dataset from the register | Ready for review on synthetic data (B4: Astra's High 1–5, 8, 9 fixed; B5: every read quantity accounted for, covered period before cutover; B6: unreadable controls, the edges of the read area, footer labels, selected dates, snapshot retry, reopened shifts, retired shops; B7: whole-label footers, numeric text, uncounted Rej. Trends columns, historical shifts, no figures to compare; B8: P/T by heading, calculated footers scanned, scientific notation; B9: whole left-out heading, merged headings, stage-sheet footers; B10: a merge over a counted column decided first; B11: a counted column under a percentage heading named; B12: a counted column must be headed by its own measure; B13: headings read from the two heading rows only; B14: no change) | Unit and integration tests; walkthrough screenshots 26–27 and 30; dashboard upload check. **Not yet run on a plant workbook** (needs the plant, outside Git) |
| The register inside the Quality web dashboard (tabs, one sign-in, sign-out across tabs) | Ready for review | Walkthrough screenshots 31–32, 34–37 and the B4/B5 dashboard checks; B6 cross-tab cases (screenshots 38–41); B7 late bodies, lock and sign-out order (screenshots 43–45); B8 corrections after an upgrade and in two tabs, a late queue read (screenshots 46–48); B9 an older app's form, a stale Discard, a late Save, the close re-count, the tablet panel (screenshots 49–53); B10 entries held after an upgrade, an incomplete receipt, a second Close, a form after the handover (screenshots 54–57); B11 a queue opened by B9, receipts with an empty or other payload, a Close without an answer, without Web Locks, and checked after its answer was lost (screenshots 58–62); B12 an update that stops part-way, the cutover inventory, a receipt without the remark, a Close without its receipt (screenshots 63–66); B13 the one-bundle update, offline reload, entries from B11 and B12, an old tab, a receipt for another shift, an unrecorded Close (screenshots 67–73); B14 a save finding an unrecorded Close, a cached B13 app's Close, a lost Close then a shop change, an upgrade held by another window, the checked offline app and its repair (screenshots 74–80) |
| Register switch (`Register:Enabled`, `Register:Participants`) and the readiness `register` check | Ready for review | Integration `B7_H7_M3_…`, `B8_M3_…`, `B8_M4_…`, `B9_H1_…`, `B10_…`, `B11_…`, `B12_…`, `B13_…`, `B14_…`; off by default in the release template |
| Plant set-up from one list (dry run first) | Ready for review | Integration test; `tools/register/setup.js` |
| Supervised one-tablet synthetic trial | Kit ready (B5 adds T10–T12, B6 adds T13–T15, B7 adds T16–T19, B8 adds T20–T22, B9 adds T23–T26, B10 adds T27–T30 and the cutover checklist, B11 adds T27b, T28b–T28d and T30b and revises the checklist, B12 adds T27c, T27d, T28e and T30c and rewrites the checklist, B13 rewrites T27c, extends T27d to two tablets, adds T27e, T27f, T28f and T28g, and secures the QM's list before the switch-off, B14 adds T27g, T27h and T28h–T28j); **not run**. On a separate test instance with its own databases (Astra, B6 review) | `TABLET_TRIAL.md`, *This tablet* panel (screenshot 28) |
| Accessibility (WCAG 2.1 AA, axe) | No serious or critical violation on the screens checked | `results.json` in the evidence folder; a person-led check (screen reader on Android) is **not run** |
| Supervised November review on the register | **Not run** | Needs the plant's sign-off on the station-machine list (question 11) and a cutover date |
| Live capture on a shared, release-signed Android tablet: save, recovery and handover | **Not run** | Needs the tablet, the plant network and a release-signed install; live capture stays on hold until these pass |
| The plant's sheets | **Kept in use** | The owner wants the sheets kept for reconciliation; no sheet is retired. A sheet could be retired only once the plant has reconciled and signed off its replacement |
| Plant-server install (Astra, B9–B13 reviews: hold) | **On hold** | Needs the B14 cutover checklist (`TABLET_TRIAL.md`) rehearsed on the test instance on two tablets (T27d) and the device tests passed (T27c on the release-signed tablet), then: the QM's list secured before the switch-off, and on each tablet the complete app staged with the register switched off, files, worker bundle checked against its hashes (also after an offline reload) and database version 7 verified, old queues inventoried offline and reconciled with the Quality Manager, one decision per number, no open Close, one receipt per punch |
| Parallel run beside the sheets (Astra, B10 and B11 reviews: hold) | **On hold** | Even after the device tests pass: until the duplicate-punch and handover findings are closed and the plant QM has reviewed the counted headings and recorded each discrepancy in the first supervised reconciliation. Demonstrate both ambiguous-heading refusals with synthetic sheets. The sheets stay in use |
| Merge, deployment, live plant connection | **Not done** | Each needs separate authorization |


## Round R85 · operator review

This review branch builds on R84 at `635c0b9`. It has no schema migration. The [screen guide](R85_REVIEW.md) separates the operator simulator from the register. Existing sheets and the DPR remain in use.

* Rejection approvals, including reversals, acquire the same chain lock before reading the decision clock. A competing child can no longer retain a legacy unreadable cavity after an approved reversal. The concurrent regression pauses the first database update, starts the child and then releases the reversal.
* A station with no machines in service for the whole day now warns on the board and form. Empty rebook targets also block a new machine-dependent booking. Existing corrections keep the existing exception. A PT or FI casting date changed without an input event requires choosing a casting shift again before submission.
* The two-level operator is labelled Quality maker. My Bookings shows defect names and quantities under the existing subtotal. Rework operations and setting usage stay separate. The MR table displays DENT MR and both totals. Management and the plant Quality Manager can select the monthly comparison in Sheets.
* The management screen test now waits for the fixture model and all eight tables. It checks the selected dates and reads the displayed shift rows together, retaining the independent expectation of 11 wheels, four operations and 16 bookings.

### R85 calculation and presentation review

The monthly comparison and practice calculator check production for each model, production day and shift before adding counts. For example, S1 production of 50 cannot cover a lone S2 rejection. The rejection remains visible, but the affected model, customer subtotal and overall percentage stay blank until S2 production is present. Each basis is checked independently. A count too small to include setting can still be valid as a net count. Both calculators round 3 out of 4,000 to 0.08%.

The worked example uses 200 gross and 196 net for the same shift. The browser keeps the entered number fixed when the basis changes. The simulator assumes S1 and S2 before and after 14 November 2026. Confirm the actual historical schedule before installation.

The operator kit includes twelve numbered screens and a bookmarked PDF. The practice tables can be reached by keyboard and scrolled horizontally. The Quality maker and lost-answer checks verify the defect subtotal separately from the single booking card and the server record.

## Round R86 · operator navigation and problem reports

The [R86 screen guide](R86_REVIEW.md) covers the review kit and the register. The plant reviewer can open the HTML after extracting the ZIP. The guide includes a PDF alternative for managed computers. All examples use synthetic data. No schema update is needed.

The report flow demonstrates a handoff on the same tablet. A local report does not contact a manager, change any figure, settle an outbox entry or release a hold. Operators must still show problems to the Quality Manager. No release or plant trial is authorised.

## Round R87 · operator controls, shared alerts and management reporting

See the [operator, Quality and management guide](R87_REVIEW.md) for scope, calculations and remaining trial checks.
This round adds a new master database script, `db/28_upgrade_master_register_r87.sql`, for shared problem reports and HOLD tracking. It is required before running the updated API. Detection time is optional. Existing approvals, closure rules and DPR calculations remain in force. Only the synthetic rehearsal is authorised.

### R87 independent review corrections

For a disposable installation, run the updated master migration 28 before the final grants in 15. Use the restricted API identity for readiness and issue checks. A HOLD stays open after cavity confirmation until Quality records its disposition. An open tag is unique within its shop. The API does not allow release without a linked approved rejection outside synthetic practice.

The [review guide](R87_REVIEW.md) describes the two production bases, production-day comparison, draft recovery and trial limits. The [browser kit instructions](../../tools/register/practice/README.md) include offline and connected checks. The management export now includes prior-month comparisons, production gaps, the daily calendar, machine rates, casting feedback, a defect matrix and open shifts with bookings. No target or change to the signed DPR is implied.

## R88 review corrections

See [R88 register corrections](R88_REVIEW.md) for draft ownership, tagged HOLD closure, exception reporting, rework history, workbook validation and provisional plant decisions. Repeat db/28 and db/15 on the disposable test environment before testing the new build.

## R103 reporting and private sample

See [R103](R103_REVIEW.md) for gross and net historical counts, zero-count handling, large production totals, and the private cell roster regression. All release holds remain.

## R104

[Reporting checks, HOLD review and open decisions](R104_REVIEW.md).

## R105

[Production coverage, trial rosters, report labels and review checks](R105_REVIEW.md).

## R106

[Idle production, historical corrections, approved rework and regression checks](R106_REVIEW.md).

## R107

[Production coverage, trial checks, daily assignments, the adjustment review and offline practice](R107_REVIEW.md).

## R108

[Daily assignment diagnostics, private master comparisons and open decisions](R108_REVIEW.md).

## R109

[Approval reconciliation, configuration checks, master file validation and pending plant questions](R109_REVIEW.md).

## R110

[Combined production warnings, two-tab delivery, workbook checks and open plant decisions](R110_REVIEW.md).

## R111

[Read the supervised trial, production exceptions and handover review guide](R111_REVIEW.md).

## R112

[Plant answers C6, D10, B6, D11 and A3: PT/FI basis, baseline, HOLD closure, late offline rejections and the allocation deadline](R112_REVIEW.md).
