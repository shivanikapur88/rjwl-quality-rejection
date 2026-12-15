# R90 • Synthetic register review

This follow-up covers the seven findings on R89. It uses the existing database schema. Keep the R89 trial settings, including two approval levels, one wheel per rejection, required cavities, S1/S2 and `Register__StageTraceability=true`. Check the context after sign-in. The legacy synthetic profile deliberately retains the old entry rules.

## HOLD and casting

1. Separate the wheel physically. Record a shop-specific tag and the model. The Section Incharge confirms the cavity and resolves the HOLD before the operator records a rejection.
2. Use the same shop, station, production day, shift, model and confirmed cavity. Match the machine if one was identified. Record one wheel. The server reads the HOLD inside a transaction and serializes reservations and closure on its issue ID.
3. Retry the original request if the receipt is uncertain. A second submission ID cannot claim the same tag. The booking chain keeps the original tag during correction and amendment. A verified or approved decision must pass the identity check again. Rebooking a tagged entry to another place or shift is blocked. Reversal does not release the tag for a second booking.
4. Close against the approved effective version. A conflicting root or unresolved amendment blocks closure. For historical conflicts stop processing the tag. Give Quality the tag, full booking IDs, history and physical count. Return or void a genuinely duplicated pending entry through authorised review. Escalate conflicting approved records for audited reconciliation before proceeding. Do not invent a new tag, delete data or release the wheel to clear an error. No automated historical cleanup is included.
5. Use a fresh tag for each wheel. A tag omitted from the punch cannot be inferred by software. Physical segregation and the tag check remain necessary.

On the detection production day, the casting shift must have started by the time the defect was found. The server uses the plant shift window. The tablet compares local timestamps, including the calendar date after midnight. The casting calendar still governs earlier dates. Offline receipt time does not replace detection time.

## Counts, rates and the worked example

Record running casting production by machine, model and cavity. The other four stages use machine and model. A zero count is for the whole idle machine. Correct an existing count instead of adding a second count for the same key. The practice adapter checks changes as well as new entries.

Machine Shop MR coverage includes production, MR and setting. A CRAM-only machine cannot blank out the MR rate. Review CRAM separately under Machine and cavity and Casting feedback. Never infer downstream cavity production from aggregate machine totals.

In the synthetic workbook, inspect Punches columns F–H and K and Production columns F–G. All 17 rejections include casting details. Three GDC counts identify their cavities. All punches on the third synthetic casting machine use its counted cavity. The worked shift still has 200 gross, 4 setting, 196 net, 6 MR and 190 accepted. The rate is 6 / 196, or 3.06%. Confirm whether the operator enters 200 or 196 before changing any production formula.

## Private staging and verification

Keep source and staged master workbooks outside Git and the review ZIP. Run the private staging command described in [R89](R89_REVIEW.md). Inspect totals, merged cell assignments, displayed codes and missing numbers. No machine number is inferred. Unsupported numeric formats, formula identifiers, inconsistent section totals, duplicate mappings and unmapped rows require source review.

The connected test runner uses separate QRR83 and QRR90 synthetic databases. The strict phase exercises the S1/S2 calendar, rejects missing data, verifies the order of casting and detection, then saves, verifies, approves and checks the model in the management report. See the [kit checks](../../tools/register/practice/README.md).

## Release limits

Keep the draft under review. Only supervised synthetic diagnosis is in scope. Require signed-device acceptance, offline and two-tablet reconciliation, role and machine mapping, confirmed historical shifts, casting age, defect order, production basis, report access, month-end decisions and worked-shift sign-off before changing the release decision. Keep existing sheets and the DPR.
