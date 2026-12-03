# Dashboard page v35: Astra's review of v33

Astra reviewed PR #28 at `97b7739`. Her verdict:
- **Use** v33 for supervised November die reviews.
- **Use** the Overview in the morning meeting, with a register cross-check on incomplete dates.
- **Hold** routine use of the shared Upload sheets workflow.

The original v32 reproductions pass. She found three High and two Medium defects in adjacent cases, and a blind spot in the mobile audit. All are fixed here, each with a test on synthetic data that fails on the v34 build and passes on v35 (`results/new_tests_on_v34_build_*.json`). No plant data is in this folder.

## Astra's findings

| Astra | Fix | Test |
|---|---|---|
| **High. A second opening inherited the first opening's identity check.** Reopen with the identity answer held, close, reopen: the first visit's late answer restored the second visit; only one identity request ran. | **Every opening runs its own identity and permission check.** An answer counts only for the visit that asked; closing the dialog ends the visit. | U10: two identity requests; the second visit stays masked when the first answer arrives, and is restored only by its own answer |
| **High. An unavailable permission service left the workbook visible.** A service error at Replace took the ordinary failure path: preview, job and Replace kept. | **Replace's authorization runs with the workbook masked** ("Checking editor and permission…"). A permission check that fails or cannot answer **discards the workbook** like a refusal ("Your edit permission could not be confirmed…"). Only failures after authorization keep the preview for a retry. | U11: masked while permission is answered; on a service error nothing of the workbook stays, nothing is uploaded |
| **High. Missing casting production could still give a false all-clear.** 2% on 1 Sep, 20 rejects and a blank GDC count on 2 Sep: "Every casting day was within the 5% target (1 of 1)". | A day with rejects recorded and a blank casting count is its own category. The headline gives the confirmed days, then "Casting production is missing for 2 Sep; 20 rejects were recorded." No all-clear is given while such a day is open; with every count blank, the headline says production is missing, not "No casting day yet". | O18 |
| **Medium. The stopped-day mark and note could contradict the register.** GDC 0 with machining blank was marked as a stopped day; with both 0 and MR blank, the tooltip excluded the rejects but the note said "included in the month". | The square needs **both production counts an explicit 0**. The note uses the **same monthly-inclusion flag** as the tooltip and text alternative: "□ Rejects booked with no production and a register input blank, so not in the month's total (…)". | O19 (both of Astra's cases) |
| **Medium. Rounding could overstate a lower bound or hide a proven miss.** 52 of 1,001 read "at least 5.2%"; 501 of 10,000 read "at least 5.0%". | The incomplete day is compared **unrounded** and stated **in counts**: "The incomplete day, 5 Sep, is already above the 5% target: at least 52 of 1,001 cast rejected." | O20 (both cases); O13 updated |
| **Mobile blind spot. A populated dialog was never exercised.** | Audit check **M8** opens the dialog with a checked synthetic workbook (13 checks, with differences) on all ten profiles. It checks that the confirmation and both footer buttons can be reached by scrolling and by keyboard, and that after rotating with the dialog open it still fits and its footer can be reached. M8 found two real defects, both fixed: <ul><li>the sticky footer sat 22 px below the dialog's edge, leaving Replace and Close half cut off;</li><li>the confirmation row was 24–42 px tall on touch screens, now 44 px.</li></ul> | M8, all ten profiles (it failed on all ten against the v34 layout) |

**Not covered here:** real iOS Safari and Android Chrome. Only Chromium is available in this environment, so the device emulation is Chromium's. Before routine use of Upload sheets, an editor should run the populated dialog once on a real iPhone and a real Android phone: scroll, rotate, tick the confirmation, reach Replace.

## Publication

Page only, as store version 41, then version 42 (`publication_record.json`). Version 42 shows the month's Overall in the daily chart's key with two decimals, as in the header ("Month 7.85%", not "7.9%"); O3 checks they match. The die datasets are unchanged at version 7.

## Checks

| Suite | Result |
|---|---|
| Overview O1–O20, upload U1–U11, die card G1–G49, load L1–L17 | pass |
| Die importer (41), WIP importer (38), builder B1–B18, verifier (9) | pass; the build reproduces byte for byte |
| Contrast | 0 of 17,372 below the minimums |
| Phone and tablet, 10 profiles, with the populated dialog (M8) | pass |
| One-writer, design, labels, leak, reader, Replace | pass |
| Mutation | Not run each round from v35 on, at the owner's instruction (3 Dec). The run started on the v35 build was stopped after 58 mutants, all detected (`results/mutation_result.json`). |
| Clean clone | `results/clean_clone.txt` |
