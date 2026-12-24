# R126 requirements traceability

Rules only. Every model, machine, person and figure in the repository is synthetic. The plant's workbooks, replies and master values stay outside Git; a private copy of this matrix carries the master-data comparison.

**Status**

- **Implemented**: built, and tested on synthetic data.
- **Partial**: built, with the stated gap.
- **Provisional**: works on a documented assumption until the plant answers.
- **Awaiting**: nothing is built, or the feature is switched off, because a decision is needed.

"Implemented" never means accepted by the plant. Sources: *Reply* is a plant answer recorded in [DECISIONS_R59.md](DECISIONS_R59.md) or a later review; *Brief* is the R124 request, and *Review* is the independent review of R124 or R125.

## Start and booking

| ID | Source | Requirement | Status | Code | Screen | Test | Remaining action |
|---|---|---|---|---|---|---|---|
| S01 | Reply 7 Dec | Two shifts: S1 06:00–18:00, S2 18:00–06:00. An S2 entry after midnight belongs to the day the shift started | Implemented | `PlantShifts.cs`, `ShiftCalendarProvider.cs` | Start | `R124_every_shift_edge_belongs_to_one_production_day_and_shift`, `r83_plant.js` in S1 and in S2 | Historical shift calendar (decision 20) |
| S02 | Reply, maker file | Start asks for shop, station and shift; it never asks which machines are running | Implemented | `RegisterService.cs`, `register.js` | Start | `R83F_M2_Start_takes_the_shift_roster_from_the_server_and_old_casting_dates_are_refused`, `r83_plant.js` | – |
| S03 | Reply | The machine is chosen on the entry, from the machines of that station | Implemented | `RegisterService.cs` | Entry form | `R93_machine_counts_reconcile_across_runs`, `r103-cells.cjs` | – |
| S04 | Maker file | Models follow the signed-in maker; a machine can serve several makers | Implemented | `MakerFlow.cs` | Entry form | `R101_maker_rework_is_stage_bound_and_preserves_the_cast`, `r101-connected.cjs` | Confirm the final maker file |
| S05 | Reply 7 Dec | One rejection booking is one wheel | Implemented | `RegisterRules.cs` | Entry form | `R59rev_one_punch_is_one_wheel_and_MR_and_CRAM_need_the_cavity` | – |
| S06 | Reply | With the confirmed rules every booking counts one: one wheel for each rejection of any category, machine setting included, and one operation for each rework booking of any kind, welding or not. Only the earlier profile lets setting usage and rework other than welding keep a quantity, and an older record keeps the quantity it had | Implemented | `RegisterRules.cs` (`PunchRules`) | Entry form | `L1_with_the_confirmed_rules_every_rejection_is_one_wheel_whatever_its_category`, `Every_rework_operation_and_cause_belongs_to_its_own_stage_and_is_one_operation`, `New_welding_work_is_one_operation_and_other_rework_keeps_its_number` (earlier profile) | – |
| S07 | Reply | Casting date, casting shift and a readable cavity are mandatory for new rejections at all five stages | Implemented | `RegisterRules.cs`, `RegisterService.cs` | Entry form | `R89_each_stage_requires_trace`, `r123_workflow.js` | – |
| S08 | Reply | Detection date, time and shift are set by the register and never typed; a correction keeps the original detection | Implemented | `RegisterService.cs` | Entry form, history | `R92_detection_is_required_and_immutable_in_both_profiles` | – |
| S09 | Reply | The form clears after Save; Save and repeat keeps the entry on purpose | Implemented | `register.js` | Entry form | `r59_workflow.js`, `r96.cjs`, `r124_offline.js` (`double_presses`) | – |
| S10 | Reply | A maker never verifies or approves their own entry | Implemented | `RegisterService.cs` | To verify, To approve | `Every_call_is_scoped_by_role_station_and_shop_on_the_server` | – |
| S11 | Reply | Verification reads "Correct Entry" / "Wrong Entry"; a wrong entry goes back with a reason | Implemented | `RegisterService.cs` | To verify | `r55_workflow.js`, `r58_workflow.js` | – |
| S12 | Reply | Each stage offers its own defect list | Partial: two casting headings of the plant's updated sheet are not in the GDC list | `db/19`, `db/22`, `RegisterDefects` | Entry form | `R59rev_the_stage_specific_CRAM_options_are_the_confirmed_lists` | Decision 24 |

## HOLD

