# R92 register review

This follows R91 at `39a8392`. All test data and all examples for sharing are synthetic. Keep private masters, sample output, correspondence and plant screenshots outside Git. This update uses the existing version payload and receipt time. There is no database upgrade. Update the API and tablet together on the isolated test instance. An older client without capture fields will be refused for new rejects. Reconcile outstanding queues before switching builds.

## Detection and time

Both profiles require automatic detection on new rejections. The tablet records the plant minute, original shift, UTC device instant and source at Save. Offline retries use the original event. The server evaluates the calendar and shift, compares the local minute and UTC stamp, and retains a separate server receipt time. Time and source cannot be changed by a correction, HOD amendment or rebook. A returned booking can move to another shift while preserving its original detection. Historical entries can keep absent detection fields. The casting shift must have begun by detection, including on legacy PT and FI entries.

The readiness response includes the detection setting, stage traceability, HOLD booking window and calendar zone. For full stage checks explicitly set `Register__StageTraceability=true`. Only historical synthetic tests may combine `Register__SyntheticData=true` with `Register__HistoricalFixture=true` to replay pre-capture inputs. Keep the latter off for both trial profiles.

On a fresh online Start, a clock difference above two minutes blocks starting. New direct submissions allow up to five minutes of age. Queued punches allow up to 30 days, subject to the ordinary month and shift checks. These are engineering limits for review. The local detection minute cannot be in the future. A browser's source and queue flags are assertions. Even consistent fields cannot prove that the device clock was authentic. No override, device attestation or trusted offline clock has been introduced.

## HOLD and production

In the strict profile, the old chain remains associated with its own closed HOLD when a tag is used again. Select the approved booking explicitly and confirm the tag. The prior use must never close a later HOLD. The Section Incharge confirms the cavity before booking. The HOLD time and the booking detection time remain separate. `Register__HoldBookingDays` optionally sets a maximum difference in production days. Zero allows the original production day only, with the existing same-shift restriction. Unset leaves later days open. Confirm timing, reuse and override policy before trial.

The tablet checks for conflicts with listed rejects before a zero count or a no-rejects confirmation. The server flags conflicting machine states at handover. Review the conflict before relying on the figures. The workbook flags incomplete production and unexpected rows on the day line. The worked example uses gross 200 including four setting wheels, 196 excluding setting, six other rejects and 190 accepted. Six divided by 196 gives 3.06%. Confirm what operators actually enter before using the example as a reporting rule.

## Reproduction

Use disposable SQL Server databases only. Run the unit and integration projects using the existing repository setup. With the integration project built and QR_TEST_SQL set to that server, run `bash tools/register/e2e/integration_isolation_check.sh`. It checks selection sizes and requires the 17 earlier cases to pass both alone and together with the R89 mapping case. The R92 integration theory covers both profiles, missing and inconsistent evidence, queue replay, rebooking, correction and amendment. The two connected profiles in `r83_plant.js` check capture. A tablet-only S1 warning is explicitly skipped during S2 while the API chronology check still runs.

See the [practice build guide](../../tools/register/practice/README.md). The shareable practice kit uses a simulated clock on a fixed example date. It has no live approval, authentication or synchronisation. Its management report is a draft. The private preview filters on station, active status and inclusive service dates for the example day. It writes a counts-only manifest beside the private HTML. Keep both private. Reconcile duplicate or numerically ambiguous machine codes rather than automatically merging equipment.

## Decision

Use the synthetic browser kit for review. Confirm the trial profile, trusted clock policy, maximum delay, HOLD rules, machine assignment authority and gross/net basis with the plant. Verify overnight S2, real offline recovery, clock drift and the two-tablet cutover on supervised hardware before operational use. Keep merge, installation, live entry, parallel running and retirement of the existing sheets and DPR on hold.
