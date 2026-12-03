# Dashboard page v26 (store version 28): Astra's review of v25, then a complete Fable check

Astra reviewed PR #20 at `d70aa15`. Astra approved v25 for a supervised November WIP review and held approval for routine imports, with seven findings. v26 fixes all seven. A complete, independent Fable check then reviewed v26. It confirmed Astra's seven fixes on her own cases and recomputed about 1,300 page figures (no mismatch). It also found new defects, fixed here as well. Every reproduction is a test on synthetic workbooks or tables; no plant data is in this folder.

## Astra's findings (review of v25)

| Astra | Fix | Test |
|---|---|---|
| **High.** A machining date block disappears silently (an Excel date heading gave 124 of 144 rows; "31.09.2026" accepted; a second populated sheet ignored) | Every block is found by its **M/C** heading in row 2. Each block needs a real calendar date: an Excel date cell or text dd.mm.yyyy. A populated column outside a dated four-stage block, or a second populated sheet, refuses the import. | importer `xldate` (accepted, 144 rows, the same table as the text-date workbook), `baddate`, `secondsheet`, `losthead` (refused) |
| **Medium.** "Before Shot Blasting – on hold only" passed a prefix match | The whole normalized heading must equal an accepted spelling. | `onhold` (refused at C3) |
| **Medium.** Incomplete arithmetic passed: a deleted SUB TOTAL, a blank machining total read as 0, a row total below its one known part | Every HT sheet needs a SUB TOTAL, and every sheet the same number of them. A blank total cell refuses. A stated row total must equal its known parts when a stage cell is blank. | `nosub`, `blanktotal`, `rowtotal` (refused) |
| **Medium.** The CSV and the check report could come from different imports | Each import is built in `runs/.partial-<id>/` (table, then report with the table's SHA-256). It is renamed to `runs/<id>/` and only then `CURRENT` is replaced in one step. `tools/read_wip_current.py` follows `CURRENT` and checks the hash. | `failsecond` (failure after the table: `CURRENT` still names the earlier import; table and report agree) |
| **Medium.** The builder removed meaningful text, and a size refusal overwrote the output | `tools/build_page.js` (acorn 8.14.0) removes only whole-line `//` comments that the JavaScript parser reports. It compares each script's syntax tree and checks the size before writing (temporary file, then rename). | build B1 (Astra's backtick + template case), B2 (size refusal keeps the previous output), B3 (the v25 rule is refused by the syntax-tree check), B4 |
| **Low.** A model absent from a dated sheet showed "Not counted" | The model table says **"Model not listed"**, the summary **"Side not counted"**; "Cell blank" stays for a listed model left blank. | K10, K1 |
| **Low.** The stage selector overflowed at 360 px (page 371 px) | The select shrinks to its container; the phone test runs at 360 and 390 px. | K8 (360: page 360 px, picker ends at 331) |

## Fable check (complete: design at five widths, every figure recomputed, Astra's fixes re-verified, attacks on both tools)

| Fable | Fix | Test |
|---|---|---|
| **High H1.** The Data & KPIs tab scrolled sideways at tablet widths (768 px: 978 px wide) | The table scroller is positioned, so screen-reader labels in the WIP headers stay inside it. | K8 at 768 and 1024 px; D1 (all tabs, five widths, light and dark) |
| **High H2.** HT rows whose total holds wheels in neither stage were accepted | A stated row total must equal its known parts when a stage cell is blank. Every TOTAL, SUB TOTAL and grand-total row must also read total = before + OK. | `onlytotal`, `bigtotal`, `totalrow` (refused) |
| **M1.** A model listed twice was accepted and merged on the card | Refused in either workbook. The card also says "Counted twice" instead of adding. | `htdupmodel`, `mcdupmodel`; K11 |
| **M2.** Valid workbooks refused (a new customer block; an empty extra sheet) | Sheets are compared by their number of SUB TOTAL rows only. Empty sheets are skipped and named in the report. | `newgroup` (146 rows), `emptysheet` (accepted) |
| **M3.** Rows dropped without a message | Refused: quantities in a row with no model, a filled cell right of TOTAL, a figure more than one row below G.total, a figure below the machining totals. The plant's one row of figures directly below G.total is listed in the report (`unread_cells`). | `blankname`, `extracol`, `afterG`, `secondtable`, `footer` (now refused) |
| **M4.** Readers of the output folder | `CURRENT` is mode 0644. `LAST_ATTEMPT.json` records every attempt (started, accepted, refused). A failed import leaves only a `.partial-` folder, which the next import clears. The reader warns when a later attempt did not become current. An import older than the current one is refused unless `--allow-older` is given. | `failsecond`, `older` |
| **M5.** The builder could lose markup (a CSS banner, nested HTML comment text, `<pre>`, `<textarea>`, attributes) or skip `<SCRIPT>` / `data-src` scripts | Only script comments are removed; HTML and CSS are copied as they are. Scripts are matched case-insensitively (`src`, not `data-src`). JSON scripts are copied unchanged and module scripts are parsed as modules. Invalid UTF-8 is refused. | B5–B8, B1 |
| **M6.** `--margin` could switch off the size check | `--margin` (or `--margin=N`) must be a whole number ≥ 0. | B7 |
| **M7.** Phone KPI footers clamped; the status pill touched the date | KPI tile footers are no longer clamped. | D4 |
| **M8.** Text under 12 px; low contrast | Calendar, leak grid and WIP header times are now 12 px. The lightest red bars and the "Above" pill are darker, and the leak "?" and "…" marks are at full text contrast. | D2 (no visible text under 12 px on any tab, 390 and 1366 px) |
| **M9.** Touch targets under 44 px | Selects, chips, calendar buttons, leak grid cells and the "Dated differences" link are at least 44 px on touch screens. | D3 (every visible control ≥ 44 px on a touch phone, every tab) |
| **Low** | "Top N of M" is no longer hard-coded. The leak die tooltip share is fixed. "CR without warm-up and setting" (the figure excludes both). "all rework categories". "All models blank". Count columns sorted by clock time. The stage picker is hidden without a table. Dates bounded ("111.09.2026" and years after next year refused). | K12, K13; `longdate`, `year2062` |

