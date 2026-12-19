# R112 register review

R112 applies five plant answers to the R111 clarification list. The codes are the clarification items (C6, D10, B6, D11, A3). The plant's reply, machine master and staff details stay outside Git. All tests and examples use synthetic data only.

## Confirmed rules

| Item | Rule now in force with `Register:ConfirmedRules` |
|---|---|
| C6 | PT and FI rejection percentages use machining actual production, excluding setting, as the denominator. |
| D10 | The Plant Head comparison is taken at the start of the production day (06:00 plant time). |
| B6 | A HOLD closes automatically when its rejection booking is approved. |
| D11 | A rejection saved offline before its shift closed is still booked against the day and shift it was found, even if it reaches the server after the close. |
| A3 | The Section Incharge updates the daily allocation between 09:00 and 10:00. Until then, the previous day's allocation is accepted. |

## C6: PT and FI percentages

* The rate is stage rejects ÷ (machining gross − setting) over the selected period. Example: 200 gross, 4 setting and 2 PT rejects give 2 ÷ 196 = 1.02%. Machining MR does not reduce the PT and FI denominator. It is a period comparison. It is not matched to a cohort, so the rows are marked **Period comparison**.
* Setting is deducted once. A historical net figure is not reduced again.
* If gross and net basis are mixed in the period, the rate is blank and the row reads **Mixed basis**. A missing count and a zero count stay distinct. Rejects above the actual production read **Check deductions**, and so does setting above the machining count (there is then no actual production to divide by). **Conflicting counts** still comes only from a zero and a positive count for the same machine.
* Rows for individual machines still read **Mapping pending**. The plant has not yet linked downstream rejects to machining machines (A2 remains open).
* In the report definitions, the PT and FI denominator now reads "MC actual production excluding setting".
* The practice kit deducts setting the same way.

## D10: Plant Head baseline

* The baseline was already calculated at the start of the production day. It is now labelled **Confirmed** and "Start of the production day", in place of "Awaiting confirmation".
* The Machining MR section is renamed "Machining MR • production-day baseline". Hindi labels are updated.

## B6: HOLD closure on approval

Closure happens only when all of these hold:

* the plant-confirmed rules are on;
* the approved entry is an original rejection (not a correction or reversal) that carries a HOLD tag;
* exactly one open HOLD in that shop has that tag, with the cavity already confirmed;
* the booking passes the same match as the manual **Close HOLD**: station, day and shift, model, cavity, machine, quantity 1, and the tag has not been used before.

Behaviour:

* The closure records the approver, the booking and the version in force. It is audited as `REGISTER_HOLD_CLOSED_ON_APPROVAL`.
* It runs after the approval is saved, in its own transaction. If it cannot complete, the approval still stands and is answered OK, the HOLD stays open, and the Quality Manager closes it manually as before. This includes the case where another request holds the HOLD's lock for longer than the 10-second wait (for example a manual close or a correction at the same moment).
* A returned booking leaves the HOLD open.
* If a Quality Manager presses Close HOLD for the same booking after the automatic closure, they get OK, not a conflict.

## D11: rejections received after shift close

A rejection delivered after its shift was closed is accepted only when all of these hold:

* the shift's status is **Closed**. "Not worked" is excluded;
* it was queued on the tablet with its save time and the tablet capture stamp that the offline rules already require;
* it was saved before the close and no later than the server clock;
* the shift calendar puts the save time in the entry's own day and shift;
* the save time falls inside the stint the entry names, before that stint ended or was handed over, whichever came first.

Everything else is still refused with `shift_closed`, as before. That covers a live punch, production counts, corrections, a save after the close, and a save before the stint began.

Once accepted:

* The entry is reviewed and approved like any other. The shift stays closed.
* The month lock and rebooking into a closed shift are unchanged.
* The management report lists these entries under **Open review → Received after shift close**, with columns Day, Shift, Station, Received IST, Status and Booking.

## A3: daily allocation deadline

