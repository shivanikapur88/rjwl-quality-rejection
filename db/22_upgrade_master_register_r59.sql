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
      The revised sheets' stage rules (owner, 8 Dec) retire these CRAM options where the stage no longer books them:
        Machining CRAM: Porosity, Over Die Coat, Paint Peel Off, Over DFT;
        PT CRAM:        Air Leakage, Over Die Coat, Paint Peel Off, Over DFT;
        FI CRAM:        Air Leakage, Run Out.
      The approved catalogue itself (Post Operations list, rework matrix, labels, aliases) is plant configuration: generate its
      SQL privately with tools/register/catalogue/catalogue_sql.js (see docs/register/CATALOGUE.md) and keep it outside Git.
      qa.RegisterStations accepts stage PO. A Post Operations station (PO-INSP, casting shop) is added when missing, and the
      default reject stations of db/19 (GDC-CAST, MC-LINE, PT-INSP, FI-INSP) also offer Rework: rework is booked at the booking
      point through the matrix (the REWORK bay keeps the earlier operations for old bookings).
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
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterStations_Stage' AND definition NOT LIKE N'%''PO''%')
    ALTER TABLE qa.RegisterStations DROP CONSTRAINT CK_RegisterStations_Stage;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterStations_Stage')
    ALTER TABLE qa.RegisterStations ADD CONSTRAINT CK_RegisterStations_Stage CHECK (Stage IN (N'GDC', N'PO', N'HT', N'MC', N'LEAK', N'REWORK', N'PT', N'FI'));
INSERT INTO qa.RegisterStations (StationCode, ShopId, StationName, Kinds, Stage)
SELECT N'PO-INSP', s.Id, N'Post operations inspection', N'Rejection,Rework,Transfer', N'PO'
FROM qa.Shops s WHERE s.ShopCode = N'GDC' AND NOT EXISTS (SELECT 1 FROM qa.RegisterStations r WHERE r.StationCode = N'PO-INSP');
UPDATE qa.RegisterStations SET Kinds = Kinds + N',Rework'
WHERE StationCode IN (N'GDC-CAST', N'MC-LINE', N'PT-INSP', N'FI-INSP') AND (N',' + Kinds + N',') NOT LIKE N'%,Rework,%';
UPDATE d SET IsActive = 0
FROM qa.RegisterDefects d
JOIN (VALUES (N'MC', N'POROSITY'), (N'MC', N'OVER DIE COAT'), (N'MC', N'PAINT PEEL OFF'), (N'MC', N'OVER DFT'),
             (N'PT', N'AIR LEAKAGE'), (N'PT', N'OVER DIE COAT'), (N'PT', N'PAINT PEEL OFF'), (N'PT', N'OVER DFT'),
             (N'FI', N'AIR LEAKAGE'), (N'FI', N'RUN OUT')) r(Stage, Name) ON r.Stage = d.Stage AND UPPER(LTRIM(RTRIM(d.Name))) = r.Name
WHERE d.Category = N'CRAM' AND d.IsActive = 1;
IF COL_LENGTH(N'qa.RegisterDefects', N'StableKey') IS NULL ALTER TABLE qa.RegisterDefects ADD StableKey nvarchar(60) NULL;
IF COL_LENGTH(N'qa.RegisterDefects', N'OptionNo') IS NULL ALTER TABLE qa.RegisterDefects ADD OptionNo int NULL;
IF COL_LENGTH(N'qa.RegisterDefects', N'ExportAlias') IS NULL ALTER TABLE qa.RegisterDefects ADD ExportAlias nvarchar(200) NULL;
IF COL_LENGTH(N'qa.RegisterDefects', N'CatalogueVersion') IS NULL ALTER TABLE qa.RegisterDefects ADD CatalogueVersion int NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDefects_StableKey' AND object_id = OBJECT_ID(N'qa.RegisterDefects'))
    EXEC (N'CREATE UNIQUE INDEX UX_RegisterDefects_StableKey ON qa.RegisterDefects (StableKey) WHERE StableKey IS NOT NULL;');
-- 1b. R59 revised (plant rule, 7 Dec): the Section Incharge's rework result, PASS or FAIL, is a decision of its own kind (one per
--     version; it changes no status). The decision list gains the two kinds; nothing stored is changed.
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Decision' AND definition NOT LIKE N'%ReworkFail%')
    ALTER TABLE qa.RegisterDecisions DROP CONSTRAINT CK_RegisterDecisions_Decision;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Decision')
    ALTER TABLE qa.RegisterDecisions ADD CONSTRAINT CK_RegisterDecisions_Decision CHECK (Decision IN (N'Verify', N'Approve', N'Return', N'Void', N'ReworkPass', N'ReworkFail'));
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
   AND EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Decision' AND definition LIKE N'%ReworkFail%')
    PRINT N'22_upgrade_master_register_r59.sql completed. Run 15_api_permissions.sql again.';
ELSE
    PRINT N'22_upgrade_master_register_r59.sql did NOT complete: read the error above.';
GO
