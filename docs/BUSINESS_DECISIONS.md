# Decisions needed from RJWL

Work that does not depend on these answers is complete. Items marked ⚠ block go-live.

| # | Decision | Why it matters | Current state |
|---|---|---|---|
| 1 ⚠ | **Actual machine list per shop** (code, name, active) | Production reference data | Only `DEV-*` placeholders exist (development). Load the real list with `db/10_load_production_machines.sql` or the admin screen. |
| 2 ⚠ | **SQL Server instance(s) and database placement**; who owns `GDC_AndonDB` and `MachineShopDB` and approves adding schema `qa` there | Deployment, permissions, backup coordination | Scripts assume one instance with the three databases; `qa` and `qa.QualityRejectionEntries` must not already exist in the entry databases. |
| 3 ⚠ | **Android package id** (currently `com.yourcompany.qualityrejection`) and the **device estate** (models, Android versions, MDM?) | Cannot be changed after the first release; signing; compatibility testing | Placeholder id; minimum Android 7.0 (API 24). |
| 4 ⚠ | **Server host name and TLS certificate** (public CA, internal CA + network-security config, or MDM-installed CA) | Release builds validate certificates normally; Android does not trust user-installed CAs | Not configured. |
| 5 ⚠ | **App icon artwork** | Placeholder icon in the build | Placeholder. |
| 6 | **Historical quantity**: old entries migrated by 07 get quantity 1 | Rejection totals for old entries | Assumption; confirm or correct. |
| 7 | ~~How incorrect entries are corrected~~ | Data quality | **Decided 26 Nov 2026:** the inspector requests, a supervisor approves (reversal + optional replacement). Still open: is 30 days the right limit (`Corrections:MaxAgeDays`)? |
| 8 | Is one rejected part ever recorded under **several phenomena**? | Whether quantities count parts or defect occurrences | Not defined; affects any future totals. |
| 9 | Are **part number, batch or work order** fields needed? | Not in the current entry | Not in scope. |
| 10 | ~~Shift / production-date reporting~~ | | **Decided 26 Nov 2026:** A 06:00, B 14:00, C 22:00 IST. Still to confirm: these are the real times for all four shops (one table for all shops today), and whether the CNC 05:59 reset needs to match. |
| 11 | Is **offline entry** needed? | Changes storage, timing and synchronisation design | Online-only, as designed. Estimate separately if wanted. |
| 12 | **Retention and backup** of QualityMasterDB and the entry tables | Operations | Suggested minimum in [DATABASE_RUNBOOK.md §5](DATABASE_RUNBOOK.md). |
| 13 ⚠ | **Rejection rate**: what counts as "produced" (good + rejected? rework?), whether a part rejected for two phenomena counts once or twice, and the **source of production counts** (who uploads, or which production-system tables feed `db/14`, and the owners' approval) | The dashboard now computes rejected ÷ produced where counts exist (round 3) | Rate shown with its coverage and labelled "rejected ÷ produced"; rejections on a machine/day/shift with 0 produced are left outside the rate (they lower the coverage instead); below 80% coverage the dashboard warns. Count completeness is shown too (Astra review): machine-shifts with a count out of active machines × shifts × completed days, so **a machine that did not run must be uploaded as 0**. Confirm with RJWL which machines are expected to report and whether that rule fits, before using the rate for decisions. **Plant answer for the workbook (30 Nov 2026, below):** rejects booked on a day with no casting count in the month total, and that day shows 0. **Built in the app (owner's instruction, 30 Nov 2026):** rejections on a machine-shift whose uploaded count is **0** count in the period rate; a row with nothing produced shows **"No production"** and no rate; machine-shifts with **no** count stay outside the rate. The report states every rejected part: in the rate, of which booked on zero-production shifts, and left out for a missing count, beside count completeness. With nothing produced in the whole selection the rate is undefined. Caveats: a placeholder 0 upload makes reporting look complete; rejects found later from earlier WIP move between periods. **Plant acceptance check (Astra thirteenth recheck):** the uploader must distinguish a **confirmed zero** (the machine did not run: upload 0) from **unknown** (leave the row out). The upload screen says so. Changing an unknown to 0 moves Astra's example from 5% to 9% and makes completeness 3/3. |
| 14 | **MAUI 11 timing**: MAUI 10 leaves support before .NET 10 does (the earlier analysis gives 11 May 2027; verify current dates) | Supported mobile stack | App on MAUI 10.0.130; plan the move before that date. |
| 15 | Is a scripted user-creation tool (`Quality.UserSqlGen`) still wanted? | Its source was missing | Not rebuilt; the bootstrap admin plus in-app user management cover the documented needs. |
| 16 | Are **photos, exports, PLC integration, a web admin portal, an audit-viewing screen** wanted? | Outside the documented scope | None added. QR scanning and a read-only dashboard were added in round 2. |
| 17 | The **review PDF** (`RJWL-Andon-Review-With-Deep-Dive-2026-11-17.pdf`) | Q1-Q9 were worked from the brief's summary | Not provided in this session; check [FINDINGS_CLOSURE.md](FINDINGS_CLOSURE.md) against it. |
| 18 | **QR labels:** label stock and printer, who prints and replaces them | Shop-floor rollout | Labels print from `/dashboard/labels.html` on any printer; durable stock recommended. |
| 20 ⚠ | **iOS (iPhone/iPad):** does RJWL have a **Mac** for building, an **Apple Developer account**, and which distribution route (TestFlight, Apple Business Manager custom app, or Enterprise program)? Which devices and iOS versions? | Requested 27 Nov 2026; Apple allows iOS builds only on macOS | iOS project parts added (not built here); build and first-device checklist in BUILD_AND_DEPLOY §6. |
| 19 | Should users be able to **change their own password**, and must they change the administrator-set initial password at first sign-in? | Today administrators know every initial password and nothing forces a change (raised by the full review) | Not in the documented scope; administrators reset passwords. Small addition if wanted. |

