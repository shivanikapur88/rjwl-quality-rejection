# R91 review

R91 follows the R90 changes in this branch. Run only on disposable synthetic databases. No installation, release, data migration or schema change is included.

## Enable the trial explicitly

Set `Register__StageTraceability=true` on the isolated trial and check the context after signing in. This feature now defaults to off for every profile. Use two levels, S1/S2 and the approved historical calendar. A downstream machine assignment alone no longer changes how unassigned casting machines are offered. The downstream machine is excluded from the fallback primary list. Once a primary station is mapped, complete its assignments before use.

At Save the tablet uses plant local time. It requires the active production day and shift to contain that instant, including after midnight. A stale open shift blocks the punch so it cannot land in another shift silently. Verify device time during acceptance. The original timestamp travels with offline requests. Receipt time stays separate. Corrections preserve the punch time. An older entry can keep a missing detection time or missing casting shift when correcting an unrelated field. New rejects still require traceability. Practice simulates the clock on the displayed date.

## HOLD controls

The Section Incharge confirms the cavity. After confirmation the operator may book one matching wheel on a later production day at the same station. On the original day keep the original shift. The picker shows the booking day and shift. Check tag, machine where specified, model and cavity. The reservation spans subsequent days. Closure records the approved effective version. The original chain can still be amended or reversed through the normal authorised review process, subject to month locks. Review changed or reversed closed items for reconciliation. A closed tag cannot authorise a new root. A definitive tag refusal can be edited. An uncertain response retains the same request identity.

## Reports and private master handling

Only machining deducts setting from gross production. Idle zero counts do not suppress rates for running machines. A reject without corresponding production still flags incomplete coverage. Confirm the production input basis with the plant. The synthetic review workbooks and screen PDF use A4.

Use the private staging tool outside Git. It retains mapped station, model, status, commissioning and discontinuation fields when supplied and rejects unknown populated columns. Check the staged rows against the source. The optional command below builds an internal selection sample from a synthetic kit and a separately staged workbook.

    python tools/register/practice/private_sample.py KIT_DIRECTORY PRIVATE_REVIEW.xlsx PRIVATE_DIRECTORY/review.html

Keep the output separate from the synthetic ZIP. Only numbered, non-inactive machines are offered. This is for list review only. Actual station, model and service-date assignments need confirmation. Never commit or forward private files. Do not use live punches.

## Reproduction

Run unit tests and the complete integration project under the disposable SQL fixture. Include RegisterR89Tests, RegisterR90Tests and RegisterR91Tests together. Use the two connected phases of tools/register/e2e/run.sh and the practice README. Run hold-retry.cjs against the kit to check the duplicate tag recovery. The new unit checks cover the downstream-only mapping and a casting count of 100 with 5 rejects, 10 setting and a separate model-named idle count.

Keep paper records and the DPR in use. Physical device, two-tablet, offline queue and acceptance checks remain outstanding.
