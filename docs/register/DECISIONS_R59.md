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

## D. The plant's answers (10 Dec 2026): confirmed rules and what the build still needs

Summarised from Quality's written reply (the reply itself, names and any plant figures stay outside Git). Nothing below is built yet: R70 only records the rules. "Build today" was checked against the code at R70.

| # | Confirmed rule | Build today | Change needed (planned, not started) |
|---|---|---|---|
| 1 | Rework PASS/FAIL is recorded **per rework (welding) operation**, against that operation's acceptance criteria, not against the wheel's final disposition. A wheel welded twice is **two rework punches**. A later scrap at FI is booked once, at FI, on its detection date, and does **not** make the welding punches FAIL | One result per booking version (matches per punch), and no link from an FI scrap to a result (matches). But one rework punch may carry 2 or more operations, and the maker screen says "one wheel welded twice is 2" | Refuse a rework punch with more than one operation under the plant workflow; change the maker screen to one operation per punch. No DB change |
| 2 | In a summary row, the verifier confirms the **selected** bookings together (e.g. 18 of 20), returns a wrong one on its own with a mandatory reason, and leaves an unavailable one pending; nothing holds the whole row. The HOD approves **selected verified** bookings within a row; pending and returned bookings are never approved; returned ones are corrected by the maker and verified again | The group endpoint already takes any list of bookings, refuses returns in a group (each return has its own reason) and approves only verified entries. The summary splits rows by status and the screen sends the whole row (no ticking) | Summary rows by model and defect with counts per status. Verifier: Total entries, Verified OK, Returned NG, Pending. HOD: Total, Verified, Approved, Pending approval, Returned. Each row opens to its bookings with a tick per booking and "Correct Entry / Approve selected (n)". No DB change |
| 3 | Cavity is mandatory for MR and CRAM. If the mark cannot be read, the maker saves the punch as **"Cavity unreadable"** and puts the wheel on hold for Quality; the entry stays pending; **only the verifier** assigns the cavity | `Register:UnreadableCavityAllowed` is off, so the punch is refused. When on, it saves as an ordinary entry; the verifier cannot set a cavity and there is no hold flag | Turn the setting on; add a verifier "assign cavity" action (its own decision, not a maker version); refuse Verify until a cavity is assigned; the maker cannot set it. DB migration (decision constraint) |
| 4 | Shifts are S1 and S2. The **detection day and shift are set automatically** (no manual choice); the maker enters the **casting date and casting shift** | The maker picks the day (today or yesterday) and the shift at shift start. Casting date and shift exist but are optional, and only at PO/PT/FI rejections | Take the day and shift from the calendar at shift start; require casting date and shift where the plant wants them (to be confirmed per booking point). No DB change |
| 5 | An operator may close the shift with bookings awaiting verification or a rework result; they wait on the **verifier's pending list** (verifiers work the general shift). A result arriving after a cover ended is recorded by the verifier as in rule 4. **Post Operations and PT/FI**: either the casting or the machining verifier, or the HOD, may cover. **The HOD is covered by the Plant Head** | Close with exceptions works and entries stay in the queues; a pending rework result is not counted as an exception. Cover is a dated GDC ↔ Machine Shop pair. The HOD may verify but may not record a rework result. There is no Plant Head role | Count pending rework results at close; per-stage cover (PO, PT+FI) for either verifier and the HOD; let the HOD record rework results; a Plant Head role that may act as the second HOD. DB migration (role) |
| 6 | Leak-test wheels are scrapped at the **machine-shop stage only**; whatever the leak machine rejects, Quality rejects (no separate reconciliation) | A leak FAIL is its own booking; the Air Leakage scrap is booked separately as an MC CRAM rejection, and a bridge flags differences | A leak FAIL counts as the MC Air Leakage rejection on its detection date; remove the separate Air Leakage choice and the bridge. Catalogue data change |
| 7 | Setting usage stays out of the rejection count. **The production denominator formula will be provided** by the plant | MR% and CRAM% = rejections ÷ machining production (setting adds 0) | None until the formula arrives |
| 8 | After month end the HOD may correct for **at most 2 days**; corrections are reported to the **Plant Head**. A rejection is always counted on its **detection date**, even when the month has changed; the earlier month is not revised | `Register:MonthEndLockDays` is unset (off). With 2, the 1st and 2nd stay open to everyone; after that the HOD may still amend a closed month with no end date | Set `MonthEndLockDays=2`; days 1–2 HOD only; refuse later amendments of a closed month; a post-correction report for the Plant Head (needs rule 5's role) |

**Still open (asked again in the next prompt):**
- The date S1/S2 starts, and the A/B/C → S1/S2 mapping (A → ?, B → ?, C → ?).
- How a sheet total for an old shift that crosses 06:00 or 18:00 is shown. Until then it stays **Unresolved**.
- Where casting date and shift are required (MC CRAM, PO, PT, FI).
- The DPR headings for the Post Operations total, "AT PT" and rework operations with no DPR column.
- The production denominator formula.
- The worked example shift, which the plant will send.

Decisions 2, 3, 4, 7 and the leak part of 5 in section C are answered as above; their defaults stay in force until each change is built and reviewed.
