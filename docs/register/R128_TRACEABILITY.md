# R128 requirements traceability

Rules only. Every model, machine, person and figure in the repository is synthetic. The plant's workbooks, replies and master values stay outside Git; a private copy of this matrix carries the master-data comparison.

**Status**

- **Implemented**: built, and tested on synthetic data.
- **Partial**: built, with the stated gap.
- **Provisional**: works on a documented assumption until the plant answers.
- **Awaiting**: nothing is built, or the feature is switched off, because a decision is needed.

"Implemented" never means accepted by the plant. Sources: *Reply* is a plant answer recorded in `docs/register/DECISIONS_R59.md` or a later review; *Brief* is the R124, R127 or R128 request, *Review* is the independent review of R124, R125 or R127, and *Check* is our own check of R127. "Stage sheet" is the plant's stage-wise calculation.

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
| R01 | Reply, stage sheet | MR % = (rejected − setting) ÷ (gross − setting). 200, 10 and 4 give 3.06% | Implemented | `PlantRates.cs`, `ProductionRules.cs`, `ManagementReport.cs` | Report, workbook | `The_mandatory_example_holds_in_every_view`, `The_five_confirmed_formulas_give_the_figures_worked_out_by_hand` | – |
| R02 | Reply, stage sheet | CRAM is never added to the MR rate. CRAM found at machining has a rate of its own, on production without setting | Implemented | `PlantRates.cs`, `ConfirmedReport.cs` | Report | `Machine_shop_cram_is_rated_by_model_machine_and_cavity_apart_from_mr` | Decision 13 |
| R03 | Reply C6 | PT and FI are rated on machining production without setting, with no further deduction | Implemented | `StageRates.cs`, `ConfirmedReport.cs`, `RegisterAnalysis.cs` | Report, analysis | `PT_and_FI_use_machining_less_setting_and_never_less_MR`, `Published_PT_and_FI_rates_agree_with_an_independent_calculation` | – |
| R04 | Brief | PO is rated on casting production | Implemented | `ConfirmedReport.cs` | Report | `One_model_never_hides_anothers_missing_production_downstream` | – |
| R05 | Reply | Casting by cell, machine, model and cavity; machining by machine and model | Implemented | `ConfirmedReport.cs` | Report | `R89_denominators_are_stage_and_shift_specific` | – |
| R06 | Reply | A cavity number belongs to its model; shared numbers are never mixed | Implemented | `ConfirmedReport.cs` | Report | `A_shared_cavity_number_is_never_mixed_between_models` | – |
| R07 | Brief | The period behind a cavity rate is stated | Provisional: reporting period, labelled "Period comparison" | `ConfirmedReport.cs`, `DieWise.cs` | Report | `R89_denominators_are_stage_and_shift_specific` | Decision 14 |
| R08 | Brief | Missing, zero, idle and conflicting counts are told apart, with the bookings behind each warning. The summary never says "Clear" over a gap | Implemented | `ReportCoverage.cs`, `ConfirmedReport.cs`, `PlantSummary.cs` | Report, output exceptions | `Every_state_of_a_missing_or_zero_count_is_told_apart`, `A_reject_alone_without_production_is_kept_and_named`, `Every_gap_inside_a_month_with_production_is_listed`, `Production_states_are_told_apart` | Decisions 10 and 11 |
| R09 | Reply D10 | The Plant Head comparison starts at the beginning of the production day and shows reported, adjustment and revised figures on one definition | Implemented | `ApprovalMovement.cs`, `PlantSummary.cs` | Report, approval movements | `Plant_head_baseline_is_confirmed_at_production_day_start`, `The_plant_head_sees_reported_adjusted_and_revised_figures_on_one_definition` | – |
| R10 | Reply | Reports by model, customer, machine, cavity and stage | Partial: the machine of a PO, PT or FI reject stays "Mapping pending" | `ConfirmedReport.cs` | Report | `R116_later_output_does_not_change_loss_date_or_infer_machine_links` | Decisions 22 and 23 |
| R11 | Reply | Month figures are sums of quantities, never averages of percentages | Implemented | `ManagementReport.cs` | Report | `Fifteen_hundred_combinations_agree_with_an_independent_calculation` | – |
| R12 | Reply A11 | An uploaded DPR workbook keeps its own rule | Implemented | `RegisterAnalysis.cs` | Analysis | `A_partial_denominator_covers_only_its_own_dates` | Decision 29 |
| R13 | Plant sample | The DPR keeps its earlier layout, and the stage-wise layout can be asked for | Implemented and compared with the plant's sample. The earlier layout stays the default | `DprProfile.cs`, `DprWorkbook.cs`, `DprMonth.cs` | DPR export | `RegisterR127DprTests`, `A10_DPR_layout_v2_uses_PT_and_FI_lists_and_v1_keeps_the_machining_headings` | Decisions 27 and 35 |
| R14 | Review | The management rate and the analysis rate of one stage and model are shown side by side, with the days, the quantity and the bookings that make the difference. Neither rule changes | Implemented | `RateComparison.cs`, `AnalysisCalculator.cs` | Report "Rate comparison" and "Rejects outside the analysis rate", analysis | `M3_the_reviewers_example_is_explained_with_the_booking_that_was_left_out`, `M3_the_comparison_always_equals_what_the_analysis_itself_calculates` | Decisions 10 and 11 |
| R15 | Review | A defect keeps the stage that found it in the management report, the analysis and the DPR | Implemented; the earlier DPR layout has no Post Operations sheet, so its total stays and a note gives the part found there. The stage-wise layout has the sheet | `RegisterAnalysis.cs`, `DprMonth.cs` | Report, analysis, DPR notes | `L2_post_operations_keeps_its_name_in_the_management_report_the_analysis_and_the_dpr` | Decision 27 |
| R16 | Review of R125 | A reject on a day without a count is named in the summary with its booking, and its stage, model, customer and machine do not read "Recorded" | Implemented; no rate changed | `ConfirmedReport.cs`, `RateComparison.cs` | Report, workbook | `RegisterR126Tests`, `r110-report.cjs`, `r124_month.py` | Decisions 10 and 11 |
| R17 | Stage sheet | GDC rejection, consolidated CR, actual MR, overall CRAM and plant rejection follow the five confirmed formulas, in one place for every output | Implemented | `PlantRates.cs` | All reports | `The_five_confirmed_formulas_give_the_figures_worked_out_by_hand`, `The_morning_figures_and_the_management_report_are_the_same_calculation`, `The_dpr_total_and_the_management_report_have_the_same_machining_production`, `The_dashboard_states_the_plant_figure_of_the_management_report`, `A_thousand_random_selections_agree_with_an_independent_calculation`, `r127_reconcile.py` | – |
| R18 | Brief | Four percentages that differ have four titles | Implemented | `PlantSummary.cs` | Report "Which percentage is which" | `Four_percentages_that_differ_have_four_names` | – |
| R19 | Stage sheet | Setting is never part of CR for figures on the stage-wise calculation. An earlier workbook keeps its own basis and says so | Implemented | `AnalysisCalculator.cs`, `AnalysisContract.cs`, `analysis.js` | Analysis | `Setting_is_a_part_of_cr_only_on_the_earlier_workbook_basis`, `An_unknown_calculation_basis_is_refused` | Decision 29 |
| R20 | Brief | A management summary by day, shift, model and customer, GDC cell and machine, defect and approval status, with exceptions and adjustments | Implemented; the machine of a PO, PT or FI reject stays pending | `PlantSummary.cs` | Report "Stage-wise calculation" | `The_summary_counts_its_exceptions_and_the_approvals_since_the_baseline`, `r127_reconcile.py` | Decisions 22 and 23 |
| R21 | Brief | The management report of one day, beside the month | Implemented | `ManagementReport.cs`, `RegisterSheets.cs` | Report, field "Day" | `R127_the_daily_management_report_reads_one_day_of_the_month`, `The_daily_report_holds_one_day_and_its_month_to_date_equals_the_month` | – |
| R22 | Plant sample | A cavity report: model, cavity, casting production, casting defects with warm-up, defects after machining, total and rate, with the bookings behind it | Implemented; the placing of PO, PT and FI is a proposal | `DieWise.cs` | Report "Die-wise rejection", sheet "Die-wise layout" | `The_cavity_report_keeps_every_combination_and_says_what_is_missing`, `The_plant_layout_has_the_agreed_columns_true_fractions_and_live_formulas`, `More_defect_names_than_columns_lose_no_quantity` | Decisions 14, 31 and 32 |
| R23 | Brief | A DPR workbook is recognised by its headings and first day row. An uncertain one is refused with the sheet and cell, and an old column never gets its new meaning | Implemented | `DprProfile.cs` | DPR upload | `Uncertain_layouts_are_refused_with_sheet_and_cell`, `Plant_headings_are_recognised_without_the_registers_marker`, `New_layout_reads_back_as_the_same_month`, `Plants_own_sheet_is_read_with_its_titles_short_headings_history_and_rankings`, `Faults_in_the_plants_own_sheet_are_named`, `Mixed_moved_and_repeated_headings_of_the_plants_sheet_are_refused` | Decision 35 |
| R24 | Brief | Printed reports keep figures whole and headings with their tables. A short print for the Plant Head leaves out booking lists and says so | Implemented | `register.css`, `register.js` | Report, "Print summary" | `r127_reconcile.py`, `r127-long.cjs`, `r124_month.py` | – |
| R25 | Review of R127 | A DPR percentage, heading or formula that is not what it seems is refused or named with its cell, and nothing is rescaled | Implemented | `DprChecks.cs`, `DprHeadings.cs`, `XlsxCalc.cs`, `XlsxNumberFormat.cs` | DPR upload, reconciliation | `RegisterR128DprFaultTests`, `RegisterR128Cells`, `r128_dpr_roundtrip.py` | Decision 27 |
| R26 | Brief | A reconciliation says how far it was checked: calculation, saved values, incomplete, needs a look, or errors | Implemented | `DprChecks.cs` (`DprOutcome`) | Reconciliation | `RegisterR128DprOutcomeTests`, `r128_recon.js` | – |
| R27 | Brief | The management report opens with its figures and fetches long lists when they are needed. Workbook and complete print keep every row | Implemented | `ManagementReport.cs`, `register.js` | Report | `r128-reports.cjs` | – |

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
| T14 | Found in R127 | One entry sent twice at the same moment is answered as stored both times | Implemented | `RegisterService.cs` | Outbox | `R127_W10_wheels_holds_and_decisions_beside_people_saving` | – |
| T15 | Brief | Eighteen cases of people working at the same moment, with snapshot reading on and off | Implemented | `RegisterR127ConcurrencyTests.cs` | – | `R127_W10_*` | – |
| T16 | Review of R127 | One submission number is one complete action: sender, shift, place, kind, change or cancellation, the entry it changes, reason and every field. Anything else with that number is refused | Implemented | `RegisterService.cs` (`SameAction`, `ReplayAsync`) | Outbox | `RegisterR128IdentityTests` | – |
| T17 | Review of R127 | The tablet keeps an action refused in this way, never calls it saved and never sends a replacement by itself | Implemented | `register.js` | Outbox, History | `r128_tablet.js` | – |
| T18 | Check | An older change never undoes a later cancellation, and two copies are never both cancelled as copies of each other | Implemented | `RegisterService.cs` | To approve | `RegisterR128IdentityTests` | – |
| T19 | Check | Nothing is booked or closed in a shift that has not started | Implemented, by the server's clock and without tolerance | `RegisterService.cs` (`NotBegunAsync`) | Entry form | `R128_D5_nothing_is_booked_or_closed_in_a_shift_that_has_not_started` | – |
| T20 | Check | A Section Incharge sees the figures of their own shops, named as a part, without the plant verdict | Implemented | `RegisterService.cs`, `RegisterSheets.cs` | Morning, Period, sheets | `R128_D6_the_rejection_sheets_show_a_section_incharge_their_own_shops`, `r128-reports.cjs` | Decision 21 |
| T21 | Found in R128 | People who decide selections at the same moment each get an answer from the rules, never "try again" from the database | Implemented | `RegisterService.cs` (`GroupDecideOnceAsync`), `EfRegisterStore.cs` (`HoldEntriesAsync`) | To verify, To approve | `RegisterR128SelectionTests` | – |

