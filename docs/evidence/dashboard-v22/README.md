# Dashboard page v22 (store version 24)

Astra's review of dashboard v21 (PR #16, head `74111bc`), 1 Dec 2026. Each reproduction below is now a test. Synthetic data only in this folder.

## Findings fixed

| Astra | Fix | Test |
|---|---|---|
| **High.** A retry can roll back a newer publication | Before writing anything, a retry reads all six tables back. Each one must be exactly as in the job's snapshot (same file, revision and description) or be this job's own write. Otherwise another editor has published since. The old job then ends without changing anything, says so, disables Replace, and asks for the workbook to be chosen again. After a rollback, each table is read back and named as **previous**, **this workbook**, **another publication** or **could not be read**. "The dashboard still shows the previous data" appears only when every table reads back as previous. | `v22replace.js` R8 (Astra's sequence: A fails and cannot delete its table; B publishes and verifies; A retries into an interrupted switch → A stops, B's six tables and record unchanged) |
| **High.** A missing register date silently removes that day's stage defects | Each stage sheet's day blocks are now scanned for every day of the month, whether or not the register has that day. Stage activity on a day with no register row refuses the workbook. The message names the date and the sheets. | `v22reader.js` W2 (2 Sep removed from Rej. Trends → "GDC Stage, Machine shop MR, … have entries on 2 Sep but Rej. Trends has no row for that day") |
| **High.** "Verified" survives an incomplete audit or an unavailable table | The writer compares the whole stored audit record on read-back: tables, counts, title status, differences and verdict. Readers count a record as complete only when it is consistent: every declared file read back, title confirmed, and the table list matching its count. Readers also check the tables the publication **declared**: a declared table that is unavailable, or carries another revision, shows a banner. Data & KPIs reports "When published" and "Now" separately. Older five-table publications without a record behave as before. | R9 (stored audit says 0 files and no title → not verified), R10a (declared `defect_daily` unavailable → banner, "Now: defect_daily not available"), R10b (complete with inconsistent counts → banner), R10c (legacy five tables → no banner) |
| **High.** The calendar turns an unknown into a reassuring zero | The reader keeps a blank counted register cell blank, so it is published as an empty cell. A typed 0 or a dash is still a confirmed nil. The no-casting convention needs a **confirmed** 0 GDC production. A blank numerator or denominator gives an "Unknown" calendar cell naming the blank input. The day table says "blank", and the trend line has a gap on that day. | `v22reader.js` W3 (blank GDC production on 5 Sep and blank CRAM on 8 Sep: "missing (GDC production blank)" and "missing (CRAM rejects blank)", trend values null); `screenshots/blank_*` |
| **High.** A test in the following month changes the casting cohort | The cohort month (most wheels cast in the tracker's casting counts) is kept apart from the last test date. Headings read "wheels cast in September · tested through 1 Oct". Points, die totals and denominators stay on the cohort. | `v22leak.js` L8 |
| **Medium.** Coverage fails at both ends | Every day of a follow-up window is checked, including days before the first record. Run confirmations count without any failure rows: clean runs and wheels tested are listed immediately. With no failure recorded, the lag is not measured, and the page says that no casting-date rate is available yet. A plant failure count that differs from the tracker is named. Rates are labelled "provisional failures per wheel cast" (test activity on record does not prove every wheel was tested). | L9 (first record 5 Sep → casting 2 Sep has no rate), L10 (clean runs only → "Confirmed runs with no failure: 2–3 Sep · 1,250 wheels…", "lag is not measured") |
| **Medium.** Chart labels depend on font metrics | Line spacing and collision boxes use the font's measured ascent and descent, taken from the canvas font metrics, i.e. the box SVG's getBBox reports. This replaces the fixed 14 px. The label suite's overlap test is strict (more than 0.5 px of shared area fails). It runs under four fonts and records the browser, font and metrics. | `v22labels.js`: 35 renders × 4 fonts (page default Inter: line height 16 px; DejaVu Sans; Liberation Serif; monospace): 0 clipped, 0 overlapping, 0 crossing |

Astra also noted that R0 compared only five tables. R0 now compares all six: the workbook generator writes warm-up per model and day, so `model_stage` matches too.

## Checks (synthetic September 2026)

| Suite | Result |
|---|---|
| Replace R0–R10 (`v22replace.js`) | all as intended; `results/replace_result.json` |
| Reader W1–W3 (`v22reader.js`) | ok; `results/reader_result.json` |
| Leak L1–L10 (`v22leak.js`) | ok; `results/leak_result.json` |
| Labels, 4 fonts (`v22labels.js`) | ok; `results/labels_result.json` (browser and font metrics recorded) |
| Page load, 1366 / 390 px, synthetic and blank-cell variants (`v21quick.js`) | no errors, no sideways scroll |
| Mutation check (`tools/mutation_check.py`) | **21 / 21 mutants detected** (10 for the v21 fixes, 11 for v22). The unmutated page passes all four suites. The reader-page suites now build from the page under test (in the first run three mutants escaped because those suites rebuilt from the unmutated page; fixed and rerun). |
| Local only, not in Git | v22 reader on the November workbook: accepted, 13 checks, 2 differ, no blank counted cell, six tables; published November tables render without errors |

## Not changed

Data on the dashboard. The current November publication has no read-back on record (published before `dash/publication` existed). Official figures need an editor's **Upload sheets → Replace** with the final workbook, and an independent check of the six tables, their revision and both accepted CR differences. Leakage needs its own sign-off once the plant answers on 7–9 and 24–30 Nov.
