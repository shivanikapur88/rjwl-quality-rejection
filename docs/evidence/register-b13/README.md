# Register stage B13: verification evidence (synthetic data only)

Code under test: branch `claude/shopfloor-register-b13` (stacked on B12 at `64871df`, PR #48; B12 on B11 `64c9edc`, PR #47; B11 on B10 `e5be4bf`, PR #46; B10 on B9 `f9a4f53`, PR #45; B9 on B8 `3b72ba3`, PR #44; B8 on B7 `a48be88`, PR #43; B7 on `main` at `810937f`). Every account, machine, model, die and figure here is synthetic (`tools/register/e2e/seed.js`, `Register:SyntheticData=true`, `Register:Enabled=true` on the test API, and the tests' `SYN-*` names). No plant workbook or plant figure was used. The walkthrough's exported and edited workbooks are not kept in Git; the walkthrough recreates them.

| Check | Result | File |
|---|---|---|
| Synthetic walkthrough through the real screens (Chromium, fresh test databases): B2 journeys, B3 trial cases and sheets, B4–B13 cases, the dashboard's one sign-in | 262 of 262 checks pass | `summary.txt`, `results.json` (each B9–B13 check's `detail` holds the tablet entry numbers, close numbers, stints, database versions, worker builds and server ids) |
| Screenshots: phone, Android tablet portrait and landscape, desktop; English and Hindi | 83 (new in B13: 67–73; B12's 63–64 are replaced by 67–69) | `screenshots.md` |
| Accessibility (axe-core, WCAG 2.1 A and AA) on 15 screens | no serious or critical violation | `results.json` (`axe`) |
| The register's DPR export through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build; claude.ai store mocked in the browser, nothing published) | read without error; every dashboard check agrees; daily figures match the register (Overall 7.00 %); publish to the mock store completes | `dashboard_upload.json`, `register_export_expected.json` |
| Integration suite on SQL Server (real API, low-privilege login) | 111 pass (register 37) | `integration_tests.txt` |
| Unit suite | 512 pass (`RegisterSheetsTests` 37) | `unit_tests.txt` |
| Die master tool (`tools/tests`) | 2 pass | — |
| Hindi coverage | every screen sentence (458) and server refusal (89) has Hindi | `i18n_check.txt` |
| Guard scans: SQL password, plant names (changed files and this folder) | none found | — |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

The walkthrough was run until it passed; only the last run is kept. What the earlier runs found (all test-only changes, no code change):
- Two older checks posted directly to the API with `app: 12`; B13 accepts exactly 13, so they were refused `app_out_of_date` as designed. They now send 13.
- The B13 H2 case first ran "scripts missing" before "old page": the B10 worker is network-first and saved the B13 page it was given, so it no longer had a B10 page to offer. The old-page case now runs first, while the old worker still holds its B10 page, and also refuses the `b13/` scripts so the B13 worker cannot install in between.
- Chromium does not pass a service worker's own script request through the test's routes, so a "next version" worker could not be offered from the test. That sub-case now offers a page of another build (B14) from the network and checks that the installed bundle's B13 page is used; a worker whose files do not all download is shown not to install in case (b) (*Opens without the network* still names the old worker).
- A later B12 case reloaded expecting the shift screen; the removed B12 block had started the shift as a side effect. Those reloads now accept either screen and start the shift.

## Astra's B12 findings and where each is tested

| Finding | Test |
|---|---|
| H1 entries saved by B11 were not held by B12 (both database version 5); a B11 form left open could save after the inventory | Walkthrough B13 H1 (T27d a): the B11 build (`64c9edc`) saves a WIP count of 9, reworks of 7 and 12 operations (PT · Welding), a production of 40, a transfer and a leak test; the B12 build (`64871df`) opens the same queue (still version 5, nothing held) and saves a reject of 4. B13 opened signed out: database version 6, all seven held `inheritedFrom: 5`, the cutover inventory lists every number with quantity, unit and details and no remark (screenshot 70); after sign-in no POST, no server row, all still held. (T27d b): a B11 tab with a reject form open; B13 opens in another tab (version 6); the B11 Save shows the newer-version notice, stores nothing, sends nothing; its queue file now gets `VersionError` (screenshot 71) |
| H2 a partial update still ran the old screen with the old queue | Walkthrough B13 H2 (T27c), **service worker on**, B10 (`e5be4bf`) installed with two unsent copies (database version 4). (a) The page, the old `register.js`/`outbox.js` and the `b13/` scripts are refused: the old worker supplies its saved B10 page and scripts, the network gives `i18n.js`, which is now `stale.js`; the guard stops the B10 screen (*did not finish updating*, `stale.js · an older page`); database 4, entries unchanged, no POST (screenshot 67). (b) The B13 page arrives but `b13/register.js` and `b13/outbox.js` do not: the opening note says the update did not finish, no sign-in, the old worker is still in place, database 4, no POST (screenshot 68). (c) Everything downloads: the B13 worker reports `B13`, 14 of 14 files; database 6, both held from 4, no POST. (d) An offline reload opens B13; *This tablet* shows *App files* B13 and *Yes: version B13 is kept on this tablet (14 of 14 files)* (screenshot 69). (e) A B14 page offered by the network is not used |
| M1 a Close receipt for another day and shift settled the Close | Walkthrough B13 M1 (T28f): the Close is answered `200` with a receipt naming its number, stint and `Closed` but the previous day and shift A: mark kept, server stint open; a settle answered `Closed` for another shift: *about another Close*, mark kept (screenshot 72); *Cancel the Close* settles it |
| M2 a settled Close the tablet could not record | Walkthrough B13 M2 (T28g): with the tablet's write failing, *Cancel the Close* shows that the server cancelled it **and** that the tablet could not record it; the number and *Check the Close* stay (screenshot 73); once the tablet can write, *Check the Close* settles it. Closed directly with the write failing: the toast says the server closed the shift but the tablet could not record it; the start screen shows the Close; *Check the Close* then settles it (*That Close went through*) |
| M3 headings read from any row | Unit `B13_M3_headings_come_from_the_heading_rows_only`: a measure's title in R1 over an empty heading row names R41; "Warm-up" in R39 over "Nos." in R40 agrees |
| M4 the inventory lacked units and rework details | Walkthrough B13 H1 (T27d a), screenshot 70: "7 operations", "12 operations", "PT · Welding", "9 pieces", the transfer route, WIP location and leak-test wheel |
| M5 tied start times handed over a later stint | Integration `B13_tied_stint_starts_and_exact_app_version`: two stints starting at the same instant; the Close of the first does not hand over the second |
| L1 app version as a lower bound | Integration `B13_…` and walkthrough B13 L1: app 11 and 12 `409 app_out_of_date`, app 14 `409 app_not_supported`, none stored; app 13 stored |
| Checklist: secure the QM's list before the switch-off | `TABLET_TRIAL.md`, cutover checklist step 2 (the QM's list after the last punch, before `Register:Enabled=false`); step 5 reconciles against it; T27d rehearses it on two tablets |

## Still open

- The plant-server install stays on hold until the B13 cutover checklist has been rehearsed on the test instance on two tablets (T27d) and the device tests have passed on the release-signed tablet (including T27c with its service worker, and the offline reload).
- The parallel run and live capture stay on hold (Astra). The plant's sheets stay in use.
- A worker update offered while the tablet is in use is checked in the trial (T27c e) by the IT person; the walkthrough cannot offer a new worker script through its test routes.
- The inventory table is wider than a tablet screen and scrolls sideways inside *This tablet*; screenshot 70 shows its first columns, the check reads every column's text.
- Roster scope (B6), a possible false alarm for a space-grouped part number (B7), RCM welding in the dashboard (B3 M5 / question 13), a shop retirement without an effective date: unchanged.
- Not verified here: Chromium only. The release-signed Android tablet (T1–T30c of `TABLET_TRIAL.md`), the Android screen reader, the plant network, a plant workbook and the plant's Hindi review all need the plant.
