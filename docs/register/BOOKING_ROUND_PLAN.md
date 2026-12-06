# Proposed rounds for defect punching

These are design and synthetic trial rounds. B14 continues to use its current approval and posting rules. Keep the DPR sheets running beside the register.

## Round 1 — map the six booking sheets

Use the workbook for the output columns and the presentation for the proposed sequence of decisions. For each column record the station where the operator observes it, the unit, the defect code, whether the value is entered or calculated, which approval posts it, and the sheet cell it should explain. Track unresolved choices with an owner and a synthetic example.

| Workbook stage | Existing register basis | Decision to settle with the plant |
|---|---|---|
| 1. GDC | Casting production, warm-up, casting rejects, model and casting cavity | Which machine and cavity to retain through later operations and which rework starts here. |
| 2. Post operations | Casting defect catalogue and rework by stage | Is this a separate booking point? A Warm-Up column appears on this sheet, while the maker flow offers CR and rework here. Confirm whether that column accepts punches, carries forward an earlier count, or stays unused. |
| 3A. Machine shop MR | Machining production, machining rejects and setting | The sheet includes setting and quantity received. The register books setting once under CR. Confirm the department shown, rate denominator, and whether the maker can identify a casting cavity for MR. |
| 3B. Machine shop CRAM | Casting defect found in machining | Preserve the detection stage and originating casting cavity. Agree how to handle an unknown cavity and a wheel seen again downstream. |
| 4 and 5. PT CRAM and FI CRAM | Distinct inspection stations with CRAM defects and rework | Confirm whether a later observation is a new loss, a follow-up or a rework outcome, and who records each. |

## Round 2 — walk through decisions on a synthetic tablet

Prototype the maker’s machine → model → cavity → defect selection with one piece per tap as drawn in the slides. Confirm whether that rule applies to warm-up and rework operations, and whether batch entry is permitted anywhere. Show submitted, verified, returned, awaiting final approval and posted examples. Keep the login roles already in use. Ask Quality who may act as Level 2 and Level 3, whether they must be different people, and what happens when either is absent at handover. Management retains read-only access.

Have the verifier record OK or NG for each rework entry. Walk through mixed outcomes, an NG sent for another operation, a returned punch and a duplicate resend after losing the network. Ask Quality to distinguish verification of the record from the physical disposition of the wheel. The supervisor should be able to trace every outstanding quantity to a station, a person responsible and an entry number.

## Round 3 — prove the totals before enabling the workflow

Generate the six sheet views from synthetic posted punches. Keep individual shift and cavity detail even when the sheet combines shifts. Keep MR's date/model view and its received quantity separate from the cavity-based summaries. Reconcile pending, returned, amended and reversed entries and list any unexplained difference by stage.

Use a worked case with three wheels sent for rework. Two pass, one fails and is observed again at FI. Ask Sam and Quality to mark the expected operation count, recovered pieces, final rejected wheels, owning department and booking dates. Repeat with a late leak result whose casting date is in the previous period. Use those signed answers as acceptance fixtures. Also confirm the treatment of RCM welding in the morning dashboard.

## Release decision

The crosswalk, mock screens and reconciliation fixtures can proceed with synthetic data. Record Sam’s and plant Quality’s answers before enabling new booking, approval or reporting rules. The first real-workbook comparison stays at the plant. Device trials, access scope and monthly reconciliation remain prerequisites for a parallel run. Sheet retirement requires separate plant sign-off.

## Open the interactive rehearsal

Download [the standalone mock-up](../../tools/register/booking-preview/index.html) and open the HTML file in a browser. It contains synthetic wheel references and the six sheet layouts. It runs offline and keeps this rehearsal in the current tab. The role buttons switch simulated people. The plant register and its sign-in are separate.

1. In **Maker**, select a stage, machine, model, cavity and defect. Simulate offline or lose a delivery answer, punch one wheel and retry under the same entry number. The machine shop MR screen also accepts the quantity received from casting.
2. In **Verifier**, give each rework operation an OK or NG disposition. Verify an entry or return it with a reason. In **Approver**, post it or send it back. A verifier can propose an amendment or reversal of a posted entry for a separate approver.
3. In **Management**, pick a month and stage. Inspect the sheet columns, the reconciliation against the fixed synthetic opening totals, the underlying punch numbers and the handover queue. Try posting the FI reject for W-103. The three rework operations and two recovered wheels stay in their own measures.
4. Look at November for the late air leak after approving it. Use **Plant decisions** to take unresolved rules to the meeting. The reference fixture is a training control. A variance after posting new punches is expected.
