# Test evidence

> **Fourth full review (Sonnet 5.5): see section 12. UI/UX review and redesign: see section 11. Complete Fable review and iOS parts: see section 10. Third full review and phone layout: see section 9. Second full review (Sonnet 5.5) fixes: see section 8. Round 3 (dashboard drill-down, comparison, Pareto, rejection rate): see section 7. Round 2 (corrections, shifts, reports, QR, dashboard): see section 6.** Sections 1-5 are the round-1 evidence (commit `3313612`).

Every result below was produced from a **fresh clone** of this repository at the stated commit, with no build output from the supplied package. Raw outputs are in [`docs/evidence/`](evidence/). Counts from the supplied documents (22/23/30/62) are **not** inherited ([SPECIFICATION.md §1](SPECIFICATION.md)).

| | |
|---|---|
| Source commit | `3313612a00a13179f572afd3e8b3d4cd590d522c` (round-1 evidence; later rounds have their own sections below) |
| Date | 2026-11-26 (UTC) |
| Environment | Linux container (cloud session), .NET SDK 10.0.404, MAUI Android workload 10.0.110, Android SDK platform 36 / build-tools 36.0.0, JDK 21 |
| Database | **Real SQL Server**: Microsoft SQL Server 2022 (RTM-CU28) 16.0.4325.4, Linux container image `mcr.microsoft.com/mssql/server:2022-latest` |
| Not available | Windows, Visual Studio, an Android emulator (no hardware virtualisation in the container), a physical device, RJWL's SQL Server and network |

## 1. Results

| Suite | Command | Result | Raw output |
|---|---|---|---|
| Build, all 7 projects incl. Android | `dotnet build src/QualityRejection.sln -c Debug` | **0 errors**, 135 warnings (all nullable/unawaited-call warnings in the decompiled `Quality.Mobile.Core`, see [RECOVERY.md §3](RECOVERY.md)) | `evidence/build.txt` |
| Android debug APK | (same build) | produced; debug-signed; SHA-256 `06c4a7f8…7479` | `evidence/apk.txt` |
| Unit tests | `dotnet test --project src/Quality.Tests.Unit` | **27 passed**, 0 failed, 0 skipped | `evidence/unit.txt`, names in `evidence/tests_Unit.txt` |
| Integration, SQL Server, READ_COMMITTED_SNAPSHOT **ON** | `QR_TEST_SQL=… dotnet test --project src/Quality.Tests.Integration` | **37 passed**, 0 failed, 0 skipped | `evidence/integration_ON.txt`, names in `evidence/tests_Integration.txt` |
| Integration, READ_COMMITTED_SNAPSHOT **OFF** | `QR_TEST_RCSI=OFF …` | **37 passed**, 0 failed, 0 skipped | `evidence/integration_OFF.txt` |
| Reference data: workbook → JSON → SQL | `python3 -I tools/import_excel.py --check` | **OK** | `evidence/import_check.txt` |
| Reference data: workbook → database | `ReferenceDataTests` (in the integration run) | all 145 seeded rows equal the seed exactly (code, original text, normalized key, stage) | — |
| Fresh install, documented order + idempotent re-run | `tools/create-test-databases.sh` | all scripts OK | `evidence/fresh_install.txt` |
| Upgrade from the supplied schema | `tools/test-upgrade-path.sh` | 07 sets old quantity to 1; 08 refuses a login collision (error 50080, nothing written), succeeds after the fix, re-runs cleanly; trigger blocks removal of the last admin | `evidence/upgrade_path.txt` |
| Machine loader | `db/10_load_production_machines.sql` (manual run on the test server) | example rows and 5 kinds of invalid row refused with nothing changed; valid list applied with audit rows; re-run changes nothing | see [DATABASE_RUNBOOK.md §3](DATABASE_RUNBOOK.md) |

Before the final run, the integration suite also passed **four consecutive times** (two with READ_COMMITTED_SNAPSHOT ON, two OFF) at commit `1258278`, to check that the concurrency tests are not flaky.

## 2. What the integration tests cover

They run against real SQL Server databases built from the `db/` scripts (master + two entry databases, PRE/FINAL in the master), with the **real API** hosted in-process (`WebApplicationFactory`) over HTTP:

* **Brief §16C service rules / §16E HTTP:** the entry flow for all four shops, each landing in the correct database; PRE/FINAL isolation in the shared table; quantity and remarks limits; history snapshots after a machine rename; role and shop enforcement (supervisor and administrator cannot create entries; inspector cannot use admin endpoints or unassigned shops); a removed shop assignment takes effect on the next request; audit rows without passwords; readiness 200/503; malformed and forged tokens → 401.
* **§16D SQL behaviour:** unique constraints (submission id, login identifiers, phenomenon names, machine codes), transaction rollback, concurrency (Q3, Q5, Q8, Q9 races, 6 simultaneous submissions of one entry), row versions (stale edits), schema scripts (fresh and re-run), routing across the three databases, shared PRE/FINAL table isolation.
* **Review findings:** see [FINDINGS_CLOSURE.md](FINDINGS_CLOSURE.md) for test name per finding.

