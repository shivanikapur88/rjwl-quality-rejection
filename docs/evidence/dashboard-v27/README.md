# Dashboard page v27 (store version 29): the plant's die-wise rejection summary

The plant sent its November die-wise rejection summary (one sheet: production, casting defects with warm-up, CRAM defects and overall rejection for each model and die). v27 imports it with every total checked and shows it as a new card at the top of the **Machine · shift · die** tab. No plant data is in this folder; every test uses synthetic workbooks in the plant's layout.

## The plant's answers (1 Dec) and what stays open

| Question | Answer | Used as |
|---|---|---|
| Are the defects after casting all CRAM? | Yes | CRAM = every defect column after the casting block |
| Which customer is each model? | HF and ABVA models are Hero; the rest are Bajaj | `customer` in the table; shown with each model |
| Air leakage by test date or casting date? | By casting date | stated on the card |
| The casting "Total" column | **open: the plant will recheck it** | see below |

**The casting Total.** On the November sheet, the typed casting "Total" matches neither its columns with warm-up nor its columns without warm-up on most dies. It is not a formula. The importer therefore **refuses** the sheet unless it is run with `--casting-from-columns`. With that flag:
- casting rejects are taken from the defect columns, with warm-up shown separately;
- each die keeps the sheet's Total (`plant_casting_total`), and the report lists every die where it differs;
- the card marks those dies with ◆ and says that the plant has been asked.

When the plant answers, either the flag is dropped (if the sheet is corrected) or the basis is changed. Only the import and that note change.

## Importer: `tools/parse_die.py`

**Refused** (with the cell named):
- more than one populated sheet; no month;
- a missing or misplaced heading (casting block, Total, CRAM block, Total, Overall Rejection, Overall Rejection %); a repeated defect heading; Warm-Up not first;
- a quantity that is not a whole number ≥ 0; a model and die listed twice;
- a stage block that is only partly blank;
- a CRAM Total that is not its columns; an Overall Rejection that is not casting Total + CRAM Total; a Total row that is not the sum above it;
- a figure below the Total row, or a cell right of Overall Rejection %;
- the casting Total differing from its columns, without the flag.

**Recorded, not refused:**
- a die listed with no entries (the plant's dies that did not run);
- a die with rejects and no production (counts kept, rate withheld);
- a stage block wholly blank ("not reported", never 0).

Output follows the same pattern as the WIP importer: `runs/.partial-<id>/` holds both tables, then the report with both SHA-256 values. The folder is renamed, and only then is `CURRENT` replaced; `LAST_ATTEMPT.json` records every attempt.

Tables:
- `die_rejects`: one row per die, with production, warm-up, casting defects, CRAM, the reported flags and the sheet's own totals;
- `die_defects`: non-zero quantities by die, stage and defect.

## Card

- **Rates** are ÷ the die's GDC production. CR % = (warm-up + casting defects) ÷ production. CRAM % = CRAM ÷ production. Total % is the sum of the two.
- **Model picker:** models by production, each with its customer.
- **Chart:** Total % by die against the model's average (dashed).
- **Table:** production, warm-up, casting defects (◆ where the sheet Total differs, with the sheet's figure in the tooltip), CRAM, the three rates and the three largest defects. An "All dies" row covers the dies with production.
- **Missing values:** "Not recorded", "No production recorded" and "Not reported" are written in the cell.
- **No table / load error:** "No die-wise summary published." or "The die-wise summary could not be loaded."
- The card states that this is a monthly plant summary, **not reconciled to the daily register**: the names and the period differ.

## Builder

To make room (the stored page is 242,366 bytes, 19,778 bytes of headroom; rebuilt byte for byte, `results/build_size.txt`), `tools/build_page.js` now also removes `//` comments at the end of a code line and lines holding only a `/* */` comment. Both are found by the JavaScript parser, never by text search, and the syntax-tree check still compares every script. HTML and CSS are untouched. Test B9 (strings, regular expressions and template text holding `//` are kept).

## Checks (synthetic)

| Suite | Result |
|---|---|
| Die-wise importer, 16 cases (`tools/run_die_cases.py`) | all pass: the good workbook accepted (11 dies; the die without production, the die without CRAM and the listed die without entries handled as above); 13 defects refused with the earlier import kept current; `plantaa` refused without the flag and accepted with it (2 differing sheet Totals kept); `failsecond` |
| Card G1–G10 (`harness/v27die.js`) | all pass |
| Builder B1–B9 (`tools/test_build_page.js`) | all pass |
| Mutation check (`tools/mutation_check_v27.py`) | **36 / 36 mutants detected** (11 card, 17 importer, 8 builder); unmutated suites pass first. Run before a one-line CSS change (`#diewise .rj-chart` height); the card suite passes on the final build |
| v26 suites on the v27 page: WIP card K1–K13, design D1–D4 (every tab, five widths, light and dark) | all pass |
| v23 suites (quick, labels × 4 fonts, leak, reader, Replace R0–R12b) | all pass; Replace output identical to v25's |
| Live | page: store version 29, read back equal to `analysis-dashboard-page-v27.html` (version 28 read first: the v26 build); datasets `die_rejects` and `die_defects` published from the plant's sheet (local import, `--casting-from-columns`) |
| Local only | The plant's sheet is refused without the flag. With it, 64 dies with entries (16 listed dies without entries, 187 checks agree); the card renders all 13 models without errors or sideways scroll at 360 and 1366 px. |

## Still open

- The plant's recheck of the casting Total.
- The plant's answers to the two WIP questions.
- The November register publication through Replace.
- The leak-test reply.

Screenshots (`screenshots/`, synthetic): the card at 360, 390, 768 and 1366 px, light and dark; at 390 and 1366 px also the model with a die without production and the model whose CRAM was not reported.
