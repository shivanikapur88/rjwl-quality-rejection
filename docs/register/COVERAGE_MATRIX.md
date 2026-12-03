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
| **Cumm rework for mail** and **Dashboard for mail** | Mail summaries | — | Morning screen (no mail) | — | — | — | Calculated | Retired with Rej. Trends |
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
| **Die-wise** (including the corrected layout) | Rejects by die against exposure (wheels cast) | GDC | Period report and die card. Rates under the provisional 2,000 exposure are marked provisional; MR is excluded | die × period | Plant QM | Calculated from the register once dies are recorded (see questions) | `DieRules` unit test |
| **Air-leakage tracker** | Leak runs per wheel | Leak tester | Operator › LEAK: *Leak test* (wheel id, casting date, Pass/Fail) | run | QM | Original. Counted once per wheel by casting date; a wheel fails if any run failed | Walkthrough (3 runs, 2 wheels, 1 failed) |
| **HT WIP** | Stock at heat treatment | HT operator | Operator › GDC-HT: *WIP count* | count × shift | QM | Original (stock, not movement) | Walkthrough (HT 40) |
| **Machining WIP** | Stock at machining | Machining store | Operator › MC-WIP: *WIP count* | count × shift | QM | Original | Walkthrough (MC 25) |
| **WIP reconciliation** | Opening + receipts − issues + returns vs closing | — | Period report (`WipRules.Reconcile`) | area × period | Plant QM | Calculated | `WipRules` unit test |
| **Mappings** (models, dies, machines, defects) | Reference | Administrator | Admin | — | — | Master | Defect catalogue test (169 options, all linked to phenomena) |

## Plant questions (unresolved)

1. **Models and dies.** Every DPR sheet is model-wise, so the register needs the model and die of each production and reject entry. Please supply the model/part master and die master: they are plant data and must be loaded by the plant administrator, not committed. Until then, die-wise and model-wise views cannot come from the register.
2. **Machine setting.** It is punched in machining (the MR sheet's SETTING column) and booked once, under CR, as the existing app does. Please confirm that no setting rejects are recorded at GDC.
3. **PT and FI.** Is every PT and FI reject a casting defect (CRAM)? The sheets list only casting defects. Do PT or FI ever reject for machining (MR) reasons?
4. **Rework stations.** Is rework punched at one rework bay, or at each stage (RCM, M/C, PT, Final)? The register records the stage on each operation either way.
5. **New Cell & Spl.** Which entries go here, and should they be a separate station or a flag on production?
6. **Production feed.** Which machine counters exist, if any? The floor count always wins; a feed is shown beside it and never added.
7. **Die exposure threshold.** Is 2,000 wheels the right point to stop calling a die rate provisional?
8. **"Others".** The register asks for a remark whenever "Others" is chosen. Should frequent remarks become new options?
9. **Leak re-runs.** A wheel that fails and then passes counts as one failed wheel. Please confirm.
