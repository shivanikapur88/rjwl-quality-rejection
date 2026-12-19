#!/usr/bin/env bash
# Exclusively for the R88 synthetic regression DB after seeding a confirmed HOLD.
# The outer transaction never commits. sqlcmd closes it on errors, including 50280.
set -euo pipefail
: "${SQLCMD:?local synthetic SQL test command required}"
[[ ${Register__SyntheticData:-} == true && ${ConnectionStrings__Master:-} == *'Database=QRHELP88_Master' ]]
tmp=$(mktemp -d)
trap 'rm -f "$tmp/upgrade.sql" "$tmp/upgrade.log"; rmdir "$tmp"' EXIT
cat >"$tmp/upgrade.sql" <<'SQL'
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON; SET ARITHABORT ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; SET CONCAT_NULL_YIELDS_NULL ON; SET NUMERIC_ROUNDABORT OFF;
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM qa.RegisterIssue WHERE Issue=8 AND Resolved IS NOT NULL AND FinishedAt IS NULL)
 THROW 50281, 'Seed the synthetic HOLD test first.', 1;
DROP INDEX IX_RegisterIssue_OpenTag ON qa.RegisterIssue;
CREATE UNIQUE INDEX IX_RegisterIssue_OpenTag ON qa.RegisterIssue (ShopId,Ref) WHERE Issue=8 AND Resolved IS NULL;
INSERT qa.RegisterIssue (Id,OwnerId,ShopId,Station,[Date],Shift,Ref,Issue,Created)
 SELECT TOP (1) NEWID(),OwnerId,ShopId,Station,[Date],Shift,Ref,Issue,Created
 FROM qa.RegisterIssue WHERE Issue=8 AND Resolved IS NOT NULL AND FinishedAt IS NULL;
GO
SQL
cat db/28_upgrade_master_register_r87.sql >>"$tmp/upgrade.sql"
printf '\nIF @@TRANCOUNT > 0 ROLLBACK;\n' >>"$tmp/upgrade.sql"
if eval "$SQLCMD" -b -d QRHELP88_Master -i "$tmp/upgrade.sql" >"$tmp/upgrade.log" 2>&1; then
  echo 'Expected the duplicate to block the migration' >&2
  exit 1
fi
grep -q '50280' "$tmp/upgrade.log" || { head -n2 "$tmp/upgrade.log" >&2; exit 1; }
eval "$SQLCMD" -b -d QRHELP88_Master -Q "\"IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('qa.RegisterIssue') AND name='IX_RegisterIssue_OpenTag' AND filter_definition LIKE '%FinishedAt%') THROW 50282, 'Rollback failed.',1;\""
echo 'PASS legacy tag conflict identified, upgrade rolled back'