| ID | Source | Requirement | Status | Code | Screen | Test | Remaining action |
|---|---|---|---|---|---|---|---|
| H01 | Reply | A wheel with an unreadable cavity goes on HOLD instead of being booked | Implemented | `RegisterIssuesController.cs` | HOLD | `R83_an_unreadable_cavity_is_kept_on_HOLD` | – |
| H02 | Reply | The Section Incharge confirms the cavity; the maker then books | Implemented | `RegisterIssuesController.cs` | HOLD register | `R87_shared_hold_requires_a_valid_model_cavity_and_an_explicit_disposition`, `hold.cjs` | – |
| H03 | Reply | Detection is the moment of confirmation, also in a later shift or after midnight | Implemented | `RegisterService.cs` | HOLD, Entry form | `R100_confirmed_hold_uses_confirmation_time_and_counts_even_without_output`, `r118-hold.cjs` | – |
| H04 | Reply | A tag is unique while its HOLD is open and can be used again after it closes | Implemented | `RegisterIssuesController.cs` | HOLD | `R87_shared_hold_requires_a_valid_model_cavity_and_an_explicit_disposition` | – |
| H05 | Reply B6 | Approving the rejection closes the HOLD | Implemented | `HoldClosure.cs` | HOLD register | `R112_approval_closes_the_matching_hold_and_a_later_manual_close_is_answered` | – |
| H06 | Reply | A HOLD is never released without a rejection, and its record is kept | Implemented | `HoldClosure.cs` | HOLD register | `R112_a_returned_booking_leaves_the_hold_open_until_approval` | – |
| H07 | Brief | If automatic closure is interrupted the approval stands and the HOLD can still be closed | Implemented | `HoldClosure.cs` | HOLD register | `R112_a_busy_hold_lock_leaves_the_hold_open_and_the_approval_answered` | – |
| H08 | Brief | One HOLD never becomes two bookings | Implemented | `RegisterIssuesController.cs`, `register.js` | HOLD | `hold-retry.cjs`, `R90_Astra_Hold_and_time` | – |
| H09 | Reply | A review limit for open HOLDs | Provisional | `RegisterRules.cs`, `ManagementReport.cs` | HOLD register | `Hold_review_limit_has_two_boundaries` shows both readings | Decisions 7, 8 and 9 |
| H10 | Brief | The HOLD register stays usable with a long history | Implemented | `RegisterService.cs`, `HoldClosure.cs` | HOLD register | `R124_the_hold_register_reads_many_records_with_the_same_commands_as_few` | – |

## Daily GDC allocation

| ID | Source | Requirement | Status | Code | Screen | Test | Remaining action |
|---|---|---|---|---|---|---|---|
| A01 | Reply A3 | The Section Incharge updates the allocation between 09:00 and 10:00 | Implemented for one shop in review | `RegisterAllocationsController.cs`, `AllocationJournal.cs` | Daily GDC allocations | `R115_section_upload_preview_publish_replay_and_rollback`, `r114-expiry.cjs` | Decision 5 |
| A02 | Reply | An allocation row is identified by date, cell, machine, model and cavity | Implemented | `AllocationJournal.cs` | Daily GDC allocations | `Daily_assignments_do_not_cross_days_or_cells` | – |
| A03 | Brief | A partial list is never published silently | Implemented | `RegisterAllocationsController.cs` | Preview | `R118_supervised_preview_blocks_missing_machine_even_when_all_cells_covered` | Decision 4 |
| A04 | Brief | Yesterday's list is never carried forward on the plant profile | Implemented (refused) | `MakerFlow.cs` | – | `R114_carry_is_refused_outside_synthetic_review` | Decision 1 |
| A05 | Brief | Publishing twice or losing the answer never makes a second version | Implemented | `AllocationJournal.cs` | Daily GDC allocations | `R115_section_upload_preview_publish_replay_and_rollback`, `r115-allocation.cjs` | – |
| A06 | Review | The Section Incharge sees before any change which cells, machines and shifts have no published row for the day, and what each later version added and removed | Implemented | `RegisterAllocationsController.cs`, `register.js` | Daily GDC allocations | `R115_section_upload_preview_publish_replay_and_rollback`, `r115-allocation.cjs` | Decisions 1 to 5 |

## Rework

