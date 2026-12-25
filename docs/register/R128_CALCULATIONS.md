# R128 calculation reconciliation

Synthetic figures only. R128 changes no formula and no control figure. The plant has given its stage-wise rejection calculation. The register states it once, in `PlantRates.cs`, and every output reads it from there. The worked example of the earlier rounds still holds: 200 gross, 10 rejected, 4 of them setting, give 196 actual, 6 MR and 3.06%.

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

All of them read `PlantRates.cs`. One permanent test books one set of entries and compares the calculation, the plant summary, the management report, the adjustments, the groups, the workbook, the dashboard card and both DPR layouts.

| Output | What R128 changes |
|---|---|
| Morning and period figures | A reader who sees a part of the plant gets that part by name, without the plant verdict |
| Management report | Lists are fetched when they are opened. Names instead of numbers, plant time everywhere |
| Daily report | Compared with the day before, not with the month before |
| Cavity report | "Conflicting counts" here too when the report says so elsewhere |
| Period, cavities | A missing casting count is a blank, not 0 |
| Dashboard, analysis | The titles say on which days a rate is based |
| DPR read and compared | Percentages, headings, formulas and saved results are checked, see below |
| DPR written | No figure changes. Both layouts were calculated again by LibreOffice, cell by cell |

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

A workbook is recognised by its first day row and its headings, never by its file name. One that fits neither layout is refused, with the sheet and cell. The plant's sample arrived during this round. The layout was compared with it cell by cell and corrected; the sample stays outside the repository. The reader takes the plant's short headings too: "Prod." is casting or machining production by the title above it, and is refused without one.

The stage sheets of this layout:

| Sheet | Columns | Notes |
|---|---|---|
| GDC Stage, Post Operation | D production, E warm-up (GDC only), F to AF 27 casting defects, AG Rej. Qty, AH rate | Two crack columns are new in L and M. Everything after them stands two columns further right than on the earlier sheet, so a defect is found by its name, never by its column. Warm-up must stand in E under its own heading |
| Machine shop MR | D production with the setting wheels, J setting, Y Rej. Qty without setting, Z rate | The rate is Y ÷ (D − J). D shows what was counted, also when it is below the setting wheels; an older count without setting is shown with its setting wheels added, so that D − J is right; that day has no rate and a note names it. A workbook whose D is already without setting is refused, because J would be taken off twice |
| Machine shop CRAM, PT, FI | D production without setting, E to AL 34 defects, AM Rej. Qty, AN rate | A count in D is never a second production count |
| CRAM+PT+FI | The three sheets together, by model and day | A check. When a workbook is read, its rejects are never added again |
| Warm-Up shot details, CRAM by day | Warm-up by model and day; the three later stages by day | The second one is not in the sample |

Differences from the sample that are intended:

| In the sample | In the register's export |
|---|---|
| The rates on the machining, CRAM, PT, FI and combined sheets use production with the setting wheels | Always production without setting |
| A help column beside the CRAM sheets adds the subtotal again | Left out. Each wheel once |
| The month's setting total ends two rows before the other totals | All totals cover the same rows |
| Division-by-zero and reference errors | A blank |
| Zero where production is not known | A blank |
| The month totals of GDC Stage and Post Operation leave out the two new crack columns, so they are too low | Every column is in the total. Found when the sample was read with the register |
| Short headings under two titles | The full name of each figure |
| A row "Average till date" with sums | A row "Total" |
| The months before, targets, heat treatment, dispatch, customer returns, trials, transfer and return | Not recorded in the register, so not in the export |
| A month summary by model, rankings and charts below and beside the stage sheets | Not in the export. The management report has these figures |
| Two casting defects the register's list does not have | Their columns are there and stay empty until the list is confirmed (decision 24) |

When the register reads a sheet made like the sample, it reads the table only. It says where the months before, the rankings and the charts begin. It checks these against the days, and names the cell that does not agree or cannot be read:

* the totals above the days and the month summary by model of each stage sheet, with a model that the summary leaves out;
* the combined sheet, by model, day and defect;
* the production that the plant repeats on the later sheets;
* each figure of "Rej. Trends", and its total row with the rates.

A model on two rows of one day is added, its counts and its setting wheels first. Where a day's production is blank in our own export, the reader notes what the stage sheet has. The sheets "Warm-Up shot details" and "CRAM by day" of our own export repeat other sheets and are not read back.

The cavity sheet uses the plant's column order too, also where the register's own list is shorter or in another order. A recorded name without a column is counted under "Other defects", and the report's table shows its own name. "RUN OUT" and "RUN OUT (FLATNESS NG)" are not treated as one defect.

## What the reader of a DPR checks since R128

| Checked | Refused or named |
|---|---|
| Percentage | A value a hundred times too large or too small beside its quantities, or a value and a cell format that do not fit each other. Nothing is rescaled |
| Text | A percentage or a count typed as text |
| Heading | Production "without", "excluding", "net of", "less" or "after" setting where the gross count is needed |
| Formula | A broken reference, an Excel error, or a saved result that the formula no longer gives |
| Unknown function | Named as not verified. The figures can agree, but there is no all-clear |
| Size | More than 750,000 filled cells, and counts above the limit of the register |

## Two ways to the same figure

`r127_reconcile.py` reads the bookings of one synthetic month as plain rows, applies the plant's rules in its own code and compares every output: the server's answer, the workbook recalculated by LibreOffice, the printed pages, the approval adjustments, the cavity sheet, and both DPR layouts. The month has an idle day, missing counts, a zero count with rejects, late approvals and pending entries. It never reads a register calculation. Fewer than 600 comparisons is a failure.
