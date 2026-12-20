# R99 review guide

R99 updates the API, register tablet and offline practice package on top of R98 (5669b5e). The catalogue, calculations, SQL schema and IndexedDB schema are unchanged. Use a matched tablet and API. All exercises require synthetic fixtures.

## Shift changes

If Start loses its answer during a station or shift change, the previous attendance stays blocked on this browser. Keep the entries on paper. Refresh to see the active shift. If still on the old attendance, open **Change station** and start the intended new shift again. A new Start supplies the expected attendance ID. If the first request arrived, the context check adopts the new attendance. If the retry wins, a late request carrying the obsolete ID cannot move the user back. Never clear site data to bypass this check. Ask the Quality Manager if the intended change cannot be completed.

The marker belongs to the previous attendance and has no time-based expiry. It guards the new entries, drafts and local Close of that attendance. Previously queued entries retain their original booking details.

### Server check

Start and operator submission take the same per-operator transaction lock. When a move has ended the original attendance, the server refuses a new punch with HTTP 409 and `stint_changed`. The existing handover, reopening and idempotent replay rules still apply. B11 late delivery after a move requires a queued request and a UTC save time in the half-open attendance interval, including its start and excluding its end. The outbox sends `savedAtUtc` from the original save, never the retry time. A delayed request without that evidence may need manual reconciliation. This time comes from the device clock and cannot independently prove when the operator entered the value. Check clock accuracy and drain older queues under supervision before changing versions.

## Saved and unsent work

- Ordinary Save queues the entry once after the browser finishes its draft check, even if Cancel closed the form during that check. A refused save or storage error still needs attention. Changing user or visit invalidates the form. Correction and rebook cancellation rules are unchanged.
- If another tab saves a different revision, Resume shows the conflicting values read-only. Check the booking, Alerts and paper record with the Quality Manager. Use Discard draft only after reconciliation. Never repeat a physical entry simply because another revision was kept.
- Draft comparisons use the exact stored text. A formatted record can be resumed, discarded or set aside. A subsequent change after confirmation opened still prevents removal.

## Set-aside drafts

On the same browser profile, a Quality Manager opens **Handover & close** and selects the shop, date and shift. **Drafts Set Aside on This Tablet** shows only copies linked to a matching returned attendance, with the station, operator, time and short local reference. The list can identify a damaged draft even when the contents are unreadable. Compare the record with the operator and the paper slip. This list cannot approve, post, restore or delete a copy. There is no automatic expiry without an agreed retention rule. It is local to this browser, so losing browser storage loses these references too. A broken archive wrapper with no attributable key cannot be listed safely.

## HOLD recovery

An unconfirmed HOLD retains its original request number. Check pending HOLD is available on the Start or shift screen from the browser reservation, including after reload or damage to the draft. Keep the wheel labelled and separate. Only a confirmed response completes the request. On a definite refusal, check the tag and model and reopen the draft. For damaged text, use Set aside after resolving the request. Do not clear storage or create a replacement HOLD while the outcome is unknown.

A pending reservation prevents local Close even without a draft. Discard and Set aside cannot resolve an outstanding HOLD. Retry submission does not approve a booking or release the physical wheel. Section Incharge confirmation and the existing authorised disposition process still apply.

## Acceptance boundaries

These controls coordinate cooperating tabs in the same browser profile. They do not establish a plant-wide lock. Separate browsers, device changes, interrupted storage, older builds and remote actions require supervised testing. The offline demonstration simulates practice and uses a fixed management example. The English and Hindi practice headers use the same round label.

Use the [practice test instructions](../../tools/register/practice/README.md). No plant installation, live capture, parallel running or sheet retirement is authorised. Continue using the existing sheets and DPR.
