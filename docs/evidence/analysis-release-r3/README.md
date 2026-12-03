# Analysis release, round r3: evidence

Branch `claude/analysis-release-r3`, stacked on PR #14 (`claude/analysis-release-r2`, head `04bd5ee`). Fixes Astra's review of
PR #14, the complete Fable check and its re-check, and keeps text minimal on phones. **Synthetic data only**: no plant workbook or
row-level plant data here.

| Folder / file | What |
|---|---|
| `verify/` | Clean clone of `c3cbf08` (final: adds the "Rejection Analysis" title, RICO logo and a CSS fix): build incl. Android, unit 402/402, integration RCSI OFF 74/74 and ON 73/74 (one unexplained 401 at a fresh supervisor's sign-in; five repeat runs 74/74 in `integration_ON_repeat.txt`), fresh install, upgrade path, import check, end to end 57/57, APK hash |
| `verify-213abc8/` | Clean clone of `213abc8`: everything passed (unit 402/402, integration ON and OFF 74/74, end to end 57/57); `integration_OFF_repeat.txt`: five RCSI OFF runs after the retry change |
| `verify-first-run/` | Clean clone of `5973525`: all passed except one RCSI OFF test (a report read lost the deadlock retries); led to six read attempts with back-off (`213abc8`) |
| `fable_check.md` | The complete Fable check (930 figures, 0 mismatches), its re-check (1,032 figures, 0 mismatches) and the fixes |
| `mutation_check.txt`, `mutation_check.py` | Guard checks: 40 rules removed one at a time in a copy; a test must fail every time |
| `design_check/` | Overflow check at five widths, phone note marking, the warning clamp fix after the clean-clone run |
| `screenshots/` | Desktop (1366 px), tablet (768 px) and phone (390 px) screenshots of every screen and the end-to-end steps |
| `dashboard-v18/` | Shared claude.ai analysis dashboard page v18 (store version 20): source, v17 → v18 diff, checks (plant figures removed) |
| `dashboard-v19/` | Shared dashboard page v19 (store version 21): title "Rejection Analysis" and the RICO logo; the complete November month published from the plant workbook (publication `mx4fucq0b736rz`, 1–30 Nov) with its check results; the leak tracker re-parsed and found identical to the live leak tables; scripts used (no plant figures in this repository) |
