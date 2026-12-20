/* ============================================================================
   24_upgrade_master_register_r61.sql  (R61: recorded HOD route on versions, reserved historical group numbers)
   Run on the MASTER database after 23_upgrade_master_register_r60.sql, then run 15_api_permissions.sql again.
   Idempotent: safe to run more than once. Changes no stored entry, version or decision.

   1. qa.RegisterVersions.Route (Astra R60 H4). The route a version takes is recorded on the version when it is created, never
      derived later from anyone's current role. N'HodResolution' = the HOD's month-end correction of a returned booking, which
      ANOTHER HOD approves or returns directly (no verification). NULL = the ordinary route. Versions written before this script keep
      NULL; the API reads them by the fact recorded at the time (a version of an ordinary booking made by someone other than its
      maker was only ever written on the HOD's month-end route).
   2. qa.RegisterReservedGroupIds (Astra R60 M8). Every group number found on decisions recorded before db/23 (in their note,
      "Group <32 hex> (n entries)") that has no group record. A new group decision with one of these numbers is refused, whatever
      entries it names. Append-only.

   R61 (Astra R60 M5): the prerequisite check, the change and the final check are ONE batch (no GO in between) under XACT_ABORT, so
   a runner that continues after a failed batch (sqlcmd without -b, SSMS) can never apply the change after a failed prerequisite.

   R62 (Astra R61 M5): the result is checked BEFORE it is kept, and the SchemaVersions row is written only after that check, in the
   same transaction. R61 checked after COMMIT and only PRINTed "did NOT complete", so a disabled or untrusted route check that was
   already there kept its SchemaVersions row. Now:
   - Preflight (50240, 50241), before any change: 50241 = a version carries a Route other than NULL or N'HodResolution' (the check
     cannot be switched on over it). List them with
       SELECT SubmissionId, VersionNo, Route, DATALENGTH(Route) AS Bytes FROM qa.RegisterVersions
       WHERE Route IS NOT NULL AND NOT (CAST(Route AS nvarchar(4000)) COLLATE Latin1_General_BIN2 = N'HodResolution' AND DATALENGTH(CAST(Route AS nvarchar(4000))) = 26);
     R64 (Astra R63 M5): exactly that value, compared byte for byte (binary, and by length: "=" ignores trailing spaces): under the
     database's case-insensitive collation "hodresolution" or "HodResolution " passed R63's preflight and check, while the API reads
     only the exact value, so such a version left the HOD's month-end queue.
     and settle them with the database owner; nothing is changed by this script.
   - Repair, inside the transaction: CK_RegisterVersions_Route of another rule is dropped and added again; a disabled or untrusted
     one is switched on WITH CHECK (every stored version is checked again); qa.RegisterReservedGroupIds without a primary key gets
     PK_RegisterReservedGroupIds; the append-only trigger is written again if missing or not exactly as below, and switched on.
   - Check of the result (50242), still inside the transaction: Route nvarchar(20) NULL; CK_RegisterVersions_Route on
     qa.RegisterVersions, switched on, trusted and exactly (R64, Astra R63 M5) "Route IS NULL OR (Route COLLATE Latin1_General_BIN2 =
     N'HodResolution' AND DATALENGTH(Route) = 26)": the text SQL Server keeps for it, "([Route] IS NULL OR ([Route]) collate
     Latin1_General_BIN2=N'HodResolution' AND datalength([Route])=(26))", compared exactly. The R61-R63 rule (no binary comparison, no
     length) is another rule: it is dropped and added again here; qa.RegisterReservedGroupIds with GroupId uniqueidentifier NOT NULL, ReservedAt
     datetime2 NOT NULL and a switched-on primary key of exactly (GroupId); qa.TR_RegisterReservedGroupIds_AppendOnly on that table,
     switched on, AFTER UPDATE and DELETE, as written below. Anything else rolls the whole transaction back and stops with 50242:
     nothing is changed and no SchemaVersions row is written. A same-named object this script cannot repair (for example a route
     check or the trigger belonging to another table) stops the batch with the database's own error, also before any change is kept.
   A rerun on an upgraded database changes nothing (it only adds group numbers of pre-db/23 decisions not yet reserved) and still
   runs every check.
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
EXEC sys.sp_set_session_context N'db24_completed', 0;   -- R62: set to 1 only by the end of the change batch below
GO
-- R61/R62 (Astra R60 M5, R61 M5): prerequisites, changes, the check of the result and the SchemaVersions row are ONE batch.
IF OBJECT_ID(N'qa.RegisterVersions', N'U') IS NULL OR OBJECT_ID(N'qa.RegisterDecisionGroups', N'U') IS NULL
    THROW 50240, N'Run 19, 20, 22 and 23_upgrade_master_register_r60.sql first. Nothing was changed.', 1;
DECLARE @Bad int = 0, @Right int, @Trigger nvarchar(max), @Squeezed nvarchar(max);
-- 50241: a stored Route the check would refuse (the same comparison as the check itself). Dynamic SQL: the column may be new.
IF COL_LENGTH(N'qa.RegisterVersions', N'Route') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterVersions') AND name = N'Route' AND TYPE_NAME(system_type_id) IN (N'nvarchar', N'varchar', N'nchar', N'char'))
    EXEC sys.sp_executesql N'SELECT @n = COUNT(*) FROM qa.RegisterVersions WHERE Route IS NOT NULL AND NOT (CAST(Route AS nvarchar(4000)) COLLATE Latin1_General_BIN2 = N''HodResolution'' AND DATALENGTH(CAST(Route AS nvarchar(4000))) = 26);', N'@n int OUTPUT', @n = @Bad OUTPUT;
IF @Bad > 0
    THROW 50241, N'A version carries a Route other than NULL or HodResolution. Nothing was changed. List them with the query in the header of this script, settle them with the database owner, and run it again.', 1;

-- The append-only trigger exactly as it is kept (compared with spaces and line breaks ignored)
SET @Trigger = N'CREATE OR ALTER TRIGGER qa.TR_RegisterReservedGroupIds_AppendOnly ON qa.RegisterReservedGroupIds AFTER UPDATE, DELETE AS
BEGIN SET NOCOUNT ON; IF EXISTS (SELECT 1 FROM deleted) THROW 51908, N''Reserved group numbers are append-only.'', 1; END;';
SET @Squeezed = REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(@Trigger, N'CREATE OR ALTER TRIGGER', N'CREATE TRIGGER'), N' ', N''), NCHAR(9), N''), NCHAR(10), N''), NCHAR(13), N'');

BEGIN TRANSACTION;
-- 1. The recorded route. The check as it is kept: CK_RegisterVersions_Route on qa.RegisterVersions, exactly
--    "Route IS NULL OR (Route COLLATE Latin1_General_BIN2 = N'HodResolution' AND DATALENGTH(Route) = 26)" (R64, Astra R63 M5: binary
--    and by length, so only the exact value passes; R61-R63's rule is replaced). R63 (Astra R62 M4): compared with the text SQL Server keeps for
--    that rule, exactly (binary), so the literal is compared as written: a check of N'Hod Resolution' (a space inside the literal)
--    is another rule, dropped and added again here. R62 removed every space, inside the literal too, and could keep such a check.
IF COL_LENGTH(N'qa.RegisterVersions', N'Route') IS NULL
    EXEC (N'ALTER TABLE qa.RegisterVersions ADD Route nvarchar(20) NULL;');
SELECT @Right = COUNT(*) FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterVersions') AND name = N'CK_RegisterVersions_Route'
    AND definition COLLATE Latin1_General_BIN2
        = N'([Route] IS NULL OR ([Route]) collate Latin1_General_BIN2=N''HodResolution'' AND datalength([Route])=(26))';
IF @Right = 0 AND EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterVersions') AND name = N'CK_RegisterVersions_Route')
    EXEC (N'ALTER TABLE qa.RegisterVersions DROP CONSTRAINT CK_RegisterVersions_Route;');   -- another rule under this name: added again below
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterVersions_Route' AND parent_object_id = OBJECT_ID(N'qa.RegisterVersions'))
    EXEC (N'ALTER TABLE qa.RegisterVersions WITH CHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK (Route IS NULL OR (Route COLLATE Latin1_General_BIN2 = N''HodResolution'' AND DATALENGTH(Route) = 26));');
ELSE IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterVersions_Route' AND parent_object_id = OBJECT_ID(N'qa.RegisterVersions') AND (is_disabled = 1 OR is_not_trusted = 1))
    EXEC (N'ALTER TABLE qa.RegisterVersions WITH CHECK CHECK CONSTRAINT CK_RegisterVersions_Route;');   -- R62: switched on and trusted

-- 2. Group numbers of decisions recorded before db/23
IF OBJECT_ID(N'qa.RegisterReservedGroupIds', N'U') IS NULL
    EXEC (N'CREATE TABLE qa.RegisterReservedGroupIds (
        GroupId    uniqueidentifier NOT NULL CONSTRAINT PK_RegisterReservedGroupIds PRIMARY KEY,
        ReservedAt datetime2(3)     NOT NULL CONSTRAINT DF_RegisterReservedGroupIds_At DEFAULT SYSUTCDATETIME()
    );');
IF NOT EXISTS (SELECT 1 FROM sys.key_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterReservedGroupIds') AND type = N'PK')
    EXEC (N'ALTER TABLE qa.RegisterReservedGroupIds ADD CONSTRAINT PK_RegisterReservedGroupIds PRIMARY KEY (GroupId);');   -- R62
IF OBJECT_ID(N'qa.TR_RegisterReservedGroupIds_AppendOnly', N'TR') IS NULL
   OR ISNULL(REPLACE(REPLACE(REPLACE(REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'qa.TR_RegisterReservedGroupIds_AppendOnly')), N' ', N''), NCHAR(9), N''), NCHAR(10), N''), NCHAR(13), N''), N'') COLLATE Latin1_General_BIN2 <> @Squeezed
    EXEC (@Trigger);
IF EXISTS (SELECT 1 FROM sys.triggers WHERE object_id = OBJECT_ID(N'qa.TR_RegisterReservedGroupIds_AppendOnly') AND parent_id = OBJECT_ID(N'qa.RegisterReservedGroupIds') AND is_disabled = 1)
    EXEC (N'ENABLE TRIGGER qa.TR_RegisterReservedGroupIds_AppendOnly ON qa.RegisterReservedGroupIds;');   -- R62: switched on, as checked below
EXEC (N'INSERT INTO qa.RegisterReservedGroupIds (GroupId)
    SELECT DISTINCT g.Id
    FROM qa.RegisterDecisions d
    CROSS APPLY (SELECT TRY_CONVERT(uniqueidentifier, STUFF(STUFF(STUFF(STUFF(SUBSTRING(d.Note, 7, 32), 9, 0, N''-''), 14, 0, N''-''), 19, 0, N''-''), 24, 0, N''-'')) AS Id) g
    WHERE d.Decision IN (N''Verify'', N''Approve'') AND d.Note LIKE N''Group [0-9a-f]%(%'' AND SUBSTRING(d.Note, 39, 2) = N'' (''
      AND g.Id IS NOT NULL
      AND NOT EXISTS (SELECT 1 FROM qa.RegisterDecisionGroups x WHERE x.GroupId = g.Id)
      AND NOT EXISTS (SELECT 1 FROM qa.RegisterReservedGroupIds r WHERE r.GroupId = g.Id);');

-- R62 (Astra R61 M5): the result is checked before it is kept (the same rule for the route check as at step 1)
SELECT @Right = COUNT(*) FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterVersions') AND name = N'CK_RegisterVersions_Route'
    AND is_disabled = 0 AND is_not_trusted = 0
    AND definition COLLATE Latin1_General_BIN2
        = N'([Route] IS NULL OR ([Route]) collate Latin1_General_BIN2=N''HodResolution'' AND datalength([Route])=(26))';
IF @Right <> 1
   OR NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterVersions') AND name = N'Route'
                  AND TYPE_NAME(system_type_id) = N'nvarchar' AND max_length = 40 AND is_nullable = 1)
   OR OBJECT_ID(N'qa.RegisterReservedGroupIds', N'U') IS NULL
   OR NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterReservedGroupIds') AND name = N'GroupId'
                  AND TYPE_NAME(system_type_id) = N'uniqueidentifier' AND is_nullable = 0)
   OR NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterReservedGroupIds') AND name = N'ReservedAt'
                  AND TYPE_NAME(system_type_id) = N'datetime2' AND is_nullable = 0)
   OR NOT EXISTS (SELECT 1 FROM sys.indexes i WHERE i.object_id = OBJECT_ID(N'qa.RegisterReservedGroupIds') AND i.is_primary_key = 1 AND i.is_disabled = 0
                  AND ISNULL((SELECT STRING_AGG(c.name, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                              WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0), N'') = N'GroupId')
   OR NOT EXISTS (SELECT 1 FROM sys.triggers t WHERE t.object_id = OBJECT_ID(N'qa.TR_RegisterReservedGroupIds_AppendOnly') AND t.parent_id = OBJECT_ID(N'qa.RegisterReservedGroupIds')
                  AND t.is_disabled = 0 AND t.is_instead_of_trigger = 0
                  AND (SELECT COUNT(*) FROM sys.trigger_events e WHERE e.object_id = t.object_id) = 2
                  AND EXISTS (SELECT 1 FROM sys.trigger_events e WHERE e.object_id = t.object_id AND e.type_desc = N'UPDATE')
                  AND EXISTS (SELECT 1 FROM sys.trigger_events e WHERE e.object_id = t.object_id AND e.type_desc = N'DELETE')
                  AND REPLACE(REPLACE(REPLACE(REPLACE(OBJECT_DEFINITION(t.object_id), N' ', N''), NCHAR(9), N''), NCHAR(10), N''), NCHAR(13), N'') COLLATE Latin1_General_BIN2 = @Squeezed)
BEGIN
    ROLLBACK TRANSACTION;
    THROW 50242, N'24_upgrade_master_register_r61.sql: the route check, the reserved group table or its append-only trigger is not as expected after the change. Nothing was changed.', 1;
END
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'24_upgrade_master_register_r61')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'24_upgrade_master_register_r61');
COMMIT TRANSACTION;
EXEC sys.sp_set_session_context N'db24_completed', 1;
PRINT N'24_upgrade_master_register_r61.sql completed. Run 15_api_permissions.sql again.';
GO
-- Read-only: under a runner that carries on after a failed batch, say plainly that the batch above did not complete.
IF ISNULL(CAST(SESSION_CONTEXT(N'db24_completed') AS int), 0) <> 1
    PRINT N'24_upgrade_master_register_r61.sql did NOT complete: read the error above.';
GO
