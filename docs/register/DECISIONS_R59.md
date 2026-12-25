# R59 decision log: what is built, what the plant has answered, what is still open

This log follows [PLANT_DECISIONS_R55.md](PLANT_DECISIONS_R55.md). It records:
- how R59 treats each decision that Section 10 of the R59 brief left open;
- the plant's answers that arrived after R59's code was written (replies to the 22 questions, received 7 Dec 2026, evening);
- what is still to be asked.

It summarises **business rules only**. The plant's replies, worksheets, staff details and screenshots stay outside Git, and every figure, model and name in the repository is synthetic. Sections A and B list answers that are **received but not yet built**: R59 keeps the treatment in its own column until the owner authorises the change (planned as R60). Plant answers never require rereading old bookings: historical records keep the meaning they were stored with.

## A. Section 10 decisions: R59 treatment and the plant's answer

| Decision | R59 treatment (built and tested) | Plant's answer (7 Dec, evening) | Next step |
|---|---|---|---|
| S1/S2 times, effective date, overnight production day, G-shift cover | Synthetic rehearsal settings, labelled as such. `21_shifts_s1_s2_TEMPLATE.sql` is still a template; old A/B/C shifts are kept | **S1 06:00–18:00, S2 18:00–06:00.** An S2 entry after midnight belongs to the day the shift **started**. If the GDC Section Incharge is absent, the Machine Shop Section Incharge verifies, and the other way round. S2 entries wait for the verifier and are booked on the detection date | Set the template's times to 06:00/18:00. Add GDC ↔ Machine Shop verifier cover. Still needed: the effective date |
| Old A/B/C records | Kept as A/B/C; reports show them as stored | **Report them as S1 and S2** | Ask: the mapping (A→S1, C→S2, and **B**, which spans both?). Then map in reports only; stored shift codes stay |
| Rework list by detection point, booking point or work location | The numbered groups (1–2, 3A, 3B–4, 5) follow the **booking point**. The work location is recorded separately. Routing is configuration (`BookingPoints`) | Not answered | Still open |
| Post Operations locations and DPR destination | Distinct booking point 2 with a synthetic list and a synthetic DPR mapping, marked pending | Not answered (the revised PO worksheet is still to come) | Still open |
| Unreadable cavity | Explicit "cavity cannot be read" state with no die. Never inferred from the shift | **Cavity is needed at MR and at CRAM** | Make the cavity (or the explicit unreadable state) required at 3A as well as at the CRAM points |
| Meaning of Filling, ID, OD, R2/R3/Dome, grooving; extending "Others" | Wording kept as supplied. Catalogue changes go through the private catalogue file ([CATALOGUE.md](CATALOGUE.md)) | Paint Peel Off, Over DFT and Air Leakage: "as in today's working", which matches R59 (Air Leakage at 3B, Paint Peel Off and Over DFT at 5) | Labels still open |
| When an operation is recorded; two observations from one operation | Each performed operation counts once (`operations` on the booking). Multi-phenomenon attribution is pending | **One punch per wheel** (Q7). The Section Incharge records the outcome after rework (Q12) | Ask whether quantity is then always 1, Warm-Up included. Add the verifier's rework outcome (passed / failed) |
| PT-origin wheel scrapped at FI; leak fail then retest pass | Both rehearsal outcomes shown (`A8_worked_example_…`). Reporting stage and date are pending | **A scrapped wheel is booked at the stage that scraps it, on that stage's date**: FI in the PT-weld-FI example. **A leak-test reject is never retested** | Book the scrap at FI on FI's date. Remove the retest path from the rehearsal |
| Warm-Up and Setting bridge; RCM in the morning headline; new rework DPR columns | Separate quantities with their mapping status. The GDC printed Total excludes Warm-Up. The MR Total includes SETTING. RCM is a separate line. Published reporting is unchanged | **Warm-Up is included in "Total rejected wheels".** **RCM welding counts in total rework.** **Setting wheels are not a rejection**: they were already booked as casting scrap. A daily count of setting wheels may be kept, outside the rejection figures | The biggest change. GDC Total includes Warm-Up. SETTING leaves the MR Total and the CR. RCM joins total rework. The bridge and the DPR export change with them. Confirm Q15 and Q17 together before building |
| Bulk verification, row approval, Hold, changes after month close | Per-entry authority and audit history kept. The alternatives are shown in the rehearsal | **"Correct Entry" may be ticked for several entries at once.** A wrong entry is returned on its own, with a reason. The HOD approves summary rows that open to show the entries. **After month close, only the HOD corrects** | Add bulk Correct and row approval (each entry still gets its own decision record). Add the HOD-only correction after close. Hold: not answered |

## B. The other answers in the same reply

| Question | Answer | Effect |
|---|---|---|
| Can one person verify and approve the same entry? | No. Cover comes from the other shop's Section Incharge | As built (signer trigger and index) |
| What clears after Save? | **Everything**, to avoid duplicates | Change: R55 kept the person, stage and shift. The person stays signed in; the form clears every field |
| Can the maker change the detection date or shift? | No. Only through a correction with a reason | As built |
| Return reasons | Confirmed as listed | As built |
| What the HOD sees first | Summary rows that open to show the entries | As built (`review/summary`) |
| Morning meeting figures | Both: total rejection, rework and the pending entries, clearly labelled | As built: approved figures, plus pending counts named |
| Are Post Operations, MC CRAM and FI handled by the same people as GDC, MC MR and PT? | Not answered | Assumption kept (yes) |
| Can a shift be closed while entries wait? | Not answered | Assumption kept (yes; entries wait for the verifier) |

## D. Built in the revised round (brief of 8 Dec)

The owner authorised building the 7 Dec answers on this branch. Rules from those answers that are now in the code:

| Rule (plant answer) | Where it is enforced | Setting | Test |
|---|---|---|---|
| One ordinary rejection punch is one wheel | `PunchRules` on submit, correct and rebook | `Register:OneWheelPerPunch` (on with two levels) | `R59rev_one_punch_is_one_wheel_…` |
| Cavity required for MR and CRAM; unreadable cavity refused until the exception rule is set (decision 3) | `PunchRules` | `Register:CavityRequired`, `Register:UnreadableCavityAllowed` | `R59rev_one_punch_…`, `R59rev_an_unreadable_cavity_…` |
| Warm-Up counted once in total rejection; setting adds 0; RCM inside total rework | `HeadlineFigures`, sheet views, bridge | — | `R59rev_the_headline_counts_…` |
| A leak-test reject is never retested; tester failures reconciled with Air Leakage (MC CRAM), and differences flagged | `LeakRetestAsync`, `LeakRule` | `Register:LeakNoRetest` (on with two levels) | `R59rev_a_leak_test_reject_is_never_retested_…` |
| "Correct Entry" for several entries at once; the HOD approves summary rows | `POST /api/register/decisions/group`: each entry is checked again at the version shown. All or nothing. Each entry keeps its own decision record, naming the group | — | `R59rev_group_verify_and_group_approve_…` |
| The Section Incharge records rework PASS/FAIL (who, when), apart from Correct/Wrong Entry | Decisions `ReworkPass`/`ReworkFail` (db/22 widens the decision check). One per version. No status or figure changes. A failed wheel is booked as a reject where it is found | — | `R59rev_the_Section_Incharge_records_rework_PASS_or_FAIL_…` |
| GDC ↔ Machine Shop verifier cover | Dated, both ways, in the read scope (SQL, before the limit), single and group decisions, and the shop list. Outside the dates, the other shop's entries are not visible | `Register:ReciprocalCover:n:ShopA/ShopB/From/To` | `R59rev_a_dated_reciprocal_cover_…` |
| After month close only the HOD corrects | From the lock point, new bookings, corrections, rebooks and a Section Incharge's amendments to a closed month are refused (`month_closed`). The HOD amends or reverses with a reason, and another HOD signs it | `Register:MonthEndLockDays` (off when not set; decision 7) | `R59rev_after_month_end_only_the_HOD_…` |
| S1 06:00 to before 18:00, S2 18:00 to before 06:00 (Asia/Kolkata), S2 on the date it started | One resolver, `ShiftCalendar`, built from `PlantShifts.Definitions`. `db/21` sets the two shifts at the cutover. Boundaries tested: 05:59/06:00, 17:59/18:00, midnight, month-end, year-end | Run `db/21` at 06:00 on the agreed day; `Register:ShiftCutover` | unit `RegisterPlantShiftTests` |
| Report old A/B/C shifts as S1/S2 | `GET /api/register/reports/shift-map`: approved wheels, operations and bookings by booked shift and by reported shift. An old shift with no agreed mapping goes to the **Unresolved** bucket, never split or re-dated. The report checks that the booked and reported totals agree | `Register:ShiftMap:A = S1`, `Register:ShiftMap:C = S2` (none mapped by default; decision 1) | unit `RegisterPlantShiftTests`, `R59rev_the_shift_map_reports_…` |
| Everything clears after Save | After "Save and book the next", the form no longer preselects a category or rework stage when there are several | — | mocked `r59_workflow` |

