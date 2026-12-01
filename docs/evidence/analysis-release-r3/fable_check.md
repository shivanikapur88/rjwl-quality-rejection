# Complete Fable check of round r3, and its re-check

Both checks ran before delivery against the worktree (first `7bac043`, re-check `9915e24`) and a live API with the synthetic
dataset. Fable recomputed every figure the API returns from `synthetic-bundle.json`, ran edge cases against a scratch copy of
`Quality.Core`, and audited 12 screens at 360, 390, 768, 1024 and 1366 px in light and dark (120 runs). Nothing was published or
deployed; the one Publish click in the race test was intercepted. **Synthetic data only.**

## First check: 930 figures, 0 mismatches; 0 high, 6 medium, 10 low

Astra's ten PR #14 findings: 1, 4, 7, 8, 9, 10 fixed; 2, 3, 5, 6 fixed with neighbouring cases still open (below).

| # | Finding | Fix |
|---|---|---|
| M1 | A model ranked 0.00% when all its rejects fell on dates without a count | No rate ("all on dates without a count"), ranked with unrated rows |
| M2 | Model & Defect read the Machining Stage and Machine shop CRAM sheets as one span; Models table ignored the stage filter | Coverage per stage **and** class (as the day resolution); Models table uses the filtered stage's sheets |
| M3 | Die rates and the dies reference read 0.00 over dates without test evidence; failures without a cast count fell out of the headline silently | Share of the cohort on untested dates stated; ≥ 50% → no die rates or reference; "N failures not in the rate" on the tile |
| M4 | The die view used its own lag and test days | Model lag, window and test days in the die view; zero marks "0"; "Wheels cast (all dies)" |
| M5 | Rework per 100 changed with the cause filter and counted machining after the rework sheet ends | One denominator from all causes over the rework sheet's dates; dates printed |
| M6 | App: the register comparison stayed after the production day rolled over | Reset on rollover; test `Summary_clears_the_register_comparison_when_the_production_day_rolls_over` |
| L1–L10 | CR row hid the CR used; Open with no active day; dots by colour only; validation not as documented; test-log override; die name spacing; repeats vs minutes scope; long phone pages; 42–43 px targets; shared page fixed 3-day cutoff | Fixed (CR row explains the parts; Open disabled until a day is active; ring/square/dash dots with a "Narrow chart" key; class placement and duplicate test dates refused, doc corrected; model's own record overrides without conflict; trimmed dies; same scope; folded filters and source on phones; 44 px; measured 90% lag) |

## Re-check: 1,032 figures, 0 mismatches; all six medium fixed; no high or medium regressions

Remaining or new low items, fixed before the clean-clone run (`5973525`):

* R1 the Models table left rejects out without saying so → each cell shows "· N excl." and its own reason ("no comparable dates",
  "not in this filter", "all on dates without a count");
* R2 every phone note was marked expandable → only notes that are actually cut off are focusable and marked;
* R3 a rework range outside the sheet said "no machining count" → "no rework records in these dates"; the denominator's dates are
  in the tile note;
* R4 phone layout fixed at load → crossing 600 px redraws the screen;
* R5 stale comment in the shared page → corrected;
* R6 (by design) a rework sheet with one dated row has a one-day span: documented.

**Phone length (L8):** the folded filters and source line, one-line tile notes and clamped warnings moved the first chart up by
about 300 px at 360 px; it still starts about 900–1,000 px down (tiles and the source line come first, by design).

**Overall look (Fable):** desktop and tablet read as a professional quality dashboard (consistent tiles, restrained colour, a
labelled denominator on every rate, clean dark theme); phones are usable and tidy, still long.

**Not checked:** real handsets, browsers other than Chromium, the MAUI screens themselves.
