# Review findings: closure evidence

Source of the findings: the Q1-Q9 list in the implementation brief. **The review PDF itself (`RJWL-Andon-Review-With-Deep-Dive-2026-11-17.pdf`) was not available in this session**, so the wording below follows the brief, not the PDF. Check it against the PDF before signing off.

"Mutation-checked" means the fix was removed again temporarily and the named test then **failed**, so the test really detects the original defect (see [TEST_EVIDENCE.md §4](TEST_EVIDENCE.md#4-mutation-check-do-the-tests-catch-the-original-defects)). All integration tests ran on SQL Server 2022 with READ_COMMITTED_SNAPSHOT both ON and OFF.

| ID | Defect (as found in the supplied code) | Fix | Evidence | Status |
|---|---|---|---|---|
| **Q1** | Mobile.Core, all pages, platform code, resources and all test projects missing | Recovered from the supplied DLLs ([RECOVERY.md](RECOVERY.md)); new unit and integration test projects | Clean checkout builds all 7 projects, including the Android APK, with no binary from the package; 14 pages' compiled bindings verified at build | **Closed** (icon artwork is a placeholder) |
| **Q2** | Password reset changed only the hash; old tokens stayed valid. Deactivate→reactivate or role change→back revived old tokens. | `Users.TokenVersion` (db/08), `tv` claim, checked on every request (`TokenRevocation`); bumped on reset, deactivation and role change | `SecurityTests.Q2_password_reset_revokes_existing_tokens`, `Q2_deactivate_then_reactivate…`, `Q2_role_change_and_back…` (HTTP, SQL Server); mutation-checked (all three fail without the check) | **Closed** |
| **Q3** | "Last administrator" counted before the transaction, no lock, no DB guard | Count inside the transaction under `UPDLOCK, HOLDLOCK` on all active admin rows; trigger `TR_Users_KeepActiveAdministrator` with `READCOMMITTEDLOCK` as backstop | `LastAdministratorTests.Q3_two_admins_deactivating_each_other_at_once…` (5 rounds, truly concurrent); `Q3_database_trigger_refuses…` (direct SQL); upgrade script test step 6; mutation-checked | **Closed** |
| **Q4** | One server-wide login limit (10/min), so one client could lock everyone out | `LoginThrottle`: failed-attempt counters per client+login (5/5 min), per login (10/15 min), per client (30/15 min); raw cap 300 requests/min per client | `SecurityTests.Q4_one_clients_failures_lock_only_that_login…` (HTTP); 4 unit tests on the limits and expiry | **Closed.** Counters are in memory, per API instance; reverse proxies need `ReverseProxy:KnownProxies` |
| **Q5** | Username and employee code unique only separately; cross check was a query before saving; login took the first match | `qa.LoginIdentifiers` (one PK over UPPER(trimmed) usernames and employee codes), written in the user's transaction; login resolves through it; 08 backfills and stops on existing collisions | `ConcurrencyTests.Q5_concurrent_cross_column_collision…` (10 concurrent rounds); `SecurityTests.Q5_username_may_not_equal…`; upgrade test (collision → 50080, nothing written) | **Closed** |
| **Q6** | Validation allowed 50-character employee codes into a 30-character column; overflow reported as "database unavailable" | `LoginRules`: employee code 2-30 in the API and bootstrap admin; DB CHECK `CK_Users_EmployeeCode_Length`; truncation errors map to 400 `value_too_long`, not 503 | `SecurityTests.Q6_employee_code_limits…` (30 OK, 31 → 400 `employee_code_invalid`); unit tests | **Closed.** `UserSqlGen` was not rebuilt (no third path to fix) |
| **Q7** | Idempotent replay ignored remarks | Replay compares cleaned-up remarks, using the same function that cleans them before saving | `EntryTests.Q7_retry_with_changed_remarks…` (changed → 409, removed → 409, whitespace-only difference → replay); mutation-checked | **Closed** |
| **Q8** | Next phenomenon code computed from the current highest without a lock; a concurrent add got a generic "duplicate" | Stage row locked (`UPDLOCK, HOLDLOCK`) for name check + code allocation + insert; up to 3 retries on a code clash; a name clash → 409 `duplicate_name` | `ConcurrencyTests.Q8_concurrent_phenomenon_creates_get_distinct_codes` (12 at once, all succeed, 12 distinct codes); `Q8_two_concurrent_creates_of_the_same_name…`; mutation-checked | **Closed** |
| **Q9** | Delete checked "never used" then deleted, while an entry was being validated and saved in another database with no shared lock (same gap for deactivation) | Entry save reads machine and phenomenon with `HOLDLOCK` inside a master transaction held until the entry insert commits; delete takes an exclusive row lock **before** its usage check; deactivation's UPDATE waits the same way | `ConcurrencyTests.Q9_delete_waits_for_an_in_flight_entry_save…` (deterministic interleaving: the delete is shown to wait, then refuses with `machine_in_use`); `Q9_random_races…` (15 real HTTP races, no orphan entries, exactly one side wins each time); mutation-checked | **Closed** |

## Other problems from the analysis

| Problem | Fix | Evidence |
|---|---|---|
| No stale-screen protection (only phenomena had a version; the app never sent it; shop-only user edits did not change the user row) | `RowVer` on Users and Machines (db/08), `Version` in admin DTOs and requests, 409 `concurrent_edit`; user edits always touch `ModifiedAt`; the app sends the version | `EntryTests.Saving_from_a_stale_screen_is_refused` (machines, users incl. shop-only change, phenomena); unit test of the app request |
| History capped at 200, no paging; inclusive end date; time zones not normalised; app fetched only 50 | Paged endpoint with stable cursor, exclusive `toUtc`, UTC normalisation of `Z`/offset input; app "Load more" | `EntryTests.Paging_returns_every_entry_once…` (equal timestamps in two shops sharing a table), `Date_filters_accept_utc_and_offset_times`; app unit test |
| Multi-shop history looked complete when a store failed | Paged endpoint lists `unavailableShops`; the app shows an "incomplete" notice | `EntryTests.Paged_history_discloses_an_unreachable_store…`; app unit test |
| First-admin creation queried SQL at start-up, so the API crashed when SQL was down | Background service with retries | Integration fixture (host starts before the admin exists) |
| `/api/health` never checked the databases | `/api/health/ready` probes the master and all four stores | `SecurityTests.Readiness_*` (200 when healthy; 503 with only the broken store marked) |
| Malformed token → 500 | Claims parsed with `TryParse`; failure → 401 | `SecurityTests.Malformed_or_foreign_tokens_get_401_not_500` |
| Constraint/truncation errors shown as 503 "database unavailable" | SQL error classification (409/400/503 by error number) | unit test `Error_mapping…`; HTTP tests receive 409s, not 503s |
| Inactive machine reported like a wrong-shop machine | 409 `machine_inactive`; the app alerts and returns to a refreshed machine list | `EntryTests.Inactive_machine_gets_its_own_code…`; app unit test |
| No index on `MachineId` (full scan for "machine used?") | `IX_QRE_Machine` (db/09) | db/09 runs in every test database |
| Session expiry during save lost the form | Draft kept with its SubmissionId and reopened after the same user signs in | app unit tests `Session_expiry_during_save…`, `A_different_user…` |
| Quantity migration sets old entries to 1 | Unchanged, documented as an **assumption to confirm** | [DATABASE_RUNBOOK.md §2](DATABASE_RUNBOOK.md), [BUSINESS_DECISIONS.md](BUSINESS_DECISIONS.md) |
| Upgrade text said "re-run 03 and 05" (05 = fake machines) | Corrected in 06 and the runbook; controlled machine load `10_load_production_machines.sql` | script tested: invalid lists refused, valid list applied with audit, re-run no-op |
| Seed re-run failed once administrators had added phenomena | Seed check verifies seeded codes, not row counts | `ReferenceDataTests.Rerunning_the_seed…` |

## Defects found during this work (not in the review)

| Defect | Fix |
|---|---|
| EF Core refuses to save to a table with a trigger unless told about it (`OUTPUT` without `INTO`). Found by the integration tests as soon as the Q3 trigger existed. | `Users` mapping declares `HasTrigger(...)`. The runbook warns that the **old** API cannot save users on a database with the trigger. |
| The supplied seed check `CAST(RIGHT(code,3) AS int)` failed on non-numeric codes when SQL Server evaluated it before the `LIKE` filter | `TRY_CAST` in the generated check |


## Round 2: independent review

The round-2 diff (`484f52d..459f3d0`) was reviewed read-only by a separate Claude Fable reviewer that was given only the code and the feature description. It reported **no critical defects and no authorization hole**. Every finding was checked against the code; all held.

| # | Severity | Finding | Fix | Regression test |
|---|---|---|---|---|
| 1 | High | An approval could be committed in the entry database but not the master (failure between the two). A later **reject or withdraw** would then win, leaving the entry reversed while the request said Rejected or Withdrawn. A re-approval could also be blocked if the proposed machine had been deactivated in the meantime. | Decide and withdraw first check whether this request already reversed the entry. If so they complete it as **Approved** (no re-validation) and return 409 `correction_already_applied` to a reject or withdraw. | `Half_applied_approval_is_completed_as_approved_not_rejected_or_withdrawn` |
| 2 | Medium | The app's summary and corrections screens had no guard against overlapping loads, so a slow earlier response could show another day's totals. | A sequence number on each load; only the latest result is applied. | `Summary_ignores_a_slow_response_from_an_earlier_tap` (fails without the fix) |
| 3 | Medium | Renamed or retired shift codes vanished from the dashboard trend and could not be queried. | Known codes include inactive shifts; the dashboard adds a "(retired)" series for codes found in the data. | unit `Custom_two_shift_pattern_and_validation` |
| 4 | Medium | Entries saved by the old API during an upgrade have no production day and are not counted. | Runbook section 2 step 10: re-run db/12 after the switch (it fills only empty rows). | documented |
| 5 | Medium | The db/12 backfill hard-codes the IST offset and shift times. | The script prints its parameters and row count, and in QualityMasterDB refuses (50013) if they differ from `qa.ShiftDefinitions`. | run with `sqlcmd`: mismatch refused, match applied |
| 6 | Low-medium | The replacement entry's SubmissionId was derived from the sequential request id, so an inspector could pre-claim it with an ordinary entry. Approval would then adopt the wrong row. | Random id stored on the request at request time and never sent to clients; the entry store refuses any existing row that is not this correction's replacement. | `A_pre_claimed_replacement_id_is_refused_and_nothing_is_reversed` |
| 7 | Low | The dashboard loaded up to 200 requests (with entry look-ups) just to show a count. | `GET /api/corrections/count`. | `Count_endpoint_matches_the_list_in_scope` |
| 8 | Low | A read after a committed decision could turn a success into a 500. | The read is wrapped. Reject still reads the entry database on purpose, to detect #1; if that database is down it answers 503. | — |
| 9 | Low | Summary "today" went stale after 06:00; the default shift was matched by display name; a failed calendar call led to a query for year 1. | The calendar is re-read on every appearance, the shift is matched by code, and there is no query before the calendar has loaded. | covered by summary tests |
| 10 | Low | The default shift calendar was used silently when `qa.ShiftDefinitions` could not be read. | `/api/health/ready` reports `shifts: unavailable` in that case. | readiness test |
| 11 | Low | Minor items. | Accepted and documented: the correction list's entry badge reflects that row; a replacement's `ServerCreatedAt` is the approval time while its production day is the original's. | — |

**Also found in round 2 by my own checks:**
* `sqlcmd` + `QUOTED_IDENTIFIER OFF` broke db/11's filtered indexes. Fixed; covered by a static unit test.
* The Q9 race test's orphan check was too broad once other tests inserted synthetic rows. Scoped to its own machines; the product was not affected.


## Full application review (Sonnet 5.5)

A separate Claude Sonnet 5.5 reviewer read the **whole application** at `453f148`: server, database scripts, app, dashboard and tests. It worked read-only and was given only the code and the system description. It found no role or shop-scope bypass and no dashboard XSS. Every finding was checked against the code.

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| 1 | **High** | Anyone could lock out any account (even the only administrator): the per-login failure bucket refused everybody, at a cost of ~10 requests per 15 min. The Q4 closure's "an abusive client can only lock itself out" was therefore wrong. | The per-login bucket now applies only to clients that have not signed in successfully as that login in the last 30 days. Per-client and per-client+login limits still apply to everyone. | unit `Attackers_cannot_lock_the_real_user_out_of_a_known_device` |
| 2 | Medium | A parallel burst passed the throttle check before any failure was recorded. | Check and reserve are one atomic step; success and "never reached the password" give the reservation back. | unit `Parallel_burst_cannot_exceed_the_per_client_and_login_limit` (200 parallel → exactly 5 allowed) |
| 3 | Medium | Behind a proxy without `ReverseProxy:KnownProxies`, every device shared one throttle bucket, silently. | A warning is logged when forwarded requests arrive and no proxies are configured; documented. | — |
| 4 | Medium | If db/03 was missing, the first-admin start-up threw outside the retry filter and stopped the API. | Every failure except shutdown is logged and retried. | — |
| 5 | Medium | Entries without a production day were silently left out of reports. | `/api/health/ready` lists them as a warning naming db/12. | integration `Readiness_warns_about_entries_without_a_production_day` |
| 6 | Low-medium | No self-service password change. | **Not changed:** outside the documented scope (administrators reset passwords). Logged as decision #19. | — |
| 7 | Low | Completing a half-applied approval recorded the current caller (even the requesting inspector) as the approver. | `DecidedBy` stays empty; audit action `CORRECTION_APPROVAL_COMPLETED`. | existing half-applied test |
| 8 | Low | Unknown or inactive users answered faster than wrong passwords (account enumeration by timing). | The short paths verify a real dummy hash of the same cost. | — |
| 9 | Low | An unknown plant time zone failed on the first request instead of at start-up. | Checked at start-up with a clear message. | — |
| 10 | Low | The app kept sending its token after the server address was changed to another host. | Changing to a different host ends the session. | — |
| 11 | Low | The QR scan screen could stay frozen after an exception. | Scanning resumes in a `finally` unless the page was left. | — |
| 12 | Low | The summary's shift list was built once and could map to the wrong shift after an edit. | Rebuilt when the shift list changes. | — |
| 13 | Low | The dashboard's correction count ignored the shop filter; lists are capped at 200. | Count takes `shopId`; the 200 cap is documented. | — |
| 14 | Low | A stale test name, a stale spec sentence, and a script check that ignored order. | Renamed, corrected; the check now requires `SET QUOTED_IDENTIFIER ON` **before** the first filtered index. | unit |
| 15 | Low | db/08 could stop half-way on a legacy 1-character employee code; db/10 re-activated machines an admin had deactivated. | db/08 lists them and stops with 50081 first; db/10 keeps existing active flags unless `@UpdateActiveFlagOfExisting = 1`. | both run with `sqlcmd` |
| — | unverified | Rare deadlock between entry saves and admin edits; 50+ character login suffixes creating new throttle buckets. | The deadlock would map to 409 `concurrent_change` (retryable). Throttle keys are now cut to 50 characters. | unit `Long_login_names_share_one_bucket` |

## Round 3: independent review (Claude Fable)

A separate reviewer read the round-3 code (drill-down, comparison, Pareto, production counts and rate, dashboard) without seeing my conclusions. It found **no high-severity defect**. Scope, the exclusion of reversed entries, role checks and the dashboard's XSS/CSP safety were confirmed sound. Every finding was checked against the code.

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| 1 | Medium | Clicking a bar in the trend chart did nothing: the click area sat underneath the bars. | The day's click area is drawn on top of the bars. | browser check: clicking the tallest bar filters to that day |
| 2 | Medium | When a shop's database failed in only one of the two periods, the comparison and totals covered different shops. | A shop unreadable in either period is left out of both periods and every total. | integration `A_shop_unreadable_in_one_period_is_left_out_of_both_periods` (fails without the fix) |
| 3 | Medium | An error from an older, slower request could appear above newer, correct data. | Errors of superseded loads are ignored. | — |
| 4 | Medium | Accessibility: focusable rectangles inside an image, table rows turned into buttons, no visible focus, focus lost after drill-down, nothing announced. | Real buttons in the first table cell and on Pareto names; table semantics kept; chart is mouse-only and the "Show as table" day buttons are the keyboard path; visible focus outline; focus moves to the filter chips; result announced in a live region. | browser check (keyboard drill via Enter) |
| 5 | Medium | Upload error row numbers did not match the file's line numbers. | Each row keeps its file line; client and server errors both say "Line N". | browser check: blank line skipped, lines 2 and 4 reported |
| 6 | Medium | An integration test used a fixed date that would be refused after Feb 2027. | The date is relative to today. | — |
| 7 | Low | No change showed as "▲ 0%". | Under 0.5% reads "about the same" / "＝ 0%". | — |
| 8 | Low | `fromDate=0001-01-01&compare=true` gave a 500; produced totals could overflow `int`. | Report dates start at 2000-01-01 (400); produced sums are `long`. | integration `Report_and_upload_limits_are_enforced` |
| 9 | Low | CSV parsing: quoted fields, impossible dates, huge numbers, double click on Save. | Quoted-field parser; real-date and 0–1,000,000 checks per line; buttons disabled while sending. | browser check |
| 10 | Low | The upload's lock covered the whole table for the date range. | Locks only the uploaded machines' key ranges, through the unique index. | integration upload test |
| 11 | Low | A shared link could show a wrong machine label; impossible dates in a link; pasted links ignored in an open tab; removing "Day" always reset to 7 days. | Labels replaced from the report; dates validated; link changes applied; the previous range is restored. | browser check |
| 12 | Low | Docs still said "no rejection percentage" and "read-only"; wrong approval date; limits not listed; glued sentence in the user guide. | Corrected. | — |
| 13 | Low | Missing tests (JavaScript, limits, scope of `entries`, partial availability). | Added the server tests named above (limits, 403 on another shop's entries, partial availability). **Not added:** automated JavaScript tests and concurrent-upload tests; the dashboard was checked in a real browser instead. | — |

Also fixed while checking: the chart's y-axis now uses whole-number steps (ticks read 0, 10, 20, 30, 40 rather than 13 and 38).

## Second full application review (Sonnet 5.5)

After round 3, three independent reviewers (Claude Sonnet 5.5) read the whole application without seeing my conclusions: server code, database scripts, and the Android app with the dashboard and documents. **None found a high-severity defect in the code.** The one high finding was in the database runbook. Every finding was checked against the code; the fixes are below.

### Database (scripts and runbook)

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| D1 | **High** | The runbook gave the API only `SELECT, INSERT` in GDC_AndonDB and MachineShopDB, but approving a correction updates the entry there: every GDC/CNC approval would fail with a permission error. The tests ran as `sa`, so they could not see it. | New `db/15_api_permissions.sql`, table by table. The **whole integration suite now runs the API as a login with exactly these rights**. | With the old grants, 6 correction tests fail; with 15, all pass |
| D2 | Medium | The upgrade steps omitted 13 and the PRE/FINAL entries table (02c). | Upgrade section rewritten and renumbered: 02c when missing, 09/12 in all three databases, 13, 15. | `tools/test-upgrade-path.sh` now also runs 11, 12, 13 twice and checks the backfill |
| D3 | Medium | Re-running 04 after a workbook change or an administrator's rename failed on a duplicate code. | A new name takes the next free code of its stage when its workbook code is taken; the post-check verifies names. | integration `Rerunning_the_seed_after_a_seeded_phenomenon_was_renamed_gives_the_old_name_a_new_code` |
| D4 | Medium | Deleting a machine with production counts (or a correction proposal) gave a foreign-key 500. | The delete check covers production counts and correction requests → 409 `machine_in_use` / `phenomenon_in_use`. Foreign keys added for proposed machine and phenomenon (db/11). | integration `Report_and_upload_limits_are_enforced` |
| D5 | Medium | The master grant allowed UPDATE/DELETE on the audit log and saved entries. | db/15: audit log SELECT/INSERT only; entries only the two reversal columns. | — |
| D6 | Low | db/12 rounded 05:59:59.7 up to 06:00 (shift A on the previous day). | Compared at millisecond precision. | the backfill test has the boundary case |
| D7 | Low | db/12 rescanned the table per batch and could escalate to a table lock. | Walks the key in 4,000-row id ranges; filtered index for rows still without a production day. | — |
| D8 | Low | Runbook overstated rollback and "nothing is deleted". | Reworded. | — |
| D9 | Low | Constraint gaps. | Added: proposal foreign keys; one replacement per corrected entry (unique index). Documented, not added: `ProductionCounts.ShopId` vs the machine's shop (checked by the upload and the feed template), shift-code foreign keys, one shop per stage. | — |
| D10 | Low (plausible) | The administrator trigger scanned all users. | Index on `(RoleId, IsActive)`. | — |
| D11 | Low (plausible) | The upload lock could become table-wide. | One query per machine with the predicate inside the hinted query, in machine order. | — |
| D12 | Low | db/10: untrimmed DEV-/EXAMPLE- checks; case-only renames ignored. | Fixed. | — |
| D13 | Low | 08 never removed stale identifier rows. | 08 resynchronises them with `qa.Users`. | upgrade-path script |
| D14 | Low (plausible) | 06 leaves old PRE/FINAL entries under the GDC/CNC shops. | Documented in the runbook; a migration needs a business decision. | — |
| D15 | Low | No `-f 65001` (UTF-8) in the runbook. | Added (all scripts are ASCII today). | — |
| D16 | Low | Test tooling: no assertions, fixed temp path, no production-name guard, incomplete re-run. | Fixed. | — |

### Server

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| S1 | Medium | 30 failures from the shared plant address blocked every sign-in from the plant. | Logins already known on that address are exempt from the per-address cap (they keep their own 5-per-5-minutes limit). | unit `One_bad_tablet_on_the_shared_plant_address_does_not_block_known_users` |
| S2 | Medium | Anonymous `/api/health/ready` opened 5 connections per call, scanned for rows without a production day and showed counts and file names. | Rate-limited, cached 10 s, filtered index, generic warning text. | integration readiness test |
| S3 | Medium | Correction list: about 800 queries for 200 requests; a down database stalled every row. | One entry query per shop, one each for users, machines and phenomena; a failing store is tried once. The 200 cap stays documented. | existing correction tests |
| S4 | Low | Accent/width variants of a login had separate throttle buckets. | Keys are folded. | unit `Accent_variants_of_a_login_share_one_bucket` |
| S5 | Low | Two aliases (username, employee code) give two per-login buckets. | **Not changed**: per-client and per-client+login limits still apply; documented. | — |
| S6 | Low | Anonymous 30 MB login bodies. | 8 KB limit; identifiers over 50 and passwords over 128 characters refused before any lookup. | — |
| S7 | Low | Body too large reported as 400. | 413 `request_too_large`. | unit |
| S8 | Low | Rejections on a shift with 0 produced raised the rate. | Such combinations are outside the rate and lower its coverage (decision #13 to confirm). | integration upload test |
| S9 | Low | Report names depended on row order after a rename. | Current master names. | — |
| S10 | Low | Save response time had more precision than the stored value; SubmissionId uniqueness is per entry database. | Times cut to milliseconds. The per-database uniqueness is documented (each id is generated per intended entry). | — |
| S11 | Low | Delete "in use" checks missed production counts and proposals. | = D4. | — |
| S12 | Low | A retry after losing the shop assignment answers 403 although the entry was saved. | **Not changed**: assignment is checked first by design; documented. | — |
| S13 | Low | Lookup distinguishes "other shop" from "not found". | **Not changed**: the inspector needs the clear "this machine belongs to another shop" message; ids are sequential and printed on labels anyway. | — |

### Android app, dashboard and documents

| # | Severity | Finding | Fix | Evidence (unit tests) |
|---|---|---|---|---|
| C1 | Medium | Changing the server address ended the session but left the user on Home with every call failing. | Signs out and goes to sign-in. | `Changing_the_server_host_signs_out_and_returns_to_sign_in` |
| C2 | Medium | Summary showed the previous day's numbers under the new date after a failed load. | Totals cleared when the day or shift changes. | `Summary_failed_load_of_another_day_does_not_show_the_old_numbers` |
| C3 | Medium | An exception in a button command could close the app. | Caught and logged; scan page and navigation guarded. | `An_exception_in_a_command_does_not_escape_Execute` |
| C4 | Medium | Labels page: two quick "Show" clicks mixed two shops' labels; expired session gave a script error. | Sequence guard; sign-in shown on expiry. | browser check |
| C5 | Medium | Certificate problems reported as "no network". | Own message: "The server's security certificate is not trusted on this device. Contact IT." | `Untrusted_certificate_is_not_reported_as_no_connection` |
| C6 | Medium | My entries: refresh and "Load more" could overlap and duplicate rows. | Only the latest load applies. | `Refresh_drops_a_slow_load_more_page_and_owns_the_busy_state` |
| C7 | Low | Draft could be restored twice, or lost after a failed load. | Restored once, after the list loaded. | `Entry_draft_is_restored_once_and_only_after_the_phenomena_loaded` |
| C8 | Low | A stored `http://` address was used as is. | Re-validated before every request; nothing is sent. | `A_stored_http_address_is_refused_before_the_token_is_sent` |
| C9 | Low | Scan of a machine in a shop with several stages lost the machine. | The machine is kept. | `Scan_of_a_machine_in_a_shop_with_several_stages_keeps_the_machine` |
| C10 | Low | Correction request answered "already pending" left the form open. | Form closes and the entry reloads. | `Correction_already_pending_closes_the_form_and_shows_the_pending_entry` |
| C11 | Low | Rate shown at full prominence at low coverage; same-named phenomena of two shops looked identical; template machine codes did not exist. | Warning below 80% coverage; shop shown when several shops are in view; template uses placeholders. | — |
| C12 | Low | Not changed: sign-out leaves the previous user's lists until the next load; chart colours rely on the table view for accessibility; Back does not step through dashboard filters; CSV fields containing line breaks. | Documented here. | — |
| C13 | Docs | Stale statements: shifts "not implemented", 14 pages, 77/49 tests, API table without round 2/3, "Save" vs "Save entry", 30 days vs 30 production days, debug certificate wording, full-review #10 closed too generously. | Corrected (#10 is now really fixed by C1). | — |

## Third full application review (Sonnet 5.5)

After the phone layout was added, three independent reviewers (Claude Sonnet 5.5) read the whole application again: server, database scripts, and the Android app with the dashboard and documents. **None found a high-severity defect.** Every finding was checked against the code.

### Server

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| S1 | Medium | A caller that disconnected during the readiness check could cache "unavailable" for everyone for 10 s; slow probes made the cache useless. | Each check has its own 5 s limit, independent of the caller; the result is stamped when the check finishes; waiting callers can leave. | unit `Readiness_cache_is_stamped_after_a_slow_probe` |
| S2 | Medium | Sign-ins that failed on a server error (database down) counted as failed attempts, locking users out after an outage. | Refunded on any error. | — |
| S3 | Medium (plausible) | Throttle memory had no upper bound under a flood of random logins, and every request then scanned it. | Hard cap with eviction of the oldest keys; pruning at most every 30 s; IPv6 clients grouped by /64. | unit `A_flood_of_random_logins_is_capped`, `Ipv6_clients_are_grouped_by_their_64_bit_network` |
| S4 | Low | A fallback shift calendar was kept for 5 minutes. | Retried after 15 s. | — |
| S5 | Low | Torn read of the readiness cache. | Immutable entry. | — |
| S6 | Low | A user assigned to a shop deactivated later could not be edited. | Existing assignments to inactive shops may be kept; new ones are refused with a clear message. | — |
| S7 | Low | Readiness warnings were not in the specification. | Documented as public (they name only the store). | — |
| S8 | Low | Shift times formatted with the server's culture. | Invariant. | — |
| S9 | Low | Success/refund after a parallel sign-in could settle the wrong buckets. | The "known" state of the attempt is carried through. | — |
| S10 | Low | Model-binding errors had no `code`. | `validation` problem documents. | — |
| S11 | Low | 30 MB bodies accepted on every authenticated endpoint. | 64 KB default (Kestrel and IIS); the upload keeps 2 MB. | — |

### Database

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| D1 | Medium | The 04 seed check passed when the stages were missing (03 not run). | Fails then. | — |
| D2 | Medium | db/15 was not atomic, did not handle an orphaned user after a restore, and could not see role memberships such as `db_datawriter`. | One transaction; orphaned user re-mapped; role memberships listed with a warning. | upgrade-path step 10 (from the old schema-wide grants, run twice) |
| D3 | Medium | The db/12 guard could be skipped (no active shifts, 11 not run); GDC/CNC cannot be compared; no compatibility-level requirement. | Guard cannot be skipped (50013/50014); runbook says to set the values for GDC/CNC; compatibility level ≥ 130 checked (50015) and documented. | upgrade-path steps 8 and 9 (05:59:59.700 value; refusal on mismatch) |
| D4 | Medium (plausible) | An admin delete could queue behind slow entry saves and stall new saves; pool exhaustion under many PRE/FINAL saves. | Deletes give up after 3 s with 409; pool size guidance in BUILD_AND_DEPLOY. | — |
| D5 | Low | Report index did not cover `MachineName`. | Included (rebuilt if needed). | — |
| D6 | Low | Legacy usernames with unusual characters might not match the login lookup. | 08 lists them with a warning. | — |
| D7 | Low | 03 refused to re-run once a shop or stage was added. | Checks the four required rows exist; rejects leftover old-layout mappings. | — |
| D8 | Low | Scripts without `SET QUOTED_IDENTIFIER ON` fail under sqlcmd once filtered indexes exist. | Every script sets it; unit test per script; runbook: `sqlcmd -I` for ad-hoc SQL. | unit `Every_script_sets_quoted_identifier_on` |
| D9 | Low | Runbook: missing error codes, wrong 07 wording, SchemaVersions note, version requirement; stale "NOT YET EXECUTED" headers. | Corrected. | — |
| D10 | Low | Test tooling did not check values, refusal, db/15 or runbook order. | Added (see D2/D3). The fixture runs scripts through SqlClient; the sqlcmd path is covered by the two shell scripts. | — |
| D11 | Low | Constraints. | Added: production day/shift set together; replacement self-reference; production-count shop must be the machine's shop (composite key); indexes for the proposal keys. Not added: blank-code checks and an `EntryStoreKey` check (validated by the API). | — |
| D12 | Low (plausible) | A future feed could deadlock with an upload. | Template note: process machines in ascending id order, retry on 1205. | — |
| D13 | Low | Python and SQL normalise non-ASCII names differently. | Documented; the workbook is ASCII. | — |

### Dashboard and documents

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| W1 | Medium | The chart was not redrawn on resize or rotation. | Redrawn when its width changes. | browser check (1280 → 700 px) |
| W2 | Medium (plausible) | Card layout on phones could drop table semantics. | Explicit table/row/cell roles. | browser check |
| W3 | Medium | Machine and shop rates were shown without their coverage. | "⚠ N%" below 80% coverage, explained on the page. | — |
| W4 | Low | `hidden` ignored where CSS sets `display` (nav on the sign-in screen). | `[hidden]` always hides. | browser check |
| W5 | Low | Phone: Pareto numbers and filter selects could overflow; long machine codes. | Wider number columns, shrinkable filters, codes wrap on phones. | no horizontal overflow at Pixel 7 width |
| W6 | Low | "▼ 100% fewer" while parts remained. | Shown as 99%. | — |
| W7 | Low | Changing the upload file during a check. | File input locked while sending. | — |
| W8 | Low | CR-only line endings. | Supported. | — |
| W9 | Low | Labels from a shared link shown when unconfirmed. | Shown as `#id`. | browser check |
| W10 | Low | Print before the QR images loaded. | Print enabled when all images settled. | — |
| W11 | Docs | API examples (login limit, missing routes), README script range and dashboard wording, RECOVERY counts, "table semantics kept", phone layout undocumented. | Corrected; phone layout in the specification and user guide. | — |

### Android app

| # | Severity | Finding | Fix | Evidence (unit tests) |
|---|---|---|---|---|
| A1 | Medium (plausible) | Scan → Back reopened the form at once while the camera still saw the label. | The same label is ignored for 3 s after returning; a different one is handled at once. | `Scan_back_does_not_reopen_the_same_label_at_once` |
| A2 | Medium | User editor: a retry after a failed password reset sent a stale version (409). | The returned user replaces the edited one; a retry only repeats the password step. | `User_editor_retry_after_a_failed_password_reset_does_not_resend_a_stale_update` |
| A3 | Medium | "Clear" after an unknown save outcome issued a new submission id, so re-entering could create a duplicate. | The id is kept until the outcome is confirmed. | `Clear_after_an_unknown_outcome_keeps_the_submission_id` |
| A4 | Medium | My entries reloaded page 1 on every return, losing loaded pages. | Pages kept; only a corrected row is updated. | `My_entries_keeps_its_pages_after_Back_and_updates_the_corrected_row` |
| A5 | Medium (plausible) | A late 401 for an earlier session ended the new one. | Ignored unless it is for the current token. | `A_late_401_for_an_earlier_session_does_not_end_the_new_one` |
| A6 | Medium (plausible) | A tablet clock hours ahead made every new session "expired". | The expiry is shifted by the difference to the server's `Date` header. | `A_device_clock_hours_ahead_does_not_expire_a_new_session` |
| A7 | Low | An entry draft survived an explicit sign-out. | Discarded on sign-out. | `Explicit_sign_out_discards_the_entry_draft` |
| A8 | Low | A certificate failure said "the entry may not have been saved". | Not for certificate or address errors (nothing was sent). | `Certificate_failure_is_not_reported_as_a_possibly_saved_entry` |
| A9 | Low | Admin phenomena: a quick second shop change could be ignored or show the first shop's stages. | Sequence guard. | `Admin_phenomena_slow_stages_of_an_earlier_shop_are_not_added_to_the_newer_shop` |
| A10 | Low | Changing only the server path kept the session. | Scheme, host, port and path are compared. | `Changing_only_the_server_path_signs_out` |

All fixes are verified by unit tests through the real API client with a scripted server; none has been tried on a device yet (no emulator in this environment).

## Complete review by Claude Fable (after the third Sonnet review)

Three independent Fable reviewers read the whole application: server, database scripts, and the app with the dashboard and documents. They found **two high-severity defects**, both introduced or missed by earlier rounds, and both now fixed. Every finding was checked against the code.

### High

| # | Finding | Fix | Evidence |
|---|---|---|---|
| H-DB | The "compatibility level ≥ 130" guard added in the third review was wrong. STRING_AGG and FOR JSON depend on the SQL Server version, not the level. The guard could stop the upgrade of the shared GDC/CNC databases, and it told operators to change another system's database setting. | Replaced by a SQL Server 2017+ version check. Database levels are never touched. Runbook corrected. | sqlcmd fresh install and upgrade path |
| H-App | My entries: on a device, "Load more" reloaded page 1. The pull-to-refresh control ran its refresh command whenever the busy flag went true. The same coupling existed on Summary and Corrections. | Pull-to-refresh has its own flag, set only by the pull; "Load more" shows its own progress. | unit `Load_more_does_not_set_the_refresh_flag_and_a_pull_refreshes_once`, `Summary_and_corrections_loads_from_code_do_not_set_the_refresh_flag` |

### Server

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| S1 | Medium | "Known login" exemptions lived only in memory, so the lock-out protection lapsed after every restart or IIS recycle. | Persisted in `qa.LoginKnownClients` (db/16), looked up when not in memory (at most every 5 min per pair). | unit `Known_logins_survive_a_restart_through_the_store`; integration `Role_refusals_have_a_code_and_sign_ins_are_remembered` |
| S2 | Medium (plausible) | Throttle keys did not match the database's notion of the same login (zero-width characters, ß). | Keys are folded; anything that is not a valid identifier after folding shares one key. | unit `Login_keys_fold_variants_and_never_throw` |
| S3 | Low | Anonymous 500 when the 50-character cut split an emoji. | Cut on a character boundary; never throws. | same |
| S4 | Low | 403 (roles) and limiter 429 had no problem body or code. | `forbidden` / `too_many_attempts` with Retry-After. | integration test above |
| S5 | Low | No proxy warning for a proxy on the same server. | Warns for loopback peers too (not in Development). | — |
| S6 | Low | A stale token made anonymous endpoints depend on the master database. | Revocation check skipped on anonymous endpoints. | — |
| S7 | Low | Connection-pool exhaustion gave 500. | 503 "server is busy". | — |
| S8 | Low | A failed shift-table read was hidden while an older calendar was cached. | Readiness reports it; retried after 15 s. | — |
| S9 | Low (plausible) | Throttle eviction could flush a targeted login's bucket. | Buckets at their limit are never evicted. | unit `Eviction_keeps_buckets_that_are_at_their_limit` |

### Database

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| D1 | Medium (plausible) | db/12 added filtered indexes to the shared GDC/CNC databases. Their owners' maintenance jobs running with QUOTED_IDENTIFIER OFF would then fail. | No filtered indexes there: a plain index on ProductionDate; the redundant unique replacement index is removed (one replacement per correction is already guaranteed). | sqlcmd install and upgrade |
| D2 | Medium | New constraints on existing tables had no pre-check. | db/13 lists rows whose shop is wrong (50016); the db/12 self-reference uses WITH NOCHECK and a warning. | — |
| D3 | Low (plausible) | db/04 locked another index than the API. | Same statement as the API (by Id). | — |
| D4 | Low | db/15 granted to an orphaned user without a login; problems with mapped or foreign users; tables were skipped silently. | Refuses with 50150-50153; re-maps only true orphans; warns about missing tables. | sqlcmd: run in all three databases; refuses `master` (50153) |
| D5 | Low | db/10's character check depended on the collation. | Binary comparison. | — |
| D6 | Low | Template 14 could hit a collation conflict. | `COLLATE DATABASE_DEFAULT`. | — |
| D7 | Low | Docs and tooling wording (12 header, "seeded codes", upgrade-test description). | Corrected. | — |

### Android app

| # | Severity | Finding | Fix | Evidence (unit tests) |
|---|---|---|---|---|
| A1 | Medium | A kept entry draft could not be retried after the phenomena list failed to load. | "Try again" button; the draft is kept until restored. | `Failed_phenomena_load_can_be_retried_and_the_draft_is_kept_until_restored`, `A_draft_not_yet_restored_is_resumed_when_the_same_form_is_opened_again` |
| A2 | Medium | The unknown-outcome protection was lost on leaving the form, so a re-entered save could duplicate. | The pending submission id is kept per user, shop, stage and machine until the outcome is known. | `An_unknown_outcome_survives_leaving_the_form_and_its_id_is_reused_for_the_same_selection`, `A_reused_id_with_other_details_gets_a_new_id_from_the_payload_mismatch_answer` |
| A3 | Medium (plausible) | Certificate detection was too broad (any "SSL" text) and too narrow (some exception types). | Trust failures matched specifically, in any exception type; handshake resets and timeouts stay network errors. | `Certificate_trust_failures_are_recognised_in_any_exception_type`, `Handshake_resets_and_timeouts_stay_network_errors` |
| A4 | Low | Unrelated answers cleared the unknown-outcome flag. | Only an answer of the entry endpoint does. | `Answers_not_from_the_entry_endpoint_do_not_settle_an_unknown_outcome` |
| A5 | Low | Phenomenon editor: quick shop changes. | Sequence guard. | `Phenomenon_editor_quick_shop_changes_show_only_the_latest_shops_stages` |
| A6 | Low | Home looked role-less after the token expired locally. | Returns to sign-in. | `Home_returns_to_sign_in_when_the_token_ran_out_while_the_app_was_open` |
| A7 | Low | "Test connection" saved the address and signed out before the result. | Tests the typed address only; Save persists it. | `Test_connection_checks_the_typed_address_without_saving_it_or_signing_out` |

### Dashboard and documents

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| W1 | Low | After a failed load the chips and URL showed the new selection over the old numbers. | The previous selection is restored, and the message says so. | browser check |
| W2 | Low | Coverage warnings could read "⚠ 80%". | Rounded down. | — |
| W3 | Low | Focus was lost after removing the last chip. | Moves to the first filter. | — |
| W4 | Low | Too large uploads got a generic 413. | 5,000-row limit checked first. | — |
| W5 | Low | Long remarks widened the table. | Text wraps. | — |
| W6 | Low (plausible) | A PC clock far ahead made sign-in loop silently. | No client-clock expiry check; the server decides. | — |
| W7 | Docs | "All fixed with tests", the stale readiness header, the stale evidence remark. | Corrected. | — |

Also added in this round, at the user's request: **iOS project parts** (iPhone and iPad). They are not built here, because Apple allows iOS builds only on macOS. See BUILD_AND_DEPLOY §6 and decision #20.

**Found during the verification of this round:** in the first clean-clone run, one integration test failed in the READ_COMMITTED_SNAPSHOT **OFF** mode. A plain `GET` of the machine list was chosen as a deadlock victim against a machine delete running in another test, and the user got 409. The extra index on `qa.Machines` (db/13) makes such reader/writer deadlocks slightly more likely when reads take shared locks. **Fix:** GET requests are retried up to twice on a deadlock (they change nothing). Two further runs in that mode passed, but the deadlock did not occur in them, so the retry path itself has **not** been exercised by a test. With READ_COMMITTED_SNAPSHOT ON (the recommended setting for QualityMasterDB), reads take no shared locks and this deadlock cannot occur.

## UI/UX review (Claude Fable) and redesign

A Fable reviewer tested the live dashboard at desktop, tablet and phone sizes, in light and dark mode. It also reviewed the Android layouts statically (no emulator) and recomputed every displayed number from the API: **2,416 comparisons, 0 mismatches**. At the owner's request the dashboard and the app were then redesigned. The findings were fixed as part of that work.

**Dashboard: redesign.**
* One token-based design system: rem sizes, a spacing scale, status colours with icons, and visible focus and disabled states. Dark mode has its own brand and focus colours.
* A hero tile with trend sparklines.
* Change badges coloured by meaning (fewer rejections = good), always with an arrow and words, never colour alone.
* A segmented quick-range control that shows the selected range, and a sticky filter bar on wide screens.
* Cleaner tables and empty states.

**Dashboard: fixes.**

| Severity | Finding | Fix |
|---|---|---|
| High | "Top machines" lost its Produced/Rate columns between 761 and ~1090 px | Single column below 1100 px; words wrap at word boundaries; tables scroll inside their card if needed |
| Medium | Dark mode: focus, chips and primary button almost invisible | Own dark-mode brand and focus colours |
| Medium | Disabled buttons looked enabled | `:disabled` style |
| Medium | Tooltip squeezed at the right edge or on phones | Clamped to the screen |
| Medium | Back did not undo a drill-down | Drill-down steps are added to the browser history |
| Medium | Coverage mark pushed the rate out of alignment | Shown on its own line under the rate |
| Medium | Entry times in the browser's time zone | Plant time zone |
| Medium | Labels page kept the old shop's labels after a shop change | Reloads on change |
| Medium (phones) | Horizontal scroll at ≤ 360 px for administrators; tap targets under 44 px; long ranges overlapping bars | File input shrinks; 44 px targets on touch screens; long ranges scroll inside the chart |
| Medium | **Rate with a phenomenon selected divided by every shop's production** | Only the shops where that phenomenon occurs count (integration test: CNC production does not dilute a GDC phenomenon). When several shops are in view, the tile says "all shops in view" (decision #13 still open). |
| Low | Single-day period text; "today still running"; last day unlabelled; empty chart; "＝ 0%"; "0%" for small shares; pending tile scope; password focus; supervisor on the labels page; "more machines" note; coverage rounding (now 6 decimals, rounded down) | Fixed |

**Android app (static; not run on a device).**

| Severity | Finding | Fix |
|---|---|---|
| High | Entry form: about three list rows visible, none with the keyboard open | Two steps: (1) search and list use the whole screen; (2) chosen phenomenon with "Change", quantity, "+ Add remarks", Clear/Save in a scroll view. One-line context header; compact error banner with "Try again"; the keyboard resizes the page. |
| High | Device dark mode could produce white text on light cards | Light theme locked; implicit styles give every label and input explicit colours |
| Medium | Home did not scroll; Settings/sign-out unreachable on small phones | Whole page scrolls; large "Scan machine QR"; shop list; grouped actions |
| Medium | Admin list filters fixed (~300 dp); three buttons per row clipped | Filters scroll away; Edit + Activate/Deactivate on one row, Delete as a red text button |
| Medium | Secondary/Danger buttons had no disabled state | Added |
| Medium | Shift summary: "›" active on today; "1 entries"; cut lists not marked | Fixed ("Top 5 …" with a note) |
| Low | Checkbox labels not tappable; status colours; confirmation shop name and row order; Clear without confirmation; Reject with empty reason | Fixed |

The shared style system has a named type scale (body never below 15, captions 13), a spacing scale, cards, a button hierarchy in sentence case (48 dp minimum) and status chips. The 18 new unit tests are in `MobileDesignTests.cs`. **Not verified on a device:** rendering, keyboard behaviour and text wrapping need the device checklist in BUILD_AND_DEPLOY.

## Fourth full application review (Sonnet 5.5, after the redesign)

Three Sonnet 5.5 reviewers checked the server, the database scripts, and the app with the dashboard and documents. The server reviewer found no high defect and the database reviewer only low items; the app reviewer found **one high defect**, now fixed.

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| C1 | **High** | After a session-expiry draft was restored (or after "Try again"), **Save entry stayed disabled**. The button's state was re-checked only while the screen was still busy. | Commands re-check whenever "busy" ends. | unit test (draft retry) now records what the Save button reads on each `CanExecuteChanged`; it fails without the fix |
| S1 | Medium | A deadlock inside a per-shop report or list read was reported as "shop unavailable" instead of being retried. | Deadlocks are no longer swallowed by the per-shop error handling; the GET retry handles them. | — |
| S2 | Medium (plausible) | With a phenomenon selected, the shops in the rate depended on whether rejections occurred (0 rejections showed "no production data"). | The shops come from the phenomenon's stage mapping. | integration upload test |
| C2 | Medium (plausible) | A Windows server reports the time zone as "India Standard Time", which browsers reject. | IANA id sent; the dashboard falls back to local time if a zone is unknown. | — |
| C3 | Medium (plausible) | Redesigned Home rows had no screen-reader description. | Descriptions and hints on every row; descriptions on every switch and checkbox. | — (needs TalkBack on a device) |
| C4 | Medium | The user guide did not describe the redesign. | Updated (two-step entry, Administration card). | — |
| S3-S5 | Low | A missing `IsActive` in a status or create request was read as false; a failed store lookup was cached as "unknown"; the shared "other" login key could become "known"; a success wiped other addresses' failures for that login. | `IsActive` required; cached only after a successful lookup; the "other" key is never remembered; only the attempt's own reservation is returned. | existing throttle tests (no new test for the required field) |
| C5-C9 | Low | Tooltip measured at the old position; 21 px row buttons on touch screens; a failed drill-down left a duplicate history step; My entries double tap; Print enabled with nothing to print; stretched sparkline; "Top 15 of 50" wording; login "Next" key; repeated camera alert. | Fixed. | browser checks |
| D1-D9 | Low | Feed template permissions; stale comments (filtered index, 03 header); db/12 batch size with indexes present (now 1,500); db/15 version check; redundant `IX_QRE_Shop_Time` dropped; test-script prefix allow-list and stricter assertions; runbook wording and a duplicate row. | Fixed. | sqlcmd install and upgrade path |
| — | Not changed | Unauthenticated lookups before the throttle (bounded by the 300/min limiter); 200-request correction list cap; deactivated shops left out of reports; per-day "produced" only on days with rejections; constraints of tables created by very old script versions not retrofitted. | Documented in SPECIFICATION §13.5 and here. Tables created by earlier versions of 02a/02b/02c should be checked against the current scripts before go-live (DBA). | — |

## Fifth full application review (Sonnet 5.5, after the desktop app)

Three Sonnet 5.5 reviewers checked the server and database scripts, the dashboard with the new desktop app, and the mobile app. **No high-severity defect** was found. They found no shop-scope or role bypass and no SQL injection, and the report and rate formulas were re-checked. Every finding below was checked against the code before it was fixed.

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| M1 | Medium | After a save with an unknown outcome (timeout), a **blank** form for the same machine silently reused that save's id with no time limit. An identical rejection recorded later was answered "already saved" and **not recorded**. Only one such save was remembered across all machines. | The reopened form shows the unanswered entry's details again, with a notice. Pending ids are kept per user/shop/stage/machine and **expire after 30 minutes**. The "already saved" confirmation tells the inspector to record a new rejection again. | unit tests `A_reopened_form_shows_…` (fails without the fix), `An_unanswered_save_expires_…`, `Unanswered_saves_on_two_machines_…` |
| M2 | Medium | Shift summary: if the calendar failed on first open (offline), pull-to-refresh did nothing and "‹" threw. | A pull re-reads the calendar, then the numbers. "‹" is disabled until the calendar has loaded. | unit test `Summary_recovers_…` (fails without the fix) |
| S1 | Medium | A shop whose entries table could not be read was shown as "unavailable" with **no log entry**. Readiness only opened a connection, so a missing column (script 12) or a missing SELECT grant (db/15) still showed "ok". | Every "shop unavailable" read is logged (Warning, with the SQL error number). Readiness reads the entries table, and a failure marks that store unavailable (503); the details stay in the log, not in the anonymous answer. A slow count is a warning, not an outage. | integration tests `Readiness_reports_an_entries_table_that_cannot_be_read_…`, `A_slow_count_in_readiness_…` (both fail without the fix) |
| S2 | Low-Medium | A production-count row without `producedQuantity` (for example a feed sending `produced`, the CSV column name) was read as **0** and overwrote real counts. | Every field of a row is required (400 otherwise). | integration test `A_production_count_row_without_the_produced_quantity_…` (fails without the fix) |
| M3 | Low | "Today" and the current shift on the summary went stale while the screen stayed open. | A pull moves a summary showing "today" to the new production day and keeps following the current shift. | unit test `Summary_left_open_on_today_…` (fails without the fix) |
| M4, M5 | Low | Correction form: Send's enabled state was not re-checked on busy changes. Text inputs had no screen-reader description. | Fixed: re-checked; `SemanticProperties.Description` on every text input. | — (needs TalkBack on a device) |
| W1 | Low | Desktop app: a 5xx from the server (deploy, IIS app-pool restart) replaced the window with the error page. | The offline helper falls back to its saved copy on 5xx. | browser check (docs/evidence/review5) |
| W2 | Low | The offline helper saved one copy per query string. | One copy per listed file; cache version v2 drops the old ones. | browser check |
| W3 | Low (unverified) | `window-controls-overlay` display mode could put the header under the window buttons. | Removed; the app opens as a normal standalone window. | — |
| W4-W6 | Low | Last axis label crowded on long ranges; focus lost after "Show all"/"Show more"; the comparison badge read as "fewervs" by screen readers; a clicked machine's chip turned into "#id" when the new selection had no rows for it. | Fixed. | browser check |
| — | Not changed | (a) A correction of an entry that has no production day (script 12 not run) gives the replacement the original's own day. This is correct: the original is reversed, so the totals afterwards are right, and readiness already warns about undated entries. (b) The inspector's correction form is not kept when the session expires during Send; the retry is safe (`correction_pending`). (c) The QR scanner preview stays live under the following screens; detection is off there. | Documented here. | — |

## Complete review by Claude Fable (after the fifth Sonnet review)

Three Fable reviewers covered the server, database and deployment docs; the dashboard with the desktop app (live, 1,188 displayed numbers recomputed with **0 mismatches**); and the mobile app. They found **one high defect**, now fixed. No shop-scope or role leak and no XSS or CSP problem was found.

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| A1 | **High** | **Clear (or Back and reopen) while a save was still on its way** gave the retry a **new id**. If the first request had in fact been saved, saving again created a **duplicate**. The pending record was also written from the form's live fields after the answer, so the wrong details could be shown again. | The pending save is recorded **before sending**, with the details sent. Clear is ignored while a save is on its way, and any reset keeps the id. A form reopened meanwhile gets the same id and the details sent. | unit tests `Clear_while_a_save_is_on_its_way_…`, `Back_and_reopen_while_a_save_is_on_its_way_…` (the reviewer's probe failed without the fix) |
| A2 | Medium | The 30-minute limit of an unanswered save (fifth review M1) did not apply to a form that **stayed open**: Clear kept the old id for hours. | Clear and Save check the store; an expired or settled id is replaced. | unit test `An_open_form_stops_reusing_…` (probe failed without the fix) |
| A3 | Medium | iOS: no privacy manifest. App Store Connect (TestFlight, custom apps) rejects or flags uploads. | `PrivacyInfo.xcprivacy` bundled (BUILD_AND_DEPLOY §6). | static test `Privacy_manifest_declares_…` (an iOS build needs a Mac) |
| S1 | Medium | A refused delete ("in use") **committed the lock's no-op UPDATE**, moving the row version, so the admin's next "Deactivate" failed with "changed by someone else". | A refused delete rolls back (`InTransactionCommitIfAsync`). | integration test `A_refused_delete_does_not_change_the_version_…` (fails without the fix) |
| W1 | Medium | Dashboard / desktop app: a **failed start** (server down when the window opened) left the page dead; nothing could retry. | Handlers are wired first. A failed start shows **Try again** and retries when the network returns. | browser check |
| W2 | Medium | "Today", the current shift and the date limit **went stale** in a window left open across a shift or day change; nothing said how old the numbers were. | The calendar is re-read (at most every 2 minutes) when numbers are shown, and a range ending "today" moves on. "Numbers as of HH:mm" is shown, and the numbers reload when the window is shown again after 5 minutes. | browser check (date served one day later: To and its limit moved) |
| W3 | Medium | Keyboard focus was invisible on Today / 7 days / 30 days (clipped by the group). | Focus ring drawn inside. | browser check |
| A4 | Low | A save answered after the inspector left the form pushed "Entry saved" over another screen; `machine_inactive` popped an unrelated page. | No navigation once the form has left the screen; an alert says it was saved. | unit test |
| A5 | Low | Summary: a pull moved a **past** day's shift to the new current shift; a failed calendar read was hidden when the numbers loaded. | Follows the shift only on "today"; the calendar error stays visible. | unit tests (probes failed without the fix) |
| A6 | Low | No headings for TalkBack/VoiceOver. | `HeadingLevel` on the title and heading styles. | — (needs a device) |
| S2 | Low | A committed decision (approve, reject, request, withdraw) could still be answered with an error if the read-back or a name lookup failed afterwards; the retry then said "not pending". | After the commit, failures of the read-back and lookups are logged and the saved decision is returned. | — |
| S3 | Low | Readiness (anonymous) showed the SQL error number and script hints. | Generic warning; number and hints only in the server log. | integration test updated |
| W4-W9 | Low | A shared link with a future "To" date was accepted; session expiry gave no message; an entries-list failure looked like a grey note; a long range on a phone hid the newest days; the sticky bar showed content above it, "Show" wrapped at 1024 px, and the labels page had spacing problems; the window colours ignored dark mode; the manifest had a duplicate shortcut. | Fixed: To clamped to today; "Your session has expired" with focus on the username; alert-styled error; chart scrolled to the newest day; layout fixes; dark `theme-color`; shortcut removed. Cache version v3. | browser check |
| D1-D6 | Low | Docs: db/12 batch size (now 1,500), version check also in 15, inactive shops are not in history (spec corrected), the settings table broken by a paragraph, the `Health:RequestsPerMinutePerClient` setting missing, and readiness/machine examples out of date. | Corrected. | — |
| — | Not changed | The login throttle counts a user's username and employee code as two logins, so trying both doubles one account's per-login budget (20 instead of 10 failures per 15 minutes; the per-address limit of 30 still applies). Fixing it means a database lookup before the throttle decides, which the design avoids so that refusals stay cheap. With passwords of at least 10 characters the effect is small. | Documented; revisit if accounts are attacked from many addresses. | — |

## Sixth full application review (Sonnet 5.5, after the complete Fable review)

Three Sonnet 5.5 reviewers covered the server and docs, the dashboard and desktop app (tested live), and the mobile app. **No high-severity defect** was found. Every finding was checked against the code before it was fixed.

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| M1 | Medium | A form reopened while a save was on its way adopted that save's id. If the first form's answer then arrived, the reopened form treated the id as expired and **saved the same details under a new id: a duplicate**. A late "unknown" answer could also bring back an id the server had already answered. | Ids answered by the server are remembered for 30 minutes. A form keeps an answered id, so a repeat is replayed as "already saved", and only the 30-minute limit renews it. A late "unknown" no longer re-creates the pending save. The notice now says the save "may still be on its way". If the confirmation cannot be shown after a successful save, the message says it is saved. | unit tests `A_reopened_form_keeps_the_adopted_id_…` (the reviewer's probe; fails without the fix), `A_late_unknown_outcome_…` (fails without the fix) |
| S1 | Medium | Recovery after a database outage was slow: dead pooled connections were dropped one per failed use. The shift-calendar read had no timeout of its own, held a lock that every save and report waits on, and stamped its retry time from before a slow load. | The calendar read is bounded (5 s), stamped when it finishes, and clears its connection pool on failure. Readiness clears all pools when a database could not be reached (at most once per 10 s). Docs recommend `Connect Timeout=5`. | Live: SQL stopped under the running API, then started; readiness "ok" **within 10 s** of the databases being online, without restarting the API. Before the fix it was still "unavailable" after 30 s, and the API was restarted, so recovery without a restart was not measured. |
| S2 | Medium/Low | When the shift table could not be read and no good copy existed yet (e.g. a start during a database problem), entries were **stamped with the built-in default shifts** (A 06:00 / B 14:00 / C 22:00), and an entry's day and shift are permanent. | The save is refused with 503 `shifts_unavailable` (the app keeps the submission id, so its retry cannot duplicate). An older good calendar is still used when one exists. | integration test `An_entry_is_refused_not_stamped_with_default_shifts_…` (fails without the fix) |
| W1 | Medium | Dashboard: the calendar refresh moved a **picked single day** (e.g. today's bar) to the new, empty day after 06:00. | Only a range from a quick button or the default view follows "today"; a picked day or typed dates stay. | browser check |
| W2-W5 | Low | "Show" after a failed start only showed the browser's "fill out this field"; focus was lost after "Try again"; a failure of the first numbers load had no "Try again"; the kept-selection message lacked a full stop; the labels page's 401 gave no "session expired" message. | Fixed (shared `QR.expire()`). Cache version v4. | browser check |
| S3 | Low | Every oversized request was answered "(for uploads: at most 5,000 rows)". | Neutral "The request is too large." | — |
| — | Not changed | The login throttle's username/employee-code note from the Fable review still applies. | — | — |

## Independent review by Astra (Codex) at `fb2dbcf`

Astra reviewed the branch with synthetic data: 180/180 unit tests, C# probes through the report service, the entry service and the mobile Save command, and Chromium checks. Its recommendation was **hold the live RJWL pilot; proceed with a synthetic rehearsal**. Each finding was checked against the code and confirmed.

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| X1 | **High** | **A delayed mobile retry could record a rejection twice**: after 31 minutes (the 30-minute limit) or after an app restart (the memory was not kept on the device), the retry got a new id. | **No time limit.** Unanswered saves are kept on the device (Preferences) until **settled**. A new endpoint, `GET /api/rejection-entries/{shopId}/by-submission/{id}`, lets the app ask whether the save was recorded: recorded → the form is empty for a new rejection and names the entry; not recorded → details shown again with the same id; cannot ask → nothing guessed. **Start a new rejection** is the explicit, confirmed way to record a different one. | unit tests `Lost_answer_then_shift_break_and_app_restart_leaves_exactly_one_stored_entry`, `A_save_that_never_arrived_is_sent_once_after_an_app_restart` (against a fake server that stores by id), `Start_a_new_rejection_…`, `An_open_form_keeps_an_unanswered_id_after_hours…`; integration test `A_save_can_be_looked_up_by_its_submission_id_by_its_inspector_only` |
| X2 | **High** | The CSV uploader read an unquoted `1,200` in the last column as **1** and would overwrite the real count. | Rows whose field count differs from the header are refused with the file line, before anything is sent. | browser check (nothing sent; Save stays disabled) |
| X3 | **High** | Rejected-part coverage cannot show that counts are complete. A **clean shift** (100 produced, 0 rejected) showed 0.00% **and** "production counts missing". | Coverage null = clean selection (no warning). New count completeness: `countSlots`/`expectedSlots` (active machines × shifts × completed days), shown as "Counts received for N of M machine-shifts". Uncovered rejects are split into "no count" and "counted as 0". Idle machines must be uploaded as 0 (decision #13). | integration test `Clean_shifts_count_in_the_rate_and_breakdown_…` (fails without the fix: breakdown 100 instead of 200); browser check |
| X4 | **High** | An **empty** shift table (read successfully) let entries be stamped with the default shifts. | Any fallback calendar refuses new entries (503 `shifts_unavailable`, with a message for the "not set up" case). | integration test now covers unreadable **and** empty (fails without the fix) |
| X5 | **High (deployment)** | The rollback said to restore the database backups. GDC_AndonDB and MachineShopDB are shared, so a whole-database restore would erase other systems' later work. | Rollback rewritten: never restore the shared databases whole. Redeploy the old API on the additive schema; rewind this application's data at table level from a side copy with the owners (DATABASE_RUNBOOK §4a). The owners should rehearse it on copies before the pilot. | docs (the rehearsal is RJWL's) |
| X6 | Medium | The day/shift breakdown dropped shifts that had production but no rejections, so its produced figures did not add up to the total. | Built from the union of production and rejection keys; an explicit 0 stays 0. | integration test (same as X3) |
| X7 | Medium | During a partial outage the entries list could include a shop that the totals above it left out. | The list shows the same shops as the totals and names the excluded ones. | browser check |
| X8 | Medium | A saved link to a retired shift silently opened all shifts. | The retired code is kept as "(no longer used)"; a code that never existed shows the server's "Unknown shift" error. | browser check (an inactive shift D added to the demo data) |

**Pilot gate (agreed with Astra's recommendation):** no live capture until:
* the synthetic rehearsal passes;
* one full pilot shift reconciles against an independently counted shift sheet;
* the lost-answer and restart checks are repeated on a **release-signed device over plant Wi-Fi**;
* the database owners have rehearsed the table-level rollback;
* RJWL has approved the machine list, shift boundaries, production-count source, and the treatment of rework and multiple defects on one part.

Plant TLS, QR scanning on devices, database permissions and the iOS build (if iOS is in the pilot) remain acceptance checks.

### Astra recheck at `918600a`

Four findings were closed (CSV, empty shift table, rollback for shared data, breakdown) and four partly closed. Astra also reported eight remaining defects. Each was checked against the code and fixed:

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| R1 | **High** | A late timeout of save A (abandoned with "Start a new rejection") replaced the newer pending save B, so retrying B used a new id and **B was stored twice**. | Pending saves are keyed by their **own** id. Abandoned and answered ids are remembered, so a late answer cannot revive them. A form keeps its id while that id is pending or answered. | unit test `A_late_timeout_of_an_abandoned_save_cannot_make_a_newer_save_be_stored_twice`; fails when the guard is disabled |
| R2 | **High** | Pending saves had **no server identity**: server B could show and send server A's save; changing the server while signed in deleted A's pending save, so returning to A could duplicate. | Pending saves are bound to the normalized server URL they were sent to. They are kept across a server change (no longer cleared) and only used on their own server. | unit test `Pending_saves_belong_to_their_server_…`; fails when the guard is disabled |
| R3 | **High** | The only id that makes a retry safe could be lost: unresolved saves were purged after 7 days, and a failed write to the phone's storage was ignored before sending. | No age purge for unresolved saves (only answered/abandoned ids are capped by count). The pending record must be stored before sending; if it cannot be, nothing is sent and the inspector is told. | unit tests `An_unresolved_save_is_never_purged_by_age`, `Nothing_is_sent_when_the_pending_save_cannot_be_stored_…`; the latter fails when the guard is disabled |
| R4 | Medium | Historical completeness improved when the machine with the missing count was **deactivated later**; with the rate undefined (0 produced), completeness was not shown. | Expected machines per day come from the audit log (active at the start of that production day). The dashboard shows completeness when the rate is undefined. | integration test `Historical_completeness_uses_the_machines_active_on_that_day` (fails with today's-state rule); browser check |
| R5 | Medium | Rows of excluded shops could fill the newest-100 page, leaving an empty list behind a non-zero headline. | Excluded on the server before the limit (`excludeShops`). The dashboard re-asks with the shops the totals left out. | integration test `Entries_leave_out_excluded_shops_before_the_limit`; browser check |
| R6 | Medium | A valid retired code like `N-1` was dropped by the dashboard (letters and digits only). | Any code up to 20 characters is kept and sent; the API validates it. | browser check (inactive shift `N-1` in the demo data) |
| R7 | Medium | "Start a new rejection" was inside the notice banner, which is hidden right after a timeout. | Its own visibility (`CanStartNew`). | unit test (view model and XAML structure) |
| R9 | High (found by us after the recheck) | Pending saves stored by the previous version (`918600a`) had no server and would never be shown or settled after the update, so a retry could duplicate. | On load, they take the server configured now (that version cleared them on every server change, so this is their server). | unit test `A_pending_save_stored_by_the_previous_version_…` (fails without the fix) |
| R8 | Medium | The rollback told operators to drop the last-administrator trigger even when going back to a build that supports it. | The trigger is dropped only for the application as originally supplied. Every build of this repository from `1258278` declares it, so keep it. | docs |

**Pilot (Astra):** hold live capture. Next steps:
* an isolated November reconciliation against the signed shift totals;
* the delayed-response, restart and server-switch cases on a release-signed device, requiring exactly one entry on the intended server;
* one completed shift reconciled with a clean machine, an explicit zero and a missing count;
* the database owners' rollback rehearsal.

### Astra second recheck at `c97df79`

Astra closed four findings (late timeout after Start-new, the excluded-shop page, `N-1` links, the Start-new button) and partly closed four. It reproduced seven remaining defects. Each was checked against the code and fixed:

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| S1 | **High** | A certificate failure on the first attempt marked the id "answered"; the retry's pre-send record was then **skipped**, its answer was lost, and after a restart the rejection was **stored twice**. | A send is **always** recorded before it goes out (it clears an "answered" mark of the same id). Only the entry endpoint's own answer settles an id. An attempt that certainly did not arrive (certificate, 401/403/429 with no earlier unknown attempt) releases it without an "answered" mark. | unit test `Certificate_failure_then_a_retry_with_a_lost_answer_and_a_restart_leaves_one_stored_entry` (fails with the guard disabled) |
| S2 | **High** | The upgrade assigned **every** old-format save to the server configured now. A save made on A, with the server changed to B while signed out (allowed by the old version), was offered and stored on **B**. | Old-format saves have an **unknown origin**. The form asks the current server: if the save is recorded there, it is settled; otherwise the inspector must confirm the origin. Only a stored confirmation lets it be sent; "No" keeps it for its own server. | unit tests `An_old_format_save_is_not_used_on_a_server_the_inspector_does_not_confirm`, `…confirmed_for_this_server_…`, `…recorded_on_this_server_is_settled_without_asking` (fail with the guard disabled) |
| S3 | **High** | Server identity ignored the case of the URL **path** (`/Line` and `/line` were one deployment). | One rule with Settings: scheme and host case-insensitive, path case-sensitive. | unit test `Server_paths_that_differ_only_in_case_are_different_deployments` (fails with the guard disabled) |
| S4 | Medium | Historical completeness: a deleted machine left the history; a machine created **inactive** was expected; the production-day boundary was compared by day, not time; bulk-loader changes had no previous state. | The roster is rebuilt from the audit log (`MachineHistory`): exact timestamps (a change at the day-start instant counts as before the day), the **resulting** status of each change, and deleted machines kept with their shop. `db/10` now records the previous active flag in `OldValue`. | integration test `Roster_history_uses_exact_times_resulting_status_and_keeps_deleted_machines` (each rule fails when disabled); loader dry run |
| S5 | Medium | With no count rows at all, completeness ("0 of 2") was lost. | Returned whenever counts were due; the dashboard says "No production counts received yet". | integration and browser checks |
| S6 | Medium | The dashboard's second entries request read the date fields **again**, so dates edited during a load leaked into it. | The filters are captured once per load and reused for every request of that load. | browser check |
| S7 | Medium | "Keep the trigger for every build" was wrong for build `58247be`. | Both guides decide by the target build's data model (`HasTrigger` in `Contexts.cs`); the rehearsal includes a user save. | docs |
| S9 | Medium (found by us in the verification of `bfb834b`) | With READ_COMMITTED_SNAPSHOT off, a production-count upload and the deletion of a never-used machine **deadlocked**: the delete's foreign-key check needed the counts index ranges the upload held, while the upload waited on the machine. One administrator got 409 "try again"; the clean-clone run had 1 failed test (`docs/evidence/astra-recheck2/verify-first-run/`). | Uploads and machine deletions take turns (application lock `qa.MachinesAndProductionCounts`, held to commit, 10 s wait, then 409 `busy`). Both are rare administrator actions; entry saves and reports are unaffected. | integration test `Count_uploads_and_machine_deletions_at_the_same_time_both_succeed` (10 rounds): without the lock, it fails in round 1 every time (3 of 3 runs); with it, the suite passes 3 times with RCSI off and once with RCSI on. **The next clean-clone run (`1091590`) still had 1 failure:** the upload's validation read of the machine list ran *before* the lock and deadlocked with a delete (`…/integration_OFF_failure_2.txt`). The whole upload, validation included, now runs inside the locked transaction (`0389103`); the suite then passed 3 times with RCSI off and once with RCSI on, followed by the clean-clone run in TEST_EVIDENCE §19. |
| S8 | **High (found by us while testing S4)** | `db/10` refused **every machine code with a hyphen** (`GDC-05`): in `[^A-Za-z0-9 ._/-]`, SQL Server read `/-]` as a range. `db/08` had the same pattern, giving false "may not be able to sign in" warnings for hyphenated usernames. | Hyphen moved to the start of both character classes. | checked on SQL Server 2022 (`NEWM-1` accepted; `a,b` still refused) |

### Astra third recheck at `2be0c24`

Astra closed findings 2, 5 and 7 (5 for the reported case), partly closed 1, 3, 4 and 6, and reproduced seven remaining defects. It found no defect in the SQL character-class fixes or the application lock. Each defect was checked against the code and fixed:

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| T1 | **High** | **Overlapping attempts:** a late certificate failure of attempt 1 released the id after a newer attempt 2 (same id) had been stored with its answer lost, so re-entry stored the rejection twice. | The store counts each id's **open attempts**, and "may have been delivered" is a **persisted, sticky** mark on the save. A failed attempt lets the id go only when no other attempt is open and none may have been delivered. | unit test `A_late_certificate_failure_cannot_erase_a_newer_attempt_…` (fails with the guard disabled) |
| T2 | **High** | The in-memory **session-expiry draft** had no server: after switching to B with the same numeric user id, B resumed A's save and stored it there. | The draft is bound to the server it was made on. It is only resumed there and kept for it otherwise. | unit test `A_session_expiry_draft_is_only_resumed_on_its_own_server` (fails with the guard disabled) |
| T3 | **High** | Records written by `c97df79` carry a **lowercased path**: `/Line` missed them (duplicate) and `/line` accepted them (wrong deployment). | The saved state is **versioned** (format 3). Records of older formats whose server has a path are treated as **origin unknown** (confirmed by the server or the inspector before use); host-only records stay. | unit tests `Records_of_the_c97df79_format_…`, `The_current_format_is_versioned_…` (fail with the guard disabled) |
| T4 | **High** | On Android, MAUI Preferences commit with `apply()`, which returns **before** the data is on disk and cannot report a failure, so a save could be sent without a recoverable id. | Unanswered saves are stored in a **file**: written to a temporary copy, flushed to the device (`fsync`), then atomically replaced. Any failure is reported and nothing is sent. The old Preferences value is migrated on the next write. | unit tests `DurableFileStorageTests` (failed write → `SetPending` false → nothing sent). **Not yet run on a phone.** |
| T5 | Medium | A machine whose first audit record is an **old-format** bulk-loader change (no before-state) was assumed to have been in its new state already, which could make an incomplete shift look complete. | An unknown earlier state is assumed **active**, so a missing count shows as missing, and such days are flagged (`rosterUncertain`; the dashboard says "machine list partly uncertain"). A verified historical roster from RJWL is still the way to remove the uncertainty (runbook). | integration test `An_unknown_earlier_state_is_assumed_active_and_flagged_…` (fails with the old rule) |
| T6 | Medium | An explicit 0 for **today** was labelled "No production counts received yet" (completed-day completeness is 0/0 today). | `countRows` (count rows in the whole selection, today included) decides that message. | integration test (same) and browser check |
| T7 | Medium | After a failed refresh, the dashboard restored dates **typed during an earlier load** into the controls and share link, under that earlier load's numbers. | The selection is captured when a load starts and restored as requested. | browser check |
| — | Notes, not changed | Astra's lock notes: ordinary SQL waits remain (a machine deletion can briefly block a save on the same machine; with RCSI off a report can wait for an upload to commit). The optional `db/14` feed writes counts outside the application lock (its template already asks for deadlock retry). | Documented in the runbook. Before plant use, repeat the upload/delete concurrency check on a SQL copy with the `db/15` login and the plant's actual isolation setting (pilot gate). | — |

### Astra fourth recheck at `fc01691`

Astra closed findings 5 and 6, partly closed 1, 2, 3, 4 and 7, and reproduced seven remaining defects. Each was checked against the code and fixed:

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| F1 | **High** | A delayed **retryable `409`** of attempt 1 settled the id after attempt 2 had stored it with its answer lost; re-entry stored twice. Also, after a restart with an attempt outstanding, a refused retry released the id. | Only **stored** settles an id (success, replay, or "payload mismatch", which means an entry with this id exists). Any refusal ends only its own attempt. Saves loaded after a restart are marked "may have been delivered". While an id is protected, the form keeps it (a repeat is replayed; the lookup settles it). | unit tests `A_late_retryable_409_…`, `A_save_loaded_after_a_restart_…` (fail with the guards disabled); 2 older tests updated to the stricter rule |
| F2 | **High** | A failed write while recording a lost answer was **rolled back** in memory, so a later certificate failure released the id. | An outcome that cannot be written stays in memory (stronger protection) and is written with the next change; it is never rolled back. A release that cannot be written keeps the save. | unit test `A_failed_write_of_a_lost_answer_…` (fails with the guard disabled) |
| F3 | **High** | A **late 401** arriving after a server switch put A's draft on B; switching back cleared A's only draft. | The draft takes the server its request was **sent** to. Drafts are kept per server and no longer cleared on a server switch. | unit test `A_late_401_after_a_server_switch_…` (fails with the guard disabled) |
| F4 | **High** | A `918600a` record rewritten by `c97df79` while B was configured carried **B's host**, and was trusted. | **Every** record of an older format (no version) is origin-unknown, host-only included. | unit test (theory updated) |
| F5 | **High** | An **unreadable** recovery file at startup was treated as empty, and the next write overwrote it. | A file that exists but cannot be read or parsed blocks sending ("could not be read; nothing is sent until they can") and is never overwritten. Loading is retried on every send and lookup. | unit test `An_unreadable_recovery_file_blocks_sending_and_is_never_overwritten` (fails with the guard disabled) |
| F6 | **High** | Power-loss gap: the rename was not durable because the directory was not flushed. | After the atomic rename, the parent directory is `fsync`'d (libc `open` + `fsync`); a failure is reported like any other write failure. | strace on Linux: file `fsync` → `rename` → directory `open` → `fsync`; **power loss and the phone not tested** |
| F7 | Medium | With the dashboard **calendar** refresh held open, a date typed after pressing Show reached the request and the link. | The selection is captured before anything is awaited. The calendar rollover, the requests, the link and the restore all use it. | browser check (calendar held 1.5 s; request and link kept 2026-11-27; a range following "today" still moves on) |

### Astra fifth recheck at `a771f9d`

Astra closed findings 1, 2 and 3. It closed 6 in code; Android device verification is outstanding. It partly closed 4, 5 and 7, and reproduced five remaining defects. Each was checked against the code and fixed:

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| V1 | **High** | The recovery file became readable **while a form was open**: the next Save loaded the old (committed) id but still sent the form's fresh id, so the rejection was stored twice. | Before every send, another unsettled save of the same machine is **settled first** (lookup). Recorded: nothing is sent and the typed copy is cleared. Not recorded: its details and id replace the form's. | unit test `Recovery_that_becomes_readable_while_the_form_is_open_…` (fails with the guard disabled) |
| V2 | **High** | An inaccessible **folder** made `File.Exists` return false, so the store loaded as empty. | The file is opened directly: only "not found" means no saved state; access and I/O errors block sending. | unit test `A_path_that_cannot_be_reached_is_not_an_empty_store` (fails with `File.Exists`) |
| V3 | **High** | A **format-3** file could carry a host assigned by an older migration (`918600a` → `c97df79` → `fc01691`), and it was trusted. | Format **4**: the server is trusted only when this version wrote it at send time or the inspector confirmed it. Every older record goes through receipt lookup or confirmation. | unit test `A_format_3_record_is_not_trusted_for_its_host` (fails when format 3 is trusted) |
| V4 | **High** | When the lookup **found** a legacy save but writing the origin claim failed, the form dropped the id and allowed re-entry. | A receipt is handled **before** any claim (no claim needed). If a claim for an unrecorded save cannot be written, the **original** id and details stay on the form. | unit tests `A_receipt_is_handled_even_when_the_phone_cannot_store_anything` (fails with the old order), `A_confirmation_that_cannot_be_stored_keeps_the_original_id` |
| V5 | Medium | Two Show presses whose calendar refreshes finished in **reverse order** displayed the older selection. | The load is numbered **before** its first wait; a superseded load returns before touching the calendar display, the link or the report. | browser check (the latest Show wins: request, entries, controls and link) |

### Astra sixth recheck at `0ba2094`

Astra closed V2, V3 (server attribution) and V4. It found V1 and V5 only **partly** closed: the closure rows above overstated them. The checked-in browser check did not return distinct calendar days, so it could not catch the rollback. Astra reproduced four defects. Each was checked against the code and fixed:

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| W1 | **High** | V1 was incomplete. Save read the store twice: the "other pending save" check and the recording of the outgoing save. A read that failed on the first and succeeded on the second admitted a fresh id for a stored rejection, which was then stored **twice**. | `EntryDraftStore.BeginSend`: **one** store step reads the saved state, checks for another pending save of the machine and records the outgoing save. A read failure stops that press of Save. | unit test `A_read_failure_during_Save_stops_that_press_and_cannot_admit_a_fresh_id` (fails when the read failure is ignored) |
| W2 | **High** | Settling another pending save at Save **erased a different rejection** typed on the form: a receipt cleared it, and "not recorded" replaced it. | The typed entry is never changed without the inspector's choice. They are asked whether it is a **different** rejection: if so, it is sent and the other save stays pending (or is settled if recorded). If it is the same rejection, the form may be discarded (recorded) or the earlier save put back with its own id. **Keep editing** or a dismissed dialog changes and sends nothing. | unit tests `A_different_rejection_typed_on_the_form_is_kept_…`, `A_different_rejection_is_sent_and_the_unrecorded_save_stays_pending`, `A_dismissed_choice_changes_nothing_and_sends_nothing` |
| W3 | **High** | Declining a migrated save's origin was not remembered: every Save on server B asked again, and B's own entries were **blocked**. | `DeclineOrigin` records, per pending id, the servers it does not belong to (persisted). It is not offered there again, and B's entry is sent. The save stays origin-unknown for reconciliation on its own server. | unit test `A_declined_origin_lets_the_second_servers_own_entry_through_…` (fails when the decline is not remembered) |
| W4 | Medium | V5 was incomplete: an older calendar answer still rolled back the production day, the shift and the date limit (for example 30 Nov / A back to 29 Nov / C). | Every calendar read is numbered when it starts, and only the newest may change the calendar, the limits or the status line. Cache v11. | browser check `astra7.js`: distinct days in reverse order; fails on `0ba2094`, passes now |

### Astra seventh recheck at `7eb28a5`

Astra closed W1, W3 (for an explicit decline) and W4 (for the reported case). It found W2 only **partly** closed: the closure row overstated what a dismissed dialog guarantees. Dismissing the legacy-origin prompt still counted as "another server". Astra reproduced five defects. Each was checked against the code and fixed:

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| X1 | **High** | Dismissing the legacy-origin prompt counted as "another server": a fresh id was sent for a rejection that was already stored, and the original was no longer offered. | Three separate outcomes. **This server**, or **another server** (only after an explicit second Yes); anything else, including a dismissed dialog, is **Cancel**: nothing is sent, nothing is declined, and Save asks again. When the form opens, Cancel leaves the form on a fresh id. | unit test `Dismissing_the_legacy_origin_prompt_sends_nothing_and_keeps_the_earlier_save` (fails when a dismissal means "another server") |
| X2 | **High** | A delayed lookup could send the entry to **another server** under **another inspector** (sign-in and server changed while the inspector was being asked). | Save stays bound to the inspector, server and open form it started with, checked after every wait. If any of them changes, nothing is sent and the entry is kept for that inspector and server (resumed there). | unit test `A_sign_in_or_server_change_during_the_check_sends_nothing_and_keeps_the_entry` (fails without the check) |
| X3 | **High** | The quantity stored on the phone (23, edited during the lookup) differed from the quantity **posted** (17). | One payload is built after the last choice. The same payload is stored on the phone and posted (id, phenomenon, quantity, remarks). | unit test `The_quantity_stored_on_the_phone_is_the_quantity_posted` (fails when the request uses the earlier value) |
| X4 | **High** | A "different rejection" decision survived **Clear**, so re-entering the stored rejection skipped the lookup and stored it twice. | The decision belongs to the entry it was made for (its submission id) and is cleared by Clear or any new id. | unit test `A_different_rejection_decision_does_not_survive_Clear` (fails with the decision kept) |
| X5 | Medium | An older quick-range click (calendar read held) replaced a newer **Show** report (controls, link and totals). | Every request for a new view (Show, quick range, link) is numbered when it is made; a superseded quick range changes nothing. Cache v12. | browser check `astra8.js` (fails on `7eb28a5`: 23–29 Nov replaced 23–27 Nov) |

**November workbook (Astra):**
* The workbook's overall rate divides CR + MR + CRAM by **GDC production alone**, whereas the app adds the production counts of all selected shops. These are different measures; which is official must be agreed with the plant (decision #13).
* `Rej. Trends` C46:C58 (1–13 Nov) add the machine-setting rejections (`+S`) to CR, and C59 onward do not. To be confirmed with the plant.
* Both points are shown on the November dashboard.

### Astra eighth recheck at `3126764`

Astra closed X1 and X3, X4 for Clear, and X5 for Show. It found X2 only **partly** closed. The closure row ("checked after every wait; the entry is kept") was broader than the code: a form left and shown again counted as valid, a follow-up dialog could still act after another inspector signed in, and a kept draft could be erased. Astra reproduced five defects. Each was checked against the code and fixed:

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| Y1 | **High** | A receipt found during Save was **settled before the inspector answered**. An interruption then left the typed copy on a fresh id with nothing pending, and the next Save stored the rejection twice. | The receipt is settled only on an explicit choice ("different" or "discard"). "Keep editing", a dismissal or an interruption leaves it pending, so the next Save asks again. | unit test `An_interrupted_question_about_a_receipt_cannot_lead_to_a_duplicate` (fails when settled first) |
| Y2 | **High** | After another inspector took over, a follow-up dialog ("Use the earlier save?") was **shown to them** and could replace the first inspector's entry. Leaving and returning to the form let the old Save continue. | Each Save holds an operation token, ended by leaving the form (even if it is shown again), and the **sign-in itself** (not just a user id). Both are checked before and after **every** dialog and before any change or send. | unit tests `No_further_question_or_change_after_another_inspector_takes_over`, `Leaving_and_returning_during_the_lookup_ends_that_Save` (fail without the checks) |
| Y3 | **High** | Another inspector opening the machine **erased** a kept draft (`Peek` deleted drafts of other users). | Drafts are kept per server, inspector and machine. Looking up one inspector's draft never removes another's. | unit test `Another_inspector_opening_the_machine_does_not_erase_a_kept_draft`; updated `A_different_user_signing_in_…` |
| Y4 | **High** | Editing a refused entry **back to the stored rejection** without Clear reused the "different rejection" decision and duplicated it. | The decision is bound to the id **and** the details the inspector confirmed. Any edit drops it. | unit test `Editing_a_refused_entry_back_to_the_stored_one_asks_again` (fails when bound to the id only) |
| Y5 | Medium | An older quick range replaced a newer **chart-day** selection. | Every new view (any `load()`: Show, chart day, chip, link) advances the view sequence. Cache v13. | browser check `astra9.js` (fails on `3126764`: 23–29 Nov replaced 23 Nov) |

### Complete Fable review at `1f6ddd6`

An independent read of the whole app (mobile save safety, server, dashboard, docs). Each mobile finding came with a probe test that failed on `1f6ddd6`; the probes are kept as tests in `FableReview7Tests.cs`. The server and dashboard were reviewed by reading; nothing serious was found there. Closure row Y2 ("every dialog") was broader than the code: Start new and Clear were not covered. They are now.

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| F1 | **High** | Opening the form **adopted the unconfirmed id** of an origin-unknown save before anything was settled. An interrupted origin question left that id on a blank form; the next new rejection was posted under it, and the earlier save was rebound to this server and lost. | The pending id is put on the form only by the reconcile branches that show it; until then the form keeps a fresh id. As a second barrier, `BeginSend` never overwrites or rebinds an unsettled save bound to another server or an unconfirmed origin: the form moves to a fresh id and the earlier save is asked about. | `An_interrupted_origin_question_never_leaves_the_unconfirmed_id_on_the_form` |
| F2 | **High** | A "kept for later" copy **outlived its own successful save**. It came back as "session expired" with the stored id, so the next identical rejection was replayed as "already saved" and never stored. | A kept copy is removed when its id is recorded for sending or settled. A copy whose id was answered is discarded on restore. When only the visit ended (the same inspector is still on the form), no copy is kept. Kept copies have their own wording. | `A_kept_copy_does_not_outlive_its_own_save` |
| F3 | Medium | One inspector's **sign-out** erased every inspector's kept entry on the server. | Sign-out clears only the signed-in inspector's drafts (`Clear(userId)`). | `One_inspectors_sign_out_keeps_another_inspectors_kept_entry` |
| F4 | Medium | **Start a new rejection?** was not bound to the visit or sign-in: an answer given after another inspector took over abandoned the first inspector's save. | Start new (and Clear) act only for the same visit, sign-in, server and save that was asked about. | `Start_new_answered_after_another_inspector_took_over_abandons_nothing` |
| F5 | Medium/Low | An unsettled save was only ever offered on **its own machine**; nobody was told about it otherwise. | Home shows the signed-in inspector's unsettled saves and kept entries on this server. | `Home_tells_the_inspector_about_unsettled_saves_and_kept_entries` |
| F6 | Low | The user guide still described the old one-step "No"; the dashboard's history step could leak to the next load when a load was superseded, and its chips read the live fields. | Guide updated (and it says a rejection cannot be saved on that machine until the question is answered). The history step is taken when the load starts. Chips describe the selection being shown. Cache v14. | dashboard browser checks `astra4.js` to `astra9.js` still pass |

Not changed: an inspector who cannot say where an origin-unknown save was made cannot save on that machine (only Cancel). This is deliberate: guessing could store a rejection twice or on the wrong server. The guide tells them to ask a supervisor.

### Astra ninth recheck at `fd0158e`, and the save and recovery redesign

Astra reproduced eight defects (six High or Medium on the mobile app, one Medium on Home, one Medium on the dashboard). Each one crossed a boundary the earlier fixes had closed only on some paths. This round does not add another per-path check. It implements the redesign in `docs/design/MOBILE_RECOVERY_REDESIGN.md`. Every async result has a durable effect, and it changes the screen only if the same sign-in, server and visit still hold. The form is read-only while an earlier save is checked. Receipts and decisions are stored records, not form fields. Notices go only to their owner.

A randomized interleaving simulator (`MobileRecoverySimulatorTests`) drives the real view models, store and HTTP client. It uses a fake server, fake storage and a truthful (or dismissing) inspector. Each run is 40 random steps: type, re-type a copy, Save, lookup and POST answers (ok, lost, 503, 429), dialogs, leave and return, hand-over (through the sign-in screen or not), server switch, a second form, and process kill with an unreadable file. After every step it checks four invariants:
* I1: no rejection is stored twice;
* I2: each stored rejection is on its intended server, under its owner;
* I3: no receipt alert reaches another inspector;
* I4: once the network heals, every rejection confirmed by Save is stored or still kept.

During this round the simulator found eight more defects, listed as S1–S8 below. All are fixed. Seeds 1–2,400 now pass (`RJ_SIM_RUNS`, `RJ_SIM_FIRST` and `RJ_SIM_VERBOSE` replay a run).

| # | Severity | Finding | Fix | Evidence |
|---|---|---|---|---|
| Z1 | **High** | A lookup started **when opening** the form carried a rejection across a hand-over: shown to inspector 4 on server B, and posted there. | The opening check is bound to its visit, sign-in and server, all captured before the lookup. A late result is recorded durably (a found receipt), but nothing is shown and the form cannot send it. The check runs again when its owner is back, and only for its owner (`OwnedNow`). | `An_opening_lookup_that_returns_after_a_hand_over_shows_nothing_and_cannot_be_sent`; simulator seed 90 (I2) |
| Z2 | **High** | Typing during the opening lookup could **duplicate A** (receipt arrived, typed copy sent) or **replace B** with A. | The form is **read-only** while an earlier save is checked ("Checking an earlier save on this machine…"). Setters ignore input; only the form's own recovery steps change the fields. | `The_form_is_read_only_while_an_earlier_save_is_checked` |
| Z3 | **High** | Settling A on one form removed the protection for a copy still open on another form, and an edit back to A after a retryable refusal was not asked about. | Receipts are durable records (24 h, per server, owner and machine), matched by payload at Save on any form ("Already recorded as #N: Different, save it / No"). "Different" decisions are stored with the payload hash they were made for. | `A_copy_on_another_form_is_asked_about_after_the_first_form_settles_the_receipt`, `A_refused_different_entry_edited_back_to_a_recorded_one_is_asked_about` |
| Z4 | **High** | A **hidden** form consumed the owner's only kept draft when its phenomenon list arrived late. | A draft is restored (and removed from the store) only on its owner's **visible** form. | `A_hidden_form_does_not_consume_another_inspectors_kept_entry` |
| Z5 | **High** | A sign-out prompt answered after a hand-over signed out the **next** inspector and deleted their draft. | Sign-out is bound to the sign-in that opened the prompt. If it changed, the answer does nothing. | `A_sign_out_prompt_answered_after_a_hand_over_does_nothing` |
| Z6 | Medium | A late *Entry saved* alert was shown to the next inspector. | The receipt is recorded in the background. If the sign-in changed, it becomes a notice on its **owner's** Home; the screen and navigation are untouched. A refusal answered after a hand-over goes to the owner the same way. | `A_late_receipt_goes_to_its_owner_and_is_not_shown_to_the_next_inspector`; simulator invariant I3 |
| Z7 | Medium | Home showed nothing when the saved state could not be read, which looks like an empty queue. | Home says **"Could not check saved entries"** when the store cannot be read (re-tried on each visit). | `Home_says_when_the_saved_entries_cannot_be_checked` |
| Z8 | Medium | Returning to the dashboard tab cancelled a deliberate range selection. | A background refresh (tab shown again, network back) never supersedes a view the user asked for, and skips while one is outstanding. Cache v15. | browser check `docs/evidence/redesign/astra10.js` |
| S1 | **High** | An unanswered save was **overwritten** when other details were saved under the same id (the form keeps the id while the outcome is unknown). The first rejection was lost. | `BeginSend` never replaces an unsettled save with **different** details. The form moves to a fresh id, and the earlier save is asked about. | simulator seed 1 (I4) |
| S2 | **High** | A certain failure (503, 429, 401, certificate) **forgot** the confirmed rejection, so leaving the form lost it. | The guarantee starts at Save: such an attempt keeps the record until the server has it or its owner discards it. Only a permanent refusal by the entry endpoint (validation, inactive phenomenon or machine) lets a first attempt go, and the form shows why. | simulator seed 10 (I4); `Answers_not_from_the_entry_endpoint_…` updated |
| S3 | **High** | A payload-mismatch answer settled the old id and dropped the details just confirmed. | The details are kept under the new id (`Rekey`). | `A_reused_id_with_other_details_…` updated |
| S4 | **High** | A form handed to another inspector **while its save was on its way** accepted their typing, which was then kept as the first inspector's entry. | Such a form is read-only ("Finishing the previous inspector's save…") until that save ends. It is then rebound to the current inspector. Saving or showing a form whose sign-in changed first rebinds it, keeping the earlier inspector's typing as their own kept entry. | simulator seeds 3 and 20 (I2) |
| S5 | **High** | A form reused the id of a **stored** rejection for new details typed after the save, so the server refused them as a mismatch, and a lookup then marked them stored. | The id is bound to the details it was stored with. Other details get a fresh id at Save; the same details keep it (a safe replay). | simulator seed 122 (I4) |
| S6 | **High** | A copy typed on a second form while the first form's save was on its way was stored twice when that save succeeded. | A save that another form has seen while it was unsettled keeps its receipt even when its answer was certain, so the copy is asked about. | simulator seed 498 (I1) |
| S7 | Medium | A deferred opening check could later run under the next inspector. | A deferred check is kept and run only for its own inspector and server. | simulator seed 90 (I2) |
| S8 | **High** | A second form that had shown a save while it was on its way kept that save's id. After the first form stored it, the second form reused the id for a **different** rejection; a lookup then counted that rejection as stored. | The store remembers the details each stored id was saved with (and receipts keep them after a restart). An id is never reused for other details; the form moves to a fresh id. | simulator seed 2043 (I4) |

**Handset rule (redesign §3.6).** The server address cannot be changed while saves on this phone have not reached the current server. Only an administrator can override this, after a confirmation, and the saves stay kept for their server (`The_server_cannot_be_changed_by_an_inspector_…`, `An_administrator_can_change_the_server_…`). The rule "one inspector at a time" is enforced by the rebind above. The rule "one form per machine" is enforced in effect: a second form shows the same unsettled save (its opening check), and receipts and decisions are shared through the store.

**Server safety net (redesign §4, observation mode).** `GET /api/reports/possible-duplicates` (supervisor or administrator; same filters as the other reports) lists pairs of non-reversed entries with the same shop, inspector, machine, phenomenon and quantity saved within 10 minutes under different submission ids. It blocks nothing and is computed when read, so the save path is unchanged: there is no new table to deploy in the three entry databases and no extra write that could fail during a save. Unit tests: `PossibleDuplicateTests`. Integration test: `Possible_duplicates_lists_two_matching_entries_within_ten_minutes_only`.

**Documentation correction (Astra).** Section 25 said four older tests were updated; the diff changed **two** test methods and added ten.

### Astra tenth recheck at `aeec89f`

Astra closed Z4 and Z7, found Z1–Z3, Z5, Z6 and Z8 only partly closed, and reproduced six further blockers, all with synthetic probes that the 253 unit tests and 2,560 simulator seeds did not catch. Astra also showed **why** the simulator missed them:
* every genuine rejection had a unique tag and quantity 2;
* a rejection was only tracked once it appeared in the store;
* the visible screen was not checked.

Every reproduction now has a regression test in `MobileTenthRecheckTests.cs`. Each of the 14 tests **fails on `aeec89f`** (its app code with the new tests: `docs/evidence/tenth-recheck/tests_on_aeec89f.txt`) and passes now.

| # | Severity | Finding | Fix | Test |
|---|---|---|---|---|
| Z1 | **High** | A receipt found for an origin-unknown save after a server switch was filed under the **new** server. | The opening check records a receipt under the server its lookup was **sent** to. | `Z1_a_receipt_found_by_a_lookup_is_filed_under_the_server_the_lookup_was_sent_to` |
| Z2 | **High** | The answer for an earlier visit unlocked the form during the current visit's check; typing B was then silently replaced with A. | The read-only gate is a **count**: only the check that locked the form can unlock it. A stale answer re-runs the check for the visit on screen. A check never replaces details the inspector typed: it leaves them and asks at Save. | `Z2_an_answer_for_an_earlier_visit_does_not_unlock_the_form_and_typing_is_never_replaced` |
| Z3 | **High** | A copy typed as `03` was a different payload from `3`. A copy held for 25 hours outlived its 24-hour receipt. | Details are compared **as the server compares them**: the integer posted, and the trimmed remarks, case-sensitive. Receipts are kept for 14 days, and beyond that while the owner still has an unsettled save or kept copy on that machine (at most 2,000). | `Z3_a_copy_typed_as_03_is_asked_about_like_3`, `Z3_a_receipt_is_kept_past_its_window_while_a_copy_of_it_is_still_kept_on_the_phone` |
| Z5 | **High** | A sign-out prompt, or an administrator's "Change server anyway?", answered after **leaving Settings** still acted. | Settings prompts and the connection-test result are bound to the Settings **visit**, sign-in and server. | `Z5_a_sign_out_or_server_override_answered_after_leaving_Settings_does_nothing` |
| Z6 | **High** | A reused Home showed 42's notice to 4. A reused form showed 42's quantity and remarks to 4 while 42's save was on its way. | Home clears its notice whenever another sign-in is current. A form shown to a new inspector during the previous inspector's save is cleared **at once**. Their typing is kept as their own entry, and the form stays read-only until that save ends; the save no longer touches the form. | `Z6_Home_clears_a_notice_when_another_inspector_is_signed_in`, `Z6_B1_…` |
| Z8 | Medium | A background refresh during a held **Show** requested and committed dates that were typed but not shown. | A background refresh is skipped while **any** user-requested load is unfinished, and it reloads the selection **on screen**, never the typed fields. Cache v16. | browser check `docs/evidence/tenth-recheck/astra11.js` (fails on `aeec89f`, passes now); `astra10.js` still passes |
| B1 | **High** | A success answered after a hand-over left a Home notice but **no receipt**. Re-entering A after a restart stored it twice. | When the visit that pressed Save cannot acknowledge the success, the receipt is **always** recorded, together with the settlement. | `Z6_B1_a_form_handed_over_during_a_save_hides_the_details_and_the_receipt_protects_a_later_copy` |
| B2 | **High** | B, saved while the app asked about A, existed **only in memory**. A restart lost it. | Kept entries are now **written to the phone** (they used to be in memory only). B is written when Save is pressed, before any lookup or question. If that write fails, nothing is asked or sent and the inspector is told. | `B2_a_Save_waiting_for_a_question_is_already_kept_on_the_phone` |
| B3 | **High** | A failed write after a payload mismatch lost the confirmed details. A change of case in the remarks overwrote an unsettled save. | Settling the old id and keeping the details under a new id is **one write**. If that write fails, both stay in memory and the inspector is told. Case-sensitive comparison (as above). | `B3_a_payload_mismatch_whose_write_fails_keeps_the_confirmed_details`, `B3_a_change_of_case_in_the_remarks_never_overwrites_an_unsettled_save` |
| B4 | **High** | **Start a new rejection** dropped a confirmed save that the server never stored. A permanent refusal after a hand-over told the owner the entry "is kept" when it was not. | Start new keeps the earlier save: the new rejection gets a fresh id, and the earlier save stays on Home and is asked about at Save. Owner notices are built from what is **actually** kept ("was NOT saved… It was not kept" when it is gone). | `Start_a_new_rejection_gives_a_new_id_and_keeps_the_earlier_unknown_save`, `B4_a_permanent_refusal_after_a_hand_over_tells_the_owner_it_was_not_kept` |
| B5 | **High** | Late work acted on a **different visit**: a confirmation page after leave-and-return, a Back after `machine_inactive`, an old Home shop choice navigating the next inspector. | After every wait, and immediately before any navigation or alert, the initiating sign-in, server and visit are checked. A late success goes to the form on screen as a notice, or to the owner's Home; it never navigates. The same check covers the Home shop list and the Settings test result. | `B5_a_save_answered_after_leaving_and_returning_does_not_navigate_the_new_visit`, `B5_a_shop_chosen_on_Home_before_a_hand_over_does_not_navigate_the_next_inspector`, updated `A_save_answered_after_leaving_the_form_goes_to_Home_…` |
| B6 | Medium | An origin-unknown save (older app version) did not block an inspector's server change. | Origin-unknown saves not declined for the current server count as unresolved. | `B6_a_save_from_before_the_update_blocks_an_inspectors_server_change` |
| R1 | Medium | The possible-duplicates report missed pairs across the production-day or shift change (05:59 / 06:01). | Each pair is anchored on its **later** entry. The day before and every shift are read for its predecessor, so a pair is listed once, on the later day and shift. | integration test `A_pair_across_the_production_day_change_is_listed_on_the_later_day` |

**Simulator, rebuilt after Astra's analysis** (`MobileRecoverySimulatorTests`):
* every rejection has an **identity** independent of its details, and *twins* (genuinely different rejections with identical details) are generated;
* every **Save press** is recorded on its own;
* the fake server compares the **full payload**;
* quantities vary, and copies are sometimes typed as `03`;
* phenomenon lists are slow or fail;
* phone **writes fail**;
* after every step it checks what the current inspector can see: forms (I5) and Home notices (I3).

It runs the real HTTP client, which takes the address and token **at send time**, as the app does.

During this round it found four more defects, all fixed:
* **S9 (High):** putting a kept entry back on screen deleted it from the phone, so a second restart lost it. Kept entries now stay until they are recorded for sending, stored, or cleared.
* **S10 (High):** one kept slot per machine let a later copy overwrite a Save-pressed one. Copies are now keyed by save id too, and an empty form is never kept.
* **S11 (High):** typing over a restored copy replaced it under its id. A copy is never overwritten or removed by other details. The new details get a fresh id. A copy whose id the server stored with other details is restored under a fresh id instead of being discarded; stored details are now persisted with the answered id.

* **S12 (High):** a save that succeeded after its visit (or the sign-in) changed cleared the form but kept the stored id while the save was still finishing. A genuinely new rejection with identical details was then sent under that id and counted as a replay. The stored id now always leaves the form, so that rejection is asked about through its receipt. Receipts kept past the window (Z3) also match copies, because retention alone decides how long a receipt protects them.

The simulator also models the confirmation page: after a save confirmed on its own visit, the inspector returns to the form ("Record another"), which the app clears.

**Not changed (RJWL to decide):** the possible-duplicates report is computed when read. A durable history of what supervisors reviewed and confirmed would need a stored review decision; that is a product decision for the observation period.

### Astra eleventh recheck at `bd09dd3`

Astra independently passed the 267 unit tests and seeds 1–2,400, and still reproduced eight high findings with synthetic probes: a second POST under the next inspector's token, two genuine Save-pressed rejections collapsing into one, and a restart turning a different server row into apparent confirmation of an unsent rejection. Every reproduction now has a regression test in `MobileEleventhRecheckTests.cs` (or the named file) and passes.

| # | Severity | Finding | Fix | Test |
|---|---|---|---|---|
| H1 | **High** | A form reused through a new Shell query kept the previous inspector's fields; Save posted them under the **new** inspector's token. | `OnNavigatedToAsync` releases the previous binding **before** taking the new one: the previous inspector's typing is kept as their own entry, the fields are cleared, and a save still on its way is marked as another visit's. | `H1_a_form_reused_through_a_new_query_never_posts_the_previous_inspectors_rejection` |
| H2 | **High** | Two genuine rejections with identical details, both Save-pressed, collapsed into one: kept copies were removed **by matching details** across ids. | Kept copies are removed only by **exact id** (and the hash of the details sent under it). A copy that moves to another id is moved explicitly (`MoveKeptCopy`). Equal details never prove two wheels are one rejection. | `H2_two_identical_genuine_rejections_kept_on_the_phone_never_collapse_into_one` |
| H3 | **High** | Sign-out deleted a Save-pressed entry kept on the phone; a kept-only Save did not block an inspector's server change. | Kept entries carry a **Pressed** flag. Sign-out clears only convenience drafts; Save-pressed entries stay and count as unresolved for the server-change rule. | `H3_sign_out_keeps_a_Save_pressed_entry_and_it_blocks_an_inspectors_server_change` |
| H4 | **High** | After a failed rekey write and a restart, the opening lookup found a **different** row (quantity 2) under the id and settled the unsent rejection (quantity 17) with its own hash. A successful rekey left the answered id without a stored hash. | A lookup is compared on the **full payload** (`HashOf(entry)` against the hash of what was sent). A mismatch keeps the details under a fresh id in the same write (`SettleAndRekey`, which also stores a `!`-marked hash for the old id). Stored hashes are persisted with answered ids. | `H4_a_lookup_finding_another_entry_under_the_id_never_settles_the_unsent_rejection`, `H4_a_copy_under_an_id_settled_by_a_payload_mismatch_is_restored_as_its_own_entry` |
| H5 | **High** | Settlement and its receipt were two writes; restarting between them duplicated A. A second completion for the same id deleted a different-details copy. | **One write** (`SettleStored`) removes the pending record, records the stored hash, removes only copies with that id **and** hash, adds the receipt and any owner notice. A repeated completion changes nothing else. | `H5_settlement_and_its_receipt_are_never_written_apart`, `H5_a_second_completion_for_the_same_id_changes_nothing_else` |
| H6 | **High** | A receipt written by PR #4 (hash of `03`, lower-cased remarks) no longer matched after the upgrade. | Receipts are **versioned** (`V = 2`). Older receipts are matched by the PR #4 rule (`LegacyMatch`: posted integer, remarks compared ignoring case), so a re-entry is asked about. | `H6_a_receipt_written_by_PR_4_still_protects_its_copy_after_the_upgrade` |
| H7 | **High** | At 15 days, an unrelated write trimmed the receipt of a copy open on screen. | Receipts are aged out **only when the phone's file is loaded** (start-up), never while the app runs; count trimming keeps the newest 2,000. | `Z3_a_receipt_is_not_aged_out_while_the_app_runs_so_an_open_copy_stays_protected` |
| H8 | **High** | A confirmation page that failed to open left the stored id on an enabled form; an identical genuine repeat was then a replay. | The receipt is recorded and the stored id retired **before** navigation; if navigation fails the form gets a fresh id and an error. A repeat is asked about. | `H8_a_confirmation_page_that_fails_to_open_cannot_swallow_a_genuine_repeat` |
| M1 | Medium | Late work changed a later visit: a late success cleared the new visit's selection, a phenomenon refusal re-showed its error after hand-over, an older Home shop list replaced a newer one, and a **Signed out** alert dismissed after another sign-in navigated that inspector. | A late success only records (receipt or notice) and never touches the form; the refusal error is shown only to the visit that sent it; Home loads are sequenced; the Settings sign-out alert re-checks the sign-in after it is dismissed. | `M1_*` (3 tests) |
| M2 | Medium | A refusal notice said "It was not kept" when the draft had been kept on hand-over and reappearance. | The notice is built from both pending records **and** kept entries. | `M2_a_refusal_notice_says_kept_when_the_entry_was_kept_on_hand_over` |
| M3 | Medium | Test connection gave no result on a fresh handset (empty saved address). | Equal trimmed addresses, including empty ones, are the same binding. | `M3_test_connection_on_a_fresh_handset_shows_its_result` |
| #10 | Medium | With a known pending record, the form accepted search text while the phenomenon list was slow. | The read-only gate starts at the **first** load when recovery is already known; the search box is gated too. | `R10_a_slow_phenomenon_list_keeps_the_form_read_only_when_an_earlier_save_is_known` |
| Z8 | Medium | After a failed first load, a reconnect requested and committed dates typed but not shown. | Background loads use the **last explicitly requested** selection when nothing has been shown yet. Cache v17. | browser check `docs/evidence/eleventh-recheck/astra12.js` (fails on `bd09dd3`, passes now) |
| R1 | Medium | A correction **replacement** (today's creation time, last week's production date) could be missed as a predecessor. | Replacements are excluded from the possible-duplicates report: they restate an entry already reviewed through the correction. | `PossibleDuplicateTests` (replacement case) |

**Simulator, upgraded after Astra's four limits** (`MobileRecoverySimulatorTests`):
* twins are generated **while the original is still pending or kept**, and I4 credits a kept copy only by its **identity** (save id), never by remarks;
* the fake server derives the user from the **bearer token** and the server from the **request host**, and stores the full posted payload (phenomenon, quantity, remarks);
* the storage-error exemption applies only to a new "could not store" message **after the latest press** of that rejection; a later press reinstates the obligation;
* it kills the app **between writes** (storage freezes after 1–2 writes; the next step is the restart), drives the real **Settings sign-out**, and fails the confirmation-page navigation.

During this round it found three more defects, all fixed:
* **S13 (High):** restoring a kept copy under a fresh id left its record under the old id, so it was sent twice. The copy now moves explicitly with the fresh id.
* **S14 (High):** after the inspector edited away from a save the server **certainly** never stored (refused), and typed the same details again, the form merged them into it. Editing away now gives the form a fresh id at once, and the identical re-entry is asked about. The same applies when the edit was made while that save was **on its way** and the server then answered that it stored nothing (seed 513): the form takes a fresh id when the answer arrives. A save that **may** have reached the server keeps its id on the form, so retyping it after Clear replays it (the usual path after a timeout); a genuinely new wheel there is entered with **Start a new rejection**.

* **S15 (High):** a kept entry waiting for the phenomenon list was restored **over** what the inspector had typed in the meantime (the list had failed, so the form was editable). An identical genuine rejection was merged into the kept one; other details would have been replaced. A kept entry is now never restored over typing: it stays on the phone, a notice says so, and it comes back once the form is saved or cleared (`S15_a_kept_entry_is_never_restored_over_what_the_inspector_typed`, which fails without the fix).

Each press of Save now clears the previous error first, so a repeated failure is shown again as the outcome of that press.

It also exposed four faults of its own, fixed in the simulator:
* an indistinguishable twin typed onto a form already showing it;
* a "dead" app (frozen storage) that kept taking inspector actions;
* an id first seen as an unpressed kept copy (or a save let go) was credited to that rejection after another rejection with the same details was pressed under it;
* a repeated "could not store" message after a new press was not recognised (it now watches the message being set, not its text changing).

### Astra twelfth recheck at `b6b5e48` (PR #6) and `cbc8691` (PR #7)

Astra confirmed the original reproductions now produce their intended results. It passed 287 unit tests, seeds 1–2,550 and the three Chromium checks, then reproduced five high and three medium defects in adjacent sequences with 29 synthetic probes. Each now has a regression test in `MobileTwelfthRecheckTests.cs`. Each test **fails when its guard is disabled** (`docs/evidence/twelfth-recheck/mutation_check.txt`).

| # | Severity | Finding | Fix | Test |
|---|---|---|---|---|
| 1 | **High** | A normal successful save: if the app died while the confirmation page was opening, a re-entry created a second row without a question (no receipt in the file). | Every successful save writes its receipt **in the same write** as its settlement, before the confirmation opens. Once the confirmation is on screen for the same visit, an ordinary receipt is dropped again, so an identical new wheel after a visible confirmation is not questioned. Receipts for uncertain or contested saves stay. | `T1_a_process_death_before_the_confirmation_appears_cannot_let_a_re_entry_duplicate` (retyped A: one row, asked; genuine B: two rows, asked), `T1_after_the_confirmation_is_on_screen_an_identical_new_wheel_is_not_questioned` |
| 2 | **High** | A recovery file written by PR #5 has no `Pressed` field: a Save-pressed kept entry read as unpressed, did not count for the server-change rule, and was deleted at sign-out. | The file records a draft format (`DraftFormat = 2`). Kept entries from an older file are treated as **pressed** until their owner resolves them. | `T2_a_kept_entry_from_before_the_Pressed_flag_survives_sign_out_and_counts_as_unresolved` |
| 3 | **High** | Edit away from A and back **before** a 429 arrived: the identical second wheel reused A's id; one row, nothing pending. | An edit made while the save is on its way is remembered. A definite "not stored" then gives the form a fresh id even if the details are equal again. An uncertain outcome keeps the retry id. | `T3_an_edit_away_and_back_while_the_save_is_on_its_way_never_merges_a_genuine_twin` |
| 4 | **High** | A failed re-key write left the new id in memory. An unrelated later write stored **two pending records for one rejection**, which no answer could finish. | A failed re-key now rolls back **everything** in memory. The old id stays pending with the details and the form keeps it, so the next Save (or the opening lookup) meets the mismatch again and repeats the step. | `T4_a_failed_rekey_write_followed_by_an_unrelated_write_leaves_one_record_for_one_rejection` |
| 5 | **High** | A permanent refusal answered while **nobody was signed in** (after a Settings sign-out) released the save with no Home notice; the hidden form got the error. | An outcome no visit can show goes to its owner's Home **in the same write** as the outcome. The notice is built from what is still kept, and the form is not touched. A session that expired on that request keeps its own path (the entry is kept for its sign-in). | `T5_a_refusal_answered_while_nobody_is_signed_in_tells_its_owner` |
| 6 | Medium | An old phenomenon-list answer replaced a newer stage's list on a reused form. | Each list request is bound to its server, shop and stage, and only the **latest** request's answer or error is applied. | `T6_a_late_phenomenon_list_never_replaces_the_current_stages_list` |
| 7 | Medium | A confirmation that failed **after a hand-over** showed "Your entry is saved as #…" to the next inspector. | After the navigation finishes or fails, the visit is checked again. Another visit gets nothing; the owner gets a Home notice, and the receipt stays. | `T7_a_confirmation_that_fails_after_a_hand_over_tells_the_owner_not_the_next_inspector` |
| 8 | Medium | At 2,000 receipts, adding one evicted the receipt an open copy relied on, and the copy posted a second row. | Receipts are no longer trimmed by count while the app runs. Both limits are applied at start-up, and receipts a kept entry or unsettled save needs are kept. | `T8_the_receipt_limit_never_drops_the_receipt_an_open_copy_relies_on` |

**Decision 13 built (owner's instruction).** Rejections on a machine-shift with an explicit count of **0** now count in the period rate; such a row shows **"No production"** with no rate; machine-shifts with **no** count stay out. The API returns `rejectedInRate` and `rejectedTotal` beside the existing split. The web dashboard says, for example, "5 rejected of 100 produced · incl. 3 on shifts with no production · 4 left out (no production count)". Covered by:
* the SQL integration test `Rejects_on_a_confirmed_zero_shift_count_in_the_rate_and_missing_counts_stay_out` (Astra's worked example: 5 ÷ 100 = 5%; 9 / 5 / 3 / 4);
* the updated `Clean_shifts_count_in_the_rate…`, including a selection with only a zero shift (no rate);
* the browser check `zero_count_rate.js`.

**Simulator, along Astra's three limits:**
* **Twins:** a twin is suppressed only while the form's save **may have been delivered**, not merely while it is in flight. If such an attempt becomes uncertain, the simulated inspector of a twin taps **Start a new rejection** first, as the app instructs.
* **Confirmation page:** it can be **held** (open slowly), then open or fail, and the app can be killed while it is held.
* **Storage errors:** the exemption is captured at the error **event**, for the identity of the latest press only.
* **Lookups:** the fake lookup enforces inspector ownership, as the real service does.

**Shared analysis dashboard (page version 8).** The Upload sheets reader is hardened:
* size limits: 40 MB per workbook; unpacking stops at 120 MB per sheet (zip bombs);
* damaged XML is refused;
* a structural validation refuses non-count values, duplicate dates, dates outside the month and empty stage data;
* a failed switch of any source puts back the ones already switched (all or nothing).

The acceptance run, including a non-editor and a 1904-date workbook, is in `docs/evidence/twelfth-recheck/dashboard/`. A non-editor's write was refused by the live store.

### Astra thirteenth recheck at `bd0a15b` (PR #8)

Astra confirmed the failed re-key fix and the zero-count arithmetic, then reproduced three high and five medium mobile defects. The checks were 296 unit tests, seeds 1–2,550, 20 synthetic probes and four Chromium report checks; the dashboard upload review is separate. Each mobile finding has a regression test in `MobileThirteenthRecheckTests.cs`, and each test fails when its guard is disabled (`docs/evidence/thirteenth-recheck/mutation_check.txt`).

| # | Severity | Finding | Fix | Test |
|---|---|---|---|---|
| 1 | **High** | Hand-over still merged a genuine twin. Edit away and back during A's save, hand over, a 429, return, Save: one row, nothing pending. | When the form is handed over while it no longer represents the save on its way (it diverged during the attempt), what it shows is kept as its **own** entry under a fresh id. Saving it asks about A. | `U1_a_hand_over_never_merges_a_genuine_twin_into_the_save_on_its_way` |
| 2 | **High** | Navigation completion was an unreliable acknowledgement: the receipt could be dropped before the page showed the entry. | Only the confirmation page's **own action** (Record another or Home) acknowledges the receipt, and only for the sign-in that saved. Leaving the entry page, backgrounding or a process death keeps the receipt. | `U2_a_navigation_that_returns_is_not_an_acknowledgement_only_the_pages_action_is`, `T1_after…` (updated) |
| 3 | **High** | A confirmation that opened after a hand-over showed the earlier inspector's rejection. | The confirmation page is **bound** to the sign-in and server that saved it. For anyone else it shows nothing of the entry, says so, and acknowledges nothing. This is checked when the page is opened and on every appearance. | `U3_a_confirmation_that_opens_after_a_hand_over_shows_nothing_of_the_entry` |
| 4 | Medium | A kept entry whose defect was retired survived its owner's Clear and kept blocking a server change. | Clear discards the restored record by its **own id and fingerprint** when the form still shows it, even if its defect is no longer selectable. | `U4_Clear_discards_a_kept_entry_whose_defect_was_retired` |
| 5 | Medium | A release whose write failed left a durable notice saying "not kept" while the save was still pending. | After the outcome, the notice is rebuilt from what is **actually** kept (before any later write stores it). | `U5_a_release_that_could_not_be_written_never_tells_the_owner_it_was_not_kept` |
| 6 | Medium | A 401 for the previous inspector's token showed "Your session has expired" on the next inspector's form. | Only an expiry of the **current** sign-in (or of the only one) takes the session-expiry path. An obsolete token's 401 goes to its owner's Home notice. | `U6_a_401_for_the_previous_inspectors_token_goes_to_that_inspector_not_the_next_ones_form` |
| 7 | Medium | When the new stage's list failed, the previous stage's defects stayed selectable. | A new shop or stage binding drops the previous catalogue and selection before loading. | `U7_a_failed_catalogue_for_a_new_stage_leaves_nothing_of_the_old_stage_selectable` |
| 8 | Medium | A restart at receipt capacity dropped a receipt whose owner had not seen it. | Receipts stay until acknowledged (item 2) or older than the 14-day window. No count trimming happens inside the window. Beyond it, a receipt is kept only for an **exact** copy still on the phone, not for any save on that machine. | `U8_a_restart_at_receipt_capacity_keeps_a_receipt_whose_owner_has_not_seen_it` |

**Simulator finding S16 (High, seed 1686).** A form reset while its confirmation page was still opening kept the stored id. After Record another acknowledged the receipt, an identical genuine wheel was sent under that id as a replay. A reset now gives up the id once the server has stored it. Test: `U9_a_form_reset_while_its_confirmation_opens_gives_up_the_stored_id`.

**Simulator**, along Astra's limits:
* The **confirmation page** is modelled. The inspector leaves it with Record another; a page for another sign-in shows nothing.
* **Session expiry** (401) and **certificate failures** are interleaved with the other POST outcomes.

**Decision 13 wording.** When all received counts are 0, the web dashboard no longer says an unqualified "No production" unless the selection is complete:
* incomplete: "0 produced on reported shifts; N machine-shift(s) have no count yet", with both reject quantities;
* zero-count rows: "No production" or "0 produced ⚠ incomplete", never the bare "–" of an unknown rate.

The production-count upload now says to write 0 only for a machine-shift confirmed not to have run, and to leave unknown ones out. Browser check: `zero_only_wording.js`.

**Shared analysis dashboard (page version 11).** Each of Astra's upload findings is fixed:
* read-back verification and rollback after a lost reply;
* rejects on days without production kept;
* strict cell validation that names the sheet and cell;
* single rework operations kept;
* the second read on one page works;
* a workbook whose checks differ cannot replace the data;
* `apply()` requires edit rights;
* stored members count towards the unpack limit.

See `docs/evidence/thirteenth-recheck/dashboard/README.md`.

### Astra fourteenth recheck at `e00d558` (PR #9)

Astra confirmed that the edited-wheel hand-over fix holds across all five outcomes and that the failed-release notice is closed. It reproduced three release blockers and four medium findings with 305 unit tests, seeds 1–2,550, 22 synthetic mobile cases and five Chromium checks. Each app finding has a regression test in `MobileFourteenthRecheckTests.cs`, and each test fails when its guard is disabled (`docs/evidence/fourteenth-recheck/mutation_check.txt`).

| # | Severity | Finding | Fix | Test |
|---|---|---|---|---|
| 1 | **High** | Acknowledging A's receipt (Home on its confirmation) dropped it while a re-entry of A was kept Save-pressed on another form. After a restart that copy posted a second row. | The acknowledgement is decided **when the action happens**. A receipt that a kept copy or unsettled save on the phone still matches (same owner, machine and details) stays. | `V1_acknowledging_a_receipt_never_releases_a_kept_copy_that_depends_on_it` |
| 2 | **High** | After a server switch whose defect list failed, server A's defects stayed selectable and their ids were posted to B. | The defect list is **bound to its server**. It is dropped when the server changes (on navigation and on rebind), and Save refuses a defect from another server's list. | `V2_a_defect_list_from_another_server_is_never_offered_or_sent` |
| 3 | **High** | The analysis dashboard could publish one workbook under another workbook's name (retry after rollback; overlapping reads). | Each selection owns its result, files and retry state, and late reads are ignored. Published files are checked against the stored size, and success is read back. | dashboard acceptance cases Q and R |
| 4 | Medium | The owner could not always reach the discard action: Clear was hidden without a selected defect, and a pending save on a deactivated machine could not be opened. | **Discard this kept entry** appears on the form when a restored entry's defect is no longer offered. Home has **Check or discard these**: each of the owner's saves is looked up (recorded ones are settled; ones the server does not have can be discarded) and each kept entry can be discarded. | `V4_a_kept_entry_with_a_retired_defect_can_be_discarded_without_choosing_another`, `V4_Home_resolves_a_save_whose_machine_can_no_longer_be_opened` |
| 5 | Medium | A confirmation already on screen kept the previous owner's details after a sign-in change, and its Record another still navigated. | The page listens for sign-in changes (`ISession.Changed`) and hides the entry **at once**. An obsolete page acknowledges nothing and returns to Home. | `V3_a_confirmation_on_screen_hides_at_once_when_the_sign_in_changes` |
| 6 | Medium | A stale 401 answered after the second inspector signed out was taken as an expiry of the request's own sign-in. | The session records which sign-in a 401 **actually ended** (`EndedByExpiry`). A 401 that ended nothing goes to its owner's Home notice. | `V5_a_401_answered_after_the_next_inspector_signed_out_still_goes_to_its_owner` |
| 7 | Medium | Incomplete zero-count wording still said "nothing was produced in the selection" and, with no slots due, "No production on any machine-shift". | Incomplete selections say "no rate can be calculated from the reported production". Whole-selection wording is kept for complete selections only. | browser check `zero_only_wording.js` (three cases) |

**Simulator.** Confirmation pages now **stay on screen** across steps; they are left with Record another or Home in a later step. Meanwhile other forms can keep copies, the inspector can change, and a restart can kill them.

It found one more app defect:
* **S17 (seed 1030):** on a session expiry, the app kept the form's **current** content as a Save-pressed entry, even when the inspector had typed a new wheel on the form while the earlier save was on its way. Only what was sent is now a pressed entry: the sent save stays pending under its own id, and other content is kept unpressed. Test: `V6_a_session_expiry_keeps_only_what_was_sent_as_a_pressed_entry`.

* **S18 (seed 1188):** a restored Save-pressed kept entry was edited away and then back to equal details for a genuinely different wheel; the form still carried the kept entry's id and the two merged. Now editing away from a restored Save-pressed entry gives the form a fresh id. A Save whose details equal a Save-pressed entry kept under **another** id asks whether it is a different rejection (the existing "Earlier save on this machine" question) instead of merging it or sending it twice. Tests: `V7_a_genuine_twin_typed_over_a_restored_pressed_entry_is_asked_about_and_kept_apart`, and `H2_…` updated to the new question.

It also exposed three faults of its own, all fixed in the simulator:
* the page's own navigation consumed an injected slow-page hold and was awaited forever (seed 308);
* an injected navigation failure was not caught on the page's buttons;
* the healing phase never re-read a file whose start-up read had failed (seed 2073; in the app, Home and the next Save read it again).

The remapping of an unpressed kept copy pressed for another rejection now covers kept entries as well as pending saves (seed 1030).

**Analysis dashboard (page version 12).** Following the owner's instruction, a workbook whose checks differ can be published with the differences shown once the editor confirms them (Astra had recommended a hard block). Rows are read in any order. Unreadable rework totals, merges over counted columns, content in rows with no model, rows dated outside their block and second date blocks are refused. Four day-by-day checks were added. See `docs/evidence/fourteenth-recheck/dashboard/README.md`.


### Astra fifteenth recheck at `eb39bc3` (PR #10)

Astra confirmed that acknowledgement with a kept or pending re-entry, the per-server defect list, the confirmation on screen during a hand-over, the stale 401 and the zero-production wording are closed. It reproduced two release blockers, three medium findings and one low finding with 313 unit tests, seeds 1–2,550, 18 independent mobile cases and five Chromium scripts. Each app finding has a regression test in `MobileFifteenthRecheckTests.cs`, and each test fails when its guard is disabled (`docs/evidence/fifteenth-recheck/mutation_check.txt`, 13 guards including S19–S22 below).

| # | Severity | Finding | Fix | Test |
|---|---|---|---|---|
| 1 | **High** | Home could discard the only id protecting a delayed save. A POST timed out; Home's lookup said "not found"; the owner discarded it; the original POST then committed; re-entering the wheel stored a second row. Home also called the lookup's answer final ("Not recorded"). | A discarded uncertain save leaves the work queue but stays **watched** for 14 days (persisted). A later entry with exactly its details (same owner, machine and server) is asked about before it is sent. "Same rejection" either finds it recorded (nothing sent) or sends it **under the discarded id**, so a delayed commit is replayed instead of doubled. "Different" keeps it apart. Home now says "Not found yet" and explains that the save may still arrive. The form no longer gives a watched id a fresh id (found by the new test). | `W1_a_save_discarded_after_not_found_that_commits_later_is_never_recorded_twice`, `W1_the_same_wheel_retyped_before_the_delayed_commit_is_sent_under_the_discarded_id`, `W1_a_genuine_second_wheel_after_the_delayed_commit_is_recorded_with_its_own_id`, `W1_the_watch_survives_a_restart_and_ends_after_its_window` |
| 2 | **High** | The analysis dashboard's Replace could publish workbook A's CSV under workbook B's name (B chosen while Replace waited for the edit-permission answer). | One **frozen job** per Replace holds the tables, file name, checks, the editor's confirmation, uploaded files and rollback state. Choosing a workbook is disabled while it runs (the picker and the reader both refuse). Success requires each source's file **and** its metadata to be this job's, and each published CSV is read back and compared where the page can fetch it. | dashboard acceptance cases Z, Z2 and AC |
| 3 | Medium | An accepted daily discrepancy disappeared after publication: Data & KPIs recalculated only the monthly checks, and the description counted differently. | Upload preview and Data & KPIs use **one** set of twelve checks (eight monthly, four day by day). Data & KPIs recomputes them from the published tables and names the dates that differ. The descriptions name each accepted check with its difference. | dashboard acceptance case AA (reopened on the published tables) |
| 4 | Medium | Home recovery had dead ends and could act after leaving Home: a save recorded with other details pointed to a deactivated machine; a save from an older version (server unknown) was counted but skipped; a pending discard question acted after Home was left. | Resolve is bound to **the Home visit** as well as the sign-in and server. A save recorded with other details can be discarded from Home (the server's entry stands). A save from an older version is looked up on this server: found, it is settled there; not found, the owner discards it or keeps it for its own server (no longer counted here). | `W2_leaving_Home_during_a_discard_question_ends_it`, `W3_a_save_recorded_with_other_details_can_be_ended_from_Home`, `W4_a_save_from_an_older_version_is_resolved_from_Home_kept_for_its_server`, `W4_a_save_from_an_older_version_found_on_this_server_is_settled_there` |
| 5 | Medium | A shifted column turned production into a defect ("RECEIVED"), raising only a numerical difference that an editor could accept. | The header rows of the five stage sheets are checked before anything is counted: model and production columns, GDC warm-up and rejected-quantity columns, and no production, total, model or date heading in the defect area. A header problem is **structural** and refuses the workbook; it is never offered for the differences confirmation. | dashboard acceptance cases AB and AD |
| 6 | Low | A kept entry on server B with the same numeric ids and details kept an acknowledged receipt of server A; dismissed confirmation pages stayed reachable through the session event. | A receipt's dependants must be on **its own** server. The confirmation page subscribes to sign-in changes only while it is shown and checks its binding again when it reappears. | `W5_a_kept_entry_on_another_server_does_not_keep_an_acknowledged_receipt`, `W6_a_dismissed_confirmation_is_not_kept_alive_by_the_session_and_rechecks_when_shown_again` |

**Simulator.** POSTs can now **commit late**: the answer is lost and the row appears only some steps later, after lookups have said "not found". The owner can open Home's **Check or discard these** at any step and answer its questions freely (a discarded rejection is exempt from I4 until it is pressed again). A copy of a discarded save is preferred when the inspector re-enters a wheel, and twins of discarded saves are generated too. Home is left whenever a form appears, and the inspector returns to their form once Home's check has finished. Every third seed is a **focus seed**: 100 steps instead of 40, a third of its POSTs commit late, Home's check is opened more often while an uncertain save exists, discarded saves are retyped and saved more often, and two thirds of its disruptive steps (hand-over, server change, failures, kills) become typing or Save. The other seeds keep the general mix. `RJ_SIM_STATS` writes per-seed counts of late commits, Home checks, watched saves and questions about them (`docs/evidence/fifteenth-recheck/simulator_stats.txt`); `RJ_SIM_DUMP` writes a seed's full step log.

It found four more app defects:
* **S19 (seed 30):** after "Use the earlier save" on a **discarded** save, the form dropped its Save-pressed copy and showed the earlier id; but a discarded save is only watched, not kept, so leaving the form before pressing Save again lost the confirmed rejection. The copy now **moves to the earlier id** (it stays kept until it is sent under that id). Test: `W1_the_same_wheel_shown_under_the_discarded_id_stays_kept_until_it_is_sent`.

* **S20 (seed 36):** the form's own Save was interrupted (Home was opened while it asked), so its entry was kept, Save-pressed, under the form's id. The inspector then typed other details and equal details for a genuinely different wheel, and the two merged under that id. The S18 rule (editing away from a Save-pressed entry gives the form a fresh id) now applies to **any** Save-pressed entry kept under the form's id, not only a restored one. Test: `W7_a_genuine_twin_typed_over_the_forms_own_kept_pressed_entry_is_asked_about_and_kept_apart`.
* **S21 (seed 2022):** the form's save lost its answer, Home found it recorded and settled it, and the form kept the stored id. Other details, then equal details for a second wheel, were replayed into the stored row. A form whose id is **known to be stored** now takes a fresh id when edited away from the stored details; equal details typed again meet the receipt and are asked about. Test: `W8_a_genuine_twin_on_a_form_whose_save_Home_found_recorded_is_asked_about_not_replayed`. Seed 1359 showed the same pattern and passes with these two fixes.
* **S22 (seeds 483 and 2526):** a form restored a kept Save-pressed entry; the inspector edited away (fresh id) and typed equal details for another rejection, then cleared the form or started a new rejection. Clearing still treated the restored entry as the form's own and discarded it by its equal details. A form edited away from the entry it restored **leaves** it: clearing never discards that kept entry. Test: `W9_clearing_a_form_moved_off_a_restored_pressed_entry_never_discards_that_entry`.

And three faults of its own:
* a "copy" typed onto a form that already showed exactly those details (the screen does not change, so the app cannot tell the two apart) was counted as another rejection (seeds 777 and 1401); such copies are no longer generated, as for twins;
* after a Home discard, twins share a tag, so the discard exempted the wrong twin from I4 (seed 36). A discarded tag now exempts every rejection carrying it, until any of them is pressed again;
* after the owner discarded a kept entry from Home, the form kept that never-sent id and saved the next rejection under it; the simulator still credited the row to the discarded one (seeds 672 and 1992). The app stored exactly one row, which is correct. At a Save press, an id whose rejection the owner discarded, and that nothing on the phone holds any more, now carries the rejection being pressed.

**Plant rule (30 Nov, second reply).** Machine-setting rejects are casting rejections booked in CR only. This is applied in the shared dashboard (page version 14); the app's reports are not changed yet (BUSINESS_DECISIONS, "Second reply").

**Not covered:** Android foreground and frame timing, and the release-signed handset acceptance pair (redesign §2), still need a device.

### Astra sixteenth recheck at `6dad19a` (PR #11)

Astra confirmed that on a newly opened form the delayed-commit discard leaves one row for the same wheel and two ids for a genuine twin, across a restart. It also confirmed that S19–S22 hold for the named reproductions, and that the Home visit binding, receipt scoping and confirmation lifetime are closed. It reproduced three release blockers and four medium findings with 327 unit tests, seeds 1–2,550, 22 extra mobile cases and synthetic Chromium workbooks. Each app finding has a regression test in `MobileSixteenthRecheckTests.cs`, and each test fails when its guard is disabled (`docs/evidence/sixteenth-recheck/mutation_check.txt`).

| # | Severity | Finding | Fix | Test |
|---|---|---|---|---|
| 1 | **High** | A genuine twin typed on the **original** form after a Home discard was sent under the discarded id and replayed into one row. | A form edited away from a watched (discarded) save takes a fresh id; equal details typed again are asked about through the watch. An **unchanged** retry keeps the id and replays. | `X1_a_genuine_twin_typed_on_the_original_form_after_a_Home_discard_is_kept_apart`, `X1_an_unchanged_retry_on_the_original_form_after_a_Home_discard_replays_the_same_id` |
| 2 | **High** | A refused retry under the discarded id released the protection while the original POST could still commit (two rows). A failed pre-send write also dropped the watch from memory, and a later write made that durable. | Sending a watched save moves the watch **and its delivery uncertainty** into the pending record in one write, so a refusal of that attempt never lets the id go. A failed write restores everything the step removed: the watch and the answered and abandoned marks. | `X2_a_refused_retry_under_the_discarded_id_keeps_its_earlier_delivery_uncertain`, `X2_a_failed_write_when_sending_a_watched_save_restores_the_watch` |
| 3 | **High** | Two editors publishing at once could leave a mixed dashboard. | Publication takes a cooperative **lease** (`dash/publish`, renewed before every switch), so a second editor is refused and changes nothing. An editor that loses its lease stops without rolling back, and says plainly when its own delayed write still landed. Every published table carries its publication's revision id, and every reader sees a banner when the tables come from different publications. | dashboard acceptance AE, AF, AH |
| 4 | Medium | The casting rule gave a definite answer on an ambiguous day (a tie added all setting). | Only **exact** matches are classified (register = base, or base + setting). Any other day stays as the register has it and is named as unresolved. November has none. | dashboard acceptance AG |
| 5 | Medium | A populated MR defect column with a blank heading lost its rejects while all checks passed. | Such a cell refuses the workbook and is named. A new check compares the MR defect breakdown with the MR reject total. | dashboard acceptance AL |
| 6 | Medium | A missing published file (404) was reported as success. | A file the store reports missing fails the publication and is rolled back. A file the page cannot read back at all is reported as unverified, not as verified. | dashboard acceptance AI, AJ |
| 7 | Medium | A discarded save from an older version could be offered again on a server it had been declined for. | Watches keep the save's declined servers. Home's "Keep" now asks whether the save belongs to **another server** (no longer counted here) or the inspector is **not sure** (stays counted). | `X3_a_discarded_older_version_save_is_not_offered_on_a_server_it_was_declined_for`, `X3_an_older_version_save_kept_as_not_sure_stays_counted_here` |

**Also from the recheck.**
* The earlier-save question shows the date when the save is from another day (watches last 14 days).
* A workbook for another month than the dashboard shows needs its own confirmation (dashboard acceptance AK).
* **The 14-day watch window remains a product limit:** after it, a re-entered wheel is posted without a question. RJWL must accept that late-reconciliation limit, or ask for a longer window.

**Simulator.**
* Following Astra, a Home discard exempts **only the record asked about** (Home reports which one), never its twins.
* Every simulated POST is bound to its rejection **when it is sent**, so a late commit is credited to the wheel it carried.
* The id remap at a Save press skips ids that are watched or still have a request in flight.
* Seeds 1–2,550 pass with these rules.

**Plant rule in the app (owner's instruction, 30 Nov).** Machine-setting rejections (phenomenon `SETTING`) count in CR, the GDC shop, and leave the machining shop's figures. The report states the transferred quantity (`SettingTransfer`, `SettingMovedOut` / `SettingMovedIn`), and the grand total is unchanged. Machine rows still list everything booked on the machine. The machining production count is used as uploaded; whether it already excludes setting wheels is still to confirm. Integration test `SettingRuleTests`; with the transfer disabled, it fails.

**Not covered:** Android foreground and frame timing, and the release-signed handset acceptance pair, still need a device.

### Astra seventeenth recheck at `d125b98` (PR #12)

Fixed in `16dac59` (branch `claude/seventeenth-recheck`), the base of the analysis release.

| # | Severity | Finding | Fix | Test |
|---|---|---|---|---|
| 1 | **High** | Selecting GDC changed its rate (8% → 5%): the drill-down lost the setting rejections booked in the machining shops. | A view with the casting shop but not the machining shops still counts their setting rejections in CR, from the shops the viewer may access; hidden or unreadable sources are named. | `SettingRuleTests` (GDC-only view = all-view GDC row), analysis E2E 1a–1g |
| 2 | **High** | A mixed publication of the shared dashboard could erase rework (an empty table carried no revision; a missing lease let both publishers run). | Shared dashboard v16: the revision is in the column **name** (`pub_<rev>`) and in the source record (`updated.pub`); readers compare revisions, not file names; Replace refuses without lease support. The app's own analysis datasets publish one whole bundle per transaction instead. | dashboard acceptance AM–AP; `AnalysisDatasetTests` |
| 3 | **High** | The leak parser certified agreement while assigning failures to the wrong machine (die totals compared, not casting dates). | Consolidate is compared with the daily sheets on **model + die + casting date**; a die whose dates disagree on different machines has its attribution withheld; machine rows include "not attributed". | `AnalysisReleaseTests.A_tracker_can_balance_and_still_be_wrong`, E2E 3a–3b |
| 4 | Medium | The SETTING filter lost the casting denominator. | With the casting shop in view, its production is the denominator. | E2E 1f (3 ÷ 100) |
| 5 | Medium | Renaming the setting phenomenon rewrote historical CR. | db/17 `ReportClass = MachineSetting`; reports use the class, never the name. | `SettingRuleTests` (rename keeps quantities) |
| 6 | Medium | A discarded legacy save forgot a later exclusion. | Declining or claiming an origin on a watched save is persisted, with rollback on a failed write. | `Y1_…` |
| 7 | Medium | Month confirmation went stale between preview and Replace; an unreadable month bypassed it. | The shown month is re-read under the lease before the first switch; a change or an unreadable month needs a fresh confirmation. | dashboard acceptance AO–AO3 |
| 8 | Medium | The 14-day protection ended early at 2,001 watches. | Watches are trimmed by age only. | `Y2_…` |

**Also:** the leak card uses failures and volumes from the same cohort and labels the test cutoff; late casting dates show "awaiting test coverage"; the 264 unattributed failures stay visible; machine rankings are deferred ("for investigation, not a ranking"). The 14-day window still needs RJWL's acceptance. Seeds 1–2,550 pass on this code.

### Astra review of PR #13 at `5267344` (analysis release)

| # | Severity | Finding | Fix | Test |
|---|---|---|---|---|
| 1 | **High** | CRAM found at machining (the workbook's "Machine shop CRAM") was refused; the period added only PT and final CRAM. | `CramMachining` in the register; CRAM rows accepted at MACHINING, PT or FINAL; period, register comparison ("CRAM found at machining" row) and drill-down include it. | `CRAM_found_at_machining_counts_with_PT_and_final` (3 + 2 + 1 = 6, MR unchanged); E2E `A1` |
| 2 | **High** | A register day with no rejection data showed as a green 0%; the app summary said "No differences" when nothing could be compared. | A day's rejects are known only when CR, MR and CRAM each have a source (register value, or a stage sheet that covers the date). Otherwise "Rejection data missing (…)", no daily rate, left out of both sides of the period and casting-loss rates, and named. The app shows matched / differ / could not be compared. | `A_day_without_rejection_data_is_never_a_green_zero`, `Summary_never_says_no_differences_when_nothing_could_be_compared` |
| 3 | **High** | An administrator could select B and publish A (a slow check finishing after the file changed). | Each check is bound to a selection number and the File; a stale check is discarded; Publish names the checked file and refuses if the picker holds another. | E2E `H3` (held check, intercepted publish) |
| 4 | **High** | The die drill-down showed a leak-test failure rate on the model's tested count. | Withheld for a die (tested count is model-level), with the reason. | `A_die_never_borrows_the_model_s_tested_count` |
| 5 | **High** | Test coverage overstated: no test records gave 0 per 100; an unrelated later failure marked an older date "Tested"; the shared dashboard's cutoff used another model's tests. | A casting date has test evidence only with a run or a failure of that model inside [casting date, + p90 lag]; otherwise "No test evidence" (no rate). The headline covers evidenced dates only; with none, no rate. Labels say "Test evidence". Shared dashboard v17: cutoff per selected model. | `Without_test_evidence_there_is_no_rate_and_no_date_shows_as_tested` |
| 6 | Medium | The GDC view's entries omitted the setting entry booked in CNC (8 in totals, 5 in entries). | The entries list uses the same setting scope as the totals, before its limit; each entry keeps its booking shop. | `SettingRuleTests` (entries sum = GDC headline, CNC setting entry listed); E2E `A6` |
| 7 | Medium | A PT rate mixed a two-day numerator with a one-day tested count (5/10). | Numerator and denominator cover the same model and dates; excluded rejects are shown beside the rate (1/10, 4 excluded). | `A_partial_denominator_covers_only_its_own_dates` |
| 8 | Medium | A zero-operation rework row gave a 500; minutes per recovered wheel counted only the last attempt. | Zero-operation rows are refused at validation and never divide; minutes sum every attempt on recovered wheels and are withheld when any attempt lacks minutes. | `Rework_never_divides_by_zero_and_counts_every_attempt_of_a_recovered_wheel` |
| 9 | Medium | WIP said "Movements reconcile" with an unrecorded adjustment. | A null adjustment is an assumption: "Matches only if there was no adjustment (provisional)", flagged in the table. | `Wip_with_an_unrecorded_adjustment_is_never_a_verified_match` |

**Also:** a stage sheet's absent row on a date inside the sheet's span is a recorded zero (sheets list non-zero defects only); outside its span the sheet gives no figure. Design pass: professional automotive theme (navy chrome with accent rule, underlined tabs, KPI tiles with accent bars, divided card headers, compact uppercase table headers, chart scales pinned beside scrolling columns, clean scale steps), contrast and size audit at 390 and 1366 px in light and dark.

**Complete Fable check of this round (before commit), and its re-check.** Every API figure matched an independent recomputation
from the fixture (0 mismatches). Fixed after it:
* dies show no rate without test evidence;
* a day without CR data is left out of the CR rate (the card names it and prints the divisor used);
* an "All dies (same basis)" reference bar;
* the shared page shows no casting-date rates for a model without tests;
* low-volume flags in the Models table;
* charts fit the card at every width, with a ‹ › / Open stepper for touch;
* wide tables become cards on tablets and phones;
* Rework layout (a CSS class clash);
* text ≥ 12 px; hatched series that must be told apart; dark-mode button and bar contrast; 44 px touch rows;
* the tracker check scoped to the selected model; WIP marks; Model & Defect KPI tiles; short status badges.

**Design check after the clean-clone run (own check, `6a9ab5a`).** Wide-table headers broke inside words at 1366 px ("REJECTE D");
the first and last day labels of month charts were clipped by 3–6 px on phones; the tab strip hid its last tabs on tablets with no
cue. All fixed; an overflow check at 360, 390, 768, 1024 and 1366 px finds no page scroll, no table wider than its container and no
clipped chart (`docs/evidence/analysis-release-r2/design_check/`).

**Guard check.** The earlier guard "leak headline leaves out wheels cast after the last test" mutated a line that, after this
round's test-evidence rule, only sets the caption; removing it changes no figure, so no test failed. The rule now lives in the
evidenced-dates filter, and the replacement guard (G11b) is detected by three tests.

### Astra review of PR #14 at `04bd5ee` (analysis release r2)

| # | Severity | Finding | Fix | Test |
|---|---|---|---|---|
| 1 | **High** | One recorded CRAM stage made a day look complete (0 ÷ 100 = 0.00%); two sheets of different stages covered each other's gap. | One resolution per day: machining, PT and final CRAM are each resolved from the register or their own stage sheet's span. A day lacking one is "Rejection data missing (CRAM machining, final)", has no rate and is out of both sides of the period and casting-loss rates. | `Each_CRAM_stage_needs_its_own_source_before_a_day_enters_a_rate` (period 4%, not 2%) |
| 2 | **High** | Casting loss and reconciliation used different CR for a day; register-only parts were "CR missing"; a CR total alone gave 0% warm-up. | The same resolution feeds both screens: GDC Stage first incl. its covered zero (the register figure stays as the comparison); all three register parts give a known CR; a CR total alone is "CR total only" with warm-up unknown. The calculated CR needs all three sheet figures. | `Casting_loss_and_reconciliation_resolve_each_CR_part_once` |
| 3 | **High** | A "NotRun" record with a zero-failure row produced a clean die rate; p90 = 0 became a 1-day window. | Evidence is a recorded failure, or a recorded run that applies to the model (model's own record first). "Not run" is never evidence; "not run" with a run or failure is a flagged log conflict. The window is the measured p90 (0 = same day); 3 days only without a measured lag, and stated. | `Not_run_is_never_test_evidence_and_the_window_is_the_measured_lag` |
| 4 | **High** | "All dies (same basis)" divided all failures by one die's count; its caption printed another numerator. | Failures of dies with a die-matrix count ÷ their wheels cast; "All dies" only when every failing die has a count, otherwise "Counted dies" naming the dies left out. The bar prints its own numerator (`AllDiesFailures`). | `The_all_dies_reference_compares_the_same_population` |
| 5 | Medium | A model ranked at 0 ÷ 10 when the PT sheet and the tested count shared no dates. | A rate uses dates with both the denominator's quantity and the stage sheet's coverage; none → "No comparable dates", unranked. | `A_rate_needs_dates_both_sources_cover` |
| 6 | Medium | Rework per 100 depended on which volume rows were present; a two-operation row was no repeat; minutes ignored earlier attempts outside the filter. | One denominator for the range (model-wise only if it covers every date with rework, else the register), operations without a count shown as left out; repeats from operations per wheel and cause; minutes include every recorded attempt on the wheel, any date. | `Rework_rates_use_one_complete_denominator_and_count_every_operation_and_attempt` |
| 7 | Medium | An unconfirmed GDC 0 printed "2 ÷ 0 = 0.00%" and entered the period. | Own status "0 cast, not confirmed": no daily rate, left out of both sides of the period and casting-loss rates, named. | `An_unconfirmed_zero_is_not_a_production_day` |
| 8 | Medium | A late Publish answer for A reset B's successful check. | The answer reports its own file and resets the form only if no other file was chosen or checked since. | E2E `M8` |
| 9 | Medium | The readout and Open could refer to different days; an empty range threw on the stepper. | One active column for tap, focus, ‹ › and Open (hover previews only); an empty range shows "No days in this range." | E2E `M9`, `M9b` |
| 10 | Low | Month-chart labels and marks overlapped at 360 px. | Labels spaced by measured width (counted back from the last day; the active day keeps its label, neighbours give way); a mark wider than its column becomes a dot of its tone (value in the readout). | E2E `L10` (bounding boxes) |

**Minimal text (owner).** Notes and tile sub-lines are shorter and clamp to two lines on phones (tap to read more); tile labels and app
register notes are shorter; the shared dashboard v18 clamps its notes on phones the same way.

**Complete Fable check of round r3 and its re-check** (`docs/evidence/analysis-release-r3/fable_check.md`): 930 and then 1,032
figures recomputed with 0 mismatches. Six medium findings (a 0% from rejects on dates without a count; two machining sheets read as
one span; die rates over untested dates; the die view's own lag; a rework denominator that changed with the cause filter; the app's
register comparison surviving a day rollover) and ten low ones fixed with tests; the re-check's six low items fixed or documented.

**Owner request (1 Dec 2026): the app is titled "Rejection Analysis" with the RICO logo.** Web dashboard and QR-label page: the
RICO logo (white reverse on the navy bar) and "Rejection Analysis" replace the placeholder mark and "Quality Rejection Dashboard";
page titles, the installable app's name ("Rejection Analysis", short "Rejections") and the offline cache follow. Android app: app
name "Rejection Analysis" (launcher label), shell title, and the sign-in screen shows the RICO logo (brand blue) above the title.
The logo file is the one the owner supplied (transparent PNG, trimmed). Screenshots: `docs/evidence/analysis-release-r3/screenshots/branding/`.
