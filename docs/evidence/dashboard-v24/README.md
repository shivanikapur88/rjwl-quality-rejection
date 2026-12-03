# Dashboard page v24 (store version 26): stock between stages

The plant (Samarth Kapur, 1 Dec 2026) sent two WIP workbooks, described as estimates. Astra advised a WIP snapshots card. Plant figures are not in this folder: the tests use synthetic workbooks in the same two layouts.

## What the plant sent

| Workbook | Content | Counted |
|---|---|---|
| HT WIP | Stock before machining at shot blasting, by customer and model: before shot blasting, shot blasting OK, total | 11 Nov 13:30–15:00, 15 Nov 13:00–15:30, 23 Nov 09:30, 27 Nov 07:30 |
| Machining WIP | Stock after machining, before paint, by model: M/C, R/W, R/O, R/CUT | the opening of 10, 15, 23 and 27 Nov |

`tools/parse_wip.py` turns both into one table, `wip_snapshots` (date, count time, side, stage, customer group, model, quantity), and checks every total in the sheets. It stops if any total disagrees.

**Result on the plant's files, run locally:** 432 rows; all 32 totals agree with their detail rows. This covers each HT row's total, the HT grand totals for both stages and the total, the machining TOTAL row per category, and the four-column total per date. So the files are internally consistent; their physical accuracy is the plant's estimate.

How the parser reads the layout:
- A customer label covers only its merged cells, or runs down to its TOTAL row when unmerged. Rows without a label (samples, ABVA, mixed castings, Honda RR) carry no group rather than inheriting the group above. A first run did let them inherit; this was found on the local render and fixed.
- Nothing below the grand total is read.
- R/W, R/O and R/CUT are non-zero only in the MIX REWORK row, which is kept as its own row.

## The card (Data & KPIs → "Stock between stages · plant estimates")

* A summary of stage × counted date. Each column shows its count time: "HT 13:00–15:30 · M/C opening".
* A side that was not counted on a date is **blank** (not 0). A blank plant cell stays blank.
* A by-model table for a chosen stage, with MIX REWORK as its own row and customer groups as in the plant's sheet.
* Stated on the card: plant estimates, not used in any rate, a wheel can be in more than one count, R/W, R/O and R/CUT meanings asked of the plant.
* No reconciliation is drawn yet. For 15 Nov it needs the plant's answers (Astra). For 10 and 22 Nov the counts sit at the wrong times.

## Also in this version

The RICO logo moved from an embedded image (11.3 KB) to a store asset (`/_blob/ebde4e94…`). The page document had grown past the store's 256 KiB document limit: the first publish attempt of v24 was refused at 267,812 bytes. It now stores at 257,603 bytes, so only about 4.5 KB is left. **The next version will need the page split or shortened.**

## Checks (synthetic)

| Check | Result |
|---|---|
| Parser on synthetic workbooks (`tools/make_wip_workbooks.py`, with merged and unlabelled groups and a blank cell) | 144 rows, 32 checks agree; a wrong HT grand total and a wrong machining TOTAL each stop the parser (exit 1) |
| Card (`harness/v24wip.js`): K1 summary, blanks for uncounted sides, totals equal the table; K2 R/W only in MIX REWORK; K3 no rate; K4 stage picker and blank cell; K5 no table → "No stock counts published."; phone without sideways scroll | ok |
| Card mutants (`results/wip_mutation_result.json`): uncounted shown as 0, blank cell shown as 0, missing table not stated | 3 / 3 detected |
| v23 suites on the v24 page (quick, labels × 4 fonts, leak L1–L12, reader W1–W6, Replace R0–R12b) | all pass (run before the logo move, which changes only the image address; the quick check was rerun after it) |
| Live page | read back equal to `analysis-dashboard-page-v24.html` (store version 26) |
| Local only | the card renders the plant's table without errors |

## Questions for the plant (Astra's two)

1. For 15 November: the opening **Shot Blasting OK** stock, the quantity released from shot blasting, and the quantity issued to machining up to the afternoon count, by model if available. Does "Shot Blasting OK" include any wheels on hold?
2. In the machining WIP sheet: what do **M/C, R/W, R/O and R/CUT** mean, and which quantities were cleared for painting at opening? Is a model-wise split of **MIX REWORK** available, or should it stay one combined figure?
