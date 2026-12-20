# Database runbook

**Do not run every script in filename order against every database.** Each script says which database it belongs to. All scripts are idempotent unless stated otherwise. None deletes entries, users or masters; `06` removes the old shop-to-stage mappings it replaces, and `08` resynchronises the derived login-identifier rows with `qa.Users`. Use `sqlcmd -b` so a script stops at its first error, and `-f 65001` so the files are read as UTF-8 (all scripts are ASCII today; a future workbook with characters such as "°" would need it). Review every script before running it in production, and take a backup first (section 5).

`<I>` = SQL Server instance. Use `-E` for Windows authentication, or `-U … -P …`.

**Requirements:** **SQL Server 2017 or later** (scripts 10, 12 and 15 check the server version and stop with error 50015); any database compatibility level, so the levels of GDC_AndonDB and MachineShopDB are never changed. Tested on SQL Server 2022. The scripts add **no filtered indexes to GDC_AndonDB and MachineShopDB**, so maintenance jobs of the systems that own those databases are not affected by QUOTED_IDENTIFIER settings. For any ad-hoc SQL against these tables with `sqlcmd`, add `-I` (QUOTED_IDENTIFIER ON); without it, writes to tables with filtered indexes fail with error 1934.

## Script map

| Script | Database | Fresh install | Upgrade | Notes |
|---|---|:---:|:---:|---|
| `01_master_schema.sql` | QualityMasterDB | yes | (re-run harmless) | schema `qa`, master tables |
| `02a_entries_schema_GDC_AndonDB.sql` | GDC_AndonDB | yes | no | adds schema `qa` + one table; nothing else in GDC_AndonDB |
| `02b_entries_schema_MachineShopDB.sql` | MachineShopDB | yes | no | same, for CNC |
| `02c_entries_schema_PRE_FINAL.sql` | QualityMasterDB | yes | no | PRE + FINAL entries table |
| `03_seed_reference.sql` | QualityMasterDB | yes | (re-run harmless) | roles, 4 shops, 4 stages, mappings |
| `04_seed_phenomena.sql` | QualityMasterDB | yes | **only with a plan** | 145 phenomena; inserts only missing ones, never renames |
| `05_DEV_ONLY_placeholder_machines.sql` | QualityMasterDB | **development only** | **never** | fake `DEV-*` machines |
| `06_migration_four_shops.sql` | QualityMasterDB | no | only from the old two-shop layout | then re-run 03 (**not** 05) |
| `07_migration_add_quantity.sql` | every entry DB with an old table | no | only if `Quantity` is missing | old rows get quantity **1: an assumption to confirm** |
| `08_upgrade_master_review_fixes.sql` | QualityMasterDB | **yes** | **yes** | review fixes Q2/Q3/Q5/Q6, version columns |
| `09_upgrade_entries_indexes.sql` | **each** entry DB (GDC_AndonDB, MachineShopDB, QualityMasterDB) | **yes** | **yes** | indexes for machine checks and paging |
| `10_load_production_machines.sql` | QualityMasterDB | when the list is approved | when the list changes | validated machine load with dry run (section 3) |
| `11_upgrade_master_shifts_corrections.sql` | QualityMasterDB | **yes** | **yes** | shift definitions (A 06:00, B 14:00, C 22:00), correction requests |
| `12_upgrade_entries_shift_reversal.sql` | **each** entry DB | **yes** | **yes** | production date + shift, reversal markers; **backfills existing rows** (IST, A/B/C times written in the script) |
| `13_upgrade_master_production_counts.sql` | QualityMasterDB | **yes** | **yes** | `qa.ProductionCounts` for the rejection rate |
| `14_production_counts_feed_TEMPLATE.sql` | QualityMasterDB | no | when a feed is agreed | **template**: read-only feed of production counts from the production systems; fill in the source names first |
| `16_upgrade_master_login_known_clients.sql` | QualityMasterDB | **yes** | **yes** | remembers which logins signed in from which address, so login-throttle exemptions survive API restarts |
| `17_upgrade_master_phenomenon_report_class.sql` | QualityMasterDB | **yes** | **yes** | stable reporting class on phenomena: the machining-stage "SETTING" phenomenon counts in CR (plant rule, 30 Nov 2026); a later rename does not change it. **Required by this API version** (reports read the column) |
| `18_upgrade_master_analysis_datasets.sql` | QualityMasterDB | **yes** | **yes** | analysis release (pilot): workbook-derived analysis datasets, one complete bundle per row, kept apart from live entries. **Required by this API version** (the Analysis screens read it) |
| `19_upgrade_master_shopfloor_register.sql` | QualityMasterDB | **yes** | **yes** | shop-floor register: submissions, versions, decisions, shift closes, attendance, station-machine map, reconciliation runs and (B7) retired entry numbers. **Required by this API version**; the register itself stays off until `Register:Enabled` is set ([BUILD_AND_DEPLOY.md](BUILD_AND_DEPLOY.md) §3) |
| `20_upgrade_master_register_verification.sql` (R55) | QualityMasterDB | **yes** | **yes** | two-level review: the `Verified` state, the `Verify` decision, one decision of each kind per version, and the reason code on a returned entry (`ReasonCode`). **Required by this API version** (readiness reports `qa.RegisterDecisions ReasonCode (db/20)` as missing until it has run). Run after 19 and before 15. Safe to run again. **R56:** also adds trigger `qa.TR_RegisterDecisions_Signers` (no one verifies and approves the same version; no one signs their own entry); it checks the data first and stops **before any change** with 50021 (a version with two decisions of one kind), 50022 or 50023 (an unknown status or decision); the change itself is one transaction. Running 19 again after 20 is safe (19 no longer brings back the one-decision-per-version index). **R57:** the preflight also stops with 50024 (listing up to 20 entries) when a stored `Verify` or `Approve` is by the maker, by a version's submitter, or by someone who made the other decision on the same version. It enables the trigger, adds the filtered unique index `UX_RegisterDecisions_Signer`, and rebuilds `UX_RegisterDecisions_VersionDecision` if its keys or filter are wrong. **R58:** it also rebuilds `UX_RegisterDecisions_Signer` when its keys are not `SubmissionId, VersionNo, DecidedBy` in that order, its filter is not Verify and Approve, or it is disabled, and re-enables a disabled `UX_RegisterDecisions_VersionDecision`; the final check requires both enabled. Run `db/15` afterwards: it now grants the API login `VIEW DEFINITION` on `qa.RegisterDecisions` (that table only), which readiness needs to read the signer index's filter |
| `22_upgrade_master_register_r59.sql` (R59) | QualityMasterDB | **yes** | **yes** | R59: a commit marker on each booking (`RowVer rowversion`, `RowVerNum` computed as `bigint`) for the reviewer's earlier-page check, and the catalogue columns for the revised sheets and the rework matrix (`StableKey`, `OptionNo`, `ExportAlias`, `CatalogueVersion` on `qa.RegisterDefects`, unique `StableKey` where set; the stage list widened to GDC, PO, MC, PT, FI and the rework groups G12, G3A, G3B4, G5). **Required by this API version** (readiness reports `qa.RegisterSubmissions RowVerNum (db/22)` until it has run). Run after 20 and before 15. It stops with 50031, before any change, if 19 or 20 has not run; the change is one transaction. Safe to run again. Adding a `rowversion` column writes every row of `qa.RegisterSubmissions` once: run it in a quiet window |
| `23_upgrade_master_register_r60.sql` (R60) | QualityMasterDB | **yes** | **yes** | R60: one rework result (PASS or FAIL) per version of a booking, as the unique filtered index `UX_RegisterDecisions_OneOutcome`, and the group-decision record `qa.RegisterDecisionGroups` (append-only; a trigger refuses updates and deletes). **Required by this API version** (readiness reports `qa.RegisterDecisions UX_RegisterDecisions_OneOutcome (db/23)` until it has run). Run after 22 and before 15. It stops before any change with 50040 if 19, 20 or 22 has not run, and with 50041 if a version already carries two results (the query is in its header; settle them with the database owner). The change is one transaction. Safe to run again **R61:** the prerequisite checks (50040, 50041), the change, a check of the result (50042) and the SchemaVersions row are one batch that stops on the first error, so a runner that carries on after a failed batch changes nothing. The index must be exactly `SubmissionId, VersionNo` (ascending) with the filter `Decision IN (N'ReworkPass', N'ReworkFail')`; a wrong one is rebuilt and readiness reports it until then. A correct index is kept as it is on a rerun |
| `24_upgrade_master_register_r61.sql` (R61) | QualityMasterDB | **yes** | **yes** | R61: the route of a version (`qa.RegisterVersions.Route`, `HodResolution` for a month-end correction by an HOD that another HOD signs; check `CK_RegisterVersions_Route`), and `qa.RegisterReservedGroupIds` (append-only, error 51908 on update or delete), filled with every group number named on decisions recorded before db/23 and refreshed on every run. **Required by this API version** (readiness reports `qa.RegisterVersions Route CK_RegisterVersions_Route (db/24)` until it has run). Run after 23 and before 15. It stops with 50240 before any change if 19, 20, 22 or 23 has not run, and with 50241 if a stored version carries a Route other than NULL or `HodResolution` (query in the script header). R62 (Astra R61 M5): the change, the check of the result and the SchemaVersions row are one transaction; a disabled or untrusted route check is switched on WITH CHECK, a route check of another rule is replaced, a missing primary key on the reserved table is added and the append-only trigger is rewritten if not as written and switched on, all BEFORE the check; a result that is still not right (or a same-named object it cannot repair) rolls everything back with 50242 (or the database's own error) and writes no SchemaVersions row. Safe to run again: a rerun changes nothing and still runs the check. Readiness (R62) also checks the route check's rule, compared the same way. R63 (Astra R62 M4): the rule is compared with the text SQL Server keeps for it, exactly (`([Route] IS NULL OR [Route]=N'HodResolution')` or the other order), so the literal is compared as written: a check of `N'Hod Resolution'` is replaced before the marker is written, and readiness reports it on an upgraded database. Run db/24 again on an upgraded database to repair such a check. R64 (Astra R63 M5): the only value is exactly `HodResolution`: the preflight (50241) and the check compare it binary and by length (`([Route] IS NULL OR ([Route]) collate Latin1_General_BIN2=N'HodResolution' AND datalength([Route])=(26))`), so `hodresolution` or `HodResolution ` stop the script before any change; R61–R63's rule is replaced by a rerun and reported by readiness until then |
| `25_upgrade_master_register_r65.sql` (R65) | QualityMasterDB | **yes** | **yes** | R65 (Astra R64 H4): `qa.RegisterDecisions.EffectiveSubmissionId` (uniqueidentifier NULL) and `EffectiveVersion` (int NULL): a rework PASS/FAIL keeps the booking it was recorded against (the approved amendment then in force, or the rework booking itself, with its version), so a request sent again is a replay only when it names that same booking, and a stale tablet is told which booking the result belongs to. Check `CK_RegisterDecisions_Effective`: both NULL, or both set with a version of 1 or more on a rework result only. **Required by this API version** (readiness reports `qa.RegisterDecisions EffectiveSubmissionId EffectiveVersion CK_RegisterDecisions_Effective (db/25)` until it has run). Run after 24 and before 15. It stops with 50250 before any change if 19–24 have not run, and with 50251 if a column of that name already exists with another type or nullability, or a stored decision would break the rule (query in the script header). As db/24: the change, the check of the result (50252: columns by type and nullability, the check switched on, trusted and exactly as SQL Server keeps it) and the SchemaVersions row are one transaction; a check of another rule is replaced, a disabled or untrusted one switched on WITH CHECK. Results recorded before db/25 keep NULL and are read against the booking as it stands. Safe to run again |
| `21_shifts_s1_s2_TEMPLATE.sql` (R55) | QualityMasterDB | no | **no — template** | the plant's two 12-hour shifts S1 and S2 in place of A, B and C. **Not run by any install step.** The times in it are placeholders until Plant Quality confirms them ([PLANT_DECISIONS_R55.md](register/PLANT_DECISIONS_R55.md), question 1); run it only at a shift boundary, on separate authorization. **R60:** it now stops before any change with 50210 (S1 not before S2, or not 06:00 and 18:00) or 50211 (a blank shift code or one with spaces); it switches every shift off, then sets S1 (order 1) and S2 (order 2); and it checks the result, rolling back with 50212 unless the active shifts are exactly S1 06:00 and S2 18:00. A filtered unique index keeps the active sort orders distinct. After `Register:ShiftCutover`, readiness reports `shifts: not_s1_s2` (503) until it has run **R61:** the checks (50210, 50211) run before anything changes, and the constraint drops, the active-only indexes and the S1/S2 rows are one transaction in one batch: any error leaves the shift rows, constraints and indexes as they were, also with a runner that carries on. Readiness and the calendar switch at the S1 start (06:00 plant time) of `Register:ShiftCutover`, not at the legacy calendar's day start |
| `15_api_permissions.sql` (run **last**, after 16, 18, 19, 20, 22, 23 and 24) | **each** of the three databases | **yes** | **yes**, **every upgrade** | least-privilege rights for the API login (`@ApiUser`, default `qr_api`); replaces the older schema-wide grants. A table that does not exist yet is skipped with a warning, so it must run again after every script that adds tables. **R62:** it also grants `INSERT` on `qa.RegisterReservedGroupIds` (the API reserves a group number it refused, so that a late copy of the same group can never record it); and `VIEW DEFINITION` on `qa.RegisterVersions` (that table only), which readiness needs to read the route check's rule; readiness reports both until it has run |

All scripts set `QUOTED_IDENTIFIER ON` themselves where needed. `sqlcmd` starts with it OFF, and SQL Server then refuses the filtered indexes in 11; a unit test now checks this for every script.

## 1. Fresh installation

1. Create `QualityMasterDB` (only after approval): `CREATE DATABASE QualityMasterDB;`
2. Master:
```bash
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/01_master_schema.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/02c_entries_schema_PRE_FINAL.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/03_seed_reference.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/04_seed_phenomena.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/08_upgrade_master_review_fixes.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/09_upgrade_entries_indexes.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/11_upgrade_master_shifts_corrections.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/12_upgrade_entries_shift_reversal.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/13_upgrade_master_production_counts.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/16_upgrade_master_login_known_clients.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/17_upgrade_master_phenomenon_report_class.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/18_upgrade_master_analysis_datasets.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/19_upgrade_master_shopfloor_register.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/20_upgrade_master_register_verification.sql
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/22_upgrade_master_register_r59.sql
```
3. Existing entry databases (check first that schema `qa` and `qa.QualityRejectionEntries` do not already exist there for something else):
```bash
sqlcmd -S <I> -E -b -d GDC_AndonDB   -i db/02a_entries_schema_GDC_AndonDB.sql
sqlcmd -S <I> -E -b -d GDC_AndonDB   -i db/09_upgrade_entries_indexes.sql
sqlcmd -S <I> -E -b -d GDC_AndonDB   -i db/12_upgrade_entries_shift_reversal.sql
sqlcmd -S <I> -E -b -d MachineShopDB -i db/02b_entries_schema_MachineShopDB.sql
sqlcmd -S <I> -E -b -d MachineShopDB -i db/09_upgrade_entries_indexes.sql
sqlcmd -S <I> -E -b -d MachineShopDB -i db/12_upgrade_entries_shift_reversal.sql
```
4. Machines: production → section 3. Development/test only → `05_DEV_ONLY_placeholder_machines.sql`.
5. Verify:
```sql
SELECT s.StageCode, COUNT(*) FROM qa.RejectionPhenomena p JOIN qa.InspectionStages s ON s.Id = p.InspectionStageId GROUP BY s.StageCode;
-- GDC_SHOP 25, CNC_SHOP 52, PRE_TREATMENT 34, FINAL 34
SELECT Script, AppliedAt FROM qa.SchemaVersions;   -- 08, 11, 13, 16, 17, 18, 19, 19b, 19c and 19d register here (09, 12 and 15 do not; check them by their objects)
```
6. API database login (least privilege; the API never needs DDL rights). Run it **after** every schema script above, 19 included, in all three databases. The DBA creates the server login once (`CREATE LOGIN [qr_api] ...`, or a Windows/domain account), then:
```bash
sqlcmd -S <I> -E -b -d QualityMasterDB -i db/15_api_permissions.sql
sqlcmd -S <I> -E -b -d GDC_AndonDB     -i db/15_api_permissions.sql
sqlcmd -S <I> -E -b -d MachineShopDB   -i db/15_api_permissions.sql
```
   It grants table by table and prints the result. In the master: read access to the `qa` tables the API uses; writes only where the API maintains data; `qa.AuditLog` is append-only (SELECT, INSERT). In every entries table: SELECT, INSERT, and UPDATE of **only** `ReversedAt` and `ReversedByCorrectionId` (approved corrections). In GDC_AndonDB and MachineShopDB nothing else is granted. The integration tests run the API as a login with exactly these rights.
   **Earlier versions of this runbook granted `SELECT, INSERT` on the whole `qa` schema in GDC_AndonDB and MachineShopDB. That is not enough: approving a GDC or CNC correction failed with a permission error.** Running 15 fixes it and removes the old schema-wide grants.
7. Start the API with the `Bootstrap:*` settings to create the first administrator, then remove them ([BUILD_AND_DEPLOY.md](BUILD_AND_DEPLOY.md)).

This exact order is what `tools/create-test-databases.sh` and the integration-test fixture run (on SQL Server 2022), followed by a second run of every idempotent script.

## 2. Upgrade of an existing installation

Plan a short maintenance window. **Every user must sign in again once** after the upgrade from the supplied version, because tokens issued before it carry no token version.

1. Back up all three databases (section 5).
2. Stop the API (application pool / service).
3. If the master still has the old two-shop layout: `06_migration_four_shops.sql`, then `03_seed_reference.sql`. **Never 05.** Note: entries the old layout saved for the PRE/FINAL stages under the GDC/CNC shops stay in GDC_AndonDB/MachineShopDB under those shops; they are not moved to the new PRE/FINAL shops. Decide with the business whether they must be migrated (not done by any script).
   If `QualityMasterDB` has no `qa.QualityRejectionEntries` table yet (installations before PRE/FINAL had their own shops), run `02c_entries_schema_PRE_FINAL.sql` in it now: steps 6 and 7 need it.
4. If an entries table has no `Quantity` column: `07_migration_add_quantity.sql` in that database. Old rows get quantity **1**. That is an assumption, not a recovered fact: confirm it with the business, or correct the rows afterwards.
5. `08_upgrade_master_review_fixes.sql` in QualityMasterDB.
   * If it stops with **error 50080**, two users share a username/employee code (possible with the old schema). It lists them. Rename one account of each pair in `qa.Users`, then run 08 again. The column additions from the first run are kept; that is harmless.
6. `09_upgrade_entries_indexes.sql` in **each** entry database: GDC_AndonDB, MachineShopDB **and QualityMasterDB** (PRE/FINAL).
7. `11_upgrade_master_shifts_corrections.sql` in QualityMasterDB, then `12_upgrade_entries_shift_reversal.sql` in **each** entry database (the same three), then `13_upgrade_master_production_counts.sql` and `16_upgrade_master_login_known_clients.sql` in QualityMasterDB. 12 fills `ProductionDate`/`ShiftCode` for existing entries from their server time, using IST (UTC+05:30) and the A/B/C start times written at the top of the script. If the plant's shifts differ, edit those values **and** `qa.ShiftDefinitions` to match before running it. In QualityMasterDB the script refuses to run if they differ (error 50013), and it prints the parameters and row count it uses. On large tables it works through the table in id ranges of 1,500 rows (below SQL Server's lock-escalation threshold), committing each range; if it stops, run it again and it continues with the rows still empty.
7a. The master scripts this installation does not have yet, in order: `17_upgrade_master_phenomenon_report_class.sql`, `18_upgrade_master_analysis_datasets.sql`, `19_upgrade_master_shopfloor_register.sql`, `20_upgrade_master_register_verification.sql` (R55) (each is safe to run again). **R55:** check 20 with `SELECT Script FROM qa.SchemaVersions WHERE Script = N'20_upgrade_master_register_verification';` (one row) and `SELECT COL_LENGTH(N'qa.RegisterDecisions', N'ReasonCode');` (not NULL). **R56:** also `SELECT OBJECT_ID(N'qa.TR_RegisterDecisions_Signers', N'TR');` (not NULL) and `SELECT Script FROM qa.SchemaVersions WHERE Script = N'20b_register_distinct_signers';` (one row). **R57:** also `SELECT is_disabled FROM sys.triggers WHERE name = N'TR_RegisterDecisions_Signers';` (0) and `SELECT is_unique, has_filter FROM sys.indexes WHERE name = N'UX_RegisterDecisions_Signer';` (1, 1); readiness checks the same. **R58:** also `SELECT i.is_disabled, i.filter_definition, (SELECT STRING_AGG(c.name, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0) FROM sys.indexes i WHERE i.name = N'UX_RegisterDecisions_Signer';` (0, the Verify/Approve filter, `SubmissionId,VersionNo,DecidedBy`), and after `db/15`, as the API login, `SELECT HAS_PERMS_BY_NAME(N'qa.RegisterDecisions', N'OBJECT', N'VIEW DEFINITION');` (1). If 20 stops with 50021–50024, nothing was changed: list the rows with the query in the message, resolve them with the database owner, and run 20 again. **R59:** then `22_upgrade_master_register_r59.sql`; check with `SELECT Script FROM qa.SchemaVersions WHERE Script = N'22_upgrade_master_register_r59';` (one row) and `SELECT COL_LENGTH(N'qa.RegisterSubmissions', N'RowVerNum');` (not NULL); its last message says "completed". Then load the register catalogue (Post Operations list and rework matrix): on the plant server the SQL generated from the plant's **private** catalogue file with `tools/register/catalogue/catalogue_sql.js` (see [register/CATALOGUE.md](register/CATALOGUE.md); the file and its SQL stay outside Git); on a test database `db/seed/register_catalogue_synthetic.sql`. Both are safe to run again; they stop with 50032 if `db/22` has not run. Run `db/20` again first: it now rejects a signer filter whose quoted values differ (for example `N'Ver ify'`) and a descending key, and rebuilds the index. **R60:** then `23_upgrade_master_register_r60.sql`; check with `SELECT Script FROM qa.SchemaVersions WHERE Script = N'23_upgrade_master_register_r60';` (one row), `SELECT is_unique, has_filter, is_disabled FROM sys.indexes WHERE name = N'UX_RegisterDecisions_OneOutcome';` (1, 1, 0) and `SELECT OBJECT_ID(N'qa.RegisterDecisionGroups', N'U');` (not NULL); its last message says "completed". If it stops with 50041, nothing was changed. Do **not** run `21_shifts_s1_s2_TEMPLATE.sql` as part of an upgrade. Check with `SELECT Script FROM qa.SchemaVersions` and by their objects.
    **B9 (Astra L1): check the register's markers on every upgrade, from B6 to B10.** This release's 19 adds, only where missing, the retired-id table (B7, marker `19b_register_retired_ids`), its correction column `ReplacedBy` (B9, marker `19c_register_replacements`), and (B11, marker `19d_register_close_ops`) the link role column `ReplacedRole` and the close-number table `qa.RegisterCloseOps`. Run this release's 19 again whenever **any** of the rows or objects below is missing (a B6 database lacks the table; a B7 database has the table but not the 19b marker; a B7 or B8 database lacks `ReplacedBy` and 19c; a B9 or B10 database lacks `ReplacedRole`, `qa.RegisterCloseOps` and 19d), then confirm all of them:
    ```sql
    SELECT Script FROM qa.SchemaVersions WHERE Script IN (N'19_upgrade_master_shopfloor_register', N'19b_register_retired_ids', N'19c_register_replacements', N'19d_register_close_ops');   -- four rows
    SELECT OBJECT_ID(N'qa.RegisterRetiredIds', N'U');                    -- not NULL
    SELECT COL_LENGTH(N'qa.RegisterRetiredIds', N'ReplacedBy');          -- not NULL (16)
    SELECT COL_LENGTH(N'qa.RegisterRetiredIds', N'ReplacedRole');        -- not NULL
    SELECT OBJECT_ID(N'qa.RegisterCloseOps', N'U');                      -- not NULL
    ```
    then run step 8 (15 in all three databases): the API login needs `UPDATE (ReplacedBy, ReplacedRole)` on the table and `SELECT, INSERT` on `qa.RegisterCloseOps`, and readiness reports it missing until 15 has run. Rerunning 15 alone cannot create the missing table or column.
