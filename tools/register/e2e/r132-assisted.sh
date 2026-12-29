#!/usr/bin/env bash
# Synthetic connected check. Use only on the local disposable SQL test server.
set -eu
ROOT=$(pwd)
. "$ROOT/tools/register/e2e/setup.sh"
: "${QR_SQL:?}" "${SQLCMD:?}"
[[ $QR_SQL =~ ^[Ss]erver=(tcp:)?(localhost|127\.0\.0\.1)[,\;] && $SQLCMD =~ (localhost|127\.0\.0\.1) ]] || setup_failed "Requires loopback SQL"
OUT=$(mktemp -d)
PREFIX=QR132$RANDOM$$
BASE=http://127.0.0.1:5191
here=$ROOT/tools/register/e2e
stop() { if [[ -n ${pid:-} ]]; then kill "$pid" 2>/dev/null || true; wait "$pid" || true; pid=; fi; }
cleanup() {
 stop
 for suffix in Master Gdc Cnc; do
   db=${PREFIX}_$suffix
   eval "$SQLCMD" -b -Q "\"IF DB_ID(N'$db') IS NOT NULL BEGIN ALTER DATABASE [$db] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$db]; END\"" >/dev/null || echo "Check disposable database $db"
 done
 rm -rf "$OUT"
}
if curl -s --max-time 2 "$BASE/" >/dev/null; then setup_failed "Port 5191 in use";fi
trap cleanup EXIT
bash tools/create-test-databases.sh "$PREFIX" ON >"$OUT/db.log"
eval "$SQLCMD" -b -d ${PREFIX}_Master -i "$ROOT/db/21_shifts_s1_s2_TEMPLATE.sql" >"$OUT/shift.log"
export ConnectionStrings__Master="$QR_SQL;Database=${PREFIX}_Master" ConnectionStrings__GdcEntries="$QR_SQL;Database=${PREFIX}_Gdc" ConnectionStrings__CncEntries="$QR_SQL;Database=${PREFIX}_Cnc"
export ConnectionStrings__PreEntries="$ConnectionStrings__Master" ConnectionStrings__FinalEntries="$ConnectionStrings__Master"
export Jwt__Key=$(node -p "require('crypto').randomBytes(48).toString('hex')") Bootstrap__AdminEmployeeCode=ADM001
export Bootstrap__AdminUsername=$(node -p "require('./tools/register/e2e/seed.js').ADMIN.username")
export Bootstrap__AdminPassword=$(node -p "require('./tools/register/e2e/seed.js').ADMIN.password")
export ASPNETCORE_URLS=$BASE ASPNETCORE_ENVIRONMENT=Development
export Register__Enabled=true Register__SyntheticData=true Register__ApprovalLevels=2 Register__StageTraceability=true Register__OneWheelPerPunch=true Register__CavityRequired=true Register__UnreadableCavityAllowed=false Register__CastingDateAtMachining=true Register__MachinesAtStart=false Register__MonthEndLockDays=0 Register__MonthEndHodDays=2 Register__ShiftCutover=$(date -u -d '-30 days' +%F)
start() {
 (cd src/Quality.Api && exec dotnet bin/Debug/net10.0/Quality.Api.dll >"$OUT/api-$1.log" 2>&1) &
 pid=$!
 wait_api "$BASE" "$pid" "$OUT/api-$1.log"
}
start seed
node "$here/seed.js" "$BASE" >"$OUT/seed.json"
eval "$SQLCMD" -b -d ${PREFIX}_Master -Q "\"UPDATE qa.AuditLog SET Timestamp=DATEADD(day,-30,Timestamp) WHERE Action='MACHINE_CREATED'\"" >/dev/null
node tools/register/practice/confirmed_fixture.cjs "$BASE" "$OUT/seed.json" "$OUT/none.json" "$OUT/daily.json"
stop
node -e 'const f=require("fs"),o=process.argv[1],d=JSON.parse(f.readFileSync(o+"/daily.json"));d.assignments=d.assignments.filter(a=>a.cell!=="SYN-2"||a.dieId===2);f.writeFileSync(o+"/unique.json",JSON.stringify(d))' "$OUT"
echo '[]' > "$OUT/snap.json"
export Register__ConfirmedRules=true Register__CastingCells=SYN-1,SYN-2 Register__MakerFlowPath="$OUT/unique.json" Register__EnableMachineAssist=true Register__AndonSnapshot="$OUT/snap.json"
start assist
if [[ ${1:-} == r136 ]]; then
  node "$here/r136-hold.cjs" "$BASE" "$OUT/seed.json"
  node "$here/r136-reversal.cjs" "$BASE" "$OUT/seed.json"
else
  node "$here/r132-assisted.cjs" "$BASE" "$OUT"/{seed,unique,snap}.json
  # A separate disposable floor so the closed shift above remains closed.
  stop
  unset Register__ConfirmedRules Register__CastingCells Register__MakerFlowPath Register__EnableMachineAssist Register__AndonSnapshot
  bash "$here/r132-assisted.sh" r136
fi
