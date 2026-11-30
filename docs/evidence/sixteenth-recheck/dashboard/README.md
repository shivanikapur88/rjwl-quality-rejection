# Shared analysis dashboard (claude.ai), page version 15 (store version 16)

`analysis-dashboard-page-v15.html` is the page as published: code and wording only (a few plant figures appear in its notes). The plant data, including the new leakage tables, is CSV files in the dashboard's store and is not copied here.

## Changes since version 14 (Astra sixteenth recheck)

| Finding | Change |
|---|---|
| **High.** Two editors publishing at once could leave a mixed dashboard. | **One editor at a time.** Replace takes a cooperative lease on `dash/publish` (the page API's single-writer primitive), held for the whole switch and renewed before every write. A second editor is refused and changes nothing. An editor that loses its lease stops without rolling back over the other publication. If a write of its own was already on its way and landed afterwards, it reads the sources back and says the dashboard now mixes two publications and must be published again. Every published table carries the publication's revision id (`pub` column), and **every reader** sees a banner when the five tables come from different publications. |
| Medium. The casting rule gave a definite answer on an ambiguous day. | Only exact matches are classified: register CR = warm-up + casting defects (setting added) or + setting (already booked). Other days keep the register's value and are named as unresolved in the CR check and the CR tile. November: none (342 still added). |
| Medium. A populated MR defect column with a blank heading lost its rejects while every check passed. | A count in a column with no defect heading refuses the workbook and names the cell (all stage sheets). New check: **MR defects add up to MR rejects** (November: 1,791 = 1,791). |
| Medium. A missing published file was reported as success. | 404/410 fails the publication and rolls back. A file the page cannot read back at all leaves "done" with an explicit "could not read the published files back" message, distinct from a verified publication. |
| (Astra) A coherent October workbook was accepted as October. | A workbook for another month than the dashboard shows needs its own tick, besides any differences. |

**Plant leakage tracker (30 Nov).** New card in Defects & detection: **Air leakage by die · SPL light-weight wheels** (FR/RR):
* leak % by die (failures ÷ wheels cast on the die, against the model average);
* leak % by casting date;
* days from casting to the leak test;
* failures by GDC machine (through the die's machine on the casting day).

Source: the plant's *Die Vs Mfg. date matrix (Air Leakage, Nov-26)*, parsed by `parse_leak_tracker.py`:
* Its Consolidate sheet equals the sum of its daily test sheets for every die (`leak_tracker_parse_check.json`, no problems).
* Leak tests run 1–23 Nov. FR has 581 failures in 58,562 wheels cast (0.99%); RR has 576 in 58,085 (0.99%).
* 264 November-cast failures fall on days with no machine listed for their die and are not attributed to a machine.
* The tracker's own two wheels-cast totals differ (FR: 58,562 by die, 57,710 by casting date; RR: 58,085 and 58,759). Each chart uses the total that matches its axis, and the difference is to be asked.
* The tracker is **not reconciled** to the CRAM register (whose air-leakage figures run to 27 Nov).

## Acceptance runs

`upload_acceptance16.js` (result `upload_acceptance16_result.json`; two pages share one store, with the lease, held writes, an expired lease, and 404 or blocked file reads):

| Case | Result |
|---|---|
| AE. A publishes (paused before its 3rd switch); B presses Replace | B refused, "another editor is publishing right now; nothing was changed"; A done; **one revision** across the five tables |
| AF. A's lease expires while paused; B publishes all five; A resumes | B done; A stops ("another editor took over publishing, and a write of this page landed after theirs: the dashboard now mixes two publications… Publish the workbook again"); the readers' banner shows the mix |
| AG. Setting rule on synthetic days (base 2, setting 4; register 6 / 2 / 4 / 5) | booked / added 4 / unresolved / unresolved; the tie (register 4) is **not** adjusted |
| AH. Readers: tables from two publications; tables from one | banner shown; not shown |
| AI. Published files reported missing (404) | failed: "the published daily.csv is missing from the store"; all five sources put back |
| AJ. Published files cannot be read back at all | done, with "could not read the published files back to compare them" |
| AK. Workbook month differs from the dashboard's | Replace off until "Publish November 2026 in place of October 2026" is ticked |
| AL. MR heading F3 blanked, counts left (`make_blank_mr_heading.py`) | refused: `Machine shop MR!F36: a count in a column with no defect heading` (and the other cells) |

The earlier cases A–Y (`upload_acceptance_result.json`) and Z–AD (`upload_acceptance15_result.json`) behave as before on version 15. Z now compares the published table without its `pub` column. `november_rebuild_result.json`: the November workbook still rebuilds all five tables with 0 differences.

## Not verified

* The live store's lease semantics under real concurrency (the harness models `acquire` as documented).
* A write still in flight when a lease expires (more than two minutes stalled) can still land after another publication. It is detected and announced rather than prevented; the page API has no conditional write.
* Whether the live store lets the page fetch `/_blob/<id>`.
* The final 1–30 November workbook, and the rest of the leakage tracker.