8. `15_api_permissions.sql` in **each of the three databases**, **also where it ran before**: it grants only on tables that exist when it runs, so a run before 19 left the register tables without rights (fresh-install step 6).
9. Deploy the new API, start it, check `GET /api/health/ready` returns 200 with every component `ok`, then sign in. The `register` component reads `off` while `Register:Enabled` is not set; with the register on it reads `ok` only when the API login holds every grant the register needs, and the probe answers 503 otherwise (B7, Astra M3).
10. **After the new API is running, run 12 once more in each entry database.** It fills only rows that are still empty, i.e. any saved by the old API during the switch. Reports count only rows with a production day; `/api/health/ready` warns while such rows exist.
11. `04_seed_phenomena.sql`: re-run **only** if the workbook was intentionally changed. It inserts missing (stage, name) pairs and never renames or deletes. A new name gets its workbook code if that code is free, otherwise the next free code of its stage (for example after an administrator renamed a seeded phenomenon, the original name comes back as a new phenomenon: deactivate it if it is not wanted).

`tools/test-upgrade-path.sh` repeats this upgrade on a scratch database: old schema, old users including a collision, an entries table without `Quantity`.

## 3. Loading the approved machine list

1. Get the approved list: shop code (GDC/CNC/PRE/FINAL), machine code (max 30; letters, digits, space `. _ / -`), machine name (max 100), active 1/0.
2. Copy `db/10_load_production_machines.sql`, replace the two `EXAMPLE` rows with the list, keep `@DryRun = 1` and run it. It validates the **whole** list first and changes nothing if any row has an unknown shop, a bad or duplicate code, a `DEV-` code, or a leftover EXAMPLE row. The problems are listed by row.
3. Read the dry-run output (what would be inserted or updated), then set `@DryRun = 0` and run again. Set `@DeactivatePlaceholders = 1` if the `DEV-*` machines from script 05 exist and should be switched off.
4. Re-running the same list changes nothing. Changing a name or the active flag updates the machine. Every change is written to `qa.AuditLog`.

