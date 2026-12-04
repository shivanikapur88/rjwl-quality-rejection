# Register stage B8: verification evidence (synthetic data only)

Code under test: branch `claude/shopfloor-register-b8` (based on B7 at `a48be88`, PR #43, itself on `main` at `810937f`). Every account, machine, model, die and figure here is synthetic (`tools/register/e2e/seed.js`, `Register:SyntheticData=true`, `Register:Enabled=true` on the test API, and the tests' `SYN-*` names). No plant workbook or plant figure was used. The walkthrough's exported and edited workbooks are not kept in Git; the walkthrough recreates them.

| Check | Result | File |
|---|---|---|
| Synthetic walkthrough through the real screens (Chromium, fresh test databases): B2 journeys, B3 trial cases and sheets, B4–B8 cases, the dashboard's one sign-in | 201 of 201 checks pass | `summary.txt`, `results.json` |
| Screenshots: phone, Android tablet portrait and landscape, desktop; English and Hindi | 60 (new in B8: 46–48) | `screenshots.md` |
| Accessibility (axe-core, WCAG 2.1 A and AA) on 15 screens | no serious or critical violation | `results.json` (`axe`) |
| The register's DPR export through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build; claude.ai store mocked in the browser, nothing published) | read without error; every dashboard check agrees; daily figures match the register (Overall 7.00 %); publish to the mock store completes | `dashboard_upload.json`, `register_export_expected.json` |
| Integration suite on SQL Server (real API, low-privilege login) | 106 pass (register 32) | `integration_tests.txt` |
| Unit suite | 507 pass (`RegisterSheetsTests` 32) | `unit_tests.txt` |
| Die master tool (`tools/tests`) | 2 pass | — |
| Hindi coverage | every screen sentence (410) and server refusal (73) has Hindi | `i18n_check.txt` |
| Guard scans: SQL password, plant names (changed files and this folder) | none found | — |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

A first walkthrough run gave 200 of 201: every B8 case passed, and the one failure was the existing check "seven entries wait for review", read before the Quality Manager's list had been drawn after *Start my shift* (the following checks approved all six through the screen). The walkthrough now waits for the list heading before that check; the run kept here is the second, 201 of 201.

## Astra's B7 findings and where each is tested

| Finding | Test |
|---|---|
| H1 an uncertain entry refused by the B6 app, on the tablet at the upgrade, was corrected under a new number without settling the old one | walkthrough T20: the first send 502 (request kept); the tablet record rewritten as the B6 app left it (refused, ever uncertain, number never settled); page reloaded. With the settle call failing, *Correct and send again* opens nothing ("could not confirm this entry yet"); with it working, the old number is retired and the correction is sent under a new number; the original request then gets `409 id_retired`; **one** entry stored, under the new number (screenshot 46) |
| H2 two tabs corrected one retired entry twice | walkthrough T21: a retired refused entry opened for correction in two tabs; the first saves and sends; the second's Save says the correction was already saved and stays off (screenshot 47); one entry stored, none left on the tablet |
| H3 a late queue read showed A's entry on B's screen | walkthrough T22: A has an entry on the tablet; A's post-send refresh read of the queue is held; A is signed out from another tab; B signs in, opens a form; the read is released; Cancel: B's name and B's entries only (screenshot 48); A still finds the entry after signing in again |
| H4 renamed P/T, calculated footer, scientific notation | unit `B8_H4_…`: `P40`/`T40` "Additional casting rejections" with 23 on a day row; "Total rejection %" footer with 23 under `U`; "1e3", "2.5E+2", "1E3 nos" at `GDC Stage!BI5`: each withholds agreement and names the cell. Quiet: "Dispatch Qty", "Despatch", "Rejection % of production" |
| M1 a late answer rewrote a retired entry | walkthrough B8 M1 (in the page, the tablet's own outbox): claim, a second claim taking it over, completion as retired; the first claim's late answer and a second completion change nothing |
| M2 a seen sign-out's late broadcast refused a later sign-in | walkthrough B8 M2: register and dashboard: the sign-out seen through the storage key, a sign-in begun, the broadcast of the same sign-out delivered while the sign-in is held: the sign-in completes. An unseen sign-out still ends a sign-in on its way |
| M3 retirement scope | integration `B8_M3_only_the_operator_who_retired_a_number_holds_its_retirement`: Management, a QM, the plant QM and the administrator get `retire_not_allowed` and nothing is recorded; operator B asking for a number operator A retired gets `submission_id_reused`; `RetiredBy` stays A |
| M4 readiness column grants | integration `B8_M4_readiness_checks_every_register_grant_of_db15` (every grant of `db/15`'s register tables, column by column, is in the readiness check) and `B7_H7_M3_…` extended: revoking `UPDATE (ApprovedBy)` on submissions or `UPDATE (HandoverNote)` on attendance makes readiness 503 |
| M5 B6 database without the B7 table | `db/19` records `19b_register_retired_ids`; integration asserts the marker; `DATABASE_RUNBOOK.md` upgrade step 7a |
| Shift definition removed altogether | integration `B7_H6_…` extended: the definition renamed away; the morning screen still lists *CNC A: Reopened* |

## Still open

- Roster scope (Astra, B6 review): acceptable for synthetic accounts; to be narrowed before real staff accounts.
- Possible false alarm (Astra, B7): a space-grouped part number right of Rej. Qty is still named (as *unknown*); to be checked at the first supervised reconciliation.
- B3 M5 / plant question 13: the morning dashboard's rework total still leaves out RCM welding.
- A shop retirement has no effective date. Without Web Locks a closed tab's claim is taken over only after two minutes.
- Not verified here: Chromium only. The release-signed Android tablet (T1–T22 of `TABLET_TRIAL.md`), the Android screen reader, the plant network, a plant workbook and the plant's Hindi review all need the plant.
