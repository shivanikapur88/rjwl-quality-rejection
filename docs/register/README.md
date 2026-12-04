# Paperless shop-floor register (Stages B1 to B4)

Stage B1 added the server side: schema `db/19`, Core rules, the API and tests. Stage B2 adds the screens for operators, Quality Managers and management, the tablet outbox, Hindi, several machines per station, and a synthetic two-day walkthrough through the real screens. Stage B3 fixes Astra's B2 findings (H1–H9, M1–M6) and adds:
- reconciliation with the plant's DPR sheets, which stay in use (no sheet is retired);
- the register month as a DPR workbook for the morning dashboard, and as the app's analysis dataset;
- plant set-up from one list (dry run first);
- the tablet trial kit (*This tablet* panel, `TABLET_TRIAL.md`, Hindi review list).

Stage B4 fixes Astra's B3 findings (High 1–9 and the seven Medium findings) and brings the register into the Quality web dashboard: a *Shop-floor register* tab group with one sign-in (see *The Quality web dashboard*).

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
- **Awaiting server confirmation:** the entry was sent and no answer has come back. It is sent again with the same id; the server answers a repeat with "already submitted", so a lost answer never makes a second entry.
- **Submitted for approval:** the server has the entry. From then on, the server's state is shown (returned, approved, voided).
- **Not accepted:** the server refused the entry, for example a second production count for the machine-shift or a late entry into a closed shift. The reason is shown, and the operator corrects and resends it or discards it.

Each entry belongs to the person who saved it, the server it was saved for and their shift visit. It is sent only while that person is signed in to that server. The sign-in screen says how many entries wait on the tablet. A shift cannot be closed while one of its entries is still on the tablet.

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
  - SETTING, booked once under CR;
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

## API (`/api/register`)

| Method | Endpoint |
|---|---|
| GET | `me`, `models`, `context` (who is signed in, their stations and machines, open shift; with the shift calendar) |
| GET | `catalogue` |
| POST | `shift/start`, `shift/end` |
| POST | `submissions` |
| GET | `submissions`, `submissions/{id}` |
| POST | `submissions/{id}/versions`, `submissions/{id}/decision` |
| GET | `shifts/handover` |
| POST | `shifts/close`, `shifts/reopen`, `shifts/cover` |
| GET | `reports/morning`, `reports/period` |
| POST | `admin/dies` |
| PUT | `admin/users/{id}/stations`, `admin/stations/{code}/machines`, `admin/dies/{id}/active` |
| POST | `shifts/not-worked`, `shifts/handover/confirm` (B3) |
| GET | `export/dpr?month=` (plant QM, Management): the register month as a DPR workbook (B3) |
| POST | `reconcile` (multipart, Quality Manager, plant QM): reconcile the plant's workbook (B3) |
| GET | `reconciliations?month=`, `reconciliations/{id}` (B3) |
| POST | `admin/setup`, `admin/analysis-dataset` (administrator; dry run by default) (B3) |

## Tests

| Suite | Result |
|---|---|
| Unit: register rules, and (B3, B4) the DPR workbook writer and reader, reconciliation and the analysis bundle (`RegisterSheetsTests`, 20) | 495 unit tests, all pass |
| Integration on SQL Server through the real API and the low-privilege login (`RegisterTests`, 26, including the B3/B4 export, reconciliation, set-up, plant scope, month binding and snapshot) | pass |
| Whole integration suite | 100 pass |
| Die master tool (`tools/tests`, synthetic workbooks) | 2 pass |
| Synthetic walkthrough through the screens (`tools/register/e2e`, Chromium, 44 screenshots, axe on 15 screens; B4 adds the uncertain resend, the sign-out during a download, the unreadable queue, a long file name on a phone, a reopened run and the dashboard's one sign-in) | 138 of 138 checks pass (`docs/evidence/register-b4/`) |
| The register's DPR export through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build, store mocked) | read without error, every check agrees, daily figures match, publish completes (`docs/evidence/register-b4/dashboard_upload.json`) |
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

## Readiness (stage B4)

| Item | State | Evidence or what is missing |
|---|---|---|
| Server rules, API, schema `db/19` with the station-machine map | Ready for review | Unit and integration suites (Tests above) |
| Operator, Quality Manager and Management screens (phone, Android tablet, desktop) | Ready for review | Synthetic walkthrough through the real screens, with screenshots at four widths (`docs/evidence/register-b2/`) |
| Tablet outbox: save first, same-id resend, recovery after closing the app, close blocked while entries wait | Ready for review in Chromium | Walkthrough failure cases (lost answer, offline save, reopen and sign-in, close blocked) |
| Hindi screens (operator and Quality Manager) | Translated; **plant review needed** | Hindi screenshots; `hindi_review.csv` for the reviewer; plant question 12 |
| Reconciliation with the plant's DPR sheets; register export for the morning dashboard; analysis dataset from the register | Ready for review on synthetic data (B4: Astra's High 1–5, 8, 9 fixed) | Unit and integration tests; walkthrough screenshots 26–27 and 30; dashboard upload check. **Not yet run on a plant workbook** (needs the plant, outside Git) |
| The register inside the Quality web dashboard (tabs, one sign-in, shared sign-out) | Ready for review | Walkthrough screenshots 31–32 and the B4 dashboard checks |
| Plant set-up from one list (dry run first) | Ready for review | Integration test; `tools/register/setup.js` |
| Supervised one-tablet synthetic trial | Kit ready; **not run** | `TABLET_TRIAL.md`, *This tablet* panel (screenshot 28) |
| Accessibility (WCAG 2.1 AA, axe) | No serious or critical violation on the screens checked | `results.json` in the evidence folder; a person-led check (screen reader on Android) is **not run** |
| Supervised November review on the register | **Not run** | Needs the plant's sign-off on the station-machine list (question 11) and a cutover date |
| Live capture on a shared, release-signed Android tablet: save, recovery and handover | **Not run** | Needs the tablet, the plant network and a release-signed install; live capture stays on hold until these pass |
| The plant's sheets | **Kept in use** | The owner wants the sheets kept for reconciliation; no sheet is retired. A sheet could be retired only once the plant has reconciled and signed off its replacement |
| Merge, deployment, live plant connection | **Not done** | Each needs separate authorization |