| ID | Source | Requirement | Status | Code | Screen | Test | Remaining action |
|---|---|---|---|---|---|---|---|
| W01 | Rework details | The operations of each stage, and the causes allowed for each operation | Implemented as configuration | `BookingPoints.cs` | Entry form | `R59_B1_matrix_rework_is_checked_point_to_operation_to_phenomenon_and_can_be_corrected`, `A6_every_allowed_rework_pair_passes_and_one_disallowed_pair_per_group_fails`, `Every_rework_operation_and_cause_belongs_to_its_own_stage_and_is_one_operation` (16 operations, 56 causes, synthetic names) | Decision 24 |
| W02 | Reply | Every operation counts; wheels are not inferred from operations | Implemented | `RegisterSheetViews.cs` | Sheets, report | `Rework_counts_operations_not_wheels` | – |
| W03 | Reply Q12 | The Section Incharge records PASS or FAIL once, also after approval and after month-end | Implemented | `RegisterService.cs` | Rework results | `R60_PASS_and_FAIL_pressed_at_once_by_two_Section_Incharges_store_one_result` | – |
| W04 | Reply | A wheel scrapped later is booked where and when it is scrapped | Implemented | `RegisterService.cs` | Entry form | `R74_A_two_welds_FAIL_then_PASS_and_one_FI_scrap_on_the_next_day` | – |
| W05 | Reply | A leak-test reject is never tested again | Implemented | `RegisterService.cs` | Entry form | `R59rev_a_leak_test_reject_is_never_retested_and_reconciles_with_Air_Leakage`, `M1_no_setting_switches_a_confirmed_safeguard_off` | – |

## Month-end, late entries and corrections

| ID | Source | Requirement | Status | Code | Screen | Test | Remaining action |
|---|---|---|---|---|---|---|---|
| M01 | Reply | Two HOD days after the month; then the month is final | Implemented | `RegisterService.cs` | Review | `R83_month_end_HOD_days_end_on_the_2nd`, `R83_the_HOD_corrects_a_closed_month_until_the_2nd_and_nobody_after` | – |
| M02 | Reply | In a closed month only the HOD corrects, and another HOD signs | Implemented | `RegisterService.cs` | To approve | `R59rev_after_month_end_only_the_HOD_changes_a_closed_month_and_never_signs_it_alone` | Decision 19 |
| M03 | Reply | Nothing is approved into a final month | Implemented | `RegisterService.cs` | – | `R84_M4_reopen_and_not_worked_crossing_the_final_month_boundary_are_refused`, `R61_H6_a_correction_or_rebook_crossing_the_month_end_lock_is_refused_and_a_committed_rebook_is_replayed` | – |
| M04 | Reply D11 | A rejection saved offline before the shift closed is accepted when it arrives later, on its own shift | Implemented | `RegisterService.cs` | Outbox, report "Received after shift close" | `R112_offline_rejection_saved_before_close_is_booked_on_its_shift_after_close` | Decisions 17 and 18 |
| M05 | Reply | A correction keeps the original entry, its author, time and reason | Implemented | `RegisterService.cs` | History | `R56_H3_a_pending_reversal_and_amendment_leave_the_approved_figure_and_are_shown_as_adjustments`, `R125_management_reads_approved_figures_only_and_every_adjustment_reconciles` | – |
| M06 | Brief | No missing history is invented when an old record is corrected | Implemented | `RegisterService.cs` | Correction | `R91_correct_legacy_reject_without_inventing_time_or_shift` | – |

## Figures and reports

