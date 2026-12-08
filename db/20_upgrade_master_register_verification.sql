/* ============================================================================
   20_upgrade_master_register_verification.sql  (R55, plant replies of 7 Dec 2026; R56 review fixes)
   Run on the MASTER database after 19_upgrade_master_shopfloor_register.sql, then run 15_api_permissions.sql again.
   Idempotent: safe to run more than once. 19 may be run again after this script (it no longer restores the old index).

   The plant's three responsibilities for every register entry:
     Maker    (Process Engineer)  punches the entry.
     Verifier (Section Incharge)  checks the wheel and the booking: "Correct Entry" (Verify) or "Wrong Entry" (Return,
                                  with a reason code).
     Approver (HOD)               approves the exact version that was verified.
   With Register:ApprovalLevels = 2 an entry goes Submitted -> Verified -> Approved. With 1 (the earlier workflow) a
   Quality Manager approves a Submitted entry directly. Entries approved earlier keep their decisions and stay readable.

   0. Preflight (R56, Astra R55 M3): the script stops BEFORE changing anything when existing rows would break a new rule.
   1. qa.RegisterSubmissions.Status also allows 'Verified'.
   2. qa.RegisterDecisions.Decision also allows 'Verify'; ReasonCode (why an entry was returned) is added.
   3. One decision of each kind per version (a version is now verified AND approved), replacing one decision per version.
   4. (R56, Astra R55 H5) The database refuses a Verify or Approve signed by the entry's maker or by anyone who submitted a
      version of it, and an Approve signed by the person who verified that same version.
      (R57, Astra R56 M5) The preflight also stops (50024, listing the entries) when decisions already stored break that rule;
      the trigger is switched on if it was disabled; the one-signer rule is also a filtered unique index, so two writers at once
      cannot both pass; an index UX_RegisterDecisions_VersionDecision with other keys is rebuilt.
   Steps 1-4 and the SchemaVersions row are applied in ONE transaction: either all of them or none.
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO
IF OBJECT_ID(N'qa.RegisterSubmissions', N'U') IS NULL OR OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NULL
    THROW 50020, N'Run 19_upgrade_master_shopfloor_register.sql first.', 1;
-- 0. Preflight (the same batch as the change, so a stop here also stops a sqlcmd run that is not given -b): nothing below is changed when existing data would make it fail half-way.
IF EXISTS (SELECT 1 FROM qa.RegisterDecisions GROUP BY SubmissionId, VersionNo, Decision HAVING COUNT(*) > 1)
    THROW 50021, N'Stopped before any change: some register versions carry more than one decision of the same kind. List them with: SELECT SubmissionId, VersionNo, Decision, COUNT(*) FROM qa.RegisterDecisions GROUP BY SubmissionId, VersionNo, Decision HAVING COUNT(*) > 1. Resolve them with the database owner, then run this script again.', 1;
IF EXISTS (SELECT 1 FROM qa.RegisterSubmissions WHERE Status NOT IN (N'Submitted', N'Verified', N'Returned', N'Approved', N'Voided'))
    THROW 50022, N'Stopped before any change: some register entries have an unknown status.', 1;
-- R59 revised: the rework results db/22 allows (ReworkPass, ReworkFail) are known kinds when this script is run again
IF EXISTS (SELECT 1 FROM qa.RegisterDecisions WHERE Decision NOT IN (N'Verify', N'Approve', N'Return', N'Void', N'ReworkPass', N'ReworkFail'))
    THROW 50023, N'Stopped before any change: some register decisions have an unknown kind.', 1;
-- R57 (Astra R56 M5): decisions already stored that break the distinct-signer rule. The trigger below checks new decisions only,
-- so an installation carrying such a decision would otherwise be certified as complete. The entries are listed for the owner.
DECLARE @signers nvarchar(max) = (
    SELECT STRING_AGG(CONVERT(nvarchar(36), x.SubmissionId), N', ') FROM (
        SELECT TOP (20) d.SubmissionId FROM qa.RegisterDecisions d JOIN qa.RegisterSubmissions s ON s.SubmissionId = d.SubmissionId
        WHERE d.Decision IN (N'Verify', N'Approve')
          AND (d.DecidedBy = s.CreatedBy
               OR EXISTS (SELECT 1 FROM qa.RegisterVersions v WHERE v.SubmissionId = d.SubmissionId AND v.SubmittedBy = d.DecidedBy)
               OR EXISTS (SELECT 1 FROM qa.RegisterDecisions o WHERE o.SubmissionId = d.SubmissionId AND o.VersionNo = d.VersionNo AND o.Id <> d.Id
                            AND o.Decision IN (N'Verify', N'Approve') AND o.Decision <> d.Decision AND o.DecidedBy = d.DecidedBy))
        GROUP BY d.SubmissionId ORDER BY d.SubmissionId) x);
IF @signers IS NOT NULL
BEGIN
    DECLARE @m nvarchar(2048) = LEFT(N'Stopped before any change: these register entries (up to 20) were verified or approved by their maker, by someone who changed them, or verified and approved by one person: '
        + @signers + N'. Review them with the owner, then run this script again.', 2048);
    THROW 50024, @m, 1;
END;
BEGIN TRANSACTION;
-- 1. Submissions may be Verified (awaiting the approver).
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterSubmissions_Status' AND definition NOT LIKE N'%Verified%')
    ALTER TABLE qa.RegisterSubmissions DROP CONSTRAINT CK_RegisterSubmissions_Status;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterSubmissions_Status')
    ALTER TABLE qa.RegisterSubmissions ADD CONSTRAINT CK_RegisterSubmissions_Status CHECK (Status IN (N'Submitted', N'Verified', N'Returned', N'Approved', N'Voided'));
-- 2. The verifier's decision.
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Decision' AND definition NOT LIKE N'%Verify%')
    ALTER TABLE qa.RegisterDecisions DROP CONSTRAINT CK_RegisterDecisions_Decision;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Decision')
    ALTER TABLE qa.RegisterDecisions ADD CONSTRAINT CK_RegisterDecisions_Decision CHECK (Decision IN (N'Verify', N'Approve', N'Return', N'Void'));
-- 3. A version may now carry a Verify and then an Approve (or a Return): one decision of each kind per version.
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDecisions_Version' AND object_id = OBJECT_ID(N'qa.RegisterDecisions'))
    DROP INDEX UX_RegisterDecisions_Version ON qa.RegisterDecisions;
-- R57 (Astra R56 M5): an index of that name with other keys, or not unique, is rebuilt (the preflight showed the data fits)
IF EXISTS (SELECT 1 FROM sys.indexes i WHERE i.name = N'UX_RegisterDecisions_VersionDecision' AND i.object_id = OBJECT_ID(N'qa.RegisterDecisions')
             AND (i.is_unique = 0 OR i.has_filter = 1 OR i.is_disabled = 1 OR ISNULL((SELECT STRING_AGG(c.name + CASE WHEN ic.is_descending_key = 1 THEN N' DESC' ELSE N'' END, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0), N'') <> N'SubmissionId,VersionNo,Decision'))
    DROP INDEX UX_RegisterDecisions_VersionDecision ON qa.RegisterDecisions;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDecisions_VersionDecision' AND object_id = OBJECT_ID(N'qa.RegisterDecisions'))
    CREATE UNIQUE INDEX UX_RegisterDecisions_VersionDecision ON qa.RegisterDecisions (SubmissionId, VersionNo, Decision);
-- 4. Distinct signers, enforced by the database itself (the service checks the same, first).
EXEC (N'CREATE OR ALTER TRIGGER qa.TR_RegisterDecisions_Signers ON qa.RegisterDecisions AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN qa.RegisterSubmissions s ON s.SubmissionId = i.SubmissionId
               WHERE i.Decision IN (N''Verify'', N''Approve'')
                 AND (i.DecidedBy = s.CreatedBy OR EXISTS (SELECT 1 FROM qa.RegisterVersions v WHERE v.SubmissionId = i.SubmissionId AND v.SubmittedBy = i.DecidedBy)))
        THROW 51905, N''A register entry cannot be verified or approved by its maker or by anyone who changed it.'', 1;
    IF EXISTS (SELECT 1 FROM inserted i JOIN qa.RegisterDecisions d
                 ON d.SubmissionId = i.SubmissionId AND d.VersionNo = i.VersionNo AND d.Id <> i.Id
               WHERE ((i.Decision = N''Approve'' AND d.Decision = N''Verify'') OR (i.Decision = N''Verify'' AND d.Decision = N''Approve''))
                 AND d.DecidedBy = i.DecidedBy)
        THROW 51906, N''The person who verified a register version cannot also approve it.'', 1;
END;');
-- R57 (Astra R56 M5): a trigger left disabled is switched on again, and one signer per version among its Verify and Approve is
-- also a unique index: two sessions writing at once cannot both pass the trigger (each not yet seeing the other's row).
ENABLE TRIGGER qa.TR_RegisterDecisions_Signers ON qa.RegisterDecisions;
-- R58 (Astra R57 M6): an index of that name that does not hold the rule (other keys or key order, another filter, not unique, or
-- disabled) is rebuilt here, in this transaction; only the exact definition is kept.
-- R59: SQL formatting (spaces, tabs, line breaks, brackets) is ignored but the quoted values are compared as written: exactly two
-- literals, N'Verify' and N'Approve', so a literal with a space inside it does not pass. A descending key is a different index.
IF EXISTS (SELECT 1 FROM sys.indexes i WHERE i.name = N'UX_RegisterDecisions_Signer' AND i.object_id = OBJECT_ID(N'qa.RegisterDecisions')
             AND (i.is_unique = 0 OR i.has_filter = 0 OR i.is_disabled = 1
                  OR NOT (ISNULL(i.filter_definition, N'') <> N'' AND (REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(i.filter_definition, N' ', N''), NCHAR(9), N''), NCHAR(10), N''), NCHAR(13), N''), N'[', N''), N']', N'') IN (N'(DecisionIN(N''Verify'',N''Approve''))', N'(DecisionIN(N''Approve'',N''Verify''))', N'(Decision=N''Verify''ORDecision=N''Approve'')', N'(Decision=N''Approve''ORDecision=N''Verify'')') AND LEN(REPLACE(i.filter_definition, N'''', N'''''')) - LEN(i.filter_definition) = 4 AND CHARINDEX(N'N''Verify''', i.filter_definition) > 0 AND CHARINDEX(N'N''Approve''', i.filter_definition) > 0))
                  OR ISNULL((SELECT STRING_AGG(c.name + CASE WHEN ic.is_descending_key = 1 THEN N' DESC' ELSE N'' END, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0), N'') <> N'SubmissionId,VersionNo,DecidedBy'))
    DROP INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDecisions_Signer' AND object_id = OBJECT_ID(N'qa.RegisterDecisions'))
    CREATE UNIQUE INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions (SubmissionId, VersionNo, DecidedBy) WHERE Decision IN (N'Verify', N'Approve');
-- 5. The reason an entry was returned. Added LAST on purpose: the API's readiness check reads this column as the sign that every
--    step above is done (it cannot see constraint definitions under the API login). Dynamic SQL: the constraint refers to a column
--    added in the same batch.
IF COL_LENGTH(N'qa.RegisterDecisions', N'ReasonCode') IS NULL
    EXEC (N'ALTER TABLE qa.RegisterDecisions ADD ReasonCode nvarchar(20) NULL;');
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_ReasonCode')
    EXEC (N'ALTER TABLE qa.RegisterDecisions ADD CONSTRAINT CK_RegisterDecisions_ReasonCode CHECK (
        ReasonCode IS NULL OR (Decision = N''Return'' AND ReasonCode IN (N''WrongDefect'', N''WrongQuantity'', N''WrongModel'', N''WrongStage'', N''WrongDateShift'', N''Other'')));');
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'20_upgrade_master_register_verification')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'20_upgrade_master_register_verification');
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'20b_register_distinct_signers')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'20b_register_distinct_signers');
COMMIT TRANSACTION;
GO
-- R59: the final message applies the same checks as the repair above and the API's readiness: both indexes by what they hold
IF EXISTS (SELECT 1 FROM sys.triggers WHERE object_id = OBJECT_ID(N'qa.TR_RegisterDecisions_Signers') AND is_disabled = 0)
   AND EXISTS (SELECT 1 FROM sys.indexes i WHERE i.name = N'UX_RegisterDecisions_Signer' AND i.object_id = OBJECT_ID(N'qa.RegisterDecisions') AND i.is_unique = 1 AND i.has_filter = 1 AND i.is_disabled = 0
               AND (REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(i.filter_definition, N' ', N''), NCHAR(9), N''), NCHAR(10), N''), NCHAR(13), N''), N'[', N''), N']', N'') IN (N'(DecisionIN(N''Verify'',N''Approve''))', N'(DecisionIN(N''Approve'',N''Verify''))', N'(Decision=N''Verify''ORDecision=N''Approve'')', N'(Decision=N''Approve''ORDecision=N''Verify'')') AND LEN(REPLACE(i.filter_definition, N'''', N'''''')) - LEN(i.filter_definition) = 4 AND CHARINDEX(N'N''Verify''', i.filter_definition) > 0 AND CHARINDEX(N'N''Approve''', i.filter_definition) > 0)
               AND ISNULL((SELECT STRING_AGG(c.name + CASE WHEN ic.is_descending_key = 1 THEN N' DESC' ELSE N'' END, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0), N'') = N'SubmissionId,VersionNo,DecidedBy')
   AND EXISTS (SELECT 1 FROM sys.indexes i WHERE i.name = N'UX_RegisterDecisions_VersionDecision' AND i.object_id = OBJECT_ID(N'qa.RegisterDecisions') AND i.is_unique = 1 AND i.has_filter = 0 AND i.is_disabled = 0
               AND ISNULL((SELECT STRING_AGG(c.name + CASE WHEN ic.is_descending_key = 1 THEN N' DESC' ELSE N'' END, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0), N'') = N'SubmissionId,VersionNo,Decision')
   AND COL_LENGTH(N'qa.RegisterDecisions', N'ReasonCode') IS NOT NULL
    PRINT N'20_upgrade_master_register_verification.sql completed. Run 15_api_permissions.sql again.';
ELSE
    PRINT N'20_upgrade_master_register_verification.sql did NOT complete: read the error above.';
GO
