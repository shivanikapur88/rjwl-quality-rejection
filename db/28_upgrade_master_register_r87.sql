SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
BEGIN TRANSACTION;
-- R87. Run on Master before enabling shared support. No booking or reporting tables change.
IF OBJECT_ID(N'qa.RegisterIssue', N'U') IS NULL
BEGIN
 CREATE TABLE qa.RegisterIssue (
   Id uniqueidentifier NOT NULL PRIMARY KEY,
   OwnerId int NOT NULL, ShopId int NOT NULL, Station nvarchar(80) NOT NULL,
   [Date] date NOT NULL, Shift nvarchar(20) NOT NULL, Machine nvarchar(80) NULL,
   Ref nvarchar(80) NULL, Issue int NOT NULL CHECK (Issue BETWEEN 0 AND 8),
   Created datetime2 NOT NULL, Resolved datetime2 NULL, ResolvedBy int NULL,
   Cavity nvarchar(40) NULL,
   CHECK (Issue <> 8 OR (Ref IS NOT NULL AND (Resolved IS NULL OR Cavity IS NOT NULL)))
 );
END
IF COL_LENGTH('qa.RegisterIssue','ModelId') IS NULL ALTER TABLE qa.RegisterIssue ADD ModelId int NULL;
IF COL_LENGTH('qa.RegisterIssue','FinishedAt') IS NULL ALTER TABLE qa.RegisterIssue ADD FinishedAt datetime2 NULL, FinishedBy int NULL, BookingId uniqueidentifier NULL;
IF COL_LENGTH('qa.RegisterIssue','EffectiveId') IS NULL ALTER TABLE qa.RegisterIssue ADD EffectiveId uniqueidentifier NULL, EffectiveVersion int NULL;
IF OBJECT_ID(N'qa.FK_RegisterIssue_ShopId', N'F') IS NULL
 EXEC(N'ALTER TABLE qa.RegisterIssue WITH CHECK ADD CONSTRAINT FK_RegisterIssue_ShopId FOREIGN KEY (ShopId) REFERENCES qa.Shops(Id)');
IF OBJECT_ID(N'qa.FK_RegisterIssue_OwnerId', N'F') IS NULL
 EXEC(N'ALTER TABLE qa.RegisterIssue WITH CHECK ADD CONSTRAINT FK_RegisterIssue_OwnerId FOREIGN KEY (OwnerId) REFERENCES qa.Users(Id)');
IF OBJECT_ID(N'qa.FK_RegisterIssue_ResolvedBy', N'F') IS NULL
 EXEC(N'ALTER TABLE qa.RegisterIssue WITH CHECK ADD CONSTRAINT FK_RegisterIssue_ResolvedBy FOREIGN KEY (ResolvedBy) REFERENCES qa.Users(Id)');
IF OBJECT_ID(N'qa.FK_RegisterIssue_FinishedBy', N'F') IS NULL
 EXEC(N'ALTER TABLE qa.RegisterIssue WITH CHECK ADD CONSTRAINT FK_RegisterIssue_FinishedBy FOREIGN KEY (FinishedBy) REFERENCES qa.Users(Id)');
IF OBJECT_ID(N'qa.FK_RegisterIssue_ModelId', N'F') IS NULL
 EXEC(N'ALTER TABLE qa.RegisterIssue WITH CHECK ADD CONSTRAINT FK_RegisterIssue_ModelId FOREIGN KEY (ModelId) REFERENCES qa.RegisterModels(Id)');
IF OBJECT_ID(N'qa.FK_RegisterIssue_BookingId', N'F') IS NULL
 EXEC(N'ALTER TABLE qa.RegisterIssue WITH CHECK ADD CONSTRAINT FK_RegisterIssue_BookingId FOREIGN KEY (BookingId) REFERENCES qa.RegisterSubmissions(SubmissionId)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('qa.RegisterIssue') AND name='IX_RegisterIssue_Shop')
 EXEC(N'CREATE INDEX IX_RegisterIssue_Shop ON qa.RegisterIssue (ShopId,Resolved,Created)');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('qa.RegisterIssue') AND name='IX_RegisterIssue_Owner')
 EXEC(N'CREATE INDEX IX_RegisterIssue_Owner ON qa.RegisterIssue (OwnerId,Created)');
-- Identify conflicts before touching the existing index. Do not delete or merge physical tags.
EXEC(N'IF EXISTS (SELECT 1 FROM qa.RegisterIssue WHERE Issue=8 AND FinishedAt IS NULL GROUP BY ShopId,Ref HAVING COUNT(*)>1)
BEGIN
 SELECT ShopId, Ref, COUNT(*) AS Unfinished FROM qa.RegisterIssue WHERE Issue=8 AND FinishedAt IS NULL GROUP BY ShopId,Ref HAVING COUNT(*)>1;
 THROW 50280, ''db/28 stopped. Quality must reconcile duplicate unfinished HOLD tags by shop before retrying.'', 1;
END');
-- Keep the physical tag reserved after confirmation until the wheel has a disposition.
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('qa.RegisterIssue')
 AND name='IX_RegisterIssue_OpenTag' AND filter_definition LIKE '%Resolved%')
 DROP INDEX IX_RegisterIssue_OpenTag ON qa.RegisterIssue;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('qa.RegisterIssue') AND name='IX_RegisterIssue_OpenTag')
 EXEC(N'CREATE UNIQUE INDEX IX_RegisterIssue_OpenTag ON qa.RegisterIssue (ShopId,Ref) WHERE Issue=8 AND FinishedAt IS NULL');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('qa.RegisterIssue') AND name='IX_RegisterIssue_Booking')
 EXEC(N'CREATE UNIQUE INDEX IX_RegisterIssue_Booking ON qa.RegisterIssue (BookingId) WHERE BookingId IS NOT NULL');
COMMIT;
GO
