SET QUOTED_IDENTIFIER ON;
GO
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
 CREATE INDEX IX_RegisterIssue_Shop ON qa.RegisterIssue(ShopId,Resolved,Created);
 CREATE INDEX IX_RegisterIssue_Owner ON qa.RegisterIssue(OwnerId,Created);
END
GO
