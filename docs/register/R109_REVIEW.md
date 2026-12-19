# R109 review guide

## Approval movements

Open Plant Head review for the selected period. The baseline remains provisional.
Compare the previous and revised values and check the movement of each measure.
The decision list includes originals approved after the baseline, amendments and
reversals in approval order. It shows the booking and decision numbers, reason,
authorising user number and approval time in UTC. Use the decision number to
trace the movements. Machining and rework appear separately. A decision with no
effect on these measures remains in the decision list.

The reconciliation compares the summed changes with the difference in the
underlying posted quantities. A zero difference means internal arithmetic
agrees. Missing production can still leave a blank rate. Recalculate each
period rate from that period's totals. Do not add or average percentages.
The separate synthetic approval example starts at one MR wheel out of 200
and finishes its first revision at five out of 300. The increase of 1.17
percentage points includes an amended wheel, three newly approved MR wheels
and 100 newly approved gross wheels.

For historical entries, review conflicting zero and positive counts at
machine, production day and shift level. Check all the affected model rows
under Production checks. Missing counts, losses at zero and excess deductions
can also require follow-up. A machine-only zero does not create a model in
either version of the machining workbook. The offline review retains its
duplicate-entry guard and shows conflicts when supplied historical rows.

## Before any supervised check

1. Use the matching tablet and API. A pass requires a consistent result with
   the expected 16 operations and 56 causes, positive daily rows, no missing
   customer, invalid link, unassigned machine, roster or assignment gap.
2. If asked to check the approved rework operations and causes, confirm
   Register:ApprovedMakerFlowPath names a readable regular file, accessible
   to the service account. Check the directory permissions, then compare
   operation points, order and causes with the separately approved revision.
   A missing file, directory in place of a file or unavailable reference
   prevents readiness. Malformed JSON and active configuration errors still
   fail at startup. Never use the working file as its own approval. On Linux
   and Windows the opened file identity is checked to detect hard links.
   Distinct Linux files may differ only by case. Outside those platforms
   keep independent files and verify identity separately.
3. Start a daily workbook at row 2. Generate a larger template with
   `--template-rows N` when needed. Never paste beyond the filtered range.
   The staging tool checks blanks, day, IDs, duplicates and filter bounds.
4. The MR comparison preserves identifiers and recognises contiguous
   additional detail rows, including absolute column references. Unexpected
   or displaced detail rows require review. Check source row numbers and
   totals before accepting any layout revision.

## Plant decisions

- For GDC rework of an earlier casting, which rule applies to the combination
  of cell, machine, model and cavity? The current check uses the booking
  day. Confirm that rule, the original casting day or master validation only.
- Should CRAM join setting and MR in the warning when losses exceed gross
  machining? The current warning uses setting and MR. CRAM remains outside
  the machining MR rate.

Neither question is decided by this round. Earlier outstanding items in
[R108](R108_REVIEW.md) remain open, including access, reporting basis, HOLD,
DPR and physical tablet acceptance. Continue the existing sheets and DPR.
No plant installation, parallel running, live capture or retirement of
existing records is authorised.

## Multi-tab delivery

While a visible shift or handover card has queued entries, the tablet checks
local storage for a completed delivery in another tab. An unreadable queue
does not establish completion. The observer reads state without sending a
booking or closing a shift. With a synthetic static site on loopback, run
`node tools/register/practice/r109-peer.cjs http://127.0.0.1:5487` to test
removal in another tab. The connected B9 handover walkthrough separately
requires exactly one server booking and no premature Close.