Administrators can also add or edit machines in the app (Admin → Machines) instead of using the script.

## 4. Recovery from a failed deployment

| Situation | Action |
|---|---|
| A script stopped with an error | Scripts use `SET XACT_ABORT ON`, and the batches that must be all-or-nothing (03, 04, 06, 08's identifier backfill, 10, 15's grants) run in a transaction. 12's backfill commits as it goes (per id range); 07 only adds a column with a default. Schema changes are separate batches. In every case: read the message, fix the cause and run the **same** script again; it continues where it stopped. Do not continue with the next script. |
| 08 error 50080 | Section 2, step 5. |
| 08 error 50081 | Users with an employee code shorter than 2 or longer than 30 characters (listed). Correct them in `qa.Users`, then re-run 08. |
| 08 warning "may not be able to sign in" | Legacy usernames or codes with characters other than letters, digits, `. _ -` (listed). Rename them in the app. |
| 09 / 12 errors 50010-50012 | The entries table is missing in that database: run the matching 02a/02b/02c first. |
| 12 error 50013 / 50014 | The backfill shift times differ from `qa.ShiftDefinitions` (or 11 was not run in the master). Fix the times (or run 11), then re-run 12. In GDC_AndonDB and MachineShopDB the script cannot compare: set `@OffsetMinutes` and `@A/@B/@C` to the plant's real values before running it there. |
| 10 / 12 / 15 error 50015 | The server is older than SQL Server 2017. |
| 13 error 50016 | Production counts whose shop is not their machine's shop (listed). Correct `ShopId`, then re-run 13. |
| 15 errors 50150-50153 | 50150: the login does not exist. 50151: the login is already mapped to another user in this database. 50152: a user with the API's name belongs to another login. 50153: wrong database (no application tables). 15 also warns about tables that do not exist yet (run the missing script, then 15 again) and about role memberships. |
| 10 error 50100 | The machine list has problems (listed by row); nothing was changed. |
| 08 error 50090 ("At least one active administrator must remain") | A statement tried to remove the last active administrator. Reactivate or create an administrator first. |
| Seed check 50001 | Some seeded phenomena (by name), or their inspection stages, are missing (03 not run, or rows were renamed/deleted by hand). Compare with `db/seed/phenomena_seed.json`. |
| New API misbehaves after the upgrade | Stop it and redeploy the old API on the upgraded schema (next row). Rewind data only with section 4a: **never restore GDC_AndonDB or MachineShopDB as whole databases** (other systems write to them). |
| Must run the **old** API on the upgraded database (no restore) | **Astra second recheck:** Decide by the **target build's data model**: if its `src/Quality.Data/Contexts.cs` declares `HasTrigger("TR_Users_KeepActiveAdministrator")`, keep the trigger. If it does not (the application as originally supplied, and repository build `58247be`), drop it first. The target's user saves fail while the trigger exists. Include a user save in the rollback rehearsal. The 08/09 changes are additive (columns, a table, a trigger, indexes). One part breaks the originally supplied API: EF Core writes with an `OUTPUT` clause, which SQL Server refuses on a table with a trigger, so **every** user save fails while `qa.TR_Users_KeepActiveAdministrator` exists (this was seen in testing before the new API declared the trigger). Run `DROP TRIGGER qa.TR_Users_KeepActiveAdministrator;` first. Users created by the old API get no `qa.LoginIdentifiers` rows. Before returning to the new API, re-run 08: it recreates the trigger and backfills the identifiers. |

