# R86 operator review

Use the synthetic browser kit to check entry, correction and recovery wording. Extract the ZIP and open **01-TRY-IN-BROWSER.html** in Chrome or Edge. No server or Node installation is needed. If local scripts are blocked, leave the controls in place and use **02-Screens.pdf** and the numbered images instead. Keep all real names, numbers, files and plant data outside the kit and Git.

| Screens | Check |
| --- | --- |
| 01 | Choose station and S1 or S2. Quality chooses a machine on each applicable entry. |
| 02–05 | Review machining defects, one-wheel MR and CRAM, model, die, casting date, HOLD and correction. Verify the operator summary updates without double counting. |
| 06–10 | Check setting usage, rework points, weld reason and location, model production, GDC and PT. |
| 11–12 | Compare gross and net production. The simulator uses practice entries. The management export uses approved entries. |
| 13–14 | Report an issue and view its status. Use QM preview to resolve it and check My reports again. |
| 15 | Check station, date and shift before confirming handover. The browser preview leaves the shift open. |
| 16–17 | Repeat a punch, check the reminder, then try Back. Cancel in the dialog keeps editing. Discard changes exits. |

## On the register

Help describes the task. My Shift Summary takes the operator back to the shift or focuses the summary there. Back on a secondary reviewer tab returns to the first tab. The changed-entry prompt guards leaving an edited form. Ordinary Save can finish after Cancel. Check the saved entry and its status before entering it again. Cancelling a correction or rebook during the pre-send wait still prevents that send.

The last-save line shows the latest local save in this visit for the current shift. A match with the previous ordinary punch in the same shift within two minutes prompts a check. This reminder does not prevent a second wheel with the same defect. It does not replace the server receipt. The queue distinguishes a refused entry from one awaiting confirmation. Confirm handover checks the queue again.

Use **Report a Problem** for a station issue or **Report entry** to include the booking reference. Select a category and show the report to the Quality Manager. A manager with the appropriate shop in the same browser profile can open **Tablet problems** and mark it resolved. The report contains the category, location, available machine and reference, owner key, time and resolution state. No attachment, free text or booking payload is collected. Browser storage can be cleared. This prototype provides neither cross-device delivery nor an audited support log. Use the existing escalation process if storage fails. The practice build uses temporary reports and a simulated manager. Reset or reload clears that practice view.

## Decisions still needed

- Confirm the machine master privately and validate the catalogue, shifts, casting history and cutover procedure.
- Confirm whether the proposed time found needs recording. The register records server receipt time. The practice field is illustrative.
- For 200 gross including four setting wheels, 196 remain in the denominator. Six MR rejects leave 190 good. The rate is 6 ÷ 196 or 3.06%. Confirm whether operators enter 200 gross or 196 net. Production by cavity is unavailable. Keep the model and customer rates separate from cavity counts.
- Confirm the rules for month-end approvals, offline entries, setting quantities, rework and the revised DPR. Verify PT and FI wheel identification and reconcile a worked shift with Quality.

Keep both PRs in draft and the existing sheets and DPR in use. The supervised release-signed diagnostic on an isolated synthetic instance still needs the physical tablet. Check navigation, Hindi, offline recovery, reports, handover, queues, receipts, storage v7 and mixed builds separately. Plant installation, parallel running and live capture remain on hold pending acceptance, including the two-tablet rehearsal and network tests.
