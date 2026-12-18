# R100 operator and reporting review

## Scope

Synthetic review only. Keep the existing sheets and DPR. Plant installation, parallel operation, live capture and retirement of any sheet or the DPR remain on hold. No schema change. No production catalogue, credentials, correspondence, workbook or real capture belongs in source control.

Use a matched tablet and API. The explicit review switch is `Register:ConfirmedRules=true`. Keep this disabled on older installations. Use the synthetic two-level profile with S1/S2, automatic detection, one wheel per punch, readable cavities, station rosters, a 366-day maximum age, month lock 0 and HOD days 2. Set `Register:CastingCells` to the comma-separated synthetic cell codes, for example `SYN-CELL-1,SYN-CELL-2`. Do not infer the plant mapping from these examples. Keep `Register:HistoricalFixture=false`. R99 attendance, Start reconciliation, draft revisions, save protection, set-aside recovery and pending HOLD protections still apply. Test mixed builds separately. Switching this profile on without replacing old cached clients is outside this review.

## Recording and checking

* The maker selects a machine and a model. Models may share machines. There are no extra machine lifecycle fields on the rejection form. Existing access and master checks remain.
* Each new reject requires casting production date, shift and readable cavity at every stage. A casting after midnight in S2 belongs to the date that S2 started. The operator selects the casting shift of the original wheel. The register captures detection from the local punch, retains it offline, and keeps it separate from server receipt time. A correction cannot change the original detection. Do not invent historical values. Changing a model or category requires revalidation.
* Each setting wheel and each rework operation needs its own entry. The system derives the shift quantities from individual records. Re-entering their totals as new rejects would double count.
* An unreadable cavity requires a physical HOLD. Use a shop-specific tag. The Section Incharge confirms the model and cavity. A maker uses the tag to book one rejection. Detection comes from the server's confirmation stamp. Exact matching is checked again on submission. The confirmed tag lookup discloses only the instant for a tag at the operator's open station. Reconnect to retrieve it. There is no release without a rejection. Keep the normal verifier and HOD approval chain, then reconcile the tag with its approved booking.
* The technician must enforce clock and date locking on the managed device. Only the programmer may adjust it. A web page cannot enforce operating-system rights or prove an offline clock is genuine. Test clock lock, restarts, time-zone settings, offline delivery and shift boundaries on the release-signed device.
* A valid queued rejection from the last shift delivered on the first production day of the following month retains its date. The original stint, saved instant and capture evidence must agree. A retry reuses the same number. This exception does not override a sealed shift, handover, retired ID or final month. The first two production days allow verification and HOD approval. An HOD amendment requires a separate approver. The third day is final, including pending amendments.

## Figures

* Casting production uses cell, machine, model and cavity. Machining uses machine and model. New machining counts are gross and carry their basis on the recorded version. Historical counts retain their original treatment. A mix of positive marked and unmarked counts suppresses the combined machining rate until reconciled. Never rewrite signed history.
* The worked example has A 200, B 10 including setting, C 4 setting, D 196 actual production, E 6 MR, 190 accepted and 3.06% MR. The DPR example shows 196 machining production, 6 MR, 0 added by setting and 4 setting wheels separately. CRAM stays separate.
* PO inherits casting production. PT and FI inherit machining. No duplicate downstream production punch is requested. Report quantities by model, customer, machine and cavity. Where no downstream-to-upstream machine mapping is confirmed, withhold the machine percentage. Never divide by the whole shop in its place.
* The cavity comparison uses the same model and cavity in casting production for the selected reporting period. It is a period comparison, with no claim of batch matching. All stage rows are separate views. Do not sum inherited production across them.
* An approved reject counts on detection day even when output is zero or missing. Show gaps, leave an unavailable rate blank, and retain the reject once in period totals. The practice worksheet flags an incomplete shift. The monthly management snapshot uses approved quantities and discloses missing counts.
* The Plant Head bridge shows previous, change and revised quantities. Rate movement, amendment reason and authoriser are in Month-end adjustments. The baseline is provisional. Keep the current permissions. Practice data never updates the fixed management example.

## Decisions still required

| Topic | Current review behaviour | Decision needed |
|---|---|---|
| PT and FI | Show machining input. Withhold non-cavity percentage. | Gross 200 or actual 196, and mapping to downstream machines. |
| Cavity attribution | Selected-period casting denominator, labelled. | Confirm date cohort and detailed stage formulas. The referenced calculation attachment was unavailable in this review. |
| No output | Retain detection-day and monthly counts. No second posting. | Define next-production-day attribution, including month crossing, and whether idle zero completes a shift. |
| HOLD deadline | Accept only within 24 elapsed hours and no later than the next production day. Expired cases remain visible. | Define one day, exception route, late delivery, and booking after the confirmation shift ends. Do not change the confirmation time to bypass the restriction. |
| HOLD closure | Existing authorised review step after approval. A closed association remains bound to its original booking. | Confirm closure authority, automatic closure and physical tag reuse. |
| Offline conflicts | Preserve R99 finality and attendance guards. | Resolve genuine late arrivals after the shift is sealed through an authorised process. |
| Reporting | Existing access rights, production-day start in India as a marked provisional baseline. | Confirm role matrix, baseline, targets, revised blank DPR headings and fiscal cutover. |
| Masters | Synthetic codes only. | Sign off cell assignments, defect sequence, rework options, Hindi and historical shift schedule. |

The present profile is for a supervised synthetic review. These review defaults are visible constraints, not plant sign-off.

## Rework-history check

The R100 review also changes the read-only listing in db/27. A booking without an amendment still goes through every binding check. Only the recursive search for its descendants is skipped. The result columns, approval logic, stored decisions and schema are unchanged. On an existing synthetic database the revised procedure requires reapplying db/27 followed by db/15 as documented in those scripts. Do this only on an isolated test installation. A tablet bundle update alone cannot replace a database procedure.
