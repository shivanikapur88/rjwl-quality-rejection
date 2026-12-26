# R131 review build

This is a synthetic engineering candidate. Leave the register disabled and both approval levels in place. No plant installation, parallel running, live capture, dashboard cutover or retirement of existing reports. There is no database migration.

## What the operator sees

For a new booking, select or scan an assigned machine using a keyboard scanner that sends RJWLQR:M: followed by the register machine ID and Enter. The scan selects equipment only. Check the physical wheel. Unique active GDC assignments can supply cell, model and cavity. Ambiguous choices remain manual. A downstream wheel needs its own casting details. Post Operations, PT and FI remain machine-free. No automatic defect, disposition or approval. An explicitly selected count remains a proposed gross input. Setting is deducted once in the existing reports.

The maker overview separates rejected wheels, setting, rework operations and local bookings. Open tags are a separate on-demand count with a different scope. Pending is a subset. The verifier can search, open a row, select eligible rejections, forward for HOD approval or send an individual row back. Hold for review excludes a row from selection in this list until refresh. It neither persists nor creates a physical tag. Review booking opens individual OK or NG controls. No bulk disposition. Incomplete groups suppress summary actions. Only approved records feed official reports.

## Isolated fixture setup

The defaults require no Andon configuration. No remote API or PLC calls are made by the adapter. Configure only approved, independently authorised HTTPS destinations under Register:Dashboards:<shopId>:GDC, LTM or VMC. Use no tokens, query strings or credentials. A link opens a separate destination. Do not configure production routes during review.

Register:EnableMachineAssist defaults to false. Only a synthetic profile with this switch set can use suggestions. Register:AndonSnapshot is an optional path to a complete UTF-8 JSON array, outside the web root, readable only by the synthetic test API. The endpoint rejects non-synthetic contexts. Use only disposable exports. The test mapping and five-minute freshness check are rehearsal controls awaiting source-owner approval. The observation timestamp must carry an explicit offset. Shift boundary examples use IST. This helper reads one source per invocation and replaces the entire snapshot. Do not stack or append counter samples. A source owner must establish a unique wheel count and dated crosswalk before any production use.

Example manifest for an isolated replay at the indicated test time

    {"synthetic":true,"source":"LTM","day":"2030-12-31","shift":"S2","at":"2031-01-01T02:00:00+05:30","basis":"gross-shift-single-run","exclusiveCounter":true,"mappings":[{"code":"X","part":"A","machineId":1,"modelId":2,"run":"DEMO"}]}

Example input

    MachineNo,PartName,S1Actual,S2Actual,IsActive
    X,A,0,200,true

    python3 tools/register/andon_snapshot.py manifest.json sample.csv snapshot.json
    python3 tools/register/andon_check.py

For GDC, provide a JSON array with productionTime, productionDate, shift, machineId and actual. The mapping supplies cell and dieId with no part. A dated shift row is required. Never apportion equipment totals across cavities. The optional --counts file builds a comparison instead of a snapshot. Use a different output. SelectionTrace holds the observation protected by the server and is never approval. Retain the Data Protection keys. A delayed observation is checked against its original owner, attendance, values and time. A live submission also checks the current run. A conflict clears model and cavity for a conscious selection. The existing allocation check continues to refuse unassigned combinations. The business rule for choosing between conflicting sources is open. Historical payloads omit this field. No new production source is authoritative.

## Recheck

Use the existing verify.py suites with fresh synthetic databases. The practice probe accepts the generated kit directory. It serves the file contents in memory. Use R131_TEST_TRANSPORT=fixture only where local file navigation is unavailable and record that distinction. Direct opening still needs a supported device check. Confirm tablet clock management, dashboard source semantics, shared runs, late updates, operational total definitions and HOLD escalation before enabling any trial.

## Entry action targets for the synthetic review

Count explicit form choices from an open rejection screen. Include casting date and casting shift in every target. One rejection is one wheel. No quantity buttons. No automatic save. The existing repeat command prepares a separate wheel and never carries a detection timestamp or HOLD tag.

| Case | Target choices including Save | Conditions |
|---|---:|---|
| GDC | 5 | Machine, casting date, casting shift, defect and Save. Requires a unique assignment. Add a choice for each unresolved dimension. |
| MC | 6 | Machine, actual cavity, casting date, casting shift, defect and Save. Add category if changing from MR. |
| PO, PT or FI | 6 | Model, cavity, casting date, casting shift, defect and Save. No invented machine. |
| Assisted repeat | at least 3 | Re-enter casting date and shift and Save. Also count opening repeat, confirmation and every required re-selection separately. |

These are design targets for choices. Opening a picker, typing, scanning, resolving a warning or choosing a different category adds interactions. No timing or field trial is implied.
