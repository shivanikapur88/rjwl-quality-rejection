# Dashboard page v28 (store version 30): Astra's review of v27, and a page-wide colour-contrast audit

Astra reviewed PR #22 at `1cf5b9a`. She independently recomputed the three rates for every November die (64 rows across 13 models; all matched at 360 and 1366 px). She approved v27 for a supervised November review and held routine imports and official die rankings, with five High findings, two Medium and one Low. The owner also asked for the colour contrast to be checked. Every reproduction is a test on synthetic data; no plant data is in this folder.

## Astra's findings

| Astra | Fix | Test |
|---|---|---|
| **High 1.** "All dies" dropped rejects on dies without production | Every count column now sums **every recorded reject**. Each rate is the weighted rate over the dies eligible for it, written as "x.xx% · rejects/cast". A line under the table names the rejects left out of the rates. "Production 0" is kept distinct from "No production recorded". | G3 (a model whose dies all lack production: rejects shown, no rate, the left-out rejects named) |
| **High 2.** The chart could turn a blank casting stage into a Total %, and kept the previous model's accessible label | **One eligibility rule** (`dieElig`) for every rate, bar and average: production > 0 and the stage reported; Total % needs both stages. An empty chart resets its accessible label. | G4 (100 cast, casting blank, CRAM 3: no Total %, no bar, not in the average; the empty chart's label has no %) |
| **High 3.** `--casting-from-columns` could hide a lost defect column | The complete casting and CRAM heading lists must equal a **reviewed, versioned layout file** (`--layout`). This is checked before the override. `--write-layout` writes a sheet's layout for review and imports nothing. | importer `lostcol` and `renamedcol`: refused with and without the flag |
| **High 4.** "Top defects" could come from another month or import | Both tables carry one **import_id** (and the month). The card withholds the defect list ("Withheld") and names both ids when they differ. A totals table holding two imports or months is not shown. | G10; importer: both tables share one id |
| **High 5.** "Above" badges unreadable on the blue KPI tiles (1.01–1.42:1) | The hero's own colours take precedence over the general badge rule, and the hero warning pink is lighter (`#ffe4e6`). The words Above, Within and Incomplete stay. Now ≥ 4.5:1 on the lightest part of the gradient, in both themes. | contrast audit (below); mutants K-a, K-b |
| **Medium 6.** Wrong % and totals without detail passed | Each die's Overall Rejection % must equal Overall Rejection ÷ Production, and the Total row's likewise. A % without production refuses. Non-zero control totals on a die without defect cells refuse; such a die no longer vanishes as "no entries". | `pctbad`, `pcttotal`, `emptyctrl` |
| **Medium 7.** A second import could delete a running import's working folder | Imports into one output folder are serialized (`out/.import.lock`, holding the process id). A live lock refuses and removes nothing; a lock left by a process that has ended is cleared. Applied to the WIP importer too. | `lock` cases in both importers |
| **Low 8.** The builder could treat text in a `<textarea>` as a script | `tools/build_page.js` finds script elements with an HTML parser (parse5 7.1.2), so text shown in `<textarea>`, `<title>` or an HTML comment is never treated as code. The acorn checks are unchanged. | B10 |

**Astra's presentation advice, done:**
- The sheet's casting Total is a visible column, with ◆ where it differs from warm-up + defect columns. It is no longer tooltip-only.
- Every % shows its rejects and wheels cast.
- The model reference is the weighted rate of the dies drawn.
- The CRAM column reads **"CRAM per wheel cast %"**. The note says the register's CRAM % is per machined wheel, that Total % has no MR part and is not comparable with the overall target, and that the card is for investigation, not a ranking.

**Correction to the v27 handover (Astra).** On the November sheet, 58 of the 64 dies with entries differ when warm-up is included. Six match with warm-up included: four of them have a typed total and zero warm-up, and two have a formula total. Fourteen match with warm-up excluded. These matches do not establish a rule for the Total.

## Colour-contrast audit (the owner's request; Astra High 5)

`harness/v28contrast.js` measures every visible text element on every tab against the background actually behind it:
- light and dark themes (dark uses a stand-in token set covering every colour token the page reads);
- 360, 390, 768 and 1366 px;
- alpha layers composited down to the page;
- gradients measured at their worst stop;
- SVG text measured against the chart's background.

Required: 4.5:1 for normal text, 3:1 for large text; chart marks 3:1.

| Build | Text measured | Below the minimum |
|---|---|---|
| v27 (as published) | 5,834 (390 and 1,366 px) | **the hero "Above" badges: 1.04:1 light, 3.18:1 dark** |
| v28 | 11,282 (four widths) | **none**; chart marks: none |

(The first v27 run also flagged chart text in dark mode. That came from a gap in the dark stand-in tokens, not from the page, and the audit now sets every token. The live dashboard's own dark tokens decide the final values.)

## Checks (synthetic)

| Suite | Result |
|---|---|
| Die importer, 22 cases (`tools/run_die_cases.py`) | all pass |
| WIP importer, 36 cases (`tools/run_importer_cases.py`) | all pass (adds `lock`) |
| Die card G1–G10 (`harness/v28die.js`) | all pass |
| Contrast audit (`harness/v28contrast.js`) | no failures |
| Builder B1–B10 | all pass |
| Mutation check (`tools/mutation_check_v28.py`) | **50 / 50 mutants detected** (15 card, 2 contrast, 23 die importer, 1 WIP importer, 9 builder); unmutated suites pass first (`results/mutation_result.json`) |
| WIP card K1–K13, design D1–D4, v23 suites | all pass; Replace output identical to v25's |
| Live | page: store version 30, read back equal to `analysis-dashboard-page-v28.html` (version 29 read first: the v27 build); `die_rejects` and `die_defects` republished (version 2) from a v28 import carrying one import_id |
| Local only | The plant's sheet against its reviewed layout: refused without the override; with it, 64 dies, 249 checks agree (62 of them percentages). The card renders the plant tables at 360 and 1366 px without errors or sideways scroll, and the contrast audit on them finds no failures (9,376 measured). The WIP files still give the same table (264 checks). |

## Still open

- The plant's recheck of the casting Total.
- A minimum volume for any die ranking, if RJWL wants one.
- The WIP answers; the November Replace; the leak-test reply.

Build: `npm install acorn@8.14.0 parse5@7.1.2`, then `node tools/build_page.js analysis-dashboard-page-v28.source.html analysis-dashboard-page-v28.html`. Stored page 245,623 of 262,144 bytes (16,521 headroom, above the 16,384 margin; `results/build_size.txt`). Further additions will need room made first.

Screenshots (`screenshots/`, synthetic): the KPI tiles (badges) and the die card at 390 and 1366 px, light and dark, including the model with a die without production.
