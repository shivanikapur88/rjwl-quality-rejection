#!/usr/bin/env bash
# R128 (W12). Disposable rehearsal of the installation with RELEASED packages, on databases and a login of its own that are removed
# afterwards. Linux and a local test SQL Server: Windows, IIS and the plant's server are not exercised. NEVER point it at a plant server.
#   SQLCMD="sqlcmd -S localhost,14333 -U sa -P ... -C" QR_SQL="Server=localhost,14333;User Id=...;Password=...;TrustServerCertificate=True;Encrypt=False" \
#     tools/register/e2e/install_rehearsal.sh NEW R131 R130 OUT        three unpacked release folders and a folder for the logs
#  1 fresh installation   2 upgrade from R131   3 upgrade from R130   4 API restart   5 Data Protection keys   6 interrupted operation
#  7 rollback to R131     8 rollback to R130    9 least-privilege readiness           10 missing permission
# Exit 0: every line is PASS. 1: a FAIL line. 3: the environment lacks something and the rehearsal is not a result.
set -uo pipefail
HERE=$(cd "$(dirname "$0")" && pwd); ROOT=$(cd "$HERE/../../.." && pwd); . "$HERE/setup.sh"
[ $# = 4 ] || setup_failed "usage: install_rehearsal.sh NEW R131 R130 OUT"
for p in "$1" "$2" "$3"; do for f in api/Quality.Api.dll db/01_master_schema.sql SHA256SUMS.txt; do [ -f "$p/$f" ] || setup_failed "not an unpacked release: $p ($f is missing)"; done; done
NEW=$(cd "$1" && pwd); declare -A OLD=([131]=$(cd "$2" && pwd) [130]=$(cd "$3" && pwd)); mkdir -p "$4"; OUT=$(cd "$4" && pwd)
[ -n "${SQLCMD:-}" ] && [ -n "${QR_SQL:-}" ] || setup_failed "SQLCMD and QR_SQL are not set (tools/register/e2e/run.sh)"
[[ $QR_SQL =~ [Ss]erver=(tcp:)?(localhost|127\.0\.0\.1)[,\;] && $SQLCMD =~ (localhost|127\.0\.0\.1) ]] || setup_failed "only a test server on this machine (localhost) is allowed"
for t in dotnet node python3 curl openssl sha256sum; do command -v $t > /dev/null || setup_failed "$t is not on PATH"; done
wait_database
TAG=$(openssl rand -hex 4); APIUSER=qr_rehearse_$TAG; WORK=$(mktemp -d); chmod 700 "$WORK"; SEED="$ROOT/db/seed/register_catalogue_synthetic.sql"; API=""; LOCK=""; FAILS=0; PASSES=0; P=""; MADE=()
SERVER=$(python3 -c 'import os;print(";".join(x for x in os.environ["QR_SQL"].split(";") if x.strip() and x.split("=")[0].strip().lower() not in ("user id","uid","user","password","pwd","database","initial catalog","trusted_connection","integrated security")))')
APIPW="Syn-$(openssl rand -hex 12)Aa1!"
export Jwt__Key=$(openssl rand -hex 48) Bootstrap__AdminEmployeeCode=SYNADM Bootstrap__AdminUsername=admin Bootstrap__AdminPassword='Synthetic-Admin-2026!'   # the account seed.js signs in with
unset $(env | grep -o '^Register__[A-Za-z0-9_]*' || true) ASPNETCORE_ENVIRONMENT DOTNET_ENVIRONMENT 2> /dev/null || true
pass() { echo "PASS: $*"; PASSES=$((PASSES + 1)); }
fail() { echo "FAIL: $*"; FAILS=$((FAILS + 1)); }
check() { local t=$1; shift; if "$@"; then pass "$t"; else fail "$t"; fi; }          # check TEXT COMMAND...
sql() { eval "$SQLCMD" -b -d "$1" -i "\"$2\""; }                                       # a file, so that no password is an argument
query() { printf 'SET NOCOUNT ON;\n%s\n' "$2" > "$WORK/q.sql"; eval "$SQLCMD" -b -h -1 -W -d "$1" -i "\"$WORK/q.sql\"" | tr -d '\r'; }
stop() { [ -z "$API" ] || { kill ${1:--TERM} "$API" 2> /dev/null; wait "$API" 2> /dev/null; API=""; }; }
drop() { local db; for db in Master Gdc Cnc; do query master "IF DB_ID('$1_$db') IS NOT NULL BEGIN ALTER DATABASE [$1_$db] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$1_$db]; END" > /dev/null; done; }
clean() { stop; [ -z "$LOCK" ] || wait "$LOCK" 2> /dev/null; for p in "${MADE[@]}"; do drop "$p"; done; query master "IF SUSER_ID('$APIUSER') IS NOT NULL DROP LOGIN [$APIUSER];" > /dev/null; rm -rf "$WORK"; }
trap clean EXIT; trap 'echo "SETUP: interrupted, the rehearsal is not finished" >&2; exit 3' INT TERM
query master "CREATE LOGIN [$APIUSER] WITH PASSWORD = N'$APIPW', CHECK_POLICY = OFF;" > /dev/null || setup_failed "the test login could not be created"

databases() { # databases NAME: three empty databases, a private home folder and a state file of their own
  local db; stop; P=QRIR${TAG}$1; MADE+=("$P"); STATE="$OUT/$1.json"; KEYS="$OUT/$1-home"; rm -rf "$KEYS"; mkdir -p "$KEYS"
  for db in Master Gdc Cnc; do query master "CREATE DATABASE [${P}_$db]; ALTER DATABASE [${P}_$db] SET READ_COMMITTED_SNAPSHOT ON;" > /dev/null || setup_failed "the database ${P}_$db could not be created"; done; }
script() { sql "$1" "$2" >> "$OUT/$P-sql.log" 2>&1 || { fail "$(basename "$2") on ${1##*_} ($OUT/$P-sql.log)"; return 1; }; }
master() { local f n; for n in ${2}; do f=$(ls "$1"/db/${n}_*.sql) && script ${P}_Master "$f" || return 1; done; }     # master PACKAGE "NUMBERS"
entries() { local n db; script ${P}_Gdc "$(ls "$1"/db/02a_*.sql)"; script ${P}_Cnc "$(ls "$1"/db/02b_*.sql)"; for db in Gdc Cnc; do for n in 09 12; do script ${P}_$db "$(ls "$1"/db/${n}_*.sql)"; done; done; }
permissions() { # script 15 for the test login, last, in all three databases
  local db; grep -q "DECLARE @ApiUser sysname = N'qr_api';" "$1"/db/15_*.sql || { fail "script 15 no longer names qr_api in the line this rehearsal replaces"; return 1; }
  sed "s/DECLARE @ApiUser sysname = N'qr_api';/DECLARE @ApiUser sysname = N'$APIUSER';/" "$1"/db/15_*.sql > "$WORK/15_api_permissions.sql"
  for db in Master Gdc Cnc; do query ${P}_$db "IF USER_ID('$APIUSER') IS NULL CREATE USER [$APIUSER] FOR LOGIN [$APIUSER];" > /dev/null; script ${P}_$db "$WORK/15_api_permissions.sql"; done; }
numbers() { ls "$1"/db | grep -oE '^[0-9]{2}[a-c]?' | sort; }
fresh_list() { numbers "$1" | grep -vE '^(02a|02b|06|07|10|14|15|21)$' | tr '\n' ' '; }  # the order of INSTALL.md; verify.py release compares the guide with the package

api() { # api PACKAGE EXPECTED LABEL [Setting=value ...]: starts the released files as they are, settings in the environment only
  local pkg=$1 want=$2 label=$3 i code; shift 3; stop; PORT=$(python3 -c 'import socket;s=socket.socket();s.bind(("127.0.0.1",0));print(s.getsockname()[1])'); BASE="http://127.0.0.1:$PORT"; LOG="$OUT/$P-$label"
  local cs="$SERVER;User Id=$APIUSER;Password=$APIPW"
  (cd "$pkg/api" && exec env HOME="$KEYS" ASPNETCORE_URLS="$BASE" ConnectionStrings__Master="$cs;Database=${P}_Master" ConnectionStrings__GdcEntries="$cs;Database=${P}_Gdc" ConnectionStrings__CncEntries="$cs;Database=${P}_Cnc" \
    ConnectionStrings__PreEntries="$cs;Database=${P}_Master" ConnectionStrings__FinalEntries="$cs;Database=${P}_Master" "$@" dotnet Quality.Api.dll > "$LOG.log" 2>&1) & API=$!
  for i in $(seq 1 600); do kill -0 "$API" 2> /dev/null || break; [ "$(curl -s -m 5 -o /dev/null -w '%{http_code}' "$BASE/api/health")" = 200 ] && break; sleep 0.2; done
  code=$(curl -s -m 60 -o "$LOG-ready.json" -w '%{http_code}' "$BASE/api/health/ready"); READY=$(cat "$LOG-ready.json" 2> /dev/null)
  if [ "$code" = "$want" ]; then pass "$label: readiness $code"; else fail "$label: readiness $code, expected $want: ${READY:0:300}"; fi
  if grep -qF -e "$APIPW" -e "$Jwt__Key" "$LOG-ready.json" "$LOG.log"; then fail "$label: a password or key in the answer or the log"; fi
  [ "$code" = 200 ] || return 0; (wait_api "$BASE" "$API" "$LOG.log") || fail "$label: the first account cannot sign in"; }
ON=(Register__Enabled=true Register__SyntheticData=true Register__ApprovalLevels=2)
client() { local label=$1 t; shift; if t=$(node "$HERE/install_client.cjs" "$BASE" "$STATE" "$@" 2>&1); then pass "$label: $t"; else fail "$label: $t"; fi; }
advice() { check "$1: the answer names $2" grep -q "$2" <<< "$READY"; }
state_of() { curl -s -m 60 -o /dev/null -w '%{http_code}' "$BASE/api/health/ready"; }
off() { # the package's own settings: register off
  local token; api "$1" 200 "$2"; token=$(curl -s -H 'Content-Type: application/json' -d "{\"username\":\"$Bootstrap__AdminUsername\",\"password\":\"$Bootstrap__AdminPassword\"}" "$BASE/api/auth/login" | python3 -c 'import json,sys;print(json.load(sys.stdin)["token"])')
  check "$2: the register is off and answers 403" [ "$(curl -s -o /dev/null -w '%{http_code}' -H "Authorization: Bearer $token" "$BASE/api/register/context")" = 403 ]; }

interrupted_save() { # 6: the API is killed while a save waits in the database. A lock held for the purpose makes the moment certain
  local one="$OUT/$P-interrupted.json" sent n i id seen=0
  printf 'BEGIN TRAN; DECLARE @n int; SELECT @n = COUNT(*) FROM qa.RegisterSubmissions WITH (TABLOCKX, HOLDLOCK); WAITFOR DELAY %s; ROLLBACK;\n' "'00:00:25'" > "$WORK/lock.sql"
  sql ${P}_Master "$WORK/lock.sql" > /dev/null 2>&1 & LOCK=$!
  held() { query ${P}_Master "SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_database_id = DB_ID() AND resource_type = 'OBJECT' AND request_mode = 'X' AND resource_associated_entity_id = OBJECT_ID('qa.RegisterSubmissions') AND request_status = 'GRANT'"; }
  for i in $(seq 1 40); do [ "$(held)" = 1 ] && break; sleep 0.2; done
  rm -f "$one"; node "$HERE/install_client.cjs" "$BASE" "$STATE" send "$one" > "$WORK/send.txt" 2>&1 & sent=$!
  for i in $(seq 1 60); do
    n=$(query master "SELECT COUNT(*) FROM sys.dm_exec_requests r JOIN sys.dm_exec_sessions s ON s.session_id = r.session_id WHERE s.login_name = '$APIUSER' AND r.blocking_session_id <> 0"); [ -f "$one" ] && [ "${n:-0}" -ge 1 ] && { seen=1; break; }; sleep 0.2; done
  stop -KILL; check "$1: the API was killed while the save was waiting in the database" [ $seen = 1 ]
  if wait $sent; then pass "$1: $(cat "$WORK/send.txt")"; else fail "$1: $(cat "$WORK/send.txt")"; fi; wait $LOCK 2> /dev/null; LOCK=""
  id=$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["submissionId"])' "$one"); check "$1: nothing of the save is stored" [ "$(query ${P}_Master "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = '$id'")" = 0 ]
  api "$NEW" 200 after-the-stop "${ON[@]}"; client "$1" again "$one"
  check "$1: the database holds the entry once" [ "$(query ${P}_Master "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = '$id'")" = 1 ]; client "$1" check; }

