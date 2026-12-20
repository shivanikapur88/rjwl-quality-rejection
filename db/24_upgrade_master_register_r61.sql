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
GO
IF OBJECT_ID(N'qa.RegisterVersions', N'U') IS NULL OR OBJECT_ID(N'qa.RegisterDecisionGroups', N'U') IS NULL
    THROW 50240, N'Run 19, 20, 22 and 23_upgrade_master_register_r60.sql first. Nothing was changed.', 1;

BEGIN TRANSACTION;
-- 1. The recorded route
IF COL_LENGTH(N'qa.RegisterVersions', N'Route') IS NULL
    EXEC (N'ALTER TABLE qa.RegisterVersions ADD Route nvarchar(20) NULL;');
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterVersions_Route' AND parent_object_id = OBJECT_ID(N'qa.RegisterVersions'))
    EXEC (N'ALTER TABLE qa.RegisterVersions WITH CHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK (Route IS NULL OR Route = N''HodResolution'');');

-- 2. Group numbers of decisions recorded before db/23
IF OBJECT_ID(N'qa.RegisterReservedGroupIds', N'U') IS NULL
    EXEC (N'CREATE TABLE qa.RegisterReservedGroupIds (
        GroupId    uniqueidentifier NOT NULL CONSTRAINT PK_RegisterReservedGroupIds PRIMARY KEY,
        ReservedAt datetime2(3)     NOT NULL CONSTRAINT DF_RegisterReservedGroupIds_At DEFAULT SYSUTCDATETIME()
    );');
EXEC (N'CREATE OR ALTER TRIGGER qa.TR_RegisterReservedGroupIds_AppendOnly ON qa.RegisterReservedGroupIds AFTER UPDATE, DELETE AS
BEGIN SET NOCOUNT ON; IF EXISTS (SELECT 1 FROM deleted) THROW 51908, N''Reserved group numbers are append-only.'', 1; END;');
EXEC (N'INSERT INTO qa.RegisterReservedGroupIds (GroupId)
    SELECT DISTINCT g.Id
    FROM qa.RegisterDecisions d
    CROSS APPLY (SELECT TRY_CONVERT(uniqueidentifier, STUFF(STUFF(STUFF(STUFF(SUBSTRING(d.Note, 7, 32), 9, 0, N''-''), 14, 0, N''-''), 19, 0, N''-''), 24, 0, N''-'')) AS Id) g
    WHERE d.Decision IN (N''Verify'', N''Approve'') AND d.Note LIKE N''Group [0-9a-f]%(%'' AND SUBSTRING(d.Note, 39, 2) = N'' (''
      AND g.Id IS NOT NULL
      AND NOT EXISTS (SELECT 1 FROM qa.RegisterDecisionGroups x WHERE x.GroupId = g.Id)
      AND NOT EXISTS (SELECT 1 FROM qa.RegisterReservedGroupIds r WHERE r.GroupId = g.Id);');

IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'24_upgrade_master_register_r61')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'24_upgrade_master_register_r61');
COMMIT TRANSACTION;

IF COL_LENGTH(N'qa.RegisterVersions', N'Route') IS NOT NULL AND OBJECT_ID(N'qa.RegisterReservedGroupIds', N'U') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterVersions_Route' AND is_disabled = 0 AND is_not_trusted = 0)
    PRINT N'24_upgrade_master_register_r61.sql completed. Run 15_api_permissions.sql again.';
ELSE
    PRINT N'24_upgrade_master_register_r61.sql did NOT complete: read the error above.';
GO
