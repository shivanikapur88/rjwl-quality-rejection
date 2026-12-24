# R127 review guide

Use synthetic data only. The register stays disabled in the release, with two approval levels. Plant installation, parallel running, live capture and retirement of the sheets and DPR remain on hold. No open plant decision is settled by the software in this round.

R127 builds the stage-wise calculation the plant supplied into every report, adds the reports that go with it, and tests people working at the same moment more widely.

## What was wrong or missing

Each item was confirmed on R126 first. "Reproduced" means a test showed it. "Seen in code" means it was read and then covered by a test.

| No. | On R126 | In R127 | Confirmed by |
|---|---|---|---|
| 1 | CRAM found at machining had no rate, no named days without a count, and no place in the plant total of the management report | Its own rate on production without setting, its own warnings, and a part of overall CRAM | Reproduced |
| 2 | The official plant figures were in the morning report only. The Plant Head report compared machining figures only | "Stage-wise calculation" gives all of them, with exceptions and adjustments, and the effect of each approval | Seen in code |
| 3 | A warm-up reject on a day without a casting count read only "Warm-up shown apart" | It reads "No count that day" and is counted as an exception | Reproduced |
| 4 | The analysis added setting to CR for every workbook | Only for a workbook on the earlier basis. The screen names the basis | Reproduced |
| 5 | The management report had no cavity report | "Die-wise rejection", with a sheet in the plant's column layout and the bookings behind each figure | Seen in code |
| 6 | The DPR reader and writer knew one layout. In the new one two columns have another meaning | Two layouts, recognised by headings and first day row. An uncertain workbook is refused with the sheet and cell | Reproduced |
| 7 | A DPR casting count without a number was read as zero | It is missing, so there is no rate. New bookings always need a number, so this protects old records | Reproduced |
| 8 | A failed leak test, or the rejection of a HOLD, sent twice at the same moment: the second copy was refused although the entry was stored | Both copies are answered as stored, and one entry is kept | Reproduced |
| 9 | The comparison of a private review page covered two of its lists | It covers all 14, reads what the page really offers, and ends with its own code when a list was not compared | Reproduced |
| 10 | There was no management report of one day | A "Day" field beside the month and shift | Seen in code |
| 11 | A printed month ran to 216 pages: figures broken over two lines, headings apart from their tables, near-empty pages | 66 pages with nothing left out, and "Print summary" with 17 | Reproduced |

Number 11 is for a synthetic month of 1,737 bookings.

A reviewer who did not write the code then checked this round. Nine points came back; all were confirmed and corrected before the final build:

| No. | In the first R127 build | Now |
|---|---|---|
| 12 | The dashboard called the rate of the days with a count "Official". Rejects on a day without a count were missing: 2.50% where the management report has 4.00% | The dashboard shows the plant figure with every reject, as the report, and the other rate under its own name |
| 13 | The month's machining production in the stage-wise DPR was the sum of the days. Setting on a day without a sufficient count was not deducted: 5.00% where the report has 5.56% | The total follows the shared rule. A note names the days. Counts on two bases give no total |
| 14 | A table of more than 300 rows without booking numbers was printed in the short report as headings without rows | The short print says how many rows there are and where to find them |
| 15 | A dashboard column "Setting (not in CR)" always showed 0 | Removed: the register's setting wheels are in the reports |
| 16 | A cavity named "Unreadable" in the master stopped the management report | It is a cavity like any other |
| 17 | A defect named "Other defects" was counted twice on the cavity sheet when there were more names than columns | Counted once |
| 18 | The second calculation could pass although most of a DPR was unreadable | Each output has a least number of comparisons, and every day must be found |
| 19 | An old casting count without a number gave no total in the report, but one on the cavity sheet | No total in either |
| 20 | "Actual setting wheels" and "excluding setting wheels" were not known as DPR headings | Known. A gross count is still refused |

The reviewer checked the corrections again: 1,486 synthetic months against their own calculation, 14,836 figures, no wrong figure. Three more points came back and are corrected too:

| No. | In the first correction | Now |
|---|---|---|
| 21 | A stopped day (count 0) with setting wheels made a correct DPR fail its own check | Such a day is known and named |
| 22 | One day with setting and no count switched off the check of the machining total | The total can be lower than the days by those setting wheels only. Anything else fails |
| 23 | With an old casting count without a number, the dashboard still showed a plant rate | No rate, as in the report |

The plant's own files arrived after that. Reading them side by side with the build showed more, and these are corrected as well:

| No. | Before the files arrived | Now |
|---|---|---|
| 24 | The plant's real headings, "Prod." under a title and "CR+MR+CRAM", were refused | Known, with the title that gives them their meaning |
| 25 | "GDC Stage" and "Post Operation" of the new layout had the earlier column order | The plant's 27 columns with the two crack columns. A workbook that mixes the two orders is refused |
| 26 | The table of earlier months, the rankings and the month summary would have given false alarms | Recognised. The table of earlier months is not read; the summary is checked against the days |
| 27 | The combined sheet was a table by day | By model and day, as the plant's, and used as a check only |
| 28 | "Machine shop MR" showed production without setting | With the setting wheels in D and J, as the plant's. The rate is without them |
| 29 | The cavity sheet followed the order of the register's list, two columns off after "CI Ring Crack" | The plant's order |

