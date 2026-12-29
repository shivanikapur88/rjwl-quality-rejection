# R134 production integration rehearsal

This build has no plant approval. Keep the register disabled, both approval levels configured and machine assistance off. Leave the source path unset. The register has no dashboard credentials and no PLC or dashboard write path. There is no schema change from R133. Keep using the existing sheets and DPR.

## Operators

In the assisted synthetic profile choose GDC or machining and select or scan an assigned machine. Check the displayed observation time, origin, mapping revision, part and quantity. GDC can suggest an allocated cell and cavity. Only an independent setup record can supply a physical die. The internal die identifier denotes a model and cavity combination. Treat missing tools as unknown. Check the wheel, even if the screen preselects a value.

For production the maker can confirm the displayed positive gross quantity and save in one action, or copy it for review. Typing a quantity removes the shortcut. This uses the normal Save and approval paths. If the run changes, review the machine and wheel again. A later reading on the same run does not replace the number chosen. For a rejection, use the existing Repeat action and confirm casting date and shift. One booking is one wheel. Use HOLD for an unreadable cavity.

## Engineering rehearsal

Run from a source checkout. Keep inputs and generated state in separate private temporary directories, outside Git and web roots.

1. Run python3 tools/register/bridge_check.py. The fixture function builds a complete synthetic example. Provide an aware timestamp in the current production shift for a current snapshot.
2. Run python3 tools/register/production_bridge.py EXPORT.json DIRECTORY. Only schema 1 with synthetic true is accepted. A single sequence covers the entire inventory. Replaying the latest unchanged input is safe. Retain the SQLite journal across restarts. Never reset it to force a disputed count through.
3. In the isolated register test profile point Register__AndonSnapshot at DIRECTORY/preview.json and enable Register__EnableMachineAssist. Give the API read access only to the preview. The file holds eligible suggestions. The service checks attendance, product, allocation, freshness and the protected observation at Save. Tests in tools/register/e2e/r132-assisted.sh require newly created disposable loopback databases.
4. Open DIRECTORY/review.html privately. This is a point-in-time comparison against approved quantities supplied in the export, not a live list. Re-export after approvals. Never import from the review page. When a comparison cannot be made, the difference is absent. On collector failure, stop presenting the export and investigate. The API has a five-minute freshness limit. Do not republish old data with a new timestamp.

## Source contract

The caller must attest to an inventory, exclusive gross-wheel basis, exact counter owner, current shift, time basis, revision, anomaly state and physical setup history. The module cannot establish those facts from an editable target. It does not discover absent inventory outside that supplied, establish working days or pull register approvals automatically. Supply exactly one applicable mapping per machine. Include every authorised machine, even when its observation is missing. Use separate named operations only when they do not double count wheels. The local synthetic calendar uses 06:00 and 18:00 IST. Match the register calendar before any future use.

| Input | Use | Exclude or hold |
|---|---|---|
| Monitor | Unique positive production increments and independent shift total | Planned quantity, borrowed shift targets, raw counter as output |
| V15 | Opening baseline plus unique increments reconciled with shift total | Unexplained baseline, reset or gap |
| LTM and VMC | Replace a machine shift observation by revision | Summing snapshots, missing values coerced to zero, frozen counters |
| Assignment and mapping | Effective period, verified part, active pair and cell | Unverified aliases, duplicate identities or tool inferred from cavity |
| Changeovers | Contiguous verified intervals with opening and closing counter checks | Never split a machine count or infer a per-cavity allocation |

Each export has sequence, received, day, shift, inventory, machines, allocations and approved arrays or fields as in the fixture. Preserve timestamps with offsets. A later source revision that changes an accepted event, setup, mapping, counter direction or an already reported approval requires review. Separate revision history remains in observations.sqlite. Allocation conflicts detected during export stay on the review page with no suggestion. Conflicts arising against the register's current allocation also get the existing tablet comparison. No missing count is converted to zero. Multiple setups have a history for review with no automatic quantity. A verified zero needs manual confirmation. A source observation has no approval power and cannot update the DPR.

## Decisions and rollback

Confirm the installed versions, gross counter meanings, physical tool identity, calendar, assignments, authoritative operation per wheel, and changeover records. Keep source priority, residual master discrepancies, late/offline exception authority and other unanswered plant decisions open. Do not enable automation to resolve a conflict. The five-minute reading and two-day entry controls remain in force.

Rehearse R133 and R132 upgrades and reversals only with disposable copies. Stop writers and reconcile pending entries first. Preserve matching database backups, allocation journal, source journal, configuration and application protection keys. Earlier versions may discard new evidence fields on edits. Restore a matching pre-upgrade set, not mixed writers. Never assume a rehearsal authorises deployment.
