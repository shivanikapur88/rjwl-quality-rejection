# R55 · The plant's booking workflow (7 Dec replies)

This round puts the plant's 7 December replies, its feedback on the rehearsal and the combined outline into the register and the offline rehearsal. Where the plant has not answered yet, a **placeholder** is used and is marked as such. The questions still open are listed at the end, each with **my assumption for now**.

This file summarises business rules only. The plant's replies, its worksheets, staff details and screenshots stay outside Git. Every figure, name and model in the repository is synthetic.

## Roles

| Plant role | What they do | Register role | Screen name with two-level review |
|---|---|---|---|
| Process Engineer | **Maker**: books rejects and rework on the shop floor | `Operator` | Process Engineer (maker) |
| Section Incharge | **Verifier**: checks each booking against the wheels | `QualityManager` | Section Incharge (verifier) |
| HOD | **Approver**: signs off verified bookings | `PlantQualityManager` | HOD (approver) |
| Management | Reads the figures; changes nothing | `Management` | Management (read only) |

## Rules the plant confirmed

1. **Three separate decisions.** Each one is recorded apart from the others:
   - *Booking accuracy*: the verifier marks each booking as a **Correct Entry**, or as a **Wrong Entry** with a reason.
   - *Wheel disposition*: what happened to the wheel. This is the booking itself (reject, rework, hold).
   - *Approval*: the HOD signs off.
2. **Each booking is decided on its own.** The verifier sees bookings grouped by date, model, defect and quantity, and opens a group to decide each booking. One wrong booking is returned alone; the other bookings in its group stay where they are.
3. **A Wrong Entry goes back to its maker with a reason.** The reasons are: wrong defect, wrong quantity, wrong model, wrong stage or location, wrong date or shift, or other. *Other* needs a written note. The maker corrects the booking, and the corrected version comes back for verification.
4. **The HOD approves only verified bookings.** The approval signs the exact version that was verified. Nobody approves a booking they verified themselves. The HOD may also return a verified booking with a reason.
5. **No wheel reference.** The plant does not number wheels. Bookings at PT and FI record the wheel's **casting date and shift** instead, and no machine.
6. **The maker's form clears after a durable save**, ready for the next booking. The person, station, day and shift stay.
7. **The maker sees a summary of their own bookings**: Date | Model | Qty, by state.
8. **Rework is counted in operations.** The field is labelled *Operation*.
9. **Shifts are S1 and S2, 12 hours each.** S2 runs overnight, like C does today. The times are a placeholder (below). Old A/B/C records stay A/B/C.
10. **Management reads three figures first:**
    - rejected wheels, approved;
    - rejected wheels still awaiting sign-off;
    - rework operations, approved.

    Warm-up, machine setting and RCM (GDC rework) are shown apart, together with how many bookings wait at each step.

## Placeholders in this round

| Item | Placeholder | Where |
|---|---|---|
| Shift times | **S1 06:00–18:00, S2 18:00–06:00** | `db/21_shifts_s1_s2_TEMPLATE.sql` (a template that installs do not run) and the rehearsal's clock |
| Two-level review | on in the release settings (`Register:ApprovalLevels` = 2); the code default stays 1 | `appsettings.json`; the walkthrough and the earlier tests run with 1 |
| Casting date and shift at PT/FI | required by the two-level screens; accepted but not required by the server | register form, `RegisterValidation` |
| Group confirm, approve-a-whole-row, Hold for a joint check, Post Operations location | **rehearsal only** (each is marked as a trial there) | `tools/register/booking-preview` |

## Requirement → implementation → test → open decision