The separate reviewer read that version too. It compared 1.6 million figures of 300 random months with its own calculation and found no wrong quantity in the export of ordinary bookings. It then changed sample workbooks on purpose, and used unusual names and counts. That showed eleven faults, all corrected:

| No. | Before | Now |
|---|---|---|
| 30 | A model on two rows of one day: the second machining count replaced the first when a workbook was read | The rows are added |
| 31 | A machining sheet with production already without setting was read, and setting was taken off again | Refused, with the cell |
| 32 | Warm-up was read from column E whatever its heading said | Its heading is checked. A moved or renamed one is refused |
| 33 | A machining count below its setting wheels, or counts on two bases, disappeared from the export without a word | What was counted is shown, without a rate, and a note says why. For two bases the cell stays blank and the note has the count |
| 34 | The earlier "Rej. Trends" together with a "Post Operation" sheet was accepted, and that sheet was never read | Refused, with the cell |
| 35 | Text or an Excel error in a total, or a model missing from the month summary, was passed over | Named, with the cell |
| 36 | A Post Operations defect the plant's sheet has no column for went into the empty warm-up column | A column of its own after the plant's |
| 37 | Two defect names that differ in case only: the second quantity replaced the first in that cell of the DPR, in both layouts. The row total was right | Added |
| 38 | The same two names could be counted twice in the columns of the cavity sheet. The totals were right | Each reject in one column |
| 39 | A day with machining only showed a consolidated CR of 0 in the new layout | A blank |
| 40 | "Rej. Trends" was not compared with the stage sheets, and the combined sheet only by its totals | Every figure is compared, the combined sheet also by defect |

It then checked this correction with 839,268 more figures of 150 new months. Again no quantity in the export was wrong. The new comparison had one false alarm, and seven small gaps were left. These are corrected too:

| No. | In the correction | Now |
|---|---|---|
| 41 | A false alarm on our own export: older machining counts, and setting wheels of a model without a count | No alarm. The note about that day is written only when the setting is really deducted, in both layouts |
| 42 | A false alarm when a model has two rows on one sheet and one on a later sheet | The later row may be either of them, or both together |
| 43 | A model on two rows lost its production when the setting wheels stood on the smaller one | Counts and setting wheels are added first |
| 44 | "w/o setting" and "after setting" were read as including setting, and "actual … incl. setting" was refused | Each is understood |
| 45 | A plant sheet with CR 0 on a day without casting differed from the register's blank | No difference. Any other figure is still named |
| 46 | A production cleared in our own export was only named by its rate | The cell and the figure of the stage sheet are named |
| 47 | Two names of the register's list that differ in case only gave a workbook that our own reader refused | They share a column, and their quantities are added |
| 48 | A casting count without a number was named for the month only | The model, the day and the other counts are named |

A last look, with 437,068 figures of 80 months, again found no wrong quantity and four small points in reading:

| No. | Before | Now |
|---|---|---|
| 49 | Two models of the register whose names differ in spaces only were taken as one when our own export was read back | They stay two |
| 50 | The easier rule of number 41 was used for the plant's sheets too | For our own export only |
| 51 | A later sheet could repeat one row of a model twice | Each row once |
| 52 | "- setting" and "ex setting" in the heading were read as including setting | Refused, as other wordings without setting |

The new tests found one mistake while this was built: a machining count of 0 with setting wheels was shown as those wheels. It is shown as 0.

## One calculation

[R127_CALCULATIONS.md](R127_CALCULATIONS.md) has the five formulas, a worked example, every output before and after, and what a figure says when a count is missing. The rule is written once, in `PlantRates.cs`.

## The two DPR layouts

The earlier layout stays the default. Management asks for the stage-wise one with its own button, or with `layout=stage-wise-1` on the DPR export.

**Before the plant changes its DPR:** the published morning dashboard knows only the earlier layout. It would read the new column S, setting wheels, as setting inside CR and show wrong figures without a warning. That dashboard is not part of this round and is untouched. See decision 35.

## People working at the same moment

Eighteen cases, each with snapshot reading on and off, released together at a gate: several makers on one wheel or one HOLD, decisions beside makers who save, PASS and FAIL together, one entry approved alone and in a selection, a reversal beside a change, an approval sent twice, a month that becomes final during the wait, a lost answer, and a late entry after the shift was closed.

| Kept in every case | |
|---|---|
| One wheel, one HOLD, one result, one signature | No second record |
| A refusal | Always one the rules expect, and nothing is stored |
| A final month | No approval gets in |
| Records without their other half | None |

Set `QR_RACE_OUT` to a folder and the tests write attempts, refusals and waiting times there, one file for each case and mode.

    dotnet test src/Quality.Tests.Integration --filter "FullyQualifiedName~R127_W10"

## Check the figures yourself

    python tools/register/verify.py calc
    python tools/register/verify.py kit DEMO.json AXE.js

The second one also writes one synthetic month in every form and works each figure out again without the register (`r127_reconcile.py`). It needs LibreOffice, Node with Playwright, and the Python packages openpyxl and PyMuPDF.

## Install

Replace the application and the tablet files. No database script, setting or published month changes. See [INSTALL.md](INSTALL.md).

## Still open

* The decisions in [R127_TRACEABILITY.md](R127_TRACEABILITY.md): 34 of 35 are open. Number 26 is answered.
* The sample DPR has one day of figures. A complete month of the plant has not been read with the register.
* Physical tablets, printers and barcodes, and Windows with IIS.