Known limits:
- A wrong entry returned in a month that has since closed cannot be corrected by its maker. The HOD adjusts the figure by amendment.
- Decisions on entries still pending at month-end remain allowed (verification and approval do not edit a booking).
- The legacy `ReportService` still counts machine setting in CR; the register's own figures do not.

## E. R60: Astra's review of R59 revised

Astra found R59 revised fit for an isolated synthetic rehearsal and a supervised diagnostic tablet trial on the test instance. Plant-server installation, parallel running and live capture stay on hold. What R60 changed in the rules above:

| Rule | R60 change | Setting | Test |
|---|---|---|---|
| The Section Incharge records rework PASS/FAIL | **One result per version**, whoever records it (unique index from `db/23`). A second press is refused with the stored result. The first result may be recorded after the HOD's approval; the approval and the booked operations are unchanged. A list of rework bookings awaiting a result (`awaitingOutcome=true`) | — | `R60_PASS_and_FAIL_…`, `R60_the_Section_Incharge_records_the_first_result_…` |
| After month close only the HOD corrects | A booking **returned** before the lock and still open: the HOD corrects it with a reason. It then needs another HOD's approval (no Section Incharge verification; the correcting HOD cannot sign). This closes the known limit of section D | `Register:MonthEndLockDays` | `R60_after_month_end_the_HOD_corrects_…` |
| S1/S2 at the cutover | An amendment of an approved A/B/C booking keeps its own shift after A/B/C are switched off. `db/21` checks its result and rolls back on a wrong one. After `Register:ShiftCutover`, readiness is not ready until S1/S2 are active | `Register:ShiftCutover` | `R60_an_approved_booking_of_a_retired_shift_…`, `Db21_…`, `R60_readiness_…` |
| "Correct Entry" for several entries at once | Each group decision is recorded (`qa.RegisterDecisionGroups`): the same press is answered from the record; any other use of the number is refused. The screen keeps a pending group across a lost answer or a reload, and sends more than 200 entries in batches of 200 | — | `R60_a_group_number_is_answered_from_its_record_…`, mocked `groupPending`, `groupBatches` |
| One ordinary punch is one wheel | The legacy exception on correct and rebook holds only within the same category, so setting usage cannot become a several-wheel MR reject | `Register:OneWheelPerPunch` | `R60_correct_and_rebook_cannot_turn_setting_usage_…` |
| A leak-test reject is never retested | The check holds a lock on the wheel number across shifts and stations | `Register:LeakNoRetest` | `R60_two_leak_bookings_of_one_wheel_…` |
| Setting adds 0 | Also in the legacy reports (`/api/reports`) from the plant rule's date: setting usage leaves every figure and is returned apart (`settingUsage`). Earlier days keep the 30 Nov treatment. This closes the known limit of section D for the figures; the legacy dashboard screens do not display `settingUsage` yet, and the entries drill-down still lists setting entries | `Reports:SettingNotRejectionFrom` (default 2026-12-07) | `Setting_usage_on_and_after_the_plant_rule_date_…` |
| Reconciliation with the tester and the DPR | The sheet views report the stage sheets, the leak line and the DPR coverage of rework apart. The status is `awaiting_reconciliation` while the sheets agree but a leak difference or unmapped rework remains (decision 5) | — | unit `RegisterR59RuleTests`, `R59_B2`, `R59_B4` |
| Report old A/B/C shifts as S1/S2 | Every `Register:ShiftMap` entry is checked at start-up (key A, B or C; value S1 or S2) | `Register:ShiftMap:<A/B/C>` | unit `RegisterR60RuleTests` |

## F. R61: Astra's review of R60

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R61"):

