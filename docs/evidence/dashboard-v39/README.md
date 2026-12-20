# Dashboard page v39: Astra's seven corrections to v38

Basis: PR #33, branch `claude/dashboard-v38`, commit `de0628b` (store version 46). Every remote branch was an ancestor of that commit when this work started, so no later work had to be carried over.

This round fixes the seven points Astra raised on v38. Each fix has a synthetic regression that goes through the normal screen or upload path. The new tests (U23–U29, O39–O40) pass on v39. Run against the v38 build with v38's own tables folder and harness, every one of them fails (`results/new_tests_on_v38_build_*.json`). Each failure shows the old result. Following the owner's 3 Dec instruction, only the basic test suite ran, with no mutation run.

**Published on 3 Dec 2026 as store version 47**, with the owner's authorization (`publication_record.json`). Until then the store stayed at version 46. No plant data is in this folder.

**R52 (7 Dec 2026): published as store version 49.** The Fable dashboard QA found WIP partial cells, the tab focus ring and the file-card hover in colours below 4.5:1, and calendar day buttons that read their number and weekday twice. These are fixed in the source and rebuilt (`rj.5edf31d7.css`, `rj-5.0a33ce0b.js`, new `index.html`). The full dashboard suite passed on the synthetic page before publishing: contrast, design, die, load, labels, leak, stray-DOM, overview, mobile, the three upload suites, die/importer/publish-plan cases and the build tests. The stored `index.html` was read back at version 48, equal to the version-47 build, and was then written pinned to 48 together with the two new parts in one atomic batch. The read-back found all seven files with their manifest SHA-256 (`publication_record.json`). A sideways-scroll manager for every wide table was tried and then dropped, because it put scroll shadows behind red figures (contrast) and changed the page after load (stray-DOM check). The three wide tables keep their fixed scroll regions.

| # | Astra (v38) | Fix in v39 | Regression (old result on v38 → v39) |
|---|---|---|---|
| 1 | **A receipt read during a table switch** could say "The dashboard shows this publication for everyone now", because the tables were read once while another publication was switching them. A failed re-read could leave the earlier answer on screen. | The receipt clears its previous answer before every re-read. The answer must be **stable**: the publication record, then all six tables twice, then the record again. If a table or the record changed between the reads, the answer is "changing" (which tables), never "current". A table that cannot be read gives "could not be read (… not readable)". Each answer gives the time it was read. | **U23.** Another session switches the first table the reader read, just after it read it. v38: "shows this publication for everyone now". v39: "The dashboard's tables changed while they were being read (daily) …". A re-read is held, then fails. v38 shows the cached "for everyone now" while it runs. v39 shows "Checking what the dashboard shows now…", then "could not be read (model_stage not readable)". |
| 2 | **The rework date was missing from the register.** Rework on a date with no Rej. Trends row was published without a day. | The workbook is refused, naming the day: "Detailed Rework Data has rework on 30 Sep but Rej. Trends has no row for that day". | **U24.** `norow30.xlsx`. v38: preview "differs", Replace possible. v39: not read, Replace disabled, day named. |
| 3 | **The Runout month total was 0 against daily rows of 464.** | Rework columns are recognised by layout: the causes up to each category's own "Rework Qty" total, then the Bearing Bore U/S, Welding and Runout "Rework Qty" columns. The summary block after them is left out. Each column's daily rows (6–36) must add up to its month total (row 37). A mismatch refuses the workbook and names the cell. A non-integer total is refused too. | **U25.** `runout0.xlsx`. v38: accepted. v39: "Detailed Rework Data!C37 (Runout): the daily rows add up to 464 operations but the month total is 0". |
| 4 | **Register dates out of order.** With the rows for 1 and 30 Sep swapped, the period read "30–1 September". | Register rows are sorted by date before anything is read. | **U26.** `swap.xlsx`. v38: preview, stored daily table and receipt all start at 30 Sep ("Published 30–1 September 2026"). v39: all three read 1–30 Sep in date order, and the publication record's period is "1–30 September 2026". |
| 5 | **Partial machining coverage read "agrees".** A blank machining count counted as 0 in the register total, so equal totals looked confirmed. | Every monthly check has its own coverage. A blank register cell on a day the check covers makes the row **Unconfirmed**: "recorded quantities match; 2 Sep machining count unconfirmed". The same applies to casting, CR, MR, CRAM, warm-up and machine-setting counts. A check that differs names its blank days too. | **U27** (upload preview, two-day synthetic tables in `two_day_tables/`) and **O40** (Data & KPIs, Reconciliation checks). v38: "✓ agrees" / "Matches". v39: "Unconfirmed … recorded quantities match; 2 Sep machining count unconfirmed". |
| 6 | **The CRAM tile stopped at the last assessed day in silence** when a later day had CRAM rejects but no machining count. | A later day whose rejects are known but whose production count is missing is named with its quantity. The tile keeps the earlier assessed rate. | **O39.** 30 Sep: casting a confirmed 0, machining blank, 8 CRAM. v38: "29 Sep: 5.05%". v39: "29 Sep: 5.05% · 30 Sep: 8 CRAM, machining count missing". Overall, CR and MR name nothing, as their counts are present. |
| 7 | **The outcome of a Replace was lost** after a reload, or when the dialog was closed before it was seen. | Every Replace that got past authorization leaves a minimal **outcome** in its owner's private store (`data/users/<id>/upload_outcome`). The outcome holds the attempt, file name, period, time and disposition, never the workbook's contents. Dispositions are published (verified or not), superseded, partial and failed. After a reload, the outcome is shown only to a visit confirmed as its owner with edit permission, as "Your last Replace: …". What the dashboard shows now is read again for it, as in point 1. A visit whose permission cannot be confirmed, or another editor's visit (handover), does not see it and does not delete it. | **U29.** Completed with the dialog open, then reloaded; closed before completion, then reloaded; permission service unavailable (hidden, kept); handover to `u2` (hidden, kept; `u2`'s own fresh page shows nothing); the owner again (shown, "for everyone now"); superseded by another session's switch while the check was being recorded, then reloaded ("stopped … overtaken … not verified"). v38: nothing is stored and nothing is shown after a reload. |

