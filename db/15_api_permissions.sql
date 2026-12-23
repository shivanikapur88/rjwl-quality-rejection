/* ============================================================================
   15_api_permissions.sql  -  run in EACH of the three databases (QualityMasterDB, GDC_AndonDB, MachineShopDB)

   Gives the API's database login exactly the rights the API uses, table by table (least privilege):
     * QualityMasterDB: read every qa table; write only the tables the API maintains; the audit log is append-only
       (SELECT, INSERT); PRE/FINAL entries can be inserted and only their two reversal columns updated (corrections).
     * GDC_AndonDB / MachineShopDB: ONLY qa.QualityRejectionEntries (SELECT, INSERT, UPDATE of the two reversal
       columns). Nothing else in these shared databases is granted.
   Earlier versions of the runbook granted whole-schema rights; those are revoked here, so re-running this script
   moves an existing installation to least privilege. Idempotent.

   Set @ApiUser to the database user / login name of the API (default qr_api). The login must already exist on the
   server (CREATE LOGIN ... is a server-level step for the DBA, see docs/DATABASE_RUNBOOK.md).
   ============================================================================ */
SET QUOTED_IDENTIFIER ON;   -- sqlcmd starts with it OFF; filtered indexes on these tables need it for any write
SET ANSI_NULLS ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @ApiUser sysname = N'qr_api';

IF CAST(SERVERPROPERTY('ProductMajorVersion') AS int) < 14
    THROW 50015, N'SQL Server 2017 or later is required.', 1;

-- The server login must exist (a database user without it cannot connect, even if this script grants it rights).
IF SUSER_ID(@ApiUser) IS NULL
    THROW 50150, N'The API login does not exist on this server. Create it first (CREATE LOGIN), then run this script.', 1;
-- This script works on the tables of this application only: refuse a database that has neither.
IF OBJECT_ID(N'qa.Users', N'U') IS NULL AND OBJECT_ID(N'qa.QualityRejectionEntries', N'U') IS NULL
    THROW 50153, N'Neither qa.Users nor qa.QualityRejectionEntries exists in this database: run the schema scripts (01/02a/02b/02c) first, or check the database name.', 1;

DECLARE @u nvarchar(300) = QUOTENAME(@ApiUser), @sql nvarchar(max);
DECLARE @loginSid varbinary(85) = SUSER_SID(@ApiUser);
DECLARE @userSid varbinary(85) = (SELECT sid FROM sys.database_principals WHERE name = @ApiUser);
DECLARE @mappedName sysname = (SELECT name FROM sys.database_principals WHERE sid = @loginSid);
IF @mappedName IS NOT NULL AND @mappedName <> @ApiUser
    THROW 50151, N'The API login is already mapped to another database user in this database. Grant to that user (set @ApiUser) or drop it first.', 1;
IF @userSid IS NULL
BEGIN
    SET @sql = N'CREATE USER ' + @u + N' FOR LOGIN ' + @u + N';';
    EXEC sys.sp_executesql @sql;
END
ELSE IF @userSid <> @loginSid
BEGIN
    -- Re-map only a truly orphaned user (its SID belongs to no login, e.g. after a restore onto another server); a user
    -- of this name that belongs to a different login is left alone and reported.
    IF SUSER_SNAME(@userSid) IS NOT NULL
        THROW 50152, N'A database user with the API name exists but belongs to a different login. Check with the DBA.', 1;
    SET @sql = N'ALTER USER ' + @u + N' WITH LOGIN = ' + @u + N';';
    EXEC sys.sp_executesql @sql;
    PRINT N'Re-mapped the orphaned database user ' + @ApiUser + N' to its login.';
END;

-- The REVOKE and the GRANTs below are one transaction: a failure part-way leaves the previous rights in place.
BEGIN TRANSACTION;

-- Remove the broad schema-level rights of earlier runbook versions.
IF SCHEMA_ID(N'qa') IS NOT NULL
BEGIN
    SET @sql = N'REVOKE SELECT, INSERT, UPDATE, DELETE ON SCHEMA::qa FROM ' + @u + N';';
    EXEC sys.sp_executesql @sql;
END;

