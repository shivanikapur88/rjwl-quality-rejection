/* ============================================================================
   27_upgrade_master_register_r67.sql  (R67: the rework binding rule walks the whole amendment history; the unresolved results are
   listed by the same rule as the API)
   Run on the MASTER database after 26_upgrade_master_register_r66.sql, then run 15_api_permissions.sql again.
   Idempotent: safe to run more than once. Changes no stored entry, version or decision.

   1. qa.TR_RegisterDecisions_EffectiveBinding (Astra R66 M2). db/26's trigger walked at most 50 amendment links up from the bound
      amendment, so a valid amendment 51 links below the booking was refused (50263) while the API, which walks the whole history,
      had accepted it. This script replaces it with the same rule over the WHOLE history: the walk goes up the AmendsSubmissionId
      links from the bound amendment until it reaches the booking, with no depth limit (MAXRECURSION 0); it is cycle-safe (a row
      already on the path is never visited again, so a loop of links ends). The rule is unchanged otherwise: a new rework result is
      bound to the rework booking itself at the result's version, or to an approved amendment (not a reversal) in THIS booking's own
      amendment history at its approved version, with that version stored; anything else is refused with 50263.

   2. qa.RegisterUnresolvedBindings (Astra R66 M3): a read-only procedure that lists every stored rework result whose binding the API
      reads as "Binding unknown", by the API's own rule (RegisterService.BindingOfAsync), with the reason the API gives:
        outside_history  the stored booking and version are not the booking itself at the result's version, nor a version of a
                         non-reversal amendment reached through the booking's own amendment history (at any depth);
        order_unclear    the recorded order of the approvals of the booking's amendments and reversals (each approval's decision
                         identity) disagrees with their recorded times relative to the result, an approval has no recorded order, or
                         the last approval before the result by order is not the last by time;
        before_binding   no stored binding (recorded before db/25) and an amendment or reversal was approved before the result;
        not_in_force     the stored binding is not the work in force when the result was recorded (the booking itself while an
                         amendment was in force, an amendment approved after the result or replaced before it, or a reversed booking).
      The HOD reconciles these against the review list. Run it with
          EXEC qa.RegisterUnresolvedBindings;
      This script prints how many rows it lists, from the procedure itself (one rule for the count and the listing).

   As db/24 to db/26: the prerequisite check, the changes, the check of the result and the SchemaVersions row are ONE batch under
   XACT_ABORT; the result is checked BEFORE it is kept and the SchemaVersions row is written only after that check.
   - Preflight (50270), before any change: run 19-25 first (db/25's binding columns and check). db/27 replaces db/26's trigger
     whole, so it does not depend on db/26's text; run db/26 first all the same, as the runbook orders.
   - Check of the result (50272), still inside the transaction: the trigger exists on qa.RegisterDecisions, is switched on, fires
     AFTER INSERT and UPDATE (not INSTEAD OF), and its definition is exactly the text below; the procedure's definition is exactly
     the text below. Anything else rolls the whole transaction back: nothing is changed and no SchemaVersions row is written.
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
EXEC sys.sp_set_session_context N'db27_completed', 0;   -- set to 1 only by the end of the change batch below
GO
IF OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NULL
   OR COL_LENGTH(N'qa.RegisterDecisions', N'EffectiveSubmissionId') IS NULL OR COL_LENGTH(N'qa.RegisterDecisions', N'EffectiveVersion') IS NULL
   OR NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'CK_RegisterDecisions_Effective')
    THROW 50270, N'Run 19, 20, 22, 23, 24, 25 and 26_upgrade_master_register_r66.sql first. Nothing was changed.', 1;
DECLARE @Def nvarchar(max) = N'CREATE TRIGGER qa.TR_RegisterDecisions_EffectiveBinding ON qa.RegisterDecisions AFTER INSERT, UPDATE AS
BEGIN
    -- R67 (Astra R66 M2), db/27: a rework result is bound to this booking itself at the result''s version, or to an approved
    -- amendment (not a reversal) in this booking''s own amendment history, at ANY depth, at its approved version. The walk goes up
    -- from the bound amendment until it reaches the booking; a row already on the path is never visited again (a loop ends).
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM inserted WHERE EffectiveSubmissionId IS NOT NULL) RETURN;
    DECLARE @Bad int;
    WITH up AS (
        SELECT i.Id, i.SubmissionId AS Root, a.SubmissionId AS Cur, a.AmendsSubmissionId AS Parent,
               CAST(N''|'' + CONVERT(nchar(36), a.SubmissionId) + N''|'' AS nvarchar(max)) AS Path
        FROM inserted i JOIN qa.RegisterSubmissions a ON a.SubmissionId = i.EffectiveSubmissionId
        WHERE i.EffectiveSubmissionId <> i.SubmissionId
        UNION ALL
        SELECT up.Id, up.Root, p.SubmissionId, p.AmendsSubmissionId, up.Path + CONVERT(nchar(36), p.SubmissionId) + N''|''
        FROM up JOIN qa.RegisterSubmissions p ON p.SubmissionId = up.Parent
        WHERE up.Cur <> up.Root AND CHARINDEX(N''|'' + CONVERT(nchar(36), p.SubmissionId) + N''|'', up.Path) = 0)
    SELECT @Bad = COUNT(*) FROM inserted i
    WHERE i.EffectiveSubmissionId IS NOT NULL AND NOT (
        (i.EffectiveSubmissionId = i.SubmissionId AND i.EffectiveVersion = i.VersionNo)
        OR (i.EffectiveSubmissionId <> i.SubmissionId
            AND EXISTS (SELECT 1 FROM qa.RegisterSubmissions a
                        JOIN qa.RegisterVersions v ON v.SubmissionId = a.SubmissionId AND v.VersionNo = i.EffectiveVersion
                        WHERE a.SubmissionId = i.EffectiveSubmissionId AND a.AmendsSubmissionId IS NOT NULL AND a.IsReversal = 0
                          AND a.Status = N''Approved'' AND i.EffectiveVersion = ISNULL(a.ApprovedVersion, a.CurrentVersion))
            AND EXISTS (SELECT 1 FROM up WHERE up.Id = i.Id AND up.Cur = i.SubmissionId AND up.Cur <> i.EffectiveSubmissionId)))
    OPTION (MAXRECURSION 0);
    IF @Bad > 0
        THROW 50263, N''A rework result can be bound only to the rework booking itself at its version, or to an approved amendment of that booking at its approved version. Nothing was recorded.'', 1;
END';
DECLARE @Proc nvarchar(max) = N'CREATE PROCEDURE qa.RegisterUnresolvedBindings AS
BEGIN
    -- R67 (Astra R66 M3), db/27: read-only. Every stored rework result whose binding the API reads as "Binding unknown", by the
    -- API''s rule (RegisterService.BindingOfAsync), with its reason. The HOD reconciles these against the review list.
    SET NOCOUNT ON;
    -- Keep the three reads consistent. Use snapshot where enabled for a standalone
    -- call. Under INSERT EXEC or with snapshot off, retain shared locks to the end.
    SET XACT_ABORT ON;
    DECLARE @OwnTransaction bit = CASE WHEN @@TRANCOUNT=0 THEN 1 ELSE 0 END;
    DECLARE @Locking bit = 0;
    IF @OwnTransaction=1 AND EXISTS(SELECT 1 FROM sys.databases WHERE database_id=DB_ID() AND snapshot_isolation_state=1)
        SET TRANSACTION ISOLATION LEVEL SNAPSHOT;
    ELSE
    BEGIN
        SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
        SET @Locking = 1;
    END;
    -- R123. Create the tables and their indexes before the transaction starts.
    -- CREATE INDEX is refused inside a snapshot transaction (error 3964).
    CREATE TABLE #r122History(Root uniqueidentifier NOT NULL, Sid uniqueidentifier NOT NULL, PRIMARY KEY CLUSTERED(Root,Sid));
    CREATE TABLE #r122Approved(Root uniqueidentifier NOT NULL, Aid uniqueidentifier NOT NULL, IsReversal bit NOT NULL,
        Av int NULL, ApprovedAt datetime2(3) NOT NULL, Seq bigint NULL, INDEX IX_Sequence CLUSTERED(Root,Seq));
    IF @OwnTransaction=1 BEGIN TRANSACTION;
    -- R124. Without snapshot the reads below would take their locks step by step, and a deadlock with somebody booking could cancel the
    -- listing or the booking. Take the three shared locks first, always in this order, and hold them to the end as before.
    IF @Locking=1
    BEGIN
        SET DEADLOCK_PRIORITY LOW;
        DECLARE @Held int;
        SELECT @Held = COUNT(*) FROM (SELECT TOP (1) 1 AS x FROM qa.RegisterSubmissions WITH (TABLOCK, HOLDLOCK)) q;
        SELECT @Held = COUNT(*) FROM (SELECT TOP (1) 1 AS x FROM qa.RegisterVersions WITH (TABLOCK, HOLDLOCK)) q;
        SELECT @Held = COUNT(*) FROM (SELECT TOP (1) 1 AS x FROM qa.RegisterDecisions WITH (TABLOCK, HOLDLOCK)) q;
    END;
    -- R122. Keep the full listing. Evaluate the recursive history once, rather
    -- than repeating it for every ordered lookup against the same roots.
        SELECT d.Id, d.SubmissionId AS Root, d.VersionNo, d.Decision, d.DecidedBy, d.DecidedAt, d.EffectiveSubmissionId AS Eid, d.EffectiveVersion AS Ev
        INTO #r122Results FROM qa.RegisterDecisions d JOIN qa.RegisterSubmissions r ON r.SubmissionId = d.SubmissionId
        WHERE d.Decision IN (N''ReworkPass'', N''ReworkFail'') AND r.AmendsSubmissionId IS NULL;
    -- R100. Only roots with a child can contribute to hist (which excludes the root itself).
    -- Keep every result in res for classification, including those with no amendment.
    WITH roots AS (SELECT DISTINCT r.Root FROM #r122Results r WHERE EXISTS
        (SELECT 1 FROM qa.RegisterSubmissions a WHERE a.AmendsSubmissionId = r.Root)),
    down AS (
        SELECT roots.Root, roots.Root AS Sid, CAST(N''|'' + CONVERT(nchar(36), roots.Root) + N''|'' AS nvarchar(max)) AS Path FROM roots
        UNION ALL
        SELECT down.Root, c.SubmissionId, down.Path + CONVERT(nchar(36), c.SubmissionId) + N''|''
        FROM down JOIN qa.RegisterSubmissions c ON c.AmendsSubmissionId = down.Sid
        WHERE CHARINDEX(N''|'' + CONVERT(nchar(36), c.SubmissionId) + N''|'', down.Path) = 0)
    INSERT #r122History(Root,Sid) SELECT DISTINCT Root, Sid FROM down WHERE Sid <> Root OPTION (MAXRECURSION 0);

        INSERT #r122Approved(Root,Aid,IsReversal,Av,ApprovedAt,Seq)
        SELECT hist.Root, a.SubmissionId AS Aid, a.IsReversal, ISNULL(a.ApprovedVersion, a.CurrentVersion) AS Av, a.ApprovedAt,
               (SELECT MAX(x.Id) FROM qa.RegisterDecisions x WHERE x.SubmissionId = a.SubmissionId AND x.Decision IN (N''Verify'', N''Approve'')) AS Seq
        FROM #r122History hist JOIN qa.RegisterSubmissions a ON a.SubmissionId = hist.Sid
        WHERE a.Status = N''Approved'' AND a.ApprovedAt IS NOT NULL;
    WITH judged AS (
        SELECT res.Id, res.Root, res.VersionNo, res.Decision, res.DecidedBy, res.DecidedAt, res.Eid, res.Ev,
            CASE
                WHEN (res.Eid IS NULL AND res.Ev IS NOT NULL) OR (res.Eid IS NOT NULL AND res.Ev IS NULL) THEN N''outside_history''
                WHEN res.Eid = res.Root AND res.Ev <> res.VersionNo THEN N''outside_history''
                WHEN res.Eid <> res.Root AND NOT EXISTS (
                        SELECT 1 FROM #r122History hist JOIN qa.RegisterSubmissions a ON a.SubmissionId = hist.Sid
                        JOIN qa.RegisterVersions v ON v.SubmissionId = a.SubmissionId AND v.VersionNo = res.Ev
                        WHERE hist.Root = res.Root AND hist.Sid = res.Eid AND a.IsReversal = 0) THEN N''outside_history''
                WHEN res.Id <= 0 OR EXISTS (SELECT 1 FROM #r122Approved appr WHERE appr.Root = res.Root AND (appr.Seq IS NULL OR appr.Seq <= 0
                        OR (appr.Seq < res.Id AND appr.ApprovedAt > res.DecidedAt) OR (appr.Seq > res.Id AND appr.ApprovedAt < res.DecidedAt))) THEN N''order_unclear''
                WHEN ISNULL(s.Aid, ''00000000-0000-0000-0000-000000000000'') <> ISNULL(t.Aid, ''00000000-0000-0000-0000-000000000000'') THEN N''order_unclear''
                WHEN res.Eid IS NULL AND s.Aid IS NOT NULL THEN N''before_binding''
                WHEN res.Eid IS NULL THEN NULL
                WHEN s.Aid IS NOT NULL AND s.IsReversal = 1 THEN N''not_in_force''
                WHEN s.Aid IS NULL AND res.Eid <> res.Root THEN N''not_in_force''
                WHEN s.Aid IS NOT NULL AND (res.Eid <> s.Aid OR res.Ev <> s.Av) THEN N''not_in_force''
                ELSE NULL
            END AS Reason
        FROM #r122Results res
        OUTER APPLY (SELECT TOP (1) appr.Aid, appr.IsReversal, appr.Av FROM #r122Approved appr WHERE appr.Root = res.Root AND appr.Seq < res.Id ORDER BY appr.Seq DESC) s
        OUTER APPLY (SELECT TOP (1) appr.Aid FROM #r122Approved appr WHERE appr.Root = res.Root AND appr.Seq < res.Id ORDER BY appr.ApprovedAt DESC, appr.Seq DESC) t)
    SELECT j.Id AS DecisionId, j.Root AS SubmissionId, j.VersionNo, j.Decision, j.DecidedBy, j.DecidedAt,
           j.Eid AS EffectiveSubmissionId, j.Ev AS EffectiveVersion, j.Reason
    FROM judged j WHERE j.Reason IS NOT NULL
    ORDER BY j.Id;
    IF @OwnTransaction=1 COMMIT TRANSACTION;
END';
DECLARE @Right int, @Unresolved int;
DECLARE @Rows TABLE (DecisionId bigint, SubmissionId uniqueidentifier, VersionNo int, Decision nvarchar(20), DecidedBy int, DecidedAt datetime2(3),
                     EffectiveSubmissionId uniqueidentifier NULL, EffectiveVersion int NULL, Reason nvarchar(20));

BEGIN TRANSACTION;
IF OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding', N'TR') IS NOT NULL
   AND (OBJECT_DEFINITION(OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding')) COLLATE Latin1_General_BIN2 <> @Def
        OR (SELECT parent_id FROM sys.triggers WHERE object_id = OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding')) <> OBJECT_ID(N'qa.RegisterDecisions'))
    EXEC (N'DROP TRIGGER qa.TR_RegisterDecisions_EffectiveBinding;');   -- db/26's text, or another one: created again below
IF OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding', N'TR') IS NULL
    EXEC (@Def);
ELSE IF EXISTS (SELECT 1 FROM sys.triggers WHERE object_id = OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding') AND is_disabled = 1)
    EXEC (N'ENABLE TRIGGER qa.TR_RegisterDecisions_EffectiveBinding ON qa.RegisterDecisions;');
IF OBJECT_ID(N'qa.RegisterUnresolvedBindings', N'P') IS NOT NULL
   AND OBJECT_DEFINITION(OBJECT_ID(N'qa.RegisterUnresolvedBindings')) COLLATE Latin1_General_BIN2 <> @Proc
    EXEC (N'DROP PROCEDURE qa.RegisterUnresolvedBindings;');
IF OBJECT_ID(N'qa.RegisterUnresolvedBindings', N'P') IS NULL
    EXEC (@Proc);

-- the result is checked before it is kept
SELECT @Right = COUNT(*) FROM sys.triggers t
WHERE t.object_id = OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding') AND t.parent_id = OBJECT_ID(N'qa.RegisterDecisions')
  AND t.is_disabled = 0 AND t.is_instead_of_trigger = 0
  AND OBJECT_DEFINITION(t.object_id) COLLATE Latin1_General_BIN2 = @Def
  AND (SELECT COUNT(*) FROM sys.trigger_events e WHERE e.object_id = t.object_id AND e.type_desc IN (N'INSERT', N'UPDATE')) = 2
  AND (SELECT COUNT(*) FROM sys.trigger_events e WHERE e.object_id = t.object_id) = 2;
IF @Right <> 1 OR OBJECT_DEFINITION(OBJECT_ID(N'qa.RegisterUnresolvedBindings', N'P')) COLLATE Latin1_General_BIN2 <> @Proc
   OR OBJECT_DEFINITION(OBJECT_ID(N'qa.RegisterUnresolvedBindings', N'P')) IS NULL
BEGIN
    ROLLBACK TRANSACTION;
    THROW 50272, N'27_upgrade_master_register_r67.sql: the rework binding trigger or the unresolved-results listing is not as expected after the change. Nothing was changed.', 1;
END
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'27_upgrade_master_register_r67')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'27_upgrade_master_register_r67');
COMMIT TRANSACTION;
EXEC sys.sp_set_session_context N'db27_completed', 1;

-- Read-only: the stored results the API reads as "Binding unknown", counted by the same procedure the HOD runs to list them.
INSERT INTO @Rows EXEC qa.RegisterUnresolvedBindings;
SELECT @Unresolved = COUNT(*) FROM @Rows;
IF @Unresolved > 0
    PRINT CONCAT(N'27_upgrade_master_register_r67.sql: ', @Unresolved, N' stored rework result(s) whose booking cannot be established. They were not changed; the API shows them as "Binding unknown" for the HOD to reconcile. List them with EXEC qa.RegisterUnresolvedBindings;');
PRINT N'27_upgrade_master_register_r67.sql completed. Run 15_api_permissions.sql again.';
GO
-- Read-only: under a runner that carries on after a failed batch, say plainly that the batch above did not complete.
IF ISNULL(CAST(SESSION_CONTEXT(N'db27_completed') AS int), 0) <> 1
    PRINT N'27_upgrade_master_register_r67.sql did NOT complete: read the error above.';
GO
