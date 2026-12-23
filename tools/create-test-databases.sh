#!/usr/bin/env bash
# Creates three EMPTY test databases on a SQL Server you control and runs the db/ scripts in the documented
# fresh-install order (docs/DATABASE_RUNBOOK.md). Used by the integration tests. NEVER point this at production.
#
#   SQLCMD="sqlcmd -S localhost,14333 -U sa -P '...' -C" tools/create-test-databases.sh [prefix] [rcsi]
#
# prefix  database name prefix (default QRTEST)  ->  <prefix>_Master, <prefix>_Gdc, <prefix>_Cnc
# rcsi    ON|OFF: READ_COMMITTED_SNAPSHOT on all three (default ON - the harder case for the locking fixes)
# The SQLCMD variable must run sqlcmd (v18 tools) and accept -d <db> -i <file> -b.
set -euo pipefail
PREFIX="${1:-QRTEST}"; RCSI="${2:-ON}"
# Guard: letters, digits and underscore only (the prefix is put into SQL), max 20 characters.
[[ "$PREFIX" =~ ^[A-Za-z][A-Za-z0-9_]{0,19}$ ]] || { echo "Refusing prefix '$PREFIX': use letters, digits and _ only." >&2; exit 2; }
# Guard: the script DROPS <prefix>_Master/_Gdc/_Cnc. Refuse prefixes that look like the production database names.
case "$(echo "$PREFIX" | tr '[:lower:]' '[:upper:]')" in
  QUALITYMASTERDB*|GDC_ANDONDB*|MACHINESHOPDB*|"") echo "Refusing prefix '$PREFIX': it looks like a production database name." >&2; exit 2;;
esac
DB_DIR="$(cd "$(dirname "$0")/../db" && pwd)"
: "${SQLCMD:?Set SQLCMD to the sqlcmd command line for the test server}"

run()  { local out; out=$(eval "$SQLCMD" -b -d "$1" -i "$2" 2>&1) || { printf '%s\n' "$out" >&2; echo "  FAILED  $1 <- $(basename "$2")" >&2; exit 1; }; echo "  ok  $1 <- $(basename "$2")"; }
q()    { local out; out=$(eval "$SQLCMD" -b -Q "\"$1\"" 2>&1) || { printf '%s\n' "$out" >&2; exit 1; }; }

for db in Master Gdc Cnc; do
  name="${PREFIX}_${db}"
  q "IF DB_ID('$name') IS NOT NULL BEGIN ALTER DATABASE [$name] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$name]; END; CREATE DATABASE [$name]; ALTER DATABASE [$name] SET READ_COMMITTED_SNAPSHOT $RCSI;"
done
echo "Created ${PREFIX}_Master, ${PREFIX}_Gdc, ${PREFIX}_Cnc (READ_COMMITTED_SNAPSHOT $RCSI)"

M="${PREFIX}_Master"
run "$M" "$DB_DIR/01_master_schema.sql"
run "$M" "$DB_DIR/02c_entries_schema_PRE_FINAL.sql"      # PRE and FINAL entries live in the master database
run "$M" "$DB_DIR/03_seed_reference.sql"
run "$M" "$DB_DIR/04_seed_phenomena.sql"
run "$M" "$DB_DIR/08_upgrade_master_review_fixes.sql"
run "$M" "$DB_DIR/09_upgrade_entries_indexes.sql"
run "$M" "$DB_DIR/11_upgrade_master_shifts_corrections.sql"
run "$M" "$DB_DIR/12_upgrade_entries_shift_reversal.sql"
run "$M" "$DB_DIR/13_upgrade_master_production_counts.sql"
run "$M" "$DB_DIR/16_upgrade_master_login_known_clients.sql"
run "$M" "$DB_DIR/17_upgrade_master_phenomenon_report_class.sql"
run "$M" "$DB_DIR/18_upgrade_master_analysis_datasets.sql"
run "$M" "$DB_DIR/19_upgrade_master_shopfloor_register.sql"
run "$M" "$DB_DIR/20_upgrade_master_register_verification.sql"
run "$M" "$DB_DIR/22_upgrade_master_register_r59.sql"
run "$M" "$DB_DIR/23_upgrade_master_register_r60.sql"   # R60: one rework result per version, group records
run "$M" "$DB_DIR/24_upgrade_master_register_r61.sql"   # R61: recorded HOD route, reserved group numbers
run "$M" "$DB_DIR/25_upgrade_master_register_r65.sql"   # R65: a rework result keeps the booking it was recorded against
run "$M" "$DB_DIR/26_upgrade_master_register_r66.sql"   # R66: a stored rework binding names this booking or one of its own approved amendments
run "$M" "$DB_DIR/27_upgrade_master_register_r67.sql"   # R67: the binding rule over the whole amendment history; unresolved results listed by the API's rule
run "$M" "$DB_DIR/28_upgrade_master_register_r87.sql"
run "$M" "$DB_DIR/29_upgrade_master_register_r124.sql"   # R124: finds the corrections of a booking without reading the whole table
run "$M" "$DB_DIR/seed/register_catalogue_synthetic.sql"   # R59: synthetic catalogue (invented labels)
for db in Gdc Cnc; do
  if [ "$db" = Gdc ]; then run "${PREFIX}_Gdc" "$DB_DIR/02a_entries_schema_GDC_AndonDB.sql"; else run "${PREFIX}_Cnc" "$DB_DIR/02b_entries_schema_MachineShopDB.sql"; fi
  run "${PREFIX}_$db" "$DB_DIR/09_upgrade_entries_indexes.sql"
  run "${PREFIX}_$db" "$DB_DIR/12_upgrade_entries_shift_reversal.sql"
done
# Re-run everything that claims to be idempotent: must succeed and change nothing.
for f in 01_master_schema 03_seed_reference 04_seed_phenomena 08_upgrade_master_review_fixes 09_upgrade_entries_indexes 11_upgrade_master_shifts_corrections 12_upgrade_entries_shift_reversal 13_upgrade_master_production_counts 16_upgrade_master_login_known_clients 17_upgrade_master_phenomenon_report_class 18_upgrade_master_analysis_datasets 19_upgrade_master_shopfloor_register 20_upgrade_master_register_verification 22_upgrade_master_register_r59 23_upgrade_master_register_r60 24_upgrade_master_register_r61 25_upgrade_master_register_r65 26_upgrade_master_register_r66 27_upgrade_master_register_r67 28_upgrade_master_register_r87 29_upgrade_master_register_r124 seed/register_catalogue_synthetic; do run "$M" "$DB_DIR/$f.sql"; done
run "${PREFIX}_Gdc" "$DB_DIR/02a_entries_schema_GDC_AndonDB.sql"; run "${PREFIX}_Cnc" "$DB_DIR/02b_entries_schema_MachineShopDB.sql"
for db in Gdc Cnc; do for f in 09_upgrade_entries_indexes 12_upgrade_entries_shift_reversal; do run "${PREFIX}_$db" "$DB_DIR/$f.sql"; done; done
# db/15 (API permissions) needs a server login and is run by the integration tests with a temporary one; see the runbook.
echo "Fresh install + idempotent re-run complete."
