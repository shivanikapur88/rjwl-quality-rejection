# Analysis release, round r3: evidence

Branch `claude/analysis-release-r3`, stacked on PR #14 (`claude/analysis-release-r2`, head `04bd5ee`). Fixes Astra's review of
PR #14, the complete Fable check and its re-check, and keeps text minimal on phones. **Synthetic data only**: no plant workbook or
row-level plant data here.

| Folder / file | What |
|---|---|
| `verify/` | Clean clone of `213abc8` (`verify8.sh`): build incl. Android, unit 402/402, integration RCSI ON and OFF 74/74, fresh install, upgrade path, import check, APK hash, end to end 57/57; `integration_OFF_repeat.txt`: five RCSI OFF runs after the retry change |
| `verify-first-run/` | Clean clone of `5973525`: all passed except one RCSI OFF integration test (a report read lost the deadlock retries); led to six read attempts with back-off (`213abc8`) |
| `fable_check.md` | The complete Fable check (930 figures, 0 mismatches), its re-check (1,032 figures, 0 mismatches) and the fixes |
| `mutation_check.txt`, `mutation_check.py` | Guard checks: 40 rules removed one at a time in a copy; a test must fail every time |
| `design_check/` | Overflow check at five widths, phone note marking, the warning clamp fix after the clean-clone run |
| `screenshots/` | Desktop (1366 px), tablet (768 px) and phone (390 px) screenshots of every screen and the end-to-end steps |
| `dashboard-v18/` | Shared claude.ai analysis dashboard page v18 (store version 20): source, v17 → v18 diff, checks (plant figures removed) |
