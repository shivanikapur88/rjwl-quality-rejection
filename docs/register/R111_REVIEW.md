# R111 register review

R111 follows [R110](R110_REVIEW.md). No database upgrade or schema change is required. Keep installation, parallel running, live entry and retirement of the existing sheets and DPR on hold. Use synthetic punches only.

## Reconcile production

A positive and zero count on the same machine in the same stage, production day and shift need review even when booked for different models. Compare the machine, model, customer, customer subtotal and casting cavity rows. Check every breakdown using the affected output, including a downstream cavity comparison sourced from casting. A different shift should stay clear. A conflict can coexist with missing output, excess deductions or a pending basis. Review highlighted Excel cells as well as the screen and PDF. Preserve the posted quantities.

For a gross machining count of 200 including four setting wheels and six MR punches, gross rejection is 10. Actual production is 196 and MR remains six. The MR percentage is 3.06%. The balance after setting and MR is 190. Historical net production must not have setting deducted a second time. CRAM remains outside the MR rate.

Under Shift review, open Daily reconciliation and inspect Output exceptions. The list is rebuilt from approved facts in the report selection. It links the original production day, shift and booking to the machine, model, cavity, loss type, quantity and reason. Compare the booking number with the original record. An approved correction replaces the old result. A reversal removes it. A valid count on another day or in another shift cannot clear a missing count for this shift.

The list covers GDC and machining. GDC uses cell, machine, model and cavity. Machining uses machine and model. A machine-only idle zero can explain a loss without supplying model output. Setting usage consumes gross production. If setting exactly exhausts gross, a further MR or CRAM is exceptional. Excess deductions are a separate rate warning. Use the stage tables for downstream coverage. PO uses casting output. PT and FI show machining counts with non-cavity rates pending. Machine links between stages have not been approved. Cavity comparisons use casting production for the same model and cavity within the selected period.

The private browser has its own practice list under Rejection by Stage. Practice entries and illustrative exports are separate. Enter one rejection with no output, then add a matching count. Recheck the list. Try another shift and confirm that the original loss stays on its detection day. No next-day transfer, monthly restatement or change to the official DPR is made.

## Supervised synthetic profile

Set Register:SupervisedTrial explicitly to true only on the isolated synthetic server. It defaults to false to preserve the historical and diagnostic fixtures. The flag requires the register to be enabled, SyntheticData, ConfirmedRules, RequireDailyAssignments, a valid MakerFlowPath and a separate ApprovedMakerFlowPath. Do not enable HistoricalFixture. Use the confirmed two-level, single-wheel, readable-cavity workflow, 366 days, 0/2 month controls and the approved casting cells. Supply the independent reference, active operations, day-specific assignments and ModelCustomers mapping through the authorised configuration process. Restart the synthetic API after changing file inputs. Never point a synthetic profile at plant databases.

At operator Start and before a new operator submission the service checks the requested production day. It uses the same checks as the management diagnostic, including S1 and S2, station rosters at all five stages, customer and cavity coverage, operation and cause order and valid daily links. A failed Start gives trial_not_ready. An unconfirmed send stays eligible for retry. An already recorded request can still be reconciled by its original number. Keep earlier assignments available for offline delivery. Management should inspect both shifts and all exceptions before practice. This does not authenticate a physical device or replace shift-owner sign-off.

## Handover

Use two tabs in a single browser profile. Go to handover with no waiting entries. Add two in the other tab and settle each one separately. Expect 0, 1, 2, 1, 0 on successive checks. The observer checks approximately every four seconds while this card is visible. The browser may throttle background timers. It disables Close on a changed or unreadable queue and defers replacement during a dialog or active send. The existing transactional check at Close remains decisive. A peer refresh cannot send an entry or trigger Close. Verify unreadable storage and recovery as well.

Run from the repository root with the browser test dependencies available.

    node tools/register/practice/r109.cjs
    node tools/register/practice/r111-output.cjs
    node tools/register/practice/r111-peer.cjs http://127.0.0.1:PORT
    node tools/register/practice/r109-peer.cjs http://127.0.0.1:PORT

Use the static wwwroot server for peer checks. On a fresh, seeded local synthetic supervised API with no assignments for the day, run the negative trial test separately.

    node tools/register/practice/r111-trial.cjs http://127.0.0.1:PORT

## Open decisions

* When GDC rework concerns an earlier casting day, should the booking day, casting day or approved master govern the assignment? The existing check uses the booking day.
* Should CRAM be included in the over-gross warning alongside setting and MR? This is separate from the MR calculation.
* Obtain the next-output matching key, idle and setting rules, period boundary treatment, downstream production links and the detailed stage formulas before changing percentages. Confirm selected-period versus casting-cohort reporting.
* Confirm the HOLD time boundary and expiry process, tag reuse, administrative closure, treatment of linked reversals and transfers, reviewer cover and sealed-shift exceptions. Retain Section Incharge confirmation time and maker booking. No release without rejection.
* Obtain the approved access matrix, Plant Head comparison instant, revised blank DPR headings, historical calendar, daily assignment ownership, approved MR row changes and operator acceptance. Keep the master crosswalk and all supplied files private.

Run the basic suite only. Recheck the release-signed tablet clock, offline sync, accessibility, separate builds and multi-device behaviour under supervision before any release decision.

For the positive control, use another fresh synthetic fixture with the same independent operation reference, active S1 and S2, daily casting links covering the whole casting roster, customer labels and usable machines at every station. The standard legacy seed alone has no downstream machines. Provide synthetic machines at PO-INSP, PT-INSP and FI-INSP as well. The test selects the casting cell before the machine and checks the posted tuple against the daily assignment.

    node tools/register/practice/r111-trial.cjs http://127.0.0.1:PORT --ready

## Independent recheck

In one tab keep handover open. In another mark one waiting item refused and then the other. Check that the refusal count and waiting count are separate. When all entries are refused, return to the shift to inspect them. There is no Send now button for refused entries. Close must remain blocked for either kind of entry.

Check the generated synthetic report before packaging. The Hindi check traverses the table headings, nested tables, columns and translated value fields. Process abbreviations and period keys remain unchanged. Warning colours include Source. The daily assignment check rejects stray cells beyond column E and blank gaps within a list. Trailing unused formatted rows can stay.

    node tools/register/practice/r111-hindi.cjs "$OUT/report.json"
    node tools/register/practice/r110-report.cjs "$OUT"
    python tools/register/practice/r104_masters_test.py

## Candidate dates for discussion

Generate a separate example with `python tools/register/practice/approval_example.py Approval-movements.xlsx`. On Candidate days, compare the first subsequent positive actual production for the same model with the first for that model on the original machine. Synthetic booking SYN-001 gives 30 June versus 2 July. Inspect both before deciding how to treat setting-only days, subsequent shifts and month boundaries. This worksheet is illustrative. The connected report retains the original booking and does not select a next date.
