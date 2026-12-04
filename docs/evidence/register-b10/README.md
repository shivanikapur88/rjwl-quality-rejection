# Register stage B10: verification evidence (synthetic data only)

Code under test: branch `claude/shopfloor-register-b10` (stacked on B9 at `f9a4f53`, PR #45; B9 on B8 `3b72ba3`, PR #44; B8 on B7 `a48be88`, PR #43; B7 on `main` at `810937f`). Every account, machine, model, die and figure here is synthetic (`tools/register/e2e/seed.js`, `Register:SyntheticData=true`, `Register:Enabled=true` on the test API, and the tests' `SYN-*` names). No plant workbook or plant figure was used. The walkthrough's exported and edited workbooks are not kept in Git; the walkthrough recreates them.

| Check | Result | File |
|---|---|---|
| Synthetic walkthrough through the real screens (Chromium, fresh test databases): B2 journeys, B3 trial cases and sheets, B4–B10 cases, the dashboard's one sign-in | 225 of 225 checks pass | `summary.txt`, `results.json` (each B9/B10 check's `detail` holds the tablet entry numbers, predecessor numbers and server ids) |
| Screenshots: phone, Android tablet portrait and landscape, desktop; English and Hindi | 69 (new in B10: 54–57) | `screenshots.md` |
| Accessibility (axe-core, WCAG 2.1 A and AA) on 15 screens | no serious or critical violation | `results.json` (`axe`) |
| The register's DPR export through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build; claude.ai store mocked in the browser, nothing published) | read without error; every dashboard check agrees; daily figures match the register (Overall 7.00 %); publish to the mock store completes | `dashboard_upload.json`, `register_export_expected.json` |
| Integration suite on SQL Server (real API, low-privilege login) | 108 pass (register 34) | `integration_tests.txt` |
| Unit suite | 509 pass (`RegisterSheetsTests` 34) | `unit_tests.txt` |
| Die master tool (`tools/tests`) | 2 pass | — |
| Hindi coverage | every screen sentence (428) and server refusal (79) has Hindi | `i18n_check.txt` |
| Guard scans: SQL password, plant names (changed files and this folder) | none found | — |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

The walkthrough was run three times; only the third run is kept.
- Run 1 gave 224 of 225. T30's check read the tablet after the screen's own list lookup had already found the stored entry and removed the tablet copy (correct behaviour: the server holds exactly that entry). Astra's repro has the look-ups answering *absent*, so the check now makes them say so (an empty list, the number not found) and then reads the tablet: the entry is awaiting under its own number with no *Correct*. Only the walkthrough changed.
- Run 2 gave 225 of 225. Its screenshot 54 showed that the *My machines this shift* board counted both held copies (rejects 20 for SYN-G1), which would overstate rejects before a person has chosen between them. The register now leaves held entries out of the board.
- Run 3, kept here, gave 225 of 225 with that change (screenshot 54: rejects 0 while both copies are held). The integration suite (108) and the unit suite (509) were run on the same code.

## Astra's B9 findings and where each is tested

