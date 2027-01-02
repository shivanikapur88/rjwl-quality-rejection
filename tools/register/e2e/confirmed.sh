#!/usr/bin/env bash
# R128 (W11): the connected checks of the confirmed profile, on fresh synthetic databases of their own (random name) and a free port.
# Called at the end of run.sh, and alone by "verify.py connected". NEVER point it at a plant server.
#   SQLCMD=... QR_SQL=... tools/register/e2e/confirmed.sh OUT      (SQLCMD and QR_SQL as for run.sh)
# 1 no daily allocation: hold.cjs, then with the confirmed rules r100-connected.cjs, r104-connected.cjs and r128-identity.cjs;
# 2 with a daily allocation: r101-connected.cjs (casting cell first, the permitted machines, the stored entry, restored drafts).
set -euo pipefail
OUT="${1:?output directory}"; ROOT="${QR_REPO:-$(cd "$(dirname "$0")/../../.." && pwd)}"; : "${QR_SQL:?}" "${SQLCMD:?}"
mkdir -p "$OUT"; OUT=$(cd "$OUT" && pwd); . "$ROOT/tools/register/e2e/setup.sh"
PREFIX="QRC$(date +%H%M%S)$RANDOM"; PREFIX=${PREFIX:0:16}; PORT=$(python3 -c 'import socket;s=socket.socket();s.bind(("127.0.0.1",0));print(s.getsockname()[1])'); BASE="http://127.0.0.1:$PORT"; API=""
stop() { [ -z "$API" ] || { kill "$API" 2>/dev/null || true; wait "$API" 2>/dev/null || true; API=""; }; }
clean() {
  stop
  for db in Master Gdc Cnc; do eval "$SQLCMD" -Q "\"IF DB_ID('${PREFIX}_$db') IS NOT NULL BEGIN ALTER DATABASE [${PREFIX}_$db] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [${PREFIX}_$db]; END\"" > /dev/null 2>&1 || true; done
}
trap clean EXIT
wait_database
SQLCMD="$SQLCMD" bash "$ROOT/tools/create-test-databases.sh" "$PREFIX" ON > "$OUT/databases.log"
eval "$SQLCMD" -b -d "${PREFIX}_Master" -i "$ROOT/db/21_shifts_s1_s2_TEMPLATE.sql" > "$OUT/db21.log"
# only this script's own settings: whatever the caller exported for another profile is dropped
unset $(env | grep -o '^Register__[A-Za-z0-9_]*' || true) QR_TEST_CLOCK_MINUTES QR_TEST_SHIFT 2>/dev/null || true
export ConnectionStrings__Master="$QR_SQL;Database=${PREFIX}_Master" ConnectionStrings__GdcEntries="$QR_SQL;Database=${PREFIX}_Gdc" ConnectionStrings__CncEntries="$QR_SQL;Database=${PREFIX}_Cnc"
export ConnectionStrings__PreEntries="$QR_SQL;Database=${PREFIX}_Master" ConnectionStrings__FinalEntries="$QR_SQL;Database=${PREFIX}_Master"
export Jwt__Key="synthetic-e2e-signing-key-0123456789-abcdefgh" Bootstrap__AdminEmployeeCode=ADM001 Bootstrap__AdminUsername=admin Bootstrap__AdminPassword='Synthetic-Admin-2026!'
export ASPNETCORE_URLS="$BASE" ASPNETCORE_ENVIRONMENT=Development
export Register__Enabled=true Register__SyntheticData=true Register__ApprovalLevels=2 Register__StageTraceability=true Register__OneWheelPerPunch=true Register__CavityRequired=true
export Register__UnreadableCavityAllowed=false Register__CastingDateAtMachining=true Register__MachinesAtStart=false Register__MonthEndLockDays=0 Register__MonthEndHodDays=2 Register__ShiftCutover="$(date -u -d '-30 days' +%F)"
start() {
  stop
  (cd "$ROOT/src/Quality.Api" && exec dotnet bin/Debug/net10.0/Quality.Api.dll > "$OUT/api_$1.log" 2>&1) & API=$!
  wait_api "$BASE" "$API" "$OUT/api_$1.log"
}
P="$ROOT/tools/register/practice"
start seed
node "$ROOT/tools/register/e2e/seed.js" "$BASE" > "$OUT/seed.json"
eval "$SQLCMD" -b -d "${PREFIX}_Master" -Q "\"UPDATE qa.AuditLog SET Timestamp = DATEADD(day, -30, Timestamp) WHERE Action = 'MACHINE_CREATED'\"" > /dev/null
node "$P/confirmed_fixture.cjs" "$BASE" "$OUT/seed.json" "$OUT/flow-none.json" "$OUT/flow-daily.json"
run() { node "$P/$1.cjs" "$BASE" "${@:2}"; echo "PASS: $1"; }
run hold
export Register__ConfirmedRules=true Register__CastingCells=SYN-1,SYN-2 Register__MakerFlowPath="$OUT/flow-none.json"
start no-allocation
run r100-connected
run r104-connected
run r128-identity
export Register__MakerFlowPath="$OUT/flow-daily.json"
start daily-allocation
run r101-connected "$OUT/flow-daily.json"
run r138-connected
run r138-volume
run r139-layout
run r140-sizes
run r139
run r140
