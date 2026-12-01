# Dashboard page v21 (store version 23)

Astra's review of dashboard v19/v20 (findings and approved additions), 1 Dec 2026. Synthetic data only in this folder.

## Findings fixed

| Astra | Fix | Test |
|---|---|---|
| **High.** An unconfirmed leak-test gap shows as zero; the footnote is stale after a model switch | Each casting date needs test evidence for **its own model** on every day of its follow-up window (casting day to the model's 90% lag). Evidence is a recorded failure or a plant confirmation "ran". A day with neither is unknown, and a casting date with an unknown day has **no rate**: a shaded "No test record" gap, never 0. The footnote and every leak view now redraw when the model changes. An optional `leak_runs` table takes the plant's reply (model, test date, ran / did not run / not known, wheels tested, failures, source). A failure on a day confirmed "did not run" is named as a conflict. | `v21leak.js` L1–L7 |
| **High.** Replace can report "verified" with incomplete metadata; the direct publication path has no lease | Every table's record must read back with this publication's file, revision (`updated.pub`) and the full description, including the accepted-difference text. A table created by Replace (`defect_daily`) must also read back its title. Any mismatch fails the publication: every table is put back, and a table this job created is removed. The title is written and read back too. The read-back is recorded in `dash/publication` under the lease. Readers see it under Data & KPIs, and a banner shows when it is incomplete. Workbook data is published only through the page's Replace from now on. | `v21replace.js` R1–R7 |
| **Medium.** "12 of 14" is wrong | November has **13 checks: 11 agree, 2 differ**. The error was in two review prompts (not in Git). The count is now recorded in `analysis-release-r3/dashboard-v19/publication_record.json` (`checks_summary`). | — |
| **Medium.** Label figures "Plant-rule CR, includes machine setting"; link to dated differences; separate exact adjustments from unresolved days | The CR panel and KPI carry the label. "Dated differences" opens a new Data & KPIs card, **Plant-rule CR by day**. It lists the register CR, that day's setting and the plant-rule CR, marked "added (exact)" or "Unresolved: register kept". The calendar marks exact adjustments in amber and differing checks in black. | screenshots |
| **Medium.** Chart labels: last-day "no casting" overflows; a last-day peak or single day loses "Highest"; peak and target labels collide; one aria summary for several series; tests must check clipping and line crossings | The right margin is measured from the latest-day label (shortened on very narrow charts). A last-day peak or single day gets "Highest" under its value. Every label takes the first free position: inside the chart, clear of other labels, and not crossing a data line. A target label with no free position is left to the key. Screen readers get one summary per series. | `v21labels.js`: 7 cases × 5 widths, 0 fails |
| **Medium.** "November" is hard-coded; the model trend shows the CRAM target on a gross basis | Headings take their month from the data (the register period, or the leak tracker's last test). The reader now writes setting per day and model. The model trend is then net (received − setting) and shows the target. With older tables it stays gross, without a target line. | screenshots (September fixture) |

## Added (approved by Astra)

* **Daily quality calendar** (Overview). Rows: Overall, CR (plant rule), MR, CRAM. Cell states:
  * above target or within target, with the rate shown;
  * no casting (0, plant rule);
  * missing count (rejects booked without production);
  * no production.

  Corner marks show "setting added (exact)" and "a check differs". Month-to-date target bars sit above the grid. Choosing a day opens a table for that day:
  * rejects, denominator, rate, target and check result per department;
  * the register CR against the plant-rule CR;
  * the four day-by-day checks with both values.

  Phones show one Monday-to-Sunday week, with the day table as cards.
* **Defect by day** (Defects). Choose a defect, or press the CI ring unclean shortcut, to see:
  * stacked columns per day by the stage that found it (GDC, machining, CRAM at machining, PT, final);
  * the models and stages, with quantity and share (no PT or final rate until inspection volumes exist);
  * its rank in each month Pareto;
  * models and stages for a chosen day.

  It reads a new sixth table, `defect_daily`. Until the next Replace publishes that table, the card says it appears after the next workbook upload. The reader refuses a workbook whose by-day defects do not add up to the month table. The plant's own Top Defects Pareto sheets keep their per-model lists in charts, not cells, so the page does not read them yet.
* **Leak failures by die and casting date** (Defects). The grid shows recorded failures, as counts and never rates: the tracker has no wheels cast per die and day.
  * Failures with no die recorded keep their own row; there is a total row and a total column.
  * A coverage row marks each casting date with tests on record, no test record (`?`) or awaiting tests (`…`). The columns run to the month's last casting date.
  * Choosing a cell shows its test dates.
  * The coverage list and the lag distribution sit beside the grid.

## Checks (synthetic September 2026)

| Check | Result |
|---|---|
| Page load, four tabs, 1366 and 390 px (`v21quick.js`) | no page errors, no sideways scroll; empty only where expected (week navigation on desktop, cell detail before a pick) |
| Replace (`v21replace.js`, synthetic workbook) | R0 the reader rebuilds the synthetic tables exactly and names the built-in differences; R1 six tables, one revision, `defect_daily` created with its title, verified and recorded; R2/R3/R3b revision or difference text lost → failed, everything put back, created table removed; R4 title lost and R5 files unreadable → published, **not** verified, recorded; R6 no lease → refused; R7 readers: banner for an incomplete record, plain notes for none / complete / another publication |
| Chart labels (`v21labels.js`) | 35 renders: 0 clipped, 0 overlapping, 0 crossing a line; "Highest" present where required; per-series aria |
| Leak coverage (`v21leak.js`) | L1–L7 pass (gap not zero; confirmation closes it; "not known" stays a gap; conflict named; later runs extend; other model's reply ignored; footnote redrawn) |
| Mutation check (`tools/mutation_check.py`) | 10 / 10 mutants detected (each undoes one fix); unmutated page passes all three suites |
| Local, not in Git | the v21 reader on the November workbook: 13 checks, 2 differ (CR month, CR by day), all six tables built; the published November tables render without errors (the defect-by-day card waits for the next Replace) |

Screenshots: `screenshots/syn_<card>_<width>_<theme>.png` (calendar, trend, defect-day, leak, leak-grid, cr-days, publication, model-detail; 1366 and 390 px; light and dark).

## Next step for an editor

Run **Upload sheets → Replace** once with the final November workbook. This publishes the six tables (with `defect_daily` and the setting rows) under the lease and records the read-back. Until then, Data & KPIs says that no read-back is on record for the current publication.