DECLARE @grants TABLE (Obj sysname, Perm nvarchar(200));
IF OBJECT_ID(N'qa.Users', N'U') IS NOT NULL   -- the master database
    INSERT @grants VALUES
        (N'qa.Roles',               N'SELECT'),
        (N'qa.Shops',               N'SELECT'),
        (N'qa.InspectionStages',    N'SELECT'),            -- the Q8 code allocation lock is SELECT ... WITH (UPDLOCK, HOLDLOCK)
        (N'qa.ShopStages',          N'SELECT'),
        (N'qa.ShiftDefinitions',    N'SELECT'),
        (N'qa.Users',               N'SELECT, INSERT, UPDATE'),
        (N'qa.LoginIdentifiers',    N'SELECT, INSERT'),
        (N'qa.UserShops',           N'SELECT, INSERT, DELETE'),
        (N'qa.Machines',            N'SELECT, INSERT, UPDATE, DELETE'),
        (N'qa.RejectionPhenomena',  N'SELECT, INSERT, UPDATE, DELETE'),
        (N'qa.EntryCorrections',    N'SELECT, INSERT, UPDATE'),
        (N'qa.ProductionCounts',    N'SELECT, INSERT, UPDATE'),
        (N'qa.LoginKnownClients',   N'SELECT, INSERT, UPDATE, DELETE'),   -- db/16: login throttle memory (expired rows removed)
        (N'qa.AnalysisDatasets',    N'SELECT, INSERT'),                   -- db/18: analysis datasets (a new version is a new row)
        (N'qa.AnalysisDatasets',    N'UPDATE (IsCurrent)'),               -- db/18: only the current-version flag ever changes
        (N'qa.RegisterIssue',       N'SELECT, INSERT'), -- db/28, shared problem reports and HOLD
        (N'qa.RegisterIssue',       N'UPDATE (Resolved, ResolvedBy, Cavity, ModelId, FinishedAt, FinishedBy, BookingId, EffectiveId, EffectiveVersion)'),
        (N'qa.RegisterStations',    N'SELECT'),
        (N'qa.RegisterDefects',     N'SELECT'),                           -- db/19: shop-floor register (defect options per stage)
        (N'qa.RegisterModels',      N'SELECT, INSERT'),                   -- db/19: model master (administrator loads it)
        (N'qa.RegisterModels',      N'UPDATE (IsActive)'),
        (N'qa.RegisterDies',        N'SELECT, INSERT'),                   -- db/19: die master (model + cavity no.)
        (N'qa.RegisterDies',        N'UPDATE (IsActive)'),
        (N'qa.UserStations',        N'SELECT, INSERT, DELETE'),
        (N'qa.RegisterStationMachines', N'SELECT, INSERT, DELETE'),   -- db/19: machines at each station
        (N'qa.RegisterSubmissions', N'SELECT, INSERT'),
        (N'qa.RegisterSubmissions', N'UPDATE (Status, CurrentVersion, ApprovedVersion, ApprovedBy, ApprovedAt, Signature)'),
        (N'qa.RegisterVersions',    N'SELECT, INSERT, VIEW DEFINITION'),  -- append-only; R62: VIEW DEFINITION lets readiness read the route check's rule (db/24)
        (N'qa.RegisterDecisions',   N'SELECT, INSERT, VIEW DEFINITION'),  -- append-only; R58: VIEW DEFINITION lets the readiness check read
                                                                          -- the one-signer index's filter (it is NULL without it); this table only
        (N'qa.ShiftCloses',         N'SELECT, INSERT, UPDATE'),
        (N'qa.ShiftCovers',         N'SELECT, INSERT'),
        (N'qa.ShiftAttendance',     N'SELECT, INSERT'),
        (N'qa.ShiftAttendance',     N'UPDATE (EndedAt, HandoverAt, HandoverBy, HandoverNote)'),   -- B3: handover acknowledgement
        (N'qa.RegisterStationMachineHistory', N'SELECT, INSERT'),   -- B3: append-only station-map history
        (N'qa.RegisterReconciliations', N'SELECT, INSERT'),         -- B3: reconciliation runs against the plant's DPR workbook
        (N'qa.RegisterRetiredIds',  N'SELECT, INSERT'),             -- B7: entry ids withdrawn by a tablet
        (N'qa.RegisterRetiredIds',  N'UPDATE (ReplacedBy, ReplacedRole)'),   -- B9/B11: the one correction of a withdrawn id (set once)
        (N'qa.RegisterCloseOps',    N'SELECT, INSERT'),             -- B11: each "Close my shift" by its number (append-only)
        (N'qa.RegisterDecisionGroups', N'SELECT, INSERT'),          -- R60 (db/23): each group decision and its exact members (append-only)
        (N'qa.RegisterReservedGroupIds', N'SELECT, INSERT'),        -- R61 (db/24): group numbers used before db/23; R62: a number closed by a refusal or a settle (append-only)
        (N'qa.AuditLog',            N'SELECT, INSERT');    -- append-only: no UPDATE, no DELETE

IF OBJECT_ID(N'qa.QualityRejectionEntries', N'U') IS NOT NULL   -- every entry database (and PRE/FINAL in the master)
    INSERT @grants VALUES
        (N'qa.QualityRejectionEntries', N'SELECT, INSERT'),
        (N'qa.QualityRejectionEntries', N'UPDATE (ReversedAt, ReversedByCorrectionId)');   -- approved corrections only