| # | Plant requirement | Implementation | Test | Open decision |
|---|---|---|---|---|
| 1 | Maker, verifier, approver and management roles | Role mapping above. With two-level review, the screens use the plant's names. | `r55_workflow.js` (each role's header); R55 integration tests | Q6 |
| 2 | Three separate decisions | `Verify` decision and `Verified` state (db/20). `Return` carries a reason code. `Approve` only after `Verify`. | `R55_a_wrong_entry_is_returned_corrected_reverified…` | Q12 |
| 3 | Correct Entry / Wrong Entry with a reason; *Other* needs text | `POST …/decision` with `Verify`, or `Return` + `reasonCode`. db/20 constrains the codes. | integration a, b; `r55_workflow.js` verifier (a reason is required; Other needs a note) | Q11 |
| 4 | The verifier does not approve; the approver approves the exact verified version | `verifier_cannot_approve`, `not_verified`, `approver_only`. A correction drops the verification. | integration a, b; `r55_workflow.js` approver | Q6 |
| 5 | Verifier summary: Date, Model, Defect, Qty; filters; drill-down | `GET /api/register/review/summary`; the *To verify* screen | integration c (ten bookings make one row); `r55_workflow.js` verifier | Q10 |
| 6 | Each entry is returned individually | Decisions are per booking only | integration c (one of ten returned; nine approved); `r55_workflow.js` | – |
| 7 | Group confirm | **Rehearsal only**, as a trial | `booking_preview.js` | Q10 |
| 8 | Approver view, with history and changes | *To approve* screen: verified groups → each booking → Approve or Return, plus a History button (versions, decisions, changes) | `r55_workflow.js` approver; integration b | Q13 (rows or single bookings) |
| 9 | Management's three figures | `MorningReport.Figures`; the *Morning* screen card | integration c (9 / 0 / warm-up apart); `r55_workflow.js` management | Q15, Q16, Q17, Q19 |
| 10 | Detection date and shift auto-filled | Already so: a booking takes the day and shift of the maker's open shift | walkthrough | Q9 |
| 11 | S1/S2 shifts | `db/21` template (S1/S2 active, other shifts inactive, filtered unique start). The calendar is read from `qa.ShiftDefinitions`. | `booking_preview.js` (clock incl. S2 after midnight) | Q1, Q2, Q3 |
| 12 | No wheel reference | No wheel field on reject or rework bookings (the leak test keeps its wheel number) | `booking_preview.js`; walkthrough | Q18 |
| 13 | PT/FI: casting date and shift, no machine | `RegisterPayload.CastingShift`. A PT/FI reject needs no machine; casting date and shift are allowed only there. | unit `R55_PT_and_FI_rejects_book_casting_date_and_shift…` | Q14 |
| 14 | Clear after a durable save | *Save and book the next*: once the booking is stored on the tablet, the same form opens empty | `r55_workflow.js` maker | Q8 |
| 15 | Maker summary Date \| Model \| Qty | *My bookings: summary* on the maker's shift screen | `r55_workflow.js` maker | – |
| 16 | Rework counted in operations, field "Operation" | Already so | walkthrough | – |
| 17 | Post Operations with a location (Fettling, HT, Shot Blasting) | **Rehearsal only**. The register's DPR has no Post Operations sheet yet. | `booking_preview.js` | Q20 (worksheet) |
| 18 | MR/CRAM "Hold for a joint check" | **Rehearsal only** | `booking_preview.js` | Q12 |
| 19 | PT → two welds → FI worked example | Rehearsal (*Plant decisions* and *Management*); [WORKED_WHEEL.md](WORKED_WHEEL.md) for the DPR cells | `booking_preview.js`; unit `Worked_wheel_trace…` | Q14 |
| 20 | Amendments and reversals of posted entries | Unchanged: they skip verification and the HOD approves them (listed under the summary) | existing amendment tests | ask Quality |
| 21 | Upgrade safety | db/20 is idempotent. Readiness reports a missing db/20 ("run db/19 and db/20, then db/15 again"). | `create-test-databases.sh` (fresh + rerun); integration B7 | – |

## Questions for the plant reviewer and the team

Each question has **my assumption for now**. The same list is on the rehearsal's *Plant decisions* screen.

1. **S1/S2 start and end times.** *My assumption for now:* S1 06:00–18:00 and S2 18:00–06:00 (12-hour shifts; S2 runs overnight like C).
2. **S2 entries after midnight.** *My assumption for now:* an S2 entry after midnight belongs to the date the shift started.
3. **Old A/B/C shift records.** *My assumption for now:* old A/B/C records stay A/B/C.
4. **Who books Post Operations, Machine Shop CRAM and FI.** *My assumption for now:* the same people as GDC, Machine Shop MR and PT.
5. **Review of S2 entries.** *My assumption for now:* S2 entries wait for the next morning's verification and approval.
6. **Verifying and approving the same entry.** *My assumption for now:* one person may not both verify and approve the same entry.
7. **Punches per wheel.** *My assumption for now:* one punch per wheel.
8. **What stays on the form after Save.** *My assumption for now:* the person, stage and shift stay; everything else clears.
9. **Auto-filled detection date and shift.** *My assumption for now:* the maker cannot edit them; a correction needs a reason.
10. **Confirming several bookings together.** *My assumption for now:* a group "Correct Entry" is shown as a trial; the live register keeps one at a time.
11. **Reasons for a Wrong Entry.** *My assumption for now:* wrong defect, wrong quantity, wrong model, wrong stage or location, wrong date or shift, other (typed text required for other).
12. **Result after rework.** *My assumption for now:* the FI inspector records pass or fail after rework.
13. **HOD approval view.** *My assumption for now:* the HOD approves summary rows that open to show the entries. (The live register approves one booking at a time; approving a whole row is in the rehearsal only.)
14. **DPR booking of a PT → FI scrap.** *My assumption for now:* the DPR books the scrap to PT, on PT's date (the written reply). An earlier message said the final stage, so this needs sign-off.
15. **Warm-Up.** *My assumption for now:* shown separately, not in the rejected total.
16. **RCM welding.** *My assumption for now:* shown separately.
17. **Machine setting.** *My assumption for now:* the current calculation is unchanged until a worked example arrives. Setting uses wheels already rejected, so no new rejected wheel is created.
18. **Leak fail, then retest pass.** *My assumption for now:* open. How is it booked?
19. **Morning meeting.** *My assumption for now:* it shows approved and pending figures, each labelled.
20. **Shift close and month close.** *My assumption for now:* open. What happens to a shift closed with pending entries, and to corrections after the month is closed?
21. **Revised worksheets.** *My assumption for now:* awaited: Post Ops, MR (incl. cavity), PT, FI, Paint Peel Off / Over DFT / Air Leakage.
22. **End-to-end trace.** *My assumption for now:* awaited: one completed shift traced from booking to the DPR.

## Switching it on (test server)

1. Run `db/20_upgrade_master_register_verification.sql` after db/19, then `db/15_api_permissions.sql` again. It is idempotent. Its last step adds `qa.RegisterDecisions.ReasonCode`, and readiness reads that column as the sign that db/20 is complete.
2. Set `Register:ApprovalLevels` to `2` (the release `appsettings.json` already does). With `1`, review is the earlier single step, and a `Verify` is refused.
3. Only after the plant confirms the shift times: copy `db/21_shifts_s1_s2_TEMPLATE.sql`, set the two times, and run it on a test server first. Shifts that are open or have bookings must be closed before the switch.
