#!/usr/bin/env bash
# Analysis release: end-to-end acceptance on a FRESH synthetic test database. NEVER point this at a plant server.
#   SQLCMD="sqlcmd -S localhost,14333 -U sa -P '...' -C" QR_SQL="Server=localhost,14333;User Id=sa;Password=...;TrustServerCertificate=True" \
#     tools/analysis/e2e/run.sh <out-dir>
# Creates QRAN_Master/_Gdc/_Cnc, starts the API on port 5090 with synthetic credentials, seeds through the API (seed.js),
# runs analysis_e2e.js (Playwright, Chromium) and stops the API. Requires a built solution (dotnet build) and Node with playwright.
set -euo pipefail
OUT="${1:?output directory}"; ROOT="${QR_REPO:-$(cd "$(dirname "$0")/../../.." && pwd)}"; : "${QR_SQL:?}"
SQLCMD="$SQLCMD" bash "$ROOT/tools/create-test-databases.sh" QRAN ON
python3 -I "$ROOT/tools/analysis/make_synthetic_bundle.py" "$OUT/fixture" >/dev/null
export ConnectionStrings__Master="$QR_SQL;Database=QRAN_Master" ConnectionStrings__GdcEntries="$QR_SQL;Database=QRAN_Gdc" ConnectionStrings__CncEntries="$QR_SQL;Database=QRAN_Cnc"
export ConnectionStrings__PreEntries="$QR_SQL;Database=QRAN_Master" ConnectionStrings__FinalEntries="$QR_SQL;Database=QRAN_Master"
export Jwt__Key="synthetic-e2e-signing-key-0123456789-abcdefgh" Bootstrap__AdminEmployeeCode=ADM001 Bootstrap__AdminUsername=admin Bootstrap__AdminPassword='Synthetic-Admin-2026!'
export ASPNETCORE_URLS=http://127.0.0.1:5090 ASPNETCORE_ENVIRONMENT=Development
(cd "$ROOT/src/Quality.Api" && exec dotnet bin/Debug/net10.0/Quality.Api.dll > "$OUT/api.log" 2>&1) & API=$!
trap 'kill "$API" 2>/dev/null || true; wait "$API" 2>/dev/null || true' EXIT
# Ready when the bootstrap administrator can sign in (it is created just after the server starts listening).
for _ in $(seq 1 90); do
  [ "$(curl -s -o /dev/null -w '%{http_code}' -H 'Content-Type: application/json' -d '{"username":"admin","password":"Synthetic-Admin-2026!"}' http://127.0.0.1:5090/api/auth/login)" = 200 ] && break; sleep 1
done
node "$ROOT/tools/analysis/e2e/period_display.js"
node "$ROOT/tools/analysis/e2e/analysis_e2e.js" http://127.0.0.1:5090 "$OUT/fixture" "$OUT"
