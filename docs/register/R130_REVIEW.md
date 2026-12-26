# R130 engineering review

This is an isolated correction build based on R129 b0e1a8b. No plant installation, parallel running, live entries or replacement of the existing records is authorised. The shipped register stays disabled. Keep two approval levels. Treat the older decision tables as historical evidence. Use disposable databases and synthetic examples.

## Record integrity

An amendment now takes the root lock and records its creation order and approved decision frontier on its first version. These server-only members of the stored JSON do not change the maker payload or a retry. Existing rows lack that metadata. Review legacy ties instead of choosing a winner from the ID. Retain original histories and never mix writers. The regression tests exercise both snapshot modes and check the posted payload.

A new queued receipt older than two elapsed days is rejected. The 48-hour interpretation is an engineering boundary for rehearsal. Confirm elapsed hours versus production days and treatment at the final lock before trial. Lost replies retain receipt reconciliation. A known slow tablet clock keeps an unsent entry for review. The application cannot lock the device clock.

## Operating rules

* GDC and machining still require machines. PO, PT and FI rejections do not. Casting date, shift, cavity, model and automatic detection remain subject to trace rules. Do not remove old machine references.
* For an inactive daily allocation, the nominated publisher enters one machine row with model and die both zero. Active and idle rows for one machine cannot coexist. An allocation declaration is not a production count. Publication and restoration still use the station scope and explicit publisher IDs. Map only authorised Section Incharges. Published carry requires the controlled journal, configured shop and allow-list. It remains off in the release. Previous working day skips explicitly listed holidays. Do not infer a holiday from missing data. The current time limit remains a guard when no update arrives. Verify the 06:00 effective-day interpretation and reconcile earlier saves without changing receipts. Do not assume automatic retroactive reassignment.
* Review overdue HOLDs with the HOD, then Plant Head the next day. Routing is advisory and derived from existing timestamps. It does not send notifications, extend the provisional booking window, grant a new override, or release a wheel. Confirm initial limit, stopping event, final escalation clock and overdue recovery authority.
* In confirmed reports the prior month's rework outcomes stop at the final boundary. The opening inspection detail covers the previous month's approved pending work, using the original booking and outcome binding. Physical stock verification is still an external action. Resolve the verifier, evidence and treatment across multiple months before trial.
* Count completeness stays visible by shift. Compare excess over the day within matching groups. Combined CRAM uses actual machining output. Daily excess repeats once per contributing booking for traceability, never sum the repeated base or excess. Do not move a rejected wheel to a later day. Keep casting-date analysis separate from the detection date.
* A confirmed shop reader has only assigned shops. Do not use reciprocal cover as reporting access. Test each designation, including a single-shop account, before granting any wider visibility. Some legacy report headings refer to the whole plant. Do not treat scoped figures as plant totals.

## Acceptance still required

Run the unit, calculation, both SQL orders, browser, connected, kit, rehearsal, package and independent checks. Keep errors, timeouts and skips visible. Include the stale approval, zero-day, freeze, early/late clock, daily exposure and conditional formula probes. The formula checks reject known misleading forms. They are not a general proof of formula equivalence. Rehearse Excel, Hindi, IIS key persistence, barcode, printers, performance and device controls separately. Keep master reconciliation, names, sheets and working correspondence outside this repository. See INSTALL.md for the rollback boundary.

## Shop reader setup
Confirmed rules alone do not make an ordinary verifier a shop report manager. In an isolated synthetic rehearsal only, put the designated Quality Manager account IDs in Register:ShopReportManagers (comma-separated positive integers). Empty means none. Each ID must also hold the appropriate role and have assigned shops. The API must deny a maker even if listed and exclude other shops from report facts. Never populate this from the publishing list. The historical plant-wide workbook routes stay separate. Confirm the actual personnel mapping and prove scoped headings and export content before trial.