## The five workflows, screen by screen

Compared with the plant's updated flow presentation and its written answers. The presentation shows one form after the other; the tablet has the same fields on one screen, with the casting date and shift asked before Save.

| Step | Intended | On the screen | Same |
|---|---|---|---|
| 1. Start | Station and shift. No machine tick-list | Station, S1 or S2, Start | Yes |
| 2. Choose the entry | Rejection, rework, production or HOLD of that station | One button for each entry of the station | Yes |
| 3. GDC rejection | Cell, machine, model, cavity, defect. Casting date and shift | The same; the daily list limits machine, model and cavity | Yes |
| 4. Post Operations rejection | Casting date and shift, defect, model, cavity. No machine in the presentation | The same, and a machine | Decision 30 |
| 5. Machine Shop rejection | Machine, model, cavity, MR or CRAM defect, casting date and shift | The same | Yes |
| 6. PT and FI rejection | Casting date and shift, defect, model, cavity. No machine in the presentation | The same, and a machine | Decision 30 |
| 7. Rework, every station | One operation, then a cause allowed for it | The same | Yes |
| 8. Setting | One wheel for each entry | The same | Yes |
| 9. Production | GDC by cell, machine, model and cavity; machining by machine and model, gross | The same. Post Operations, PT and FI ask for no count | Yes |
| 10. Save | Detection date, time and shift are set. The form clears | The same, with Save and repeat for the next wheel | Yes |
| 11. No network | The entry is kept with its original time and sent later | "Waiting to send", then the confirmation | Yes |
| 12. Verify and approve | Section Incharge, then HOD. Several correct entries at once | Correct Entry or Wrong Entry; approval of a selection | Yes |
| 13. HOLD | Tag, cavity confirmed by the Section Incharge, booking, two levels, automatic closure, tag free again | The same. The time of the confirmation is the detection time, and there is no release without a rejection | Yes |