| Finding | Test |
|---|---|
| H1 two corrections saved by B7/B8 screens before the upgrade were both sent | Walkthrough T27: a tab runs the B8 files (commit `3b72ba3`, tablet database version 2); two copies of one reject (quantity 9 and 11, two numbers) are on its queue, unsent; the tab closes and the B10 app opens. Both are held (`held: 'inherited'`), nothing is stored, each card says *Check before sending* and warns of the other (screenshot 54). The operator discards the 9 and sends the 11: one row, under the 11's own number. B9's T23 now also checks that the B8 app's own entry is held after the upgrade (nothing stored) and is stored once after *Send* |
| H2 a second Close overwrote the first mark; a clock 121 s back saved against an active mark | Walkthrough T28: two tabs on the handover screen; tab 1's close request held at the API; tab 2's *Close my shift* sends nothing and says the shift is already being closed (screenshot 56); a third tab's save is refused during the close, also with its clock 121 s behind; one close request in all. B9's T26 now holds the close lock as a running Close does |
| H3 a form opened before the handover saved after it; the server accepted a punch after the handover | Walkthrough T29: the form open in the third tab saves after the Close: *You handed over this shift at this station*, values kept, nothing on the tablet (screenshot 57); a punch POSTed for that stint after the handover is `409` with no row. Integration `B10_stints_original_links_rollback_and_replay`: Close (handover) then a punch → `stint_ended`, nothing stored; after starting the shift again the same number is stored. Existing integration tests: a late entry after the plant QM's reopen is still accepted |
| H4 `201 {}` after the server stored the entry led to *Correct* and a second entry | Walkthrough T30: the API stores the entry, the tablet receives `201 {}`, and the look-ups answer *absent* (empty list, number not found): the entry stays *Awaiting server confirmation* under its own number with no *Correct* button (screenshot 55); the next send is answered with the stored entry; one row, same number |
| H5 "Rejection % of production" merged over P40:R40 with 23 at P41 got an all-clear | Unit `B10_H5_a_percentage_heading_merged_over_a_counted_column_names_its_figure`: P41 named, not agreed; the same heading on P alone with 0.05 agrees; `O40:P40` "Total Dispatch Nos." with 23 at P41 stays quiet |
| M1 a second retirement lost the original link | Integration `B10_…`: a correction names the original and the earlier attempt; both are linked; a later correction of the original is `already_corrected`; an attempt without the original, equal to it or to the entry itself is `replaces_invalid`. Walkthrough B10 M1: a tablet correction of a correction is sent with `replacesSubmissionId` = the original and `replacesAttemptId` = the intermediate number; one row; another correction naming the original is `409 already_corrected` |
| M2 a repeated `savedAt` let a stale Discard win | Walkthrough B10 M2: *Discard* opened on revision 1; a newer refused revision with the same `savedAt` replaces it; confirming discards nothing (*not discarded*); the newer revision stays |
| M3 duplicate-key race consumed the predecessor link | Integration `B10_…`: an attempt link refused after the original was linked rolls both back; six concurrent races of a plain entry and a correction under one number: one row, and the original's `ReplacedBy` is set only when the correction won |
| M4 replay ignored the predecessor; an amendment carrying both fields | Integration `B10_…`: a repeat naming another predecessor (or none) is `submission_id_reused` and links nothing; a plain stored entry repeated with a new predecessor is `submission_id_reused`; an amendment with `replacesSubmissionId` is `400 replaces_invalid` |
| L1 README upgrade note | `docs/register/README.md`: `db/19` on QualityMasterDB only, then `db/15` in each of the three databases |

## Still open

- The plant-server install stays on hold until the cutover checklist (`docs/register/TABLET_TRIAL.md`) is done on each tablet: old queues and open correction forms accounted for, held entries settled by the operator and the Quality Manager, the active app version checked, one receipt per punch.
- Without Web Locks (not the case in current Chrome on Android), a Close mark left by a closed tab is resolved with the server, and two Closes at once both reach the server (the server's own checks then decide); with Web Locks only one runs.
- A punch saved on the tablet before the handover but sent after it is refused `stint_ended`; the operator starts the shift again and presses *Send again*, or the Quality Manager records it.
- Roster scope (Astra, B6 review): acceptable for synthetic accounts; to be narrowed before real staff accounts.
- Possible false alarm (Astra, B7): a space-grouped part number right of Rej. Qty is still named (as *unknown*); to be checked at the first supervised reconciliation.
- B3 M5 / plant question 13: the morning dashboard's rework total still leaves out RCM welding.
- A shop retirement has no effective date.
- Not verified here: Chromium only. The release-signed Android tablet (T1–T30 of `TABLET_TRIAL.md`), the Android screen reader, the plant network, a plant workbook and the plant's Hindi review all need the plant.
