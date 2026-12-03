# Complete Fable check of round r2 (before the branch was updated), and its re-check

Both checks ran on the uncommitted working tree that became `07af0ee`. Fable read the code, recomputed every figure the API
returns from `synthetic-bundle.json`, ran edge cases against a scratch copy of `Quality.Core`, and audited the screens at 360, 390,
768, 1024 and 1366 px in light and dark. Nothing was published or deployed. **Synthetic data only.**

## First check: 0 arithmetic mismatches; 2 high, 7 medium, 8 low

| # | Finding | Fix |
|---|---|---|
| H1 | Dies showed a rate with no test evidence (an untested die read as a perfect die) | Die `Per100` and the die headline are null unless a cohort casting date has evidence ("No test evidence for this cohort yet: no rate"); test `A_die_without_test_evidence_has_no_rate` |
| H2 | Casting loss put a day without CR data into the CR rate (34 ÷ 1,000 instead of 34 ÷ 500) | CR rate over days with CR data only (`CrGdcInRate`, `MissingCrDays`); warm-up share null; card prints the divisor actually used and names the day |
| M1 | Die rates and model headline on different bases | "All dies (same basis)" reference bar (107 ÷ 24,920) |
| M2 | Shared dashboard plotted casting-date rates for a model with no tests | Per-model cutoff; "No leak tests recorded for this model yet" (dashboard v17) |
| M3 | Models table showed `CQ-7 50.00% (1 ÷ 2)` without a low-volume flag | `GdcLowVolume` / `LaterLowVolume`; "low volume" beside the rate; Low-volume rows tile |
| M4 | Phone and tablet charts and tables cut off | Columns fit the card at every width (‹ › / Open stepper for touch); tables become cards ≤ 900 px, wide tables (≥ 7 columns) ≤ 1100 px |
| M5 | Rework at ≥ 768 px looked broken (CSS `.narrow` clash) | Renamed `tbl-narrow`; four tiles; By model and Causes side by side |
| M6 | Contrast and legibility | Text ≥ 12 px; darker dark-mode buttons and tracks; hatched series that must be told apart |
| M7 | Tap targets under 44 px on touch | 44 px rows on coarse pointers, whole row is the target; stepper as the alternative to thin columns |
| L1–L8 | No-casting day without data, CR row on no-casting days, rework repeats per cause, RR tracker note, 0.00 display, proxy note, short tile labels | Fixed (L7 not triggered by the fixture) |

## Re-check: H1, M1–M3, M5, L2–L6 fixed; H2, M4, M6, M7, L1 partly; 4 regressions

All API figures still matched (two intended changes: CR row 0 / Matched on no-casting days; tracker reconciliation per model).
Fixed after the re-check, before commit:

* H2: the card prints the CR divisor actually used and names the excluded day.
* L1: the overall row shows "–" for the register on a day with missing rejection data (`regRate` null).
* M4: phone charts fit (`min-width: 0` columns, 1 px gap ≤ 600 px); no table overflows its card at 360, 390, 768, 1024 or 1366 px
  (checked by script); the "No independent comparison" badge is now a short badge with the full status as its title.
* M6: the `t-none` reference bar and the dark Pareto track pass 3:1; admin `code` at 12 px.
* M7: coarse-pointer rows are full width and 44 px high.
* Regressions: the reconciliation table uses ordinary stacking ≤ 900 px only (no overlapping labels at 1024); the "Rows with a
  rate" sub-line appears only when some rows have none.

End to end after these fixes: **53 / 53** on fresh synthetic databases (new `A1` machining CRAM, `A6` GDC entries, `H3` file race).

**Overall look (Fable):** on desktop it reads as a professional OEM / Tier-1 quality dashboard (consistent KPI tiles, charts above
tables, tabular numbers, provenance on every screen, coherent light and dark themes). The phone and tablet blockers it named
were the items fixed above.

**Not checked:** a physical Android or iOS device; the real November dataset in the app.