All stations were opened at 360, 390, 768, 800, 1024 and 1280 pixels in English and Hindi: `r124-widths.cjs`, `r124-roles.cjs`, `buttons.cjs`.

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
| 7 | HOLD limit: 24 hours, or the end of the next production day | Both ages shown. Booking needs both: within 24 hours, and not later than the next production day. After that the HOLD stays in the list, neither booked nor released (corrected in R129: this said "nothing expires") |
| 8 | Which event stops the HOLD limit | Closure on approval |
| 9 | Overdue HOLDs and wheels in transit | Listed; no automatic action |
| 10 | Missing or zero production, and production the next day | Rejection stays on its day, with a warning. No day is filled from another |
| 11 | Rejection at month-end without production | Stays in its month, with a warning |
| 12 | A run crossing two shifts | Each shift keeps its own count |
| 13 | CRAM in the warning about rejects above production | CRAM not charged to MR |
| 14 | Period of the cavity base: casting date or reporting period | Reporting period, stated on the report and on the cavity sheet |
| 15 | Comparison day for GDC rework | Booking day |
| 16 | Are the rework tables of a final month frozen? | They stay live for a late PASS or FAIL |
| 17 | Longest age of an entry waiting on a tablet | 30 days |
| 18 | Missing attendance, and entries arriving after the final lock | Refused, and kept on the tablet |
| 19 | Who approves when the HOD is absent | Another HOD |
| 20 | Historical shift calendar | Old A/B/C shifts kept as stored |
| 21 | Who may read, print and export reports | Roles as built |
| 22 | MR sheet crosswalk and combinations without a row | Listed, never substituted |
| 23 | Machine links for PO, PT and FI | "Mapping pending" |
| 24 | Final defect names, groups and order, whether a name with an addition is the same defect, and the two crack columns of the new casting sheets | As supplied, each name on its own. The two crack columns are in the export and cannot be booked yet |
| 25 | Operators' confirmation of the Hindi | Reviewed text, not yet confirmed |
| 26 | Stage-wise calculation sheet | **Answered**: received and built as five formulas, see [R128_CALCULATIONS.md](R128_CALCULATIONS.md) |
| 27 | Revised blank DPR headings | The earlier layout is the default. The stage-wise layout can be exported; its blank form is not yet approved |
| 28 | Physical tablet, printer and barcode acceptance | Not tested |
| 29 | Rule A11 of the uploaded workbook | Unchanged: an earlier workbook keeps its own rule and is labelled so |
| 30 | Does the maker choose a machine at PO, PT and FI? (review of R125) The plant's updated flow shows no machine there | With the confirmed rules a machine is required |
| 31 | Do Post Operations rejects belong in the casting block of the cavity sheet, and machining CRAM, PT and FI in the block after machining? | Shown so, labelled as awaiting confirmation |
| 32 | Does machining MR stay outside the cavity sheet's overall total? | Outside. A small table links it to the plant rejection |
| 33 | Customer returns, trials, targets and dispatch in the reports | Not recorded. The columns stay blank |
| 34 | Model and cavity pairs of the master that are not in today's sheets: may they be booked, and where are they reported? | Only active pairs of the register's own list can be booked |
| 35 | When do the DPR and the published morning dashboard change to the stage-wise layout? That dashboard knows the earlier one only and would misread the new column S | The dashboard is untouched and must get the earlier layout |

R128 answers none of them and adds none. Decision 26 stays the only one answered: 34 of 35 are open.

One question came up in our own check and has no number until the plant takes it up: may the HOD verify an entry? The register allows it today. That HOD can then not approve the same entry, so a second HOD is needed.
