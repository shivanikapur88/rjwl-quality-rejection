# Shared analysis dashboard (claude.ai), page version 12

`analysis-dashboard-page-v12.html` is the page as published (version 12): code and wording only (a few plant figures appear in its notes). The plant data itself is CSV files in the dashboard's store and is not copied here.

## Changes since version 11 (Astra fourteenth recheck)

| Finding | Change |
|---|---|
| **High.** Preview, file name and published data could disagree: a retry after a rolled-back failure published workbook A's files under B's name, and overlapping reads left B's name on A's data. | Each workbook selection owns its parsed result, uploaded files and retry/rollback state. A new selection discards the old state. A read that finishes after a newer selection is ignored. Files are uploaded for the selection being published and checked against the size the store reports, and success is verified by reading back all five sources. |
| **Owner instruction (30 Nov).** Allow the final November sheet through with differences shown. | A workbook whose checks differ shows every difference, and Replace stays disabled until the editor ticks "I have reviewed the N differences; publish this workbook with them". The published descriptions record "Published with N differing checks, reviewed by the editor". Cell and layout problems (below) still refuse the workbook. **Astra recommended keeping the hard block; the owner chose this.** |
| Rows out of order stopped the reader early (a rework operation was lost). | Rows are placed by their coordinates, in any order. |
| A rework month total without a saved value dropped its column. | A total that cannot be read, in a column that can count, refuses the workbook and names the cell. |
| A merge across counted columns credited one defect with another's parts. | Merges over counted columns inside the day blocks refuse the workbook and name the range. Merges outside the counted area (the real workbook has 132) are allowed. |
| A heading inserted mid-month went unnoticed. | A row with no model that carries content in counted columns refuses the workbook. Each block row's own date in column A must also be its block's date. |
| A second block of November dates (row 110) was ignored. | The whole Rej. Trends sheet is scanned; a repeated date refuses the workbook. The sheet's historical table (other years) is not affected. |
| Offsetting errors between days passed the monthly checks. | Four new day-by-day checks: GDC production, CR, MR rejects and CRAM, each compared per production date. |

## Upload acceptance run (`upload_acceptance.js`, result in `upload_acceptance_result.json`)

All earlier cases A–P still behave as before (see the thirteenth-recheck README). New cases:

| Case | Result |
|---|---|
| Q. A's third write commits and loses its reply (rolled back); then B is chosen and replaced | done. All five sources are new, the descriptions name B's file, and the published rework CSV contains B's own "Cessing" operation. |
| R. A's read is slowed and finishes after B's | B kept (name and contents) |
| S. A later row placed before the rework total row | checked; the one "Cessing" operation is kept |
| T. Rework total formula without a saved value | refused: `Detailed Rework Data!AQ37` |
| U. Merge `K24:L24` in GDC Stage | refused: `GDC Stage!K24:L24: merged cells over counted columns` |
| V. "Crack" in a counted column of a row with no model | refused: `GDC Stage!K7: content in a row with no model` |
| W. Second November block at row 250 | refused: a date appears twice |
| X. A defect quantity swapped between 1 and 2 Nov | differs: "Day by day: CR: 2 days differ (first 1 Nov)" |
| Y. A workbook with differing checks | Replace disabled until ticked; then done, with the description recording the differences |

`uptest.js`: the November workbook still rebuilds all five published tables with 0 differences, and all ten checks (including the day-by-day ones) agree.

## Not verified

* The final 1–30 November workbook (not received yet).
* A real screen reader.
* The live store losing a reply (simulated in the harness only).