## 4a. Rewinding this application's data (shared databases)

GDC_AndonDB and MachineShopDB are written by other systems too. A whole-database restore would erase everything they wrote after the backup (Astra review). Do this instead:

* **QualityMasterDB** (this application only, including the PRE/FINAL entries): restoring the whole database is allowed when no other system writes to it. Confirm that with the DBA first.
* **GDC_AndonDB / MachineShopDB:** restore the pre-deployment backup **under another name** (e.g. `GDC_AndonDB_rewind`). Then, with the API stopped and together with the database owners, put back only `qa.QualityRejectionEntries` in one transaction:
  1. delete the rows saved after the backup;
  2. re-copy the changed reversal columns from the side copy.

  Nothing else in these databases is touched.
* Afterwards start the API, check that `/api/health/ready` returns 200, and compare entry counts per shop and production day with the side copy.
* **Rehearse before the pilot** on copies of all three databases. Write one record through each of the other applications after the backup, perform the rewind, and show that those records survive and that the rejection entries match the backup.

## 4c. Locks between administrator actions (Astra third recheck)

* **Uploads and machine deletions take turns.** Production-count uploads and machine deletions hold the application lock `qa.MachinesAndProductionCounts` until they commit; a second one waits up to 10 s, then answers "try again". Entry saves and reports do not take this lock.
* **Ordinary SQL waits remain.** A machine deletion can briefly block a save on the same machine. With `READ_COMMITTED_SNAPSHOT` off, a report can wait for an upload to commit. It can also be chosen as a deadlock victim while entries are being written; the API retries a read up to five times with a growing pause, and if it is chosen every time the caller sees "Someone else was changing the same data at the same moment. Please try again." (409). Keep `READ_COMMITTED_SNAPSHOT` **on** in production: readers then never deadlock with writers (seen once in the round r2 test runs with it off, under parallel tests and a busy host).
* **The optional `db/14` feed writes counts outside the application lock.** Run it with the deadlock retry its template describes.
* **Before plant use,** repeat the upload/delete concurrency check (integration test `Count_uploads_and_machine_deletions_at_the_same_time_both_succeed`) on a copy of the databases, with the `db/15` login and the plant's actual isolation setting.
* **Machine history:** for reports on dates before `db/10` recorded previous states, ask RJWL for the dated machine roster and correct `qa.AuditLog` (or accept the "machine list partly uncertain" flag).