| Rule | Where in code | Setting |
|---|---|---|
| Machine-setting usage from 7 Dec 2026 is not a rejection; the old dashboard shows it apart, as its own figure and list | `ReportService.EntriesAsync` (`UsageFilter`, before the limit), `dashboard.js` `renderUsage` / `showUsageEntries` | `Reports:SettingNotRejectionFrom` (`yyyy-MM-dd`, default 2026-12-07; any other form stops start-up) |
| A booking an HOD corrected after month-end is signed by ANOTHER HOD; it is never verified by a Section Incharge. The route is fixed when the version is made | `RegisterService.CorrectAsync` (`VersionRoutes.HodResolution`), `IsHodResolution`, `CheckDecisionAsync` (`hod_resolution_needs_hod`, `hod_resolution_no_verify`) | `Register:MonthEndLockDays` |
| After month-end only the HOD changes a closed month, checked again inside the write | `CorrectAsync`, `RebookAsync`, `SubmitAsync` (inside the shift lock) | `Register:MonthEndLockDays` |
| A leak-test reject is never tested again, also when an amendment moves a result to another wheel | `SubmitAsync` (amendment), `DecideAsync` (approval, under the wheel's lock) | `Register:LeakNoRetest` |
| A rework result (PASS/FAIL) belongs to the rework booking itself, never to an amendment, a reversal or a reversed booking | `EfRegisterStore.OutcomeEligible` (list and write), `ReworkOutcomeAsync` | – |
| An amendment of an A/B/C booking is checked against that shift's own historical hours | `ShiftCalendar.ShiftWindow` / `HasWindow` | – |
| A group number is used once, also numbers used before db/23 | `GroupDecideAsync`, `qa.RegisterReservedGroupIds` (db/24) | – |
| The tablet clears a pending group only on its own receipt or a definitive refusal | `register.js` `groupSend` / `receiptOf` | – |

## G. R62: Astra's review of R61

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R62"):

| Rule | Where in code | Setting |
|---|---|---|
| A group decision that the register refuses is final: its number is closed and never records later. The refusal names its group, and the tablet clears only the pending group it names | `RegisterService.GroupDecideAsync` (`GroupMarker`, `CloseGroupIdAsync`), `SettleGroupAsync`, `qa.RegisterReservedGroupIds`; `register.js` pending group | – |
| A recorded group is answered from its record, also after the signer's role or shops changed | `GroupDecideOnceAsync` (record read before the role check) | – |
| An amendment is never approved inside a group; it is approved on its own, where the leak no-retest rule is checked | `GroupDecideOnceAsync` (`group_amendment`) | `Register:LeakNoRetest` |
| The month-end lock is judged at the moment the version is written, after the wheel and leak locks are held | `SubmitAsync`, `CorrectAsync`, `RebookAsync` (`MonthClosedAtAsync`) | `Register:MonthEndLockDays` |
| From the setting-rule date, machine-setting usage belongs to the shop it was booked in; other shops' setting rows are transferred into a view's CR only for days before that date | `ReportService.RangeAsync` / `EntriesAsync` | `Reports:SettingNotRejectionFrom` |
| A rework booking reversed through any number of amendments needs no PASS/FAIL | `EfRegisterStore.ReversedRootsAsync`, `OutcomeEligible` | – |
| A leak FAIL bars the wheel named in the booking's latest approved version; a correction moves the bar | `EfRegisterStore.LeakFailuresAsync` | `Register:LeakNoRetest` |
| A retired A/B/C shift has the hours of the schedule it belonged to, or no hours at all (a machine booking is refused), never a whole day | `ShiftCalendar.HoursUnknown`, `CheckMachineAsync` (`shift_hours_unknown`) | – |
| An HOD's return of a month-end correction carries its reason and goes back to the HODs, not to the maker | `DecideAsync` (Return), `ReturnedToHods`, `Awaiting.HodCorrection` | `Register:MonthEndLockDays` |
| db/24 writes its completion row only after its own check of the result passes | `db/24` (50241, 50242), readiness | – |

## H. R63: Astra's review of R62

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R63"):

| Rule | Where in code | Setting |
|---|---|---|
| A group number used on decisions recorded before db/23 is never answered "not recorded". When its decisions establish one group of the signer (one signer, one decision, one decision per entry, as many entries as the note names) the signer gets the reconstructed receipt; otherwise the answer is "reconcile" (the HOD checks the decisions; nothing is decided again). A retry of exactly that group is answered as recorded | `RegisterService.HistoricalGroupAsync`, `SettleGroupAsync`, `GroupDecideOnceAsync`; `EfRegisterStore.GroupTaggedDecisionsAsync` | – |
| A number is closed ("not recorded", final) only by its signer's settle of a record the tablet holds intact. A damaged record, which the tablet cannot bind to its signer, is looked up read-only (`GET decisions/group/{id}`): "open" means nothing is recorded yet and a request on its way may still be recorded. A record of another signer is never checked from this sign-in | `SettleGroupAsync(close: false)`, `LookupGroup`; `register.js` damaged-record path | – |
| The tablet accepts a group receipt only with its complete frozen membership; entries it receives must match it | `register.js` receipt checks | – |
| A leak-test amendment is judged against the booking as it stands (its latest approved amendment), not the row it names. "The same wheel" means the wheel in force; the booking's own chain is never an "earlier test" | `RegisterService.InForceAsync`, `LeakRetestAsync`, `AmendmentLeakAsync` | `Register:LeakNoRetest` |
| Whether a rework booking awaits its PASS/FAIL follows its final state: of everything approved below it, the last approved decides (a reversal removes it; a later amendment restores it) | `EfRegisterStore.ReversedRootsAsync` | – |
| "The last approved" is the last in approval time; approvals stamped at the same instant keep the order in which they were recorded | `Submission.ApprovalSeq`, `EfRegisterStore.ChainDownAsync`; every reader of the latest approved amendment | – |
| A booking's chain of amendments is read to its end, however long | `EfRegisterStore.ChainDownAsync`, `LeakFailuresAsync` | – |
| The shift schedule in force before the S1/S2 cutover is named, not guessed from the table. A retired shift has that schedule's hours on bookings dated before the cutover; any other retired shift, or a historical code on or after the cutover, has no established hours (a machine booking is refused with `shift_hours_unknown`) | `ShiftCalendar` (`HistoricalCodes`, `HistoricalUntil`), `ShiftCalendarProvider` | `Register:HistoricalShifts` (default `A,B,C`), `Register:ShiftCutover` |
| A PT or FI rejection without a machine needs no shift hours | `CheckMachineAsync` | – |
| Another HOD's return of a month-end correction needs both the reason and the note, for every reason. A verifier's ordinary return needs the note only for "Other" | `CheckDecisionAsync` (Return) | `Register:MonthEndLockDays` |
| db/24 and readiness compare the route check with the text SQL Server keeps for it, exactly: a different literal (even one space) is another rule, replaced by db/24 and reported by readiness | `db/24`, `HealthController.RegisterGrantsSql` | – |

## I. R64: Astra's review of R63

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R64"):

| Rule | Where in code | Setting |
|---|---|---|
| Decisions recorded before db/23 under one group number are ONE group only when they came from one request: every one carries exactly the same complete note (the group's own note included) and exactly the same decision time, one signer, one decision, one decision per entry, as many entries as the note names, and no more than the batch limit of the time (200). Anything else is "reconcile" for the HOD | `RegisterService.EstablishesOneGroup`, `HistoricalGroupAsync` | – |
| An answer rebuilt from decision notes says so (`basis: decision_notes`): no group record exists, and an ordinary note written before R64 in the same form would read the same. From R64 an ordinary decision's note cannot start with "Group" and a group number | `GroupSettleResult.Basis`, `DecideAsync` (`note_group_form`) | – |
| A retry of a group number under which the signer's own earlier decisions exist, but which is not exactly the group they establish, gets the lookup's outcome: `group_reconcile` (nothing new decided; the tablet keeps the group until the HOD reconciles it), never "reused" | `GroupDecideOnceAsync`, `GroupDecideAsync`; `register.js` | – |
| A tablet clears a group only on an answer that agrees with everything it can still read (decision, signer, members and versions), whose entries carry that decision at that version; every other answer keeps the group and the Check button | `register.js` (`gpLegible`, `gpAgrees`, `gpRecorded`, `gpAnswer`) | – |
| One production count per machine, shift and die is judged on the count AS IT STANDS through its whole chain (the last approved row below the original decides, at any depth); a count still pending stands as punched | `ProductionClashAsync` → `InForceAsync` | – |
| A correction of a pending leak-test amendment is judged as the amendment is: against the booking in force that it amends, with that booking's own history left out | `CorrectionLeakAsync` | `Register:LeakNoRetest` |
| The rework PASS/FAIL list shows the amendment in force (operations and quantity as they stand) with the original booking's number; a result names the amendment shown and is refused (`outcome_booking_changed`) if another is in force. Approving an amendment of a rework booking and recording its result take the same chain lock | `ListAsync` (`Effective`), `ReworkOutcomeAsync`, `DecideAsync` | – |
| The only route value is exactly `HodResolution` (case and length): db/24's preflight and check compare it byte for byte | `db/24` (50241, check), readiness | – |
| A machine is never checked against a fallback shift calendar (the shift table could not be read): the booking is refused `shift_calendar_unavailable` and nothing is recorded; one calendar read serves the check and its window. A PT/FI rejection without a machine needs no hours | `CheckMachineAsync`, `WindowIn` | – |

## J. R65: Astra's review of R64

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R65"):

| Rule | Where in code | Setting |
|---|---|---|
| Approving a production amendment (not a reversal) makes its count the one in force, so it is checked again at approval, under the same shop-shift lock new counts take, against the production recorded for that machine, shift and die since: if another count is in force the approval is refused (`approval_production_clash`) and nothing is approved. 42 reversed, a reinstatement left pending, a new 42 approved meanwhile: the reinstatement can no longer be approved into 84 | `DecideAsync` → `ProductionClashAsync` under `InShiftLockAsync` | – |
| A rework PASS/FAIL keeps the booking it was recorded against: the approved amendment in force (number and version) or the rework booking itself (db/25). A request names the amendment shown and its version; a request is a replay only when it is the same signer, result AND booking, and the replay answers with the result's own binding. A stale tablet is told the booking it showed and the one in force (`outcome_booking_changed`), or the result and booking already recorded (`outcome_recorded`). One result per version stays the plant's rule | `ReworkOutcomeAsync` (under the chain lock), `EfRegisterStore.TryAddOutcomeAsync`, `db/25` | – |
| The author of the amendment in force (its maker and anyone who submitted a version of it) does not record the rework result against it (`outcome_amender`); the list names the authors so the tablet says so first | `ReworkOutcomeAsync`, `EffectiveBooking.Authors`; `register.js` | – |
| Decisions recorded before db/23 establish a group only when their note is exactly what the group writer writes: the count without leading zeros, "entry" for one and "entries" otherwise, the group's own note trimmed after ": ". Anything else is "reconcile" | `EstablishesOneGroup` (`GroupNote` rewritten and compared) | – |
| A machine check that cannot be made because the shift table could not be read is retryable (HTTP 503 `shift_calendar_unavailable`): the tablet keeps the request and its number and sends it again; the same number books once. This covers an older calendar kept after a failed read and, for a booking on or after the S1/S2 cutover, a calendar read before the cutover began. The named shift needs hours of its own in the calendar. PT/FI rejections without a machine need no hours | `CheckMachineAsync` (`ShiftCalendar.IsCurrentFor`, `HasWindow`), `ShiftCalendarProvider` (snapshot freshness) | `Register:ShiftCutover` |
| Leak-test amendments: a correction reads the wheel in force under the amendment chain's lock, which approvals of that chain's amendments and reversals also take first; then the wheel's lock (chain before wheel, everywhere) | `CorrectionLeakAsync`, `DecideAsync`, `SubmitAsync` (`HoldChainOfAsync`) | `Register:LeakNoRetest` |
| Readiness checks db/24's objects by the shapes db/24 itself checks: `Route` nvarchar(20) NULL, the reserved group table's columns and its primary key of exactly (GroupId); and db/25's columns and check exactly | `HealthController.RegisterGrantsSql` | – |

## K. R66: Astra's review of R65

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R66"):

| Rule | Where in code | Setting |
|---|---|---|
| A rework PASS/FAIL is attributed to a booking only when the link can be shown. A stored binding counts only when it names the rework booking itself at the result's version, or an approved amendment (not a reversal) in that booking's chain at its version. A result recorded before bindings were kept belongs to the booking as booked only if no amendment or reversal of the chain had been approved when it was recorded. Anything else is "Binding unknown": never answered as a replay, never reported against the amendment in force now, and left for the HOD to reconcile | `BindingOfAsync`, `ReworkOutcomeAsync`, `OutcomeViewAsync` | – |
| The database refuses a stored binding outside the booking's own history (another booking, or a version that was never recorded) | `db/26` trigger `qa.TR_RegisterDecisions_EffectiveBinding` | – |
| The amendment shown and its version travel together: both or neither, never the empty number | `ReworkOutcomeAsync` (`outcome_effective_version`) | – |
| The tablet says a result was saved only when the server's answer is this booking's result (booking and version, PASS/FAIL, signer, version inspected); otherwise "Result not confirmed", with a check of the stored result | `register.js` | – |
| A pending group is cleared only by a receipt that matches the saved request; a historical answer keeps it pending and shows the basis | `register.js` | – |
| A saved group naming two signers, or an owner and member versions that disagree, is damaged: kept for reconciliation and never sent under either sign-in | `register.js` | – |
| Each reconciliation archive has its own identity and is read back before the slot is cleared; an earlier archive is never overwritten | `register.js` | – |
| A shift calendar and its freshness are published together; a failed read never leaves the old calendar looking current | `ShiftCalendarProvider` | – |

## L. R67: Astra's review of R66

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R67"):

| Rule | Where in code | Setting |
|---|---|---|
| A rework PASS/FAIL belongs to the work that was in force WHEN IT WAS RECORDED: the booking as booked, or the amendment whose approval was the last one recorded before the result. That order is read from the recorded order of the decisions (which a clock cannot reorder), and must agree with the recorded times; when it does not, or the order is missing, the binding is unknown. An amendment approved after the result, or one already replaced by a later approval, is never what the inspector saw, whatever it is now | `BindingOfAsync` | – |
| "Binding unknown" tells the HOD only what the server knows: the booking and version could not be established, and why only when known (outside the booking's history, not the work in force then, recorded before bindings were kept after an amendment, or recorded order and times disagree) | `BindingReasons`, `ReworkOutcomeAsync` | – |
| Every rework result recorded on a booking (one per version) is reported with its own binding; the History, the review row and "Check the stored decision" show only those bindings, never a raw stored number | `WithOutcomesAsync`, `register.js` | – |
| A rework result whose answer was lost (no reply, a server error, an unreadable reply) is kept on the tablet for that signer, with what was pressed, until a check of the stored decision for the version pressed settles it; the check cross-checks the result list against the decision history and stays "unconfirmed" when they disagree | `register.js` | – |
| A group receipt names its signer and the digest of the frozen request; a receipt that cannot show its entries is accepted only on a matching signer and digest | `DecisionGroup.Digest`, `register.js` | – |
| The database accepts a binding to an amendment at any depth of the booking's own history, and refuses one outside it | `db/27` trigger | – |
| The list of stored results the HOD must reconcile is produced by the same rule as the API, and the upgrade counts it with that same list | `db/27` `qa.RegisterUnresolvedBindings` | – |
| A reconciliation or set-aside archives exactly the record the HOD reviewed; if the kept record changed meanwhile nothing is archived and it is reviewed again | `register.js` | – |

## M. R69: Astra's review of R67 and R68

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R69"):

| Rule | Where in code | Setting |
|---|---|---|
| A rework PASS/FAIL press is kept on the tablet until its fate is known: a stored result, a later version with nothing on the pressed one, a confirming answer, or one of the register's own refusals. "Nothing visible yet" is not a fate: the press stays, and the same request (same version, result, booking shown, note and press number) may be sent again, which the register records once or confirms | `register.js` (`outcomeStored`, `outcomeResend`) | – |
| Nothing is sent unless the press is first saved on the tablet and read back | `register.js` (`ocReserve`) | – |
| One press per signer waits at a time; each press has its own number and is cleared only by its own answer, under a lock shared by the signer's tabs. A browser without that lock does not send | `register.js` (`ocLock`, `ocPressId`) | – |
| Only the register's own refusal (a 4xx other than 401, 408 and 429 with a register code) settles a press; anything else leaves it waiting | `register.js` (`OUTCOME_REFUSALS`) | – |
| A stored result counts as confirmed only when every binding field the server returns agrees | `register.js` (`outcomeBindingAgrees`) | – |
| A group's kept record is cleared only if it is still exactly the record that was sent; a group answer that says "not recorded" names no signer and no digest | `register.js` (`gpClear`, `gpAnswer`) | – |
| The HOD's reconciliation list reads a result with no valid recorded order as "order unclear", as the API does | `db/27` `qa.RegisterUnresolvedBindings` | – |

## N. R70: Astra's review of R69

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R70"):

| Rule | Where in code | Setting |
|---|---|---|
| A result already stored for the version pressed answers a later request for that version, before "closed" or "stale version": a lost reply, a correction to a new version and then the same press again are answered with the stored result, never read as "not recorded" | `RegisterService.ReworkOutcomeAsync` | – |
| The same press is the same signer, result, booking shown **and note** (trimmed; empty is no note). The same result with another note is told a result is recorded with a different note; the note recorded first is kept | `RegisterService.RecordedAsync`, `NoteOf` | – |
| The note recorded with each result is returned with it | `ReworkResultView.Note` (`outcomes[].note`) | – |
| The R59 screen run reads its day, the walkthrough's days and the day's entries before it writes anything, as the plant QM; a malformed days file stops it | `tools/register/e2e/r59_screens.js` | – |
| A rework press refused on a later send is kept until the version pressed is looked up; a Section Incharge who can no longer read the booking keeps it for the HOD | `register.js` (`outcomeSend`, `outcomeStored`) | – |
| A press kept by an earlier app (no press number or note) is only checked, never sent again | `register.js` (`ocLegacy`) | – |
| A signer's rework presses and group decisions take one lock; a waiting group is sent first | `register.js` (`gpLock`, used by `ocLock`; `gpSlotBusy`) | – |
| A group answer that arrives after the person signed in changed is not shown to the next person | `register.js` (`groupSend`) | – |

## O. R71: Astra's review of R70

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R71"):

| Rule | Where in code | Setting |
|---|---|---|
| A rework result stored for the version pressed is the answer to that press whatever the booking's version or status now (returned, rejected, a closed month): it is read before "closed" and "stale version", and again under the chain's lock before a new result is written | `RegisterService.ReworkOutcomeAsync` (`StoredFor`) | – |
| A rework note is trimmed of the same characters on the server and the tablet: U+0009–U+000D, U+0020, U+0085, U+00A0, U+1680, U+2000–U+200A, U+2028, U+2029, U+202F, U+205F, U+3000 and U+FEFF; empty is no note; case and inner spaces are kept | `RegisterService.NoteSpace`; `register.js` `OC_SPACE` | – |
| A press sent a second time is marked so in the tablet's record **before** it is sent (under the signer's lock); the refusal of its first send settles it only while the record still shows a single attempt, else the stored decision decides | `register.js` (`ocRewrite`, `outcomeResend`, `outcomeSend`) | – |
| A press is cleared once its state is established (confirmed, or a check finds what is stored) whatever it records about itself; a different press in its slot stays | `register.js` (`ocSettle`) | – |
| A result is confirmed only when every copy of its note the server sends agrees: the `outcomes` entry, its signed decision row and the current `outcome` | `register.js` (`outcomesRead`) | – |
| A second send refused because the signer no longer reviews the booking, with nothing stored, keeps the press for the HOD in its record: it is never sent again from any dialog, screen or tab until a check settles it | `register.js` (`hold`, `outcomeStored`, `ocBanner`) | – |

## C. The seven decisions the plant still has to make

Each is built so that the plant's answer is a setting or a catalogue change, not new code. Until it is answered, the register does what the "Default" column says.

| # | Decision | Default until answered | Where it is set |
|---|---|---|---|
| 1 | The date S1/S2 starts, and how old shifts A, B and C are reported as S1/S2 (shift B in particular) | Bookings keep A/B/C. The shift map reports every old shift as **Unresolved**; nothing is split or re-dated | `db/21` at 06:00 on the agreed day; `Register:ShiftCutover`; `Register:ShiftMap:<old> = S1` or `S2` |
| 2 | Closing a shift with entries still undecided: who owns them | The shift closes as "Shift ended — exceptions open" with the counts per queue (awaiting verification, awaiting approval, adjustments, returned). Those entries stay in the review queues across shifts | Owner per queue: to be agreed; the counts are already on the close view |
| 3 | An unreadable cavity at MR or CRAM | Refused: the maker keeps the draft and Quality is told the cavity is missing | `Register:UnreadableCavityAllowed` |
| 4 | Cover for the PT+FI Section Incharge and for the HOD | No cover. Only the dated GDC ↔ Machine Shop cover is built | Same form as `Register:ReciprocalCover:n:*` once agreed |
| 5 | Post Operations locations and DPR line; "AT PT" routing; rework operations with no DPR column; whether a leak-tester failure is a scrap | PO is its own booking point with no DPR line; unmapped rework is listed as "unmapped"; a tester failure is reconciled against Air Leakage at MC CRAM and differences are flagged, not booked | Private catalogue file ([CATALOGUE.md](CATALOGUE.md)); DPR layout |
| 6 | One worked example of the machining rejection percentage | The current calculation (MR rejects over machining production) is kept unchanged. The screens do not yet mark it as awaiting the example | — |
| 7 | The month-end lock point, and who signs an HOD adjustment | Off. When set, after the lock day only the HOD amends a closed month, and another HOD signs it (never the same person) | `Register:MonthEndLockDays`; second signer to be agreed |

For decision 1 or 5, one traced shift settles most questions: *"Please pick one finished shift and send, with names removed: the punches (or sheet rows) for that shift, the totals on each stage sheet, and the DPR line for that shift. We will check that the three agree."*

## P. R72: Astra's review of R71

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R72"):

| Rule | Where in code | Setting |
|---|---|---|
| A kept press is written in a form that an earlier tablet build (R70, R71) treats as lookup-only: it can check it but never send it again | `register.js` (`ocRecord`, `ocPlain`: `pid`, no `pressId`) | – |
| Before installation, parallel running or any trial on a new build, every open register tab is reloaded and the bundle confirmed; the mixed-build case is rehearsed separately from an all-current trial | Trial procedure | – |
| A result is confirmed only when every note present for the version agrees (entry, decision row, current `outcome`), each is text or empty, and the unknown-binding reason in `outcome` matches its entry | `register.js` (`outcomesRead`, `outcomeRead`) | – |
| A check refused by the register as `not_found` or `not_reviewer` keeps the press for the HOD; any other 403/404 assigns no reason | `register.js` (`outcomeStored`, `ocKeepForHod`) | – |
| The tablet says a hold is saved only when the write succeeded; otherwise it says it was not saved and keeps the press lookup-only for that page | `register.js` (`ocKeepForHod`, `ocHoldSaid`, `OC_HOLD_NOT_SAVED`) | – |
| A second send is marked `sending` before it leaves; a mark left by a send whose answer was never handled makes the press lookup-only after a reload | `register.js` (`outcomeResend`, `OC_SENDING`) | – |
| A replay found after the booking closed or changed says the result "was already recorded on version n" | `register.js` (`outcomeSend`, `outcomeAnswered`) | – |

## Q. R73: Astra's review of R72

Confirmed business rules this round makes exact (synthetic tests named in [README.md](README.md), "Round R73"):

| Rule | Where in code | Setting |
|---|---|---|
| A kept press is written in a form that R70, R71 and R72 cannot read (`{ oc: 3, press }`): they leave it in its slot and never check, settle, clear or send it; the storage key is unchanged | `register.js` (`ocText`, `ocParse`) | – |
| Before a check that could need a hold, the check's own marker is saved in the press's slot and read back; a press marked `check`, `sending` or `hold` is never sent again, in any tab | `register.js` (`ocCheckStart`, `ocCheckEnd`, `ocRewrite`) | – |
| After a second send, the press is checked only until a check settles it; no answer, timeout or reload re-enables sending | `register.js` (`outcomeResend`, `OC_SENDING`) | – |
| The tablet says other tabs honour a hold only when storage holds a mark that makes them do so | `register.js` (`ocHoldSaid`, `OC_HOLD_REASON_NOT_SAVED`, `OC_HOLD_NOT_SAVED`) | – |
| A stored note is established only by the signed decision row; a note found only elsewhere is unknown, and unknown is never confirmed | `register.js` (`outcomesRead`, `ocNoteAgrees`, `outcomeConfirmed`) | – |
| A refusal settles a press only with the register's status for its code and its echo of that very request | `RegisterController` (`WithRequest`), `register.js` (`OUTCOME_REFUSALS`, `outcomeRefused`) | – |
| A second send refused because the signer may no longer record rework results keeps the press for the HOD | `register.js` (`OC_HOLDS`, `OC_NOT_SECTION_INCHARGE`) | – |
| A decision time is a valid ISO 8601 date-time; a malformed one never matches | `register.js` (`SERVER_TIME`, `utcMs`, `sameTime`) | – |

**Next work (Astra, R72 review), on synthetic fixtures, with H1/H2 tracked alongside:**
1. Per-weld booking (rule 1): one operation per welding punch.
2. Selected review within a summary row (rule 2). The selected booking IDs and their versions are frozen when the verifier or HOD confirms; a booking that changes afterwards is not approved by that confirmation. Acceptance: 20 bookings; verify 18, return 1, leave 1; HOD approves 15 of the 18 → Approved 15, Verified awaiting approval 3, Returned 1, Pending verification 1.

**Trial additions (Astra, R72 review):** in the mixed-build run, for each of R70 and R71, an R73 press checked from the older tab (what both tabs say, and whether the exact record survives); on two already-open current tabs, the hold write refused after a lookup 404, once before any second send and once after a second send loses its reply, then access restored, recording the POST count and the stored decision count.

## R. R74: per-weld booking and selected review (plant rules 1 and 2), and Astra's review of R73

Confirmed business rules this round builds (synthetic tests named in [README.md](README.md), "Round R74"):

| Rule | Where in code | Setting |
|---|---|---|
| A welding punch is one welding operation. Welding is the matrix operation codes in the setting (the synthetic catalogue uses `WELD`, including RCM at G12) and the legacy operation `Welding`; the tablet reads the same list from the context | `RegisterRules.cs` (`WeldRules.IsWelding`, `WeldRules.Check`), `register.js` (`isWelding`, `weldCodes`) | `Register:WeldingOperations` (default `["WELD"]`), `Register:OneWeldPerBooking` (default on with two levels) |
| Every route that creates welding work is checked: a new punch, a correction, a rebook and an HOD amendment. Two or more welds are refused with nothing saved (`weld_one_operation`); the tablet never changes 2 into 1 without the maker seeing it and saving again | `RegisterService.cs` (submit, correction and rebook), `register.js` (outbox refusal, `WELD_WAS_MANY`) | – |
| Each weld punch gets its own PASS or FAIL through the existing rework-result rules (one result per version, bound to the booking shown) | unchanged R59–R73 outcome rules | – |
| A booking of several welds made before per-weld booking stays as booked, with one result for all its operations. A correction, rebook or amendment keeps that count or corrects it to 1; any other count is refused (`weld_aggregate_count`) | `WeldRules.IsAggregate`, `WeldRules.Check` | – |
| A later FI scrap of a welded wheel is one FI rejection on FI's date; it alters no weld result | unchanged booking-point rules | – |
| The Section Incharge tells two weld punches apart by punch time and entry number; there is still no wheel-number field | `register.js` (`WELD_TWINS`, "Entry {0}") | – |
| The verifier and the HOD start from the summary rows (model and defect) and open a row's bookings; counts are in bookings and `verified = approved + awaiting approval` | `RegisterService.ReviewRowsAsync`, `GET review/rows`, `register.js` (`renderReviewRows`) | context `selectedReview` (two levels) |
| Only the bookings ticked are decided. The confirmed set of `{submissionId, version}` is frozen and sent once as a group (existing group number, pending record and receipt). A member that changed, was decided, left the reviewer's scope or is not eligible means no decision for any member; the reviewer chooses again. At most 200 per confirmation | `register.js` (`selEligible`, `confirmSelected`, `groupDecide`), `RegisterService.GroupDecideOnceAsync` (unchanged, all-or-nothing) | `GROUP_MAX` 200 |
| A wrong booking is returned on its own with its mandatory reason; an unticked booking stays pending | existing `Return` decision | – |

**Historical aggregates:** bookings of several welds before R74 are kept as booked and shown as "Earlier booking of n welding operations in one booking (before per-weld booking)". The rework report counts operations and bookings apart. **Plant question:** keep them as booked, or correct each to one weld and book the others as new punches?

**Plant question (physical wheel association):** the register has no wheel identity, so it cannot show that two weld punches were the same wheel, or join a weld to the FI scrap of that wheel. Should a wheel number or tag be recorded at welding and FI, or are the punch count, punch time and entry number enough?

**Still for later rounds (not started):** cavity handling (rule 3), new cover roles (rule 5), leak-to-scrap automation (rule 6), the month-end policy (rule 8), historical shift mapping and the machining denominator (rule 7).

**R75 (Astra's review of R74; no new plant rule):** the one-weld rule is judged against the booking **in force** and checked again when an amendment is approved, so a superseded count can never come back. The review rows count every non-void booking of the range (or refuse a range too large to count) and page each row's bookings; a booking approved directly by a second HOD after an HOD's month-end correction is counted apart (`approvedDirectHod`), so Verified = Approved + Pending approval. Two welds are told apart by a booking reference (first 8 and last 4 characters of the booking number) and the punch time to the second, on the card and in the PASS/FAIL confirmation. The plant question on physical wheel identity stays open.

**R76 (Astra's review of R75; no new plant rule):** a rework result whose check in an earlier register version may have kept it for the HOD is only ever looked up after the upgrade, never sent again, even after an empty read; a matching stored decision still settles it, otherwise the HOD reconciles it. A review row changing while it is paged is read again from its first booking (or refused `rows_changing` while the range keeps changing), and chosen bookings are judged by their own number and version, not by which cards happen to be loaded. Rehearsal confirmed on synthetic data: two weld operations at PT and the same wheel's FI scrap the next day are each counted once, on their own detection dates (weld rework in the "Unmapped rework" note, as PT welding 3B–4 still has no Detailed Rework Data column; the scrap as FI 1 and CRAM 1 on the next day). The plant question on the Detailed Rework Data column for PT welding stays open.

**R77 (Astra's review of R76; no new plant rule):** a press kept by an earlier register version during a check stays lookup-only through every rewrite, also when the tablet cannot store the rewrite (the original record is then left exactly as it was). The selected-booking confirmation counts bookings and wheels from each chosen booking's own current record, and a booking that cannot be shown in full keeps Confirm off. Rehearsed on synthetic data with two levels: 52 bookings read one per page, the first and the 52nd confirmed, and exactly those two stored as verified at version 1. Parallel running stays on hold for the DPR mapping of unmapped rework, the machining denominator and reconciliation of a worked shift; physical identification of a wheel between PT and FI remains a plant decision.

**R78 (Astra's review of R77; no new plant rule):** a chosen booking is judged by the register's current answer, never by the card still on screen: when the register holds a later version, or the booking was decided meanwhile, the choice is marked changed and must be made again. A booking counts on the confirmation only when its number, version, maker, time, kind-specific details and wheel or operation count agree with one another. A review range reads only the shops, dates and shift asked for, and the whole amendment chain; a signer whose access changes during the read sees nothing and signs in again. A 20,000-booking range was measured on synthetic data. The supervised release-signed tablet trial on the isolated synthetic instance is for diagnosis; plant-server installation, parallel running and live capture stay on hold, and the plant sheets and the DPR stay in use.

**R79 (Astra's review of R78; no new plant rule):** a booking counts on the confirmation only when its details meet the register's own rules for its kind; a leak test with no result is shown as "result not recorded" and never as Pass. When the card on screen and the register's answer differ for the same version, the choice is marked changed. A changed choice is taken out, the list is read again and the corrected entry is chosen afresh. A refresh restores a deep page in one read of that row only. An answer that arrives after a check has ended changes nothing on the tablet. A signer whose shops change during the last step of a read sees nothing and is told why. The supervised release-signed tablet trial on the isolated synthetic instance is for diagnosis; plant-server installation, parallel running and live capture stay on hold, and the plant sheets and the DPR stay in use.

## D. The plant's answers (10 Dec 2026): confirmed rules and what the build still needs

Summarised from Quality's written reply (the reply itself, names and any plant figures stay outside Git). Nothing below was built until R74; **R74 builds rules 1 and 2** (section R); the rest is not built yet. "Build today" was checked against the code at R70. **R71: corrected after Astra's review of R70**: only what the reply supports is listed as confirmed; what it leaves open is listed as a question, not as a rule.

| # | Confirmed by the reply | Build today | Change needed (planned, not started) | Still to confirm before building |
|---|---|---|---|---|
| 1 | Rework PASS/FAIL is recorded **per welding operation**, against that operation's acceptance criteria. A wheel welded twice is **two punches**, each with its own independently assessed result. A later scrap at FI is booked once, at FI, on FI's detection date, and does **not** make the welding results FAIL | One result per booking version (matches per punch), and no link from an FI scrap to a result (matches). But one rework punch may carry 2 or more operations, and the maker screen says "one wheel welded twice is 2" | Refuse a **welding** punch with more than one operation under the plant workflow; change the maker screen to one weld per punch. No DB change | Whether one operation per punch also applies to every other rework operation (it is scoped to welding until Quality confirms) |
| 2 | In a summary row the verifier confirms **selected** bookings (e.g. 18 of 20), returns a wrong one on its own with a mandatory reason, and leaves an unavailable one pending; nothing holds the whole row. The HOD approves **selected verified** bookings within a row; pending and returned bookings are never approved | The group endpoint already takes any list of bookings, refuses returns in a group (each return has its own reason) and approves only verified entries. The summary splits rows by status and the screen sends the whole row (no ticking) | Summary rows by model and defect with counts per status. Verifier: Total entries, Verified OK, Returned NG, Pending. HOD: Total, Verified, Approved, Pending approval, Returned. Each row opens to its bookings with a tick per booking and "Correct Entry / Approve selected (n)". Test: approving 15 of 18 verified leaves exactly 3 awaiting approval. No DB change | – |
| 3 | Cavity is mandatory for MR and CRAM. If the mark cannot be read, the maker saves the punch as **"Cavity unreadable"**, physically holds the wheel and leaves it for the verifier; the entry stays pending; **only the verifier** assigns the cavity | `Register:UnreadableCavityAllowed` is off, so the punch is refused. Turning it on **alone** saves an ordinary entry: the verifier cannot set a cavity, there is no hold flag and no pending queue for it | Deliver together, never the setting alone: the "Cavity unreadable" save with a hold flag, its pending queue for the verifier, and a verifier "assign cavity" action (its own decision, not a maker version); Verify refused until a cavity is assigned; the maker cannot set it. DB migration (decision constraint) | – |
| 4 | Shifts are S1 and S2. The **detection day and shift are set automatically** (no manual choice); the maker enters the **casting date and casting shift** | The maker picks the day (today or yesterday) and the shift at shift start. Casting date and shift exist on PT/FI rejections, and with two levels they are **already required** there (`CheckCastingAsync`: `casting_required`); elsewhere they are not asked | Take the day and shift from the calendar at shift start; require casting date and shift at the further booking points the plant names. No DB change | Which booking points besides PT and FI need the casting date and shift (MC CRAM, PO) |
| 5 | Bookings still **awaiting verification** when a shift closes go to the **general-shift verifier's pending list**. The casting and machining verifiers may cover one another; the **Plant Head covers the HOD**. (R73: who may close the shift is not confirmed: see the last column) | An operator can end their own stint and hand over (Handover); the final closure of a shop's shift needs an eligible reviewer and no outstanding exceptions, otherwise (an operator's Close, or exceptions still open) the shift is recorded as "exceptions open" and the entries stay in the queues (`RegisterService.CloseShiftAsync`) (R74 correction: R73 said "an operator closes today", which describes ending a stint, not the shop-shift closure). A pending rework result is not counted as an exception. Cover is a dated GDC ↔ Machine Shop pair. The HOD may verify but may not record a rework result. There is no Plant Head role | Once confirmed: per-stage cover (PO, PT+FI), a Plant Head role, and the close counts | **Who may close the shift** under the future plant rule (R73, Astra: the reply does not name the role), and **which pending items permit closure**; who owns a late rework result after a cover has ended; whether the HOD may record welding results (the reply does not clearly grant it); whether the Plant Head is the second signer of an HOD correction (the reply does not grant it automatically) |
| 6 | Quality scraps a leak-machine reject at the **Machine Shop** | A leak FAIL is its own booking; the Air Leakage scrap is booked separately as an MC CRAM rejection, and a bridge flags differences | Count **one** scrap, on the detection date. The separate Air Leakage entry and the reconciliation bridge stay until the question opposite is answered | Whether the machine's result creates the booking or Quality confirms it, and how a difference between the machine and Quality is handled |
| 7 | Setting usage stays out of the rejection count. **The production denominator formula will be provided** | MR% and CRAM% = rejections ÷ machining production (setting adds 0) | None until the formula arrives | The formula |
| 8 | After month end the HOD may correct for **at most 2 days**; the **Plant Head sees** the correction. A rejection is counted in the period of its **detection date** | `Register:MonthEndLockDays` is unset (off). Setting it to 2 **alone** would leave days 1–2 open to everyone and still let the HOD amend a closed month later, with no end | Days 1–2 after month end: the HOD only; refuse later amendments of a closed month; a correction report for the Plant Head | Whether a correction reissues the earlier month's report or is shown as an adjustment statement (the reply settles attribution, not this); the exact cutoff (calendar days or working days, and the hour); who signs the HOD's correction |

**R72 additions (Astra's review of R71):**

- **Ordinary return (restored, confirmed):** when the verifier returns a booking (with its reason), the **maker** corrects that booking, which creates its next version, and the **verifier** checks the new version. The returned version is never approved.
- **Acceptance example A (rule 1):** one wheel welded twice is two weld punches, each with its own PASS or FAIL; the same wheel later scrapped at FI is one FI rejection on FI's detection date. Expected: two rework results that stay as recorded (a FAIL on the first weld and a PASS on the second both stand), and one scrap counted once, at FI, in the period of FI's detection date.
- **Acceptance example B (rule 2):** a summary row of 20 bookings; the verifier confirms 18, returns 1 with its reason and leaves 1 pending. The HOD ticks and approves 15 of the 18 verified. Expected: Approved 15, Verified awaiting approval 3, Returned 1, Pending verification 1; neither the returned nor the pending booking can be approved.
- **Question (rule 3):** if the verifier also cannot identify an unreadable cavity, what is recorded (an "unidentified" cavity, a scrap without cavity, or a hold that stays open), and how that wheel appears on the cavity-wise sheet.
- **Question (rule 5):** whether an operator may close a shift with particular items pending (for example an unreadable-cavity hold or a pending rework result), or only with bookings awaiting verification.
- **Test to add with rule 4:** a maker session that starts before and continues past 06:00 or 18:00. The detection day and shift taken at session start may be wrong for bookings made after the change; the automatic detection must be taken per booking (or the session ended at the change), and the test must show which.

**Build order (Astra's, R71):**
1. Per-weld booking (rule 1) and selected review within a summary row (rule 2).
2. The complete unreadable-cavity workflow (rule 3) and the automatic detection day and shift (rule 4).
3. Cover, leak posting and month-end permissions (rules 5, 6 and 8) only once their ownership and reporting rules above are confirmed.
4. Historical shift mapping stays **Unresolved** until Quality supplies the S1/S2 start date and the A/B/C mapping.

**Still open (asked again in the next prompt), besides the column above:**
- The date S1/S2 starts, and the A/B/C → S1/S2 mapping (A → ?, B → ?, C → ?).
- How a sheet total for an old shift that crosses 06:00 or 18:00 is shown. Until then it stays **Unresolved**.
- The DPR headings for the Post Operations total, "AT PT" and rework operations with no DPR column.
- The worked example shift, which the plant will send. The DPR headings, the machining denominator and the worked shift are still needed to reconcile.

Decisions 2, 3, 4, 7 and the leak part of 5 in section C are partly answered as above; their defaults stay in force until each change is built and reviewed.

## S. R83: the plant's answers of 14 Dec 2026 and the review of the R82 screens

Summarised from Quality's written answers and the plant's review of the R82 screenshots. The answers themselves, the photos, staff names and any plant figures stay outside Git.

**Confirmed rules**

| # | Rule (as confirmed) | R83 build |
|---|---|---|
| 1 | **Weld:** the Section Incharge identifies the wheel by physical verification and verifies the weld. The maker's screen asks for no wheel number on a weld | Unchanged (no wheel-number field on rework) |
| 2 | **Unreadable cavity:** if neither the maker nor the verifier can read it, the wheel is kept on **HOLD**. Nothing is booked as "cavity unreadable"; the Section Incharge confirms the cavity before the wheel is booked. Applies to Machine Shop MR, Machine Shop CRAM, PT CRAM and FI CRAM | Built. `Register:UnreadableCavityAllowed` **stays false** (this supersedes the 10 Dec answer in section D, rule 3). The server's refusal and the tablet both say: "do not book this wheel. Keep it on HOLD; the Section Incharge must confirm the cavity before it is booked". The MR/CRAM form no longer offers a "cavity cannot be read" box; it shows the HOLD rule instead (GDC Warm-Up and casting rejects keep the box where the cavity is not required) |
| 3 | **Shifts:** there are no old A/B/C records. Everything was recorded under S1/S2 | Decision 1 in section C is answered: S1/S2 apply from the **first register day**. On the plant server db/21 runs before the first day, and `Register:ShiftCutover` is that day; `Register:ShiftMap` is not needed. A/B/C remain only in the old-data regression tests |
| 4 | **Handover:** pending entries are marked **"Pending For Verification"**, stay on the Section Incharge's regular work page, are verified finally by the authorised Verifier, and every pending entry is included in the shift handover | Built: the two-level status text is "Pending For Verification" (server and tablet), the handover lists "*n* pending for verification", and the sheets list "*n* bookings pending for verification" |
| 5 | **Leak:** Quality records the model and casting of the wheels from leak testing (machining) and only posts | Unchanged (leak test keeps model, casting date, result). The DPR headings for the blank revised sheet are still awaited |
| 6 | **Month-end:** corrections for December until **2 January at most**; the Plant Head **receives** the revised report (does not sign); "previously reported 11, adjustment −1, revised 10" appears **only** in the Plant Head's summary report; the management board shows corrected figures only | Built: `Register:MonthEndLockDays = 0` with the new `Register:MonthEndHodDays = 2`. From the 1st of the month after, only the HOD changes a closed month (by an amendment with a reason); from the 3rd the month is **final** and the server refuses every change to it (`403 month_final`): new bookings, corrections, amendments, and verification, approval or return of a booking (single or group). A booking still awaiting a decision on the 3rd stays as it is and is not counted as approved; a rework result (pass/fail, which changes no figure) is still recorded. The management board already shows the corrected (approved) figures. The **Plant Head's adjustment summary** (previously reported / adjustment / revised) is **not built yet**: it needs the report's layout. Until then the corrections are visible in the register's amendment history |

**From the review of the R82 screens (Machine Shop and start screen)**

| Point | R83 build |
|---|---|
| The shift choice must be S1 and S2 only | The plant-profile run applies db/21 and shows S1/S2 only (A/B/C are switched off) |
| Quality cannot tell at Start which machines are running | New `Register:MachinesAtStart` (default: **off** with two levels). The start screen asks for the station and shift only; the shift offers every machine of the station, and each entry names its machine |
| Quantities must be 1 | One wheel per punch (already on with two levels) is part of the plant profile: the reject form has no quantity box |
| MR (and CRAM) at the Machine Shop need the casting cavity and casting date, with the detection date and time | New `Register:CastingDateAtMachining` (default: **on** with two levels). Machine Shop MR and CRAM rejects require the casting date (never after the detection day; no casting shift at the Machine Shop). The cavity is required as before. The form shows the detection day and shift; the time is the punch's own (taken at Save). A correction of an earlier record without a casting date may keep it (same category), as with a missing cavity |
| The machine names for GDC and machining for the trial | The plant may send the machine master. It is kept outside Git and loaded on the plant server at installation (the set-up tool / db/10 loader), never in the repository |

**Plant profile (settings for the trial):** `Register:ApprovalLevels = 2`, `Register:OneWheelPerPunch = true`, `Register:CavityRequired = true`, `Register:UnreadableCavityAllowed = false`, `Register:CastingDateAtMachining = true`, `Register:MachinesAtStart = false`, `Register:MonthEndLockDays = 0`, `Register:MonthEndHodDays = 2`, db/21 before the first day and `Register:ShiftCutover` = the first day. The synthetic screenshots of R83 (`r83_*`) are taken with this profile (`tools/register/e2e/r83_plant.js`).

**Machining rejection formula (received from the plant on 14 Dec 2026, with its Machine Shop MR sheet; the sheet and its figures stay outside Git).** Per model and cavity, for the month:

| Symbol | Quantity | Rule |
|---|---|---|
| A | Total production | as counted at the Machine Shop |
| B | Total rejection | the sheet's Total, which **includes** the SETTING column |
| C | Setting rejection | included in B |
| D | Final production | D = A − C |
| E | Final rejection | E = B − C |
| | **Final rejection %** | E ÷ D × 100 |

Setting rejection is deducted from **both** production and rejection. Example with made-up figures: A = 1,000, B = 24, C = 4 gives D = 996, E = 20 and 20 ÷ 996 × 100 = 2.01 %. The sheet is kept cavity-wise by model, with a model summary grouped by customer.

How the register matches it: setting usage adds 0 to the rejection (plant rule of 7 Dec), so the register's MR count is already E. The register divides by the machining production **net of setting** (`DprMonth`: "Machining production is NET"; `RegisterAnalysis` subtracts the setting column from a workbook's received count). That is D only if the production counted at the Machine Shop **excludes** the wheels used for setting. **Question for the plant:** is the Machine Shop production that will be entered gross (setting wheels included, like A)? If so, the register must subtract the setting usage from it before dividing. Nothing in the calculation was changed in R83; it changes only once the plant confirms.

**Still owed to the plant:** the worked shift (made-up figures in the plant's sheet format), now with the formula above. **Still awaited from the plant:** the answer on gross or net Machine Shop production, the DPR headings for the blank revised sheet, and the layout of the Plant Head's adjustment summary.

### S.1 R83 follow-up: Astra's review of R83 (`f0d4c44`) and the Fable check

Fixed in one consolidated follow-up; each fix has a regression test that fails on `f0d4c44` (`RegisterR83FollowUpTests.cs`, `RegisterR83RuleTests.cs`, `r83_plant.js`).

| Point | Rule now |
|---|---|
| HOLD on older records (Astra M1) | Only a record **already booked** as "cavity unreadable" (same category, no die) keeps that flag when other fields are corrected, rebooked or amended. Any other record (an older MR or CRAM booked without a die included) cannot **newly** declare the cavity unreadable: the server refuses it with the HOLD sentence, and the tablet shows the HOLD note instead of the box |
| Start without a machine list (Astra M2, Fable M1) | With `Register:MachinesAtStart` off, the server starts a Quality maker's shift with the **shift's roster** (every machine in service at the station that day and shift) and ignores the ids sent, so a tablet holding an older list is never refused `machine_not_in_service`. The tablet sends none. With the setting on, the R58 rule stands |
| Detection time (Astra M3) | The time recorded is the **server's receipt** of the entry: at Save when the tablet is online, later when it is offline. The form now says so. **Question for the plant:** is the time the wheel was found needed (the tablet would then send the time of Save, checked against the shift), or is the receipt time enough? |
| Final month (Astra M4, Fable L2, M2) | A rebook checks both days for `month_final` before `month_closed`, again under the lock: `403 month_final` out of or into a final month. Reopening a shift and marking a shift not worked are refused `month_final` too. **Close** is still allowed in a final month: it seals a worked shift and changes no figure. The tablet disables Save on a correction, amendment or rebook of a final month and says why |
| Month-end settings (Astra M4, Fable L6) | The API refuses to start when `Register:MonthEndLockDays` is negative (−1 used to turn the lock off silently beside `MonthEndHodDays`) |
| Casting shift (Astra L1) | At PT and FI the casting shift must be one of the shifts **in force on the casting date**; a retired shift (A/B/C after the cutover) is accepted only for a casting date before `Register:ShiftCutover` when the historical calendar lists it, or when an older record keeps it (`casting_shift_not_in_force`) |
| HOLD wording (Astra L1) | Under the HOLD rule a missing MR or CRAM die says "Choose the die (cavity no.) that cast the wheel." with no "or tick cavity unreadable" |
| Plant profile (Astra L2) | The plant-profile run sets `MonthEndLockDays = 0`, `MonthEndHodDays = 2` and `ShiftCutover`, and checks them in the context |
| Casting date age (Fable L10) | A casting date more than **366 days** before the detection day is refused `casting_too_old` (a typing slip), unless an older record keeps it. `Register:CastingDateMaxAgeDays` sets another limit; 0 turns it off. One-level: off unless set |
| HOD amendment (Fable L5) | An HOD amendment of a posted MR booked without a casting date keeps that (the amendment is checked against the booking in force) |
| Screens (Fable M5, M6, L1, L7, L8) | A local check message clears as soon as the field is changed; the casting date is echoed as a date ("Casting date: Mon, 7 Aug 2034"); the machine board under the plant profile is titled "Machines at this station this shift" with "No count from you" (not a fault); the handover tile reads "Pending For Verification"; Hindi for every new sentence |

**Open plant decisions (documented, not changed):**
- **Fable M3:** an HOD amendment filed on the 2nd (the last correction day) cannot be approved by another HOD on the 3rd, because the month is final. Should the second HOD's approval be allowed on the 3rd, or must both happen by the 2nd?
- **Fable M4:** with `MonthEndLockDays = 0`, an offline punch from the month's last shift that reaches the server on the 1st is refused `month_closed` and can only be entered by the HOD's amendment. Is that acceptable, or should the last shift's punches get a grace period?
- **Astra:** during the HOD's correction days (1st and 2nd), may pending bookings of the closed month still be **verified or approved**, or are only the HOD's corrections allowed? The build currently allows the decisions until the month is final.


### S.2 R84: Astra's review of the R83 follow-up (`3264c81`)

Fixed in one consolidated correction. Each fix has a reproduction:

- M1, M3 and L1 tests (`RegisterR84Tests.cs`) fail on `3264c81` and pass now;
- the M4 test needs the new clock seam, so it cannot run on `3264c81`. Astra reproduced M4 independently;
- the tablet checks for M2 and M3 are in `r83_plant.js`.

The regression suite is kept as it was.

| Point | Rule now |
|---|---|
| Stale amendment (Astra M1) | Approving a rejection amendment takes the chain lock, reads the booking **in force at that moment** and checks the amendment against it again: the punch rules (cavity unreadable under HOLD, die needed) and the casting rules (casting date, casting shift, age). If the amendment would now break one, approval is refused `409 approval_rules` ("This amendment can no longer be approved: the booking in force changed after it was made…"). Nothing is approved and the figures in force are unchanged. The amendment stays pending; the approver returns it, or a new amendment is recorded from the booking in force. A correction of a pending amendment is judged against the booking in force too, not against the record it replaced. The same applies to a missing casting date and a grandfathered quantity |
| Empty roster (Astra M2) | With `Register:MachinesAtStart` off, the shift's roster is authoritative **even when it is empty**. The shift board and the reject form then offer no machine and say: "No machines are in service at this station for this shift. Check the station and shift or ask the Quality Manager." (Hindi: "इस शिफ्ट में इस स्टेशन पर कोई मशीन सेवा में नहीं है। स्टेशन और शिफ्ट की जाँच करें या क्वालिटी मैनेजर से पूछें।"). Save of a new entry that needs a machine is stopped with the same sentence. The handover reads "All machines in service at this station for the shift" |
| Casting shift follows the casting date (Astra M3) | Server and tablet use one schedule. A casting date **before** `Register:ShiftCutover` offers the shifts worked before the cutover; a casting date **on or after** it offers the shifts in force (S1/S2). An older record keeps its combination. The tablet rebuilds the casting-shift choices whenever the casting date changes and clears a choice that is no longer offered. The context reports the schedule as `castingShifts` (cutover date and the shifts before it) |
| Final month at the instant written (Astra M4) | Reopen and Mark Not Worked check `month_final` **after** every awaited read, at the same instant that is written to the record (`ReopenedAt`, `ClosedAt`). A request that starts before the 3rd and writes after midnight is refused `403 month_final`. Reopen now holds the shift lock, as Close and Mark Not Worked do |
| Rebook order (Astra L1) | A rebook checks **both** days for `month_final` first, then both for `month_closed`, before the lock and again inside the transaction. A final destination month is no longer hidden behind a closed source month |

**New setting, a plant decision: `Register:CastingShiftsBeforeCutover`.** It lists the shifts the plant worked before the register's first day (the cutover). If it is not set, the historical calendar's shifts are used (`Register:HistoricalShifts`, A, B and C by default). The plant has said that all of its earlier records are under S1/S2, so for the plant the setting would be `S1,S2`. **The historical casting schedule must be confirmed with the plant before installation.** The register does not invent an A/B/C history for castings made before its first day. The synthetic tests use A/B/C before a synthetic cutover only to exercise both schedules.

**Worked shift (owed to the plant, now built).** [WORKED_SHIFT.md](WORKED_SHIFT.md) traces one synthetic S1 shift:

- from the punches to the Machine Shop MR sheet in the plant's layout;
- through the machining formula, A to E and the final rejection %;
- to the day line the register exports.

Every figure is synthetic. The workbook's formulas are recalculated and compared with the register's own figures (59 of 59 agree). The gross/net question stays open: with gross production the register would show E ÷ A (3.00 % in the example) instead of E ÷ D (3.06 %).

**Still open with the plant (unchanged by R84):**

- the HOD amendment filed on the 2nd and approved on the 3rd;
- an offline late entry after month-end;
- verification and approval during the HOD days;
- detection time vs receipt time;
- the historical casting calendar (above);
- the maximum casting age (366 days, provisional);
- the gross/net Machine Shop production;
- the Plant Head summary layout;
- the DPR headings;
- the machine master.

### S.3 · R85 review scope

The MR worksheet total includes SETTING. The register's MR measure excludes it. Both values are shown together. The monthly review export is an approved-only snapshot of S1, S2 or their union. Earlier A/B/C shifts are outside that export. The existing DPR and official rate are unchanged. Customer assignments are supplied privately by model ID through the optional Register:ModelCustomers configuration section. Missing assignments appear under Unassigned. No customer or machine master is shipped.

Actual detection time remains a proposed field in operator practice only. Retain receipt time on the server. Confirm time capture, historical shifts, maximum casting age, late punches, approval windows, production basis, machine numbers, the adjustment statement and DPR headings with the plant. One-wheel rejection and one-weld rules remain. Setting is usage and other rework is counted in operations.

The HOLD instruction remains physical. No wheel is booked as a new unreadable MR or CRAM. A separate HOLD log, a new equipment import workflow, expanded rework trace, delay analysis and the outstanding-action report are separate proposals. No live trial, parallel operation or replacement of the current paper records is authorised.

## R127: the stage-wise calculation

The plant has supplied its stage-wise rejection calculation. It answers decision 26 and nothing else.

| Point | Rule now |
|---|---|
| Casting | GDC rejection = casting defects + warm-up. Consolidated CR = GDC rejection + Post Operations. Both over casting production |
| Machining | Actual MR = rejection including setting − setting, over gross production − setting. Setting is deducted once. A historical net count is used as it stands |
| CRAM | Found at machining + PT + FI, over the same production without setting. MR is not deducted |
| Plant | Consolidated CR + actual MR + overall CRAM, over casting production. Percentages are never added |
| Earlier workbooks | Keep their own basis, with setting inside CR, and are labelled so |

The cavity sheet and the new DPR columns follow the plant's description. Their final form, the period or casting-date basis, and the placing of Post Operations, PT and FI stay open: decisions 14, 27, 31, 32 and 35 in [R127_TRACEABILITY.md](R127_TRACEABILITY.md).

## R128: no new decision

R128 answers no open decision and adds none: 34 of the 35 in [R128_TRACEABILITY.md](R128_TRACEABILITY.md) stay open. Where a correction needed a rule, it follows one that was already given:

* An entry belongs to a shift that has started. The server's clock decides, without tolerance.
* An approved cancellation stays. An older change that waits for approval is refused instead of undoing it.
* Figures of one shop are not judged by the plant's target.

One question is new and has no number yet: may the HOD verify an entry? The register allows it, and that HOD can then not approve it. Nothing was changed.

## R129: no new decision

R129 answers no open decision and adds none. It says more exactly what the register does today for decision 7 (the HOLD limit), see [R129_REVIEW.md](R129_REVIEW.md). Three questions have no number yet: who corrects a returned change when its author is away, may a shift be recorded as not worked before it begins, and may the HOD verify an entry.
