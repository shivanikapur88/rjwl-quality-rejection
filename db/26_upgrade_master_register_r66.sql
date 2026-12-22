/* ============================================================================
   26_upgrade_master_register_r66.sql  (R66: a stored rework binding names this booking or one of its own approved amendments)
   Run on the MASTER database after 25_upgrade_master_register_r65.sql, then run 15_api_permissions.sql again.
   Idempotent: safe to run more than once. Changes no stored entry, version or decision.
   After db/27 has run, run db/27 again after any rerun of this script: this script puts back its own trigger text (50 links).

   qa.TR_RegisterDecisions_EffectiveBinding (Astra R65 M6). db/25's check (CK_RegisterDecisions_Effective) only says that a rework
   result names a booking and a version; it cannot say WHICH booking. This trigger refuses (50263) a new rework result whose binding
   is not one of:
     - the rework booking itself, at the result's own version (EffectiveSubmissionId = SubmissionId, EffectiveVersion = VersionNo);
     - an approved amendment of THIS booking (its own amendment history: the amendment's chain of AmendsSubmissionId leads up to this
       booking), not a reversal, at its approved version (ApprovedVersion, or CurrentVersion when that is empty), with that version
       stored in qa.RegisterVersions.
   The API writes only such bindings and also checks every stored one when it reads it: a binding outside this booking's history
   (for example a row written by hand before this script) is shown as "Binding unknown" and left to the HOD's reconciliation against
   the review list, never presented as a result for any booking. Rows already stored are NOT changed or refused by this script; it
   prints how many of them the rule would refuse (list them with
       SELECT d.Id, d.SubmissionId, d.VersionNo, d.Decision, d.EffectiveSubmissionId, d.EffectiveVersion
       FROM qa.RegisterDecisions d
       WHERE d.EffectiveSubmissionId IS NOT NULL AND d.EffectiveSubmissionId <> d.SubmissionId
         AND NOT EXISTS (SELECT 1 FROM qa.RegisterSubmissions a WHERE a.SubmissionId = d.EffectiveSubmissionId AND a.AmendsSubmissionId IS NOT NULL
                         AND a.IsReversal = 0 AND a.Status = N'Approved' AND d.EffectiveVersion = ISNULL(a.ApprovedVersion, a.CurrentVersion))
       UNION ALL
       SELECT d.Id, d.SubmissionId, d.VersionNo, d.Decision, d.EffectiveSubmissionId, d.EffectiveVersion
       FROM qa.RegisterDecisions d WHERE d.EffectiveSubmissionId = d.SubmissionId AND d.EffectiveVersion <> d.VersionNo;
   (a row this lists may still be outside the booking's own history; the API's check is the complete one).

   As db/24 and db/25: the prerequisite check, the change, the check of the result and the SchemaVersions row are ONE batch under
   XACT_ABORT; the result is checked BEFORE it is kept and the SchemaVersions row is written only after that check.
   - Preflight (50260), before any change: run 19-25 first (db/25's binding columns and check).
   - Repair, inside the transaction: a trigger of this name with another definition is dropped and created again; a disabled one is
     switched on.
   - Check of the result (50262), still inside the transaction: the trigger exists on qa.RegisterDecisions, is switched on, fires
     AFTER INSERT and UPDATE (not INSTEAD OF), and its definition is exactly the text below. Anything else rolls the whole transaction
     back: nothing is changed and no SchemaVersions row is written.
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
EXEC sys.sp_set_session_context N'db26_completed', 0;   -- set to 1 only by the end of the change batch below
GO
IF OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NULL
   OR COL_LENGTH(N'qa.RegisterDecisions', N'EffectiveSubmissionId') IS NULL OR COL_LENGTH(N'qa.RegisterDecisions', N'EffectiveVersion') IS NULL
   OR NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'CK_RegisterDecisions_Effective')
    THROW 50260, N'Run 19, 20, 22, 23, 24 and 25_upgrade_master_register_r65.sql first. Nothing was changed.', 1;
DECLARE @Def nvarchar(max) = N'CREATE TRIGGER qa.TR_RegisterDecisions_EffectiveBinding ON qa.RegisterDecisions AFTER INSERT, UPDATE AS
BEGIN
    -- R66 (Astra R65 M6), db/26: a rework result is bound to this booking itself at the result''s version, or to an approved
    -- amendment (not a reversal) in this booking''s own amendment history at its approved version. Nothing else is stored.
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM inserted WHERE EffectiveSubmissionId IS NOT NULL) RETURN;
    DECLARE @Bad int;
    WITH up AS (
        SELECT i.Id, a.SubmissionId AS Cur, a.AmendsSubmissionId AS Parent, 0 AS Depth
        FROM inserted i JOIN qa.RegisterSubmissions a ON a.SubmissionId = i.EffectiveSubmissionId
        WHERE i.EffectiveSubmissionId <> i.SubmissionId
        UNION ALL
        SELECT up.Id, p.SubmissionId, p.AmendsSubmissionId, up.Depth + 1
        FROM up JOIN qa.RegisterSubmissions p ON p.SubmissionId = up.Parent
        WHERE up.Depth < 50)
    SELECT @Bad = COUNT(*) FROM inserted i
    WHERE i.EffectiveSubmissionId IS NOT NULL AND NOT (
        (i.EffectiveSubmissionId = i.SubmissionId AND i.EffectiveVersion = i.VersionNo)
        OR (i.EffectiveSubmissionId <> i.SubmissionId
            AND EXISTS (SELECT 1 FROM qa.RegisterSubmissions a
                        JOIN qa.RegisterVersions v ON v.SubmissionId = a.SubmissionId AND v.VersionNo = i.EffectiveVersion
                        WHERE a.SubmissionId = i.EffectiveSubmissionId AND a.AmendsSubmissionId IS NOT NULL AND a.IsReversal = 0
                          AND a.Status = N''Approved'' AND i.EffectiveVersion = ISNULL(a.ApprovedVersion, a.CurrentVersion))
            AND EXISTS (SELECT 1 FROM up WHERE up.Id = i.Id AND up.Depth > 0 AND up.Cur = i.SubmissionId)))
    OPTION (MAXRECURSION 60);
    IF @Bad > 0
        THROW 50263, N''A rework result can be bound only to the rework booking itself at its version, or to an approved amendment of that booking at its approved version. Nothing was recorded.'', 1;
END';
DECLARE @Right int, @Unresolved int;

BEGIN TRANSACTION;
IF OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding', N'TR') IS NOT NULL
   AND (OBJECT_DEFINITION(OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding')) COLLATE Latin1_General_BIN2 <> @Def
        OR (SELECT parent_id FROM sys.triggers WHERE object_id = OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding')) <> OBJECT_ID(N'qa.RegisterDecisions'))
    EXEC (N'DROP TRIGGER qa.TR_RegisterDecisions_EffectiveBinding;');   -- another definition under this name: created again below
IF OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding', N'TR') IS NULL
    EXEC (@Def);
ELSE IF EXISTS (SELECT 1 FROM sys.triggers WHERE object_id = OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding') AND is_disabled = 1)
    EXEC (N'ENABLE TRIGGER qa.TR_RegisterDecisions_EffectiveBinding ON qa.RegisterDecisions;');

-- the result is checked before it is kept
SELECT @Right = COUNT(*) FROM sys.triggers t
WHERE t.object_id = OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding') AND t.parent_id = OBJECT_ID(N'qa.RegisterDecisions')
  AND t.is_disabled = 0 AND t.is_instead_of_trigger = 0
  AND OBJECT_DEFINITION(t.object_id) COLLATE Latin1_General_BIN2 = @Def
  AND (SELECT COUNT(*) FROM sys.trigger_events e WHERE e.object_id = t.object_id AND e.type_desc IN (N'INSERT', N'UPDATE')) = 2
  AND (SELECT COUNT(*) FROM sys.trigger_events e WHERE e.object_id = t.object_id) = 2;
IF @Right <> 1
BEGIN
    ROLLBACK TRANSACTION;
    THROW 50262, N'26_upgrade_master_register_r66.sql: the rework binding trigger is not as expected after the change. Nothing was changed.', 1;
END
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'26_upgrade_master_register_r66')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'26_upgrade_master_register_r66');
COMMIT TRANSACTION;
EXEC sys.sp_set_session_context N'db26_completed', 1;

-- Read-only: stored bindings the rule would refuse (the API shows them as "Binding unknown" for the HOD's reconciliation).
-- Dynamic SQL: the batch is compiled before the preflight above runs, and these columns exist only after db/25
EXEC sys.sp_executesql N'SELECT @n = COUNT(*) FROM qa.RegisterDecisions d
WHERE (d.EffectiveSubmissionId IS NOT NULL AND d.EffectiveSubmissionId <> d.SubmissionId
       AND NOT EXISTS (SELECT 1 FROM qa.RegisterSubmissions a WHERE a.SubmissionId = d.EffectiveSubmissionId AND a.AmendsSubmissionId IS NOT NULL
                       AND a.IsReversal = 0 AND a.Status = N''Approved'' AND d.EffectiveVersion = ISNULL(a.ApprovedVersion, a.CurrentVersion)))
   OR (d.EffectiveSubmissionId = d.SubmissionId AND d.EffectiveVersion <> d.VersionNo);', N'@n int OUTPUT', @n = @Unresolved OUTPUT;
IF @Unresolved > 0
    PRINT CONCAT(N'26_upgrade_master_register_r66.sql: ', @Unresolved, N' stored rework result(s) name a booking outside the rule. They were not changed; the API shows them as "Binding unknown" for the HOD to reconcile (query in the script header).');
PRINT N'26_upgrade_master_register_r66.sql completed. Run 15_api_permissions.sql again.';
GO
-- Read-only: under a runner that carries on after a failed batch, say plainly that the batch above did not complete.
IF ISNULL(CAST(SESSION_CONTEXT(N'db26_completed') AS int), 0) <> 1
    PRINT N'26_upgrade_master_register_r66.sql did NOT complete: read the error above.';
GO
