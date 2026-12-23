# R125 calculation reconciliation

Synthetic figures only. No formula changed in R125, and [R124_CALCULATIONS.md](R124_CALCULATIONS.md) still holds: 200 gross, 10 rejected, 4 of them setting, give 196 actual, 6 MR, 190 accepted and 3.06%.

## Two rates of the same stage

| | Management report | Analysis |
|---|---|---|
| Rejects | Every approved reject of the period | Rejects of the days that have a count for that model |
| Production | All production of the period | Production of those days |
| Warm-up and CRAM found at machining | As their own columns | As their own defects, outside the stage's rate |

**The reviewer's example.** 200 wheels cast on day 1, one reject on day 1, one on day 2, no count on day 2.

| | Working | Expected | Shown |
|---|---|---|---|
| Management | 2 ÷ 200 | 1.00% | 1.00% |
| Analysis | 1 ÷ 200 | 0.50% | 0.50% |
| Rejects left out | 2 − 1 | 1, on day 2 | 1, on day 2, with its booking number |

"Rate comparison" says "Different days" for such a row and "Matched" when both use the same days. 200 drawn months compare the table with what the analysis itself calculates. Test: `M3_the_comparison_always_equals_what_the_analysis_itself_calculates`.

## Cavity base

The later stages are rated by cavity on the casting of the same model and cavity in the selection. Only the warning is new.

| Case | Rate | State | Summary on R124 | Summary now |
|---|---|---|---|---|
| Cavity 1 cast 200, one reject of cavity 2 | blank | Missing production | Clear | Review required |
| Cavity cast 50, 51 rejects found at PT | 102.00% | Check deductions | Clear | Review required |
| Every cavity cast, rejects below the count | shown | Period comparison | Clear | Clear |

300 drawn months check that the summary never says "Clear" while any table shows a gap. Test: `M2_the_summary_agrees_with_every_table_for_any_mix_of_entries`.

## Post Operations

200 cast, 3 defects found at GDC, 2 at Post Operations.

| Where | GDC | Post Operations | Total |
|---|---|---|---|
| Management report | 3 of 200, 1.50% | 2 of 200, 1.00% | – |
| Analysis | 3 of 200, 1.50% | 2 of 200, 1.00% | 5 |
| DPR, GDC Stage sheet | 5, with a note "2 of the 5" | no sheet of its own | 5 |
