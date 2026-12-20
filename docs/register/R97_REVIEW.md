# R97 · Protect unsent entries during handover

This is a review build on R96 merge `ad38005`. Bundle `4182ca16f8b580b4` covers 14 assets. Changes are confined to tablet code, practice tooling, documentation and tests. No API, database, deployment or calculation change.

## Changes

| Finding | Behaviour to check |
|---|---|
| H1 · Draft during Close | The operator checks before opening the dialog, after confirmation, inside the Close sequence and after the outbox transaction before posting. A draft arriving late blocks the request. Only a newly created Close marker is released. An existing uncertain receipt keeps its identity. |
| H2 · Repeated Start | Starting the same station, date, shift and applicable machine selection returns to the existing stint. A change that would replace that stint is refused while local drafts remain. Use Back, then resume or explicitly discard them. |
| M1 · Storage unavailable | A failed or incomplete scan displays a warning and an unknown draft count. It cannot establish that the shift is clear. Valid neighbouring drafts remain accessible. Restore storage access or ask the Quality Manager before changing station or closing. |
| M2 · Retired options | Resuming a new entry clears an inactive model and its dependent cavity, or just the retired cavity. Review the warning and choose an active replacement. The tablet checks again before queuing. Practice rejects inactive choices on new submissions. Existing historical correction rules remain unchanged. |

The browser uses a temporary marker for each transition before its final draft scan. While the marker is present, Keep draft cannot report success. The form stays open. A refused request releases its marker. The two-minute expiry limits interference from a crashed tab. The existing outbox transaction continues to protect a real Save. The browser marker is local to a shared origin and browser profile. It cannot lock another device or replace receipt reconciliation.

## Earlier drafts

The connected register can show drafts associated with earlier stints to their original operator. They are read-only and show the original station, date and shift with a summary. Check them against the register and the paper record with the Quality Manager. A draft alone cannot establish whether a server booking exists. Never transfer it automatically to a new shift. An inaccessible or damaged record may need recovery assistance. Do not clear browser storage as a workaround.

The private practice file uses a separate R97 namespace. Finish or record any R96 practice observations before switching. Practice has simulated attendance and does not exercise the connected cross-tab Close workflow. Use invented entries only. Keep private materials outside source control.

## Verification

In the synthetic test environment, run the [practice checks](../../tools/register/practice/README.md) and the standard basic suite. Exercise both orders of opening the dialog and creating a draft, storage failure, late arrival after the outbox marker, no Web Locks, refused Close, and inactive catalogues. Check sign-out and shared-device isolation on the physical tablet before acceptance.

## Restrictions

Private review and supervised isolated synthetic diagnosis only. Physical acceptance, mixed-build checks, two-tablet rehearsal, machine and reporting decisions, operational reconciliation and all existing plant gates remain open. No main-branch merge, deployment, plant connection, parallel running, live capture or retirement of the existing sheets or DPR.
