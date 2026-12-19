# R101 maker workflow

## Release boundary

This is a matched API and tablet change for isolated review. Keep R99 attendance checks, uncertain Start recovery, revision checks, draft recovery and HOLD protections. [R100 rules and pending decisions](R100_REVIEW.md) still apply, including the one-wheel rule, automatic detection, the original time on corrections, the month-end checks and the gross machining input. No database migration. Continue the existing sheets and DPR. Plant installation, parallel running, live capture and retiring any sheet or the DPR remain on hold.

## What to verify

Choose the station and shift, then Rework. Record one operation. The selected booking point limits the operation list even when stations share a historical reporting group. Changing the operation clears the previous phenomenon. The tablet and API require casting production date, casting shift, model and readable cavity. In S2 use the date on which the casting shift started. The casting shift cannot start later than the work shift. The 366-day rule remains.

| Station | Rework point | Additional rework fields | Operations | Choices |
|---|---|---|---:|---:|
| Casting | 1 | Cell and machine | 2 | 9 |
| Post Operations | 2 | None | 3 | 11 |
| Machine Shop | 3A | Machine | 4 | 9 |
| PT | 4 | None | 4 | 15 |
| FI | 5 | None | 3 | 12 |

Casting rejection also takes the cell. A reviewed daily list, when supplied, limits casting production, rejection and rework to combinations for the work day. A zero production row needs the cell and machine. Positive production also needs model and cavity. The trace fields follow the booking. An older untraced rework entry can retain its exact values for a remarks-only change. A new operation or a rebook must pass current checks. Do not backfill a missing historical value.

Approved rework detail groups the point, operation, phenomenon, cell, machine, model, cavity and casting date and shift. Count operations separately from rejects. Production and rejection formulas are unchanged. For gross machining of 200 including 4 setting wheels and 6 other MR rejects, actual production is 196, accepted output is 190 and the MR rate is 3.06%. The practice management exports use a separate fixed example. They do not recalculate from practice entries.

## Isolated setup

1. Start from the R100 confirmed synthetic profile. Keep the API setting Register:ConfirmedRules enabled and supply the reviewed cell codes through Register:CastingCells. Use a synthetic five-stage matrix for testing. The integration test RegisterR101Tests.cs builds an example.
2. Register:MakerFlowPath takes a path outside the checkout, read at startup. Without a path the previous workflow stays in effect. Use the same profile on every test server. Check context.makerWorkflow, the roster, the cell list and the station-specific options on a fresh tablet. After a configuration change reload the context and check open drafts before use. Separately supervise mixed-build checks.
3. The staging utility in tools/register/practice/maker_flow.py checks the two workbook lists in stage order. It writes a new JSON file and can create a blank assignment template. Use an access-controlled folder outside Git. A reviewed list uses register IDs for machine, model and die. Display numbers are unsuitable unless they are also the register IDs. Staging does not grant approval or edit the master database.
4. Omitting --daily leaves daily combination checks off. Ordinary cell, roster, model and cavity validation remains. With a non-empty list a missing day has no allowed combinations. Verify all needed days, including outstanding offline entries. No mid-shift schedule is inferred. Never use an empty list to bypass an incomplete master.

```sh
python tools/register/practice/maker_flow.py "$MATRIX" "$PRIVATE/preview.json" --template "$PRIVATE/blank.xlsx"
python tools/register/practice/maker_flow.py "$MATRIX" "$PRIVATE/checked.json" --daily "$ASSIGNMENTS"
```

Keep source workbooks, actual labels, assignments, screenshots and private outputs outside Git. The review HTML can embed operation and phenomenon labels when explicitly built with PRIVATE_MAKER_MATRIX. This build still uses synthetic records and machines. Do not distribute a private build publicly.

## Decisions still needed

* Confirm who enters and approves daily combinations, when changes take effect and how to reconcile a mid-shift change.
* Confirm the remaining Warm-Up and machine-setting fields. Keep existing checks until the branch endings are specified.
* Confirm whether 3B needs a separate rework list. It remains available for CRAM rejection. The supplied rework sequence uses 3A for machining.
* Confirm the route for unreadable cavities on rework. A readable cavity is required. Do not create a fictitious rejection to clear a wheel.
* Confirm downstream machine selection for rejection, the separate rejection catalogue and translated catalogue terms. The review retains the R100 rejection requirements. The supplied operation labels are preserved.
* The R100 reporting, timing, HOLD, access and DPR questions stay open. No new denominator, authority or closure exception has been inferred.

## Acceptance

Run the normal basic suites with disposable synthetic databases. Add r101-connected.cjs for a loopback confirmed workflow API. Check all five stage lists with r101.cjs against the offline kit, including the small screen, invalid selections and saved details. Check the older profiles separately. On the physical device verify offline save and reconnection, correction, approval, rebook, the management detail, the locked clock, overnight shifts and a second tab during Start and Close. Record the result before considering any broader use.
