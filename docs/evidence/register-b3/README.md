# Register stage B3: verification evidence (synthetic data only)

Code under test: commit `554c3ac` on `claude/shopfloor-register-b3`. Every account, machine, model, die and figure here is synthetic (`tools/register/e2e/seed.js`, `Register:SyntheticData=true`, and the unit tests' `SYN-*` names). No plant workbook or plant figure was used. The exported and edited workbooks of the walkthrough are not kept in Git (their column headings are the plant's defect list); the walkthrough recreates them.

| Check | Result | File |
|---|---|---|
| Synthetic walkthrough through the real screens (Chromium, fresh test databases), B2 journeys + Astra's B2 trial cases + B3 sheets | 119 of 119 checks pass | `summary.txt`, `results.json` |
| Screenshots: phone, Android tablet portrait and landscape, desktop; English and Hindi | 40 (new in B3: 23–28) | `screenshots.md` |
| Accessibility (axe-core, WCAG 2.1 A and AA) on 14 screens, the Sheets tab and "This tablet" included | no serious or critical violation | `results.json` (`axe`) |
| The register's DPR export of the walkthrough month through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build; claude.ai store mocked in the browser, nothing published) | read without error; every dashboard check agrees; daily figures match the register (100 cast, CR 4, machining 80, MR 1, CRAM 2, warm-up 2, setting 1; Overall 7.00 %); publish to the mock store completes | `dashboard_upload.json`, `register_export_expected.json` |
| The same check on the unit tests' two-day month (two models, every reject category, all rework operations, a no-casting day) | as above | `dashboard_upload_unit_month.json` |
| Integration suite on SQL Server (real API, low-privilege login) | 98 pass (register 24) | `integration_tests.txt` |
| Unit suite | 483 pass | `unit_tests.txt` |
| Die master tool (`tools/tests`) | 2 pass | — |
| Hindi coverage | every screen sentence and server refusal has Hindi | `i18n_check.txt` |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

## What B3 adds to the walkthrough

- **Astra's B2 trial cases** (screenshots 23–25): close blocked while an entry is being resent; the QM's close stays "exceptions open" while an operator's handover is not confirmed; an offline reload with the service worker on, carrying on from the shift kept on the tablet.
- **Sheets** (screenshots 26–27): day 1's other shifts are confirmed as not worked; the plant QM downloads the register month as a DPR workbook (only day 1 is filled); the same workbook reconciles with every figure agreeing; a copy with 101 cast on day 1 instead of 100 is found on that day, with both values; both runs are kept, newest first, with SHA-256. The shop Quality Manager cannot download the export.
- **This tablet** (screenshot 28): app version, network, storage persistence, storage used, entries waiting, offline readiness.

## Known difference, reported as a plant question

The dashboard's rework total leaves out Detailed Rework Data's RCM (GDC) welding column; the register and its reconciliation count it. On the unit month that is 11 operations on the dashboard against 12 in the register (`COVERAGE_MATRIX.md`, question 13).
