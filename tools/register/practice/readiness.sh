#!/usr/bin/env bash
# Disposable loopback fixture only. Run with a dedicated restricted test login.
set -euo pipefail
base=${1:?synthetic API loopback URL}
[[ $base =~ ^http://127\.0\.0\.1:[0-9]+$ && ${Register__SyntheticData:-} == true ]]
[[ ${ConnectionStrings__Master:-} == *'Database=QRHELP88_Master' && $ConnectionStrings__Master == *'User Id=qr_fix88;'* ]]
: "${SQLCMD:?test database administrator command}"
file=$(mktemp)
probe() { curl --max-time 20 -sS -o "$file" -w '%{http_code}' "$base/api/health/ready"; }
permission() {
  eval "$SQLCMD" -b -d QRHELP88_Master -Q "\"$1 SELECT ON OBJECT::qa.RegisterIssue TO qr_fix88\""
}
trap 'rm -f "$file"' EXIT
[[ $(probe) == 200 ]]
trap 'permission GRANT; rm -f "$file"' EXIT
permission DENY
sleep 11  # The anonymous readiness probe caches results for ten seconds.
[[ $(probe) == 503 ]]
grep -q 'db/28' "$file"
grep -q 'db/15' "$file"
permission GRANT
sleep 11
trap 'rm -f "$file"' EXIT
[[ $(probe) == 200 ]]
echo 'PASS readiness under restricted login, missing issue grant and recovery'