| ID | Source | Requirement | Status | Code | Screen | Test | Remaining action |
|---|---|---|---|---|---|---|---|
| R01 | Reply, stage sheet | MR % = (rejected − setting) ÷ (gross − setting). 200, 10 and 4 give 3.06% | Implemented | `ProductionRules.cs`, `ManagementReport.cs` | Report, workbook | `The_mandatory_example_holds_in_every_view`, `Fifteen_hundred_combinations_agree_with_an_independent_calculation` | Decision 26 |
| R02 | Reply | CRAM is shown but never added to the MR rate | Implemented | `ManagementReport.cs` | Report | `Setting_exhaustion_is_traced_without_charging_cram_to_mr` | Decision 13 |
| R03 | Reply C6 | PT and FI are rated on machining production without setting, with no further deduction | Implemented | `StageRates.cs`, `ConfirmedReport.cs`, `RegisterAnalysis.cs` | Report, analysis | `PT_and_FI_use_machining_less_setting_and_never_less_MR`, `Published_PT_and_FI_rates_agree_with_an_independent_calculation` | – |
| R04 | Brief | PO is rated on casting production | Implemented | `ConfirmedReport.cs` | Report | `One_model_never_hides_anothers_missing_production_downstream` | – |
| R05 | Reply | Casting by cell, machine, model and cavity; machining by machine and model | Implemented | `ConfirmedReport.cs` | Report | `R89_denominators_are_stage_and_shift_specific` | – |
| R06 | Reply | A cavity number belongs to its model; shared numbers are never mixed | Implemented | `ConfirmedReport.cs` | Report | `A_shared_cavity_number_is_never_mixed_between_models` | – |
| R07 | Brief | The period behind a cavity rate is stated | Provisional: reporting period, labelled "Period comparison" | `ConfirmedReport.cs` | Report | `R89_denominators_are_stage_and_shift_specific` | Decision 14 |
| R08 | Brief | Missing, zero, idle and conflicting counts are told apart, with the bookings behind each warning | Implemented | `ReportCoverage.cs`, `ConfirmedReport.cs` | Report, output exceptions | `Every_state_of_a_missing_or_zero_count_is_told_apart`, `Every_production_check_names_all_its_bookings`, `M2_a_reject_of_a_cavity_that_was_not_cast_is_in_the_summary_and_names_its_booking` | Decisions 2, 3, 10 and 11 |
| R09 | Reply D10 | The Plant Head comparison starts at the beginning of the production day | Implemented | `ApprovalMovement.cs` | Report, approval movements | `Plant_head_baseline_is_confirmed_at_production_day_start` | – |
| R10 | Reply | Reports by model, customer, machine, cavity and stage | Partial: the machine of a PO, PT or FI reject stays "Mapping pending" | `ConfirmedReport.cs` | Report | `R116_later_output_does_not_change_loss_date_or_infer_machine_links` | Decisions 22 and 23 |
| R11 | Reply | Month figures are sums of quantities, never averages of percentages | Implemented | `ManagementReport.cs` | Report | `Fifteen_hundred_combinations_agree_with_an_independent_calculation` | – |
| R12 | Reply A11 | An uploaded DPR workbook keeps its own rule | Implemented | `RegisterAnalysis.cs` | Analysis | `A_partial_denominator_covers_only_its_own_dates` | Decision 29 |
| R13 | Reply | The DPR keeps its layout until revised headings arrive | Awaiting | `DprWorkbook.cs` | DPR export | `A10_DPR_layout_v2_uses_PT_and_FI_lists_and_v1_keeps_the_machining_headings` | Decision 27 |
| R14 | Review | The management rate and the analysis rate of one stage and model are shown side by side, with the days, the quantity and the bookings that make the difference. Neither rule changes | Implemented | `RateComparison.cs`, `AnalysisCalculator.cs` | Report "Rate comparison" and "Rejects outside the analysis rate", analysis | `M3_the_reviewers_example_is_explained_with_the_booking_that_was_left_out`, `M3_the_comparison_always_equals_what_the_analysis_itself_calculates` | Decisions 10 and 11 |
| R15 | Review | A defect keeps the stage that found it in the management report, the analysis and the DPR | Implemented; the DPR has no Post Operations sheet, so its total stays and a note gives the part found there | `RegisterAnalysis.cs`, `DprMonth.cs` | Report, analysis, DPR notes | `L2_post_operations_keeps_its_name_in_the_management_report_the_analysis_and_the_dpr` | Decision 27 |
| R16 | Review of R125 | A reject on a day without a count is named in the summary with its booking, and its stage, model, customer and machine do not read "Recorded" | Implemented; no rate changed | `ConfirmedReport.cs`, `RateComparison.cs` | Report, workbook | `RegisterR126Tests`, `r110-report.cjs`, `r124_month.py` | Decisions 10 and 11 |

## Tablet, language and running

