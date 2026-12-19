# R107 review guide

Use the register on an isolated synthetic instance. Keep the existing sheets
and DPR in use. No plant installation, parallel running or live recording is
authorised. The database layout is unchanged.

## Production and reporting

1. Practice calculates the period rate from available counts. For example,
   one machining rejection without a count on one machine and 200 gross on
   another gives a provisional 0.50%. Check the missing production warning.
   Select only the shift with no counts and check that its rate disappears.
2. A machine-only zero belongs to the machine and shift. The approved
   machining workbook leaves it out of the model and customer lists.
   An unknown model on an actual booking still needs review.
3. The trial check rejects a shared path for the active and approved
   operation files, including paths resolved through symbolic links. Use a
   separately controlled read-only snapshot and retain approval evidence
   outside Git. Path checks cannot certify who reviewed a file. See R109 for
   the hard-link check. A failure is a trial diagnostic. It does not change roles.
4. A recorded idle shift displays zero production and no rate. A missing
   count remains blank. A machine-only count cannot supply a model count.
5. Check deductions if one gross wheel is used for setting and there is
   another MR wheel. With no extra loss the count is valid. A recorded
   zero beside a loss is a different exception.
6. The machine board and approved handover distinguish setting, MR and
   CRAM. Setting alone does not contribute to MR. Setting at zero or
   setting plus MR above a gross count requires review. Positive historical
   net counts retain their original basis.
7. Returned and voided bookings do not contribute to the operator's machine
   counts. Progress shows returned work separately. The board can also
   include locally queued entries. Progress uses server entries and the
   handover table uses approved entries only.

## Daily controls and review material

8. Set `Register:RequireDailyAssignments` to true in an isolated trial
   configuration with the maker matrix. This requires the matrix at startup.
   On non-synthetic maker profiles daily validation is mandatory. In the
   synthetic review profile an empty list permits an explicitly labelled
   preview. Once a schedule is supplied, a missing day blocks new combinations.
   For a new GDC entry select the cell, machine, model and cavity in order.
   Zero production still requires a scheduled machine and cell. Rebooks
   use the destination date. Preserve eligible historical corrections.
9. The private MR comparison uses model and cavity keys, ignoring case and
   extra whitespace. It keeps leading zeros. Duplicate keys need review.
   It lists both unmatched directions and separates detail and subtotal
   placeholders. It does not import punches or alter the source template.
   Use the approved layout and verify the row boundaries before each refresh.
10. Plant Head review links the scoped machining period and provisional
    comparison time to quantity and percentage changes. Check change in
    percentage points once per period. Use booking and decision references
    to follow approved amendments and reversals since the baseline. Those
    rows explain individual decisions and do not allocate the entire period
    movement to an amendment. Ordinary approvals also change the totals.
11. The offline page identifies its profile and roster. Downstream machines
    and defect choices are examples. Handover is simulated. Practice totals
    change with practice entries and reset on reload. The workbooks, PDF
    and worked management example are static. Do not enter live data.

## Regression checks

Run the basic unit, SQL integration, recovery and walkthrough suites. Keep
the confirmed-profile checks, Hindi review, bundle verification and
[practice checks](../../tools/register/practice/README.md). With the static
wwwroot served on loopback, run the following from the repository root.

```sh
node tools/register/practice/r107.cjs http://127.0.0.1:5481
python tools/register/practice/mr_crosswalk_check.py
```

Keep the [unresolved decisions and physical acceptance steps](R104_REVIEW.md#decisions-still-open)
open. In particular, do not infer an idle completion rule, carry a loss to a
different production day, choose a PT or FI denominator, or treat a sample
roster or the comparison time as approved.

## Independent review follow-up

- If the approved file is missing at startup, the comparison stays unproven.
  Supply the controlled reference, restart and repeat the diagnostic. The
  active matrix remains required when configured. A malformed file still
  stops startup.
- The R89 test clears its synthetic station history in teardown. The R107
  SQL regression returns a historical PO entry, corrects its remarks, and
  checks a pending remarks amendment against a later approved machine.
  Approval cannot restore a missing machine.
- The handover screen refreshes a blocked card after a background retry
  empties its queue. The redraw does not send another entry. Run
  `node tools/register/practice/r107-resend.cjs http://127.0.0.1:5481`
  with the same static loopback server.
- A setting entry on an idle machine still affects the current period
  calculation. In a synthetic example with 200 gross, four setting and six
  MR, another setting loss on an idle machine changes the denominator from
  196 to 195 and the rate from 3.06% to 3.08%. Review the zero warning.
  Confirm treatment before relying on the rate. A historical zero and a
  positive count on one machine and shift also require reconciliation.
  Do not automatically move or discard either entry.

## Follow-up review

A zero and a positive count for the same machine, production day and shift
require reconciliation. The tablet shows “Check counts”, the handover
marks a conflict and management coverage identifies conflicting counts.
Keep the recorded quantities. Do not infer which count to reverse. Zero
on a different machine or in another shift is a separate observation.

The offline practice adapter checks the selected machine, model and
cavity before changing an entry. It rejects casting in S2 for a same-day
S1 rejection and preserves the original detection details on correction.
The practice clock is simulated. Use the connected register separately
for offline delivery and actual device-clock checks.

For regression coverage run the tablet script above and run
`tools/register/practice/stages.cjs` against a fresh synthetic kit.
The latter includes invalid corrections followed by a valid entry.
