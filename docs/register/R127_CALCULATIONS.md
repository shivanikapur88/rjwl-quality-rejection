# R127 calculation reconciliation

Synthetic figures only. The plant has given its stage-wise rejection calculation. R127 states it once, in `PlantRates.cs`, and every output reads it from there. The worked example of the earlier rounds still holds: 200 gross, 10 rejected, 4 of them setting, give 196 actual, 6 MR and 3.06%.

## The five formulas

| | Quantity | Divided by |
|---|---|---|
| A. GDC rejection | Casting defects + warm-up | Casting production |
| B. Consolidated CR | GDC rejection + Post Operations rejection | Casting production |
| C. Actual MR | Machining rejection including setting − setting | Actual machining production = gross − setting |
| D. Overall CRAM | CRAM found at machining + PT + FI | Actual machining production |
| E. Plant rejection | Consolidated CR + actual MR + overall CRAM | Casting production |

Post Operations, machining CRAM, PT and FI also keep their own rate. MR is not deducted for D. Percentages are never added or averaged: a month is the sum of its quantities.

## Worked example

| Entered | Wheels |
|---|---:|
| Casting production | 1,000 |
| Warm-up | 12 |
| Casting defects | 23 |
| Post Operations | 5 |
| Gross machining production | 810 |
| Setting | 10 |
| MR without setting | 16 |
| CRAM at machining, PT, FI | 8, 6, 4 |

| Figure | Calculation | Result |
|---|---|---:|
| GDC rejection | 35 ÷ 1,000 | 3.50% |
| Consolidated CR | 40 ÷ 1,000 | 4.00% |
| Actual MR | (26 − 10) ÷ (810 − 10) = 16 ÷ 800 | 2.00% |
| Machining CRAM, PT, FI | 8, 6 and 4 ÷ 800 | 1.00%, 0.75%, 0.50% |
| Overall CRAM | 18 ÷ 800 | 2.25% |
| Plant rejection | 74 ÷ 1,000 | 7.40% |

Adding the three percentages would give 8.25%, which is wrong: their bases differ.

## Every output

| Output | R126 | R127 |
|---|---|---|
| Morning and period figures | Own formula, same result | `PlantRates` |
| Management report, stage table | No row for CRAM found at machining | Its own rate, days and warnings |
| Management report, plant figures | Not shown | "Stage-wise calculation": all five formulas, by day, shift, model, customer, and GDC cell and machine |
| Plant Head review | Machining figures only | All official figures: reported, adjustment, revised, and the effect of each approval |
| Cavity report | Not in the management report | "Die-wise rejection" and a sheet in the plant's column layout |
| DPR export, earlier layout | Setting counted in CR | Unchanged. It stays the default |
| DPR export, stage-wise layout | None | The columns the plant supplied, live formulas, true fractions |
| Analysis of an uploaded earlier workbook | Setting is a part of CR | Unchanged, and now labelled "earlier workbook basis" |
| Analysis of a register month on the dashboard | Added setting to CR, and left out rejects on days without a count | Setting never enters CR. "Plant rejection" counts every reject, as the report. "On days with recorded production" stands beside it |
| Month total of the stage-wise DPR | New | Production by the shared rule, also when the days do not add up to it. A note names those days |
| Excel and print of the report | From the report | The same. Recalculated and compared, see below |

Two outputs differ on purpose. The **analysis rate** leaves out rejects on days without a count and shows warm-up apart. The **earlier DPR basis** counts setting in CR. Each has its own title: "Official rejection percentage", "Rejection percentage on days with recorded production", "Warm-up rejection" and "Rejections awaiting production reconciliation".

## What a figure says when a count is missing

| Situation | Rate | Shown as |
|---|---|---|
| Production, no rejection | 0.00% | Recorded |
| No count | None | Missing production |
| Count of zero | None | Zero production |
| Rejection with a count of zero | None; the wheels stay counted | Rejects at zero |
| Rejection on a day without a count, the month has others | Calculated | No count on some days |
| Setting equal to or above gross production | None | Check deductions |
| Zero and positive counts for one machine and shift | Calculated from the counts | Conflicting counts |
| Gross and net machining counts together | None | Mixed basis |
| Unknown model or cavity | None | Mapping pending |
| Cavity with more rejects than castings in the period | Calculated | Rejects above casting |

No wheel is left out because its count is missing. The summary never says "Clear" while one of these is in a table below it. Nothing is carried to another day.

## The DPR layout the plant supplied

| Column | Content | From the register |
|---|---|---|
| A | Date | Yes |
| B, C, D | Casting production, consolidated CR, CR % | Yes, C ÷ B |
| E, J, M, O | Targets | Left blank |
| F, P | Heat treatment, dispatch | Left blank |
| G, H, I | Machining production without setting, actual MR, MR % | Yes, H ÷ G |
| K, L | Consolidated CRAM, CRAM % | Yes, K ÷ G |
| N | Plant rejection % | T ÷ B |
| R, S, T | Warm-up, setting wheels, total plant rejection | Yes, T = C + H + K |

A workbook is recognised by its first day row and its headings, never by its file name. One that fits neither layout is refused, with the sheet and cell. The sample itself was not available in this round, so the layout follows the plant's written description.

Differences from the sample that are intended, as described to us:

| In the sample | In the register's export |
|---|---|
| Some supporting percentages use gross machining production | Always production without setting |
| Some totals after machining add a subtotal again | Each wheel once |
| The setting total ends before the other totals | All totals cover the same rows |
| Division-by-zero errors | A blank |
| Zero where production is not known | A blank |

## Two ways to the same figure

`r127_reconcile.py` reads the bookings of one synthetic month as plain rows, applies the plant's rules in its own code and compares every output: the server's answer, the workbook recalculated by LibreOffice, the printed pages, the approval adjustments, the cavity sheet, and both DPR layouts. The month has an idle day, missing counts, a zero count with rejects, late approvals and pending entries. It never reads a register calculation. Fewer than 600 comparisons is a failure.
