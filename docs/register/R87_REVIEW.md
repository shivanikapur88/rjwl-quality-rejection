# R87 operator and Quality review

See [R88 corrections](R88_REVIEW.md) for the updated draft, HOLD and management workflows.

Use synthetic data only. No release or plant operation is authorised. Keep paper and DPR recording in place.

## Setup and boundaries

Apply `db/28_upgrade_master_register_r87.sql` to the disposable master database before the API update. Then run db/15 on all three databases with the API principal and check readiness under that identity. Repeating the scripts preserves records. Resolve duplicate open tags with Quality before retrying a failed upgrade. The new issue table is separate from submissions. Detection time is an optional plant-local minute in the existing version payload. The API checks the shift window, including midnight rollover, and refuses future times. Receipt time is still recorded independently. Old entries and older clients may omit detection time. Keep mixed builds supervised separately.

## Operator checks

1. Choose S1 or S2 and a station. Use New entry to reach the punch choices. Review the personal shift figures, list completeness, pending ages since original submission and the checklist. A missing personal production count does not establish that a machine ran. Check with the team.
2. Search the current list or select one of up to three recently used choices. Recent choices are scoped to the signed-in operator, station, action and category or operation. Only names still offered are shown.
3. After a rejection or rework, use Repeat last entry. Check the details before Save. A new number is generated. Remarks and detection time are cleared. Similar punches within two minutes carry a reminder. Repeat is unavailable for production, transfers, leak tests and WIP counts.
4. Ordinary forms keep their draft in this browser tab for the current operator and shift stint. Use Keep Draft to leave intentionally. A duplicated tab must not send the same draft again. Resume it on this shift. Back and Cancel ask before discarding edits. Drafts are excluded from counts and the submission queue. Finish or discard them in this tab before handover. Signing out clears drafts. Closing the tab may erase them. If a choice is no longer available, choose again. Other devices cannot see drafts. Never rely on a draft as evidence of a save.
5. Report a Problem records a category, station, day, shift and available machine or booking reference. A successful server acknowledgement is required. If no confirmation appears, check Alerts before retrying. Inform Quality directly when offline. Earlier local reports stay in the earlier tablet list.
6. For an unreadable cavity, physically separate the wheel, attach a unique tag, select Record HOLD and wait for the confirmation screen. The Quality Manager records the cavity after confirmation by the Section Incharge. The tag is an operator-supplied reference. The software cannot verify the physical wheel or the verbal confirmation. Select the model and verify the cavity against its active dies. Confirmation never creates a booking. The tag remains reserved in that shop until Close HOLD links an approved rejection for the matching tag, production day, shift, station, identified machine, model and cavity. Quality must check the physical identity. Release without a booking is confined to synthetic practice. Creation, confirmation and closure are audited.
7. Alerts shows the operator's own shared reports. Quality alerts shows reports in the reviewer's assigned shops. Open reports and unfinished HOLDs stay visible. Recent resolutions and closures are listed for 30 days. Reopen the list to refresh it. No push notification is sent. Issue history does not change shift closure or financial figures.

## Browser kit

Extract and open 01-TRY-IN-BROWSER.html in Chrome or Edge. The simulated register runs without installation or a server. QM preview, handover and calculations are demonstrations. Reset, reload and language change clear the practice session. Use the PDF if local HTML is blocked. Keep real machine lists and plant records outside the demonstration and Git.

## Acceptance still needed

Confirm the machine master, casting calendar, limits, detection-time policy, HOLD responsibilities and physical handover. Confirm whether the operator punches gross or net production. Keep the existing DPR basis until approved. Check paper reconciliation, missing rework mappings, PT and FI identification, offline queues, receipts, Close, device and network performance on the supervised tablet and in the two-tablet cutover rehearsal. These corrections require separate review.

## Management review

In Sheets, select a month and S1, S2 or both. Choose Management report. Use the section headings to expand details. Print or save PDF includes every section. Download latest Excel report reads the server again, so a new approval can change the figures. Compare generation times before comparing versions. Administrators can download the workbook from the dashboard. The API allows Management, the plant Quality Manager and the administrator. An operator cannot retrieve the plant report or the export.

- The scope is the Machine Shop. S1+S2 leaves out legacy A/B/C. The approved view follows replacement and reversal chains. The open queue and test decision counts are separate.
- Punched is the entered production count. MR excludes setting. For a gross punch, divide MR by punched less setting. For a net punch, divide MR by punched. Both are shown until the plant confirms which basis applies. A missing production count for a model, day and shift or an impossible denominator suppresses the affected percentage. A blank rate is never a zero. Approved counts can be incomplete while the shift is open. No report can infer production for an entirely absent shift.
- Customer subtotals use sums before division. Model customers come from the configured mapping. Unassigned models remain visible. Compare daily counts and the month total with the official reconciliation in Sheets.
- The five leading MR defects and any tied for fifth show their share and cumulative share. Remaining defects are grouped. Machine and cavity counts include CRAM found at machining separately. No production count exists per cavity. Repeated defects count bookings for a machine and defect. They do not establish repeated failure of a specific wheel.
- Recorded rework decisions count historical test decisions on the selected bookings, including earlier versions. Pass percentage is passes divided by all recorded outcomes. Use it for test activity only. It cannot establish the recovery rate for unique wheels.
- Plant Head review uses the production-day boundary in IST after the configured lock days, capped at the start of the current production day. This review convention is provisional. A change includes new approvals, amendments and reversals. It does not reconstruct a previously signed or published DPR. Confirm the baseline and layout before adopting a Plant Head statement.
- The offline example uses the June 2031 synthetic S1 fixture. Its fixed report and workbook agree independently of the browser's practice punches. For 200 punched, 4 setting and 6 MR, the gross interpretation gives 6 / 196 or 3.06%. The net interpretation of the same 200 gives 6 / 200 or 3.00%. In the physical example, 200 gross leaves 190 after setting and MR. Confirm the counter definition before choosing a rate.

Machine, day, model, defect and casting feedback breakdowns accompany the management figures. Check missing counts separately from confirmed zero. A zero on an idle machine without a model does not cancel other valid rates. The prior month and a configured monthly target (Register:MachiningTargets:YYYY-MM in percentage points) provide context. Leave targets unset until approved. Compare recorded rework activity with outcomes still in force.

## Presentation checks

The operator selects a defect or a rework cause using an equal-height grid. Selected items use a tick, a dark border and a tinted background. The native radio input retains keyboard operation and the system appearance in forced-colour mode. The narrowest phones show a single column. Verify catalogue spelling, touch spacing and selection visibility on the release tablet. The operator summary highlights the defect and its quantity together.

In the offline folder, open Management Report · Worked Shift above Start Your Shift. The PDF prints all nine sections, even when collapsed. Management-review.xlsx uses one tab per section with the baseline, issue time, rate definitions and frozen headings. All percentages use percentage points in the exported data, so 3.06 is displayed as 3.06%. The worked shift contains its own formula sheets. The blank master keeps equipment numbers as text for leading zeros. Keep completed master files outside the review folder and Git.