## Plant answers on the November workbook (30 Nov 2026)

RJWL answered the reconciliation questions on the Daily Production Rejection Report (Nov-26) by mail. They are applied in the shared claude.ai analysis dashboard (page version 7). The app itself has no targets, and none of these answers changes app code. Item 2 bears on decision 13 above.

| # | Question | Plant answer | Applied |
|---|---|---|---|
| 1 | Which sheet for defect-wise counts? (Defect Sum "Bore B/H" 2,638 reads the warm-up column; three GDC defects missing) | Use the **GDC Stage** tab for all defects. The "Bore B/H" heading is warm-up; the final November sheet corrects it. | The dashboard and its Upload sheets reader already take defects from GDC Stage. |
| 2 | Overall rate on a day with machining but no GDC production (10, 15, 22 Nov) | Mainly Sunday or holiday working. **That day's rejection shows 0; the rejects count in the month cumulative.** | The day's CR and overall rates show 0, marked "no casting"; the month totals include the rejects (125, 320 and 380 parts on those days). |
| 3 | Overall target: below 8% (mail) or 5% (Rej. Trends)? | **5% only.** | Target 5% everywhere; the two-target display is removed. |
| 4 | Warm-up: count against 60 shots, daily %, or both? | Phase-1 target was a count of 60; **keep both**. The 5% includes warm-up. | New tile: warm-up shots on the last casting day against 60, its share of **that day's** casting, and days over 60. |
| 5 | Rework: operations or wheels? Rework later scrapped? | **Operations:** a wheel can go to welding and runout and is counted in each. A defect after rework is booked as non-filling (welding) or bend/sizing (runout). | Rework labelled "operations"; KPI register updated. |
| 6 | Which dates belong in November? | **1–30 Nov.** | The upload reader keeps only the report's month (the 1 Dec row is dropped). |
| 7 | Complete November figures | Promised for 1 Dec. | To be loaded with **Upload sheets** when received. |

Still open from the workbook review: the LM block and "Other" casting-rework causes.

### Second reply (30 Nov 2026, plant quality contact)

| # | Question | Plant answer | Applied |
|---|---|---|---|
| 1 | Machine-setting rejects: booked to CR on 1–13 Nov only | Setting wheels are **casting rejections used in setting**, and they are booked in **CR only**: apply this rule only. | Shared dashboard (page version 14): CR and the overall rate include every machine-setting reject. The register's CR is kept where it already includes that day's setting, and the setting it left out is added (14–27 Nov: 342 parts). November CR becomes 8,134 (3.68%) and the overall rate 7.70% (17,002 of 220,790). MR and CRAM still use net machining (received minus setting). The reconciliation shows the register's difference (342; 14 days), and the KPI register and workbook issues are updated. |
| 2 | (pending) | The plant will reply tomorrow. | — |
| 3 | Leak test: retests and passes | Leak-test wheels are tested **once**: a leaking wheel cannot be corrected, so a first-test failure is final (no retests). The plant keeps a **model-wise and die-wise leakage tracker** and will share the full month. | KPI register: leak-test failure % = failures ÷ pieces tested, no retests; source the leakage tracker (to follow). The request list asks for the tracker. |
| — | WIP: casting-stage or machining-stage? (question from the plant) | — | To answer: see the recommendation below. |