cp -r "$NEW" "$WORK/new"; sums() { (cd "$1" && sha256sum --quiet -c SHA256SUMS.txt > /dev/null 2>&1); }
echo "== The release folder"; for p in "$NEW" "${OLD[131]}" "${OLD[130]}"; do check "SHA256SUMS.txt agrees with the release of $(sed -n 's/^commit \(.......\).*/\1/p' "$p/BUILD.txt" 2> /dev/null | grep . || echo "R$([ "$p" = "${OLD[131]}" ] && echo 131 || echo 130)")" sums "$p"; done
truncate -s 1000 "$WORK/new/api/Quality.Core.dll"; check "6: a half-copied release is found by SHA256SUMS.txt" bash -c "! (cd '$WORK/new' && sha256sum --quiet -c SHA256SUMS.txt > /dev/null 2>&1)"
rm -rf "$WORK/new"; cp -r "$NEW" "$WORK/new"; check "6: copied again into an empty folder it is complete" sums "$WORK/new"

echo "== 1 Fresh installation, interrupted once"; databases fresh; all=$(fresh_list "$NEW"); last=${all% }; last=${last##* }
master "$NEW" "${all% $last }"; entries "$NEW"; permissions "$NEW"
api "$NEW" 503 stopped-before-$last "${ON[@]}"; advice "6: an installation stopped before script $last" "db/$last"
f=$(ls "$NEW"/db/26_*.sql); awk '/^[[:space:]]*GO[[:space:]]*$/ && ++n == 2 { exit } { print }' "$f" > "$WORK/26_cut.sql"; script ${P}_Master "$WORK/26_cut.sql"     # stopped inside a script: its first batches only
master "$NEW" "26 27 28 $last"; api "$NEW" 200 finished "${ON[@]}"; pass "1 and 6: the scripts were run again from where they stopped"
script ${P}_Master "$SEED"; client "1: fresh installation" seed; client "1: fresh installation" save
api "$NEW" 200 restarted "${ON[@]}"; client "4: API restart" check

echo "== 9 Least privilege"
for s in "DELETE FROM qa.AuditLog" "UPDATE qa.AuditLog SET Action = 'x'" "DELETE FROM qa.RegisterVersions" "CREATE TABLE qa.T(i int)" "ALTER TABLE qa.Users ADD x int" "DROP TABLE qa.Users"; do
  t=$(query ${P}_Master "EXECUTE AS LOGIN = '$APIUSER'; $s;" 2>&1); check "9: refused to the API's login for want of permission: ${s/${P}_Master/master}" grep -qiE "permission" <<< "$t"; done
# Ask SQL for the effective ALTER right inside this disposable database. Never toggle an option to discover access.
check "9: API login has no ALTER right on the disposable database" [ "$(query ${P}_Master "EXECUTE AS LOGIN = '$APIUSER'; SELECT CASE WHEN DB_NAME() = '${P}_Master' THEN HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'ALTER') END; REVERT;")" = 0 ]
check "9: the API's login may delete or alter no entry, version, decision or audit row" [ "$(query ${P}_Master "EXECUTE AS LOGIN = '$APIUSER'; SELECT SUM(HAS_PERMS_BY_NAME(t, 'OBJECT', p)) FROM (VALUES ('qa.RegisterSubmissions'), ('qa.RegisterVersions'), ('qa.RegisterDecisions'), ('qa.AuditLog')) x(t) CROSS JOIN (VALUES ('DELETE'), ('ALTER'), ('CONTROL')) y(p);")" = 0 ]
check "9: the API's login is in no server role and no database owner" [ "$(query ${P}_Master "SELECT (SELECT COUNT(*) FROM sys.server_role_members m JOIN sys.server_principals p ON p.principal_id = m.member_principal_id WHERE p.name = '$APIUSER') + (SELECT COUNT(*) FROM sys.database_role_members m JOIN sys.database_principals p ON p.principal_id = m.member_principal_id JOIN sys.database_principals r ON r.principal_id = m.role_principal_id WHERE p.name = '$APIUSER' AND r.name LIKE 'db[_]%')")" = 0 ]

