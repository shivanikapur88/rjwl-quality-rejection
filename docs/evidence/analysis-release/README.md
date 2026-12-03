# Analysis release (pilot): evidence

Branch `claude/analysis-release`. Base: PR #12 at `d125b98` (the last version Astra reviewed) plus `16dac59`, the round-18 fixes
for Astra's seventeenth recheck (FINDINGS_CLOSURE). **Synthetic data only**: no plant workbook or row-level plant data here.

| Folder / file | What |
|---|---|
| `verify/` | Clean clone of `d074cbf` (`verify6.sh`): build incl. Android, unit, integration RCSI ON/OFF, fresh install, upgrade path, import check, APK hash, end-to-end run (`e2e_results.json`, 50/50) |
| `screenshots/` | Desktop (1366 px) and phone (390 px) screenshots of every screen, and the end-to-end steps (`e2e-*`), from the synthetic database |
| `mutation_check.txt` | Guard checks: each of 15 rules removed in a copy; a test fails every time (control 251/251) |
| `fable_check.md` | The complete Fable check and its re-check, and what was fixed |
| `round18-base/` | Simulator seeds 1–2,550 on the round-18 mobile code (all pass), per-seed stats |
| `dashboard-v16/` | Shared claude.ai analysis dashboard, page version 16 (published at completion, store version 18): page source, leak-tracker parser, acceptance scripts and results (A–Y, Z–AD, AE–AL, new AM–AP), November rebuild (0 differences). The parse check keeps its result and warnings; plant totals are removed from this copy |

Fixture: `tools/analysis/make_synthetic_bundle.py` writes `synthetic-bundle.json` and `expected.json` (the expected values are the
generator's own arithmetic). Runner: `tools/analysis/e2e/run.sh`.
