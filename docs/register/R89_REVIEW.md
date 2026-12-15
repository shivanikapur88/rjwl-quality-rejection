# R89 • Production, traceability and reporting

This is a review build for an isolated synthetic environment. No schema upgrade is required. Review the machine assignments and verify the effective context on the signed tablet before a trial. Keep the existing paper records and DPR in service.

## Trial configuration

Set `Register:StageTraceability` to true for the two-level synthetic trial. In environment variables use `Register__StageTraceability=true`. The option defaults to true for non-synthetic two-level registers and false for legacy and synthetic profiles. Check `context.stageTraceability` after a fresh sign-in. Use the existing S1/S2 calendar, confirmed historical schedule, mandatory cavities, one wheel per rejection and no machine selection at Start. Preserve the original app and queue until outstanding entries are reconciled. An older cached tablet can omit required fields and receive a refusal.

| Stage | Production entry when running | Rejection entry |
|---|---|---|
| Casting | Machine, model and cavity | Machine, model, cavity and both sets of times |
| Machine Shop, Post Operations, PT, FI | Machine and model | Machine, model, cavity and both sets of times |

A detection entry has a production day, shift and the actual local date and time found. The server checks the selected shift window, including an overnight shift, and rejects future times. Offline entries retain the entered time independently of receipt. A casting entry has a casting day and shift. Existing calendar and age checks still apply. The maximum age remains provisional. A zero count retains its existing idle-machine meaning. Production at a mapped PO, PT or FI station carries the matching `productionStage` code. An empty assignment must be resolved before using the station. Map all relevant casting machines too when enabling a PO station in the same shop.

A wheel with an unreadable cavity goes on HOLD. The Section Incharge resolves the HOLD after confirming the model and cavity. The two-level verifier role implements that responsibility. Verify the actual role assignments before use. Approval, physical release and closing a resolved tag are separate actions. The HOD cannot resolve an open HOLD. Problem reports keep their existing routing.

## Reports

Open **Management Report → Machine and cavity** in the review kit or use the corresponding tab in the management workbook. The live report uses approved records and reversals in the selected period and shift. The kit includes independent synthetic illustrations for the five stages. **Practice Entries and Machining Calculations → Rejection by Stage** responds to practice entries immediately.

- Compare model, customer, machine and model/cavity separately. These views overlap and must never be summed together.
- Match production by stage, day, shift, machine and model. Casting also matches the cavity. Missing matching production or inconsistent quantities suppress the affected rate. Rates use summed quantities. A missing entry for an entire machine-shift still needs the handover completeness check.
- Only casting records production per cavity. Other stages report cavity quantities. An origin-based rate would need an agreed casting cohort, late-detection window and attribution rule.
- Machine Shop MR excludes setting and CRAM. CRAM stays in the separate casting feedback. If gross input is 200 and setting is 4, the denominator is 196. If net input is 196, use it directly. Six MR rejects give 3.06% and leave 190 accepted wheels. The accepted quantity is not the denominator. Confirm the actual operator input before choosing the DPR basis.
- Downstream production is retained for stage reporting and handover. Legacy posted figures exclude it so PO throughput cannot inflate casting production. No official DPR formula has changed.

## Private master review

Run `python tools/register/stage_masters.py MODELS.xlsx MACHINES.xlsx PRIVATE-REVIEW.xlsx` outside the practice build. This reader targets the supplied two-section Consolidate layout and the two machine tabs. Review the output before any import. Check the source row references, merged cells, missing numbers, status, service dates, station assignments, customer mappings and applicable models. Do not infer missing machine numbers. Keep source and output outside Git and outside the synthetic kit. There is no database connection or automatic import in this tool.

## Review boundaries

The input basis, final defect order, maximum casting age, operating calendars, machine assignments, release authority, report access and month-end exceptions need confirmation. The browser demo simulates roles and saves. It cannot establish physical device acceptance, queue durability, permission enforcement or production readiness. Verify offline detection, midnight rollover, old queued entries, HOLD resolution and reconciliation on the supervised tablet. No merge, deployment, parallel run or live capture is authorised by these checks.
