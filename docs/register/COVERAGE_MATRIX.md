# Shop-floor register: sheet-to-screen coverage matrix

Each workbook family of the Daily Production & Rejection Report (DPR) and its companion trackers, mapped to who knows the figure first, the screen it is punched on, the grain, who approves it, what it feeds, and the acceptance test that proves the replacement. Every column is marked as one of three kinds:
- **Original:** a fact punched on the floor.
- **Calculated:** derived from originals, never typed.
- **Master:** reference data kept by the administrator.

No plant figures are in this document. The defect lists are the column headings of the stage sheets, checked privately against the November workbook ("identical" for all nine heading ranges, no figures read).

Stock counts are not movements. A WIP count is a stock figure at a moment. It is reconciled against movements (transfers, returns, receipts and issues) but is never added to them.

## DPR sheets

| Sheet (family) | Purpose | Who knows it first | Screen / station | Grain | Approver | Feeds | Kind | Acceptance test |
|---|---|---|---|---|---|---|---|---|
| **GDC Stage**: production qty (D), Warm-Up (E), 25 casting defects (F:AD) | Casting output and casting rejects (CR) | GDC operator at the cell | Operator › GDC-CAST: *Production*, *Reject* (Warm-up, or Casting defect from the 25) | machine × shift × day (× defect) | Shift supervisor (QM) | CR rate, Overall rate, Top defects (CR), die-wise card | Original. Rej. Qty and Rej. % (AE:AF) are calculated | Walkthrough day 1 (7.00 %), `Each_station_offers_every_defect_of_its_DPR_sheet…` |
| **Machine shop MR**: qty received (D), 20 machining defects (E:X) | Machining rejects (MR) and machine setting | Machining operator | Operator › MC-LINE: *Reject* (MR defect from 19; *Setting*) | machine × shift × day × defect | QM | MR rate; **SETTING is booked once, under CR** | Original. REJ. QTY and % are calculated | Walkthrough (setting counted in CR 4/100, MR 1/80) |
| **Machine shop CRAM**: 34 casting defects found after machining (E:AL) | Casting rejects found in machining (CRAM) | Machining inspector | Operator › MC-LINE: *Reject* → CRAM, MC list | machine × shift × day × defect | QM | CRAM rate, Top defects (CRAM) | Original. Totals and closing balance (AO:AR) are calculated | Walkthrough (CRAM 2/80, then 3/100 over the period) |
| **PT**: 34 casting defects at pre-treatment (E:AL) | Casting rejects found at PT | PT inspector | Operator › PT-INSP: *Reject* → CRAM, PT list | station × shift × day × defect | QM | CRAM+PT+FI, Top defects | Original (calculated as above) | Catalogue test (34 options at PT) and unit theory (PT list only at the PT station) |
| **FI**: 34 casting defects after painting (E:AL) | Casting rejects found at final inspection | FI inspector | Operator › FI-INSP: *Reject* → CRAM, FI list | station × shift × day × defect | QM | CRAM+PT+FI | Original | Catalogue test (34 options at FI) |
| **CRAM+PT+FI** | Combined casting-defects-after-casting view | — | Management › period report (detection stage kept apart from source stage) | day | — | Rates | Calculated | Period report test |
| **Rej. Trends** | Daily register: production and rejects per category, daily and MTD rates | — | Morning screen and period report | day | — | Morning meeting | Calculated (Σ rejects / Σ production, working shown) | Walkthrough morning and period assertions |
| **Detailed Rework Data**: RCM welding; M/C bearing bore U/S; PT welding and runout; Final casting rework (5 causes) and paint rework (11 causes) | Rework, counted in **operations** | Rework bay operator | Operator › REWORK: *Rework* (stage → operation → cause) | operation × stage × shift × day | QM | Rework operations by stage | Original. The Rework Qty & % and Overall RW Qty columns are calculated | Walkthrough (PT welding + PT runout = 2 operations; FI paint with its cause); unit theory |
| **Cumm rework for mail** and **Dashboard for mail** | Mail summaries | — | Morning screen (no mail) | — | — | — | Calculated | Kept in use beside the register (B3: no sheet is retired) |
| **Top Defects Pareto (CR / CRAM)** and **Defect Sum** | Pareto charts | — | Morning screen: top 3 defects | — | — | — | Calculated | Morning test (top defects present) |
| **Warm-Up shot details** | Warm-up shots per model per day | GDC operator | Operator › GDC-CAST: *Reject* → Warm-up (no defect name) | machine × shift × day | QM | CR (warm-up is in CR) | Original | Walkthrough (2 warm-up in CR) |
| **Transfer & Return** | Movements between areas | Sending operator | Operator: *Transfer* (Transfer / Return, from → to, qty) | movement × shift × day | QM | WIP reconciliation | Original | Walkthrough (50 transferred to HT, 2 returned) |
| **Modelwise CI ring UC** | CI-ring unclean by model | PT/FI inspector | Punched as the CRAM defect "C.I. RING UNCLEAN" | defect × model | QM | Model view | Calculated once models are in the register (see questions) | — |
| **New Cell & Spl** | Special/new-cell production | GDC | Open question | — | — | — | — | — |
| **differnces** | Reconciliation between sheets | — | Handover and period exclusions list | — | — | — | Calculated | Handover test |
| **Sheet1** | Scratch | — | none | — | — | — | — | — |

