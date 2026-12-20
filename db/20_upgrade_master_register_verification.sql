/* ============================================================================
   20_upgrade_master_register_verification.sql  (R55, plant replies of 7 Dec 2026)
   Run on the MASTER database after 19_upgrade_master_shopfloor_register.sql, then run 15_api_permissions.sql again.
   Idempotent: safe to run more than once.

   The plant's three responsibilities for every register entry:
     Maker    (Process Engineer)  punches the entry.
     Verifier (Section Incharge)  checks the wheel and the booking: "Correct Entry" (Verify) or "Wrong Entry" (Return,
                                  with a reason code).
     Approver (HOD)               approves the exact version that was verified.
   With Register:ApprovalLevels = 2 an entry goes Submitted -> Verified -> Approved. With 1 (the earlier workflow) a
   Quality Manager approves a Submitted entry directly. Entries approved earlier keep their decisions and stay readable.

   1. qa.RegisterSubmissions.Status also allows 'Verified'.
   2. qa.RegisterDecisions.Decision also allows 'Verify'; ReasonCode (why an entry was returned) is added.
   3. One decision of each kind per version (a version is now verified AND approved), replacing one decision per version.
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO
IF OBJECT_ID(N'qa.RegisterSubmissions', N'U') IS NULL OR OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NULL
    THROW 50020, N'Run 19_upgrade_master_shopfloor_register.sql first.', 1;
GO
-- 1. Submissions may be Verified (awaiting the approver).
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterSubmissions_Status' AND definition NOT LIKE N'%Verified%')
    ALTER TABLE qa.RegisterSubmissions DROP CONSTRAINT CK_RegisterSubmissions_Status;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterSubmissions_Status')
    ALTER TABLE qa.RegisterSubmissions ADD CONSTRAINT CK_RegisterSubmissions_Status CHECK (Status IN (N'Submitted', N'Verified', N'Returned', N'Approved', N'Voided'));
GO
-- 2. The verifier's decision.
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Decision' AND definition NOT LIKE N'%Verify%')
    ALTER TABLE qa.RegisterDecisions DROP CONSTRAINT CK_RegisterDecisions_Decision;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Decision')
    ALTER TABLE qa.RegisterDecisions ADD CONSTRAINT CK_RegisterDecisions_Decision CHECK (Decision IN (N'Verify', N'Approve', N'Return', N'Void'));
GO
-- 3. A version may now carry a Verify and then an Approve (or a Return): one decision of each kind per version.
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDecisions_Version' AND object_id = OBJECT_ID(N'qa.RegisterDecisions'))
    DROP INDEX UX_RegisterDecisions_Version ON qa.RegisterDecisions;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDecisions_VersionDecision' AND object_id = OBJECT_ID(N'qa.RegisterDecisions'))
    CREATE UNIQUE INDEX UX_RegisterDecisions_VersionDecision ON qa.RegisterDecisions (SubmissionId, VersionNo, Decision);
GO
-- 4. The reason an entry was returned. Added LAST on purpose: the API's readiness check reads this column as the sign that every
--    step above is done (it cannot see constraint definitions under the API login).
IF COL_LENGTH(N'qa.RegisterDecisions', N'ReasonCode') IS NULL
    ALTER TABLE qa.RegisterDecisions ADD ReasonCode nvarchar(20) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_ReasonCode')
    ALTER TABLE qa.RegisterDecisions ADD CONSTRAINT CK_RegisterDecisions_ReasonCode CHECK (
        ReasonCode IS NULL OR (Decision = N'Return' AND ReasonCode IN (N'WrongDefect', N'WrongQuantity', N'WrongModel', N'WrongStage', N'WrongDateShift', N'Other')));
GO
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL AND COL_LENGTH(N'qa.RegisterDecisions', N'ReasonCode') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'20_upgrade_master_register_verification')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'20_upgrade_master_register_verification');
GO
PRINT N'20_upgrade_master_register_verification.sql completed. Run 15_api_permissions.sql again.';
GO
