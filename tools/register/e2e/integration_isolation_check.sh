#!/usr/bin/env bash
# Regression selection from the independent R88–R91 review. Disposable SQL Server only.
set -euo pipefail
: "${QR_TEST_SQL:?Set QR_TEST_SQL to an isolated synthetic SQL Server}"
cd "$(dirname "$0")/../../.."
tests=(
  Every_call_is_scoped_by_role_station_and_shop_on_the_server
  R55_ten_bookings_make_one_summary_row_and_one_wrong_booking_is_returned_on_its_own
  B7_H1_a_retired_entry_id_is_never_stored_and_a_stored_one_is_never_retired
  R64_H4_a_production_count_reinstated_below_its_reversal_is_never_booked_twice
  R58_M4_two_copies_of_one_rebook_racing_get_the_same_entry_and_a_changed_note_is_refused_as_different
  R65_H1_a_count_booked_while_the_reinstatement_is_approved_waits_and_is_refused
  B11_close_numbers_stints_and_correction_roles
  R58_M7_an_operator_corrects_an_entry_only_at_a_station_still_assigned_to_them
  R59_Q1_the_earlier_page_warning_is_decided_by_commit_not_by_the_clock
  R59rev_the_headline_counts_Warm_Up_once_setting_zero_and_RCM_inside_total_rework
  B3_H4_a_shift_closes_only_after_every_operator_hands_over_or_a_QM_confirms_it_with_a_reason
  B3_M2_morning_lists_an_expected_shift_that_never_reported_until_it_is_confirmed_as_not_worked
  R55_the_verifier_of_an_entry_cannot_approve_it_and_the_approver_may_return_a_verified_entry
  B4_reconciliation_is_plant_wide_month_bound_and_every_date_is_accounted_for
  Nobody_approves_their_own_entry_or_change_and_the_database_refuses_it_too
  A_retired_machine_is_not_offered_after_its_retirement_but_its_earlier_shifts_still_take_entries
  B3_plant_setup_checks_the_whole_list_and_a_dry_run_writes_nothing
)
filters=()
for method in "${tests[@]}"; do filters+=(--filter-method "*$method"); done
check_selection() {
    local expected=$1 output
    output=$(mktemp)
    if ! dotnet test --project src/Quality.Tests.Integration --no-build "${filters[@]}" | tee "$output" ||
       ! grep -Eq "^[[:space:]]*succeeded: $expected[[:space:]]*$" "$output"; then
        rm -f "$output"
        return 1
    fi
    rm -f "$output"
}
check_selection 17
filters+=(--filter-method '*R89_post_operations_production_is_not_casting_output')
check_selection 18
