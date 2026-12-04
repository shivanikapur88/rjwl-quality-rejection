# Register walkthrough screenshots (synthetic data only)

Every figure, name and code in these screenshots is synthetic (`Register:SyntheticData=true`, accounts and machines from `seed.js`).

| Screenshot | Width | What it shows |
|---|---|---|
| [01_sign_in_phone.jpg](screenshots/01_sign_in_phone.jpg) | phone 390×844 | Sign-in: each person signs in with their own ID and password or PIN; nobody picks a name from a list. |
| [02_operator_start_tablet.jpg](screenshots/02_operator_start_tablet.jpg) | Android tablet portrait 800×1280 | Operator: start the shift at a station with the machines run (two GDC casting machines). |
| [02_operator_start_phone.jpg](screenshots/02_operator_start_phone.jpg) | phone 390×844 | Operator: start screen on a phone. |
| [03_operator_reject_form_tablet.jpg](screenshots/03_operator_reject_form_tablet.jpg) | Android tablet portrait 800×1280 | Operator: a casting reject chosen from the GDC Stage defect list (no free text), with the model and the die that cast the wheel. |
| [03_operator_reject_form_phone.jpg](screenshots/03_operator_reject_form_phone.jpg) | phone 390×844 | Operator: the reject form on a phone. |
| [04_operator_refused_duplicate_landscape.jpg](screenshots/04_operator_refused_duplicate_landscape.jpg) | Android tablet landscape 1280×800 | Failure case: a second production count for the same machine and shift is not accepted; the operator reads why and discards it. |
| [05_operator_shift_landscape.jpg](screenshots/05_operator_shift_landscape.jpg) | Android tablet landscape 1280×800 | Operator: the shift screen; punch buttons for the station, the machine board (count, rejects, state in words) and the entries with their state. |
| [05_operator_shift_tablet.jpg](screenshots/05_operator_shift_tablet.jpg) | Android tablet portrait 800×1280 | Operator: the shift screen on a tablet held upright. |
| [05_operator_shift_phone.jpg](screenshots/05_operator_shift_phone.jpg) | phone 390×844 | Operator: the shift screen on a phone. |
| [06_qm_review_desktop.jpg](screenshots/06_qm_review_desktop.jpg) | desktop 1440×900 | Quality Manager: entries to review for a shop, day and shift; Ratify & approve, Return (with a note) or Void as duplicate (with a link). |
| [06_qm_review_landscape.jpg](screenshots/06_qm_review_landscape.jpg) | Android tablet landscape 1280×800 | Quality Manager: review on a tablet in landscape. |
| [06_qm_review_phone.jpg](screenshots/06_qm_review_phone.jpg) | phone 390×844 | Quality Manager: review on a phone. |
| [07_operator_returned_tablet.jpg](screenshots/07_operator_returned_tablet.jpg) | Android tablet portrait 800×1280 | Operator: an entry returned with the Quality Manager's note, ready to correct. |
| [08_operator_handover_tablet.jpg](screenshots/08_operator_handover_tablet.jpg) | Android tablet portrait 800×1280 | Operator: hand over — what is pending, returned, missing, unconfirmed or still on tablets, and each machine's state. |
| [09_qm_handover_desktop.jpg](screenshots/09_qm_handover_desktop.jpg) | desktop 1440×900 | Quality Manager: handover and shift close, with the machine states and who worked which station and machines. |
| [09_qm_handover_phone.jpg](screenshots/09_qm_handover_phone.jpg) | phone 390×844 | Quality Manager: handover on a phone. |
| [11_qm_amendment_no_self_approval_desktop.jpg](screenshots/11_qm_amendment_no_self_approval_desktop.jpg) | desktop 1440×900 | Quality Manager: an amendment of a posted entry (reason required); its author cannot approve it — the plant QM does. |
| [12_operator_lost_answer_tablet.jpg](screenshots/12_operator_lost_answer_tablet.jpg) | Android tablet portrait 800×1280 | Failure case: the server stored the entry but its answer was lost. The tablet looks the entry up by its id, finds it stored, removes its own copy and shows the server copy once. |
| [13_operator_offline_saved_tablet.jpg](screenshots/13_operator_offline_saved_tablet.jpg) | Android tablet portrait 800×1280 | Offline: the entry is saved on the tablet first (state "Saved on this tablet"); nothing is lost while the network is down. |
| [14_operator_close_blocked_tablet.jpg](screenshots/14_operator_close_blocked_tablet.jpg) | Android tablet portrait 800×1280 | Offline: the shift cannot be closed while an entry is still on the tablet. |
| [15_sign_in_entry_waiting_phone.jpg](screenshots/15_sign_in_entry_waiting_phone.jpg) | phone 390×844 | Recovery: the app was closed with an entry still on the tablet; on reopening, the sign-in screen says one entry waits to be sent. |
| [16_operator_shift_machining_tablet.jpg](screenshots/16_operator_shift_machining_tablet.jpg) | Android tablet portrait 800×1280 | Operator (machining): entries across the machining line, leak test, rework bay and WIP store in one shift. |
| [16b_qm_handover_machining_desktop.jpg](screenshots/16b_qm_handover_machining_desktop.jpg) | desktop 1440×900 | Quality Manager: day 1 in the machining shop, closed: two machining machines with counts; the leak testers need none. |
| [17_morning_desktop.jpg](screenshots/17_morning_desktop.jpg) | desktop 1440×900 | Morning meeting (management, read only): rates with the working, open shifts, top defects, decisions waiting, leakage and rework. |
| [17_morning_phone.jpg](screenshots/17_morning_phone.jpg) | phone 390×844 | Morning meeting on a phone. |
| [18_period_desktop.jpg](screenshots/18_period_desktop.jpg) | desktop 1440×900 | Period report: Σ rejects ÷ Σ production, and die-wise casting-origin rejects with exposure. |
| [18_period_phone.jpg](screenshots/18_period_phone.jpg) | phone 390×844 | Period report on a phone. |
| [19_operator_shift_hindi_tablet.jpg](screenshots/19_operator_shift_hindi_tablet.jpg) | Android tablet portrait 800×1280 | Hindi: the operator's shift screen in Hindi (defect, model, die and machine names stay as on the sheets). |
| [19_operator_shift_hindi_phone.jpg](screenshots/19_operator_shift_hindi_phone.jpg) | phone 390×844 | Hindi: the operator's shift screen on a phone. |
| [20_operator_reject_form_hindi_phone.jpg](screenshots/20_operator_reject_form_hindi_phone.jpg) | phone 390×844 | Hindi: the reject form. |
| [21_qm_handover_hindi_landscape.jpg](screenshots/21_qm_handover_hindi_landscape.jpg) | Android tablet landscape 1280×800 | Hindi: the Quality Manager's handover and close screen. |
| [22_app_opens_offline_tablet.jpg](screenshots/22_app_opens_offline_tablet.jpg) | Android tablet portrait 800×1280 | Offline: the register opens from its saved files with no network and says entries stay on this tablet. |
| [29_b4_h6_awaiting_confirmation_tablet.jpg](screenshots/29_b4_h6_awaiting_confirmation_tablet.jpg) | Android tablet portrait 800×1280 | B4 (Astra H6): the first send got no answer and the look-up cannot answer: the entry stays "Awaiting server confirmation" with its own id; no correction is offered, so no second copy can be made. |
| [33_b5_h1_closed_during_send_tablet.jpg](screenshots/33_b5_h1_closed_during_send_tablet.jpg) | Android tablet portrait 800×1280 | B5 (Astra H1): the app was closed while an entry was being sent and the server stored it. The resend is refused and the look-up cannot answer: the entry stays "Awaiting server confirmation" under its own id; no correction is offered. |
| [23_b3_close_blocked_during_resend_tablet.jpg](screenshots/23_b3_close_blocked_during_resend_tablet.jpg) | Android tablet portrait 800×1280 | B3 trial: the server is not taking entries; one entry is still on the tablet, so the operator cannot close the shift. |
| [24_b3_qm_close_pending_handover_desktop.jpg](screenshots/24_b3_qm_close_pending_handover_desktop.jpg) | desktop 1440×900 | B3 trial: the Quality Manager closes while an operator still has an entry on the tablet: the shift stays "exceptions open" with "Handover not confirmed". |
| [25_b3_offline_reload_tablet.jpg](screenshots/25_b3_offline_reload_tablet.jpg) | Android tablet portrait 800×1280 | B3 trial: the app was reloaded with no network. The operator carries on from the shift kept on this tablet (at most 16 hours); entries are saved here. |
| [26_b3_sheets_agree_desktop.jpg](screenshots/26_b3_sheets_agree_desktop.jpg) | desktop 1440×900 | B3 sheets (plant QM): the register month downloaded as a DPR workbook, and the same workbook reconciled: every figure agrees; the run is kept. |
| [27_b3_sheets_differs_desktop.jpg](screenshots/27_b3_sheets_differs_desktop.jpg) | desktop 1440×900 | B3 sheets: the plant's sheet has one figure written differently (101 cast instead of 100): the day, the figure and both values are listed. |
| [27_b3_sheets_differs_tablet.jpg](screenshots/27_b3_sheets_differs_tablet.jpg) | Android tablet portrait 800×1280 | B3 sheets on a tablet (portrait). |
| [28_b3_about_this_tablet_desktop.jpg](screenshots/28_b3_about_this_tablet_desktop.jpg) | desktop 1440×900 | B3 trial kit: "About this tablet" — app version, network, whether the browser keeps the saved entries, entries waiting, and whether the app opens without the network. |
| [30_b4_sheets_long_name_phone.jpg](screenshots/30_b4_sheets_long_name_phone.jpg) | phone 390×844 | B4 (Astra M7): the Sheets tab on a phone with a 170-character workbook name: the name wraps and the table scrolls inside its card; the page does not scroll sideways. |
| [31_b4_dashboard_register_tabs_desktop.jpg](screenshots/31_b4_dashboard_register_tabs_desktop.jpg) | desktop 1440×900 | B4: the Quality web dashboard with the "Shop-floor register" tab group; only the screens of the person's register role are offered. |
| [32_b4_register_from_dashboard_desktop.jpg](screenshots/32_b4_register_from_dashboard_desktop.jpg) | desktop 1440×900 | B4: the register opened from the dashboard tab, already signed in, with "Back to dashboard" in the header. |
| [32_b4_register_from_dashboard_phone.jpg](screenshots/32_b4_register_from_dashboard_phone.jpg) | phone 390×844 | B4: the same on a phone. |
| [34_b5_h2_other_tab_signed_out_desktop.jpg](screenshots/34_b5_h2_other_tab_signed_out_desktop.jpg) | desktop 1440×900 | B5 (Astra H2): the supervisor signed out of the dashboard; the register tab opened from it is signed out too and says so. |
| [35_b5_dashboard_tabs_tablet_tablet.jpg](screenshots/35_b5_dashboard_tabs_tablet_tablet.jpg) | Android tablet portrait 800×1280 | B5 (Astra M5): the dashboard with the shop-floor register tabs on an Android tablet (portrait); the tab strip scrolls inside itself, the page does not. |
| [36_b5_h6_register_month_published_desktop.jpg](screenshots/36_b5_h6_register_month_published_desktop.jpg) | desktop 1440×900 | B5 (Astra H6): the administrator checked and published the register month from the dashboard; the publish carries the checked bundle's fingerprint. |
| [37_b5_h6_amended_month_refused_desktop.jpg](screenshots/37_b5_h6_amended_month_refused_desktop.jpg) | desktop 1440×900 | B5 (Astra H6): the register month was amended after it was checked; the publish is refused and the administrator checks again. |