## 4b. Changing shift times later

Edit `qa.ShiftDefinitions` (code, name, start time in plant local time, sort order; the first shift's start is the production-day start). The API picks the change up within 5 minutes. Entries already saved keep the production day and shift they were saved with; historical reports do not move. Set `Plant:TimeZoneId` (default `Asia/Kolkata`) if the plant is elsewhere.

## 5. Backup, restore and retention

* **Before every deployment:** a full backup of QualityMasterDB, GDC_AndonDB and MachineShopDB, e.g. `BACKUP DATABASE QualityMasterDB TO DISK = N'…\QualityMasterDB_YYYYMMDD.bak' WITH COPY_ONLY, CHECKSUM;`. GDC_AndonDB and MachineShopDB belong to other systems: coordinate with their owners and use COPY_ONLY so their backup chains are unaffected.
* **Restore:** `RESTORE DATABASE … FROM DISK = … WITH REPLACE`, with the API stopped, **for QualityMasterDB only**. The shared GDC_AndonDB and MachineShopDB are never restored whole by this project (other systems write to them); use the table-level rewind in section 4a. Keep the master and the entries at the **same point in time**; otherwise entries can reference masters that the restored master no longer has. (The entries keep their own name snapshots, so history still displays.)
* **Routine schedule and retention:** not defined in the supplied documents. This is a business decision ([BUSINESS_DECISIONS.md](BUSINESS_DECISIONS.md)). Suggested minimum: daily full backups and log backups (FULL recovery model) of QualityMasterDB, and the entry databases on their owners' existing schedule.
* Test a restore at least once before go-live.
