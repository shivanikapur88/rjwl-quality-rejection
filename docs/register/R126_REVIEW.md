# R126 review guide

Use synthetic data only. The register stays disabled in the release, with two approval levels. Plant installation, parallel running, live capture and retirement of the sheets and DPR remain on hold. No plant rule changes in this round.

R126 corrects the findings of the independent review of R125 that need no private file. Each one was reproduced on R125 first.

## The findings

| No. | On R125 | In R126 |
|---|---|---|
| M1 | Approving a change to a rework booking while makers saved could be refused with "somebody else is working on this" (`409 concurrent_change`). Seen once in 40 approvals with snapshot reading off | The approval locks the booking it decides and nothing else. 80 of 80 approvals and all 261 saves beside them were accepted |
| M1, also found here | The PASS or FAIL of a rework had the same fault, once in 40 with snapshot reading **on** | The same correction. 160 of 160 results and all 560 saves beside them were accepted |
| M1, also found here | The approval of a changed leak test checked the month before it waited for the wheel, so a change was approved into a month that became final during the wait | The month is checked again after the wait |
| M2 | A reject on a day without a count was left out of the analysis rate, and the summary said "Clear" | "Exceptions" says "Review required". "Data completeness" has the line "Production on reject days". "Rejects on days without a count" names each booking |
| L1 | A stage, model, customer or machine row could say "Recorded" for the same case | It says "No count on some days", at all five stages |
| G2 | Nothing compared a private review page with the plant's lists | `private_package_check.py` finds missing, extra, renamed, reordered and repeated entries. It has been tested on invented lists only |

No formula and no rate changed. The reviewer's G1, the machine at the later stages, is a question for the plant: see decision 30 below.

## What each decision locks

| Action | Lock on the database | Reason |
|---|---|---|
| Approve a change to rework, a rejection or a leak test. PASS or FAIL of a rework | The booking and its corrections; for a leak test the wheels too | They met the makers' saves |
| Everything else, for example group decisions, single approvals of a new booking, HOLD closing and station set-up | As in R125 | No refusal in 160 group decisions on R125, nor in 80 on R126. Where the wider lock is used it stays until there is a reason and evidence to replace it |

The narrower lock must not weaken a rule. Each of these is tested with snapshot reading on and off, with the second person arriving at the worst moment.

| No. | Rule | Result |
|---|---|---|
| 1 | No second leak test after a FAIL, also when the FAIL is moved to another wheel | Holds |
| 2 | A change of wheel number: the old and the new wheel are both judged | Holds |
| 3 | An approval is judged on the booking in force at that moment | Holds |
| 4 | A booking reversed in between gets no result | Holds |
| 5 | A month that becomes final during the wait refuses the approval | Holds |
| 6 | A HOLD that closes and a tag used again during an approval: one owner | Holds |
| 7 | Two HODs approve the same change: one approval is kept | Holds |
| 8 | PASS or FAIL belongs to the version of the booking in force | Holds |

Tests: `R126_M1_a_decision_never_stops_somebody_else_from_saving` and `R126_M1_every_rule_the_wider_lock_protected_still_holds`. The first fails when the old lock is put back.

One of the two complete SQL runs now has snapshot reading off, which is SQL Server's own default. An older test, `R59_Q1`, needs it on and now makes its database that way. Its new counterpart, `R126_Q1`, shows what happens with it off: a review page waits for a change that is being written, shows it, and the answer for the next page names it once more. The screen leaves it out, because it already shows that version. Nothing is missed. This code did not change in this round.

## Compare a private page with the plant's lists

    python tools/register/practice/private_package_check.py PAGE.html REFERENCE.xlsx RESULT.xlsx

Run it outside Git, on authorised files only. The screen shows counts. The names are in the result file, and the tool refuses to write it inside a source folder. A name with an addition, for example in brackets, is another name. Two spellings are shown side by side and never joined. See the [practice guide](../../tools/register/practice/README.md).

## Install

Replace the application and the tablet files. No database script is new. See [INSTALL.md](INSTALL.md). The checks run as in [R125_REVIEW.md](R125_REVIEW.md).

## Still open

* The 29 decisions of R125, and one more: **30, does the maker choose a machine at Post Operations, Pre-Treatment and Final Inspection?** Today the confirmed rules require it. All are in [R126_TRACEABILITY.md](R126_TRACEABILITY.md).
* Whether a defect with an addition in its name is the same defect as the one without. This belongs to decision 24. The register keeps both apart.
* The comparison of the real private page with the plant's current lists: models and cavities, rework operations and causes, and their order. The files were not available.
* Physical tablets, printers and barcodes.
