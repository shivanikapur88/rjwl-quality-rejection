# R114 | Isolated release review

Base a7be863 (R112). No database migration. No change to deployment authority. Keep existing sheets and DPR in service. The release candidate is restricted to isolated evaluation.

## R114 corrections

* The shift screen monitors a queue even when it starts empty. Its four-second refresh checks owner and visit, including while offline. A failed read withdraws the delivery assurance. Refreshing a blocked handover does not request a send. The scheduled delivery timer still runs independently.
* The previous allocation switch requires synthetic data both at startup and during evaluation. Leave it off. Only the carried production date expires at the deadline. A different date must use its own assignment.
* Start, new operator submissions and rebooks check supervised readiness again inside the relevant lock at the timestamp used for the write. Corrections and submissions also recheck temporary assignment eligibility. Eligible queued rejections keep their validated save instant. Existing receipt replay takes precedence.
* HOLD recovery reads shop and date scoped tag metadata first. It loads only matching booking families, preserving version history, amendments, reversals and ownership checks. This narrows materialisation without a schema change. SQL still needs to inspect tag metadata.
* The browser regression exercises the scheduled send separately from refresh. The SQL regression crosses the deadline during a rebook and checks both the original and replacement. Use R79_MEASURE for the 20,000-booking workload. A passing test on an isolated server does not establish plant capacity.

## Controls carried forward

1. Approval settings. The packaged API keeps the register off and two levels configured. Use explicit two-level review for confirmed rules. Legacy one-level test coverage remains separate.
2. Installation and recovery. Follow INSTALL.md and the database runbook through 28, then 15 in each database. A healthy disabled API does not certify trial readiness.
3. Reports and handover. Detect contradictory machine output before grouping by model and customer. Show mixed-basis and count conflicts together. Include the casting cell on output exceptions. A held entry requires individual review and blocks Close. Bulk Send applies only to retryable entries.
4. HOLD. An approved, matching rejection whose automatic close was interrupted is visible in the issues list under Approved, closure pending. The list does not close anything. Open the issue, select the matching booking and use Close HOLD as an authorised Quality Manager. The server rechecks ownership, effective version and eligibility. If the match is uncertain, keep the tag reserved and investigate. Never repeat approval just to retry closure. No background retries were added.
5. Allocation. Yesterday's list is excluded by default. Section Incharge supplies the dated allocation between 09:00 and 10:00 IST. Load a complete, validated snapshot and refresh the tablet after an authorised change. The server reads the file at startup. Replacing a file on disk alone does not reload it. In an isolated test only, Register:AllowPreviousAllocation can exercise the previous calendar day from 06:00 until the configured cut-off, default 10:00 IST. Any published row for today supersedes all carry. An incomplete list therefore blocks missing combinations. A stale tablet cannot authorise its own assignment. The server checks the loaded snapshot, using a qualifying queued rejection's original save time for the deadline. No historical publication timestamp is inferred.
6. Trial rebook. For a new replacement, check full destination-day readiness in addition to local validation. Existing matching receipts can be retrieved after readiness changes.
7. Master validation. Keep the private workbook, rows and staged output outside source, test fixtures and distribution. A successful structural check does not approve the catalogue or resolve the MR crosswalk.
8. Rehearsal. Check old schema upgrade, permissions, fresh installation and R114 to the previous compatible application and back application recovery on throwaway databases. Application rollback does not prove recovery after live writes.
9. Release verification. Check source and published service worker, release inventory, disabled defaults and hashes. Exercise report exports and cross-tab handover against the published assets. Keep automated results separate from physical tablet acceptance.

## Confirmed controls retained

Machining uses gross input and deducts setting once. PT and FI use actual machining production. Plant Head comparison starts at the production-day boundary. HOLDs need confirmed cavity and maker booking, with reuse only after closure. Keep qualifying offline rejections on the original detection day. No widening of final-month, identity or clock checks.

## Awaiting plant decisions

* Resolve the MR crosswalk, unmatched rows and repeated subtotal. Confirm downstream machine mapping, daily allocation publication, partial updates, non-working days and treatment of offline punches predating a replacement list.
* Define the HOLD deadline precisely (elapsed 24 hours or end of following production day), overdue handling and transit expiry. Retain existing controls until confirmed.
* Confirm idle zero, missing production and next-production treatment across months. Confirm the cavity denominator period against the stage calculation sheet. Do not manufacture rates, move losses or infer missing counts.
* Confirm CRAM warning scope, GDC rework comparison day, designation-level access, final defect and rework wording, Hindi review, screen acceptance and revised DPR headings. Obtain explicit direction for arrivals after final month lock or without attendance evidence.
* Separate approvals remain necessary for physical acceptance, any plant installation, parallel running, live data and retirement of current records.
