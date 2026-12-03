# Dashboard page v23 (store version 25)

Astra's review of v22 (PR #17, head `1229c9a`), 1 Dec 2026. Every reproduction is a test. Synthetic data only in this folder.

## A limit of the store, stated first

The shared dashboard's store has **no conditional writes and no transactions**: `set`, `update` and `delete` are last-writer-wins. The only coordination it offers is the cooperative lease (`acquire`). Astra asked for writes the store applies "only if the pointer still has A's expected revision". The store cannot do that, so v23 does the nearest equivalent:

* **Fence.** Immediately before every write (publication, undo, record), the page renews the lease and reads the target again. It writes only while the table is still as in its snapshot or is its own write. Otherwise it stops at once.
* **Detect.** After stopping, it reads every table back and reports the state of each table: previous, this workbook, another publication or could not be read.

What the fence cannot stop is a write the page had already sent before another editor began. When such a write lands late, it is detected, reported as "the dashboard mixes two publications", and readers get the mixed-publication banner. R11 tests exactly this: of A's six undo writes, only the one already in flight lands, and B's other five tables and B's record survive. Removing that last case completely needs conditional writes in the store; I have not asked for that.

## Findings fixed

| Astra | Fix | Test |
|---|---|---|
| **High.** A delayed rollback can erase a newer verified publication | Each undo step renews the lease, re-reads the table, and restores or deletes only while the table is still this job's write. Another publication, or a lost lease, stops the undo. The final state is read back and reported. | R11 (Astra's sequence, the first undo write in flight): only that write lands; the other four tables, B's `defect_daily` and B's record survive; A reports "mixes two publications". R11b (paused just before the undo write): all six of B's tables and B's record survive. |
| **High.** A delayed verifier can certify the wrong publication | After reading its files back, the page renews the lease and checks that all six tables are still its own. Before writing its record, it checks the tables again and checks that the stored record is still the one from its snapshot. After writing, it checks the tables once more. Any change → "superseded", not verified, and no record is written over B's. | R12 (paused during the file read-back), R12b (paused just before the record write): B's tables and record unchanged, A "superseded" |
| **High.** Blank inputs still produce a month rate; an "exact" CR on an assumed 0 | Month rates (KPI tiles, target bars, upload preview) are **withheld** when any day has a blank input for that department. The matched-days rate and the quantities it leaves out are shown instead ("Incomplete: blank input on 5, 8 Sep · matched days 7.45%, leaves out … rejects"). A blank warm-up or setting cell leaves CR **unresolved**: the register value is kept and the day is named. An all-blank register row is unknown ("register row blank"). A confirmed 0 casting still follows the plant rule. | W5 (blank warm-up on 16 Sep → unresolved; all-blank 21 Sep → unknown), W6 (Overall/CR/CRAM withheld with matched-days rate; MR kept; preview says "— (incomplete; matched days …)") |
| **High.** The missing-day scan drops evidence outside its row shape | The scan reads each sheet's real quantity columns: production, warm-up, every headed defect or SETTING column, and the Rej. Qty total. Notes elsewhere are ignored. Rows without a model are scanned too, and named as quantities with no model. New row rule: every stage row's Rej. Qty must equal its defects (on GDC Stage, defects + warm-up). This held on every row of the November workbook (checked locally), and it refuses a total-only row on any day. | W4a (no-model PT quantities → refused, `PT!E44` named), W4b (total-only GDC row on the missing day → refused), W4c (a note in PT column AC → accepted), W4d (total-only row on a register day → refused) |
| **High.** A two-month tracker labels failures with the wrong month | The cohort is **selected**: it is the dashboard's month (the register period) whenever the tracker has wheels cast in it. Failures, die totals and denominators are counted from the test rows of that month. On November these equal the tracker's own totals per die (checked locally). Failures with no die keep their own bar. | L11 (August with the larger volume, all failures September-cast → "cast in September"; doubling August changes nothing) |
| **Medium.** A disputed test day reads as clean and plots 0 | "Clean" needs an explicit 0 that agrees with the tracker. A plant count that differs from the tracker shows as "Run confirmed, failures unresolved", and that test day counts as unknown, so the casting dates it serves get no rate. A run without a count is listed as such. With no failure records, the page says the lag "cannot be measured from the tracker". | L12 (2 reported failures vs none in the tracker on 24 Sep → disputed, casting 21 Sep no rate; an agreeing 0 on 25 Sep → clean) |
| **Medium.** Readers endorse an inconsistent audit | A record counts only if it names exactly the six tables (distinct, none missing), with the right count, all files read back, `records_read_back === true` and the title confirmed. Data & KPIs lists each problem. Legacy publications without a record behave as before. | R10d (daily twice, defect_daily missing, records not read back → banner, "a table listed twice; defect_daily not listed; records not read back") |

## Checks (synthetic September 2026)

| Suite | Result |
|---|---|
| Replace R0–R12b (`v23replace.js`) | as intended (`results/replace_result.json`) |
| Reader W1–W6 (`v23reader.js`, workbook variants from `tools/make_synthetic_workbook.py`) | ok |
| Leak L1–L12 (`v23leak.js`) | ok |
| Labels, 4 fonts, strict (`v22labels.js`) | 140 renders, 0 fails |
| Page load, 1366 / 390 px, synthetic and blank-cell variants | no errors, no sideways scroll |
| Mutation check (`tools/mutation_check.py`) | **32 / 32 mutants detected**: 21 for the v21–v22 fixes and 11 for v23. The unmutated page passes all four suites. A first run caught 27: two mutants were already stopped by a second guard (now each test also checks which guard fired), one mutant was weaker than the v22 code it imitated, and two fixes lacked a dedicated case. Astra's exact CR case (W5b) and a damaged table list alone (R10e) were added. |
| Local only, not in Git | the v23 reader on the November workbook: accepted (row-total rule holds on every row), 13 checks, 2 differ, no blank cell; the published November tables render without errors |

## Unchanged

No data was written. Official November figures still need an editor's **Upload sheets → Replace** with the final workbook, and an independent check of the six tables under one revision and of both accepted CR differences. Leakage needs its own sign-off once the plant answers on 7–9 and 24–30 Nov.
