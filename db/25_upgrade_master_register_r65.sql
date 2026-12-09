/* ============================================================================
   25_upgrade_master_register_r65.sql  (R65: a rework result keeps the booking it was recorded against)
   Run on the MASTER database after 24_upgrade_master_register_r61.sql, then run 15_api_permissions.sql again.
   Idempotent: safe to run more than once. Changes no stored entry, version or decision.

   qa.RegisterDecisions.EffectiveSubmissionId and EffectiveVersion (Astra R64 H4). A rework PASS/FAIL is recorded against the
   booking the Section Incharge was shown: the approved amendment then in force (its number and version), or the rework booking
   itself (its own number and version). Both are kept with the result, so a request sent again is answered as a replay only when it
   names that same booking, and a tablet that showed an older booking is told which one the result belongs to. NULL on every other
   decision and on results recorded before this script (the API reads those against the booking as it stands, as before).
   CK_RegisterDecisions_Effective: both NULL, or both set, the version 1 or more, and only on a rework result.

   As db/24 (R61/R62): the prerequisite check, the change, the check of the result and the SchemaVersions row are ONE batch under
   XACT_ABORT; the result is checked BEFORE it is kept and the SchemaVersions row is written only after that check.
   - Preflight (50250, 50251), before any change: 50250 = run 19-24 first; 50251 = a column of that name already exists with
     another type or nullability, or a stored decision would break the rule (list them with
       SELECT Id, SubmissionId, VersionNo, Decision, EffectiveSubmissionId, EffectiveVersion FROM qa.RegisterDecisions
       WHERE NOT ((EffectiveSubmissionId IS NULL AND EffectiveVersion IS NULL)
               OR (EffectiveSubmissionId IS NOT NULL AND EffectiveVersion IS NOT NULL AND EffectiveVersion >= 1 AND Decision IN (N'ReworkPass', N'ReworkFail')));
     and settle them with the database owner); nothing is changed.
   - Repair, inside the transaction: the columns are added when missing; CK_RegisterDecisions_Effective of another rule is dropped and
     added again; a disabled or untrusted one is switched on WITH CHECK.
   - Check of the result (50252), still inside the transaction: EffectiveSubmissionId uniqueidentifier NULL, EffectiveVersion int
     NULL, and CK_RegisterDecisions_Effective switched on, trusted and exactly the rule above (the text SQL Server keeps for it,
     compared exactly). Anything else rolls the whole transaction back: nothing is changed and no SchemaVersions row is written.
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
EXEC sys.sp_set_session_context N'db25_completed', 0;   -- set to 1 only by the end of the change batch below
GO
IF OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NULL OR OBJECT_ID(N'qa.RegisterReservedGroupIds', N'U') IS NULL
    THROW 50250, N'Run 19, 20, 22, 23 and 24_upgrade_master_register_r61.sql first. Nothing was changed.', 1;
DECLARE @Bad int = 0, @Right int;
DECLARE @Rule nvarchar(4000) = N'([EffectiveSubmissionId] IS NULL AND [EffectiveVersion] IS NULL OR [EffectiveSubmissionId] IS NOT NULL AND [EffectiveVersion] IS NOT NULL AND [EffectiveVersion]>=(1) AND ([Decision]=N''ReworkFail'' OR [Decision]=N''ReworkPass''))';
-- 50251: a column of that name with another shape (the change below would not make it right)
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'EffectiveSubmissionId'
           AND NOT (TYPE_NAME(system_type_id) = N'uniqueidentifier' AND is_nullable = 1))
   OR EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'EffectiveVersion'
           AND NOT (TYPE_NAME(system_type_id) = N'int' AND is_nullable = 1))
    THROW 50251, N'qa.RegisterDecisions already has EffectiveSubmissionId or EffectiveVersion of another type or nullability. Nothing was changed. Settle it with the database owner and run this script again.', 1;
-- 50251: a stored decision the rule would refuse (dynamic SQL: the columns may be new)
IF COL_LENGTH(N'qa.RegisterDecisions', N'EffectiveSubmissionId') IS NOT NULL AND COL_LENGTH(N'qa.RegisterDecisions', N'EffectiveVersion') IS NOT NULL
    EXEC sys.sp_executesql N'SELECT @n = COUNT(*) FROM qa.RegisterDecisions WHERE NOT ((EffectiveSubmissionId IS NULL AND EffectiveVersion IS NULL)
        OR (EffectiveSubmissionId IS NOT NULL AND EffectiveVersion IS NOT NULL AND EffectiveVersion >= 1 AND Decision IN (N''ReworkPass'', N''ReworkFail'')));', N'@n int OUTPUT', @n = @Bad OUTPUT;
IF @Bad > 0
    THROW 50251, N'A stored decision carries a rework binding the rule refuses. Nothing was changed. List them with the query in the header of this script, settle them with the database owner, and run it again.', 1;

BEGIN TRANSACTION;
IF COL_LENGTH(N'qa.RegisterDecisions', N'EffectiveSubmissionId') IS NULL
    EXEC (N'ALTER TABLE qa.RegisterDecisions ADD EffectiveSubmissionId uniqueidentifier NULL;');
IF COL_LENGTH(N'qa.RegisterDecisions', N'EffectiveVersion') IS NULL
    EXEC (N'ALTER TABLE qa.RegisterDecisions ADD EffectiveVersion int NULL;');
SELECT @Right = COUNT(*) FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'CK_RegisterDecisions_Effective'
    AND definition COLLATE Latin1_General_BIN2 = @Rule;
IF @Right = 0 AND EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'CK_RegisterDecisions_Effective')
    EXEC (N'ALTER TABLE qa.RegisterDecisions DROP CONSTRAINT CK_RegisterDecisions_Effective;');   -- another rule under this name: added again below
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'CK_RegisterDecisions_Effective')
    EXEC (N'ALTER TABLE qa.RegisterDecisions WITH CHECK ADD CONSTRAINT CK_RegisterDecisions_Effective CHECK (
        (EffectiveSubmissionId IS NULL AND EffectiveVersion IS NULL)
        OR (EffectiveSubmissionId IS NOT NULL AND EffectiveVersion IS NOT NULL AND EffectiveVersion >= 1 AND Decision IN (N''ReworkPass'', N''ReworkFail'')));');
ELSE IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'CK_RegisterDecisions_Effective' AND (is_disabled = 1 OR is_not_trusted = 1))
    EXEC (N'ALTER TABLE qa.RegisterDecisions WITH CHECK CHECK CONSTRAINT CK_RegisterDecisions_Effective;');

-- the result is checked before it is kept
SELECT @Right = COUNT(*) FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'CK_RegisterDecisions_Effective'
    AND is_disabled = 0 AND is_not_trusted = 0 AND definition COLLATE Latin1_General_BIN2 = @Rule;
IF @Right <> 1
   OR NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'EffectiveSubmissionId'
                  AND TYPE_NAME(system_type_id) = N'uniqueidentifier' AND is_nullable = 1)
   OR NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'EffectiveVersion'
                  AND TYPE_NAME(system_type_id) = N'int' AND is_nullable = 1)
BEGIN
    ROLLBACK TRANSACTION;
    THROW 50252, N'25_upgrade_master_register_r65.sql: the rework binding columns or their check are not as expected after the change. Nothing was changed.', 1;
END
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'25_upgrade_master_register_r65')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'25_upgrade_master_register_r65');
COMMIT TRANSACTION;
EXEC sys.sp_set_session_context N'db25_completed', 1;
PRINT N'25_upgrade_master_register_r65.sql completed. Run 15_api_permissions.sql again.';
GO
-- Read-only: under a runner that carries on after a failed batch, say plainly that the batch above did not complete.
IF ISNULL(CAST(SESSION_CONTEXT(N'db25_completed') AS int), 0) <> 1
    PRINT N'25_upgrade_master_register_r65.sql did NOT complete: read the error above.';
GO