| ID | Source | Requirement | Status | Code | Screen | Test | Remaining action |
|---|---|---|---|---|---|---|---|
| T01 | Brief | An entry is never lost, never booked twice, and never sent again after a refusal | Implemented | `register.js`, `sw.js` | Outbox | `r124_offline.js`, `r107-resend.cjs` | Decision 17 |
| T02 | Brief | Two tabs and two people on one tablet never see or change each other's entries | Implemented | `register.js` | All | `duplicate-draft.cjs`, `r124_offline.js` (`expiry_and_next_person`, `shift_changed_elsewhere`), `r123_workflow.js` | – |
| T03 | Reply | Every operator sentence is available in Hindi | Partial: complete, awaiting operator confirmation | `i18n.js` | All | `i18n_check.js`, `hindi-grids.cjs`, `r124-roles.cjs` | Decision 25 |
| T04 | Brief | Roles see and do only what belongs to them | Provisional: roles as built | `Security.cs`, `RegisterService.cs` | All | `Every_call_is_scoped_by_role_station_and_shop_on_the_server`, `R125_management_reads_approved_figures_only_and_every_adjustment_reconciles` | Decisions 19 and 21 |
| T05 | Brief | The database is refused as "ready" when a script, permission or the diagnostic version is missing | Implemented | `Controllers.cs`, `db/15`, `db/27` | `/health/ready` | `RegisterR124DbTests` | – |
| T09 | Brief | People who decide at the same time do not lock each other out in a large register | Implemented | `EfRegisterStore.cs`, `db/29` | Review | `R124_no_step_of_a_booking_locks_the_whole_register` | – |
| T07 | Independent review | A shift change that got no answer never locks the tablet: the person confirms the new shift or stays on the present one | Implemented | `register.js`, `RegisterService.cs`, `EfRegisterStore.cs` | Start | `R124_staying_on_the_shift_shuts_out_the_unanswered_change`, `r124_offline.js` (`stay_after_lost_change`) | – |
| T08 | Independent review | A HOLD that was stored is confirmed even if the station or model was closed afterwards | Implemented | `RegisterIssuesController.cs` | HOLD | `R124_a_stored_hold_is_confirmed_whatever_changed_since` | – |
| T06 | Brief | Physical tablet, printer and barcode | Awaiting | – | – | Not possible here | Decision 28 |
| T10 | Review | A site setting cannot switch a confirmed safeguard off: the service does not start | Implemented | `RegisterService.cs` (`WeakenedRule`), `Program.cs` | – | `R125_the_service_does_not_start_with_a_confirmed_safeguard_switched_off` | – |
| T12 | Review of R125 | A decision never makes a maker's save fail, and the narrower lock keeps every rule | Implemented | `EfRegisterStore.cs` (`InChainAsync`), `RegisterService.cs` | To approve, rework result | `R126_M1_a_decision_never_stops_somebody_else_from_saving`, `R126_M1_every_rule_the_wider_lock_protected_still_holds` | – |
| T13 | Review of R125 | A private review page is compared with the plant's lists, entry by entry and in order | Partial: tested on invented lists; not yet run on the plant's current files | `private_package_check.py` | – | `private_package_test.py` | The authorised files |
| T11 | Review | A check that tested nothing is a failure, and the package holds the plant's scripts only | Implemented | `tools/register/verify.py` | – | `verify_test.py` | – |

## Decisions still open

Nothing in the software settles these. Where the register needs a behaviour today, the last column says which one applies.

| No. | Decision for the plant | What the register does today |
|---|---|---|
| 1 | Morning allocation carry-forward and its cut-off | No carry-forward |
| 2 | Is the "previous day" a calendar day or a working day? | Calendar day |
| 3 | Holidays and shifts not worked | A shift is marked not worked by hand |
| 4 | Partial allocation, idle machines | Partial list refused in a supervised rehearsal |
| 5 | Who publishes and who restores an allocation | The shop's own Section Incharge |
| 6 | Offline entries made before a replacement list | Checked against the list in force when the entry was saved |
| 7 | HOLD limit: 24 hours, or the end of the next production day | Both ages shown; nothing expires |
| 8 | Which event stops the HOLD limit | Closure on approval |
| 9 | Overdue HOLDs and wheels in transit | Listed; no automatic action |
| 10 | Missing or zero production, and production the next day | Rejection stays on its day, with a warning |
| 11 | Rejection at month-end without production | Stays in its month, with a warning |
| 12 | A run crossing two shifts | Each shift keeps its own count |
| 13 | CRAM in the warning about rejects above production | CRAM not charged to MR |
| 14 | Period of the cavity base: casting date or reporting period | Reporting period, stated on the report |
| 15 | Comparison day for GDC rework | Booking day |
| 16 | Are the rework tables of a final month frozen? | They stay live for a late PASS or FAIL |
| 17 | Longest age of an entry waiting on a tablet | 30 days |
| 18 | Missing attendance, and entries arriving after the final lock | Refused, and kept on the tablet |
| 19 | Who approves when the HOD is absent | Another HOD |
| 20 | Historical shift calendar | Old A/B/C shifts kept as stored |
| 21 | Who may read, print and export reports | Roles as built |
| 22 | MR sheet crosswalk and combinations without a row | Listed, never substituted |
| 23 | Machine links for PO, PT and FI | "Mapping pending" |
| 24 | Final defect names, groups and order, and whether a name with an addition is the same defect | As supplied, each name on its own |
| 25 | Operators' confirmation of the Hindi | Reviewed text, not yet confirmed |
| 26 | Stage-wise calculation sheet | Worked example only |
| 27 | Revised blank DPR headings | Current headings |
| 28 | Physical tablet, printer and barcode acceptance | Not tested |
| 29 | Rule A11 of the uploaded workbook | Unchanged |
| 30 | Does the maker choose a machine at PO, PT and FI? (review of R125) | With the confirmed rules a machine is required |
