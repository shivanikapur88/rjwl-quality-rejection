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

## Phone and tablet audit (owner's request)

The owner asked for the page's mobile responsiveness and the app to be checked. `harness/v33mobile.js` adds to the design check (no sideways scroll from 360 to 1366 px, no text under 12 px, 44 px targets at 390 px). It runs on ten device profiles: 320 px, Galaxy S8, iPhone SE, iPhone 13, Pixel 7, iPhone 14 Pro Max, iPhone 13 and Pixel 7 landscape, and iPad Mini in portrait and landscape. On each profile it checks every tab for:
- **M1** no sideways scroll;
- **M2** nothing cut off at the screen edge;
- **M3** no text clipped inside its box;
- **M4** no chart labels overlapping;
- **M5** 44 px touch targets;
- **M6** a tab rail that takes at most a quarter of the screen;
- **M7** an Upload dialog that fits, with its heading and Close visible and 44 px controls.

It found three defects, all fixed in this release:

| Found | Fix |
|---|---|
| On iPads and phones held sideways (768–932 px), the first date label of the Models, Defects (leak) and Rework trend charts ran into the "0%" label ("1 Sep" over "0%"). Phone portrait widths use day numbers only and were not affected. | A date label that would cross the y-axis labels, or the chart's right edge, is aligned to start or end at its tick (`RJ.lines`). |
| "Upload sheets" was 32 px tall on touch screens. | 44 px on touch screens. |
| The dialog's Close and "Replace the dashboard data" were 40 px tall on tablets and landscape phones. | 44 px on touch screens. |

The suite then passes on all ten profiles (`results/mobile_result.json`). Screenshots of the corrected page are in `screenshots/phone/`.

## The app (round r3, the delivered APK's commit `c3cbf08`)

The app was not changed in this round. It was checked again at its delivered commit:

| Check | Result |
|---|---|
| Build, Android included | 0 warnings, 0 errors (`app/build.txt`) |
| Unit tests | 402 / 402 (`app/unit.txt`) |
| End to end on a fresh synthetic SQL Server database | 57 / 57, including its phone checks (`app/e2e.txt`) |
| APK | SHA-256 `21ca69a2…` equals the r3 verified build (`app/apk_sha256.txt`) |
| Phone and tablet audit of its screens (`harness/app_mobile.js`: 7 profiles, 8 views each) | No sideways scroll, nothing cut off, no text under 12 px, no page errors. **One finding:** on phones, the notes that fold to one or two lines and open on a tap are 20 px (one line) or 39 px (two lines) tall: easy to read, but a small target to tap. Tablets and landscape phones pass. Not changed here: it needs an app release and a new APK. |

The app's screens cannot be shown on an Android emulator in this environment (no hardware virtualization), so the audit uses the same web screens the e2e run uses, on phone profiles. Screenshots: `app/screenshots/` (synthetic test database).

## Publication

Page only: the die tables, their digest form and datasets version 7 are unchanged. Two publications (`publication_record.json`):
- **Store version 37:** Astra's findings.
- **Store version 38:** the three phone and tablet fixes.

Both were read back and verified by SHA-256.

## Checks

| Suite | Result |
|---|---|
| Upload U1–U9, Overview O1–O15, die card G1–G49, load L1–L17 | pass |
| Die importer (41), WIP importer (38), builder B1–B18, verifier (9) | pass; the build reproduces byte for byte |
| Contrast | 0 of 17,152 below the minimums, with the marks inside the loss band measured against the band |
| Phone and tablet, 10 device profiles (`harness/v33mobile.js`) | pass |
| One-writer, design, labels, leak, reader, Replace | pass |
| Mutation | 198 mutants: running on the final build (store version 38); the result is added in a follow-up commit (`results/mutation_result.json`) |
| Clean clone | `results/clean_clone.txt` |

Screenshots: `screenshots/` (synthetic data, a September test month) at 390 and 1366 px, light and dark. `overview_incomplete_idle_*` shows the synthetic month with one casting day made incomplete (5 Sep) and one made a stopped day with rejects booked (10 Sep): the coverage headline, the hollow squares and a named mismatch.

See `results/` and `../../TEST_EVIDENCE.md` §49.
