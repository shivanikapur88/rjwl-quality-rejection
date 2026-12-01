# Dashboard page v25 (store version 27): Astra's review of the WIP card (v24)

Astra reviewed PR #19 at `0fd2097`. Astra matched all 432 extracted rows to the plant's workbooks, and recommended a supervised November WIP review while holding sign-off on the card as a stock balance and on the parser for routine imports. Every reproduction below is now a test, using synthetic workbooks in the plant's layout.

## Findings fixed

| Astra | Fix | Test |
|---|---|---|
| **High.** A partial stage count looks complete | A stage total with blank model cells reads **"N counted · M models blank"**. Blank and zero models stay in the by-model table ("Cell blank", "0"). A stage counted as 0 for every model shows its zeros. On the November file, every HT total now reads "… counted · 1 model blank" (ACL NABS FR is blank on all four dates). | K6 (partial workbook: "0 counted · 1 model blank"; blank model row all "Cell blank"; zero day shows 0) |
| **High.** Two counts on one day are added under the first time | The importer **refuses** a second count of a side on a date (sheet named). The card never adds counts: a date with two count times reads "2 counts", and the model table gives each count its own column and time. | importer `dupe` (refused); K7 (crafted table: "2 counts", two 15 Sep columns, one at 17:00) |
| **High.** Changed headings assign stock to the wrong stage | HT headings are validated in the MODEL heading row (row 3 on the plant's sheets): before shot blasting, shot blasting OK, total. Machining headings must be exactly M/C, R/W, R/O, R/CUT for each date. A missing, swapped, duplicate or unfamiliar heading refuses the import, naming the cell. | importer `swap` (refused at C3/D3), `rename` ("Runout" refused at F2) |
| **Medium.** Both missing states vanish on phones | "Not counted" and "Cell blank" are written in the cell, so phones show them. A fixed line, "Separate stock counts at the times shown, not a balance", sits above the numbers and is not clipped. | K8 (390 px: every "Not counted" and "Cell blank" visible; the line visible; no sideways scroll) |
| **Medium.** The importer accepts incomplete checks and reads past the machining total | Every customer TOTAL: row is checked against its block, and every SUB TOTAL against the TOTAL rows since the previous one. A grand total is required, with no model rows after the last TOTAL. Machining detail ends at the first TOTAL. Its four-column total is read from the row directly below TOTAL, and a missing one refuses the import. On the November files: **104 checks, all agree** (12 sub-total, 60 block, 12 grand, 20 machining), and the output table is identical to v24's. | importer `subtotal`, `subsum`, `nogrand` (refused); `footer` (accepted, footer not read: table identical to the clean workbook) |
| **Medium.** The CSV can disagree with its checks or survive a rejected import | Quantities must be whole and non-negative (half wheels refuse the import, cell named). Output is written to temporary files and moved into place only after every check passes. A refused import writes nothing and keeps the last accepted file. | importer `half` (refused); every refused case keeps the previous file; mutant I8 |
| **Low.** A read error looks like "none published" | A failed load reads "Stock counts could not be loaded." | K9 |

The importer's per-case output is in `results/importer_cases.txt`. Mutation check (`tools/mutation_check_wip.py`, `results/wip_mutation_result.json`): **14 / 14 mutants detected** (6 on the card, 8 on the importer); the unmutated card and importer pass. Mutant I7 re-writes the sheet totals as whole-number sums, so only the whole-number rule can catch the half wheels.

## Page size: a build step (Astra)

The editable page is `analysis-dashboard-page-v25.source.html`, which keeps the review history as comments. `tools/build_page.py` produces the published page, `analysis-dashboard-page-v25.html`:
- It removes whole-line comments only. No code is rewritten or minified, and lines inside template literals are never touched.
- It measures the **serialized store document** and refuses a build with less than 16 KB of headroom.
- Result: 235,862 bytes stored (limit 262,144; **26,282 bytes headroom**).
- The build reproduces the published page byte for byte (`results/build_size.txt`).
- Every suite ran on the built page.

I did not split the page into modules or move scripts to store assets. As Astra noted, that would need a tested loading order, and the current harness reads inline scripts only. The logo stays external.

## Checks (synthetic)

| Suite | Result |
|---|---|
| Card K1–K9 (`harness/v25wip.js`, built page) | all pass |
| Importer, 12 workbook cases (`tools/make_wip_workbooks.py`) | 9 refused with the previous file kept; good, footer and partial accepted |
| v23 suites on the built page (quick, labels × 4 fonts, leak L1–L12, reader W1–W6, Replace R0–R12b) | all pass |
| Live page | read back equal to `analysis-dashboard-page-v25.html` (store version 27) |
| Local only | the card renders the plant's table without errors; the plant's files pass the new importer (104 checks) and give the same table as v24 |

## Still open

The plant's answers to the two WIP questions (15 Nov movements and holds; the meaning of M/C, R/W, R/O and R/CUT, and a model split of MIX REWORK). The November register publication through Replace. The leak-test reply.