echo "== 10 A missing permission"
query ${P}_Master "DENY SELECT ON OBJECT::qa.RegisterIssue TO [$APIUSER];" > /dev/null; sleep 11     # the readiness answer is kept for ten seconds
check "10: without one permission the API is not ready" [ "$(state_of)" = 503 ]; READY=$(curl -s "$BASE/api/health/ready"); advice "10: a missing permission" "db/15"
query ${P}_Master "REVOKE SELECT ON OBJECT::qa.RegisterIssue TO [$APIUSER];" > /dev/null; permissions "$NEW"; sleep 11; check "10: script 15 again, and it is ready without a restart" [ "$(state_of)" = 200 ]
query ${P}_Master "DROP USER [$APIUSER]; CREATE USER [$APIUSER] FOR LOGIN [$APIUSER];" > /dev/null; api "$NEW" 503 without-script-15 "${ON[@]}"; advice "10: an installation without script 15" "db/15"; permissions "$NEW"

echo "== 5 Data Protection keys"
CONFIRMED=("${ON[@]}" Register__ConfirmedRules=true Register__StageTraceability=true Register__OneWheelPerPunch=true Register__CavityRequired=true Register__UnreadableCavityAllowed=false Register__CastingDateAtMachining=true Register__MachinesAtStart=false Register__MonthEndLockDays=0 Register__MonthEndHodDays=2
  Register__CastingCells=SYN-1,SYN-2 Register__RequireDailyAssignments=true Register__MakerFlowPath="$OUT/fresh-flow.json" Register__AllocationJournal="$OUT/allocations-$TAG.json")