**Built in the app (owner's instruction, 30 Nov 2026):** the app records machining-shop rejections with the phenomenon `SETTING` (`CNC_SHOP-006`, `db/04_seed_phenomena.sql`).
* Its reports now count them in **CR (the GDC shop)** and leave them out of the machining shop's quantity and rate.
* The report states the quantity moved (web dashboard: a note under Shops; app summary: "incl. N machine setting" / "N machine setting counted in CR").
* The grand total is unchanged, and machine rows still list everything booked on the machine.

**Still to confirm with the plant:** whether the uploaded machining production count is the received quantity (setting wheels included) or net of setting. The app uses it as uploaded.

**Leakage tracker (30 Nov, plant quality contact):** the die × casting-date air-leakage tracker for SPL FR LW and SPL RR LW, with leak tests to 23 Nov, is shown in the shared dashboard (Defects & detection). The update for the rest of November is promised. The plant will also send model-wise casting data for the selected dates, with a caveat: the daily inventory has errors.

**WIP recommendation:** ask for **casting-stage WIP** first: castings made but not yet received by machining, by model, at the start and end of November, and on 10, 15 and 22 Nov. It explains machining on days with no casting and the model gaps (e.g. JC151013 cast but not machined, DH-85 machined but not cast). Machining-stage WIP (received but not yet through PT and final) is needed later, to tie CRAM found at PT and final to the month it was cast.

## Analysis release (pilot): open plant decisions

The analysis screens ([ANALYSIS_DATASETS.md](ANALYSIS_DATASETS.md)) read a workbook dataset kept apart from live entries. They need:

| # | Decision or data | Why | Until then |
|---|---|---|---|
| A1 | **Machining production: gross or net of setting?** | Setting rejects count in CR; MR's denominator must not count them twice | Used as uploaded; no second deduction; labelled |
| A2 | **PT-tested and final-inspected quantities by model** | A PT or final inspection rate needs its own denominator | PT/final rejects shown per machining piece, labelled "not a PT inspection rate" |
| A3 | **Wheels leak-tested per casting cohort** (each wheel tested once) | The leak-test failure rate | Known failures per 100 wheels cast, with the test cutoff |
| A4 | **Leak-test run log for every day** | A day with no failures counts as tested only with a recorded run | "No record" shown apart from "run, no failures" |
| A5 | **Die-to-machine record for every casting date**, and the tracker's Consolidate vs daily-sheet differences | Machine attribution; a balanced die total can hide moved dates | Unknown machine shown; a conflicting die's attribution is withheld |
| A6 | **Wheels cast per die for the exact cohort** (die matrix period) | The per-die rate needs matching numerator and denominator | Counts only when the matrix period differs |
| A7 | **Casting-stage WIP by model** (opening, cast, transferred, adjustments, closing) and the corrected inventory | Explains machining on no-casting days | Shown as provisional; unexplained differences flagged |
| A8 | **Lot, heat or wheel identifier** on PT/final rejects and rework | Links a late reject to its casting batch; unique wheels, repeats, recovery yield | Not linked; those rework measures disabled |
| A9 | Which supervisors see plant-level analysis | The dataset covers several shops | A supervisor needs every shop the dataset covers |
| A11 | **Stage sheets list only non-zero defects?** | The app reads a date inside a sheet's span with no rows as a recorded zero | Applied; confirm with the plant |
| A12 | **Die rates with untested wheels** | With half or more of a cohort's wheels cast on dates without test evidence, die rates and the dies reference are withheld | Applied; confirm the threshold with the plant |
| A10 | **Owner approval** of the formulas in ANALYSIS_DATASETS.md for an isolated November trial | Analysis readiness is separate from live-capture readiness | Pilot only; synthetic data in Git |
