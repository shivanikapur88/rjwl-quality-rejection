# R128 (W11). Sourced by run.sh and confirmed.sh. Exit code 3 is a setup failure: the environment, not the register.
setup_failed() { echo "SETUP: $*" >&2; exit 3; }
# the server answers a query before a database is created on it
wait_database() {
  for _ in $(seq 1 60); do eval "$SQLCMD" -b -l 5 -Q "\"SELECT 1\"" > /dev/null 2>&1 && return 0; sleep 1; done
  setup_failed "the test database server did not answer within a minute"
}
# wait_api BASE PID LOG: the API is running, its databases are ready and the bootstrap administrator exists, before anybody signs in
wait_api() {
  local code="" i
  for i in $(seq 1 180); do
    kill -0 "$2" 2>/dev/null || { tail -5 "$3" | cut -c1-300 >&2; setup_failed "the API stopped before it was ready ($3)"; }
    if [ "$(curl -s -m 10 -o /dev/null -w '%{http_code}' "$1/api/health")" = 200 ]; then
      code=$(curl -s -m 20 -o /dev/null -w '%{http_code}' -H 'Content-Type: application/json' -d "{\"username\":\"$Bootstrap__AdminUsername\",\"password\":\"$Bootstrap__AdminPassword\"}" "$1/api/auth/login")
      [ "$code" = 200 ] && return 0
    fi
    sleep 1
  done
  setup_failed "the bootstrap administrator could not sign in within three minutes (last answer: ${code:-none}, $3)"
}
