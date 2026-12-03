#!/bin/bash
# Restarts the SQL Server container under the running demo API and measures how long /api/health/ready takes to be "ok"
# again after SQL accepts connections. Traffic: a login + report every 2 s (a busy pool).
OLD=/tmp/claude-0/-home-user-mirahbelle/6a0dccf8-a11e-5c3c-9107-aa8f36d4cac3/scratchpad; PW=$(cat $OLD/sa.txt)
TOK=$(curl -s -X POST http://127.0.0.1:5080/api/auth/login -H 'Content-Type: application/json' -d '{"username":"anita.s","password":"Demo-Pass-12345"}' | python3 -c 'import sys,json;print(json.load(sys.stdin)["token"])')
for i in 1 2 3 4 5; do curl -s -o /dev/null -H "Authorization: Bearer $TOK" "http://127.0.0.1:5080/api/reports/totals?fromDate=2026-11-20&toDate=2026-11-29" & done; wait
docker stop qr-sql >/dev/null
# traffic while the database is down (readiness polls, reports, sign-ins)
for i in $(seq 1 20); do curl -s -o /dev/null http://127.0.0.1:5080/api/health/ready; curl -s -o /dev/null -H "Authorization: Bearer $TOK" "http://127.0.0.1:5080/api/reports/totals?fromDate=2026-11-20&toDate=2026-11-29"; sleep 2; done
docker start qr-sql >/dev/null
for i in $(seq 1 60); do docker exec qr-sql /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$PW" -Q "select 1" >/dev/null 2>&1 && break; sleep 1; done
# wait until every demo database is online
for i in $(seq 1 60); do n=$(docker exec qr-sql /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$PW" -h -1 -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM sys.databases WHERE name LIKE 'QRDEMO%' AND state_desc='ONLINE'" 2>/dev/null | tr -d ' \r'); [ "$n" = "3" ] && break; sleep 1; done
T0=$(date +%s)
for i in $(seq 1 60); do
  curl -s -o /dev/null -H "Authorization: Bearer $TOK" "http://127.0.0.1:5080/api/reports/totals?fromDate=2026-11-20&toDate=2026-11-29" &
  R=$(curl -s http://127.0.0.1:5080/api/health/ready)
  echo "$(( $(date +%s) - T0 ))s $R" | cut -c1-160
  echo "$R" | grep -q '"status":"ok"' && break
  sleep 2
done
echo "recovered after $(( $(date +%s) - T0 )) s from all databases online"