-- Report expected tables that are missing here (their grant is skipped): usually a schema script not run yet.
DECLARE @missing nvarchar(max) = (SELECT STRING_AGG(Obj, N', ') FROM (SELECT DISTINCT Obj FROM @grants WHERE OBJECT_ID(Obj, N'U') IS NULL) m);
IF @missing IS NOT NULL PRINT N'WARNING: not granted because the table does not exist yet: ' + @missing + N'. Run the missing script, then this one again.';

DECLARE @obj sysname, @perm nvarchar(200);
DECLARE g CURSOR LOCAL FAST_FORWARD FOR SELECT Obj, Perm FROM @grants WHERE OBJECT_ID(Obj, N'U') IS NOT NULL;
OPEN g;
FETCH NEXT FROM g INTO @obj, @perm;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF @perm LIKE N'UPDATE (%'
        SET @sql = N'GRANT UPDATE ON ' + QUOTENAME(PARSENAME(@obj, 2)) + N'.' + QUOTENAME(PARSENAME(@obj, 1))
                 + N' ' + SUBSTRING(@perm, 8, 200) + N' TO ' + @u + N';';
    ELSE
        SET @sql = N'GRANT ' + @perm + N' ON ' + QUOTENAME(PARSENAME(@obj, 2)) + N'.' + QUOTENAME(PARSENAME(@obj, 1)) + N' TO ' + @u + N';';
    EXEC sys.sp_executesql @sql;
    FETCH NEXT FROM g INTO @obj, @perm;
END;
CLOSE g; DEALLOCATE g;

-- R124: readiness compares the text of db/27's listing with this release's. Reading the text is the only right given: the API never runs it.
-- db/27 creates the listing again when its text changes, which drops this right: run this script after db/27.
IF OBJECT_ID(N'qa.RegisterUnresolvedBindings', N'P') IS NOT NULL
BEGIN
    SET @sql = N'GRANT VIEW DEFINITION ON qa.RegisterUnresolvedBindings TO ' + @u + N';';
    EXEC sys.sp_executesql @sql;
END
ELSE IF OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NOT NULL
    PRINT N'WARNING: qa.RegisterUnresolvedBindings does not exist yet. Run 27_upgrade_master_register_r67.sql, then this script again.';

-- Whole-table UPDATE on entries would allow editing saved entries: make sure only the column grant remains.
IF OBJECT_ID(N'qa.QualityRejectionEntries', N'U') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.database_permissions p
               WHERE p.major_id = OBJECT_ID(N'qa.QualityRejectionEntries') AND p.minor_id = 0
                 AND p.grantee_principal_id = DATABASE_PRINCIPAL_ID(@ApiUser) AND p.permission_name IN (N'UPDATE', N'DELETE') AND p.state = N'G')
BEGIN
    SET @sql = N'REVOKE UPDATE, DELETE ON qa.QualityRejectionEntries FROM ' + @u + N';
                GRANT UPDATE ON qa.QualityRejectionEntries (ReversedAt, ReversedByCorrectionId) TO ' + @u + N';';
    EXEC sys.sp_executesql @sql;
END;

COMMIT TRANSACTION;

-- Role memberships grant rights this script cannot see table by table (e.g. db_datawriter can UPDATE the audit log).
IF EXISTS (SELECT 1 FROM sys.database_role_members rm WHERE rm.member_principal_id = DATABASE_PRINCIPAL_ID(@ApiUser))
BEGIN
    SELECT r.name AS [Role the API user is a member of] FROM sys.database_role_members rm
    JOIN sys.database_principals r ON r.principal_id = rm.role_principal_id WHERE rm.member_principal_id = DATABASE_PRINCIPAL_ID(@ApiUser);
    PRINT N'WARNING: the API user is a member of the database roles listed above. They grant more than this script (for example';
    PRINT N'db_datawriter allows editing the audit log and saved entries). Remove the memberships unless another system needs them.';
END;

SELECT OBJECT_SCHEMA_NAME(p.major_id) + N'.' + OBJECT_NAME(p.major_id) AS [Object],
       ISNULL(COL_NAME(p.major_id, p.minor_id), N'') AS [Column], p.permission_name AS [Permission]
FROM sys.database_permissions p
WHERE p.grantee_principal_id = DATABASE_PRINCIPAL_ID(@ApiUser) AND p.class = 1 AND p.state = N'G'
ORDER BY 1, 3, 2;
PRINT N'API permissions applied for ' + @ApiUser + N' in ' + DB_NAME() + N'.';
