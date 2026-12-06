#!/usr/bin/env bash
# Run only on an isolated test host. Starts its own SQL Server and accepts no existing database address.
set -euo pipefail
root=$(cd "$(dirname "$0")/../../.." && pwd)
cd "$root"
missing=()
for tool in docker dotnet node python3 openssl git curl; do
  command -v "$tool" >/dev/null || missing+=("$tool")
done
node -e 'require.resolve("axe-core/axe.min.js"); require("node:fs").accessSync(require("playwright").chromium.executablePath())' 2>/dev/null || missing+=("Playwright Chromium and axe-core")
python3 -c 'import openpyxl' 2>/dev/null || missing+=("Python openpyxl")
if (("${#missing[@]}")); then echo "Missing trial prerequisites: ${missing[*]}" >&2; exit 2; fi
docker info >/dev/null
if [[ "${1:-}" == --check ]]; then echo 'Trial dependencies and Docker daemon available.'; exit 0; fi
out=${1:?Supply a new or empty results directory}
[[ ${ACCEPT_EULA:-} == Y ]] || { echo 'The test host owner must accept the SQL Server Developer licence to run this rehearsal (ACCEPT_EULA=Y).' >&2; exit 2; }
mkdir -p "$out"; out=$(cd "$out" && pwd)
[[ -z $(ls -A "$out") ]] || { echo 'Choose an empty results directory.' >&2; exit 2; }
python3 - <<'PY'
import socket
with socket.socket() as register, socket.socket() as analysis:
    for sock, port in [(register,5091),(analysis,5090)]: sock.bind(('127.0.0.1',port))
PY
export QR_REPO="$root"
export SQLCMDPASSWORD="Trial1-$(openssl rand -hex 24)" MSSQL_PID=Developer
export MSSQL_SA_PASSWORD="$SQLCMDPASSWORD"
container=$(docker run -d --rm -p 127.0.0.1::1433 -e ACCEPT_EULA -e MSSQL_PID -e MSSQL_SA_PASSWORD \
  -v "$root/db:$root/db:ro" mcr.microsoft.com/mssql/server:2022-latest)
trap 'docker stop "$container" >/dev/null || true' EXIT
port=$(docker port "$container" 1433/tcp); port=${port##*:}
export SQLCMD="docker exec -e SQLCMDPASSWORD $container /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C"
for _ in $(seq 1 90); do
  if $SQLCMD -b -Q 'SELECT 1' >/dev/null 2>&1; then break; fi
  sleep 2
done
$SQLCMD -b -Q 'SELECT 1' >/dev/null
export QR_TEST_SQL="Server=127.0.0.1,$port;User Id=sa;Password=$SQLCMDPASSWORD;TrustServerCertificate=True"
export QR_SQL="$QR_TEST_SQL"
unset QR_TEST_KEEP
dotnet build src/Quality.Tests.Integration/Quality.Tests.Integration.csproj > "$out/build.log"
dotnet src/Quality.Tests.Integration/bin/Debug/net10.0/Quality.Tests.Integration.dll | tee "$out/integration.log"
grep -Eq 'Total: [1-9][0-9]*, Errors: 0, Failed: 0, Skipped: 0, Not Run: 0' "$out/integration.log"
bash tools/register/e2e/run.sh "$out/register" "$(node -p 'require.resolve("axe-core/axe.min.js")')"
mkdir -p "$out/analysis"
bash tools/analysis/e2e/run.sh "$out/analysis"