keys() { find "$KEYS/.aspnet/DataProtection-Keys" -name 'key-*.xml' -printf '%f\n' 2> /dev/null | sort; }
api "$NEW" 200 before-the-restart "${CONFIRMED[@]}"; client "5: before the restart" token; one=$(keys)
api "$NEW" 200 after-the-restart "${CONFIRMED[@]}"; check "5: one key file, the same after the restart" [ -n "$one" -a "$one" = "$(keys)" ]
mv "$KEYS" "$KEYS-kept"; mkdir "$KEYS"; api "$NEW" 200 with-an-empty-key-folder "${CONFIRMED[@]}"; client "5: with the key folder lost, a value from before is refused" publish 409
stop; rm -rf "$KEYS"; mv "$KEYS-kept" "$KEYS"; api "$NEW" 200 with-the-key-folder "${CONFIRMED[@]}"; client "5: with the key folder kept, it is accepted after a restart" publish 200
off "$NEW" as-released; stop

for prior in 131 130; do
  grep -qx "Quality Rejection R$prior" "${OLD[$prior]}/BUILD.txt" || setup_failed "Expected R$prior in BUILD.txt"
done
for n in 131 130; do
  up=$([ $n = 131 ] && echo 2 || echo 3); back=$([ $n = 131 ] && echo 7 || echo 8); old=${OLD[$n]}
  echo "== $up Upgrade from R$n"; databases r$n; master "$old" "$(fresh_list "$old")"; entries "$old"; permissions "$old"
  api "$old" 200 R$n "${ON[@]}"; script ${P}_Master "$SEED"; client "$up: with R$n" seed; client "$up: with R$n" save
  more=$(comm -13 <(numbers "$old") <(numbers "$NEW") | tr '\n' ' '); if [ -n "$more" ]; then api "$NEW" 503 R$n-before-the-new-scripts "${ON[@]}"; master "$NEW" "$more"; permissions "$NEW"; fi; echo "scripts that R$n does not have: ${more:-none}"
  api "$NEW" 200 upgraded "${ON[@]}"; client "$up: after the upgrade" check; client "$up: after the upgrade" save
  api "$NEW" 200 upgraded-and-restarted "${ON[@]}"; client "4: API restart after the upgrade" check
  interrupted_save "6: interrupted after the upgrade from R$n"
  echo "== $back Rollback to R$n"; api "$old" 200 back-to-R$n "${ON[@]}"; client "$back: with R$n again" check; client "$back: with R$n again" save
  api "$NEW" 200 forward-again "${ON[@]}"; client "$back: and forward again" check; off "$NEW" as-released; stop
done
echo "$PASSES passed, $FAILS failed. Windows, IIS and the plant's server were not exercised."; [ $FAILS = 0 ]
