# R124 calculation reconciliation

Synthetic figures only. "Expected" was worked out by hand or by the separate calculator in `RegisterR124OracleTests.cs`, which shares no rule, rate or rounding with the register. "Shown" is what the register gives. Every row is asserted by the named test.

## The mandatory example

Gross production 200, total rejection 10, of which machine setting 4, and 5 CRAM found at machining.

| Figure | Working | Expected | Shown | Verdict |
|---|---|---|---|---|
| Gross production | as counted | 200 | 200 | Agrees |
| Setting, kept in its own column | – | 4 | 4 | Agrees |
| Actual production | 200 − 4 | 196 | 196 | Agrees |
| Machining rejection | 10 − 4 | 6 | 6 | Agrees |
| Accepted | 196 − 6 | 190 | 190 | Agrees |
| MR % | 6 ÷ 196 × 100 = 3.0612… | 3.06 | 3.06 | Agrees |
| CRAM in the MR rate | none | 0 | 0 | Agrees |

The same figures appear by month, shift, model, customer and machine, and in the machining workbook. Test: `The_mandatory_example_holds_in_every_view`.

## Every rate

Setting is deducted once, only from machining production, and only from counts entered as gross. No rate is rounded before the last step, and no rate is an average of other rates.

| Calculation | Source of the base | Numerator | Denominator | Checked example | Expected | Shown | Verdict |
|---|---|---|---|---|---|---|---|
| Casting rejection % | GDC count by cell, machine, model, cavity | Casting rejects found at GDC | Casting production | drawn cases | – | – | Agrees |
| Machining MR % | MC count by machine, model | MR without setting | Gross − setting | 6 of 196 | 3.06 | 3.06 | Agrees |
| MC by cavity | GDC count of the same model and cavity | MR without setting | Casting production, period selected | drawn cases | – | – | Agrees |
| Post Operations % | GDC count | Rejects found at PO | Casting production | 3 of 100 | 3.00 | 3.00 | Agrees |
| PT % | MC count | Rejects found at PT | Gross − setting, no MR deducted | 1 of 196 | 0.51 | 0.51 | Agrees |
| PT % | MC count | Rejects found at PT | same | 2 of 196 | 1.02 | 1.02 | Agrees |
| FI % | MC count | Rejects found at FI | same | 6 of 196 | 3.06 | 3.06 | Agrees |
| Rework % | – | Operations | Operations and wheels are reported apart | – | – | – | Agrees |
| Day, shift, month | the counts above | summed quantities | summed quantities | drawn cases | – | – | Agrees |
| DPR day | the approved bookings of that day | CR, MR, CRAM by the stage that found it | casting; machining less setting | drawn cases | – | – | Agrees |
| Published PT and FI analysis | MC count of the days recorded for the model | Rejects by defect | Gross − setting over those days | 1 of 3,000 | 0.03 | 0.03 | Agrees |

**Drawn cases.** 1,500 synthetic months and 1,200 published analyses from recorded seeds, with zero, one, very large and equal quantities, corrections and reversals. Each figure of every table is compared with the separate calculator. Tests: `Fifteen_hundred_combinations_agree_with_an_independent_calculation` and `Published_PT_and_FI_rates_agree_with_an_independent_calculation`.

## The published month: 3,100 and 3,000

One model is machined 100 a day for 31 days, 3,100 wheels in all. PT is rated on the days that have a PT record. On day 31 the PT figure is missing, so that day stays out of the PT rate: **30 recorded days × 100 = 3,000**, and one reject gives 0.03%. MR, recorded on all 31 days, is rated on 3,100. The 100 left out is a day without a PT record. It is **not** a deduction of rejects from an earlier stage, and nothing is deducted for them.

The report built from register bookings and a workbook uploaded by hand can differ for this reason. The uploaded workbook keeps rule A11 (decision 29).

## Differences that are now explained on the report

| Case | Day total | Model rows | What the DPR notes say |
|---|---|---|---|
| Model A made 10, setting 15; model B made 100 | 110 − 15 = 95 | A blank, B 100 | A's 15 setting wheels have no sufficient count of that model, so the rows do not add up to the day |
| Model A has 4 setting and no count; model B made 200 | 200 − 4 = 196 | A blank, B 200 | The same, for 4 wheels |

No figure changed. Before R124 the day and its rows disagreed without a word. Test: `A_day_that_differs_from_its_model_rows_says_so`.

## Missing, zero and incomplete production

A rate that cannot be worked out is blank, never 0%. A warning names each booking behind it, in the "Output exceptions", "Bookings behind production checks" and "Downstream source exceptions" tables.

| No. | Case | Rate | State shown | Verdict |
|---|---|---|---|---|
| 1 | Production 100, no rejection | 0.00% | Recorded | Agrees |
| 2 | Zero production, no rejection | blank | Zero production | Agrees |
| 3 | Zero production, 1 rejection | blank | Rejects at zero | Agrees |
| 4 | Production missing, 1 rejection | blank | Missing production | Agrees |
| 5 | Production missing, no rejection | no row | – (nothing entered) | Agrees; see below |
| 6 | Positive count and a confirmed idle on one machine | on the count | Conflicting counts | Agrees |
| 7 | Gross equal to setting | blank | Check deductions when a reject remains | Agrees |
| 8 | Setting above gross | blank | Check deductions | Agrees |
| 9 | Rejects above actual production | shown | Check deductions | Agrees |
| 10 | Rejection on the last day, no production | blank | Missing production | Agrees |
| 11 | Production only on the next day | the day is blank; the month counts both | Missing production | Agrees |
| 12 | Production only in the next month | blank | Missing production | Agrees |
| 13 | Another model has the production | blank for the model; the total is marked | Missing production | **Corrected in R124** for PO, PT and FI |
| 14 | Another shift has the production | blank for the shift; the total is marked | Missing production | Agrees |

Case 5: the register cannot tell a machine that did not run from one whose count was not entered, unless an idle zero is recorded. It lists shifts that are not closed and does not guess. Decisions 2, 3, 4 and 10 settle what should be expected.

Tests: `Every_state_of_a_missing_or_zero_count_is_told_apart`, `Production_of_the_next_month_never_covers_a_reject_of_this_one`, `One_model_never_hides_anothers_missing_production_downstream`.
