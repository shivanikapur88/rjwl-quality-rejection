# Release-candidate readiness

Status per round: see the sections below (round 1 at commit `3313612`, then round 2, round 3 and the reviews).

| Area | Implemented | Built | Tested with substitutes | Tested against SQL Server | Tested on Android | Business accepted | Blocked / unverified |
|---|:---:|:---:|:---:|:---:|:---:|:---:|---|
| Source complete, no binaries from the package (Q1) | ✅ | ✅ | — | — | ✗ | ✗ | icon is a placeholder |
| .NET 10 for all projects | ✅ | ✅ | ✅ | ✅ | ✗ | — | MAUI 11 move to plan |
| SQL scripts: fresh install (01-04, 08, 09) | ✅ | — | — | ✅ incl. re-run | — | ✗ | RJWL's server, collation, existing objects |
| SQL scripts: upgrade (06/07/08/09) | ✅ | — | — | ✅ (simulated old schema) | — | ✗ | real old databases; quantity = 1 assumption |
| Reference data: 145 phenomena | ✅ | — | ✅ workbook ↔ JSON ↔ SQL | ✅ DB equals seed exactly | — | ✗ | — |
| Production machine load (script 10) | ✅ | — | — | ✅ manual run | — | ✗ | **approved machine list missing** |
| Entry workflow, 4 shops, routing to 3 DBs | ✅ | ✅ | ✅ app logic | ✅ HTTP | ✗ | ✗ | device test |
| Idempotency, double submit, lost response (Q7) | ✅ | ✅ | ✅ app logic | ✅ | ✗ | ✗ | device test |
| Roles and shop scope, server-side | ✅ | ✅ | — | ✅ | ✗ | ✗ | — |
| Token revocation (Q2) | ✅ | ✅ | — | ✅ (mutation-checked) | ✗ | ✗ | users re-sign-in once after upgrade |
| Last administrator (Q3) | ✅ | ✅ | — | ✅ concurrent + trigger | — | ✗ | — |
| Login throttling (Q4) | ✅ | ✅ | ✅ | ✅ | ✗ | ✗ | proxy config (`ReverseProxy:KnownProxies`); single instance |
| Login identifiers (Q5) / employee code (Q6) | ✅ | ✅ | ✅ | ✅ concurrent | ✗ | ✗ | — |
| Phenomenon codes (Q8) / delete vs entry (Q9) | ✅ | ✅ | — | ✅ concurrent, deterministic | — | ✗ | — |
| Stale-screen protection | ✅ | ✅ | ✅ app request | ✅ | ✗ | ✗ | — |
| Paged history, UTC, incomplete notice | ✅ | ✅ | ✅ app logic | ✅ | ✗ | ✗ | shift/production-day rules undecided |
| Session expiry keeps the entry | ✅ | ✅ | ✅ app logic | — | ✗ | ✗ | device test |
| In-app administration (phenomena, machines, users) | ✅ | ✅ | ◐ (versions, errors) | ✅ API | ✗ | ✗ | device test |
| Audit (same transaction, no passwords) | ✅ | ✅ | — | ✅ | — | ✗ | no viewer (not in scope) |
| Health / readiness | ✅ | ✅ | — | ✅ | — | ✗ | — |
| Error mapping (no false "database unavailable") | ✅ | ✅ | ✅ | ✅ | — | ✗ | — |
| Android APK | ✅ | ✅ **debug** only | — | — | ✗ | ✗ | **package id, keystore, certificate** |
| Signed release APK | ◐ (csproj ready) | ✗ | — | — | ✗ | ✗ | package id, keystore |
| iOS app (iPhone/iPad) | ◐ project parts and settings | ✗ **needs a Mac** | ◐ settings checked by unit tests | — | ✗ | ✗ | **Mac with Xcode, Apple Developer account, distribution route (decision #20)** |
| Deployment, backup, restore, rollback guidance | ✅ docs | — | — | ◐ (rollback trigger issue found in tests) | — | ✗ | restore drill on RJWL servers |
| Inspector / supervisor / admin instructions | ✅ docs | — | — | — | ✗ | ✗ | screenshots after the device test |

### Round 2 additions (commit `13d6d8c`)

| Area | Implemented | Built | Tested with substitutes | Tested against SQL Server | Tested on Android | Business accepted | Blocked / unverified |
|---|:---:|:---:|:---:|:---:|:---:|:---:|---|
| Shift and production date (#2) | ✅ | ✅ | ✅ boundaries | ✅ incl. backfill | ✗ | ✗ | confirm real shift times per shop |
| Entry corrections (#1) | ✅ | ✅ | ✅ app logic | ✅ incl. races, half-applied, pre-claim | ✗ | ✗ | confirm the 30-day limit |
| Reports and app shift summary (#4) | ✅ | ✅ | ✅ app logic | ✅ exact totals | ✗ | ✗ | percentages need production counts (#13) |
| Web dashboard (#6) | ✅ | ✅ | ✅ rendered in a browser (light/dark) | ✅ API | — | ✗ | RJWL server, certificate and browsers |
| Machine QR (#8) | ✅ | ✅ | ✅ labels decoded independently | ✅ lookup | ✗ **camera on device** | ✗ | label stock and printer |
| Independent review | ✅ 11 findings fixed or documented | | | | | | |

### Round 3 additions (commit `d4acbe0`)

| Area | Implemented | Built | Tested with substitutes | Tested against SQL Server | Tested on Android | Business accepted | Blocked / unverified |
|---|:---:|:---:|:---:|:---:|:---:|:---:|---|
| Dashboard drill-down, comparison, Pareto | ✅ | ✅ | ✅ browser checks | ✅ exact totals, scope | — | ✗ | RJWL browsers |
| Production counts upload | ✅ | ✅ | ✅ browser checks | ✅ validation, upsert, audit | — | ✗ | who uploads, and how often |
| Rejection rate with coverage | ✅ | ✅ | — | ✅ exact rate/coverage | — | ✗ | **counting rules and source (decision #13)** |
| Automatic production feed (db/14) | ◐ template | — | — | ✗ | — | ✗ | source tables and owners' approval |
| Independent review (Fable) | ✅ 13 findings fixed or documented | | | | | | |

### Second full review (commit `a9fe6f8`)

Three Sonnet 5.5 reviewers found no high-severity code defect. One high finding was in the runbook: the GDC/CNC permissions would have broken correction approvals. It is fixed by `db/15_api_permissions.sql`, and the integration tests now run the API with exactly those rights. All findings and their fixes are in [FINDINGS_CLOSURE.md](FINDINGS_CLOSURE.md#second-full-application-review-sonnet-55). **New action for deployment:** run db/15 in all three databases (runbook section 1 step 6 / section 2 step 8).

### Third full review and phone layout (commit `be27305`)

The dashboard now works at phone width. Three more Sonnet 5.5 reviewers found **no high-severity defect**. The medium findings were:
* readiness and login throttle robustness;
* seed, permissions-script and backfill guards;
* chart resize and per-row rate coverage;
* several app state issues.

All are fixed; most have tests, some are covered only by browser checks (listed per item). See [FINDINGS_CLOSURE.md](FINDINGS_CLOSURE.md#third-full-application-review-sonnet-55). Deployment requirements: SQL Server 2017 or later (corrected by the Fable review: an earlier "compatibility level 130" requirement was wrong), and `sqlcmd -I` for ad-hoc SQL (runbook).

### Complete Fable review and iOS (commit `6808bdd`)

Fable found two high-severity defects, both fixed:
* a wrong database compatibility-level guard that could block the upgrade of the shared GDC/CNC databases;
* "Load more" in My entries reloading page 1 on a device.

The medium findings are also fixed:
* known logins are persisted (db/16);
* no filtered indexes in the shared databases;
* the entry draft can be retried;
* the unknown-outcome id is kept across screens;
* certificate errors are detected more precisely.

Details are in [FINDINGS_CLOSURE.md](FINDINGS_CLOSURE.md#complete-review-by-claude-fable-after-the-third-sonnet-review). Deployment: run **db/16** before **db/15**; SQL Server 2017 or later. iOS project parts are added but **not built** (needs a Mac; decision #20).

### Dashboard desktop app (Windows)

The dashboard installs as a desktop app from Edge or Chrome (PWA). Chromium reports it installable with **no errors**; the offline helper controls the page and saved no `/api` responses (docs/evidence/desktop). An integration test checks the manifest, icons and service worker are served under the CSP. **Not yet tried:** installing on a real Windows PC with Edge over the plant's HTTPS certificate, and the `WebAppInstallForceList` policy. Icons are placeholder artwork until RJWL's are supplied.

### Fifth full review (Sonnet 5.5, after the desktop app)

**No high-severity defect.** Medium findings fixed:
* an unanswered save could swallow a later identical rejection on the same machine (now shown again with its details, and expiring after 30 minutes);
* the shift summary could not recover from a failed first load;
* unreadable entry tables were invisible to readiness and the server log.

A missing produced quantity in a count upload is now refused instead of read as 0. Low items: desktop app on server errors, cache keys, dashboard focus, labels and axis. See [FINDINGS_CLOSURE.md](FINDINGS_CLOSURE.md#fifth-full-application-review-sonnet-55-after-the-desktop-app). Deployment note: `/api/health/ready` now returns 503 when an entries table cannot be read (for example db/12 or db/15 not run), with a generic warning in the answer and the details (including the SQL error number) in the server log only.

### Complete Fable review (after the fifth Sonnet review)

Fable found **one high defect**, now fixed: Clear or Back while a save was still on its way could lead to a duplicate entry. Medium findings fixed:
* the 30-minute limit now also applies to an open form;
* the iOS privacy manifest is added (needed for App Store Connect);
* a refused delete no longer makes the next edit fail;
* the dashboard and desktop app recover from a failed start and keep "today" current in a window left open;
* the focus ring on the quick-range buttons is visible.

All 1,188 recomputed dashboard numbers matched. See [FINDINGS_CLOSURE.md](FINDINGS_CLOSURE.md#complete-review-by-claude-fable-after-the-fifth-sonnet-review).

### Sixth full review (Sonnet 5.5)

**No high-severity defect.** Medium findings fixed:
* a second duplicate path (a reopened form after the first save was answered);
* recovery after a database outage (measured: within 10 s, no restart);
* entries no longer stamped with default shift times when the shift table cannot be read (503 instead);
* the dashboard no longer moves a picked day when "today" changes.

See [FINDINGS_CLOSURE.md](FINDINGS_CLOSURE.md#sixth-full-application-review-sonnet-55-after-the-complete-fable-review). Deployment: `Connect Timeout=5` in the connection strings is recommended (BUILD_AND_DEPLOY §3).

### Independent Codex review (Astra) and recheck: **live pilot on hold**

Astra's first review found five high defects, all fixed:
* a delayed or restarted retry could duplicate an entry;
* a CSV `1,200` was read as 1;
* coverage could not show count completeness (a clean shift showed "counts missing");
* an empty shift table allowed default shift stamps;
* the rollback would have restored the shared databases whole.

Astra's recheck at `918600a` closed four findings, partly closed four, and found eight remaining defects. All eight are now fixed:
* a late timeout or a server switch could still duplicate;
* the only id that makes a retry safe could be lost (age purge, failed storage write);
* historical completeness used today's machine list;
* excluded shops could fill the entries page;
* `N-1` shift links were dropped;
* the Start-new button was hidden after a timeout;
* the rollback's trigger instruction was wrong.

Astra's second recheck at `c97df79` closed four more findings and reproduced seven remaining defects, all now fixed:
* a retry after a certificate failure could duplicate;
* the upgrade could give an old save to the wrong server;
* server paths that differ only in case were merged;
* historical completeness (exact times, created-inactive machines, deleted machines, bulk loader);
* completeness with no counts;
* the dashboard's second entries request could use other dates;
* the rollback trigger condition.

While testing, we also found and fixed a loader bug: machine codes with a hyphen were refused.

Astra's third recheck at `2be0c24` reproduced seven remaining defects, all now fixed:
* overlapping retry attempts;
* the session-expiry draft carried to another server;
* path case lost in `c97df79` records;
* Android Preferences `apply()` not durable before sending (now an fsync'd file; **still to be confirmed on a phone**);
* uncertain old loader history;
* the zero-today message;
* the restore after a failed refresh.

Astra's fourth recheck at `fc01691` reproduced seven remaining defects, all now fixed:
* a delayed retryable 409, or a restart with an attempt out, could erase a stored retry;
* a failed outcome write was rolled back;
* a late 401 after a server switch moved a draft;
* a host-only record rewritten by an intermediate version was trusted;
* an unreadable recovery file was treated as empty;
* the directory was not flushed after the rename;
* a date typed during the calendar refresh reached the dashboard request.

Power-loss behaviour and all of these on a phone are **not yet tested**.

Astra's fifth recheck at `a771f9d` reproduced five remaining defects, all now fixed:
* recovery becoming readable on an open form;
* an inaccessible folder read as empty;
* format-3 records with a migrated host;
* a receipt hidden by a failed origin write;
* reversed dashboard loads.

Astra's sixth recheck at `0ba2094` found the first and last of those fixes incomplete, and two new blockers. All four are now fixed:
* a read failure between two store reads in one Save;
* a different rejection erased from the form;
* a declined origin blocking server B;
* a late calendar answer rolling the production day back.

Astra's seventh recheck at `7eb28a5` reproduced four high-severity mobile cases and one dashboard case, all now fixed:
* a dismissed legacy prompt;
* a sign-in or server change during the check;
* a quantity edited during the check;
* a decision surviving Clear;
* an older quick-range click.

Astra's eighth recheck at `3126764` reproduced four high-severity shared-handset cases and a chart-day race, all now fixed:
* a receipt settled before the answer;
* a follow-up dialog after an inspector change;
* a draft erased by another inspector;
* a decision reused after editing.

The pilot handset test must include an inspector handoff. The complete Fable review at `1f6ddd6` found four more mobile defects (an unconfirmed id adopted too early, a kept copy outliving its save, a sign-out erasing others' entries, an unbound Start new) and a missing notice of unsettled saves. All are fixed and covered by tests.

Astra's ninth recheck at `fd0158e` reproduced eight cases: five high-severity shared-handset cases, a late receipt shown to the next inspector, a silent Home when storage is unreadable, and a dashboard background refresh. This round does not add more per-path fixes. It implements the **save and recovery redesign** ([design](design/MOBILE_RECOVERY_REDESIGN.md)):
* every result is bound to its sign-in, server and visit;
* the form is read-only while an earlier save is checked;
* receipts and decisions are durable records;
* notices go to their owner only;
* certain failures keep the confirmed record;
* the server cannot be changed while saves are open;
* supervisors get a possible-duplicates report (observation mode).

A randomized interleaving simulator found eight further defects, all fixed. Seeds 1–2,400 now pass its four invariants. The pilot gate adds the **release test pair** from the design (§2), on a release-signed shared handset:
* a genuinely different rejection with the same details: two entries;
* a typed copy: one entry.

Astra's tenth recheck at `aeec89f` reproduced a duplicate, a rejection lost after Save, and one inspector's details shown to the next, using probes that the tests and simulator missed. All are fixed, each with a regression test that fails on `aeec89f`:
* the gate is owned by the check that set it;
* kept entries are written to the phone at Save;
* details are compared as the server compares them;
* receipts protect every copy;
* late work never acts on another visit;
* Start new keeps the earlier save;
* Settings and Home prompts are bound to their visit.

The simulator was rebuilt along Astra's analysis (identities, twins, Save presses, full payloads, failed writes, what each inspector sees) and found three more defects, all fixed. **Live capture on shared handsets stays on hold** until the release test pair passes on a release-signed handset.

Astra's eleventh recheck at `bd09dd3` reproduced a POST under the next inspector's token, two Save-pressed twins collapsing into one, a lookup settling an unsent rejection with another row, and receipt gaps (two writes, PR #4 receipts, 15-day copies, a failed confirmation page). All are fixed, each with a regression test (`MobileEleventhRecheckTests.cs`):
* a reused form releases its previous binding before taking the new one;
* kept copies are removed only by exact id;
* Save-pressed entries survive sign-out and block an inspector's server change;
* a lookup settles only on an equal full payload, and settlement with its receipt is one write;
* receipts are versioned and aged out only at start-up;
* the receipt is recorded before the confirmation page opens.

The simulator now also generates twins of unsettled saves, attributes requests by host and token, kills the app between writes and drives sign-out; it found three more defects, all fixed. **The hold on live capture is unchanged:** the release test pair on a release-signed handset remains the gate.

Astra's twelfth recheck at `b6b5e48` reproduced five high and three medium defects in adjacent sequences. All are fixed, each with a regression test (`MobileTwelfthRecheckTests.cs`):
* a process death between a successful save and its confirmation;
* a PR #5 file upgrade;
* an edit away and back during a save;
* a failed re-key followed by another write;
* a refusal during sign-out;
* a late phenomenon list;
* a late confirmation failure after a hand-over;
* the receipt limit.

Decision 13's zero-count rule is now built in the reports. **Live capture on shared handsets stays on hold.** Before it, run the release test pair on a release-signed handset, including an installed-version upgrade, a storage failure and a process death between the POST reply and the visible confirmation. The plant SQL-login concurrency check and the rollback rehearsal remain separate gates.

Astra's thirteenth recheck at `bd0a15b` reproduced three high and five medium mobile defects, all fixed with regression tests (`MobileThirteenthRecheckTests.cs`):
* a hand-over merging a twin;
* navigation treated as acknowledgement;
* a late confirmation shown to the next inspector;
* Clear of a kept entry with a retired defect;
* a wrong notice after a failed write;
* a stale 401;
* a failed catalogue;
* receipts at capacity.

The simulator found one more defect, also fixed: a reset while the confirmation opened. The shared analysis dashboard's upload reader was hardened (page version 11). **Workbook replacement and live capture stay on hold** until the plant acceptance checks pass.

Astra's fourteenth recheck at `e00d558` found three release blockers and four medium findings, all fixed with regression tests (`MobileFourteenthRecheckTests.cs`):
* a receipt acknowledgement that released a kept copy's protection;
* a cross-server defect list;
* the dashboard publishing one workbook under another's name;
* discard paths;
* a confirmation on screen during a sign-in change;
* a stale 401 after sign-out;
* the zero-count wording.

On the owner's instruction, a workbook with differing checks can be published once the editor confirms the differences shown. **Live capture on shared handsets and production workbook replacement stay on hold.**

Astra's fifteenth recheck at `eb39bc3` found two release blockers, three medium findings and one low finding, all fixed (`MobileFifteenthRecheckTests.cs` and the dashboard acceptance cases):
* Home could discard the only id protecting a delayed save (now watched for 14 days; the same wheel is sent under its id);
* the dashboard's Replace could publish workbook A's file under B's name (now one frozen job; choosing a workbook is disabled while it runs);
* an accepted day-level difference disappeared after publication (one shared set of twelve checks, recomputed from the published tables);
* Home recovery dead ends and late answers after leaving Home;
* shifted stage-sheet columns accepted as differences (header problems now refuse the workbook);
* receipts kept for another server's copy, and dismissed confirmation pages kept alive.

Astra's sixteenth recheck at `6dad19a` found three release blockers and four medium findings, all fixed (`MobileSixteenthRecheckTests.cs`, dashboard acceptance AE–AL):
* a twin on the original form after a Home discard;
* a refused retry that released an uncertain id;
* two editors leaving a mixed dashboard;
* the ambiguous setting day;
* a blank defect heading;
* a missing published file;
* a declined server for older saves.

The plant's machine-setting rule is now applied in the app's reports.

**Live capture on shared handsets and production workbook replacement stay on hold.** Astra's gate before live capture: the release-signed handset pair (a retyped copy leaves one row; a genuine identical second wheel leaves two rows with separate ids and the right owners), repeated with Home recovery open and the app backgrounded, after a lost reply, a hand-over and a process death.

Before RJWL's numbers are compared, the plant must agree the overall-rate denominator (GDC production alone, as in the workbook, or all shops, as in the app). Machine-setting rejections belong in CR only (plant, 30 Nov; applied in the shared dashboard, not yet in the app's reports: see BUSINESS_DECISIONS). On 30 Nov the plant set the overall target at **5%** (warm-up included), asked for defect counts from the GDC Stage tab, and ruled that rejects on a day with no casting count in the month while that day shows 0 ([BUSINESS_DECISIONS.md](BUSINESS_DECISIONS.md#plant-answers-on-the-november-workbook-30-nov-2026)); whether that last rule also applies to the app's machine-shift rate is to confirm.

Its pilot gate adds:
* the four high mobile cases, each leaving exactly one entry on the intended server **on a release-signed Android device**;
* the upload/delete concurrency check on a SQL copy with the `db/15` login and the plant's isolation setting.

See [FINDINGS_CLOSURE.md](FINDINGS_CLOSURE.md#independent-review-by-astra-codex-at-fb2dbcf).

**Before live capture (Astra's recommendation):**
* an isolated November reconciliation against the signed shift totals;
* the delayed-response, restart and server-switch cases on a **release-signed device over plant Wi-Fi**, with exactly one entry on the intended server;
* one completed shift reconciled with a clean machine, an explicit zero and a missing count;
* the database owners' table-level rollback rehearsal on copies;
* RJWL's approval of the machine list, shift boundaries, production-count source, and the rework and multiple-defect rules.

**Release-candidate verdict:** the server, database and app logic are complete and tested against SQL Server. The build is **not** ready for production use until the ✗ items in the "Tested on Android" and "Blocked" columns are done: the device acceptance run, the machine list, the package id, keystore and certificate, and business acceptance. See [BUSINESS_DECISIONS.md](BUSINESS_DECISIONS.md) and the checklist in [TEST_EVIDENCE.md §3](TEST_EVIDENCE.md).

### Analysis release (pilot) — readiness separate from live capture

**Analysis readiness** (isolated November trial on a test server, workbook dataset): the six screens are built, tested with
synthetic data (unit, SQL integration and an end-to-end browser run) and documented ([ANALYSIS_DATASETS.md](ANALYSIS_DATASETS.md)).
Ready for an isolated trial: **Daily Reconciliation**, **Casting loss breakdown**, **Model & Defect** (with the labelled
denominators), and **Air Leakage** die and casting-date views (machine view for investigation only). **Rework Workload** and
**Casting WIP & Late Detection** show what the current sheets support; their further measures wait for the fields in
BUSINESS_DECISIONS A7–A8. Before the trial: the owner's approval of the formulas (A10), the plant's answer on A1, and loading the
real November dataset on the test server (not in Git).

**After Astra's review of PR #13 (round r2):** the nine findings are fixed with tests: machining CRAM counted, no green 0% for a day
without rejection data, publish bound to the checked file, die rates never borrow the model's tested count, leak rates only with
test evidence, GDC entries include setting, rates on matching dates, rework and WIP guards. A complete Fable check found 0
arithmetic mismatches; its findings are fixed. Recommendation unchanged: a **synthetic walkthrough** with the plant team now; the
**isolated November trial** after the owner signs off the formulas (A10) and answers A1 and A11; live capture stays on hold.

**After Astra's review of PR #14 (round r3):** the partial-workbook risks are closed with tests: one resolution per day (each CRAM
stage, each CR part, an unconfirmed 0), test evidence that never comes from a "not run" record, a dies reference on the same
population, rates only on dates both sources cover, one rework denominator. A complete Fable check and its re-check found 0
arithmetic mismatches; their findings are fixed. Recommendation: synthetic walkthrough now; the isolated November trial as a
**supervised side-by-side reconciliation** (not official figures) once the owner signs off A10 and the plant answers A1, A11
and A12; live capture stays on hold.

**Live shared-handset capture readiness:** unchanged — **on hold** (see above). The analysis screens do not depend on it.