Not changed, with reasons:
- **Numberless phone calendar.** The colour key and day details carry the values.
- **Long Data tab on phones.** This is a layout choice for a later round.
- **Model order.** Models follow the table, which is sorted by customer and model.
- **Polish items** (axis tick overlap, heat-table header alignment, mixed target formats).
- **Leak machine bars** that do not add up to the model's failures. Only failures with a recorded machine are drawn, as the chart title says.
- **Builder limits.** A function's `toString()` changes when a comment inside it is removed; the page never calls it. A byte-order mark is dropped.

Contrast was measured with the preview's stand-in tokens; the live runtime's tokens decide the final values.

## Checks (synthetic)

| Suite | Result |
|---|---|
| Card K1–K13 (`harness/v26wip.js`, built page; K8 at 360, 390, 768, 1024 px) | all pass; the v25 page fails K1, K8 (371 px at 360) and K10 |
| Design D1–D4 (`harness/v26design.js`: five widths × light/dark × every tab; text size; touch size; KPI footers) | all pass (the pre-Fable build fails all four) |
| Importer, 35 cases (`tools/run_importer_cases.py`) | all pass: 5 valid workbooks accepted, 29 refused with the earlier import kept current, and `failsecond`. On the same workbooks the v25 importer accepts 17 of the defect workbooks, reads 124 of 144 rows from `xldate` and refuses the valid `emptysheet` (`older` is not comparable: it needs a current import) |
| Builder B1–B8 (`tools/test_build_page.js`) | all pass; the v25 builder loses both of Astra's lines |
| Mutation check (`tools/mutation_check_v26.py`) | **54 / 54 mutants detected** (12 card, 4 design, 30 importer, 8 builder); unmutated suites pass first, and the checker stops if they do not. The first run showed the touch check missed clickable grid cells (mutant D-d); D3 now measures them, and the design mutants were rerun (`results/mutation_result.json`). The `ht`, `subtotal` and `subsum` workbooks keep the tampered row's own before + OK = total, so only the check against the detail can catch them. |
| v23 suites on the built page (quick, labels × 4 fonts, leak, reader, Replace R0–R12b) | all pass; Replace output identical to v25's |
| Live page | store version 28, read back equal to `analysis-dashboard-page-v26.html` (SHA-256 `1a3b1f3b…0a3c`); the version 27 read first was the v25 build |
| Local only | The plant's files pass the v26 importer (264 checks agree; 8 unread cells below G.total listed) and give the same table as v24 and v25. The card renders it without errors or sideways scroll at 360 and 1366 px. |

Build: `npm install acorn@8.14.0`, then `NODE_PATH=<node_modules> node tools/build_page.js analysis-dashboard-page-v26.source.html analysis-dashboard-page-v26.html`. Published size: 239,175 of 262,144 bytes (22,969 headroom), rebuilt byte for byte (`results/build_size.txt`).

## Still open

The plant's answers to the two WIP questions. The November register publication through Replace. The leak-test reply.

Screenshots (`screenshots/`, synthetic): the card at 360, 390, 768 and 1366 px, light and dark, for the good, partial and "model not listed" tables; the Data & KPIs tab at 768 px; the KPI tiles at 390 px.