## Companion trackers

| Family | Purpose | First to know | Screen | Grain | Approver | Kind | Acceptance test |
|---|---|---|---|---|---|---|---|
| **Die-wise** (including the corrected layout): Model Name, Cavity No., production, warm-up, GDC casting defects, CRAM defects | Rejects by die against exposure (wheels cast) | GDC (casting), MC/PT/FI (CRAM) | The die is chosen on every casting production, warm-up, casting and CRAM entry. The period report's `dies` lists rates under the provisional 2,000 exposure as provisional. MR and setting are not the die's. | die (model + cavity) × period | Plant QM | Calculated from the register. The model and die **master** comes from this workbook (`tools/die_master_from_workbook.py` → `POST /api/register/admin/dies`). | Walkthrough (die S1: 100 cast, 6 casting-origin rejects, 6.00 % provisional); `The_die_master_is_loaded_…` |
| **Air-leakage tracker** | Leak runs per wheel | Leak tester | Operator › LEAK: *Leak test* (wheel id, casting date, Pass/Fail) | run | QM | Original. Counted once per wheel by casting date; a wheel fails if any run failed | Walkthrough (3 runs, 2 wheels, 1 failed) |
| **HT WIP** | Stock at heat treatment | HT operator | Operator › GDC-HT: *WIP count* | count × shift | QM | Original (stock, not movement) | Walkthrough (HT 40) |
| **Machining WIP** | Stock at machining | Machining store | Operator › MC-WIP: *WIP count* | count × shift | QM | Original | Walkthrough (MC 25) |
| **WIP reconciliation** | Opening + receipts − issues + returns vs closing | — | Period report (plant QM and Management). Approved opening on the first production day and closing on the last are compared with the period’s approved transfers and returns. Intermediate and legacy counts stay snapshots. Missing or duplicate boundary counts leave the difference unknown. | area × period | Plant QM | Calculated | `WipRules` unit test |
| **Mappings** (models, dies, machines, defects) | Reference | Administrator | Admin: models and dies from the die-wise workbook; defects from the DPR sheet columns | — | — | Master | Defect catalogue test (169 options, all linked to phenomena); die master test |

## Screens (stage B2)

The register's screens are at `/register` on the API server. They are made for Android tablets (Chrome, installed from the browser menu), and also work on phones and desktops. Operator and Quality Manager screens have English and Hindi.

