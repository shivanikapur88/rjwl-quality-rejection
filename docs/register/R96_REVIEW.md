# R96 operator and management review

The local change set follows R94 and includes the generic private-review builder from R95. The tablet bundle is `66249feffbd21625`. There is no server, database, schema, rate or permissions change. All deployment and operational holds remain in place. Keep the plant sheets and DPR in use.

## Operator checks

1. **Recovery.** Change fields on an ordinary new entry, close the tab and sign back in to the same open stint on the same browser profile. Choose Resume draft and check the fields. The register never submits a draft automatically. Review any choice that has since become unavailable. Corrections and amendments use their existing workflow.
2. **Duplicate protection.** Two tabs sharing a draft use the same draft identity. The durable outbox arbitrates the save. Separately created similar entries within two minutes get an advisory warning. This comparison ignores remarks and detection time. It cannot prove whether two physical wheels are the same.
3. **Recent choices.** Try the last three machine and model shortcuts. A shortcut requires an explicit tap and is restricted to available choices for that station.
4. **Cavities.** Change the model after selecting a cavity. Check that an obsolete selection clears. If the cavity cannot be read, use HOLD and follow the Section Incharge process.
5. **Defects.** Search for two words in reverse order. Check the match count, hidden-selection warning, Clear search and the selected outline.
6. **Progress.** Compare draft, local, returned and machine counts against the listed entries. An uncounted machine needs checking with the operator. The list does not establish that every machine ran.
7. **Shift reminders.** Check ten minutes before the next shift and again at the boundary, including overnight. The warning does not switch the shift or change a punch.
8. **Save confirmation.** Compare station, date, shift, short reference and entry details. A tablet save can still be waiting for its server receipt. Check Alerts before entering anything again.
9. **Clock.** With a connected server sample, a difference over two minutes triggers a warning. Check the tablet clock before continuing. The practice clock is simulated.
10. **Storage and connectivity.** Browser space is an estimate. Less than 10 MiB triggers a warning. Unknown space and a browser network signal give no guarantee of a successful write or delivery.
11. **Layout.** Check keyboard focus, selected controls, wrapped defect names, 48-pixel search and shortcut targets and the cavity grid in English and Hindi.
12. **Management.** Open the machining management report, select a defect in the Pareto table, filter by machine and check the heatmap against MR detail. A mismatch or unavailable quantity needs investigation. Back to report restores the prior selection. Print and Excel cover the full report scope.

## Data handling and limitations

The operator's new-entry draft is stored as browser data on the device, scoped to owner, station, production day, shift and attendance stint. An older tab draft is migrated when that stint is read. Save, successful HOLD and confirmed discard clear the draft. A failed ordinary save after cancelling follows the existing re-entry notice. Recovery depends on intact browser storage. Clearing storage, changing browser profiles or ending the stint can prevent recovery. Local storage is not encrypted by the application. The owner filter separates views, but is not a device access control. Confirm shared-device retention, sign-out and end-of-stint handling before any plant use.

Practice reopens drafts for the same simulated shift. Reset clears that practice namespace. Shared anonymous claims protect against duplicate saves between practice tabs. A browser crash between reserving and saving can leave an unresolved claim in practice. Do not infer a plant booking from a simulator response. Use invented entries only.

The private package contains a guide, one self-contained HTML file and a machine confirmation worksheet. Keep it outside Git and on approved devices. The generic code includes no private lists. Station assignments, model restrictions, effective dates, missing machine identifiers, the machining production basis and outstanding plant decisions still require confirmation. The simulated management example and downloads are independent of the practice entries.

## Acceptance boundary

Exercise the release-signed tablet on an isolated synthetic instance under supervision. Check storage exhaustion, switching users, clock changes, restart recovery, loss of network, receipt reconciliation, Close and handover. Rehearse two tablets and mixed builds separately. Desktop browser evidence cannot establish physical acceptance. No merge into main, plant installation, parallel run, live data capture, dashboard publication or retirement of existing records is authorised by this review.