### Also in this round

- **Three separate dates in the preview.** "Reported through 20 Sep · Rej. Trends dated through 30 Sep · last activity 19 Sep." These are the end of the period read, the last dated register row, and the last day with production, rejects or rework.
- **Pre-filled future rows.** Register rows whose counted cells hold only formula results of 0, before the first or after the last day with activity, are pre-filled rather than reported. They are left out and named: "Rej. Trends rows for 21–30 Sep hold only formula results of 0 (pre-filled, not yet reported); they are not included and certify nothing." A formula-zero row inside the reported range stays a confirmed zero (10 Sep in **U28**). v38 read the pre-filled rows as reported zeros, through 30 Sep.

## Older test workbooks

v38's `interim30.xlsx` cleared the 30 Sep rework cells without changing the month totals in row 37, so its daily rows and totals disagreed. v39 refuses such a workbook, which is point 3 working as intended. It was remade with matching totals (`--fix-rework-totals`), as was `end30.xlsx`. With the remade workbooks, U17–U22 pass on v39 unchanged.

## Synthetic workbooks for this round

`make_synthetic_workbook.py` (in `docs/evidence/dashboard-v23/tools/`) builds them from the synthetic page tables, and `tools/patch_workbook.py` (new) edits them. All numbers are invented.

| Workbook | Made with |
|---|---|
| `partial_mc.xlsx` | `make_synthetic_workbook.py two_day_tables partial_mc.xlsx --blank mshop_production:2` |
| `end30.xlsx` | v38's options, then `patch_workbook.py --fix-rework-totals` |
| `interim30.xlsx` | v38's options, then `patch_workbook.py --fix-rework-totals` |
| `norow30.xlsx` | `--drop-register-day 30 --clear-stage-day 30`, then `patch_workbook.py --cells "Detailed Rework Data!C35=4" --fix-rework-totals` |
| `runout0.xlsx` | the full synthetic month, then `patch_workbook.py --cells "Detailed Rework Data!C6=200;…C7=264;C8…C36 blank;…C37=0"` |
| `swap.xlsx` | the full synthetic month, then `patch_workbook.py --swap-register-days 1,30` |
| `prefilled.xlsx` | the full synthetic month, then `patch_workbook.py --formula-zero-days 21-30,10` (counted cells become formulas whose saved value is 0; that day's stage-sheet quantities and rework are emptied; totals are fixed) |

## The plant workbook (private check, no figures here)

The November workbook was read privately with the v38 and v39 pages. Only "identical" or "differs" was printed, never a figure. The six tables, the reader's problems, the month rates and the reconciliation checks are **identical** between v38 and v39. v39 adds only the two new lists (pre-filled rows and empty rows after the last activity). The workbook reads as 1–30 Nov with no page error. Its formula-zero rows on 8–9 Nov fall inside the reported range, so they stay confirmed zeros. Its rework summary block after the Runout total is left out by layout, as before.

## Checks (basic suite)

| Suite | Result |
|---|---|
| New: upload U23–U29, overview O39–O40 (`harness/v39upload.js`, `harness/v39overview.js`) | pass |
| The new tests on the v38 build (its own tables folder and harness) | U23–U29 and O39–O40 all fail, each with the old result described above |
| Overview O1–O38, upload U1–U13, U14–U16 and U17–U22, die card G1–G49, load L1–L17 | pass (U4 and reader W4c with the harness changes below) |
| Die importer (41), WIP importer (38), builder, verifier (9) | pass; the build reproduces byte for byte |
| Contrast | 0 of 17,382 below the minimums |
| Phone and tablet, 10 profiles | pass |
| One-writer, design, labels, leak, reader, Replace | pass (Replace R1, R4, R5, R9 differ from the v25 record in the message text only, as since v38) |
| Mutation | not run (owner, 3 Dec: basic tests only) |

### Older tests changed in this round

- **U4 (`harness/v31upload.js`).** The mock store returns a sequence of editor ids, one per call. v39 asks once more, at page load, to restore the owner's outcome (point 7), and that call used up the first id. The test therefore never saw the editor change. The sequence now starts when the workbook is chosen, so the test again checks that a change of editor during the read discards the workbook. The changed test passes on v38 too.
- **Reader W2, W4a, W4b, W4c (`harness/v23reader.js`).** These v23 workbooks drop the 2 Sep register row but keep that day's rework, so v39 also names the rework day (point 2). W4c was read as "differs" before and is now refused for that reason only. Its assertion still requires that the note in PT column AC is **not** stage activity: PT is never named. The changed test passes on v38 too.

**Still manual:** the populated dialog on a real iPhone and a real Android phone. Only Chromium is available here.

## Publication

Page only, as store version 47 (`publication_record.json`), authorized by the owner on 3 Dec 2026. Before writing, the stored `index.html` was read back at version 46 and found equal to the v38 build. Then three new parts and `index.html` pinned to version 46 were written in one atomic batch. The read-back afterwards found all seven files of `build/` in the store with their SHA-256. The die datasets are unchanged at version 7. Astra has not yet reviewed v39.
