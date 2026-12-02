# Dashboard page v31: Astra's review of v30

Astra reviewed PR #25 at `eb18069` and rebuilt the page byte for byte, using only generated September data.

Her verdict:
- **Use** v30 for a facilitated morning meeting and a supervised November die review.
- **Hold** routine imports.

On the complete synthetic month, the figures reconciled to the wheel, and the die chart correctly told a high reject count from a high rejection rate. She found four High, three Medium and two Low findings. All are fixed here, with tests. Every reproduction below is a test on synthetic data; no plant data is in this folder.

## Astra's findings

| Astra | Fix | Test |
|---|---|---|
| **H1. The Overview gave two answers for one month.** MR blanked on a no-casting day: Overall kept 3,748, the booked chart showed 3,832, and the tooltip said the 84 rejects were "included". Stage-sheet casting raised by 100: 3,937 in the bars against 3,839 in the caption, and shares of 102.55%. | The breakdown now uses **exactly the dates the month's Overall uses** (all four register inputs present), so its bars add up to the Overall figure on the hero line. <ul><li>Its parts are summed day by day on those dates: casting defects from the GDC stage sheet, and warm-up, machine setting, MR and CRAM from the register. The caption says so.</li><li>Rejects on dates with a blank input are named apart ("Not in this total: N rejects recorded on …").</li><li>If the parts exceed the register's CR, **CR's split is withheld**: CR is shown whole, the caption gives both figures and the difference, and the shares still add up to 100%.</li><li>A no-casting day with a blank input is no longer "included" or 0%. Its tooltip and the note say its rejects are not in the month's total.</li></ul> | O1 (recomputed on the Overall dates, equal to Overall), O7 (Astra's 13 Sep case), O8 (her +100 case) |
| **H2. Sums could not see a swapped figure or a renamed defect.** S1 and S25 production swapped: every control agreed, and S1 moved from 5.96% to 10.59%. A Crack detail renamed: the new name entered the Pareto. | The importer writes a **content digest of each table** on every totals row (`table_digest`, `defect_digest`). It is SHA-256 over the values as written: one line per row, fields joined by U+001F, lines sorted. The page recomputes both from the rows it loaded. A totals table that does not match is not shown; a defect list that does not match withholds "Top defects". The sum checks stay, to explain discrepancies. | G44 (Astra's swap), G45 (her rename); every accepted die case recomputes both digests independently |
| **H3. Two importer options together erased a real casting defect.** With `--blank-as-zero` and `--casting-from-columns`, a blanked casting figure of 9 was imported as 45 casting rejects instead of 54. | A block whose blanks were read as 0 must equal **its own Total**, whatever override is given. A mismatch refuses the import and leaves `CURRENT` untouched. (The November import used neither the override nor a casting fill.) | die case `castmiss` |
| **H4. A re-mount could expose an earlier editor's preview and confirmation.** | <ul><li>The upload state belongs to **one mount**: the chosen workbook, its preview and the ticked confirmations are never carried into the next mount.</li><li>A permission answer applies only to the button of the mount that asked; an earlier mount's late answer does nothing.</li><li>The workbook records who checked it, and Replace refuses if the editor has changed ("choose it again and confirm").</li></ul> | U1 (Astra's case: a late editor answer after a re-mount for a viewer), U2, U3; all three fail on the v30 page |
| **M1. Argument order changed which output folder was checked.** | The positional arguments are parsed once, and the test-list check uses the output folder the import actually writes to. | die case `argorder` (both orders) |
| **M2. A missing register date was drawn as a continuous line.** | Every calendar date goes to the line, so a date without a register row breaks it. The note names the date, and the chart's accessible summary counts it. | O9 |
| **M3. A fully withheld model read "No defects recorded".** | The model mix says how many dies it covers ("Model mix withheld · 0 of 2 dies reconciled"; "4 of 6 dies reconciled" in the heading when some pass), and its bar titles name that population. | G46 |
| **L1. Changing model could keep the previous model's die.** | The chosen die is remembered per model. A model opened for the first time starts on its die with the most rejected wheels. | G47 |
| **L2. A producing die with all-zero stages passed with a blank Overall.** | A reported stage needs its Overall Rejection, even when every figure in it is 0. | die case `zeroverall` |

**One more fix, found by the new tests.** When the only blank day was a no-casting day, the daily note left a dangling "A gap is a day with a blank register input." with no dates. Fixed (O7 checks the note).

**Found in the live check.** The dashboard's own check of the published v30 page flagged the defect-by-day note. It named the source `defect_daily`, a table the page creates on its first Replace, which has not happened yet for November. The note, which also reads `model_defect`, now names that source. Only `index.html` changed (store version 35).

**Found in the test runner.** The die-case runner's `lock` case failed on re-runs in a reused work folder. A ready marker left by an earlier run let the second import start before the first held the lock. The runner now clears it; three re-runs in the same folder pass.

## The plant's November tables

The corrected die-wise sheet was re-imported with the v31 importer: layout v2, `--blank-as-zero` for the two rows the owner confirmed, strict. The figures are identical to the published version 5 (66 dies, 253 checks); the tables now carry both digests.

## Publication

Store version 34:
1. The die tables with digests were published (datasets version 6). The v30 page ignores the extra columns, so it kept working in between.
2. The three changed parts were written and read back.
3. `index.html` was written last, pinned.

Store version 35 then replaced `index.html` only (the note above). `tools/check_publish_plan.py` verified all seven files each time (`publication_record.json`).

## Checks

| Suite | Result |
|---|---|
| Overview O1–O9, die card G1–G47, upload U1–U3, load L1–L17 | pass |
| Die importer (40 cases), WIP importer (38), builder B1–B18, verifier (9) | pass |
| Contrast | 0 of 17,132 below the minimums |
| One-writer check | 246 mouse + 254 keyboard actions |
| Design, labels, leak, reader, Replace | pass; Replace identical to v25 |
| Mutation | **178 / 178** on the first run |

See `results/` and `../../TEST_EVIDENCE.md` §47.
