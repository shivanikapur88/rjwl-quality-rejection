# R119 | Review and release controls

**Isolated review only.** Keep the register disabled in the release. No plant installation, live capture, parallel run or retirement of sheets or DPR. Two approval levels remain required. No SQL schema change.
## R119 changes

* The tablet receives allocations for the selected day and a distinct open shift day only. A correction, amendment or rebook for another date requests that date before opening. Reconnect if the lookup fails. Late responses must never replace a new screen. The API retains history for queued submissions.
* Use either Daily GDC mapping or Prepare by label. Clear the other input sheet below its header. Unhide all required columns and populated rows, expand groups and clear filters. Read cell references in the refusal. Legacy ID-only templates remain valid.
* Where setting uses all positive gross output and MR exists, trace MR and setting IDs under Check deductions. An explicit zero with losses retains Rejects at zero. No division by zero or transfer between shifts is permitted.
* A supervised roster warning identifies the casting station and shift. Check the master and roster. Do not invent an assignment for a non-working shift. Keep publication blocked until resolved.
* When omitted, approval levels default to two. Confirmed rules require two. Explicit one-level legacy exercises remain separate. Invalid levels and malformed publisher lists stop startup with a setting-specific message.
* A final month locks rejection figures. Recorded rework decisions and rework checks still reflect later PASS or FAIL outcomes, including changes to awaiting counts and pass percentages. Whether to freeze these tables or use the recording month remains open.

## Retained operating checks

1. Preview and restore inspect the proposed list against both shifts. In a supervised rehearsal a missing machine, invalid link or uncovered GDC station prevents publication. The controller repeats the inspection on confirmation. Outside a supervised rehearsal an uncovered machine is advisory pending the idle-machine decision. Normal catalogue and full-cell checks still apply.
2. With no usable morning allocation, check the selected day with the Section Incharge and have Quality check both shifts. Refresh after a valid publication. Verify the current list before retrying an uncertain delivery. Do not enter a duplicate punch.
3. The demonstration compares the HOLD confirmation with the selected shift. For placement in S1 and confirmation in S2, the earlier-shift warning first applies on the next day. The tablet uses the server confirmation and shift calendar.
4. Reconcile any delayed confirmation, unacknowledged booking or interrupted approval before retrying. Verify a single booking, automatic closure after approval and tag reuse only after closure. A blocked crossing requires Quality review. No authority for release or extension is implied.
5. Output exceptions includes local MR over actual machining and casting rejects over output even when another model hides the overrun. Review the MR and setting punches together. The summary keeps the recorded rate, including rates above 100%. Group totals repeat. Never add the repeated totals.
6. A repeated source within a downstream stage requires review. No inferred allocation, duplicated production or machine rate is authorised. Confirm whether the PO, PT and FI inspection step needs a machine field.
7. Daily label conversion is an offline preparation step using an independently authorised, date-specific reference. Never publish practice IDs. The register revalidates all CSVs.
8. Master reconciliation found 199 named pairs, 42 additional master pairs, four blank detail rows and two blank subtotal placeholders. No duplicate named subtotal was found. PO and FI example catalogues need approval.
9. Gross 200 less four setting gives 196 actual. Six MR leave 190 and 3.06%. PT and FI use 196. Cavity production uses casting by model and cavity within the selection pending the calculation sheet. Do not transfer losses to a later day.
10. Check offline replay against the detection day even after shift closure. During the two-day exception only HOD may approve. Keep the final lock. Escalate missing attendance or a final-month arrival.
11. Test direct access, cover, report downloads, clock restrictions, keyboard, Hindi and cross-tab recovery on an authorised diagnostic device. A checklist grants no rights.
12. Use disposable databases only. Verify the manifest, disabled register, two levels, browser assets, recovery, upgrade and rollback. Private reference workbooks never belong in this archive.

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

## R119 decisions and checks

1. The offline practice clock uses IST on the selected production day. HOLD creation is at 08:30 or 20:30. Simulated confirmation is at 08:45 or 20:45. A later selected shift advances the simulated confirmation. The connected register keeps server confirmation timestamps.
2. Gross machining below setting makes the denominator invalid. Trace all relevant punches in Output exceptions by day, shift, machine, model and booking. Gross input and setting totals are group values repeated for diagnosis. Never sum the repeated figures. An invalid group does not authorise a transfer.
3. The R112 morning carry description is superseded. The confirmed 09:00–10:00 update window is distinct from permission to publish or borrow assignments.
4. The board and new-entry form warn when a required GDC shift has no usable assignment. Refresh after publication. Ask the Section Incharge about an unlisted cell. Never guess a machine or cavity.
5. For delayed or overdue HOLDs, Quality should check tag, confirmation, receipt and approval before escalation. No automatic release or second booking. A provisional review time is not an approved business deadline.
6. Later positive output is limited to the selected period and shifts. A blank observation can mean no later matching output within that selection. Keep losses on the detection day.
7. The link review lists the source and number of bookings. Use the private roster validator for ambiguity, duplicates, wrong stages and missing codes. Matching counts alone cannot authorise rates.
8. Compare the station catalogue with the private review grid. Confirm the order, missing or repeated choices and language. PO and FI choices include examples.
9. All cavity denominators use matching model and cavity casting production in the selection. A casting-date cohort basis requires confirmation.
10. Record designation-level decisions and device results separately. The checklist does not assign rights. Check clock restrictions, offline handover, local file permissions and functional access on a separately authorised device.
11. The private HTML and reference workbooks stay outside the release. The example reports are fixed synthetic examples. Enter no live data.
12. Run unit, SQL, real API and practice suites on disposable fixtures. Check the new warning with r117-allocation.cjs against a loopback register. Run r111-output.cjs, r100.cjs, r116_screens.cjs and r116_links_test.py. Check the release manifest and rehearse both upgrade and fresh installation.

## Review controls

* Downstream link review identifies approved downstream losses whose machine rate cannot be assigned. Review proposed links offline. Do not infer upstream machines, transfer figures or cancel a loss.
* Later positive output in selection shows the next positive recorded quantity on a later production date for the same stage, machine and model, plus cell and cavity for casting. It is a raw count observation only. No later date in the selection leaves a blank. A setting-only day may appear. The original loss remains on its detection day.
* The HOLD register shows the provisional 24-hour review time and uses the server list timestamp when available. Refresh before acting. The existing conservative limit remains. No automatic release, extension or unapproved override.
* PT and FI use machining actual production excluding setting. The Plant Head comparison starts at the production-day boundary. The refreshed private browser and synthetic release remain separate.
## Awaiting plant decisions

Confirm publication coverage for idle machines and non-working shifts, any separate comparison across shifts, late rework reporting and any permitted approval fallback. Existing safeguards remain in force.

* Review 42 additional model–cavity pairs, four blank detail rows and two blank subtotal placeholders. All 199 named MR pairs matched. Confirm downstream machine mapping, daily allocation publication, partial updates, non-working days and treatment of offline punches predating a replacement list.
* Define the HOLD deadline precisely (elapsed 24 hours or end of following production day), overdue handling and transit expiry. Retain existing controls until confirmed.
* Confirm idle zero, missing production and next-production treatment across months. Confirm the cavity denominator period against the stage calculation sheet. Do not manufacture rates, move losses or infer missing counts.
* Confirm CRAM warning scope, GDC rework comparison day, designation-level access, final defect and rework wording, Hindi review, screen acceptance and revised DPR headings. Obtain explicit direction for arrivals after final month lock or without attendance evidence.
* Separate approvals remain necessary for physical acceptance, any plant installation, parallel running, live data and retirement of current records.
