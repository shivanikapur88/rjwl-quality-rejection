# R116 | Allocation and reporting controls

**Isolated review only.** Keep the register disabled in the release. No plant installation, live capture, parallel run or retirement of sheets or DPR. Two approval levels remain required. No SQL schema change.

## Publication and recovery

The Section Incharge updates the master between 09:00 and 10:00 IST. This does not authorise borrowing yesterday's rows. Keep carry off. The optional holiday, cut-off and partial-cell switches in R115 remain synthetic only. The publication API permits only the current production day. Earlier and future publication, morning coverage and final approval authority still require a decision.

For a synthetic rehearsal use confirmed rules, daily assignments, a validated maker file, a single GDC shop and a private absolute Register:AllocationJournal path ending in .json. Keep the separate approved matrix unchanged. The active Section Incharge needs direct shop membership. A cover assignment alone confers no rights. Register:AllocationPublishers can restrict rehearsal access by comma-separated positive user IDs. Outside synthetic mode publication requires all of the following additional configuration. No such authority ships with this release.

* Register:EnableAllocationPublishing explicitly enabled
* A positive Register:AllocationShopId matching the single active GDC shop
* A non-empty Register:AllocationPublishers allowlist including the requester

This describes code capability only. No activation has been authorised. Configure shared, protected data protection keys per the installation runbook. Only a single running API instance may own a journal.

Open To verify, Daily GDC allocations, Load allocation history. Choose an unquoted UTF-8 CSV using this exact header.

```text
Production day,Cell,Machine ID,Model ID,Cavity ID
```

Use an ISO date, configured cell and three positive integer IDs from the server's catalogue. The browser accepts up to 512 KiB and 5,000 rows. Review workbook labels are not server IDs. Enter a reason, preview additions and removals, then confirm. A ten-minute protected preview binds the actor, day, base version, rows, restore choice and reason. Any change requires a new preview. Permissions, day, roster and catalogue are checked again. Empty versions cannot be restored. In full mode a missing cell also blocks publication. A restore writes a new version for the selected day only. If the reply is lost, read history before retrying. Refresh other tablets and verify readiness.

Version zero is the baseline. Later parts contain one day's replacement rows. The atomic JSON head identifies the last committed revision. Startup ignores a part above that head, rejects missing committed parts and verifies the unchanged baseline. Historical reads use the version in effect at the validated save instant. History is retained without expiry. Monitor capacity and protect backups as described in INSTALL.md.

## Review controls

* Downstream link review identifies approved downstream losses whose machine rate cannot be assigned. Review proposed links offline. Do not infer upstream machines, transfer figures or cancel a loss.
* Later positive output in selection shows the next positive recorded quantity on a later production date for the same stage, machine and model, plus cell and cavity for casting. It is a raw count observation only. No later date in the selection leaves a blank. A setting-only day may appear. The original loss remains on its detection day.
* The HOLD register shows the provisional 24-hour review time and uses the server list timestamp when available. Refresh before acting. The existing conservative limit remains. No automatic release, extension or unapproved override.
* PT and FI use machining actual production excluding setting. The Plant Head comparison starts at the production-day boundary. The refreshed private browser and synthetic release remain separate.
## Awaiting plant decisions

* Resolve the MR crosswalk, unmatched rows and repeated subtotal. Confirm downstream machine mapping, daily allocation publication, partial updates, non-working days and treatment of offline punches predating a replacement list.
* Define the HOLD deadline precisely (elapsed 24 hours or end of following production day), overdue handling and transit expiry. Retain existing controls until confirmed.
* Confirm idle zero, missing production and next-production treatment across months. Confirm the cavity denominator period against the stage calculation sheet. Do not manufacture rates, move losses or infer missing counts.
* Confirm CRAM warning scope, GDC rework comparison day, designation-level access, final defect and rework wording, Hindi review, screen acceptance and revised DPR headings. Obtain explicit direction for arrivals after final month lock or without attendance evidence.
* Separate approvals remain necessary for physical acceptance, any plant installation, parallel running, live data and retirement of current records.