| Journey | Role | Screen | What it replaces | Walkthrough evidence |
|---|---|---|---|---|
| Start of shift | Operator | *Start your shift*: station, shift, production day, the machines run (only the station's own machines) | The name and machine columns written on each sheet | `02_operator_start`, machine checks for GDC-CAST and MC-LINE |
| Punch | Operator | *Production count*, *Reject*, *Transfer / return*, *Leak test*, *Rework*, *WIP count*, as the station offers | The DPR and tracker rows above | `03_operator_reject_form`, `05_operator_shift`, `16_operator_shift_machining` |
| Correct a returned entry | Operator | *Correct* on a returned entry (new version, field-by-field change) | Overwriting a cell | `07_operator_returned` |
| Hand over | Operator | *Hand over / close my shift* (blocked while an entry is still on the tablet) | Verbal handover | `08_operator_handover`, `14_operator_close_blocked` |
| Review | Quality Manager | *To review*, *Returned*, *Posted* (Ratify & approve, Return with a note, Void as duplicate with a link; Amend or Reverse a posted entry with a reason) | Checking the sheet and signing it | `06_qm_review`, `11_qm_amendment_no_self_approval` |
| Close the shift | Quality Manager | *Handover & close*: machine states, who worked which station and machines, close, reopen (plant QM), hand to an alternate | Shift-end sign-off | `09_qm_handover` |
| Morning meeting | Management (read only), QM | *Morning*: rates with the working, open shifts, top 3 defects, waiting decisions, leakage and rework | Rej. Trends, Dashboard for mail, Pareto sheets | `17_morning` |
| Period and dies | Management, QM | *Period*: Σ rejects ÷ Σ production, exclusions, dies with exposure | Rej. Trends MTD, die-wise tracker | `18_period` |

## Reconciliation with the plant's sheets (stage B3)

The plant's DPR sheets stay in use. No sheet is retired. A Quality Manager uploads the month's DPR workbook in the register's **Sheets** tab, and the register compares it figure by figure for every day on which every expected shift is closed or confirmed as not worked:

| Level | Sheet and columns | Figures compared |
|---|---|---|
| Day total | Rej. Trends (from row 41) | GDC production (B), CR (C), machining production net of setting (G), MR (H), CRAM (K), warm-up (R), setting (S); casting defects from GDC Stage; CRAM by sheet (MC, PT, FI) |
| Model | GDC Stage, Machine shop MR, CRAM, PT, FI (39-row day blocks) | Each model's production or received quantity and Rej. Qty, by day |
| Defect (month) | The same stage sheets | Each defect column's month total, by sheet and model |
| Rework | Detailed Rework Data (category in row 4, subtype in row 5) | Operations by day for each stage, operation and cause |

Each run keeps who ran it, when, the file name, its SHA-256 and every compared figure; the workbook itself is not stored.

Stage B4 (Astra's B3 review) tightened this:
- **Plant QM only, plant-wide.** The plant QM reconciles the whole plant month (each run is marked `Scope = Plant`); Management and the administrator can list and open runs; a shop Quality Manager has no Sheets tab.
- **Bound to the month chosen.** The upload carries the month; a workbook for another month is refused (`month_mismatch`) before anything is recorded.
- **Every date accounted for.** Each date of the month gets a coverage state (Compared, Register only, Sheet only, No entries on either side, Open in the register, Not reached yet). A day on one side only is compared against blanks, never skipped. A month with any date not final is an **Interim result**, never a complete monthly reconciliation.
- **Workbook checks.** A Rej. Qty that is not the sum of its defects, a CR or rework total that does not add up, a formula with no saved value, a row dated outside its day block, quantities with no model, merged cells or a duplicate cell in the data area, an unknown defect column, and two names that become one after normalising (case, spaces, quotes) are each a failed check. Any failed check withholds the all-clear, whatever the figures say. A blank CR stays blank; it is not filled in from the other cells.
- **Same basis as the morning screen.** The export and the analysis count rejects as the morning rate does: rejects on a machine-shift with no production count are left out of the rate and shown in their own Rej. Trends column (T). The reconciliation compares every booked reject.
- **One snapshot.** Figures and day states are read together and re-read if the register changed meanwhile; the analysis publish is bound to the fingerprint of the checked bundle (`register_changed` otherwise).
- **No silent omission.** An export that cannot hold every model row, defect or rework operation (including rework with no cause where the sheet books by cause) is refused with the reasons (`export_incomplete`). RCM welding, which the morning dashboard's rework total leaves out (question 13), is named beside the download with its count.

Stage B5 (Astra's B4 review) tightened this further:
- **Register-covered period.** When the month starts before cutover (or a date is not selected), the dates the register covers are reconciled as a period of their own: "Register-covered period reconciled (2–31 May): agrees; monthly reconciliation incomplete". The other dates are listed as *Workbook only, not compared with the register*, and the month is never complete while any exist.
- **Every read quantity accounted for.** No figure in an area the reader opens is silently left out:
  - *Rej. Trends footers* (rows after the days with figures and no date): a row labelled TOTAL must equal the sum of the days in every counted column; rows labelled %, AVG/AVERAGE, TARGET or PPM are calculated and skipped; any other row with figures is a failed check. A date cell that holds a number which is not a date is a failed check.
  - *Stage sheets*: a positive number right of Rej. Qty is a failed check unless its heading is calculated (for example "Rej. %"). Rows below the last day block: a TOTAL row must equal the month's column sums; a model or other figures there are a failed check ("not counted on any day"). A number in a date cell that is not a date is a failed check.
  - *Detailed Rework Data*: each column is a known operation and cause, a percentage, a category's closing *Rework Qty* (must equal the sum of that category's causes), an overall total (must equal the known columns, with or without RCM welding), or unknown; an unknown column with figures is a failed check.
- **Merges.** Only a merge over a counted cell is a failed check; merged headings and notes elsewhere are not.
- **Plant QM only.** The administrator can no longer run a reconciliation (Management and the administrator still read runs).

Stage B6 (Astra's B5 review) tightened this further:
- **Unreadable controls.** A rework control cell (a category's Rework Qty or an overall total) holding text, an error or a formula with no saved value is a failed check; it never counts as zero. Numeric text is a figure wherever figures are scanned.
- **Edges of the read area.** Figures on a stage sheet beyond the last column the register reads, in Detailed Rework Data below the month total row or beyond its columns, and on Rej. Trends at any row after the days (no row limit) are failed checks naming the cell.
- **Footer labels.** A footer row is classified from its label cell only; a calculated label (%, average, target, PPM, rate) is never read as a TOTAL.
- **Selected dates.** A run over chosen dates names them ("2 selected dates reconciled (1 and 31 May)"); a gap is never shown as a range.
- **Snapshot.** A retry re-reads model names and shops; a retired shop keeps its past months; a reopened shift is open.

Stage B7 (Astra's B6 review) closed three more ways to an all-clear:
- **Calculated footers by whole label.** A footer row is calculated only when its whole label is a calculated heading: a percentage, rate or PPM label (optionally with qualifiers such as "rejection", "monthly", "overall"), or an average or target label. "Additional pieces from 5% sample" is a label with a quantity, not a percentage: its figure is a failed check.
- **Numeric text in any form.** A text cell whose words are a number with spaces, non-breaking spaces, commas or apostrophes between the digits ("1 234", "1,234"), or a number followed by a unit (nos, pcs, pieces, wheels, qty), is a figure wherever figures are scanned.
- **Rej. Trends columns the register does not count.** Every populated column of Rej. Trends, on day rows, total rows and other footers, is classified from its heading. A figure under a heading the register does not count (for example "Additional rejected wheels") is a failed check naming the cell and the heading. The date column, the counted columns, dispatch, the left-out column and calculated headings (%, rate, PPM, average, target) are exempt.
- **No figures to compare.** A final selection with no figure on either side (no comparison, no difference, no failed check) reads "No figures to compare: neither the register nor the sheets record a figure on the covered date(s)", never "does not agree" and never "agrees". The date list and the month-completeness line are unchanged.
- **Shifts by their history.** Whether a day is final, and which counts are missing, is decided from every shift code that has a close record, attendance or entries, active or not; only *expected* shifts come from the active shift definitions. A reopened shift stays open after its definition is deactivated.

Stage B8 (Astra's B7 review) closed three more:
- **Dispatch and left-out columns by heading.** Rej. Trends column P is informational only under a dispatch heading ("Dispatch", "Despatch", "Dispatch Qty"), and column T only under "Rejects left out of the rate…", as the export writes it. Under any other heading ("Additional casting rejections") a figure there is a failed check naming the cell and the heading.
- **Calculated footers are still scanned.** A calculated footer ("Total rejection %") is not read in its counted columns, but a figure on it under a heading the register does not count is a failed check.
- **Scientific notation.** Numeric text such as "1e3" or "2.5E+2" is a figure wherever figures are scanned.
- **Percentages of production.** "Rejection % of production" and similar headings ("% of dispatch", "% on casting") are calculated headings.

Stage B9 (Astra's B8 review) settled three readings:
- **The left-out heading is a whole heading.** Column T is informational only under "Rejects left out of the rate" (optionally "(no production count)"), as the export writes it. A heading that adds another measure ("Rejects left out of the rate + additional casting rejects") is a column the register does not count: a figure under it is a failed check.
- **Merged headings.** A heading merged across columns is read through its anchor cell. A merge kept within dispatch or within the left-out column is that heading ("Total Dispatch Nos." over P, with its figure below, is informational). A merge that spans dispatch or the left-out column together with a counted column, or both of them, is not an informational heading: figures under it are failed checks naming the cell.
- **Stage-sheet footers.** A calculated footer on a stage sheet ("Total rejection %" at the foot of GDC Stage) is skipped like the Rej. Trends footers; a figure to the right of Rej. Qty is still named by its cell.

Stage B10 (Astra's B9 review) settled one more:
- **A merge that may mean two measures is decided first.** A heading merged over a counted column ("Rejection % of production" over P40:R40) is neither informational nor calculated for any column under it: a figure there (23 at P41) is a failed check naming the cell. A merge within one informational column ("Total Dispatch Nos." over O40:P40) stays quiet, and "Rejection % of production" on a single column is still a calculated heading.

Stage B11 (Astra's B10 review) settled one more:
- **A counted column under a percentage heading is named.** A populated counted column whose own heading, merged or not, reads as a calculated figure ("Rejection % of production" merged over P40:R40, with P41 empty and 4 at R41) is a failed check naming the cell, the heading and the merge (*a figure in counted column R under "Rejection % of production" (merged P40:R40)…*): the register cannot tell whether it is a count. "Total Dispatch Nos." merged over O40:P40 with 23 at P41 still agrees, and so does the register's own export. Astra's B10 review asks that the first supervised reconciliation on a plant workbook be checked for exactly this flag before any parallel run.

Stage B12 (Astra's B11 review) settled one more:
- **A counted column must be headed by its own measure.** A populated counted column of Rej. Trends (B GDC production, C CR, G machining production, H MR, K CRAM, R warm-up, S machine setting) is read silently only under a heading that names that measure, on its own column (the export's wording or a plain variant: "GDC Prod.", "WARM UP", "Setting Qty", "MR (Nos.)"). "Total Dispatch Nos." or "Additional casting rejects" typed over R, no heading, a calculated heading, or a heading merged across columns makes each figure a failed check naming the cell and the heading; the all-clear is withheld. Wordings met at the first supervised reconciliation are added after review.

Stage B13 (Astra's B12 review) settled where that heading is read:
- **Only the two heading rows count.** A counted column's heading is read from the two rows directly above the Rej. Trends table (rows 39 and 40 in the export's layout), joined top to bottom, each merge once from its anchor: "Warm-up" in R39 over "Nos." in R40 reads "Warm-up Nos." and agrees. A sheet title or note in any other row (row 1, for example) never names a column, so a counted column with no heading in those two rows is a failed check even under a title that names the measure.

**Register → dashboard.** The plant QM and Management can download the register month as a DPR workbook in this layout. The morning dashboard's *Upload sheets* reads it unchanged (checked with the dashboard v39 synthetic build: every reconciliation check agrees, the daily table carries the register's figures, and the publish completes). Days whose shifts are still open are left blank and are named on the workbook's *Register export* sheet. The administrator can also publish the register month to the app's own Analysis screens and Overview card (dashboard, *Analysis data*, *From the shop-floor register*; dry run first, the same checks as a dataset file).

## Plant questions (unresolved)

1. **Models and dies.** Answered by the die-wise workbook: die = model + cavity no. The November file reads as 17 models and 80 dies (checked privately; the master stays out of Git and is loaded by the administrator). Still open: does a GDC machine always cast the same die, or does the die change between shifts? The register allows a count per die on each machine-shift.
10. **Die-wise GDC columns.** The die-wise sheet says "Crack" where GDC Stage says "CI Ring Crack", and has no Riser Non Filling, Sand Drop or Engraving Not Visible columns. Are those three counted under "Others" in the die-wise sheet? The register keeps the GDC Stage list (25 defects), so the die view can show all 25.
2. **Machine setting.** It is punched in machining (the MR sheet's SETTING column) and booked once, under CR, as the existing app does. Please confirm that no setting rejects are recorded at GDC.
3. **PT and FI.** Is every PT and FI reject a casting defect (CRAM)? The sheets list only casting defects. Do PT or FI ever reject for machining (MR) reasons?
4. **Rework stations.** Is rework punched at one rework bay, or at each stage (RCM, M/C, PT, Final)? The register records the stage on each operation either way.
5. **New Cell & Spl.** Which entries go here, and should they be a separate station or a flag on production?
6. **Production feed.** Which machine counters exist, if any? The floor count always wins; a feed is shown beside it and never added.
7. **Die exposure threshold.** Is 2,000 wheels the right point to stop calling a die rate provisional?
8. **"Others".** The register asks for a remark whenever "Others" is chosen. Should frequent remarks become new options?
9. **Leak re-runs.** A wheel that fails and then passes counts as one failed wheel. Please confirm.
11. **Machines at each station.** The register maps each machine to one station (the GDC casting machines to GDC-CAST, the machining machines to MC-LINE, the leak testers to LEAK). Please confirm the list of machines at each station, and whether any machine moves between stations.
12. **Hindi wording.** The Hindi screens use plain shop-floor Hindi; defect, model, die and machine names stay as on the sheets. Please have an operator and a supervisor read every screen and mark any word they would say differently. B3: every sentence is listed with its Hindi in `docs/register/hindi_review.csv` (columns for the reviewer's OK, wording and comment).
13. **RCM welding in the dashboard.** The DPR workbook's Detailed Rework Data has an RCM (GDC) welding column. The morning dashboard's rework total does not read that column; the register and its reconciliation do. Should the dashboard count it? *Still open at B6 (Astra B3 M5): the morning dashboard still shows the smaller rework total.*
