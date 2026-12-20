/* ============================================================================
   23_upgrade_master_register_r60.sql  (R60: one rework result per version, recorded group decisions)
   Run on the MASTER database after 22_upgrade_master_register_r59.sql, then run 15_api_permissions.sql again.
   Idempotent: safe to run more than once. Changes no stored entry, version or decision.

   1. One rework result per version (Astra R59 H1). A version of a rework booking carries at most ONE result, PASS or FAIL, whoever
      records it: a unique index on (SubmissionId, VersionNo) over the two result kinds. Two Section Incharges pressing PASS and FAIL
      at the same moment: one result is stored, the other is refused and shown the stored one.
      Preflight: a version that already carries two results stops the script (50041) before anything is changed. List them with
        SELECT SubmissionId, VersionNo, COUNT(*) FROM qa.RegisterDecisions WHERE Decision IN (N'ReworkPass', N'ReworkFail')
        GROUP BY SubmissionId, VersionNo HAVING COUNT(*) > 1;
      and settle them with the database owner (the plant's Quality decides which result stands); nothing is deleted by this script.
   2. qa.RegisterDecisionGroups (Astra R59 H4): one row per group decision (Correct Entry or approval of several entries), written
      in the same transaction as the entries' own decisions: the group number, its signer, the decision, the note, and the exact
      members, "entry id:version" sorted by entry id. A retry of the same group is answered from this row; a changed retry, or the
      number used for other entries, is refused. Append-only.
   Steps 1-2 and the SchemaVersions row are applied in ONE transaction.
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
IF OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NULL OR COL_LENGTH(N'qa.RegisterSubmissions', N'RowVerNum') IS NULL
   OR NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Decision' AND definition LIKE N'%ReworkFail%')
    THROW 50040, N'Run 19, 20 and 22_upgrade_master_register_r59.sql first.', 1;
GO
IF EXISTS (SELECT 1 FROM qa.RegisterDecisions WHERE Decision IN (N'ReworkPass', N'ReworkFail') GROUP BY SubmissionId, VersionNo HAVING COUNT(*) > 1)
    THROW 50041, N'A rework version carries two results. Nothing was changed. List them with the query in the header of this script, settle them with the database owner, and run it again.', 1;
GO
BEGIN TRANSACTION;
-- 1. One result per version
IF EXISTS (SELECT 1 FROM sys.indexes i WHERE i.name = N'UX_RegisterDecisions_OneOutcome' AND i.object_id = OBJECT_ID(N'qa.RegisterDecisions')
             AND (i.is_unique = 0 OR i.has_filter = 0 OR i.is_disabled = 1
                  OR REPLACE(REPLACE(REPLACE(i.filter_definition, N' ', N''), N'[', N''), N']', N'') NOT IN (N'(DecisionIN(N''ReworkPass'',N''ReworkFail''))', N'(Decision=N''ReworkPass''ORDecision=N''ReworkFail'')', N'(Decision=N''ReworkFail''ORDecision=N''ReworkPass'')')
                  OR ISNULL((SELECT STRING_AGG(c.name + CASE WHEN ic.is_descending_key = 1 THEN N' DESC' ELSE N'' END, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0), N'') <> N'SubmissionId,VersionNo'))
    DROP INDEX UX_RegisterDecisions_OneOutcome ON qa.RegisterDecisions;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDecisions_OneOutcome' AND object_id = OBJECT_ID(N'qa.RegisterDecisions'))
    EXEC (N'CREATE UNIQUE INDEX UX_RegisterDecisions_OneOutcome ON qa.RegisterDecisions (SubmissionId, VersionNo) WHERE Decision IN (N''ReworkPass'', N''ReworkFail'');');
-- 2. The group record
IF OBJECT_ID(N'qa.RegisterDecisionGroups', N'U') IS NULL
    CREATE TABLE qa.RegisterDecisionGroups (
        GroupId     uniqueidentifier NOT NULL CONSTRAINT PK_RegisterDecisionGroups PRIMARY KEY,
        Decision    nvarchar(20)     NOT NULL CONSTRAINT CK_RegisterDecisionGroups_Decision CHECK (Decision IN (N'Verify', N'Approve')),
        DecidedBy   int              NOT NULL CONSTRAINT FK_RegisterDecisionGroups_Users REFERENCES qa.Users(Id),
        DecidedAt   datetime2(3)     NOT NULL,
        Note        nvarchar(300)    NULL,
        MemberCount int              NOT NULL CONSTRAINT CK_RegisterDecisionGroups_Count CHECK (MemberCount BETWEEN 1 AND 200),
        Members     nvarchar(max)    NOT NULL
    );
EXEC (N'CREATE OR ALTER TRIGGER qa.TR_RegisterDecisionGroups_AppendOnly ON qa.RegisterDecisionGroups AFTER UPDATE, DELETE AS
BEGIN SET NOCOUNT ON; IF EXISTS (SELECT 1 FROM deleted) THROW 51907, N''Register decision groups are append-only.'', 1; END;');
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'23_upgrade_master_register_r60')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'23_upgrade_master_register_r60');
COMMIT TRANSACTION;
GO
IF OBJECT_ID(N'qa.RegisterDecisionGroups', N'U') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDecisions_OneOutcome' AND object_id = OBJECT_ID(N'qa.RegisterDecisions') AND is_unique = 1 AND has_filter = 1 AND is_disabled = 0)
    PRINT N'23_upgrade_master_register_r60.sql completed. Run 15_api_permissions.sql again.';
ELSE
    PRINT N'23_upgrade_master_register_r60.sql did NOT complete: read the error above.';
GO
