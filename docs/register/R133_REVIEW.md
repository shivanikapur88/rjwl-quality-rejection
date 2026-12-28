# R133 engineering candidate

Base d20e6c8705b60f3ac065992871173ac9e60fb6cd. No schema change. The register and assisted selection stay disabled, with two approval levels. All verification uses synthetic data on a disposable local service.

## Checks

- N1 and N2. Reverse the approved version currently in force. Older clients may echo its selection note. Reject different content and remove the note from the new reversal. A label without a reading must never acquire a claim that a reading changed. See RegisterR133Tests and the connected scenarios.
- N3. Check the signed source, maker, attendance, time and payload before considering historical delivery. While the reading is current, queuing still needs a live run check. Retry temporary source errors without blocking unrelated sends. A stale reading at Save remains refused.
- N4. Preserve a definite two-day refusal on the original tablet for review with its full number. An unresolved send still blocks handover. The message gives no authority to rebook.
- N5 and N6. Identify the shop in the open-shift breakdown, the summary CSV and the production links.
- N7 and N8. The expiry test has its own date and verifies refusal and absence from storage.
- N9 and N10. Preserve a press across a background receipt and distinguish queue actions by position, wheel details, short reference and time.
- N11. The connected run includes the assisted API checks and retains a separate log. Native printing hides controls. A receipt lacking the selection must not prove delivery.

## Decisions reserved for the plant

The existing two-day and five-minute limits remain. The plant must determine who can record an expired entry and how to handle stale readings at Save, changed allocations and delayed claims of an earlier capture. A signature proves the observation, not the tablet's actual time of Save. Keep casting date and shift mandatory at every stage even where this prevents a three-action booking. Do not expand approval authority, change machine choice, resolve competing allocations, activate outstanding catalogue combinations or connect a production feed. Prior open decisions remain open. No live use, parallel running or retirement of the sheets or DPR.
