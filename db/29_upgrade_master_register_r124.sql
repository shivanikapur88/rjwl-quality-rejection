SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;
SET NOCOUNT ON;
-- R124. Run on Master after 28, then run 15 again. One index; no data, rule or permission changes, and it can be run again.
-- Every review decision reads the corrections of a booking. Without this index SQL Server reads the whole table each time and, inside
-- the decision's transaction, locks it: two people deciding together could block or refuse each other once the register is large.
-- An ordinary index (no filter), so no connection setting is needed to write to the table. An earlier R123 API works with it too.
EXEC sys.sp_set_session_context N'db29_completed', 0;
IF OBJECT_ID(N'qa.RegisterSubmissions', N'U') IS NULL
    THROW 52901, N'db/29 stopped. qa.RegisterSubmissions is missing: run the register scripts from 19 on, in order, on the Master database.', 1;
IF EXISTS (SELECT 1 FROM sys.indexes i WHERE i.object_id = OBJECT_ID(N'qa.RegisterSubmissions') AND i.name = N'IX_RegisterSubmissions_Amends'
    AND (i.is_disabled = 1 OR i.has_filter = 1 OR ISNULL((SELECT c.name FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal = 1), N'') <> N'AmendsSubmissionId'))
    DROP INDEX IX_RegisterSubmissions_Amends ON qa.RegisterSubmissions;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'qa.RegisterSubmissions') AND name = N'IX_RegisterSubmissions_Amends')
    CREATE INDEX IX_RegisterSubmissions_Amends ON qa.RegisterSubmissions (AmendsSubmissionId) INCLUDE (Status, IsReversal, CurrentVersion);
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'29_upgrade_master_register_r124')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'29_upgrade_master_register_r124');
EXEC sys.sp_set_session_context N'db29_completed', 1;
PRINT N'29_upgrade_master_register_r124.sql completed. Run 15_api_permissions.sql again.';
GO
-- Read-only: under a runner that carries on after a failed batch, say plainly that the batch above did not complete.
IF ISNULL(CAST(SESSION_CONTEXT(N'db29_completed') AS int), 0) <> 1
    PRINT N'29_upgrade_master_register_r124.sql did NOT complete: read the error above.';
GO
