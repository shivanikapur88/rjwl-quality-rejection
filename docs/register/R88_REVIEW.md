# R88 register corrections

This review uses synthetic fixtures. It does not authorise a plant installation or a change to the DPR. The source starts at `8c47594`. See [the R87 guide](R87_REVIEW.md) for the original controls.

## One wheel, one draft

A copy of a browser tab can inherit a draft. Resume takes a Web Lock when available. Closing the tab frees the lock. The outbox transaction records the draft identity and the new entry together in the existing version 7 database. A failed transaction leaves the draft identity available. Removing a successfully sent entry leaves the receipt in place. Retrying that draft cannot save a second punch. These receipts use storage for the life of that browser profile. Clearing browser storage removes the protection and can destroy unsent entries.

This handles copies of a draft in the same browser profile. Repeat starts a separate entry for a different wheel. No software link establishes whether two unrelated drafts represent the same physical wheel. A second device or a different profile requires the physical tag and the handover procedure.

## HOLD and reconciliation

1. Separate and tag the wheel. From an ordinary rejection form, record a HOLD. The tablet reserves the draft before sending. If the response is missing, check Alerts and use the same draft to retry. Never book the wheel again to test whether the HOLD arrived. A refusal or conflict requires Quality to check the reserved tag before the operator discards anything.
2. Confirmation ends that draft. View HOLD checks its state. Start New Entry is for another wheel. Back to Shift returns to the list. Recording or confirming a HOLD never creates a rejection.
3. The Section Incharge confirms the physical cavity. Quality records it against the correct model. The operator enters the confirmed rejection with the same tag. Complete the normal review and approval.
4. Quality searches for an approved booking using the short number, verifies the physical tag and explicitly selects the booking. The request sends the full identity and approved revision. The API checks the effective chain again under the approval lock. A stale candidate must be refreshed. A different station, day, shift, identified machine, model, cavity or tag requires reconciliation. There is no automatic reassignment. An already linked booking cannot close another HOLD.
5. Check recent closures for an amendment or reversal warning. The original link remains the audit record. Review the chain with Quality. The ordinary list includes closed records for 30 days. Older closures need a separate history review. Release without a rejection is available only in synthetic practice.

## Management review

Production coverage is checked for each contributing production day, shift, machine and model. Recorded production remains visible separately from the complete total. A positive count from another machine cannot fill a gap. A confirmed idle zero without a model on its own does not suppress the rate. This idle rule remains provisional. Production by cavity is unavailable. Review cavity counts only.

Recorded rework decisions include prior results. Current pass and fail count only results bound to the revision in force. A reversed booking contributes no current result. Awaiting result and Reconciliation required are separate. The exception summary includes pending reviews, unfinished HOLDs, missing production, rework reconciliation and unclosed shifts. The comparison starts at the IST production-day boundary after the configured month lock, capped at the current production day.

For the synthetic gross example, 200 includes four setting wheels and six other rejects. The denominator is 196, the balance is 190 and the rate is 6 ÷ 196 = 3.06%. A punch of 200 that already excludes setting would instead give 6 ÷ 200 = 3.00% and a balance of 194. The workbook flags invalid example inputs. It is a review aid with fixed input rows.

## Upgrade and decisions

On an isolated copy, repeat db/28 on Master, then db/15 on all three databases for the restricted identity. R88 adds nullable EffectiveId and EffectiveVersion columns to the issue table. Legacy linked closures without a verified revision need review. See the [runbook](../DATABASE_RUNBOOK.md). Verify readiness under the restricted login.

Ask the plant to confirm the tag scope, booking and closure roles, release authority, detection-time policy, idle rule, missing production treatment, casting-day convention, production basis, comparison boundary, shop QM access, targets and report scope. Retain the current least-privilege report access until agreed. Keep the signed sheets and DPR in use.

the plant reviewer's offline ZIP has no server login. It demonstrates release in practice. Screen 24 illustrates the connected selection dialog with a simulated candidate. It does not prove a physical match. The next supervised checks include offline retries, closing a duplicate tab during a save, tentative HOLDs, confirmed handovers, the historical calendar and a two-tablet reconciliation. Keep mixed builds separate. A live trial still requires the approved machine and shift masters, worked-shift reconciliation, device and network acceptance, cutover rehearsal and plant authorisation.
