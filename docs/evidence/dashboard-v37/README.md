# Dashboard page v37: Astra's review of v36

Astra reviewed PR #31 at `06ffd3b` (store version 44). Her verdict:
- **Use** v36 for supervised November die reviews.
- **Use** it in the morning quality meeting with a register cross-check on missing production.
- **Hold** routine use of the shared Upload sheets workflow.

She found three High, four Medium and one Low point. All are fixed here, each with a test on synthetic data. Every new test fails on the v36 build (`results/new_tests_on_v36_build_*.json`) and passes on v37. As the owner asked on 3 Dec, this round ran the basic test suite only, with no mutation run. No plant data is in this folder.

## High

| Astra | Fix | Test |
|---|---|---|
| **1. A workbook validation error escaped the visit mask.** The mask depended on work being "busy"; a failed read stopped being busy exactly when its detailed error appeared. | The mask now covers **every outcome** of a workbook or a Replace (completed, failed, superseded, a validation error), not only running work. Only the page's own discard messages, which carry nothing of the workbook, reach an unconfirmed visit. An outcome that lands while no confirmed visit is watching is kept as *unseen* and shown only to a later confirmed visit. | U14: `totalOnly.xlsx` (a GDC stage total that is not its defects + warm-up) read while the reopened visit is held: only "Checking editor…", no sheet, cell or quantity, Replace and the picker disabled; confirmed → the error; refused → only the discard message |
| **2. A verified Replace could be reported as "Nothing was changed".** | A Replace that is running or has ended keeps its real outcome. A visit that cannot be confirmed is told: "the outcome of this Replace is not shown here. A verified editor can check the publication outcome in Data & KPIs (Publication read-back)." A later confirmed visit sees the real outcome. A discard after an attempt that wrote tables never says "Nothing was changed" and always carries the partial-publication notice. | U15: Replace paused at its first table write, the dialog reopened, the publication finished (six tables, record complete), then the new visit's permission check fails |
| **3. A blank casting count could still give an all-clear.** Zero machining was taken as zero casting. | **Any** blank among a register row's five inputs leaves the day unresolved; explicit zeros elsewhere never establish that casting was zero. The headline names the blank count ("…missing for 2 Sep; no other rejects were recorded and the CR count is blank."). The calendar marks a blank count on a register row as unknown, never as a rest day. | O31: Astra's case (2 of 100 on 1 Sep; 2 Sep casting and CR blank, machining, MR and CRAM 0) |

## Medium

| Astra | Fix | Test |
|---|---|---|
| **4. The calendar and Overview disagreed about an undefined rate.** | The calendar's "no casting, 0" needs every reject count, as the month's Overall does; otherwise the cell is unknown with the blank named. A fully reported month without production says "no production · target not assessed" on each month bar, as the header's pill does. | O32: (a) no casting, 100 machined, MR blank, 10 CRAM; every calendar Overall cell has a rate exactly when the day's Overall has one, on that variant and on the standard tables; (b) an all-zero month |
| **5. The heat-map caption kept the previous department's scale.** | The department buttons redraw the caption. | O33: after each department button the caption equals the smallest and largest visible cell (29–66, 10–27, 103–148) |
| **6. A model with only late rejects lost its count and kept the earlier chart's accessible summary.** | Late CRAM is counted before the empty state: "8 CRAM rejects booked at PT; no machining recorded for this model, so no rate." Every empty chart state, and a line chart with no values, now replaces the accessible summary. | O34: a model with 8 PT rejects and no machining, chosen after a model with a trend |
| **7. Choosing a corrected workbook during verification stranded the dialog.** | The picker is disabled until the visit is confirmed, and a selection made anyway is ignored. | U16: workbook A reopened with the check held; B chosen (ignored); confirmed → A's preview; then B chosen and shown |

## Low

| Astra | Fix | Test |
|---|---|---|
| **8. Red still marked a plain count**, and the sample machine table used red for a rate over 1.5× its own average. | The recovery table's counts and share are neutral. The sample table marks "▲ over 1.5×" in words. A data check that differs, or a CR day left unresolved, is amber (a check to do), not red. Every remaining red mark names its value and the target it misses (`data-miss`), and the legends' red swatches are marked as keys. | O26 rewritten: on every tab, every red paint (fill, stroke, text, background, mixed colours and gradients, borders, pills) must be the loss band, a key swatch, or carry its own value above its own target |

## What the preview missed, and what changed in it

Astra pointed out that the local preview differs from the live runtime. Two of those differences could hide a fault, and both are changed (`harness/build.py`):
- **Redraws:** the preview redrew every drawing whenever any `hidden` attribute changed, including a tooltip's. It now draws only the drawings that became visible (a tab opened). This is why O33 can see a missing redraw dependency.
- **Failed inputs:** a calculation whose input failed or is still loading is now "error" or "loading", not "ok" on an empty array.

Still different, and stated here: the preview inserts local files in a fixed order, and refresh and parameter calls do nothing. The dashboard's own check of the live page remains the final step after publishing.

**A note on the negative controls.** A variant page copies the tables folder, and that folder also holds the page build. The v36 controls therefore use v36's own folder. A first run that used the v37 folder made three tests look as if they passed on v36; that run is not used.

**Still manual:** the populated dialog on a real iPhone and a real Android phone (only Chromium is available here).

## Publication

Page only, as store version 45 (`publication_record.json`). The die datasets are unchanged at version 7.

## Checks (basic suite)

| Suite | Result |
|---|---|
| Overview O1–O34, upload U1–U13 and U14–U16, die card G1–G49, load L1–L17 | pass |
| The new tests on the v36 build (its own tables folder) | O26, O31, O32, O33, O34, U14, U15, U16 fail |
| Die importer (41), WIP importer (38), builder B1–B18, verifier (9) | pass; the build reproduces byte for byte |
| Contrast | 0 of 17,382 below the minimums |
| Phone and tablet, 10 profiles, populated dialog with keyboard tick (M8) | pass |
| One-writer, design, labels, leak, reader, Replace | pass |
| Mutation | not run (owner, 3 Dec: basic tests only) |
