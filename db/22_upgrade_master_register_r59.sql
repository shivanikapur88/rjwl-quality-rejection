/* ============================================================================
   22_upgrade_master_register_r59.sql  (R59: six booking points, rework matrix, reviewer-queue watermark)
   Run on the MASTER database after 20_upgrade_master_register_verification.sql, then run 15_api_permissions.sql again.
   Idempotent: safe to run more than once. Changes no stored entry, version, decision, receipt or shift code.

   1. qa.RegisterDefects carries the R59 catalogue:
        Stage        also PO (Post Operations, booking point 2) and the four rework groups G12, G3A, G3B4, G5
                     (rework operations and their phenomena; option numbers restart in each group);
        StableKey    a stable option id that a label change never changes (synthetic ids in this repository);
        OptionNo     the option number shown to the maker, restarting per rework group and per operation;
        ExportAlias  the heading the plant sheet uses for the option, when it differs from the label;
        CatalogueVersion  the catalogue version that introduced or last changed the option.
      Options of earlier catalogues stay as they are (IsActive 0 when retired): stored entries keep their codes.
   2. qa.RegisterSubmissions gets a rowversion (RowVer) and its number (RowVerNum). The verifier's summary takes the database's
      lowest active rowversion BEFORE it reads page one; an entry changed by a transaction that had not committed then has a
      RowVerNum at or above that mark, so "arrived on an earlier page" is decided by commit, not by a clock. Added LAST: the API's
      readiness check reads RowVerNum as the sign that every step of this script is done.
   Steps 1-2 and the SchemaVersions row are applied in ONE transaction.
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO
IF OBJECT_ID(N'qa.RegisterSubmissions', N'U') IS NULL OR OBJECT_ID(N'qa.RegisterDefects', N'U') IS NULL
    THROW 50031, N'Run 19_upgrade_master_shopfloor_register.sql and 20_upgrade_master_register_verification.sql first.', 1;
GO
BEGIN TRANSACTION;
-- 1. The catalogue columns and the wider stage list
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDefects_Stage' AND definition NOT LIKE N'%G3B4%')
    ALTER TABLE qa.RegisterDefects DROP CONSTRAINT CK_RegisterDefects_Stage;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDefects_Stage')
    ALTER TABLE qa.RegisterDefects ADD CONSTRAINT CK_RegisterDefects_Stage CHECK (Stage IN (N'GDC', N'PO', N'MC', N'PT', N'FI', N'G12', N'G3A', N'G3B4', N'G5'));
IF COL_LENGTH(N'qa.RegisterDefects', N'StableKey') IS NULL ALTER TABLE qa.RegisterDefects ADD StableKey nvarchar(60) NULL;
IF COL_LENGTH(N'qa.RegisterDefects', N'OptionNo') IS NULL ALTER TABLE qa.RegisterDefects ADD OptionNo int NULL;
IF COL_LENGTH(N'qa.RegisterDefects', N'ExportAlias') IS NULL ALTER TABLE qa.RegisterDefects ADD ExportAlias nvarchar(200) NULL;
IF COL_LENGTH(N'qa.RegisterDefects', N'CatalogueVersion') IS NULL ALTER TABLE qa.RegisterDefects ADD CatalogueVersion int NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDefects_StableKey' AND object_id = OBJECT_ID(N'qa.RegisterDefects'))
    EXEC (N'CREATE UNIQUE INDEX UX_RegisterDefects_StableKey ON qa.RegisterDefects (StableKey) WHERE StableKey IS NOT NULL;');
-- 2. The commit watermark of the reviewer's queue (LAST: readiness reads RowVerNum)
IF COL_LENGTH(N'qa.RegisterSubmissions', N'RowVer') IS NULL ALTER TABLE qa.RegisterSubmissions ADD RowVer rowversion;
IF COL_LENGTH(N'qa.RegisterSubmissions', N'RowVerNum') IS NULL
    EXEC (N'ALTER TABLE qa.RegisterSubmissions ADD RowVerNum AS CONVERT(bigint, RowVer);');
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'22_upgrade_master_register_r59')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'22_upgrade_master_register_r59');
COMMIT TRANSACTION;
GO
IF COL_LENGTH(N'qa.RegisterSubmissions', N'RowVerNum') IS NOT NULL AND COL_LENGTH(N'qa.RegisterDefects', N'StableKey') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDefects_Stage' AND definition LIKE N'%G3B4%')
    PRINT N'22_upgrade_master_register_r59.sql completed. Run 15_api_permissions.sql again.';
ELSE
    PRINT N'22_upgrade_master_register_r59.sql did NOT complete: read the error above.';
GO
