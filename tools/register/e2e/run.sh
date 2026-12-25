#!/usr/bin/env bash
# Shop-floor register, stage B2: the synthetic shift walkthrough through the real screens, on a FRESH test database.
# NEVER point this at a plant server.
#   SQLCMD="sqlcmd -S localhost,14333 -U sa -P '...' -C" QR_SQL="Server=localhost,14333;User Id=sa;Password=...;TrustServerCertificate=True" \
#     tools/register/e2e/run.sh <out-dir> [axe.min.js]
# Creates QRREG_Master/_Gdc/_Cnc, starts the API on port 5091 with Register:SyntheticData=true, seeds synthetic accounts,
# machines and dies (seed.js), runs walkthrough.js (Playwright, Chromium), then restarts the API with two approval levels for
# r59_screens.js (R59: booking points, rework matrix, rejection sheets), then on FRESH databases of its own (QRR77_*, seeded the
# same way) with one booking per review-row page for r77_rehearsal.js (R77: the page-52 confirmation and the failed migration),
# then (R83) the plant-profile screens on QRR83_* (r83_plant.js), and stops the API. R78 (Astra R77 L2): the rehearsal no longer adds bookings to the R59 evidence day of QRREG_*.
set -euo pipefail
# Build first: dotnet build src/Quality.Api src/Quality.Tests.ClockHost (one after the other).
OUT="${1:?output directory}"; AXE="${2:-}"; ROOT="${QR_REPO:-$(cd "$(dirname "$0")/../../.." && pwd)}"; : "${QR_SQL:?}"
mkdir -p "$OUT"
# R128 (W11): what the run needs is looked at first, by the runner's own list: the earlier tablet builds in the Git history (B8 to R81), the browser, axe
. "$ROOT/tools/register/e2e/setup.sh"
python3 "$ROOT/tools/register/verify.py" setup walk || exit 3
wait_database
SQLCMD="$SQLCMD" bash "$ROOT/tools/create-test-databases.sh" QRREG ON > "$OUT/databases.log"
# R128: nobody books into a shift that has not begun. The walkthrough books in A, B and C of today, so on this test database the three
# share the time from midnight until now (plant time). The application's rule and the plant's hours are not changed.
NOW=$(( 10#$(TZ=Asia/Kolkata date +%H) * 60 + 10#$(TZ=Asia/Kolkata date +%M) ))
[ "$NOW" -ge 15 ] || { echo "run.sh: start it after 00:15 plant time: the test shifts begin at midnight"; exit 3; }
at() { printf '%02d:%02d' $(( $1 / 60 )) $(( $1 % 60 )); }
eval "$SQLCMD" -b -d QRREG_Master -Q "\"UPDATE qa.ShiftDefinitions SET StartTime = CASE ShiftCode WHEN 'A' THEN '00:00' WHEN 'B' THEN '$(at $((NOW / 3)))' ELSE '$(at $((NOW * 2 / 3)))' END WHERE ShiftCode IN ('A','B','C')\"" > /dev/null
export ConnectionStrings__Master="$QR_SQL;Database=QRREG_Master" ConnectionStrings__GdcEntries="$QR_SQL;Database=QRREG_Gdc" ConnectionStrings__CncEntries="$QR_SQL;Database=QRREG_Cnc"
export ConnectionStrings__PreEntries="$QR_SQL;Database=QRREG_Master" ConnectionStrings__FinalEntries="$QR_SQL;Database=QRREG_Master"
export Jwt__Key="synthetic-e2e-signing-key-0123456789-abcdefgh" Bootstrap__AdminEmployeeCode=ADM001 Bootstrap__AdminUsername=admin Bootstrap__AdminPassword='Synthetic-Admin-2026!'
# R55: the walkthrough exercises the earlier one-step review; the two-level workflow has its own checks (r55_workflow.js)
export Register__ApprovalLevels=1
export Register__HistoricalFixture=true
export Register__SyntheticData=true Register__Enabled=true ASPNETCORE_URLS=http://127.0.0.1:5091 ASPNETCORE_ENVIRONMENT=Development
(cd "$ROOT/src/Quality.Api" && exec dotnet bin/Debug/net10.0/Quality.Api.dll > "$OUT/api.log" 2>&1) & API=$!
trap 'kill "$API" 2>/dev/null || true; wait "$API" 2>/dev/null || true' EXIT
wait_api http://127.0.0.1:5091 "$API" "$OUT/api.log"
node "$ROOT/tools/register/e2e/seed.js" http://127.0.0.1:5091 > "$OUT/seed.json"
# Day 1 of the walkthrough is the production day before the test day: the synthetic machines are dated as in service for
# the last 30 days (their creation record is moved back), as plant machines are. Test database only.
eval "$SQLCMD" -b -d QRREG_Master -Q "\"UPDATE qa.AuditLog SET Timestamp = DATEADD(day, -30, Timestamp) WHERE Action = 'MACHINE_CREATED'\"" > /dev/null
# B14 (Astra H2): the service worker must hold the content hashes of the files it will be checked against
node "$ROOT/tools/register/bundle.js" --check
node "$ROOT/tools/register/e2e/b14_recovery.js"
# R123: the recovery server serves the register only, so these two files run on their own for their dashboard checks
node "$ROOT/tools/register/e2e/r62_workflow.js"
node "$ROOT/tools/register/e2e/r63_workflow.js"
node "$ROOT/tools/register/practice/r111-peer.cjs" http://127.0.0.1:5091
node "$ROOT/tools/register/practice/r114-expiry.cjs"
node "$ROOT/tools/register/practice/r115-allocation.cjs" http://127.0.0.1:5091
node "$ROOT/tools/register/practice/r119-history.cjs" http://127.0.0.1:5091
node "$ROOT/tools/register/practice/r117-allocation.cjs" http://127.0.0.1:5091
node "$ROOT/tools/register/e2e/walkthrough.js" http://127.0.0.1:5091 "$OUT" "$AXE"
# B3 (optional): the register's DPR export through the morning dashboard's own "Upload sheets" (a synthetic dashboard page,
# with the claude.ai store mocked in the browser: nothing is published). DASHBOARD_PAGE = the dashboard v39 synthetic build.
if [ -n "${DASHBOARD_PAGE:-}" ]; then
  X=$(ls "$OUT"/Register_DPR_*_SYNTHETIC.xlsx | head -1)
  node "$ROOT/tools/register/e2e/dashboard_upload.js" "$DASHBOARD_PAGE" "$X" "$OUT/register_export_expected.json" > "$OUT/dashboard_upload.json"
fi
# R59: the six booking points, the rework matrix and the revised rejection sheets through the two-level screens (the Section
# Incharge verifies, the HOD approves): the API is restarted with Register:ApprovalLevels = 2 on the same synthetic databases.
kill "$API" 2>/dev/null || true; wait "$API" 2>/dev/null || true
# R83 (plant profile): the two-level screens run on the plant's shifts S1 and S2 (db/21 on the test master). The walkthrough's two
# days above stay booked under A, B and C: they are the old-data regression checks.
eval "$SQLCMD" -b -d QRREG_Master -i "$ROOT/db/21_shifts_s1_s2_TEMPLATE.sql" > "$OUT/db21_qrreg.log"
export Register__ApprovalLevels=2
# R128: R59 books on the day after the walkthrough's two days, and that day has to have begun: the same API behind a test clock, 30 hours on
# (with the production day starting at 06:00 that is tomorrow's production day at every hour of the run)
export QR_TEST_CLOCK_MINUTES=1800
(cd "$ROOT/src/Quality.Tests.ClockHost" && exec dotnet bin/Debug/net10.0/Quality.Tests.ClockHost.dll 5091 "$QR_TEST_CLOCK_MINUTES" > "$OUT/api_r59.log" 2>&1) & API=$!
wait_api http://127.0.0.1:5091 "$API" "$OUT/api_r59.log"
node "$ROOT/tools/register/e2e/r59_screens.js" http://127.0.0.1:5091 "$OUT" "$AXE"
unset QR_TEST_CLOCK_MINUTES
# R77 (Astra R76 rehearsal table): the page-52 confirmation and the failed-migration cases with two approval levels, the review
# rows read one booking per page and the scope read seven rows per page.
# R78 (Astra R77 L2): on databases of its own (QRR77_Master/_Gdc/_Cnc, created empty and seeded by seed.js as above), so the R59
# screens' day in QRREG_* keeps exactly the bookings its export was taken from; R77 added the rehearsal's 53 bookings to that day.
kill "$API" 2>/dev/null || true; wait "$API" 2>/dev/null || true
SQLCMD="$SQLCMD" bash "$ROOT/tools/create-test-databases.sh" QRR77 ON > "$OUT/databases_r77.log"
export ConnectionStrings__Master="$QR_SQL;Database=QRR77_Master" ConnectionStrings__GdcEntries="$QR_SQL;Database=QRR77_Gdc" ConnectionStrings__CncEntries="$QR_SQL;Database=QRR77_Cnc"
export ConnectionStrings__PreEntries="$QR_SQL;Database=QRR77_Master" ConnectionStrings__FinalEntries="$QR_SQL;Database=QRR77_Master"
export Register__ReviewRows__RowPage=1 Register__ReviewRows__ReadPage=7 R77_DATABASE=QRR77_Master
(cd "$ROOT/src/Quality.Api" && exec dotnet bin/Debug/net10.0/Quality.Api.dll > "$OUT/api_r77.log" 2>&1) & API=$!
wait_api http://127.0.0.1:5091 "$API" "$OUT/api_r77.log"
node "$ROOT/tools/register/e2e/seed.js" http://127.0.0.1:5091 > "$OUT/seed_r77.json"
eval "$SQLCMD" -b -d QRR77_Master -Q "\"UPDATE qa.AuditLog SET Timestamp = DATEADD(day, -30, Timestamp) WHERE Action = 'MACHINE_CREATED'\"" > /dev/null
node "$ROOT/tools/register/e2e/r77_rehearsal.js" http://127.0.0.1:5091 "$OUT"
# R83 (plant profile): the screens the plant reviews, on FRESH databases of its own (QRR83_*): S1/S2 only (db/21 before the API
# starts), two levels, one wheel per punch, cavity required with an unreadable cavity kept on HOLD, the casting date on Machine Shop
unset Register__HistoricalFixture
# MR and CRAM rejects, and no machine list at Start (r83_plant.js).
kill "$API" 2>/dev/null || true; wait "$API" 2>/dev/null || true
unset Register__ReviewRows__RowPage Register__ReviewRows__ReadPage R77_DATABASE
# R124: the strict profile runs twice, in S1 and in S2, whatever the time is now: the same API behind a test clock (10:00 and 22:00 IST).
BASE_OUT="$OUT"
for profile in legacy trace-S1 trace-S2; do
if [ "$profile" != legacy ]; then
  kill "$API" 2>/dev/null || true; wait "$API" 2>/dev/null || true
  prefix=QRR90${profile#trace-S}
  export Register__StageTraceability=true
  OUT="$BASE_OUT/trace"; [ "$profile" = trace-S2 ] && OUT="$BASE_OUT/trace_s2"
  mkdir -p "$OUT"
else
  prefix=QRR83
  export Register__StageTraceability=false
fi
SQLCMD="$SQLCMD" bash "$ROOT/tools/create-test-databases.sh" ${prefix} ON > "$OUT/databases_r83.log"
eval "$SQLCMD" -b -d ${prefix}_Master -i "$ROOT/db/21_shifts_s1_s2_TEMPLATE.sql" > "$OUT/db21_qrr83.log"
export ConnectionStrings__Master="$QR_SQL;Database=${prefix}_Master" ConnectionStrings__GdcEntries="$QR_SQL;Database=${prefix}_Gdc" ConnectionStrings__CncEntries="$QR_SQL;Database=${prefix}_Cnc"
export ConnectionStrings__PreEntries="$QR_SQL;Database=${prefix}_Master" ConnectionStrings__FinalEntries="$QR_SQL;Database=${prefix}_Master"
export Register__OneWheelPerPunch=true Register__CavityRequired=true Register__UnreadableCavityAllowed=false Register__CastingDateAtMachining=true Register__MachinesAtStart=false
# R83 follow-up (Astra R83 L2): the documented section S settings too: the month closes on the 1st, the HOD corrects until the 2nd,
# and the S1/S2 cutover (30 days back, so the run's own days are S1/S2 days and A/B/C are history); r83_plant.js asserts them
export Register__MonthEndLockDays=0 Register__MonthEndHodDays=2 Register__ShiftCutover="$(date -u -d '-30 days' +%F)"
if [ "$profile" = legacy ]; then
  unset QR_TEST_CLOCK_MINUTES QR_TEST_SHIFT
  (cd "$ROOT/src/Quality.Api" && exec dotnet bin/Debug/net10.0/Quality.Api.dll > "$OUT/api_r83.log" 2>&1) & API=$!
else
  export QR_TEST_SHIFT="${profile#trace-}"
  hour=10; [ "$QR_TEST_SHIFT" = S2 ] && hour=22
  export QR_TEST_CLOCK_MINUTES=$(( hour * 60 - (10#$(TZ=Asia/Kolkata date +%H) * 60 + 10#$(TZ=Asia/Kolkata date +%M)) ))
  (cd "$ROOT/src/Quality.Tests.ClockHost" && exec dotnet bin/Debug/net10.0/Quality.Tests.ClockHost.dll 5091 "$QR_TEST_CLOCK_MINUTES" > "$OUT/api_r83.log" 2>&1) & API=$!
fi
wait_api http://127.0.0.1:5091 "$API" "$OUT/api_r83.log"
node "$ROOT/tools/register/e2e/seed.js" http://127.0.0.1:5091 > "$OUT/seed_r83.json"
eval "$SQLCMD" -b -d ${prefix}_Master -Q "\"UPDATE qa.AuditLog SET Timestamp = DATEADD(day, -30, Timestamp) WHERE Action = 'MACHINE_CREATED'\"" > /dev/null
node "$ROOT/tools/register/e2e/r83_plant.js" http://127.0.0.1:5091 "$OUT" "$AXE" "--${profile%%-*}"
# R124: every role's screens in English and Hindi, at six sizes, on the entries the plant screens just made. It books nothing.
if [ "$profile" = trace-S1 ]; then PRACTICE_AXE="$AXE" node "$ROOT/tools/register/practice/r124-roles.cjs" http://127.0.0.1:5091; fi

# Use the existing disposable legacy profile after the scored screens. These
# checks change the synthetic operator's attendance. Leave trace mode isolated.
if [ "$profile" = legacy ]; then
  (
    kit=$(mktemp -d "$(realpath "$OUT")/catalogue.XXXXXXXX")
    cd "$ROOT"
    node tools/register/practice/fixture.cjs http://127.0.0.1:5091 "$kit"
    python3 tools/register/practice/build.py "$kit" --catalogue-test
    node tools/register/practice/r97-catalogue.cjs "$kit/catalogue-test.html"
    for check in r97-connected r98-connected r98-recovery r99-connected r106-history r100-lost-start; do
      node "tools/register/practice/$check.cjs" http://127.0.0.1:5091
    done
  )
fi

done
# R128 (W11): the confirmed profile (production, HOLD, casting cell and daily allocation) on fresh databases of its own
echo "GROUP confirmed profile"
kill "$API" 2>/dev/null || true; wait "$API" 2>/dev/null || true
bash "$ROOT/tools/register/e2e/confirmed.sh" "$BASE_OUT/confirmed"