* Before 10:00 plant time on a production day, GDC entries are checked against both that day's allocation and the previous day's. From 10:00, only that day's allocation applies.
* The same window applies to the readiness check and to the allocation the tablet receives in its context.
* An entry is judged when it is received. A live punch uses the server time. A rejection held on the tablet uses its save time, under the same conditions D11 already trusts for it (queued, naming its stint, with a capture stamp no later than the save). A rejection saved at 09:40 under yesterday's allocation and delivered at 10:05 is therefore accepted. A punch made after 10:00, live or saved offline, needs that day's allocation.
* Original entries are not rechecked against the allocation at approval, so an entry accepted at 09:30 stays valid after 10:00. An amendment is rechecked against the allocation in force when its version was written.
* The carry is a plain union until the deadline. Two consequences need the plant's view (see Still open):
  * if the Section Incharge publishes a changed allocation before 10:00, the previous day's rows are still accepted until 10:00;
  * only the previous calendar day is carried. After a non-working day there is nothing to carry, so GDC entries wait for that day's allocation.
* A tablet that loaded its context before 10:00 keeps offering the carried rows until it refreshes. The server then refuses them with the allocation message.
* Set a different deadline with `Register:DailyAssignmentBy` (HH:mm, plant time). An invalid value stops the API at startup. If it is blank, the deadline is 10:00. Without the confirmed rules, nothing is carried over.

## Checks

The basic suite was run, with no mutation run:

    dotnet test --project src/Quality.Tests.Unit
    dotnet test --project src/Quality.Tests.Integration    # needs QR_TEST_SQL
    node tools/register/i18n_check.js
    node tools/register/practice/r111-output.cjs
    bash tools/register/e2e/run.sh OUT AXE

New tests:

* `src/Quality.Tests.Unit/RegisterR112Tests.cs` covers:
  * the PT and FI basis, setting deducted once, and the missing, zero, mixed and excess cases;
  * the confirmed baseline;
  * setting above the machining count reading **Check deductions**;
  * the allocation window before and after 10:00 and the configured deadline;
  * the rows received after shift close.
* `src/Quality.Tests.Integration/RegisterR112Tests.cs` covers:
  * automatic HOLD closure, the audit row, a later manual close being answered, and the tag being freed;
  * a returned booking leaving the HOLD open;
  * a queued rejection accepted after close, and the refusals for live, late-saved, pre-stint and production entries;
  * no late acceptance without the confirmed rules;
  * a GDC rejection saved offline at 09:40 under the previous day's allocation and delivered at 10:05 being accepted, while live and offline punches made after 10:00 are refused;
  * a busy HOLD lock during approval: the approval is answered OK, the HOLD stays open and can be closed by hand.

Both of the last two tests were also run against the code without their fix, and failed as expected (`maker_workflow` on the delivered entry, and `shift_busy` on the approval).

The management report needs S1 and S2 shifts, which the shared integration database does not have. The "Received after shift close" rows are therefore covered by unit tests, and the API acceptance by integration tests.

## Independent review

A complete independent review of the R112 change found no High findings. The confirmed findings were fixed in this round:

| Finding | Change |
|---|---|
| M1 | A rejection held on the tablet is judged against the allocation at its save time (see A3). |
| M2 | A lock timeout while closing the HOLD no longer turns a stored approval into a 409. |
| L1 | The D11 stint check uses the earlier of the stint's end and its handover. Checked by reading the code; there is no dedicated test. |
| L4 | Setting above the machining count reads **Check deductions**, not **Missing production**, as the practice kit already does. |
| Docs | The C6, B6, D11 and A3 sections above were corrected. |

Left as they are, and noted here:

* **L2.** D11 relies on the tablet's save time and capture stamp. The entry stays bounded to the operator's own stint and station. It is reviewed normally and listed for management by the server's received time.
* **L3.** After a shift is reopened and closed again, the **Received after shift close** list measures from the latest close, so earlier late entries drop off it. The list follows the management report's existing Machine Shop scope, so a late rejection at a GDC station is accepted and reviewed but not listed there.
* **L5.** The practice kit does not close a HOLD on approval. Its HOLD stays open until closed by hand.
* **L7.** An automatic closure is recorded under the final approver.
* **L8.** The unused "Basis pending" label is still in the label lists.

## Still open

* **A3 follow-up.** Should the previous day's allocation stop counting as soon as that day's allocation is published, and should it carry from the last working day? This changes the review finding M3, and needs the plant's answer.

* **A2** downstream-to-machining mapping (no model or cavity columns were supplied).
* **B4** the answer did not choose between the two options offered.
* **B7, C7, D9, E12** no answer yet.
* **C8, E13** answers due Tuesday 22-12-26.

Plant installation, parallel running, live capture and retirement of the existing sheets and DPR remain on hold.
