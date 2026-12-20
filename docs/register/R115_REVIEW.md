# R115 | Synthetic register review

No plant installation, parallel running, live capture or withdrawal of paper sheets or DPR. The release ships disabled with two approval levels. Use the [installation guide](INSTALL.md) only for an authorised isolated rehearsal. No schema change.

## Daily allocations

The Section Incharge updates the list from 09:00 to 10:00 IST. This establishes the update window. Authority to reuse an older allocation, the cut-off and the treatment of an incomplete list still need confirmation. Without a valid allocation, hold the affected entry and escalate to Quality. The system cannot infer an assignment from a missing row.

1. Carry stays off by default. Register:AllowPreviousAllocation is restricted to synthetic confirmed rules. A test may set Register:DailyAssignmentBy in HH:mm, default 10:00 IST. Do not enable carry for live data.
2. For a synthetic test set Register:AllocationJournal to a new absolute private .json file outside the application with an existing parent directory. RequireDailyAssignments, ConfirmedRules, SyntheticData and a valid MakerFlowPath are required. Use one GDC shop and one API instance. The assigned Section Incharge opens To verify → Daily GDC allocations → Load allocation history. Choose a UTF-8 CSV with the exact header below, today's production date as YYYY-MM-DD, one configured cell and numeric IDs from the synthetic catalogue. Use plain unquoted fields with no embedded commas. The limits are 5,000 rows and 512 KiB in the browser. Check the changes, enter a reason, preview and confirm. Publication applies without restarting. Refresh the other tablets, then check trial readiness. Publication alone cannot authorise a booking. Without the journal the baseline file still loads at startup.

```text
Production day,Cell,Machine ID,Model ID,Cavity ID
```

3. Register:AllocationHolidays accepts comma-separated ISO dates during a carry test. Each explicitly skipped previous date moves the lookup back one day. There is no automatic weekend rule. An absent working day stops fallback. There is no carry onto a listed holiday.
4. For partial rehearsal only, enable Register:CarryMissingCells with carry. Each submitted cell replaces all its rows. Today's other published cells remain. Only unpublished cells can borrow the previous eligible list before expiry. Without partial mode submit a complete list. Full trial readiness continues to check cell and machine coverage.
5. The journal starts with version zero from the baseline. The history includes UTC time (displayed in IST), actor ID, reason and restored version. A rollback copies the chosen day's rows into a new version. Restoring an empty baseline clears that day's publication and may stop booking or reactivate synthetic carry. Check the preview. Competing changes require a fresh read. After a lost response inspect history before retrying. Keep a private backup. The file is rewritten on publication and has no automatic retention policy. Monitor storage. Keep the baseline unchanged across restarts.
6. A qualifying offline rejection uses the snapshot in effect at its validated save time. The journal cannot establish assignments before its creation. Retry tests should include a replacement list and a rollback. Preserve all ordinary attendance, clock, approval and month-end checks.
7. The server derives the start from the shift calendar. On the tablet, elapsed time since the server sample drives expiry. A missing sample or material clock jump blocks carried choices until refresh. Dated and explicitly published rows keep their own validity.

## Further checks

8. Readiness collects machines, station changes and activity history once per inspection. Check again under the write lock. No result cache survives a request.
9. Check pending HOLD closure after an approved amendment adds a tag. Follow the chain to its original booking and recheck the effective record, including reversal and tag reuse.
10. Rebook retries check for a matching receipt again if readiness fails while another copy is committing. A different request must never receive that receipt.
11. Output exceptions put Cell after Stage in the browser and report. Verify with the practice output test.
12. Run the basic suite only. Set R79_MEASURE to a private JSON output path. Compare refreshToPage51ByOneThroughRead separately from the 50-page loop, the row query and a single page. These are server measurements. Record CPU limits, concurrent load and memory. Validate the release manifest, compressed assets, service worker and disabled defaults. Use the new RegisterR115Tests, r114-expiry and r115-allocation probes alongside R114 coverage.

## Confirmed controls retained

Machining uses gross input and deducts setting once. PT and FI use actual machining production. Plant Head comparison starts at the production-day boundary. HOLDs need confirmed cavity and maker booking, with reuse only after closure. Keep qualifying offline rejections on the original detection day. No widening of final-month, identity or clock checks.

## Awaiting plant decisions

* Resolve the MR crosswalk, unmatched rows and repeated subtotal. Confirm downstream machine mapping, daily allocation publication, partial updates, non-working days and treatment of offline punches predating a replacement list.
* Define the HOLD deadline precisely (elapsed 24 hours or end of following production day), overdue handling and transit expiry. Retain existing controls until confirmed.
* Confirm idle zero, missing production and next-production treatment across months. Confirm the cavity denominator period against the stage calculation sheet. Do not manufacture rates, move losses or infer missing counts.
* Confirm CRAM warning scope, GDC rework comparison day, designation-level access, final defect and rework wording, Hindi review, screen acceptance and revised DPR headings. Obtain explicit direction for arrivals after final month lock or without attendance evidence.
* Separate approvals remain necessary for physical acceptance, any plant installation, parallel running, live data and retirement of current records.
