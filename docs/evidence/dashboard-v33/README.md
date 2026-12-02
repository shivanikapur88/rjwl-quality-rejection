# Dashboard page v33: Astra's review of v32

Astra reviewed PR #27 at `bab8ffc`. Her verdict:
- **Use** v32 for a facilitated morning quality meeting and supervised November die reviews.
- **Hold** routine use of the shared Upload sheets workflow.

She found two High and two Medium findings and made two suggestions. All six are addressed here, each with a test on synthetic data. No plant data is in this folder.

## Astra's findings

| Astra | Fix | Test |
|---|---|---|
| **High. The earlier preview was visible while the editor's identity was still being answered on reopening the dialog, and a lost edit permission at Replace kept the preview.** | <ul><li>**Reopening the dialog:** while the editor's id and edit permission are re-checked, the dialog shows only "Checking editor…": no file name, figures, checks or ticked confirmation. The workbook comes back only when the same editor is confirmed and may still edit.</li><li>**Permission withdrawn before reopening:** the workbook is discarded with "Your edit permission could not be confirmed…".</li><li>**Permission withdrawn before Replace:** the workbook is discarded too, with "Only editors of this dashboard can upload sheets, so the workbook was discarded and nothing was published." Nothing is uploaded.</li></ul> | U7 (id answer held 1.5 s: masked, then restored for the same editor), U8 (permission withdrawn before Replace), U9 (permission withdrawn before reopening) |
| **High. Incomplete figures gave a false all-clear in both headlines.** A month with incomplete casting days could read as though every day had been judged. | Both subtitles now **lead with coverage** when any figure is incomplete: <ul><li>daily: "n of m casting days have a complete rate (k of them above the 5% target)", then what the incomplete day or days already show ("already has at least X% rejected") or "no complete rate yet";</li><li>booked: "N rejects on complete dates (shares) · M more recorded on an incomplete date / on K incomplete dates".</li></ul> The all-days wording is used only when every casting day is complete. | O13 (one casting day made incomplete, MR blank, with its recorded rejects alone above the target: the coverage wording and that day's lower bound in the daily headline, "rejects on complete dates" in the breakdown, and neither "every casting day" nor "in the month") |
| **Medium. The worst-day label could overlap the "Target 5%" label.** | After drawing, the two labels' boxes are compared. If they overlap, the target label moves to the right end of its line; if it still overlaps, the worst-day label moves down. | O14 (the worst day just below the target, 4.3% against 4.0% elsewhere, so both labels compete for the same place: no overlap at 360, 390, 768, 1024 and 1366 px) |
| **Medium. Rejects booked on a stopped day (no GDC, no machining) were invisible.** | Such a day gets a hollow square in the wheels-cast strip, with the tooltip "D: N rejects booked · no production · included in the month". The chart's text alternative counts these days, and the note explains the mark: "□ Rejects booked with no production (dates); included in the month." | O15 (a day with no casting or machining but 10 CRAM rejects: its square mark, the tooltip, the count in the text alternative and the date in the note) |
| **Suggestion. Print the operands of a mismatch.** | A date whose CR is kept whole now reads, for example, "register CR 60 vs GDC stage defects 50 + register warm-up 4 + register setting 2 = 56", naming each source. | O8, O10, O11 (reasons compared word for word) |
| **Suggestion. The contrast audit should measure the line and dots against the painted band.** | Marks that fall inside the loss band are now measured against the band blended over the surface, not the bare surface. Circles are included, and a hollow circle is measured by its ring. | contrast: 0 of 17,152 below the minimums |

## Also found
- The new operand reasons contain no `;`, which the caption had used to separate dates. A reason with a `;` split one date into two and showed `NaN`. Dates are now separated by U+001E, which cannot appear in a reason.

## Publication

The page only: the die tables, their digest form and datasets version 7 are unchanged. See `publication_record.json`.

## Checks

| Suite | Result |
|---|---|
| Upload U1–U9, Overview O1–O15, die card G1–G49, load L1–L17 | pass |
| Die importer (41), WIP importer (38), builder B1–B18, verifier (9) | pass; the build reproduces byte for byte |
| Contrast | 0 of 17,152 below the minimums, with the marks inside the loss band measured against the band |
| One-writer, design, labels, leak, reader, Replace | pass |
| Mutation | 198 mutants: running at this commit; the result is added in a follow-up commit (`results/mutation_result.json`) |
| Clean clone | `results/clean_clone.txt` |

Screenshots: `screenshots/` (synthetic data, a September test month) at 390 and 1366 px, light and dark. `overview_incomplete_idle_*` shows the synthetic month with one casting day made incomplete (5 Sep) and one made a stopped day with rejects booked (10 Sep): the coverage headline, the hollow squares and a named mismatch.

See `results/` and `../../TEST_EVIDENCE.md` §49.
