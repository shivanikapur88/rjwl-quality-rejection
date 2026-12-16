# Round R94 — Management reporting

This internal build follows the local R92 and R93 work on 39a8392. The earlier handover remains unchanged. Use the synthetic examples only. There is no database migration, new privilege or change to the signed DPR.

## Reading the report

In the register, Management and the plant Quality Manager can open the Management tab, or use Sheets. Select the month and S1, S2 or both. Changing the shift clears the old report. Press Management report to recalculate. The administrator retains the existing download. An operator and a shop Quality Manager have no management export. A view button changes which sections appear and confers no access.

For the offline demonstration extract the whole ZIP, open 01-TRY-IN-BROWSER.html, then expand Management Report. This is a fixed June 2031 example. Practice entries never alter it. No server, credentials, installation or Node.js are needed. Select a language before starting practice. Excel and PDF are in English.

- Start with the executive figures. The month, shift, generation time and comparison baseline identify the snapshot. The headline is Machine Shop MR. Stage performance is shown separately when stage traceability is available.
- Select Plant Head, Quality review or Shift review, individually or together. Search matches section titles. Show all sections clears the filters. In Defect Pareto, select a defect to see the matching machines and grouped day, shift, model and casting-date detail. Back to report restores the previous view and focus.
- Printing expands the complete snapshot, including sections hidden by navigation. Download latest Excel report requests a fresh calculation for the selected month and shifts. If approvals have changed, refresh before reconciling and compare generation times. The offline Excel and PDF use the same fixed snapshot.
- In Excel, the filter on each populated primary table applies to that table alone. Filters do not change totals. The report is a snapshot with data bars, repeated print headings and frozen rows. Edit punches only in the separate worked-shift exercise.

## The 18 sections

| Sections | Use |
|---|---|
| Executive summary and Period trends | Recorded production day, preceding day, month to date, equivalent prior-month dates, trailing 7 and 30 calendar days and April year to date. Compare coverage before interpreting changes. |
| Shift comparison and Daily reconciliation | S1 and S2 use production dates including overnight S2. Rates use summed quantities. The calendar distinguishes missing days from zero counts. |
| Stage performance and Machine and cavity | Stage rates, machine, model, customer and cavity detail, and feedback on casting defects found at machining. Never total different stages or dimensions together. |
| Customer and model | Internal quality grouped by the configured customer mapping. These are not customer complaints. Unknown mappings remain unassigned. |
| Defect Pareto, Top five MR defects and Recurring MR defects | Full ranking and prior month quantities, top five including ties, and repeat bookings by machine. The priority group includes the row that first reaches 80%. |
| Machine defect heatmap | Counts by defect and machine, machine share, both rate scenarios and grouped MR detail. Intensity is relative to each block of up to five defects. Compare numbers across blocks. |
| HOLD and ageing and Open review | Machine Shop HOLDs raised during the selected period with hours to confirmation and closure, changed booking links, pending decisions, unclosed shifts and missing counts. This excludes carry-in HOLDs raised before the month. |
| Recorded rework decisions | Approved operations, historical decisions, current outcomes and pending or uncertain results. A repeat operation does not prove another wheel was recovered. |
| Plant Head review and Month-end adjustments | Baseline, movement, revised figures, percentage point changes, and approved amendment and reversal reasons with requester and approver IDs. The audit includes adjustments approved against the selected production month, even before the baseline. |
| DPR reconciliation and Calculation definitions | Approved-shift preview using register DPR logic, including open days. Compare with signed figures through the existing reconciliation process. Definitions explain unavailable measures. |

## Decisions and limits

In the worked example 200 wheels include four setting wheels. Ten total rejects include those same four. The gross-input scenario gives 6 ÷ 196 = 3.06%, with 190 accepted. If 200 were already net of setting, the same six would give 3.00%. The actual operator input remains unconfirmed. Neither rate is designated final. CRAM is reported separately. A missing or inconsistent denominator suppresses a rate. Only casting has cavity production. Downstream cavity reports show quantities only. A machine's share of MR is different from its rejection rate.

The comparison year starts provisionally in April. For a closed past month, the reporting date is its last calendar day. No-entry periods stay blank. Days with entries measure observed coverage and do not prove every scheduled machine has reported. The status panel flags production gaps and review items. Final sign-off requires independent reconciliation. Targets apply only when configured. No volume cutoff, cost per wheel or customer-complaint data has been assumed. No inferred recovery percentage, cost or customer field-failure rate is presented.

The sample has no operational HOLDs or amendments. Empty sections remain visible. Synthetic tests exercise changed HOLD links and closure time. Machine, model and customer labels use the available master lookup. Historical remapping is not reconstructed. The selected period and earlier months are read separately. A concurrent approval may require a refresh. Measure full-year query cost on the trial hardware before widening access.

## Release boundary

Keep the signed sheets and DPR in use. The report is for supervised synthetic review. Physical tablet acceptance, two-tablet replay and reconciliation, clock and network checks, historical mapping and production basis, HOLD timing, month-end decisions and approval of the final reporting layout remain open. No merge, deployment, live capture, parallel run or retirement is authorised by this review.

## Astra review evidence

The final browser bundle is `3126406694a02216` with 14 verified assets. The review used only synthetic fixtures. No mutation testing was run. The delivery includes a patch from 39a8392 with the local R92–94 work and a separate incremental patch for the exact R93 snapshot. Do not apply both.

| Check | Result |
|---|---|
| Unit | 686/686 including weighted shifts, missing denominators, Pareto ties, changed HOLD links and a 10,000-booking matrix |
| SQL integration | 287/287 on the initial R94 server build. Later report changes added the MR detail table, workbook data bars and a guard for partial reports. The complete SQL suite was not repeated after those changes. |
| Final connected walkthrough | 287/287 with 91 screenshots and axe on 15 screens |
| R59 screens and R77 rehearsal | 123/123 and 33/33 |
| Legacy and strict plant profiles | 68/68 and 29/29 |
| Recovery | 227 PASS lines on the final bundle |
| Report permissions and downloads | Operator access refused. Management S1, S2 and combined scopes, dedicated tab, changing scope and Admin download passed. |
| Browser kit | 11 scripts passed. The independent walkthroughs passed 53/53 per language, focus 9/9 per language, layouts 80/80 and additional cases 10/10. The operator screen checks covered 88 layouts. |
| Workbook | 27 edit scenarios passed. The independent review passed 72/72 after resuming a timed-out LibreOffice conversion with verified unchanged inputs. |
| Exports | 18 primary tables and their breakdowns matched the report data. The 10-page PDF passed bounds and content checks. The 35-file kit included 28 numbered synthetic screenshots and matching embedded Excel files. The monthly reference image is retained from the earlier kit. |
| Hindi | 1,225 screen sentences and 198 server refusals covered. Confirm plant terminology with the reviewers. |

The first run found a compatibility issue with a stage-only report and one large-volume test initially counted the new drill-down as a matrix block. Both were corrected. Visual inspection caught text in the Pareto priority column being formatted as a number. The final browser and PDF checks reject invalid numeric displays. A late refresh after Discard could replace the next form. It now updates the list without navigating away. A deliberately delayed read verifies that the next category and remarks survive. The earlier discard check waits for the refused card to disappear.

Concurrent attempts also hit the final approval deadline, a delayed HOLD refusal, an amendment screen wait, a screenshot timeout and an approval-helper timing assertion. The deadline still blocks Close until the queue is proven empty. Final passes do not establish timing reliability under concurrent load. The browser kit was served locally with external calls blocked. Physical delivery, direct opening on the recipient's computer, tablet acceptance and plant performance remain unverified.