Unit tests cover the login throttle limits and expiry, identifier rules, remark clean-up, UTC normalisation, row versions, error classification, and the recovered app logic (double tap, lost response with the same submission id, validation vs. unknown outcome, session-expiry draft and resume, another user's draft, inactive machine and phenomenon, paging with an incomplete notice, version sent on admin edit). The app logic runs through the **real** `ApiClient` and `Session` against a scripted HTTP handler.

## 3. Tested with substitutes, and not tested

| Area | Status |
|---|---|
| Android UI on an emulator or device (brief §16F: touch targets, keyboard, real navigation, app restart, certificate validation, signed install/update) | **Not tested.** No emulator possible in this environment. The APK builds and every XAML binding compiles; the screen logic is unit-tested without a UI. Needs an approved Windows/Android environment (checklist below). |
| Signed release APK | **Not produced**: needs RJWL's package id and keystore. |
| RJWL's SQL Server (collation, existing objects in `GDC_AndonDB`/`MachineShopDB`, permissions, `qr_api` login) | **Not tested.** Tests used a container with default collation `SQL_Latin1_General_CP1_CI_AS` and `sa`. |
| IIS / reverse proxy / real TLS certificate | **Not tested.** The in-process test host stands in for Kestrel/IIS. |
| Windows build (Visual Studio) | **Not run here.** Same SDK and projects; earlier attempts on the developer PC were blocked by Windows Application Control, which must not be bypassed. |
| Login throttling by real client address | Tested with a single test client address (unit tests cover several addresses). |
| Business acceptance | **Not done.** |

### Android acceptance checklist (to run on an approved PC + emulator/device)
1. Build and deploy Debug to an emulator (API 24+) and to one target device model.
2. Settings → server address → Test connection (`https://10.0.2.2:<port>` on the emulator).
3. Sign in as an inspector of each shop; record one entry per shop; confirm the row in the right database.
4. Double-tap Save → one entry. Airplane mode → Save → message; reconnect → Save → "Already saved earlier – no duplicate created".
5. Stop the API after the request is sent (or drop the response at a proxy) → Save again → one entry.
6. Let the token expire (or reset the user's password from another device) during an entry → sign in → the entry reopens → Save.
7. Deactivate the selected machine / phenomenon from an admin device before Save → alert and refreshed list.
8. Admin screens: create/edit/deactivate/delete for phenomena, machines and users; two admin devices editing the same record → "changed by someone else".
9. Supervisor: history of assigned shops, Load more, pull to refresh.
10. Kill and restart the app → still signed in (token valid) / sign-in screen (token expired).
11. Release build with the real certificate; install and update over the previous version.

## 4. Mutation check: do the tests catch the original defects?

Each fix was removed temporarily and the related tests were run against SQL Server. Every one **failed** without its fix (`evidence/mutation_check.txt`): Q2 (3 tests), Q3, Q7, Q8 and Q9 (deterministic interleaving). The server code at that run is identical to the verified commit.

## 5. How to reproduce

```bash
docker run -d --name qr-sql -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD='<strong pwd>' -p 14333:1433 mcr.microsoft.com/mssql/server:2022-latest
```
```bash
dotnet build src/QualityRejection.sln
```
```bash
dotnet test --project src/Quality.Tests.Unit
```
```bash
QR_TEST_SQL="Server=localhost,14333;User Id=sa;Password=<pwd>;TrustServerCertificate=True" dotnet test --project src/Quality.Tests.Integration
```
```bash
python3 -I tools/import_excel.py --check
```


## 6. Round 2 evidence (commit `13d6d8c`)

Fresh clone of branch `claude/corrections-shifts-dashboard-qr` at `13d6d8c30afcb8c9eece4d7f627d543defe44a04`, 26-27 Nov 2026, same environment as above. Raw output: [`docs/evidence/round2/`](evidence/round2/).

| Suite | Result |
|---|---|
| Build, all projects incl. Android | **0 errors**, 135 warnings (all in the decompiled `Quality.Mobile.Core`; new code has none) |
| Debug APK | SHA-256 `3a46ec35…5a23` (`evidence/round2/apk.txt`) |
| Unit tests | **77 passed** (was 27): + shift calendar boundaries, QR payloads, SQL-script rules, correction request building, corrections screen, shift summary (including overlapping loads), QR scan flow |
| Integration, SQL Server, RCSI ON / OFF | **49 passed** each (was 37). Before the final run the suite also passed four times in a row (two per mode) at `5ca0fb5`. |
| `sqlcmd` fresh install incl. 11/12 + idempotent re-run | OK (`fresh_install_sqlcmd.txt`) |
| Upgrade path | OK (`upgrade_path.txt`) |
| Seed check | OK |

**New integration tests** cover:
* shift stamping on save, and the db/12 backfill (02:00 IST → shift C of the previous day);
* the correction flow (approve with replacement, reverse-only, reject needs a note, withdraw, "no change", reason rules, role and shop scoping);
* two supervisors approving at once (5 rounds, one replacement each);
* idempotent apply in the entry database;
* review regressions: a half-applied approval followed by reject or withdraw, and a pre-claimed replacement id;
* the corrections count;
* report totals (exact numbers, reversed entries excluded, shift filter, scope, limits);
* QR label SVG and lookup (assigned shop, inactive machine, invalid label);
* dashboard served with a strict Content-Security-Policy.

**Visual and decode checks (manual, on a demo database):**
* The dashboard was rendered with Playwright in light and dark mode with no console errors.
* The printed QR labels were decoded with an independent decoder (jsQR): they read `RJWLQR:M:1` and `RJWLQR:M:2`, the ids of those machines.

**Found by the documented `sqlcmd` route, not by the in-process tests:** `sqlcmd` runs with `QUOTED_IDENTIFIER OFF`, which broke the filtered indexes in db/11. Fixed, and a unit test now checks every script.

**Independent review:** a separate reviewer (Claude Fable) read the round-2 diff without seeing my conclusions. Its findings and their fixes are in [FINDINGS_CLOSURE.md](FINDINGS_CLOSURE.md#round-2-independent-review).

**Still not tested in round 2:** camera scanning on a real device (no emulator here); the scan screen's logic is unit-tested and the APK builds with the ZXing camera view. Not yet run either: printing labels on real label stock, and the dashboard against RJWL's server, certificate and data.

## 7. Round 3 evidence (commit `d4acbe0`)

Fresh clone of branch `claude/dashboard-insights-rejection-rate` at `d4acbe0c328b250e7e77d65cb06f76146537bd71`, 26 Nov 2026, same environment as above. The later commit `36a5f25` changes only two dashboard styling/tooltip lines, checked in the browser. Raw output: [`docs/evidence/round3/`](evidence/round3/).

| Suite | Result |
|---|---|
| Build, all projects incl. Android | **0 errors**, 135 warnings (all in the decompiled `Quality.Mobile.Core`; new code has none) |
| Debug APK | SHA-256 `2ada84f2…0a7c` (`evidence/round3/apk.txt`) |
| Unit tests | **84 passed** |
| Integration, SQL Server, RCSI ON / OFF | **54 passed** each (was 49 in round 2) |
| `sqlcmd` fresh install incl. 13 + idempotent re-run | OK (`fresh_install_sqlcmd.txt`) |
| Upgrade path | OK (`upgrade_path.txt`) |
| Seed check | OK |

**New integration tests:**
* comparison with the previous period, and drill-down by machine and phenomenon, with exact numbers and scope;
* production-count upload: all-or-nothing validation listed by row, dry run, upsert, audit, and exact rate and coverage (including the shift filter and partial coverage);
* a shop readable in only one period is left out of both. This test fails without the fix;
* limits: report dates before 2000, more than 5,000 rows, dates more than 400 days ago, and 403 for another shop's entries.

**Browser checks (Playwright, demo database, `visual_checks.txt`):**
* clicking a bar filters to that day, and removing the chip restores the earlier range;
* keyboard drill-down with Enter, with focus moving to the chips and the result announced;
* a pasted link with a wrong label is corrected from the report;
* CSV errors are reported by file line, with a blank line skipped;
* no page errors. Screenshots are in the same folder.

**Independent review:** Claude Fable reviewed round 3 without seeing my conclusions; findings and fixes are in [FINDINGS_CLOSURE.md](FINDINGS_CLOSURE.md#round-3-independent-review-claude-fable).

**Not tested in round 3:**
* automated JavaScript unit tests;
* concurrent uploads, or an upload racing a feed (the lock design is described in the code);
* a real production-count feed (db/14 is a template);
* the dashboard on RJWL's server and browsers.

## 8. Second full review evidence (commit `a9fe6f8`)

Fresh clone of branch `claude/dashboard-insights-rejection-rate` at `a9fe6f8892c133f71c96e4b426f5bcc8cab8243c`, 26 Nov 2026, same environment. Raw output: [`docs/evidence/review2/`](evidence/review2/). The next commit only passes the test cancellation token in two new unit tests (removing two analyzer warnings); unit tests re-run: 97 passed.

| Suite | Result |
|---|---|
| Build, all projects incl. Android | **0 errors**. 141 warnings in the evidence run, 139 after that commit. All are nullable-annotation warnings in the recovered `Quality.Mobile.Core`; 4 more than before, from review fixes made in that recovered code. None are in the server, database or test code. |
| Debug APK | SHA-256 `256246d7…6f87` (`evidence/review2/apk.txt`) |
| Unit tests | **97 passed** (was 84): app fixes (9), throttle on a shared plant address, accent variants, 413 mapping |
| Integration, SQL Server, RCSI ON / OFF | **55 passed** each (was 54) |
| `sqlcmd` fresh install + idempotent re-run (entry databases too) | OK, but see the **correction** below |
| Upgrade path, now including 11, 12 (backfill of an old entry) and 13, with failing checks | OK, but see the **correction** below |
| `db/15` via `sqlcmd`, twice, in all three databases | OK; GDC/CNC show only the entries table with SELECT, INSERT and UPDATE of the two reversal columns |
| Seed check | OK |

**The API now runs as a least-privilege login in every integration test.** The fixture creates a temporary login, applies `db/15_api_permissions.sql` in the three databases, and the API connects with that login (the tests' own SQL checks use the administrator login). With the runbook's old GDC/CNC grants, 6 correction tests fail; with 15, all pass.

**New or extended integration tests:** the seed re-run after an administrator renamed a seeded phenomenon; a machine with production counts cannot be deleted (409); a shift with 0 produced stays outside the rate; the db/12 backfill at 05:59:59.700 stays in shift C; the readiness warning (fresh instance; no counts or file names).

**Browser checks (`visual_checks.txt`):**
* the Pareto shows the shop when several shops are in view;
* two quick "Show" clicks on the labels page show one shop only;
* a forced 40% coverage shows the partial-coverage warning;
* no page errors.

**Correction (found on 27 Nov 2026):** the two `sqlcmd` files in `evidence/review2/` (`fresh_install_sqlcmd.txt`, `upgrade_path.txt`) were produced from a **stale copy of `db/` and `tools/`** inside the SQL container. My verification script could not delete the previous copy (a file-permission problem), so `docker cp` nested the new copy beside it. The scripts of `a9fe6f8` were checked by hand the same day (fresh install, upgrade path including 11–13, db/15 twice: all OK, as stated in the review closure), but those two files are not evidence of it. The verification script now uses a fresh directory per run; section 9 re-runs both on the final scripts.

## 9. Third full review and phone layout (commit `be27305`)

Fresh clone of branch `claude/dashboard-insights-rejection-rate` at `be27305fab7e496dcd6109acfee8ffe460f7887a`, 27 Nov 2026, same environment. Raw output: [`docs/evidence/review3/`](evidence/review3/).

| Suite | Result |
|---|---|
| Build, all projects incl. Android | **0 errors**, 138 warnings: all nullable annotations in the recovered `Quality.Mobile.Core`; none in the server, database or test code |
| Debug APK | SHA-256 `6fa1ae5d…58eb` (`evidence/review3/apk.txt`) |
| Unit tests | **127 passed**. Includes 10 app fixes, 4 throttle/readiness tests, and a per-script check that every SQL script sets `QUOTED_IDENTIFIER ON` (one test case per script). |
| Integration, SQL Server, RCSI ON / OFF | **55 passed** each; the API runs as the least-privilege login from db/15 |
| `sqlcmd` fresh install + idempotent re-run of the master and entry scripts | OK (29 script runs) — run from a fresh copy of the final scripts |
| Upgrade path (`tools/test-upgrade-path.sh`, 10 steps) | OK: collision refusal (50080); 11, 12 and 13 run twice; 05:59:59.700 backfilled as shift C of the previous day; 12 refuses mismatching shift times (50013); db/15 run twice over the old schema-wide grants (grants removed, audit log append-only) |
| Seed check | OK |

**Browser checks (`visual_checks.txt`, Pixel 7 emulation and desktop):**
* no horizontal scrolling at phone width;
* the chart redraws when the width changes (1280 → 700 px);
* the entries table keeps its table role in the card layout;
* a link with an unknown machine shows `#id`, not the link's label;
* the nav is hidden on the sign-in screen;
* no page errors.

Phone screenshots are in the same folder.

**Not tested:**
* the Android app on a device (all app fixes are unit-tested through the real API client);
* screen readers on the phone card layout;
* concurrent uploads.

## 10. Complete Fable review and iOS parts (commit `6808bdd`)

Fresh clone of branch `claude/dashboard-insights-rejection-rate` at `6808bdd0778f556c307a767502b81954eeccf847`, 27 Nov 2026, same environment. Raw output: [`docs/evidence/fable/`](evidence/fable/).

| Suite | Result |
|---|---|
| Build, all projects incl. Android | **0 errors**, 135 warnings (all nullable annotations in the recovered `Quality.Mobile.Core`) |
| Debug APK | SHA-256 `f1cf8281…e0d2` (`evidence/fable/apk.txt`) |
| Unit tests | **148 passed**. Includes 12 app fixes, throttle key folding, eviction and restart tests, and 3 static iOS configuration checks. |
| Integration, SQL Server, RCSI ON / OFF | **56 passed** each; the API runs as the least-privilege login |
| `sqlcmd` fresh install + idempotent re-run (now with db/16) | OK (31 script runs), from a fresh copy of the scripts |
| Upgrade path (10 steps, now including db/16) | OK |
| db/15 via sqlcmd | OK in all three databases; refuses the `master` database (50153) |
| Browser checks | A failed load (more than 92 days) restores the previous selection, and the message says so; no horizontal scrolling at phone width; no page errors |

**Found during verification:** the first clean run (commit `518a164`) had one failure in the RCSI OFF mode: a `GET` of the machine list was a deadlock victim against a machine delete in another test (409). GET requests are now retried on a deadlock. This run, and two runs before it in that mode, passed, but none hit a deadlock, so the retry path has **not** been exercised by a test. The failed run's output is in `evidence/fable/first_run_518a164_integration_OFF_FAILED.txt`; the closure record describes it.

**iOS:**
* **Not built.** Apple allows iOS builds only on macOS, and this environment is Linux.
* The Android build is unchanged by the iOS parts: same warnings, 0 errors.
* The iOS settings are checked statically by the unit tests: camera reason, no App Transport Security exceptions, Keychain group equal to the application id, and the iOS target being opt-in.

## 11. UI/UX review and redesign (commit `84567bc`)

Fresh clone of `84567bc588c788d6f755b820fd64075fdb063bfd`, 27 Nov 2026, same environment. Raw output: [`docs/evidence/design/`](evidence/design/).

| Suite | Result |
|---|---|
| Build incl. Android | **0 errors**, 135 warnings (all in the recovered `Quality.Mobile.Core`) |
| Debug APK | SHA-256 `a06bfcff…1a33` |
| Unit tests | **166 passed** (18 new for the app design: two-step entry form, summary navigation and plurals, status tones, reject prompt, confirmation details) |
| Integration RCSI ON / OFF | **56 passed** each (includes the new phenomenon-rate assertion) |
| sqlcmd fresh install, upgrade path, seed check | OK |
| Browser checks (`visual_checks.txt`) | no horizontal scroll at 1440, 900, 412 (Pixel 7) and 360 px; Top machines fits on the tablet layout; Back undoes a drill-down; no page errors |

The Fable UI reviewer recomputed **2,416 displayed numbers** against the API with **0 mismatches**.

**Images:**
* before/after comparisons for the dashboard: `compare-desktop.png`, `compare-phone.png`;
* the dashboard in dark mode;
* the redesigned app screens as mock-ups drawn from the new XAML (`app-*-mockups.png`). These are **not device screenshots**: the app has not been run on a device or emulator.

## 12. Fourth full review (commit `49ef2d2`)

Fresh clone of `49ef2d2e806931b8438c92fea82f8dae43816813`, 28 Nov 2026, same environment. Raw output: [`docs/evidence/review4/`](evidence/review4/).

| Suite | Result |
|---|---|
| Build incl. Android | **0 errors**, 135 warnings (all in the recovered `Quality.Mobile.Core`) |
| Debug APK | SHA-256 `14bdb04f…d363` |
| Unit tests | **166 passed**. The draft-restore test now checks what the Save button reads on each change notification; it fails without the fix. |
| Integration RCSI ON / OFF | **56 passed** each. The phenomenon-rate test uses a real GDC phenomenon: GDC production only, 0% with no rejections. |
| sqlcmd fresh install, upgrade path (stricter assertions), seed check | OK |
| Browser checks (`visual_checks.txt`) | no horizontal scroll at any tested width; no touch target under 44 px; Back undoes a drill-down; a failed load keeps the previous selection; no page errors |

**First run of this round:** the integration suite failed once, in both modes, because the test still used a made-up phenomenon id. With the stage-mapping fix, a made-up id has no shops. The test was corrected; the code was right.

## 13. Dashboard desktop app (commit `31e6ef8`)

Clean clone of `31e6ef8`, fresh databases, script `verify3.sh` (output in `docs/evidence/desktop/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects) | 0 errors, 135 warnings (all in the recovered Mobile.Core, unchanged) |
| Unit tests | 166 / 166 passed |
| Integration tests, RCSI ON | 57 / 57 passed (new: `Desktop_app_manifest_icons_and_service_worker_are_served`) |
| Integration tests, RCSI OFF | 57 / 57 passed |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `9725fe0c…5787` |

Browser check in Chromium (`docs/evidence/desktop/pwa.js`, result `installability.json`):
* `Page.getInstallabilityErrors`: **none**; manifest parsed with no errors.
* Service worker active with scope `/dashboard/` and controlling the page after reload.
* Saved files: the 13 dashboard files (pages, CSS, JS, manifest, icons). **`/api` responses saved: 0.**
* "Install app" shown when the browser offers installation (simulated, since headless Chromium does not fire the prompt); phone width 390 px still has no sideways scroll.

Not tested: installing on a real Windows PC in Edge over the plant HTTPS certificate, and the `WebAppInstallForceList` policy.

## 14. Fifth full review (commit `f6055c3`)

Clean clone of `f6055c3`, fresh databases, script `verify3.sh` (output in `docs/evidence/review5/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects) | 0 errors, 137 warnings: 133 in the recovered Mobile.Core and 4 nullable warnings in the new test file, removed in the next commit (test-only annotation; those 3 tests re-run and pass) |
| Unit tests | 171 / 171 passed (5 new) |
| Integration tests, RCSI ON / OFF | 60 / 60 passed each (3 new) |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `555de1ee…9741` |

**Mutation check:** the new tests fail on the code before the fixes. That is 3 of the 5 unit tests (the summary and reopened-form tests; the other two test the new per-machine, expiring save memory) and all 3 integration tests.

**Browser checks** (`docs/evidence/review5/fix5.js`, result `browser_checks.json`):
* the badge reads "… fewer vs …";
* on an 89-day range the last two axis labels are at least 48 px apart;
* focus moves to the first new row after "Show all"/"Show more";
* a clicked machine keeps its code in the chip on an empty range;
* a 503 for `labels.html?x=1` is answered from the saved copy;
* saved keys have no query strings, and 0 `/api` responses are saved;
* no console errors.

## 15. Complete Fable review after the fifth Sonnet review (commit `1ce130d`)

Clean clone of `1ce130d`, fresh databases, script `verify3.sh` (output in `docs/evidence/fable2/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects) | 0 errors, 137 warnings (all in the recovered Mobile.Core). The 2 added by this round's edits are removed in the next commit (back to 135). That commit only adds null annotations; after it, the 178 unit tests re-run and pass. |
| Unit tests | 178 / 178 passed (7 new) |
| Integration tests, RCSI ON / OFF | 61 / 61 passed each (1 new) |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `0f3386a0…c31c` |

**First verification run (commit `9a4a41c`), recorded as it happened.** With READ_COMMITTED_SNAPSHOT OFF, 1 of 61 tests failed: the production-count upload test (`docs/evidence/fable2/verify-first-run/`).
- **Cause:** the new refused-delete test also uploaded production counts, in parallel with that test. The two uploads deadlocked, and the API answered the victim with 409 "Someone else was changing the same data at the same moment. Please try again." That answer is correct behaviour, but it made the other test fail.
- **Fix (`1ce130d`):** the new test now makes the machine "in use" with a saved entry instead.
- **Re-check:** the RCSI-OFF suite was run 3 times locally (61/61 each), then the clean-clone run above. The new test still fails on the code before the fix.

**Mutation check:**
- 4 of the new unit tests are the reviewer's probe tests, which failed on the code before the fixes.
- The integration test `A_refused_delete_…` fails on the code before the fix.

**Browser checks** (`docs/evidence/fable2/fable6.js`, result `browser_checks.json`):
- a failed start shows "Try again" and recovers; "Numbers as of" is shown;
- a calendar served one day later moves To and its limit;
- a future "To" in a link is clamped;
- the quick-range focus ring is drawn inside (offset −3 px);
- an entries-list error is an alert;
- after a 401 the message "Your session has expired" shows and focus is on the username;
- a 26-day range on a 360 px phone shows the newest day;
- at 1024 px the filter bar is one row (90 px, was 140);
- the dark `theme-color` is set; installability errors: none; console errors: none.

## 16. Sixth full review (commit `d780eda`)

Clean clone of `d780eda`, fresh databases, script `verify3.sh` (output in `docs/evidence/review7/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects) | 0 errors, 135 warnings (all in the recovered Mobile.Core; same as before this round) |
| Unit tests | 180 / 180 passed (2 new) |
| Integration tests, RCSI ON / OFF | 62 / 62 passed each (1 new) |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `51eaaaa2…4ab0` |

**Mutation check:**
* the 2 new unit tests (the first is the reviewer's probe) and the new integration test fail on the code before the fixes;
* `A_reopened_form_shows_…` also failed on the old code, but only because the notice text was changed on purpose.

**Database outage, live** (`docs/evidence/review7/outage_recovery.sh`): SQL Server was stopped under the running demo API while it received traffic, then started. With the fix, `/api/health/ready` was "ok" again within **10 s** of the databases being online, without restarting the API. Before the fix it was still "unavailable" after more than 30 s, and the API was then restarted, so recovery without a restart was not measured.

**Browser checks** (`docs/evidence/review7/sonnet7.js`, `browser_checks.json`):
* a picked day stays when "today" moves on, and a 7-day range follows;
* "Show" after a failed start retries, and focus goes to the shop field after "Try again";
* a failed first load offers "Try again" and recovers;
* the kept-selection message has a full stop;
* the labels page shows "Your session has expired";
* no console errors.

## 17. Fixes after the independent Astra (Codex) review (commit `918600a`)

Clean clone of `918600a`, fresh databases, script `verify3.sh` (output in `docs/evidence/astra/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects) | 0 errors, 135 warnings (all in the recovered Mobile.Core; unchanged) |
| Unit tests | 184 / 184 passed (3 new acceptance tests; 3 tests rewritten for the new "settle with the server" rule) |
| Integration tests, RCSI ON / OFF | 64 / 64 passed each (2 new; the shifts test now also covers an empty table) |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `820e268e…f865` |

**Acceptance (Astra's wording):** "one stored entry after a lost acknowledgement, a shift break, and an app restart". The test `Lost_answer_then_shift_break_and_app_restart_leaves_exactly_one_stored_entry` runs against a fake server that stores entries by submission id: the answer is lost, 45 minutes pass, the app restarts (a new store from the same device storage), and the reopened form shows "recorded as entry #1" with one stored entry. A save that never arrived is sent exactly once after a restart.

**Mutation check:**
- The report test fails on the old report code (breakdown 100 instead of 200).
- The shifts test fails on the old guard (empty table accepted).
- The new mobile tests use APIs that did not exist before (device storage, the lookup, Start a new rejection), so they cannot run on the old code. The behaviour they replace is recorded in Astra's report.

**Browser checks** (`docs/evidence/astra/astra.js`, `browser_checks.json`):
* a clean selection shows 0.00% with "no rejected parts", and no missing warning;
* incomplete counts show "⚠ Counts received for 40 of 63";
* a CSV with `1,200` is refused at line 2 before anything is sent, and Save stays disabled;
* a link to a retired shift keeps it (an inactive shift D was added to the demo database);
* the entries list leaves out a shop that the totals leave out;
* no console errors.

## 18. Fixes after the Astra recheck (commits `a7d2cec`, `c97df79`)

Clean clone and fresh databases for each commit, script `verify3.sh`:

| Check | `a7d2cec` (`docs/evidence/astra-recheck/verify/`) | `c97df79` (`docs/evidence/astra-recheck/verify-c97df79/`) |
|---|---|---|
| Build (.NET 10, all projects) | 0 errors, 135 warnings | 0 errors, 135 warnings |
| Unit tests | 189 / 189 | 190 / 190 |
| Integration tests, RCSI ON / OFF | 66 / 66 each | 66 / 66 each |
| Fresh install, upgrade path, import check | exit 0 | exit 0 |
| Debug APK SHA-256 | `5fcb1af9…9a0a` | `da30f186…b76` |

`c97df79` keeps pending saves written by the previous version (no server recorded); the new unit test fails without that fix.

**RCSI OFF failure in the final run:** `SettingRuleTests` got 409 from a report read (`/api/reports/totals`). The API log shows
the read chosen as SQL Server's deadlock victim (error 1205) three times, which exhausts the API's two read retries. Readers and
writers deadlock only without `READ_COMMITTED_SNAPSHOT`; it happened under parallel tests on a host also running the guard check.
Three repeat runs of the suite with RCSI OFF passed 74 / 74 (`verify/integration_OFF_repeat.txt`); the earlier clean-clone run of
`f3179f8` also passed 74 / 74 with RCSI OFF. The runbook now says to keep RCSI on in production. **Guard checks:** the new mobile tests use store features that did not exist before, so each guard was disabled in turn instead:
* reviving answered or abandoned ids;
* the server namespace;
* durable storage before sending;
* the old-format migration.

Each time, the matching test failed. The integration test for historical completeness fails when the roster rule is set back to today's machine list.

**Browser checks** (`docs/evidence/astra-recheck/astra2.js`, `browser_checks.json`):
* when the totals leave GDC out, the entries are asked again with `excludeShops=GDC`; the list has no GDC rows and is not empty;
* a `shift=N-1` link is kept and sent (an inactive shift `N-1` was added to the demo data);
* with the rate undefined, the note still shows "⚠ Counts received for 1 of 2";
* no console errors.

## 19. Fixes after Astra's second recheck (commit `2be0c24`)

Clean clone of `2be0c24`, fresh databases, script `verify3.sh` (output in `docs/evidence/astra-recheck2/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects) | 0 errors, 135 warnings (all in the recovered Mobile.Core; unchanged) |
| Unit tests | 195 / 195 passed (6 new) |
| Integration tests, RCSI ON / OFF | 68 / 68 passed each (2 new) |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `81505ce3…d685` |

**Two earlier clean-clone runs failed, recorded as they happened** (`docs/evidence/astra-recheck2/verify-first-run/`). Both failed 1 test with READ_COMMITTED_SNAPSHOT OFF:
* **`bfb834b`:** a production-count upload deadlocked with a machine deletion, a real cycle between two administrator actions. Fixed in `1091590` with an application lock. The new 10-round concurrency test fails in round 1 without the lock (3 of 3 runs).
* **`1091590`:** the upload's validation read, which ran before the lock, deadlocked with a deletion. Fixed in `0389103`: the whole upload runs inside the locked transaction.

After each fix, the suite was run 3 times with RCSI OFF and once with RCSI ON (68/68 each), followed by the clean-clone run above.

**Guard checks** (each disabled in turn; the matching tests fail):
* a send recorded even when the id was marked answered;
* old-format origin not assumed;
* path case kept;
* roster at the exact day-start instant;
* created-inactive machines not expected;
* deleted machines kept;
* completeness without counts.

**Loader:** `db/10` dry run on SQL Server 2022. `OldValue {"IsActive":true}` is recorded, hyphenated codes such as `NEWM-1` are accepted, and the dry run rolls back.

**Browser checks** (`docs/evidence/astra-recheck2/astra3.js`, `browser_checks.json`):
* a date edited during a load does not reach that load's second entries request (both requests used 2026-11-27);
* "No production counts received yet. ⚠ Counts received for 0 of 2";
* no console errors.

## 20. Fixes after Astra's third recheck (commit `fc01691`)

Clean clone of `fc01691`, fresh databases, script `verify3.sh` (output in `docs/evidence/astra-recheck3/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 135 warnings (all in the recovered Mobile.Core; unchanged) |
| Unit tests | 202 / 202 passed (7 new) |
| Integration tests, RCSI ON / OFF | 69 / 69 passed each (1 new) |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `de87653c…c5f` |

**Guard checks:** each guard was disabled in turn and the matching test failed:
* overlapping attempts;
* the draft bound to its server;
* the old-format origin;
* the uncertain roster guess.

**Not tested here:** durable storage on a phone. The fsync'd file replaces Android Preferences (`apply()`), and the unit tests cover a failed write; a release-signed Android device check is in the pilot gate.

**Browser checks** (`docs/evidence/astra-recheck3/astra4.js`, `browser_checks.json`):
* an explicit 0 today shows "Production counts show 0 produced", not "no counts received";
* after a failed refresh, the controls and the link return to the dates actually shown (2026-11-27);
* no console errors.

## 21. Fixes after Astra's fourth recheck (commits `d7d7dba`, `a771f9d`)

Clean clone of `a771f9d`, fresh databases, script `verify3.sh` (output in `docs/evidence/astra-recheck4/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 135 warnings (all in the recovered Mobile.Core) |
| Unit tests | 207 / 207 passed (5 new; 3 older tests updated to the stricter "only stored settles" rule) |
| Integration tests, RCSI ON / OFF | 69 / 69 passed each |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `3a2d8e98…32bc9` |

**First clean-clone run (`d7d7dba`), recorded as it happened** (`docs/evidence/astra-recheck4/verify-first-run/`): 1 failure with RCSI OFF, plus 1 extra warning.
* The failing test (seed re-run) compared the re-seeded code with the highest FINAL code *after* the seed, and a parallel concurrency test can raise that code. In `a771f9d` the test requires a new code above every code that existed before the seed.
* The warning came from an unused field, now removed.
* The RCSI-OFF suite was then run twice locally (69/69 each), followed by the run above.

**Guard checks** (each disabled in turn; the matching tests fail):
* stored-only settlement;
* "may have been delivered" after a restart;
* the in-memory outcome kept when its write fails;
* the draft taking its request's server;
* an unreadable file blocking sends.

**Durable write** (`docs/evidence/astra-recheck4/strace_durable_write.txt`, Linux): file `fsync` → `rename` → directory `open` → directory `fsync`. Power loss and a phone are **not tested**.

**Browser checks** (`docs/evidence/astra-recheck4/astra5.js`, `browser_checks.json`):
* with the calendar refresh held open, a date typed after Show did not reach the request or the link (both kept 2026-11-27);
* a 7-day range still follows "today";
* the third-recheck checks still pass;
* no console errors.

## 22. Fixes after Astra's fifth recheck (commit `1008720`)

Clean clone of `1008720`, fresh databases, script `verify3.sh` (output in `docs/evidence/astra-recheck5/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 135 warnings (unchanged; all in the recovered Mobile.Core) |
| Unit tests | 214 / 214 passed (7 new; 2 older tests updated to format 4) |
| Integration tests, RCSI ON / OFF | 69 / 69 passed each |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `a50fd179…ae483` |

**Guard checks** (each disabled in turn; the matching tests fail):
* settling another unsettled save before sending;
* opening the file directly (with `File.Exists` restored, the unreachable-path test fails);
* trusting format 3;
* claiming the origin before handling a receipt.

**Browser check** (`docs/evidence/astra-recheck5/astra6.js`, `browser_checks.json`):
* two Show presses whose calendar refreshes finished in reverse order: the latest selection (2026-11-25) reached the totals, the entries, the controls and the link;
* the third- and fourth-recheck checks still pass;
* no console errors.

**Not tested:** a release-signed Android device, power loss, the iOS build, RJWL servers.

## 23. Fixes after Astra's sixth recheck (commit `8920da6`)

Clean clone of `8920da6`, fresh databases, script `verify3.sh` (output in `docs/evidence/astra-recheck6/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 135 warnings (unchanged; all in the recovered Mobile.Core) |
| Unit tests | 219 / 219 passed (5 new; 1 updated to the inspector's choice) |
| Integration tests, RCSI ON / OFF | 69 / 69 passed each |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `2df300d0…d9495` |

**Guard checks** (each disabled in turn; the matching test fails):
* a read failure in `BeginSend` stopping that Save;
* a declined origin being remembered.

**Browser check** (`docs/evidence/astra-recheck6/astra7.js`, `browser_checks.json`):
* the older click's calendar answer (29 Nov, shift C) arrived after the newer one's (30 Nov, shift A);
* the status line and the date limit stayed at 30 Nov / A, and the latest selection reached the link;
* on `0ba2094` the same check rolls back to 29 Nov / C;
* the fourth- and fifth-recheck checks still pass;
* no console errors.

**Not tested:** a release-signed Android device, power loss, the iOS build, RJWL servers.

## 24. Fixes after Astra's seventh recheck (commit `43a37cc`)

Clean clone of `43a37cc`, fresh databases, script `verify3.sh` (output in `docs/evidence/astra-recheck7/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 134 warnings (one fewer than before; all in the recovered Mobile.Core) |
| Unit tests | 223 / 223 passed (4 new; 3 updated for the two-step "another server" answer) |
| Integration tests, RCSI ON / OFF | 69 / 69 passed each |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `890acfc2…845ff7` |

**Guard checks** (each disabled in turn; the matching test fails):
* a dismissed origin question counted as "another server";
* the inspector/server/form check;
* the request built from the stored payload;
* "different rejection" decisions scoped to one entry.

**Browser check** (`docs/evidence/astra-recheck7/astra8.js`, `browser_checks.json`):
* a "7 days" click whose calendar read was held, then Show for 23–27 Nov: the controls, link and report stayed at 23–27 Nov;
* on `7eb28a5` the older click replaced them with 23–29 Nov;
* the fourth- to sixth-recheck checks still pass;
* no console errors.

**Not tested:** a release-signed Android device, power loss, the iOS build, RJWL servers.

## 25. Fixes after Astra's eighth recheck and the complete Fable review (commits `1f6ddd6`, `5845964`)

Clean clone of `5845964`, fresh databases, script `verify3.sh` (output in `docs/evidence/fable-review7/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 134 warnings (unchanged; all in the recovered Mobile.Core) |
| Unit tests | 233 / 233 passed (10 new: 5 for the eighth recheck, 4 Fable probes, 1 Home notice; 4 older tests updated) |
| Integration tests, RCSI ON / OFF | 69 / 69 passed each |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `506acb59…c3276b` |

**Guard checks for the eighth recheck** (each disabled in turn; the matching tests fail):
* a receipt settled before the answer;
* no operation token or sign-in check;
* a lookup that erases other inspectors' drafts;
* a decision bound to the id only.

**Fable review:** its four probe tests (originals in `docs/evidence/fable-review7/Probe*.cs.txt`) failed on `1f6ddd6`. They pass on `5845964` as `FableReview7Tests.cs`. One probe's final assertion assumed a blank form; the earlier unsettled save is correctly shown instead, and the test asserts that.

**Browser checks:**
* `docs/evidence/astra-recheck8/astra9.js`: a day picked in the trend table wins over an older quick range. On `3126764` it was replaced by 23–29 Nov.
* `astra4.js` to `astra8.js` still pass;
* no console errors.

**Not tested:** a release-signed Android device, power loss, the iOS build, RJWL servers. The server and dashboard parts of the Fable review were by reading.

## 26. Mobile save and recovery redesign, and Astra's ninth recheck (commits `52a105c`, `50dd4f1`)

Clean clone of `50dd4f1`, fresh databases, script `verify3.sh` (output in `docs/evidence/redesign/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 134 warnings (unchanged; all in the recovered Mobile.Core) |
| Unit tests | 253 / 253 passed (20 new: 8 for Astra's ninth recheck, the interleaving simulator, 3 for the server-change rule, 8 for the possible-duplicates report; 5 older tests rewritten to the redesign's rules) |
| Integration tests, RCSI ON / OFF | 70 / 70 passed each (1 new: possible-duplicates report, incl. 403 for inspectors) |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `1c99d855…45a1` |

**Interleaving simulator** (`MobileRecoverySimulatorTests`; 60 seeds in the normal suite):
* **Seeds 1–2,400 pass** on `50dd4f1` (`docs/evidence/redesign/simulator_2400_seeds.txt`).
* It found eight defects during the round (S1–S8 in FINDINGS_CLOSURE); each was replayed with `RJ_SIM_FIRST=<seed> RJ_SIM_RUNS=1 RJ_SIM_VERBOSE=1` and fixed.
* A seed that stops making progress for 30 s fails as "hung" instead of stalling the run.

**Guard checks** (`docs/evidence/redesign/mutation_check.txt`): each guard was disabled in turn in a copy of the code, and its test fails:
* read-only gate;
* opening check bound to its visit;
* receipts matched at Save;
* hidden form restoring a draft;
* sign-out bound to its sign-in;
* late receipt routed to its owner;
* Home "could not check";
* certain failure keeping the record;
* unsettled save never overwritten (the simulator fails);
* server change blocked.

**Browser check** `docs/evidence/redesign/astra10.js`. Starting on 23 Nov, a held *7 days* click, then the tab is shown again and the network comes back:
* on `fd0158e` the background refresh wins (23 Nov alone, as Astra reported): `astra10_fd0158e.json`;
* now the 23–29 Nov range wins in the controls, link and totals: `astra10_new.json`;
* no console errors.

**Not tested:** a release-signed Android device (including the release test pair in the design, §2), power loss, the iOS build, RJWL servers. The simulator covers storage **read** failures; storage **write** failures are covered by the existing unit tests.

## 27. Astra's tenth recheck (commits `e649096`, `29daee2`, `3b3eb24`)

Clean clone of `3b3eb24`, fresh databases, script `verify3.sh` (output in `docs/evidence/tenth-recheck/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 133 warnings (all in the recovered Mobile.Core) |
| Unit tests | 267 / 267 passed (14 new for the tenth recheck; 5 older tests rewritten to the new rules) |
| Integration tests, RCSI ON / OFF | 71 / 71 passed each (1 new: possible-duplicates pair across the production-day change) |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `c064b2cb…b661` |

**Earlier clean clone of `29daee2`, RCSI OFF** (`docs/evidence/tenth-recheck/verify-29daee2/`): the first run passed **70 / 71**. The failing test was `Q7_retry_with_changed_remarks_is_a_conflict_identical_retry_is_a_replay`, which predates this round. Its setup request for the machine list got 409 while the simulator was running alongside on the same machine. That matches the API's "busy" answer while a parallel test holds the machine/production-count lock with RCSI off. The rerun on the same clean clone passed 71 / 71. It is recorded as a timing failure under load, not hidden.

**Tenth-recheck tests on the reviewed code:**
* Each of the 14 new tests **fails** when built against the app code of `aeec89f` (`tests_on_aeec89f.txt`).
* **Guard checks:** 16 / 16. Each new guard was disabled in turn in a copy of the code, and its test fails (`mutation_check.txt`).

**Simulator** (rebuilt; 60 seeds in the normal suite):
* **Seeds 1–2,400 pass** on the final app code (`simulator_2400_seeds.txt`). Seed 1741 found that S12 also applied after a re-sign-in, and seed 1485 hung in the simulator itself; both were fixed before this run.
* During the round it found S9–S12 (app defects, all fixed); 5 older tests were rewritten to the new rules, one more (`A_reopened_form_keeps_the_adopted_id…`) because the stored id now leaves the first form. It also exposed four faults of its own, which were fixed in the simulator:
  * identity mapping when the app restores a copy;
  * the confirmation page was not modelled;
  * a copy kept in the same step as a hand-over was attributed to the wrong rejection;
  * a blocking reappearance hung one seed.

**Browser checks:**
* `docs/evidence/tenth-recheck/astra11.js`: Show 24 Nov is held, 25 Nov is typed, then the tab is shown again. On `aeec89f` 25 Nov is requested and shown; now only 24 Nov is.
* `astra10.js` still passes.
* No console errors.

**Not tested:**
* a release-signed Android device (the release test pair in the design, §2);
* power loss;
* the iOS build;
* RJWL servers.

## 28. Astra's eleventh recheck (branch `claude/mobile-recovery-eleventh-recheck`)

Clean clone of `7ba085a`, fresh databases, script `verify3.sh` (output in `docs/evidence/eleventh-recheck/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 133 warnings (all in the recovered Mobile.Core) |
| Unit tests | 287 / 287 passed (20 new: 18 in `MobileEleventhRecheckTests.cs`, a Z3 open-copy test and a possible-duplicates replacement test) |
| Integration tests, RCSI ON / OFF | 71 / 71 passed each |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `df2e437c…1e7d` |

**Eleventh-recheck tests:**
* **Guard checks:** 17 / 17. Each new guard was disabled in turn in a copy of the code, and its test fails (`mutation_check.txt`).
* The tests were not rebuilt against the app code of `bd09dd3`: most of them use store members added in this round (the *Pressed* flag, versioned receipts, `HasKept`, `IsInFlight`), so they do not compile there. The guard checks above are the evidence that each test detects its defect.

**Simulator** (upgraded; 60 seeds in the normal suite):
* **Seeds 1–2,400 pass** on the final app code (`simulator_2400_seeds.txt`).
* During the round it found S13–S15 and the in-flight variant of S14 (app defects, all fixed), and four faults of its own (see FINDINGS_CLOSURE).

**Browser checks:**
* `docs/evidence/eleventh-recheck/astra12.js`: the first report fails, 25 Nov is typed without Show, and the dashboard reconnects. On `bd09dd3` 25 Nov is requested and shown (`astra12_bd09dd3.json`); now the last requested selection is used (`astra12_new.json`).
* `astra10.js` and `astra11.js` still pass (`rerun_astra10.json`, `rerun_astra11.json`, `rerun_astra12.json`, run on the final code).

**Not tested:**
* a release-signed Android device (the release test pair in the design, §2);
* a real PR #4-format file produced on a handset (the H6 test writes the PR #4 receipt format directly);
* power loss;
* the iOS build;
* RJWL servers.

## 29. Astra's twelfth recheck and decision 13 (branch `claude/twelfth-recheck-zero-count`)

Clean clone of `41b8a06`, fresh databases, script `verify3.sh` (output in `docs/evidence/twelfth-recheck/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 133 warnings (all in the recovered Mobile.Core) |
| Unit tests | 296 / 296 passed (9 new in `MobileTwelfthRecheckTests.cs`) |
| Integration tests, RCSI ON / OFF | 72 / 72 passed each (1 new: the zero-count rule with Astra's worked example; 2 updated to the new rule) |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `fb2263e7…29f3` |

**First clean clone, of `673f275`** (`verify-673f275-first-run/`): **71 / 72** in both RCSI modes. The failing test was `Production_counts_upload_is_validated_all_or_nothing_and_drives_the_rate`, an older test that still asserted the old rule: coverage 8/12, with rejects on a 0-produced shift left out. Before that commit only the two rate tests had been run. The test was updated to decision 13 (12 / 1800, coverage 1, that machine alone has no rate) in `41b8a06`. This is a rule change recorded in the test, not a timing failure.

**Guard checks:** 10 / 10 (`mutation_check.txt`). Each new guard was disabled in turn in a copy of the code, and its test fails. This covers the 9 mobile guards and the zero-count rule, which was run against SQL Server.

**Simulator** (60 seeds in the normal suite):
* **Seeds 1–2,550 pass** on the final app code (`simulator_2550_seeds.txt`).
* It was upgraded along Astra's limits:
  * twins are suppressed only while the save may have been delivered, with Start new otherwise;
  * confirmation pages can be held, opened, failed, or killed while held;
  * the storage-error identity is captured at the event;
  * lookups enforce ownership.

**Browser checks** (final code):
* `zero_count_rate.js` passes: "5.00%", "5 rejected of 100 produced · incl. 3 on shifts with no production · 4 left out (no production count)", and one "No production" row.
* `astra10.js`, `astra11.js` and `astra12.js` still pass (`rerun_*.json`).

**Shared analysis dashboard (page version 8):** the upload acceptance run and the live access check are in `dashboard/README.md`.

**Not tested:**
* a release-signed Android device;
* a real installed-version upgrade on a handset (the PR #5 file in T2 is produced by the current writer with the flag removed);
* power loss;
* the iOS build;
* RJWL servers;
* the final 1–30 November workbook.

## 30. Astra's thirteenth recheck (branch `claude/thirteenth-recheck`)

Clean clone of `375df87`, fresh databases, script `verify3.sh` (output in `docs/evidence/thirteenth-recheck/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 133 warnings (all in the recovered Mobile.Core) |
| Unit tests | 305 / 305 passed (9 new in `MobileThirteenthRecheckTests.cs`; 2 updated to the new acknowledgement rule) |
| Integration tests, RCSI ON / OFF | 72 / 72 passed each |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `78d8d4ff…61a0` |

This round, the full SQL integration suite was also run **before** the commit: 72 / 72 with RCSI ON.

**Guard checks:** 9 / 9 (`mutation_check.txt`). Each new guard was disabled in a copy of the code, and its test fails.
* For U3, the confirmation page checks its binding twice, once on navigation and once on appearance. Removing either check alone is covered by the other; removing both makes the test fail.

**Simulator** (60 seeds in the normal suite):
* **Seeds 1–2,550 pass** on the final app code (`simulator_2550_seeds.txt`).
* It found S16 at seed 1686: a form reset while its confirmation opened kept the stored id. It is fixed and has a regression test (U9).
* It now models the confirmation page and interleaves 401 and certificate outcomes.

**Browser checks** (final code):
* `zero_only_wording.js` passes:
  * incomplete: "0 produced", "0 produced on reported shifts; 1 machine-shift has no count yet", both reject quantities, and a row reading "0 produced ⚠ incomplete";
  * complete: "No production".
* `zero_count_rate.js`, `astra10.js`, `astra11.js` and `astra12.js` still pass (`rerun_*.json`).

**Shared analysis dashboard (page version 11):** 20 upload acceptance cases behave as intended, and the reader still rebuilds the November tables with 0 differences (`dashboard/README.md`).

**Not tested:**
* a release-signed Android device, including real foreground/background and frame timing around the confirmation page;
* a real installed-version upgrade;
* power loss;
* the iOS build;
* RJWL servers;
* the final 1–30 November workbook.

## 31. Astra's fourteenth recheck (branch `claude/fourteenth-recheck`)

Clean clone of `b377863`, fresh databases, script `verify3.sh` (output in `docs/evidence/fourteenth-recheck/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 133 warnings (all in the recovered Mobile.Core) |
| Unit tests | 313 / 313 passed (8 new in `MobileFourteenthRecheckTests.cs`; `H2_…` updated to the new question) |
| Integration tests, RCSI ON / OFF | 72 / 72 passed each |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `f90102f3…6268` |

**Pre-commit SQL run:** 72 / 72 with RCSI ON, on the working tree before the commit. This time the log is saved: `precommit_sql_integration_ON.txt`.

**Guard checks:** 9 / 9 (`mutation_check.txt`). Each new guard was disabled in a copy of the code, and its test fails.

**Simulator** (60 seeds in the normal suite):
* **Seeds 1–2,550 pass** on the final app code (`simulator_2550_seeds.txt`).
* Confirmation pages now stay on screen across steps.
* It found two app defects, both fixed with regression tests:
  * S17 (seed 1030): an expiry kept unpressed content as pressed;
  * S18 (seed 1188): a twin was merged into a restored pressed entry.
* It also found three faults of its own, all fixed:
  * a page navigation consumed a slow-page hold (seed 308);
  * an injected navigation failure was not caught on the page's buttons;
  * the healing phase never re-read a file whose start-up read had failed (seed 2073).
* Earlier runs of this round failed on these until they were fixed. The figures above are the final run.

**Browser checks** (final code):
* `zero_only_wording.js` passes in three cases: incomplete, complete, and current day with no slots due. Incomplete selections now say "no rate can be calculated from the reported production".
* `zero_count_rate.js`, `astra10.js`, `astra11.js` and `astra12.js` still pass.

**Shared analysis dashboard (page version 12):** 29 upload acceptance cases behave as intended. The November workbook rebuilds with 0 differences, and all ten checks agree (`dashboard/README.md`).

**Not tested:**
* a release-signed Android device (foreground/background and frame timing around the confirmation page);
* a real installed-version upgrade;
* power loss;
* the iOS build;
* RJWL servers;
* the final 1–30 November workbook.


## 32. Astra's fifteenth recheck (branch `claude/fifteenth-recheck`)

Clean clone of `a8c389a` (final app and simulator code), fresh databases, script `verify3.sh` (output in `docs/evidence/fifteenth-recheck/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 133 warnings (all in the recovered Mobile.Core) |
| Unit tests | 327 / 327 passed (14 new in `MobileFifteenthRecheckTests.cs`; `V4_Home…` updated to "Not found yet") |
| Integration tests, RCSI ON / OFF | 72 / 72 passed each |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `94412906…1e4b` |

**Pre-commit SQL run:** 72 / 72 with RCSI ON on the working tree before the first commit (`precommit_sql_integration_ON.txt`). The later commits change only the mobile app and tests.

**Intermittent integration failure (open):** the clean clone of the first fix commit (`9f4ef4b`) had **1 failure with RCSI OFF**: a totals report returned 409 while four simulator batches saturated the CPU. Three idle reruns passed 72 / 72, and the final commit passed 72 / 72 in both modes. No server code changed this round; the cause is not proven (`verify/integration_OFF_intermittent_409_note.txt`). That run's full log was overwritten when the script ran again.

**Guard checks:** 13 / 13 (`mutation_check.txt`). Each guard was disabled in a copy of the code and its named test fails; the unmutated copy passes 326 / 326 (without the long simulator test).

**Simulator** (60 seeds in the normal suite):
* **Seeds 1–2,550 pass** on `a8c389a` (`simulator_2550_seeds.txt`).
* New paths: POSTs commit late; Home's **Check or discard these** runs at any step; every third seed is a focus seed. Per-seed counts are in `simulator_stats.txt`. Over the 2,550 seeds:
  * late commits in 748 seeds;
  * Home checks in 2,030;
  * discarded (watched) saves in 419;
  * questions about them in 62.
* It found four app defects, each fixed with a regression test and a guard:
  * S19 (seed 30): "Use the earlier save" on a discarded save;
  * S20 (seed 36): a twin merged into the form's own kept Save-pressed entry;
  * S21 (seed 2022): a twin replayed into a stored id settled from Home;
  * S22 (seeds 483 and 2526): clearing discarded a restored entry the form had moved off.
* It also found three faults of its own (seeds 36, 672/1992, 777/1401), all fixed in the simulator.
* Earlier runs of this round failed on these until they were fixed. The figures above are the final run.

**Shared analysis dashboard (page version 14, store version 15):**
* The new acceptance cases Z, Z2, AA, AB, AC and AD behave as intended, and the earlier cases A–Y are unchanged (`dashboard/README.md`).
* The November workbook rebuilds all five tables with 0 differences.
* The plant's rule of 30 Nov (machine setting in CR only) is applied: November CR 8,134 (3.68%), overall 7.70%. The two CR checks show the register's 342 setting rejects left out of CR.

**Not tested:**
* a release-signed Android device (Astra's acceptance pair, with Home recovery open and the app backgrounded; foreground/background and frame timing);
* a real installed-version upgrade;
* power loss;
* the iOS build;
* RJWL servers;
* the final 1–30 November workbook;
* whether the live store lets the page fetch published files.

## 33. Astra's sixteenth recheck (branch `claude/sixteenth-recheck`)

Clean clone of `96ea217`, fresh databases, script `verify3.sh` (output in `docs/evidence/sixteenth-recheck/verify/`):

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 133 warnings (all in the recovered Mobile.Core) |
| Unit tests | 333 / 333 passed (6 new in `MobileSixteenthRecheckTests.cs`; `W4_…` updated to the new question) |
| Integration tests, RCSI OFF | 73 / 73 passed (1 new: `SettingRuleTests`) |
| Integration tests, RCSI ON | first run 72 / 73, then 3 reruns at 73 / 73 (see below) |
| Fresh install, upgrade path, import check | exit 0 |
| Debug APK | built, SHA-256 `f1300d96…49d6` |

**Intermittent failure (open):** in the first RCSI ON run, `Round3Tests.A_shop_unreadable_in_one_period_is_left_out_of_both_periods` failed at a fixture step: the login of a supervisor it had just created returned **401**. The three reruns passed 73 / 73 (`integration_ON_first_run.txt`, `integration_ON_rerun1-3.txt`). This round changed no authentication or user code, and the log shows no throttle or lockout message. The cause is not proven. It is recorded with the earlier RCSI OFF 409 for investigation.

**Pre-commit SQL run:** 73 / 73 with RCSI ON, on the working tree before the commit (`precommit_sql_integration_ON.txt`).

**Guard checks:** 5 / 5 mobile guards detected (`mutation_check.txt`); the unmutated copy passes 332 / 332 (without the long simulator test). The report rule is checked too: with the setting transfer disabled, `SettingRuleTests` fails.

**Simulator** (60 seeds in the normal suite):
* **Seeds 1–2,550 pass** on the final app and simulator code (`simulator_2550_seeds.txt`).
* A Home discard exempts only the record asked about, and POSTs are bound to their rejection when sent.
* Per-seed counts are in `simulator_stats.txt`: late commits in 740 seeds, Home checks in 2,030, watched saves in 418, and questions about them in 126.

**Shared analysis dashboard (page version 15, store version 17):**
* The new acceptance cases AE–AL behave as intended, and the earlier cases A–Y and Z–AD are unchanged (`dashboard/README.md`).
* The November workbook rebuilds all five tables with 0 differences.
* The plant's leakage tracker parses with no problems: its Consolidate sheet equals the daily sheets.

**Not tested:**
* a release-signed Android device (Astra's acceptance pair, with Home recovery open and the app backgrounded; foreground/background and frame timing);
* a real installed-version upgrade;
* power loss;
* the iOS build;
* RJWL servers;
* the final 1–30 November workbook;
* the live store's lease under real concurrency;
* whether the live store lets the page fetch published files.

## 34. Analysis release (pilot) and Astra's seventeenth recheck (branch `claude/analysis-release`)

Base: PR #12 at `d125b98`, plus `16dac59` (the seventeenth-recheck fixes). Clean clone of `d074cbf`, fresh databases, script
`verify6.sh` (output in `docs/evidence/analysis-release/verify/`). Synthetic data only.

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 136 warnings (recovered Mobile.Core) |
| Unit tests | **374 / 374** (new: `AnalysisReleaseTests` 30, `MobileAnalysisReleaseTests` 3, seventeenth-recheck `Y1`, `Y2`) |
| Integration tests, RCSI ON / OFF | ON **74 / 74**; OFF **73 / 74** in this run, then **74 / 74** in three repeat runs (see below) (new: `AnalysisDatasetTests`: whole and concurrent publication, refused file, zero-row metadata, 403s; `SettingRuleTests` extended) |
| Fresh install, upgrade path (with db/18), import check | exit 0 |
| End to end (Chromium, fresh synthetic databases, `tools/analysis/e2e/run.sh`) | **50 / 50**: the brief's six outcomes, Fable fixes, no sideways scroll at 390 and 1366 px, no page errors |
| Debug APK | built, SHA-256 `86e4ad7f…4bacc` |

**Pre-commit SQL runs:** 74 / 74 with RCSI ON and OFF on `409d9f8` (the integration test first found that db/15 lacked rights on
the new table; fixed). **Guard checks:** 15 / 15 analysis and app rules detected (`mutation_check.txt`; control 251 / 251).
**Simulator:** seeds 1–2,550 pass on the round-18 mobile code (`round18-base/`). **Fable:** complete check and re-check, all
findings fixed (`fable_check.md`).

**Shared analysis dashboard v16** (published at completion as store version 18): acceptance A–Y, Z–AD and AE–AL unchanged; new
AM–AP as intended (empty-table mixed publication flagged from the column name and from `updated.pub`; Replace refused without a
lease; the month re-read under the lease); November rebuild 0 differences; leak tracker reconciled cell by cell (413 cells).

**Not tested:** a release-signed Android device (including the new "Plant register" card and the browser hand-off); iOS; RJWL
servers; the real November dataset in the app (only synthetic); the shared dashboard's lease under real concurrency.

## 35. Analysis release round r2: Astra's review of PR #13, complete Fable check, design (branch `claude/analysis-release-r2`)

Base: PR #13 (`claude/analysis-release`, head `5267344`). Clean clone of `6a9ab5a`, fresh databases, script `verify7.sh` (output in
`docs/evidence/analysis-release-r2/verify/`). Synthetic data only.

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 136 warnings (recovered Mobile.Core) |
| Unit tests | **388 / 388** (`AnalysisReleaseTests` 41 methods: Astra's nine findings and the Fable check; `MobileAnalysisReleaseTests` 4) |
| Integration tests, RCSI ON / OFF | ON **74 / 74**; OFF **73 / 74** in this run, then **74 / 74** in three repeat runs (see below) (`SettingRuleTests`: GDC entries include the setting entry booked in CNC; `AnalysisDatasetTests`: the bundle records CRAM at machining, PT and final) |
| Fresh install, upgrade path, import check | exit 0 |
| End to end (Chromium, fresh synthetic databases) | **53 / 53** (new: `A1` machining CRAM, `A6` GDC entries, `H3` file-selection race) |
| Debug APK | built, SHA-256 `4745417a…57c260` |

**First clean-clone run (`a1d4365`):** one integration test failed in both RCSI modes. Its one-day bundle had CR and MR but no CRAM
source, which the new completeness rule correctly reports as "Rejection data missing (CRAM)". The fixture now records CRAM
(`f3179f8`); the run is kept in `verify-first-run/`. **Guard checks:** 24 / 24 rules guarded (23 detected as written; G11 now hit a caption-only line and its replacement G11b is detected); control 265 / 265 (`mutation_check.txt`). **Design check:** no page
scroll, no table wider than its container and no clipped chart at 360, 390, 768, 1024 and 1366 px (`design_check/`).
**Fable:** complete check before the branch was updated (0 arithmetic mismatches) and its re-check; all findings fixed
(`fable_check.md`).

**Shared analysis dashboard v17** (published at completion as store version 19): the leak card's test cutoff is the selected
model's own last test; a model without tests shows no casting-date rates (`dashboard-v17/`).

**Not tested:** a release-signed Android device (the "Plant register" card and the browser hand-off); iOS; RJWL servers; the real
November dataset in the app (only synthetic).

## 36. Analysis release round r3: Astra's review of PR #14, complete Fable check, minimal phone text, "Rejection Analysis" (branch `claude/analysis-release-r3`)

Base: PR #14 (`claude/analysis-release-r2`, head `04bd5ee`). Clean clone of `c3cbf08`, fresh databases, script `verify8.sh`
(output in `docs/evidence/analysis-release-r3/verify/`). Synthetic data only.

| Check | Result |
|---|---|
| Build (.NET 10, all projects, incl. Android) | 0 errors, 136 warnings (recovered Mobile.Core) |
| Unit tests | **402 / 402** (new: Astra's ten PR #14 findings, the Fable check, the app's day rollover) |
| Integration tests, RCSI ON / OFF | OFF **74 / 74**; ON **73 / 74** in this run (see below), **74 / 74** in five repeat runs and in the clean clone of `213abc8` |
| Fresh install, upgrade path, import check | exit 0 |
| End to end (Chromium, fresh synthetic databases) | **57 / 57** (new: `M8` late Publish answer, `M9` one active day, `M9b` empty range, `L10` no overlapping labels or marks at 360 px) |
| Debug APK | built, SHA-256 `21ca69a2…d41b` (app name "Rejection Analysis") |

**Clean-clone runs.** `5973525`: all passed except one RCSI OFF test (a report read lost both deadlock retries, as in round r2;
`verify-first-run/`). Reads now get up to six attempts with back-off (`213abc8`); five RCSI OFF runs and the clean clone of
`213abc8` then passed 74 / 74. The final clean clone (`c3cbf08`) adds the app title, logo and a CSS fix; in it one RCSI ON test failed once: a supervisor created a
moment earlier got 401 at sign-in (`SecurityTests.Server_enforces_roles_and_shop_assignment`). Nothing this round touched sign-in;
the cause is not yet explained (not the throttle, which answers 429; the administrator-deactivation test touches administrators
only). It did not recur in five repeat runs (`verify/integration_ON_repeat.txt`) and is logged as a follow-up.
**Guard checks:** 40 / 40 rules guarded (two mutants rewritten to compile and rerun); control 279 / 279 (`mutation_check.txt`). **Fable:** complete check (930 figures, 0 mismatches) and re-check (1,032
figures, 0 mismatches); six medium and ten low findings fixed (`fable_check.md`). **Design:** no overflow at five widths; phone
notes marked only when cut off (`design_check/`).

**Shared analysis dashboard v18** (store version 20): per-model measured-lag cutoff, computed October range, phone notes clamped.

**Not tested:** a release-signed Android device (sign-in logo, Plant register, day rollover); iOS; RJWL servers; the real
November dataset in the app.


## 37. Shared dashboard v21: Astra's v19/v20 findings, daily quality calendar, defect by day, leak by die and casting date (branch `claude/dashboard-v21`)

Base: `claude/analysis-release-r3` (`5b8891c`). This round changes only the shared claude.ai dashboard page; it was published as store
version 23 and read back identical (SHA-256 in `docs/evidence/dashboard-v21/publication_record.json`). No app code changed, so the
round r3 clean-clone results (section 36) stand. Synthetic data only (September 2026 tables and a synthetic workbook in the plant layout).

| Check | Result |
|---|---|
| Page load, four tabs, 1366 / 390 px | no page errors, no sideways scroll |
| Replace against a mock store (R0–R7) | verified only when files, records (revision, full description) and title read back; incomplete metadata fails and is rolled back (created table removed); read-back recorded and shown to readers |
| Chart labels, 7 edge cases × 5 widths | 0 clipped, 0 overlapping, 0 crossing a data line; per-series screen-reader summaries |
| Leak coverage (L1–L7) | unknown test days leave a gap, never 0; plant confirmation closes it; "not known" stays unknown; footnote redrawn on model switch |
| Mutation check | 10 / 10 mutants detected |

November figures: **13 checks, 11 agree, 2 differ** (an earlier review prompt said "12 of 14"; corrected in
`analysis-release-r3/dashboard-v19/publication_record.json`). **Not done:** publishing the new `defect_daily` table (needs an editor's
Upload sheets → Replace under the page's lease); the plant's reply on leak testing for 7–9 and 24–30 Nov.

## 38. Shared dashboard v22: Astra's review of v21 (branch `claude/dashboard-v22`)

Base: `claude/dashboard-v21` (`74111bc`). Page only; published as store version 24 and read back identical. Synthetic data only.
Each of Astra's reproductions is a test.

| Check | Result |
|---|---|
| Replace R0–R10 | a retry after another editor's publication stops without writing (R8); a stored audit with wrong counts is not verified (R9); declared-but-unavailable or inconsistent publications show a banner (R10) |
| Reader W1–W3 | stage activity on a day missing from the register refuses the workbook; blank register cells stay blank and show as unknown in the calendar |
| Leak L1–L10 | the cohort month stays fixed when a later test arrives; days before the first record count; clean runs without failures are shown |
| Labels | 35 renders × 4 fonts, strict overlap test: 0 fails |
| Mutation check | 21 / 21 detected |

**Not done:** publishing the November tables through Replace (editor), and the plant's leak-test reply.

## 39. Shared dashboard v23: Astra's review of v22 (branch `claude/dashboard-v23`)

Base: `claude/dashboard-v22` (`1229c9a`). Page only; published as store version 25 and read back identical. Synthetic data only.

| Check | Result |
|---|---|
| Replace R0–R12b | a delayed undo write lands alone and is reported (R11); paused before it, nothing of the late page lands (R11b); a delayed verifier and a paused record write end "superseded" with the other publication's tables and record intact (R12, R12b); damaged table lists flagged (R10d, R10e) |
| Reader W1–W6 | missing-day scan reads real quantity columns and rows without a model; total-only rows refused; blank warm-up never gives an "exact" CR; month rates withheld with matched-days rates when inputs are blank |
| Leak L1–L12 | the cohort is the dashboard's month whatever another month's volume; a disputed run is "failures unresolved", never clean or 0% |
| Labels | 35 renders × 4 fonts, strict: 0 fails |

**Store limit:** no conditional writes; a write already sent cannot be recalled (detected and reported, R11). **Not done:** the editor's Replace for November; the plant's leak-test reply.

## 40. Shared dashboard v24: stock between stages (branch `claude/dashboard-v24`)

The plant's two WIP workbooks (estimates) are parsed into `wip_snapshots`, with every sheet total checked: 32 of 32 agree on the plant's files. They are shown on a Data & KPIs card as stock counts only: blank where not counted, MIX REWORK kept separate, no rates. Synthetic tests: parser (good and two tampered workbooks), card K1–K5 and 3/3 mutants, v23 suites unchanged. The logo now loads from a store asset, which brought the page under the store's 256 KiB document limit (about 4.5 KB left). Published as store version 26 and read back identical.

## 41. Shared dashboard v25: Astra's review of the WIP card (branch `claude/dashboard-v25`)

Partial stage totals are labelled. Two counts on one date are never added: the importer refuses them, and the card keeps them apart. Stage headings, every subtotal and the grand total are required by the importer. Quantities must be whole wheels, and a refused import keeps the last accepted file. "Not counted" and "Cell blank" are visible on phones, and a load error is named. Card K1–K9 pass; 12 importer cases (9 refused); 14/14 mutants detected; the v23 suites pass on the built page. A build step publishes the comment-stripped page with a check on the stored size: 235,862 of 262,144 bytes. Published as store version 27 and read back identical.

## 42. Shared dashboard v26: Astra's review of v25 and a complete Fable check (branch `claude/dashboard-v26`)

Base: `claude/dashboard-v25` (`d70aa15`). Page and tools only; published as store version 28 and read back identical. Synthetic data only.

| Check | Result |
|---|---|
| Importer, 35 workbook cases | Astra's 7 reproductions and Fable's 13 new ones refused with the earlier import kept current; Excel date cells, a new customer block and an empty sheet accepted; an older import refused unless `--allow-older`; a failure after the table leaves the earlier pair current |
| Builder B1–B8 | only parser-reported script comments removed; markup copied as is; size checked before writing; invalid UTF-8 and bad `--margin` refused |
| Card K1–K13, design D1–D4 | "Side not counted", "Model not listed", "Counted twice"; no sideways scroll at 360/390/768/1024/1366 on any tab; no text under 12 px; touch targets ≥ 44 px |
| Mutation | 54 / 54 detected |
| v23 suites | pass; Replace output identical to v25 |

**Fable check:** confirmed Astra's seven fixes and ~1,300 recomputed figures (no mismatch); its new findings (2 High, 9 Medium, Lows) are fixed or listed with reasons in the evidence README. **Not done:** the plant's WIP answers; the November Replace; the leak-test reply.

## 43. Shared dashboard v27: the plant's die-wise rejection summary (branch `claude/dashboard-v27`)

Base: `claude/dashboard-v26` (`55b0fae`). Page, tools and two new datasets; page published as store version 29 and read back identical. Synthetic data only in Git.

| Check | Result |
|---|---|
| Die-wise importer, 16 cases | every sheet total checked; 13 defects refused with the earlier import kept current; the unexplained casting Total refused unless `--casting-from-columns`, which keeps it alongside |
| Card G1–G10 | every die's figures equal an independent computation; ◆ on differing sheet Totals; no rate without production; "Not reported" never 0; load errors named; no sideways scroll at 360/390/768 |
| Builder B1–B9 | end-of-line and block comments removed by the parser only; syntax trees unchanged |
| Mutation | 36 / 36 detected |
| v26 and v23 suites | pass; Replace output identical to v25 |

**Open:** the plant's recheck of the sheet's casting Total; the WIP answers; the November Replace; the leak-test reply.

## 44. Shared dashboard v28: Astra's review of v27 and a colour-contrast audit (branch `claude/dashboard-v28`)

Base: `claude/dashboard-v27` (`1cf5b9a`). Page, tools and the two die datasets republished; page published as store version 30 and read back identical. Synthetic data only in Git.

| Check | Result |
|---|---|
| Die card G1–G10 | every count includes all recorded rejects; one eligibility rule for rates, bars and the average; the empty chart's label reset; a defect list from another import withheld |
| Contrast audit | every tab, light and dark, 360/390/768/1366 px, gradients at their worst stop: 0 of 11,282 text measurements below WCAG minimums (v27: the hero "Above" badges at 1.04:1) |
| Die importer, 22 cases; WIP importer, 36 cases | lost or renamed columns refused against a reviewed layout (with the override too); wrong %; totals without detail; imports serialized |
| Builder B1–B10 | scripts found by an HTML parser; text in `<textarea>`, `<title>` and comments untouched |
| Mutation | 50 / 50 detected |
| v26 and v23 suites | pass; Replace output identical to v25 |

**Open:** the plant's recheck of the casting Total; a minimum volume for any die ranking; the WIP answers; the November Replace; the leak-test reply.


## 45. Shared dashboard v29: the page split into store documents, Astra's review of v28 and a complete Fable check (branch `claude/dashboard-v29`)

Base: `claude/dashboard-v28` (`535249b`). The page is trimmed and stored as seven documents named by SHA-256. It was published as store version 31 in this order: tables, then parts (each read back), then `index.html` (pinned and read back). A Fable check ran before publishing, and a private test dashboard with synthetic data proved the split loading on the live dashboard type first. A second complete Fable check, on the published page, found nothing High and four Medium; all were fixed and republished as store version 32 (`tools/check_publish_plan.py` planned the write and verified all seven files). Synthetic data only in Git.

| Check | Result |
|---|---|
| Builder B1–B17 | trimming proved by syntax trees, the generated stylesheet and the HTML tree; registration on each script's last line with its hash; refusals (`defer`/`async`/`integrity`/`nomodule`, a script in `<template>` or `<svg>`, a `<style>` in `<template>` or with `media="print"`, keep-inline placement, no load check, `@charset`, an unclosed `url(`, a foreign output folder); a comment's line kept; only files an earlier MANIFEST names are replaced; the build is byte-for-byte reproducible |
| Load check L1–L13 | a missing, cut-short or stale part (script or stylesheet) is named, the first missing script as the cause; parts run out of order are reported; a late part (even after 14 s) clears the warning; the warning is a drawing stored empty, visible, role="alert", ≥ 4.5:1, and fits at 360 px |
| Die card G1–G30 | `defect_rows` reconciliation (empty, short, missing or unloaded defect table withheld; totals disagreeing on the count, or a quantity that is not a whole number, withheld); "All dies" "Not reported" / "N counted" + "M dies blank"; Total's left-out rejects include one-stage dies; the table fits at 1366 in every state and shows that it scrolls at 768/1024; labelled reference line; and, against the suite's own computation, the weighted model average, its label and the bar colours, the note's counts, the month heading, another month's defect table, two months in the totals, a failed defect table, the ◆ tooltip, the foot line at 360, defect rows under an unreported stage |
| Contrast audit | every tab, light and dark, 360/390/768/1024/1366 px, gradients sampled, strokes, phone labels and aria-hidden text measured: 0 of 16,184 below the minimums; self-test X0–X3 passes |
| One-writer check (`harness/v29stray.js`) | no DOM write outside a drawing while the page loads or during 121 clicks and selections at 1366 and 390 px (the live type had flagged the tab rail's `data-` attribute; fixed) |
| Die importer, 31 cases; WIP importer, 37 cases | OS lock; candidate/approved layouts pinned by file hash in the repository list only (forged, re-hashed, unlisted, `--approved-list` refused; the list used recorded); % controls; older and future months (die and WIP); case-insensitive duplicate dies and models |
| Mutation | **105 / 105 detected** after the second Fable check (75 earlier mutants with updated anchors plus 30 for its fixes): 104 on the first run; G-aa (Hero and Bajaj counts swapped) survived only because the synthetic tables hold 2 of each, and G22 now uses an uneven mix; every unmutated baseline passes first (`results/mutation_result.json`). Before the second check: 75 / 75 after six tests were strengthened |
| Design D1–D4, WIP K1–K13, v23 suites | pass; Replace output identical to v25 |
| Live | test dashboard (synthetic): no fault after the two fixes; real dashboard: tables version 3, parts and page (store version 32) read back equal to `build/`; the dashboard type's own check of the published page: **passed**, nothing in `runs` (v28's had failed on three headings) |

**Open:** the plant's recheck of the casting Total (the layout approval is interim); a minimum volume for die rankings (Astra: 2,000 wheels, for RJWL); the plant reviewer's AA recheck; the WIP answers; the November Replace; the leak-test reply.

## 46. Shared dashboard v30: Astra's review of v29 and the morning-meeting redesign, first release (branch `claude/dashboard-v30`)

Base: `claude/dashboard-v29` (`ea71782`). v30 does two things:
- It fixes Astra's review of v29: one High, six Medium and one Low finding, plus her notes on the tests.
- It ships the first release of the owner's redesign for the morning quality meeting:
  - card-level source labels;
  - the Overview's daily loss trend and loss breakdown;
  - the die chart's "Rejected wheels | Rejection rate" switch with a defect drill-down.

It was published as store version 33 in this order:
1. the die tables (version 4) and the six new parts, in one batch;
2. the parts, read back;
3. `index.html`, pinned and read back.

All tests use synthetic tables; the plant import's figures are unchanged (249 checks).

| Check | Result |
|---|---|
| Die card G1–G43 | Astra's High finding: a lost, duplicated or altered totals row, or a table without the import's controls, is not shown (G31–G34). A renamed defect, a detail for an unknown die, or a changed quantity withholds "Top defects" (G35–G37). Source labels and the visible rate-basis line (G38). The die note is not clamped (G39). The chart opens on rejected wheels with neutral bars (G40). "Low volume" under 2,000 wheels cast (G41). The die defect Pareto beside the model's mix, and "Withheld" for a die that does not add up (G42). The switch works from the keyboard (G43). |
| Overview O1–O6 | The booked breakdown is recomputed from the CSVs: casting defects, warm-up and machine setting (in CR), CR not split by the stage sheets, then MR and CRAM. It adds up to the Overall rejected wheels, with each share of the total. Red dots appear exactly on the days above 5%. Hollow diamonds mark the days without casting, with their tooltip; there are production bars only on days with casting. The hero line reads "N rejected of M cast". Layout at 1366/390/360 px. |
| Load check L1–L17 | L14: a part's code changed while its registration was kept is named, because the in-page SHA-256 covers the function text. L15–L17 come from the live test: two re-mounts give no warning; a re-mount missing rj-3 names rj-3; after re-mounts, one tap still opens a clamped note. |
| Builder B1–B18; verifier, 9 cases | The builder inserts the canonical checker and refuses an altered, emptied or second one. The verifier derives the required files from `index.html` and refuses an omitted or extra file, an emptied checker, a build without the load check, a clobber, a missing part or a stale index. The build is reproduced byte for byte from the source. |
| Die importer, 37 cases; WIP importer, 38 cases | The importer writes table controls on every accepted import. `blankzero`: zeros typed as blanks are refused unless the row is named with `--blank-as-zero`, which never covers a real figure that is missing. Refused: an unreadable `CURRENT` (fail closed, both importers), a blank Overall Rejection, `#REF!` in a zero-production Total, an inherited test layout list outside the test output root, and a future month (WIP). |
| Contrast audit | Every tab, light and dark, at 360/390/768/1024/1366 px: 0 of 17,132 below the minimums. The audit caught the no-casting diamond's knockout fill, which is now truly hollow. Self-test passes. |
| One-writer check (`harness/v29stray.js`) | No DOM write outside a drawing in 246 mouse and 254 keyboard actions, at 1366 and 390 px, with data immediate and late (no cap on selections). The self-test (a forbidden write) fails as it must. |
| Mutation | **159 / 159 detected.** The full run on the final build found 153 of 155. G-ay (rejected wheels counted from a stage not reported) and P18 (a checker placed anywhere) survived; G40 now also runs on a table holding a value under a stage not reported, and B15 tests the placement rule with an empty checker. Both were then detected, as were four new mutants for `--blank-as-zero`. Every unmutated baseline passes first (`results/mutation_result.json`). |
| Design, WIP, labels, leak, reader, Replace | pass; Replace output identical to v25 |
| Live | Test dashboard (synthetic): the dashboard re-mounts the page in the same window when its files change, which exposed a false load warning risk on the published v29 page. After the fix: three re-mounts, no warning and no page error; a deliberately wrong hash still warns. Real dashboard: datasets at version 4; parts and `index.html` (store version 33) read back equal to `build/`, verified by `tools/check_publish_plan.py`. The type's own check of the published page runs when it is next viewed. |

**Corrected plant sheet (2 Dec).** The casting Total now agrees on every die. The sheet was imported strictly, with layout v2 (one heading's whitespace) and `--blank-as-zero` for two rows the owner confirmed: 66 dies and 253 checks, all agreeing. The die datasets were published at version 5.

**Not in this release:**
- the redesign's investigation drill-downs and action loop;
- the colour rule on the older charts.

**Open:**
- the plant's confirmation of layout v2;
- RJWL's approval of the 2,000-wheel low-volume threshold;
- the plant reviewer's AA recheck;
- the WIP answers;
- the November Replace;
- the leak-test reply.

## 47. Shared dashboard v31: Astra's review of v30 (branch `claude/dashboard-v31`)

Base: `claude/dashboard-v30` (`eb18069`). Astra's verdict on v30: use it for a facilitated morning meeting and a supervised November die review, and hold routine imports. v31 fixes her four High, three Medium and two Low findings, each with a test on synthetic data. Published as store version 35: the die tables with digests first (version 6), then the parts, then `index.html`.

| Check | Result |
|---|---|
| Overview O1–O9 | The breakdown is recomputed from the CSVs on the Overall dates and equals the Overall total (O1). MR blanked on a no-casting day gives one total in the hero line, Overall and the breakdown, names the 84 rejects left out, and the tooltip and note say they are not in the month (O7). Stage casting +100 withholds CR's split with both figures, and the bars and shares still add up (O8). A missing register date breaks the line and is named (O9). |
| Die card G1–G47 | Production swapped between dies with every sum intact: not shown (G44). A renamed defect: "Top defects" withheld by the content digest (G45). A model with no reconciled die: "Model mix withheld · 0 of 2" (G46). The Pareto die is remembered per model (G47). |
| Upload U1–U3 (`harness/v31upload.js`) | A late editor answer after a re-mount for a viewer leaves "Upload sheets" hidden; a re-mount carries no workbook, preview or confirmation; Replace is refused after the editor changes. All three fail on the v30 page. |
| Die importer, 40 cases; WIP importer, 38 | Each accepted import's digests are recomputed independently. New cases: `castmiss` (the H3 combination refused), `zeroverall` (L2), `argorder` (M1). |
| Load L1–L17, builder B1–B18, verifier (9) | pass |
| Contrast, one-writer, design, labels, leak, reader, Replace | every tab, light and dark, 5 widths: 0 of 17,132 below the minimums; one-writer 246 mouse + 254 keyboard actions, data immediate and late, with no write outside a drawing; the rest pass; Replace output identical to v25 |
| Mutation | **178 / 178 detected** on the first run (the earlier 159 plus 19 for v31: Overview O-j to O-o, die G-bh to G-bm, upload U-a to U-c, importer J-zo, J-bz5, J-ao, J-dg, J-dd), every baseline passing first. The build tested differs from the published one only in one attribute of `index.html` (below). |
| Live | the die tables were re-imported with digests (same figures as version 5) and published as datasets version 6; parts and `index.html` (store version 35) read back equal to `build/`. The dashboard's own check of the v30 page flagged the defect-by-day note, which named `defect_daily`, a table that exists only after the first Replace; that note now names `model_defect` (index.html only, store version 35). The die-case runner's `lock` case failed on re-runs in a reused work folder (a stale ready marker); the runner now clears it, and three re-runs in that folder pass. |

**Open:**
- the plant's confirmation of layout v2;
- RJWL's approval of the 2,000-wheel threshold;
- the plant reviewer's AA recheck;
- the WIP answers;
- the November Replace;
- the leak-test reply.

## 48. Shared dashboard v32: Astra's review of v31, and the Overview redesigned (branch `claude/dashboard-v32`)

Base: `claude/dashboard-v31` (`4f786bb`). Astra's verdict on v31: use it for the morning quality meeting and supervised November die reviews, and hold routine unattended imports. v32 fixes her two High and three Medium findings, plus the digest-cache limit, each with a test on synthetic data. It also ships the owner's redesign of the two Overview cards. Published as store version 36 on the owner's go-ahead: the die tables with byte-form digests (datasets version 7), the parts and `index.html` in one atomic batch.

| Check | Result |
|---|---|
| Upload U1–U6 (`harness/v31upload.js`) | After a refused Replace nothing of the workbook stays on screen (U3). A change of editor during the read (U4), no readable editor id (U5), and a change before the dialog is reopened (U6) each discard the workbook, leaving only a message. |
| Overview O1–O12 | CR's split reconciled date by date: the complete month (O1), +100 stage casting on one date (O8), warm-up blanked on one date (O10, Astra's case), opposite daily differences (O11). No complete date: "Overall unavailable · no complete register dates", the hero line "—", and 3,666 recorded rejects said apart (O12). The grouped breakdown (O2). |
| Die card G1–G49 | The importer's own tables for `ＡLPHA FR` and `𠮷ETA 17` (both 10 bytes, so the characters decide their order) verify in the page (G48). A quantity changed in place in a pinned array withholds "Top defects" (G49). |
| Die importer, 41 cases; WIP importer, 38 | `unicode` accepted; every accepted import's digests recomputed independently in the byte form. |
| Load L1–L17, builder B1–B18, verifier (9) | pass |
| Contrast, one-writer, design, labels, leak, reader, Replace | 0 of 17,152 below the minimums (the loss band counted as a background band; its line and dots measured); 246 mouse + 254 keyboard actions; the rest pass; Replace identical to v25 |
| Mutation | **189 / 189 detected.** 187 on the full run, every baseline first. G-bn (string instead of byte order) survived because the synthetic unicode names had different byte lengths, so the length prefix decided their order; both names are now 10 bytes, and G48 checks that. O-r was an equivalent mutant (it removed a redundant guard) and is now aimed at the count of complete dates the drawings read. Both are then detected. The page itself did not change. |
| Live | store version 36 and datasets version 7 read back equal to `build/` and the import (`tools/check_publish_plan.py verify`); the dashboard's own check of the page runs when it is next viewed |

**Open:**
- the plant's confirmation of layout v2;
- RJWL's approval of the 2,000-wheel threshold;
- the plant reviewer's AA recheck;
- the WIP answers;
- the November Replace;
- the leak-test reply.

## 49. Shared dashboard v33: Astra's review of v32 (branch `claude/dashboard-v33`)

Base: `claude/dashboard-v32` (`bab8ffc`). Astra's verdict on v32: use it for a facilitated morning quality meeting and supervised November die reviews, and hold routine use of the shared Upload sheets workflow. v33 fixes her two High and two Medium findings and takes both suggestions, each with a test on synthetic data. Published as store version 37, then 38 with three fixes from the owner's phone and tablet audit; page only: the die tables, their digests and datasets version 7 are unchanged.

| Check | Result |
|---|---|
| Upload U1–U9 (`harness/v31upload.js`) | Reopening the dialog while the editor's id is answered (held 1.5 s) shows only "Checking editor…": no file name, figures, checks or ticked confirmation; the same editor confirmed brings the workbook back (U7). Edit permission withdrawn before Replace (U8) or before reopening (U9) discards the workbook; nothing is uploaded. U1–U6 unchanged. |
| Overview O1–O15 | Coverage-first headlines when a casting day is incomplete, with that day's lower bound (O13); the worst-day and target labels never overlap at 360/390/768/1024/1366 px (O14); a day with no casting or machining but 10 rejects booked is marked, explained and counted (O15). Mismatch reasons name each operand and source (O8, O10, O11). |
| Die card G1–G49, load L1–L17 | pass (no change to the die tables) |
| Die importer, 41 cases; WIP importer, 38; builder B1–B18; verifier (9) | pass; the build reproduces byte for byte |
| Contrast, one-writer, design, labels, leak, reader, Replace | 0 of 17,152 below the minimums, now with the marks inside the loss band measured against the band as painted, and hollow circles by their ring; 246 mouse + 254 keyboard actions; the rest pass; Replace identical to v25 |
| Phone and tablet (`harness/v33mobile.js`) | 10 device profiles (320 px to iPad landscape), every tab: no sideways scroll, nothing cut off, no clipped text, no overlapping chart labels, 44 px touch targets, Upload dialog fits. Fixed: date labels over "0%" on three trend charts at 768–932 px; "Upload sheets" and the dialog's buttons below 44 px on touch screens. |
| App (r3, `c3cbf08`, unchanged) | build incl. Android 0 errors; unit 402/402; end to end 57/57; APK SHA-256 equal to the r3 build; phone audit: one finding (tap-to-open notes 20/39 px tall on phones), left for an app release |
| Mutation | **198 / 198 detected** on the final build (store version 38), every baseline first (`results/mutation_result.json`) |
| Live | store versions 37 and 38 read back equal to their builds (`tools/check_publish_plan.py verify`); the owner opened version 37: the dashboard's own check passed |

**Open:**
- the plant's confirmation of layout v2;
- RJWL's approval of the 2,000-wheel threshold;
- the plant reviewer's AA recheck;
- the WIP answers;
- the November Replace;
- the leak-test reply.

## 50. Shared dashboard v34: the owner's redesign of the header and charts (branch `claude/dashboard-v34`)

Base: `claude/dashboard-v33` (`97b7739`). The owner reviewed the charts and the header and approved the redesign. It changes how figures are drawn, not the figures. One colour meaning holds on every chart:
- red is only the loss above a target;
- CR, MR and CRAM are dark grey, mid grey and blue;
- the CRAM stages are three blues.

Published as store version 39, page only, then version 40: the dashboard's own check of the live page flagged a drawn heading that started with text (new test O17).

| Check | Result |
|---|---|
| Overview O1–O17 | O2 (one bar per department, largest first; CR's parts), O3 (neutral dots, worst day emphasised, CR, MR and CRAM per day, month in the key) and O4, O7, O9, O15 read the new layout; new O16: each header bar against its rate and target |
| Die card G1–G49 | G40: each die bar split casting / CRAM in the ratio of the die's own counts, with its key |
| Upload U1–U9, load L1–L17, importers (41 + 38), builder, verifier | pass; build reproduced byte for byte |
| Contrast, phone and tablet, design, labels, leak, reader, Replace | 0 of 17,372 below the minimums; 10 device profiles pass; the rest pass |
| Mutation | Interrupted by a worker restart after 54 of 205, all detected (`results/mutation_result.json`). v34 was superseded live by v35, whose build contains all of v34; the complete run is on v35 (`../dashboard-v35/results/mutation_result.json`). |
| Live | store versions 39 and 40 read back equal to their builds |

## 51. Shared dashboard v35: Astra's review of v33 (branch `claude/dashboard-v35`)

Base: `claude/dashboard-v34`. Astra's verdict on v33:
- use it for supervised November die reviews;
- use the Overview with a register cross-check on incomplete dates;
- hold routine use of Upload sheets.

v35 fixes her three High and two Medium findings and closes the mobile audit's populated-dialog blind spot. Every new test fails on the v34 build. Published as store version 41, page only.

| Check | Result |
|---|---|
| Upload U1–U11 | U10: each opening runs its own identity check; a first visit's late answer never restores a second. U11: Replace's authorization masks the workbook; a permission service failure discards it, nothing uploaded. |
| Overview O1–O20 | O18: missing casting production named with its rejects, no all-clear; O19: stopped day needs both productions 0, note follows the in-month flag; O20: lower bound in counts, compared unrounded; O13 updated |
| Phone and tablet M1–M8 | M8: a populated dialog (13 checks) on 10 profiles; confirmation and footer reachable by scroll and keyboard, including after rotation. It found the footer 22 px below the dialog's edge and a 24–42 px confirmation row; both fixed. |
| Die card, load, importers, builder, verifier, contrast, design, reader, Replace | pass |
| Mutation | not run each round (owner, 3 Dec); 58 of the v35 run's mutants, all detected, before it was stopped |
| Live | store versions 41 and 42 (month key with two decimals) read back equal to their builds |

## 52. Shared dashboard v36: Astra's review of v35 (branch `claude/dashboard-v36`)

Base: `claude/dashboard-v35`. Astra's verdict on v35:
- fit for supervised November die reviews;
- use in the morning meeting with a register cross-check;
- hold routine use of Upload sheets.

v36 fixes her five High, three Medium and four Low or design points. Every new test fails on the v35 build. Basic suite only (owner, 3 Dec). Published as store version 43, page only.

| Check | Result |
|---|---|
| Upload U1–U13 | U12: every opening is checked, also while a workbook is read or Replace runs, and after a re-mount; U13: an authorization failure after a partial publication clears the workbook, with a separate partial-publication notice. Run twice. |
| Overview O1–O30 | O21 no target verdict without production; O22 missing casting count named; O23 model chart reference equals the table; O24 blank CR in the tooltip; O25 rework gap and labels; O26 red only for a missed target, all tabs; O27 heat scale from the cells shown; O28 stage breakdown beside each total; O29 median in the low-volume tooltip; O16 warm-up bar; O30 every drawn element has a registered drawing |
| Phone and tablet M1–M8 | M8 now ticks the confirmation by keyboard and reaches an enabled Replace |
| Die card, load, importers, builder, verifier, contrast (0 of 17,382), design, reader, Replace | pass |
| Live | store version 43 read back equal to `build/` |
| Live, version 44 | The dashboard's own check of version 43 reported `no_function` on `heatScale`: the heat map caption had no drawing of its own. Fixed with its own drawing. O30 fails on the version-43 build and passes now. Basic suite rerun on the new build: pass. Store version 44 read back equal to `build/`. |

## 53. Shared dashboard v37: Astra's review of v36 (branch `claude/dashboard-v37`)

Base: `claude/dashboard-v36`. Astra's verdict on v36:
- fit for supervised November die reviews;
- use in the morning meeting with a register cross-check on missing production;
- hold routine use of Upload sheets.

v37 fixes her three High, four Medium and one Low point. Every new test fails on the v36 build, run with v36's own tables folder. Basic suite only (owner, 3 Dec). Published as store version 45, page only. Details: `docs/evidence/dashboard-v37/README.md`.

| Check | Result |
|---|---|
| Upload U14–U16 (new suite, mock store) | U14: a validation error is masked until the reopened visit is confirmed; U15: a Replace that completed while the visit check was pending is never reported as "Nothing was changed", and a later confirmed visit sees "Updated"; U16: no workbook can be chosen while a visit is checked |
| Overview O1–O34 | O26 rewritten: every red paint on every tab names its own value above its own target, or is the loss band or a key; O31 a blank casting count with zeros elsewhere is unknown, never an all-clear or a rest day; O32 the calendar and the month agree on an undefined rate; O33 the heat caption follows the department; O34 late-only CRAM is counted and the accessible summary is current |
| Preview harness | draws only what became visible (a tooltip no longer redraws the page); a calculation on a failed input is an error |
| Upload U1–U13, die card, load, importers, builder, verifier, contrast (0 of 17,382), phone and tablet (10 profiles), design, reader, Replace | pass |
| Live | store version 45 read back equal to `build/` |

## 54. Shared dashboard v38: Astra's review of v37 (branch `claude/dashboard-v38`)

Base: `claude/dashboard-v37`. Astra's verdict on v37:
- use for supervised November die reviews;
- use in the morning meeting with a check on the last register date;
- hold routine use of Upload sheets.

v38 fixes her three High, four Medium and one Low point, and the preview harness's missing-table gap. Every new test fails on the v37 build, run with v37's own tables folder and harness. Basic suite only (owner, 3 Dec). Published as store version 46, page only. Details: `docs/evidence/dashboard-v38/README.md`.

| Check | Result |
|---|---|
| Upload U17–U22 (new suite, mock store and synthetic workbooks) | U17: a Replace that finished while the dialog was closed keeps its receipt when the visit check fails, and is never reported as "Nothing was published"; U18: an old receipt is historical and says when a later publication replaced it; U19: the picker stays enabled after empty visits; U20: no red paint in the dialog, differences read "Differs" in amber; U21: a dated register row with a blank count at the end or start of the month is read and named incomplete; U22: no 0.00% for an undefined rate in the preview |
| Overview O1–O38 | O26 stricter (own value, approved target, computed figure); O35 each header figure has its own last day; O36 a stopped day with CR blank is unknown and "Unconfirmed (register blank)", never rest or "Agrees"; O37 one rate wording on pills and month bars; O38 a missing required table makes its calculations an error |
| Upload U1–U16, die card, load, importers, builder, verifier, contrast (0 of 17,382), phone and tablet (10 profiles), design, reader, Replace | pass (reader W3 and Replace R1, R4, R5, R9: message text only, as intended) |
| Live | store version 46 read back equal to `build/` |

## 55. Shared dashboard v39: Astra's seven corrections to v38 (branch `claude/dashboard-v39`)

Base: `claude/dashboard-v38` (`de0628b`, store version 46). v39 fixes the seven points Astra raised on v38. Each has a synthetic regression through the upload dialog or the rendered screen, and every one fails on the v38 build. **Published on 3 Dec 2026 as store version 47** with the owner's authorization (see §56). Basic suite only (owner, 3 Dec). Details: `docs/evidence/dashboard-v39/README.md`.

| Check | Result |
|---|---|
| U23 (1) receipt during a table switch; a failed re-read | "changing (daily)", never "for everyone now"; the old answer is cleared while the re-read runs; "could not be read (model_stage not readable)" |
| U24 (2) rework on a day with no register row | refused, naming 30 Sep |
| U25 (3) Runout total 0 against daily rows of 464 | refused, naming `Detailed Rework Data!C37 (Runout)` |
| U26 (4) register rows for 1 and 30 Sep swapped | preview, stored daily table and receipt read 1–30 Sep in date order |
| U27, O40 (5) blank machining count on 2 Sep, quantities agreeing | "Unconfirmed: recorded quantities match; 2 Sep machining count unconfirmed" (preview and Data & KPIs) |
| O39 (6) CRAM recorded on 30 Sep, machining count blank | "29 Sep: 5.05% · 30 Sep: 8 CRAM, machining count missing" |
| U29 (7) the owner's last Replace | survives a reload (completed, closed dialog, superseded); hidden but kept while permission is unavailable and during a handover |
| U28 pre-filled formula-zero rows; three dates | period through 20 Sep; 21–30 Sep named as pre-filled; 10 Sep kept as a confirmed zero; "Reported through · dated through · last activity" |
| New tests on the v38 build | U23–U29 and O39–O40 all fail |
| Overview O1–O38, upload U1–U22, die card, load, importers, builder, verifier, contrast (0 of 17,382), phone and tablet (10 profiles), design, labels, leak, reader, Replace | pass (U4 and reader W4c harness changes documented; both pass on v38 too) |
| Plant workbook (private, figures not printed) | the six tables, problems, month rates and checks are identical between v38 and v39 |

## 56. Release of 3 Dec 2026: the review stack merged into main, dashboard v39 published

The owner authorized both steps on 3 Dec 2026 ("merge and publish"). The choices were the whole stack into main, and dashboard v39 as store version 47. Details: `docs/evidence/release-2026-12-03/README.md`.

| Step | Result |
|---|---|
| Merge | PRs #1 to #37 retargeted to `main` one at a time and merged with merge commits, bottom-up; every one "clean". Before merging, each PR's head contained its base. `main` = `1de42b3`. |
| Content check | `main` differs from `claude/shopfloor-register-b3` (`777daad`) by exactly the v38→v39 diff (50 files, evidence and `TEST_EVIDENCE.md` only). |
| Build and unit suite on `main` | Core, Api and unit tests build with 0 warnings; unit 483 of 483 pass. The integration suite (98) and the register walkthrough (119) ran on `777daad`, whose source is identical. |
| Deployment | None. The repository has no workflows, and nothing was deployed to a server or connected to the plant. |
| Publication | Dashboard v39 as store version 47, page only; read back equal to `build/` (`docs/evidence/dashboard-v39/publication_record.json`). |
