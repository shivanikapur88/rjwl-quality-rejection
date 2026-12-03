# Dashboard page v36: Astra's review of v35

Astra reviewed PR #29 at `c94df3d` and PR #30 at `94032c3`. Her verdict:
- **Use** v35 for supervised November die reviews.
- **Use** it in the morning meeting with a register cross-check on missing production and model CRAM.
- **Hold** routine use of the shared Upload sheets workflow.

All five of her v33 reproductions passed on v35. She found five High, three Medium and four Low or design points. All are addressed here, each with a test on synthetic data that fails on the v35 build and passes on v36 (`results/new_tests_on_v35_build_*.json`). As the owner asked on 3 Dec, this round ran the basic test suite only, with no mutation run. No plant data is in this folder.

## High

| Astra | Fix | Test |
|---|---|---|
| **1. Reopening during a read or Replace restored the preview without checking the new visit**, and an earlier mount's late answer enabled the new mount's Replace. | **Every opening is a visit with its own identity and permission check**, also while a workbook is read or Replace runs. The work may finish on its own, but nothing of it is shown, and Replace stays disabled, until **this** visit is confirmed. A visit that cannot be confirmed discards the workbook; if Replace is already running, it only says so, and the job finishes. An earlier mount's state object no longer touches the dialog of a newer mount. | U12: (a) closed with Escape and reopened while reading, (b) reopened during Replace authorization, (c) re-mounted with a check pending |
| **2. A permission-service error after a partial publication left the workbook visible.** | An authorization failure **always clears the workbook and the confirmations**, earlier writes or not. A separate notice says: "An earlier attempt left this publication partial (N of M tables written). A verified editor must check it under Data & KPIs (Publication read-back) and choose the workbook again to complete it." | U13 |
| **3. A green "Within" for an undefined rate.** `isFinite(null)` is true, so a null rate passed the target test. | A null rate is never judged: "No production · target not assessed". The figure shows "—". | O21 (both productions 0 every day, 10 CRAM rejects) |
| **4. A missing casting count could still disappear from the headline.** | A blank casting count is named whenever the day shows any activity or is unresolved, and a blank reject count is said, not read as 0: "Casting production is missing for 2 Sep; its reject counts are blank too." | O22 (Astra's two-day and one-day cases) |
| **5. The model chart's month reference could contradict the model table** (2.00% against 10.00%). | The reference **is the table's own period figure**, labelled "(as in the table)". CRAM booked on days without machining is named under the chart. | O23 |

## Medium

| Astra | Fix | Test |
|---|---|---|
| **6. The tooltip turned blank CR into 0.** | "CR blank · MR 1 · CRAM 2; partial count". | O24; O7 updated |
| **7. The rework trend bridged a missing date, and its end labels could overlap.** | Every calendar date is passed, so a date with no register row breaks the lines. End labels are spaced by the rendered line height. | O25 (gap; no overlap at 390 and 1366 px) |
| **8. Red still marked plain counts** (leak-lag histogram, leak die and machine bars, sample study charts, the leak rate line, the model share bars, the leak die × date heat). | Neutral grey for counts, CRAM blue for shares and count heat; the sample die chart marks a rate over 1.5× its average with "▲" in text. | O26: on every tab, no chart mark or count cell is red unless it is the loss band or a dot on a chart with a target line |

## Low and design

| Astra | Fix | Test |
|---|---|---|
| **The heat map's scale included hidden cells.** | The scale comes from the cells shown, and the caption prints it ("Shading from 100 to 101 parts"). Its strength follows the relative range, so counts within a few percent stay nearly the same shade. | O27 (8 × 8 at 100/101 and a hidden ninth model at 700) |
| **No warm-up target bar.** | The warm-up tile has a bar: the last casting day's shots against the 60-shot reference. | O16 extended |
| **Stage blues as a secondary cue.** | Each row of "CRAM defects by the stage that found them" gives its parts beside the total, in the legend's order ("609 = 216 + 201 + 192"), so no segment has to be read by its shade or by pointer. | O28 |
| **Keep the half-median annotation; show the median.** | The worst day's label is unchanged ("only N cast"). The tooltip now says "a low-volume day: under half the median casting day of N cast". | O29 |
| **M8: tick the confirmation and reach an enabled Replace by keyboard.** | The redraw after ticking kept no focus. The dialog now restores focus to the element that had it, so after Space the confirmation keeps focus and Tab reaches an enabled Replace. | M8 extended |

**Still manual:** the populated dialog on a real iPhone and a real Android phone (only Chromium is available here).

## Publication

Page only, as store version 43, then version 44 (`publication_record.json`). The die datasets are unchanged at version 7.

**Version 44: found by the dashboard's own check of the live page.** After version 43 was opened, the dashboard reported `no_function` for `heatScale`. The heat map's printed caption ("Shading from X to Y parts") was a drawn element, but it was filled in from inside the heat map's drawing and had no drawing of its own. The dashboard runs only registered drawings, so it flagged the caption. The preview harness skipped unregistered names silently, so the suite did not see it.
- **Fix:** the caption is now a drawing of its own, computed from the same displayed cells as the shading. Only `rj-5` and `index.html` changed.
- **New test O30:** every drawn element in the page template has a registered drawing. The preview now exposes its registered names for this. O30 fails on the version-43 build (`results/o30_on_published_v43_build.json`, `['heatScale']`) and passes on version 44.

## Checks (basic suite)

| Suite | Result |
|---|---|
| Overview O1–O30, upload U1–U13 (run twice on version 43, again on version 44), die card G1–G49, load L1–L17 | pass |
| The new tests on the v35 build | O7, O16, O21–O29, U12, U13 fail |
| O30 on the version-43 build | fails on `heatScale`, as it should |
| Die importer (41), WIP importer (38), builder B1–B18, verifier (9) | pass; the build reproduces byte for byte |
| Contrast | 0 of 17,382 below the minimums |
| Phone and tablet, 10 profiles, populated dialog with keyboard tick (M8) | pass |
| One-writer, design, labels, leak, reader, Replace | pass |
| Mutation | not run (owner, 3 Dec: basic tests only) |
