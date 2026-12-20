/* ============================================================================
   19_upgrade_master_shopfloor_register.sql  -  master database (QualityMasterDB). Idempotent.

   Paperless shop-floor register (pilot, synthetic data only until the plant signs off):
     * two new account roles: PlantQualityManager (4) and Management (5). Existing accounts keep their role and id:
       QualityInspector punches as an Operator, Supervisor ratifies as a Quality Manager for their own shops, under their own name.
     * stations (a shop's place on the floor and the actions it offers) and the operators assigned to them;
     * submissions with a durable id chosen on the device, their versions (append-only) and the decisions on them
       (append-only; one signed approval or void per submission, at most one return per version);
     * shift attendance: each person signs in with their own account and starts their shift (station, machines); the stint
       ends at handover. The basis for shift-wise attribution (an efficiency report waits for the plant's definition);
     * shift close (Open / "Shift ended — exceptions open" / Closed, reopened only with a reason) and shift covers (an
       alternate supervisor for a handover).
   A posted (approved) or voided submission can never change again: a later change is a linked amendment or reversal.
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO
INSERT INTO qa.Roles (Id, RoleName)
SELECT v.Id, v.RoleName FROM (VALUES (4, N'PlantQualityManager'), (5, N'Management')) v(Id, RoleName)
WHERE NOT EXISTS (SELECT 1 FROM qa.Roles r WHERE r.Id = v.Id OR r.RoleName = v.RoleName);
GO
IF OBJECT_ID(N'qa.RegisterStations', N'U') IS NULL
CREATE TABLE qa.RegisterStations (
    StationCode nvarchar(30)  NOT NULL CONSTRAINT PK_RegisterStations PRIMARY KEY,
    ShopId      int           NOT NULL CONSTRAINT FK_RegisterStations_Shops REFERENCES qa.Shops(Id),
    StationName nvarchar(100) NOT NULL,
    Kinds       nvarchar(200) NOT NULL,      -- comma-separated operator actions offered here
    Stage       nvarchar(10)  NOT NULL CONSTRAINT CK_RegisterStations_Stage CHECK (Stage IN (N'GDC', N'HT', N'MC', N'LEAK', N'REWORK', N'PT', N'FI')),
    IsActive    bit           NOT NULL CONSTRAINT DF_RegisterStations_IsActive DEFAULT (1)
);
GO
IF OBJECT_ID(N'qa.UserStations', N'U') IS NULL
CREATE TABLE qa.UserStations (
    UserId      int          NOT NULL CONSTRAINT FK_UserStations_Users REFERENCES qa.Users(Id),
    StationCode nvarchar(30) NOT NULL CONSTRAINT FK_UserStations_Stations REFERENCES qa.RegisterStations(StationCode),
    CONSTRAINT PK_UserStations PRIMARY KEY (UserId, StationCode)
);
GO
IF OBJECT_ID(N'qa.RegisterSubmissions', N'U') IS NULL
CREATE TABLE qa.RegisterSubmissions (
    SubmissionId       uniqueidentifier NOT NULL CONSTRAINT PK_RegisterSubmissions PRIMARY KEY,
    Kind               nvarchar(20)     NOT NULL CONSTRAINT CK_RegisterSubmissions_Kind CHECK (Kind IN (N'Rejection', N'Production', N'LeakTest', N'Rework', N'Transfer', N'WipCount')),
    StationCode        nvarchar(30)     NOT NULL CONSTRAINT FK_RegisterSubmissions_Stations REFERENCES qa.RegisterStations(StationCode),
    ShopId             int              NOT NULL CONSTRAINT FK_RegisterSubmissions_Shops REFERENCES qa.Shops(Id),
    ProductionDate     date             NOT NULL,
    ShiftCode          nvarchar(10)     NOT NULL,
    CreatedBy          int              NOT NULL CONSTRAINT FK_RegisterSubmissions_Users REFERENCES qa.Users(Id),
    CreatedAt          datetime2(3)     NOT NULL,
    Status             nvarchar(20)     NOT NULL CONSTRAINT CK_RegisterSubmissions_Status CHECK (Status IN (N'Submitted', N'Returned', N'Approved', N'Voided')),
    CurrentVersion     int              NOT NULL CONSTRAINT CK_RegisterSubmissions_Version CHECK (CurrentVersion >= 1),
    ApprovedVersion    int              NULL,
    ApprovedBy         int              NULL CONSTRAINT FK_RegisterSubmissions_Approver REFERENCES qa.Users(Id),
    ApprovedAt         datetime2(3)     NULL,
    Signature          char(64)         NULL,
    AmendsSubmissionId uniqueidentifier NULL CONSTRAINT FK_RegisterSubmissions_Amends REFERENCES qa.RegisterSubmissions(SubmissionId),
    IsReversal         bit              NOT NULL CONSTRAINT DF_RegisterSubmissions_IsReversal DEFAULT (0),
    Reason             nvarchar(500)    NULL,
    CONSTRAINT CK_RegisterSubmissions_Approved CHECK ((Status = N'Approved' AND ApprovedBy IS NOT NULL AND ApprovedAt IS NOT NULL AND ApprovedVersion IS NOT NULL AND Signature IS NOT NULL)
                                                    OR (Status <> N'Approved' AND ApprovedBy IS NULL AND ApprovedAt IS NULL AND ApprovedVersion IS NULL AND Signature IS NULL)),
    CONSTRAINT CK_RegisterSubmissions_NoSelfApproval CHECK (ApprovedBy IS NULL OR ApprovedBy <> CreatedBy),
    CONSTRAINT CK_RegisterSubmissions_Reversal CHECK (IsReversal = 0 OR AmendsSubmissionId IS NOT NULL)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RegisterSubmissions_ShopDayShift' AND object_id = OBJECT_ID(N'qa.RegisterSubmissions'))
    CREATE INDEX IX_RegisterSubmissions_ShopDayShift ON qa.RegisterSubmissions (ShopId, ProductionDate, ShiftCode) INCLUDE (Status, Kind);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RegisterSubmissions_CreatedBy' AND object_id = OBJECT_ID(N'qa.RegisterSubmissions'))
    CREATE INDEX IX_RegisterSubmissions_CreatedBy ON qa.RegisterSubmissions (CreatedBy, CreatedAt);
GO
IF OBJECT_ID(N'qa.RegisterVersions', N'U') IS NULL
CREATE TABLE qa.RegisterVersions (
    SubmissionId uniqueidentifier NOT NULL CONSTRAINT FK_RegisterVersions_Submissions REFERENCES qa.RegisterSubmissions(SubmissionId),
    VersionNo    int              NOT NULL,
    Payload      nvarchar(4000)   NOT NULL CONSTRAINT CK_RegisterVersions_Json CHECK (ISJSON(Payload) = 1),
    SubmittedBy  int              NOT NULL CONSTRAINT FK_RegisterVersions_Users REFERENCES qa.Users(Id),
    SubmittedAt  datetime2(3)     NOT NULL,
    Note         nvarchar(500)    NULL,
    CONSTRAINT PK_RegisterVersions PRIMARY KEY (SubmissionId, VersionNo)
);
GO
IF OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NULL
CREATE TABLE qa.RegisterDecisions (
    Id           bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_RegisterDecisions PRIMARY KEY,
    SubmissionId uniqueidentifier NOT NULL CONSTRAINT FK_RegisterDecisions_Submissions REFERENCES qa.RegisterSubmissions(SubmissionId),
    VersionNo    int              NOT NULL,
    Decision     nvarchar(10)     NOT NULL CONSTRAINT CK_RegisterDecisions_Decision CHECK (Decision IN (N'Approve', N'Return', N'Void')),
    DecidedBy    int              NOT NULL CONSTRAINT FK_RegisterDecisions_Users REFERENCES qa.Users(Id),
    DecidedAt    datetime2(3)     NOT NULL,
    Note         nvarchar(500)    NULL,
    Signature    char(64)         NULL,
    DuplicateOf  uniqueidentifier NULL CONSTRAINT FK_RegisterDecisions_Duplicate REFERENCES qa.RegisterSubmissions(SubmissionId),
    CONSTRAINT FK_RegisterDecisions_Version FOREIGN KEY (SubmissionId, VersionNo) REFERENCES qa.RegisterVersions(SubmissionId, VersionNo),
    CONSTRAINT CK_RegisterDecisions_Signed CHECK ((Decision = N'Approve' AND Signature IS NOT NULL) OR (Decision <> N'Approve' AND Signature IS NULL)),
    CONSTRAINT CK_RegisterDecisions_Void CHECK (Decision <> N'Void' OR (DuplicateOf IS NOT NULL AND Note IS NOT NULL))
);
GO
-- One final decision (approve or void) per submission; at most one decision per version.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDecisions_Final' AND object_id = OBJECT_ID(N'qa.RegisterDecisions'))
    CREATE UNIQUE INDEX UX_RegisterDecisions_Final ON qa.RegisterDecisions (SubmissionId) WHERE Decision IN (N'Approve', N'Void');
-- R56 (Astra R55 M3): 20_upgrade_master_register_verification.sql replaces this index with one decision of EACH KIND per version
-- (a version is verified, then approved). A rerun of this script after 20 must not bring the old index back.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDecisions_Version' AND object_id = OBJECT_ID(N'qa.RegisterDecisions'))
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_RegisterDecisions_VersionDecision' AND object_id = OBJECT_ID(N'qa.RegisterDecisions'))
    CREATE UNIQUE INDEX UX_RegisterDecisions_Version ON qa.RegisterDecisions (SubmissionId, VersionNo);
GO
IF OBJECT_ID(N'qa.ShiftCloses', N'U') IS NULL
CREATE TABLE qa.ShiftCloses (
    ShopId         int           NOT NULL CONSTRAINT FK_ShiftCloses_Shops REFERENCES qa.Shops(Id),
    ProductionDate date          NOT NULL,
    ShiftCode      nvarchar(10)  NOT NULL,
    Status         nvarchar(40)  NOT NULL CONSTRAINT CK_ShiftCloses_Status CHECK (Status IN (N'Open', N'Shift ended — exceptions open', N'Closed')),
    ClosedBy       int           NULL CONSTRAINT FK_ShiftCloses_ClosedBy REFERENCES qa.Users(Id),
    ClosedAt       datetime2(3)  NULL,
    ReopenedBy     int           NULL CONSTRAINT FK_ShiftCloses_ReopenedBy REFERENCES qa.Users(Id),
    ReopenedAt     datetime2(3)  NULL,
    ReopenReason   nvarchar(500) NULL,
    Version        int           NOT NULL,
    CONSTRAINT PK_ShiftCloses PRIMARY KEY (ShopId, ProductionDate, ShiftCode),
    CONSTRAINT CK_ShiftCloses_Closed CHECK (Status <> N'Closed' OR (ClosedBy IS NOT NULL AND ClosedAt IS NOT NULL)),   -- a reopened shift keeps who closed it last
    CONSTRAINT CK_ShiftCloses_Reopen CHECK (ReopenedBy IS NULL OR ReopenReason IS NOT NULL)
);
GO
IF OBJECT_ID(N'qa.ShiftCovers', N'U') IS NULL
CREATE TABLE qa.ShiftCovers (
    ShopId         int          NOT NULL CONSTRAINT FK_ShiftCovers_Shops REFERENCES qa.Shops(Id),
    ProductionDate date         NOT NULL,
    ShiftCode      nvarchar(10) NOT NULL,
    UserId         int          NOT NULL CONSTRAINT FK_ShiftCovers_Users REFERENCES qa.Users(Id),
    AssignedBy     int          NOT NULL CONSTRAINT FK_ShiftCovers_AssignedBy REFERENCES qa.Users(Id),
    AssignedAt     datetime2(3) NOT NULL,
    CONSTRAINT PK_ShiftCovers PRIMARY KEY (ShopId, ProductionDate, ShiftCode, UserId)
);
GO
-- Who worked where: one row per person per stint (a mid-shift swap starts a new row). Machines are a comma-separated list.
IF OBJECT_ID(N'qa.ShiftAttendance', N'U') IS NULL
CREATE TABLE qa.ShiftAttendance (
    Id             uniqueidentifier NOT NULL CONSTRAINT PK_ShiftAttendance PRIMARY KEY,
    UserId         int              NOT NULL CONSTRAINT FK_ShiftAttendance_Users REFERENCES qa.Users(Id),
    ShopId         int              NOT NULL CONSTRAINT FK_ShiftAttendance_Shops REFERENCES qa.Shops(Id),
    StationCode    nvarchar(30)     NULL CONSTRAINT FK_ShiftAttendance_Stations REFERENCES qa.RegisterStations(StationCode),
    ProductionDate date             NOT NULL,
    ShiftCode      nvarchar(10)     NOT NULL,
    MachineIds     nvarchar(400)    NOT NULL,
    StartedAt      datetime2(3)     NOT NULL,
    EndedAt        datetime2(3)     NULL,
    CONSTRAINT CK_ShiftAttendance_Order CHECK (EndedAt IS NULL OR EndedAt >= StartedAt)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ShiftAttendance_OneOpen' AND object_id = OBJECT_ID(N'qa.ShiftAttendance'))
    CREATE UNIQUE INDEX UX_ShiftAttendance_OneOpen ON qa.ShiftAttendance (UserId) WHERE EndedAt IS NULL;   -- one open stint per person
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ShiftAttendance_ShopDayShift' AND object_id = OBJECT_ID(N'qa.ShiftAttendance'))
    CREATE INDEX IX_ShiftAttendance_ShopDayShift ON qa.ShiftAttendance (ShopId, ProductionDate, ShiftCode);
GO
-- Versions and decisions are append-only; a posted or voided submission never changes.
CREATE OR ALTER TRIGGER qa.TR_RegisterVersions_AppendOnly ON qa.RegisterVersions AFTER UPDATE, DELETE AS
BEGIN SET NOCOUNT ON; IF EXISTS (SELECT 1 FROM deleted) THROW 51901, N'Register versions are append-only.', 1; END;
GO
CREATE OR ALTER TRIGGER qa.TR_RegisterDecisions_AppendOnly ON qa.RegisterDecisions AFTER UPDATE, DELETE AS
BEGIN SET NOCOUNT ON; IF EXISTS (SELECT 1 FROM deleted) THROW 51902, N'Register decisions are append-only.', 1; END;
GO
CREATE OR ALTER TRIGGER qa.TR_RegisterSubmissions_Final ON qa.RegisterSubmissions AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted WHERE Status IN (N'Approved', N'Voided'))
        THROW 51903, N'A posted or voided register entry cannot change; record an amendment or reversal instead.', 1;
    IF EXISTS (SELECT 1 FROM deleted d JOIN inserted i ON i.SubmissionId = d.SubmissionId
               WHERE i.CreatedBy <> d.CreatedBy OR i.CreatedAt <> d.CreatedAt OR i.Kind <> d.Kind OR i.ShopId <> d.ShopId OR i.StationCode <> d.StationCode
                  OR i.ProductionDate <> d.ProductionDate OR i.ShiftCode <> d.ShiftCode OR ISNULL(CAST(i.AmendsSubmissionId AS nvarchar(36)), N'') <> ISNULL(CAST(d.AmendsSubmissionId AS nvarchar(36)), N'')
                  OR i.IsReversal <> d.IsReversal OR i.CurrentVersion < d.CurrentVersion)
        THROW 51904, N'The identity of a register entry cannot change.', 1;
END;
GO
-- Stations for the shops that exist (codes from 03_seed_reference.sql); plants adjust the list before go-live.
INSERT INTO qa.RegisterStations (StationCode, ShopId, StationName, Kinds, Stage)
SELECT v.Code, s.Id, v.Name, v.Kinds, v.Stage
FROM (VALUES
    (N'GDC-CAST', N'GDC',   N'GDC casting cell',         N'Rejection,Production,Transfer', N'GDC'),
    (N'GDC-HT',   N'GDC',   N'Heat treatment',           N'Transfer,WipCount',             N'HT'),
    (N'MC-LINE',  N'CNC',   N'Machining line',           N'Rejection,Production,Transfer', N'MC'),
    (N'MC-WIP',   N'CNC',   N'Machining WIP store',      N'Transfer,WipCount',             N'MC'),
    (N'LEAK',     N'CNC',   N'Air-leakage test',         N'LeakTest',                      N'LEAK'),
    (N'REWORK',   N'CNC',   N'Rework bay',               N'Rework',                        N'REWORK'),
    (N'PT-INSP',  N'PRE',   N'Pre-treatment inspection', N'Rejection,Transfer',            N'PT'),
    (N'FI-INSP',  N'FINAL', N'Final inspection',         N'Rejection,Transfer',            N'FI')
) v(Code, ShopCode, Name, Kinds, Stage)
JOIN qa.Shops s ON s.ShopCode = v.ShopCode
WHERE NOT EXISTS (SELECT 1 FROM qa.RegisterStations r WHERE r.StationCode = v.Code);
GO
-- The defect options an operator punches at each stage: exactly the defect columns of the DPR stage sheets
-- (GDC Stage F:AD; Machine shop MR E:X, where SETTING is booked once under CR; Machine shop CRAM, PT and FI E:AL), and
-- the rework operations and causes of Detailed Rework Data. SourceSheet/SourceColumn say where each one came from.
-- PhenomenonId links an option to the existing app's phenomenon of the same stage and name, so the two stay comparable.
-- "Others" needs a remark. Plants retire an option with IsActive = 0; a used option is never deleted.
IF OBJECT_ID(N'qa.RegisterDefects', N'U') IS NULL
CREATE TABLE qa.RegisterDefects (
    Id             int IDENTITY(1,1) NOT NULL CONSTRAINT PK_RegisterDefects PRIMARY KEY,
    Stage          nvarchar(10)  NOT NULL CONSTRAINT CK_RegisterDefects_Stage CHECK (Stage IN (N'GDC', N'MC', N'PT', N'FI')),
    Category       nvarchar(20)  NOT NULL CONSTRAINT CK_RegisterDefects_Category CHECK (Category IN (N'Casting', N'MR', N'Setting', N'CRAM', N'ReworkOperation', N'ReworkCause')),
    Operation      nvarchar(20)  NULL,
    Name           nvarchar(200) NOT NULL CONSTRAINT CK_RegisterDefects_Name CHECK (LEN(LTRIM(RTRIM(Name))) > 0),
    SortOrder      int           NOT NULL,
    SourceSheet    nvarchar(60)  NOT NULL,
    SourceColumn   nvarchar(5)   NOT NULL,
    RequiresRemark bit           NOT NULL CONSTRAINT DF_RegisterDefects_RequiresRemark DEFAULT (0),
    PhenomenonId   int           NULL CONSTRAINT FK_RegisterDefects_Phenomena REFERENCES qa.RejectionPhenomena(Id),
    IsActive       bit           NOT NULL CONSTRAINT DF_RegisterDefects_IsActive DEFAULT (1),
    CONSTRAINT UQ_RegisterDefects UNIQUE (Stage, Category, Operation, Name),
    CONSTRAINT CK_RegisterDefects_Operation CHECK ((Category IN (N'ReworkOperation', N'ReworkCause') AND Operation IS NOT NULL)
        OR (Category NOT IN (N'ReworkOperation', N'ReworkCause') AND Operation IS NULL))
);
GO
INSERT INTO qa.RegisterDefects (Stage, Category, Operation, Name, SortOrder, SourceSheet, SourceColumn, RequiresRemark, PhenomenonId)
SELECT v.Stage, v.Category, v.Operation, v.Name, v.SortOrder, v.Sheet, v.Col, v.Remark,
       (SELECT p.Id FROM qa.RejectionPhenomena p JOIN qa.InspectionStages st ON st.Id = p.InspectionStageId
        WHERE st.StageCode = v.PhenStage AND REPLACE(p.NormalizedName, N' ', N'') = REPLACE(UPPER(v.Name), N' ', N''))
FROM (VALUES
    (N'GDC', N'Casting', NULL, N'Bore B/H', 1, N'GDC Stage', N'F', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Spoke B.H', 2, N'GDC Stage', N'G', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Rim Non Filling', 3, N'GDC Stage', N'H', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Hub Non Filling', 4, N'GDC Stage', N'I', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Pin Deep', 5, N'GDC Stage', N'J', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'CI Ring Crack', 6, N'GDC Stage', N'K', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Spk Non-Filling', 7, N'GDC Stage', N'L', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Spoke Bend', 8, N'GDC Stage', N'M', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Cold Shot', 9, N'GDC Stage', N'N', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Gate Broken', 10, N'GDC Stage', N'O', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Hub Bend', 11, N'GDC Stage', N'P', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Riser Cut', 12, N'GDC Stage', N'Q', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Gas Block', 13, N'GDC Stage', N'R', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Casting Jam', 14, N'GDC Stage', N'S', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Hub B/H', 15, N'GDC Stage', N'T', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'CI Ring Shift', 16, N'GDC Stage', N'U', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'CI Ring Flash', 17, N'GDC Stage', N'V', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Rim Bend/Casting bend', 18, N'GDC Stage', N'W', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Dent', 19, N'GDC Stage', N'X', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Shrinkage', 20, N'GDC Stage', N'Y', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Side Mould M/M', 21, N'GDC Stage', N'Z', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Riser Non Filling', 22, N'GDC Stage', N'AA', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Sand Drop', 23, N'GDC Stage', N'AB', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Engraving Not Visible', 24, N'GDC Stage', N'AC', 0, N'GDC_SHOP'),
    (N'GDC', N'Casting', NULL, N'Others', 25, N'GDC Stage', N'AD', 1, N'GDC_SHOP'),
    (N'MC', N'MR', NULL, N'BEARING BORE O/S', 26, N'Machine shop MR', N'E', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'CHATTERING', 27, N'Machine shop MR', N'F', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'DIMENSION NG', 28, N'Machine shop MR', N'G', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'POWER CUT', 29, N'Machine shop MR', N'H', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'WALL THICKNESS NG', 30, N'Machine shop MR', N'I', 0, N'CNC_SHOP'),
    (N'MC', N'Setting', NULL, N'SETTING', 31, N'Machine shop MR', N'J', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'DENT', 32, N'Machine shop MR', N'K', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'VALVE HOLE OUT', 33, N'Machine shop MR', N'L', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'M/C STEP', 34, N'Machine shop MR', N'M', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'INSERT BROKEN', 35, N'Machine shop MR', N'N', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'OVALITY', 36, N'Machine shop MR', N'O', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'CI RING CHIP OFF', 37, N'Machine shop MR', N'P', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'M/C SHIFT', 38, N'Machine shop MR', N'Q', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'WHEEL SLIP', 39, N'Machine shop MR', N'R', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'CI RING DIA O/S', 40, N'Machine shop MR', N'S', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'RIM UNCLEAN', 41, N'Machine shop MR', N'T', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'OPERATION MISS', 42, N'Machine shop MR', N'U', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'RUN OUT NG', 43, N'Machine shop MR', N'V', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'VMC OUT', 44, N'Machine shop MR', N'W', 0, N'CNC_SHOP'),
    (N'MC', N'MR', NULL, N'OTHERS', 45, N'Machine shop MR', N'X', 1, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'C.I. RING UNCLEAN', 46, N'Machine shop CRAM', N'E', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'C.I. RING SHIFT', 47, N'Machine shop CRAM', N'F', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'C.I. RING CRACK', 48, N'Machine shop CRAM', N'G', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'C.I. RING BROKEN', 49, N'Machine shop CRAM', N'H', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'C.I. RING BLOW HOLE', 50, N'Machine shop CRAM', N'I', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'B.H ON RIM', 51, N'Machine shop CRAM', N'J', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'RIM PROFILE UNCLEAN', 52, N'Machine shop CRAM', N'K', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'HUB BEND', 53, N'Machine shop CRAM', N'L', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'B.H. ON HUB', 54, N'Machine shop CRAM', N'M', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'PIN DEEP', 55, N'Machine shop CRAM', N'N', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'LUG HEIGHT  O/S /UNCLEAN', 56, N'Machine shop CRAM', N'O', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'OD UNCLEAN', 57, N'Machine shop CRAM', N'P', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'NON FILLING', 58, N'Machine shop CRAM', N'Q', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'RISER CUT', 59, N'Machine shop CRAM', N'R', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'BORE SHIFT', 60, N'Machine shop CRAM', N'S', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'SPOKE B/H', 61, N'Machine shop CRAM', N'T', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'COLD SHOT', 62, N'Machine shop CRAM', N'U', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'CASTING CRACK', 63, N'Machine shop CRAM', N'V', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'BORE BLOW HOLE', 64, N'Machine shop CRAM', N'W', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'AIR LEAKAGE', 65, N'Machine shop CRAM', N'X', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'POROSITY', 66, N'Machine shop CRAM', N'Y', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'DENT', 67, N'Machine shop CRAM', N'Z', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'SHRINKAGE', 68, N'Machine shop CRAM', N'AA', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'HARDNESS LOW', 69, N'Machine shop CRAM', N'AB', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'BORE FACE U/C', 70, N'Machine shop CRAM', N'AC', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'RISER FACE UNCLEAN', 71, N'Machine shop CRAM', N'AD', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'OVER DIE COAT', 72, N'Machine shop CRAM', N'AE', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'GAS BLOCK', 73, N'Machine shop CRAM', N'AF', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'CATCHING', 74, N'Machine shop CRAM', N'AG', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'RUN OUT', 75, N'Machine shop CRAM', N'AH', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'SPOKE BEND', 76, N'Machine shop CRAM', N'AI', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'PAINT PEEL OFF', 77, N'Machine shop CRAM', N'AJ', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'OVER DFT', 78, N'Machine shop CRAM', N'AK', 0, N'CNC_SHOP'),
    (N'MC', N'CRAM', NULL, N'OTHERS', 79, N'Machine shop CRAM', N'AL', 1, N'CNC_SHOP'),
    (N'PT', N'CRAM', NULL, N'C.I. RING UNCLEAN', 80, N'PT', N'E', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'C.I. RING SHIFT', 81, N'PT', N'F', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'C.I. RING CRACK', 82, N'PT', N'G', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'C.I. RING BROKEN', 83, N'PT', N'H', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'C.I. RING BLOW HOLE', 84, N'PT', N'I', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'B.H ON RIM', 85, N'PT', N'J', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'RIM PROFILE UNCLEAN', 86, N'PT', N'K', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'HUB BEND', 87, N'PT', N'L', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'B.H. ON HUB', 88, N'PT', N'M', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'PIN DEEP', 89, N'PT', N'N', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'LUG HEIGHT  O/S /UNCLEAN', 90, N'PT', N'O', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'OD UNCLEAN', 91, N'PT', N'P', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'NON FILLING', 92, N'PT', N'Q', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'RISER CUT', 93, N'PT', N'R', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'BORE SHIFT', 94, N'PT', N'S', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'SPOKE B/H', 95, N'PT', N'T', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'COLD SHOT', 96, N'PT', N'U', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'CASTING CRACK', 97, N'PT', N'V', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'BORE BLOW HOLE', 98, N'PT', N'W', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'AIR LEAKAGE', 99, N'PT', N'X', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'POROSITY', 100, N'PT', N'Y', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'DENT', 101, N'PT', N'Z', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'SHRINKAGE', 102, N'PT', N'AA', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'HARDNESS LOW', 103, N'PT', N'AB', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'BORE FACE U/C', 104, N'PT', N'AC', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'RISER FACE UNCLEAN', 105, N'PT', N'AD', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'OVER DIE COAT', 106, N'PT', N'AE', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'GAS BLOCK', 107, N'PT', N'AF', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'CATCHING', 108, N'PT', N'AG', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'RUN OUT', 109, N'PT', N'AH', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'SPOKE BEND', 110, N'PT', N'AI', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'PAINT PEEL OFF', 111, N'PT', N'AJ', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'OVER DFT', 112, N'PT', N'AK', 0, N'PRE_TREATMENT'),
    (N'PT', N'CRAM', NULL, N'OTHERS', 113, N'PT', N'AL', 1, N'PRE_TREATMENT'),
    (N'FI', N'CRAM', NULL, N'C.I. RING UNCLEAN', 114, N'FI', N'E', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'C.I. RING SHIFT', 115, N'FI', N'F', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'C.I. RING CRACK', 116, N'FI', N'G', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'C.I. RING BROKEN', 117, N'FI', N'H', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'C.I. RING BLOW HOLE', 118, N'FI', N'I', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'B.H ON RIM', 119, N'FI', N'J', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'RIM PROFILE UNCLEAN', 120, N'FI', N'K', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'HUB BEND', 121, N'FI', N'L', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'B.H. ON HUB', 122, N'FI', N'M', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'PIN DEEP', 123, N'FI', N'N', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'LUG HEIGHT  O/S /UNCLEAN', 124, N'FI', N'O', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'OD UNCLEAN', 125, N'FI', N'P', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'NON FILLING', 126, N'FI', N'Q', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'RISER CUT', 127, N'FI', N'R', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'BORE SHIFT', 128, N'FI', N'S', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'SPOKE B/H', 129, N'FI', N'T', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'COLD SHOT', 130, N'FI', N'U', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'CASTING CRACK', 131, N'FI', N'V', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'BORE BLOW HOLE', 132, N'FI', N'W', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'AIR LEAKAGE', 133, N'FI', N'X', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'POROSITY', 134, N'FI', N'Y', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'DENT', 135, N'FI', N'Z', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'SHRINKAGE', 136, N'FI', N'AA', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'HARDNESS LOW', 137, N'FI', N'AB', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'BORE FACE U/C', 138, N'FI', N'AC', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'RISER FACE UNCLEAN', 139, N'FI', N'AD', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'OVER DIE COAT', 140, N'FI', N'AE', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'GAS BLOCK', 141, N'FI', N'AF', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'CATCHING', 142, N'FI', N'AG', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'RUN OUT', 143, N'FI', N'AH', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'SPOKE BEND', 144, N'FI', N'AI', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'PAINT PEEL OFF', 145, N'FI', N'AJ', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'OVER DFT', 146, N'FI', N'AK', 0, N'FINAL'),
    (N'FI', N'CRAM', NULL, N'OTHERS', 147, N'FI', N'AL', 1, N'FINAL'),
    (N'GDC', N'ReworkOperation', N'Welding', N'Welding', 148, N'Detailed Rework Data', N'D', 0, NULL),
    (N'MC', N'ReworkOperation', N'BearingBore', N'Bearing Bore U/S', 149, N'Detailed Rework Data', N'G', 0, NULL),
    (N'PT', N'ReworkOperation', N'Welding', N'Welding', 150, N'Detailed Rework Data', N'J', 0, NULL),
    (N'PT', N'ReworkOperation', N'Runout', N'Runout', 151, N'Detailed Rework Data', N'L', 0, NULL),
    (N'FI', N'ReworkOperation', N'Casting', N'Casting Rework', 152, N'Detailed Rework Data', N'O', 0, NULL),
    (N'FI', N'ReworkOperation', N'Paint', N'Paint Rework', 153, N'Detailed Rework Data', N'AA', 0, NULL),
    (N'FI', N'ReworkCause', N'Casting', N'Porosity', 154, N'Detailed Rework Data', N'O', 0, NULL),
    (N'FI', N'ReworkCause', N'Casting', N'Pin Hole', 155, N'Detailed Rework Data', N'Q', 0, NULL),
    (N'FI', N'ReworkCause', N'Casting', N'Blow hole/Non filling', 156, N'Detailed Rework Data', N'S', 0, NULL),
    (N'FI', N'ReworkCause', N'Casting', N'Die Coat/Shrinkage', 157, N'Detailed Rework Data', N'U', 0, NULL),
    (N'FI', N'ReworkCause', N'Casting', N'Other', 158, N'Detailed Rework Data', N'W', 1, NULL),
    (N'FI', N'ReworkCause', N'Paint', N'Dust', 159, N'Detailed Rework Data', N'AA', 0, NULL),
    (N'FI', N'ReworkCause', N'Paint', N'Paint over flow', 160, N'Detailed Rework Data', N'AC', 0, NULL),
    (N'FI', N'ReworkCause', N'Paint', N'Paint dry', 161, N'Detailed Rework Data', N'AE', 0, NULL),
    (N'FI', N'ReworkCause', N'Paint', N'Hanger touch', 162, N'Detailed Rework Data', N'AG', 0, NULL),
    (N'FI', N'ReworkCause', N'Paint', N'Paint Fuem CI Ring', 163, N'Detailed Rework Data', N'AI', 0, NULL),
    (N'FI', N'ReworkCause', N'Paint', N'Paint Fuem in Bearing', 164, N'Detailed Rework Data', N'AK', 0, NULL),
    (N'FI', N'ReworkCause', N'Paint', N'Water Drop', 165, N'Detailed Rework Data', N'AM', 0, NULL),
    (N'FI', N'ReworkCause', N'Paint', N'Masking Dust', 166, N'Detailed Rework Data', N'AO', 0, NULL),
    (N'FI', N'ReworkCause', N'Paint', N'Cessing', 167, N'Detailed Rework Data', N'AQ', 0, NULL),
    (N'FI', N'ReworkCause', N'Paint', N'Paint Crack', 168, N'Detailed Rework Data', N'AS', 0, NULL),
    (N'FI', N'ReworkCause', N'Paint', N'Shade mismatch', 169, N'Detailed Rework Data', N'AU', 0, NULL)
) v(Stage, Category, Operation, Name, SortOrder, Sheet, Col, Remark, PhenStage)
WHERE NOT EXISTS (SELECT 1 FROM qa.RegisterDefects d WHERE d.Stage = v.Stage AND d.Category = v.Category AND ISNULL(d.Operation, N'') = ISNULL(v.Operation, N'') AND d.Name = v.Name);
GO
-- Model and die masters (die = model + cavity number, as in the die-wise rejection workbook: "Model Name" and "Cavity No.").
-- Plant data: loaded by the administrator (POST /api/register/admin/dies, or tools/die_master_from_workbook.py), never seeded
-- here. A die is retired with IsActive = 0 and never deleted, so earlier entries keep their die.
IF OBJECT_ID(N'qa.RegisterModels', N'U') IS NULL
CREATE TABLE qa.RegisterModels (
    Id        int IDENTITY(1,1) NOT NULL CONSTRAINT PK_RegisterModels PRIMARY KEY,
    ModelName nvarchar(100) NOT NULL CONSTRAINT UQ_RegisterModels_Name UNIQUE CONSTRAINT CK_RegisterModels_Name CHECK (LEN(LTRIM(RTRIM(ModelName))) > 0),
    IsActive  bit           NOT NULL CONSTRAINT DF_RegisterModels_IsActive DEFAULT (1)
);
GO
IF OBJECT_ID(N'qa.RegisterDies', N'U') IS NULL
CREATE TABLE qa.RegisterDies (
    Id       int IDENTITY(1,1) NOT NULL CONSTRAINT PK_RegisterDies PRIMARY KEY,
    ModelId  int          NOT NULL CONSTRAINT FK_RegisterDies_Models REFERENCES qa.RegisterModels(Id),
    CavityNo nvarchar(10) NOT NULL CONSTRAINT CK_RegisterDies_Cavity CHECK (LEN(LTRIM(RTRIM(CavityNo))) > 0),
    IsActive bit          NOT NULL CONSTRAINT DF_RegisterDies_IsActive DEFAULT (1),
    CONSTRAINT UQ_RegisterDies UNIQUE (ModelId, CavityNo)
);
GO
-- Which machines work at which station: the GDC casting machines at GDC-CAST, the machining machines at MC-LINE, the
-- leak-testing machines at LEAK. A machine works at one station. Only machines at a station that records production are
-- expected to have a production count each shift, so a leak tester is never reported as "count missing". Kept by the
-- administrator (PUT /api/register/admin/stations/{code}/machines). A shop with no machine mapped keeps the earlier rule
-- (every machine of the shop is at every station of the shop).
IF OBJECT_ID(N'qa.RegisterStationMachines', N'U') IS NULL
CREATE TABLE qa.RegisterStationMachines (
    MachineId   int          NOT NULL CONSTRAINT PK_RegisterStationMachines PRIMARY KEY CONSTRAINT FK_RegisterStationMachines_Machines REFERENCES qa.Machines(Id),
    StationCode nvarchar(30) NOT NULL CONSTRAINT FK_RegisterStationMachines_Stations REFERENCES qa.RegisterStations(StationCode)
);
GO
-- ===== Stage B3 (Astra's B2 review) =====
-- H4: the handover acknowledgement. An operator's stint is handed over when their tablet reported nothing of the shift left
-- on it ("Close my shift"), or a Quality Manager confirmed it with a reason. A shop-shift closes only when every operator
-- stint in it is handed over.
IF COL_LENGTH(N'qa.ShiftAttendance', N'HandoverAt') IS NULL
    ALTER TABLE qa.ShiftAttendance ADD HandoverAt datetime2(3) NULL,
        HandoverBy int NULL CONSTRAINT FK_ShiftAttendance_HandoverBy REFERENCES qa.Users(Id),
        HandoverNote nvarchar(400) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_ShiftAttendance_Handover')
    ALTER TABLE qa.ShiftAttendance ADD CONSTRAINT CK_ShiftAttendance_Handover CHECK ((HandoverAt IS NULL AND HandoverBy IS NULL) OR (HandoverAt IS NOT NULL AND HandoverBy IS NOT NULL));
GO
-- M2: a shop-shift a Quality Manager confirmed as not worked (no entries, nobody started it), with the note why.
IF COL_LENGTH(N'qa.ShiftCloses', N'Note') IS NULL
    ALTER TABLE qa.ShiftCloses ADD Note nvarchar(400) NULL;
GO
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_ShiftCloses_Status' AND definition NOT LIKE N'%Not worked%')
    ALTER TABLE qa.ShiftCloses DROP CONSTRAINT CK_ShiftCloses_Status;
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_ShiftCloses_Status')
    ALTER TABLE qa.ShiftCloses ADD CONSTRAINT CK_ShiftCloses_Status CHECK (Status IN (N'Open', N'Shift ended — exceptions open', N'Closed', N'Not worked'));
GO
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_ShiftCloses_NotWorked')
    ALTER TABLE qa.ShiftCloses ADD CONSTRAINT CK_ShiftCloses_NotWorked CHECK (Status <> N'Not worked' OR (ClosedBy IS NOT NULL AND ClosedAt IS NOT NULL AND Note IS NOT NULL));
GO
-- M1: every change of the station-machine map, with the earlier station, from when it applies and who made it. The station
-- a machine worked at on a past day is read from these rows, so moving a machine today leaves yesterday's roster unchanged.
IF OBJECT_ID(N'qa.RegisterStationMachineHistory', N'U') IS NULL
CREATE TABLE qa.RegisterStationMachineHistory (
    Id              bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_RegisterStationMachineHistory PRIMARY KEY,
    MachineId       int          NOT NULL CONSTRAINT FK_RegisterStationMachineHistory_Machines REFERENCES qa.Machines(Id),
    StationCode     nvarchar(30) NULL CONSTRAINT FK_RegisterStationMachineHistory_Station REFERENCES qa.RegisterStations(StationCode),
    PreviousStation nvarchar(30) NULL CONSTRAINT FK_RegisterStationMachineHistory_Previous REFERENCES qa.RegisterStations(StationCode),
    EffectiveFrom   datetime2(3) NOT NULL,
    ChangedBy       int          NOT NULL CONSTRAINT FK_RegisterStationMachineHistory_Users REFERENCES qa.Users(Id),
    ChangedAt       datetime2(3) NOT NULL,
    CONSTRAINT CK_RegisterStationMachineHistory_Change CHECK (ISNULL(StationCode, N'') <> ISNULL(PreviousStation, N''))
);
GO
IF OBJECT_ID(N'qa.TR_RegisterStationMachineHistory_AppendOnly', N'TR') IS NULL
    EXEC (N'CREATE TRIGGER qa.TR_RegisterStationMachineHistory_AppendOnly ON qa.RegisterStationMachineHistory AFTER UPDATE, DELETE AS
BEGIN SET NOCOUNT ON; THROW 50091, N''The station-machine history is append-only.'', 1; END');
GO
-- B3: reconciliation of the register with the plant's own DPR workbook. One row per run: the month, who ran it, the file's
-- name and SHA-256, the totals by outcome and the line-by-line result (JSON). The workbook itself is not kept. These rows
-- hold plant figures: they stay in this database and are never exported to Git, test logs or screenshots.
IF OBJECT_ID(N'qa.RegisterReconciliations', N'U') IS NULL
CREATE TABLE qa.RegisterReconciliations (
    Id           bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_RegisterReconciliations PRIMARY KEY,
    Month        char(7)        NOT NULL CONSTRAINT CK_RegisterReconciliations_Month CHECK (Month LIKE N'[12][0-9][0-9][0-9]-[01][0-9]'),
    RunBy        int            NOT NULL CONSTRAINT FK_RegisterReconciliations_Users REFERENCES qa.Users(Id),
    RunAt        datetime2(3)   NOT NULL,
    FileName     nvarchar(200)  NOT NULL,
    FileSha256   char(64)       NOT NULL,
    Source       nvarchar(200)  NOT NULL,
    Agree        int            NOT NULL,
    Differs      int            NOT NULL,
    RegisterOnly int            NOT NULL,
    SheetOnly    int            NOT NULL,
    Verdict      nvarchar(400)  NOT NULL,
    Lines        nvarchar(max)  NOT NULL CONSTRAINT CK_RegisterReconciliations_Lines CHECK (ISJSON(Lines) = 1)
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_RegisterReconciliations_Month' AND object_id = OBJECT_ID(N'qa.RegisterReconciliations'))
    CREATE INDEX IX_RegisterReconciliations_Month ON qa.RegisterReconciliations (Month, RunAt DESC);
GO
-- B4 (Astra H2/H5): each run's scope (always 'Plant': the plant's sheets cover every shop, so only plant roles run and read
-- them), whether every date of the month was final in the register (a complete monthly reconciliation, not an interim one), and
-- how many of the workbook's own checks failed. Added in place so an installed B3 database upgrades without losing runs.
IF COL_LENGTH(N'qa.RegisterReconciliations', N'Scope') IS NULL
    ALTER TABLE qa.RegisterReconciliations ADD
        Scope         nvarchar(20) NOT NULL CONSTRAINT DF_RegisterReconciliations_Scope DEFAULT (N'Plant') CONSTRAINT CK_RegisterReconciliations_Scope CHECK (Scope = N'Plant'),
        MonthComplete bit          NOT NULL CONSTRAINT DF_RegisterReconciliations_MonthComplete DEFAULT (0),
        Controls      int          NOT NULL CONSTRAINT DF_RegisterReconciliations_Controls DEFAULT (0) CONSTRAINT CK_RegisterReconciliations_Controls CHECK (Controls >= 0);
GO
-- B7 (Astra H1): entry ids a tablet withdrew after it could not tell whether its send arrived. Retiring an id and inserting a
-- submission take the same lock on the id (sp_getapplock 'qr-register-id:<id>'), so a late send of a retired id is refused and a
-- retire that comes after the send arrived returns the stored entry instead. Append-only.
IF OBJECT_ID(N'qa.RegisterRetiredIds', N'U') IS NULL
CREATE TABLE qa.RegisterRetiredIds (
    SubmissionId uniqueidentifier NOT NULL CONSTRAINT PK_RegisterRetiredIds PRIMARY KEY,
    RetiredBy    int              NOT NULL CONSTRAINT FK_RegisterRetiredIds_Users REFERENCES qa.Users(Id),
    RetiredAt    datetime2(3)     NOT NULL
);
GO
-- B8 (Astra M5): the retired-id table has its own version marker. A database upgraded with an earlier 19 (B6 or before) shows
-- '19_upgrade_master_shopfloor_register' but not this marker: run this script again there, then 15 in all three databases.
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL AND OBJECT_ID(N'qa.RegisterRetiredIds', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'19b_register_retired_ids')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'19b_register_retired_ids');
GO
-- B9 (Astra H1): a withdrawn id is corrected at most once. The correction names the id it replaces; under that id's lock the
-- server records the correction's id here (set once, never changed) and refuses any other correction of the same id.
IF OBJECT_ID(N'qa.RegisterRetiredIds', N'U') IS NOT NULL AND COL_LENGTH(N'qa.RegisterRetiredIds', N'ReplacedBy') IS NULL
    ALTER TABLE qa.RegisterRetiredIds ADD ReplacedBy uniqueidentifier NULL;
GO
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL AND COL_LENGTH(N'qa.RegisterRetiredIds', N'ReplacedBy') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'19c_register_replacements')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'19c_register_replacements');
GO
-- B11 (Astra L1): the role of each id a correction replaces: 'Original' (the entry first corrected) or 'Attempt' (a retired
-- correction of it). A repeat of the correction must name each id in the same role.
IF OBJECT_ID(N'qa.RegisterRetiredIds', N'U') IS NOT NULL AND COL_LENGTH(N'qa.RegisterRetiredIds', N'ReplacedRole') IS NULL
    ALTER TABLE qa.RegisterRetiredIds ADD ReplacedRole nvarchar(10) NULL CONSTRAINT CK_RegisterRetiredIds_ReplacedRole CHECK (ReplacedRole IN (N'Original', N'Attempt'));
GO
-- B11 (Astra H3/H4): each "Close my shift" carries its own number, chosen on the tablet when Close is pressed, and the stint it
-- closes. The server records the outcome under that number (Closed), or a tablet that lost the answer settles it: a number never
-- seen is then recorded as Cancelled, so the Close is refused if it arrives later. Both take the lock 'qr-register-close:<id>'.
IF OBJECT_ID(N'qa.RegisterCloseOps', N'U') IS NULL
CREATE TABLE qa.RegisterCloseOps (
    CloseId        uniqueidentifier NOT NULL CONSTRAINT PK_RegisterCloseOps PRIMARY KEY,
    UserId         int              NOT NULL CONSTRAINT FK_RegisterCloseOps_Users REFERENCES qa.Users(Id),
    AttendanceId   uniqueidentifier NULL,
    ShopId         int              NULL,
    ProductionDate date             NULL,
    ShiftCode      nvarchar(10)     NULL,
    Outcome        nvarchar(10)     NOT NULL CONSTRAINT CK_RegisterCloseOps_Outcome CHECK (Outcome IN (N'Closed', N'Cancelled')),
    At             datetime2(3)     NOT NULL
);
GO
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL AND OBJECT_ID(N'qa.RegisterCloseOps', N'U') IS NOT NULL
   AND COL_LENGTH(N'qa.RegisterRetiredIds', N'ReplacedRole') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'19d_register_close_ops')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'19d_register_close_ops');
GO
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'19_upgrade_master_shopfloor_register')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'19_upgrade_master_shopfloor_register');
GO
PRINT N'19_upgrade_master_shopfloor_register.sql complete.';
