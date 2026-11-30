# Analysis release, round r2: evidence

Branch `claude/analysis-release-r2`, stacked on PR #13 (`claude/analysis-release`, head `5267344`). Fixes Astra's review of PR #13,
the complete Fable check and its re-check, and a professional automotive design pass. **Synthetic data only**: no plant workbook or
row-level plant data here.

| Folder / file | What |
|---|---|
| `verify/` | Clean clone of `6a9ab5a` (`verify7.sh`): build incl. Android, unit, integration RCSI ON/OFF, fresh install, upgrade path, import check, APK hash, end-to-end run (`e2e_results.json`, 53/53); `integration_OFF_repeat.txt`: the RCSI OFF deadlock case and three passing repeat runs |
| `verify-first-run/` | The first clean-clone run (`a1d4365`): one integration test failed in both RCSI modes because its one-day bundle had no CRAM source (now correctly "Rejection data missing"); fixed in `f3179f8` |
| `design_check/` | Overflow check at 360, 390, 768, 1024 and 1366 px after the clean-clone run, and the fixes it led to |
| `screenshots/` | Desktop (1366 px), tablet (768 px) and phone (390 px) screenshots of every screen, and the end-to-end steps (`e2e-*`), from the synthetic database |
| `mutation_check.txt`, `mutation_check.py` | Guard checks: each of 24 rules (15 earlier, 9 new for this round) removed in a copy; a test must fail every time (24 / 24 guarded; control 265 / 265) |
| `fable_check.md` | The complete Fable check before the branch was updated, its re-check, and what was fixed |
| `dashboard-v17/` | Shared claude.ai analysis dashboard page v17 (store version 19): page source, the v16 → v17 diff, the per-model leak cutoff check (plant figures removed) |
