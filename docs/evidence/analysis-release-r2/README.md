# Analysis release, round r2: evidence

Branch `claude/analysis-release-r2`, stacked on PR #13 (`claude/analysis-release`, head `5267344`). Fixes Astra's review of PR #13,
the complete Fable check and its re-check, and a professional automotive design pass. **Synthetic data only**: no plant workbook or
row-level plant data here.

| Folder / file | What |
|---|---|
| `verify/` | Clean clone of the verified commit (`verify7.sh`): build incl. Android, unit, integration RCSI ON/OFF, fresh install, upgrade path, import check, APK hash, end-to-end run (`e2e_results.json`) |
| `verify-first-run/` | The first clean-clone run (`a1d4365`): one integration test failed in both RCSI modes because its one-day bundle had no CRAM source (now correctly "Rejection data missing"); fixed in `f3179f8` |
| `screenshots/` | Desktop (1366 px), tablet (768 px) and phone (390 px) screenshots of every screen, and the end-to-end steps (`e2e-*`), from the synthetic database |
| `mutation_check.txt` | Guard checks: each of 24 rules (15 earlier, 9 new for this round) removed in a copy; a test must fail every time |
| `fable_check.md` | The complete Fable check before the branch was updated, its re-check, and what was fixed |
| `dashboard-v17/` | Shared claude.ai analysis dashboard page v17 (store version 19): page source, the v16 → v17 diff, the per-model leak cutoff check (plant figures removed) |
