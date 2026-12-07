/* ============================================================================
   21_shifts_s1_s2_TEMPLATE.sql  (R55) — TEMPLATE, NOT RUN BY ANY INSTALL STEP
   The plant asked (7 Dec 2026) for two shifts, S1 and S2, in place of A, B and C. The TIMES BELOW ARE PLACEHOLDERS:
   S1 06:00-18:00 and S2 18:00-06:00 (12-hour shifts; S2 runs overnight like C, Sam, 7 Dec) until Plant Quality confirms the exact times (question 1 in
   docs/register/PLANT_DECISIONS_R55.md). Edit the two times, then run this on the MASTER database at a shift boundary.

   - A, B and C are kept but switched off (IsActive = 0): entries saved under them keep their code and stay readable.
   - The production day starts at S1 (the active shift with the lowest SortOrder), so an S2 entry made at 02:00
     belongs to the day S2 started.
   - The API reads the table on start-up and every 5 minutes.
   Idempotent.
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;   -- needed for the filtered index; sqlcmd defaults it to OFF
SET ANSI_NULLS ON;
GO
-- Start times and sort order need only be unique among ACTIVE shifts (a switched-off A at 06:00 must not block an S1 at 06:00).
IF EXISTS (SELECT 1 FROM sys.objects WHERE name = N'UQ_ShiftDefinitions_Start' AND parent_object_id = OBJECT_ID(N'qa.ShiftDefinitions'))
    ALTER TABLE qa.ShiftDefinitions DROP CONSTRAINT UQ_ShiftDefinitions_Start;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ShiftDefinitions_ActiveStart' AND object_id = OBJECT_ID(N'qa.ShiftDefinitions'))
    CREATE UNIQUE INDEX UX_ShiftDefinitions_ActiveStart ON qa.ShiftDefinitions (StartTime) WHERE IsActive = 1;
GO
DECLARE @S1 time(0) = '06:00', @S2 time(0) = '18:00';   -- PLACEHOLDER TIMES: replace with the plant's confirmed times
BEGIN TRAN;
UPDATE qa.ShiftDefinitions SET IsActive = 0 WHERE ShiftCode NOT IN (N'S1', N'S2') AND IsActive = 1;
IF NOT EXISTS (SELECT 1 FROM qa.ShiftDefinitions WHERE ShiftCode = N'S1')
    INSERT INTO qa.ShiftDefinitions (ShiftCode, ShiftName, StartTime, SortOrder, IsActive)
    VALUES (N'S1', N'Shift S1', @S1, (SELECT ISNULL(MAX(SortOrder), 0) + 1 FROM qa.ShiftDefinitions), 1);
IF NOT EXISTS (SELECT 1 FROM qa.ShiftDefinitions WHERE ShiftCode = N'S2')
    INSERT INTO qa.ShiftDefinitions (ShiftCode, ShiftName, StartTime, SortOrder, IsActive)
    VALUES (N'S2', N'Shift S2', @S2, (SELECT ISNULL(MAX(SortOrder), 0) + 1 FROM qa.ShiftDefinitions), 1);
UPDATE qa.ShiftDefinitions SET StartTime = @S1, IsActive = 1 WHERE ShiftCode = N'S1';
UPDATE qa.ShiftDefinitions SET StartTime = @S2, IsActive = 1 WHERE ShiftCode = N'S2';
COMMIT;
SELECT ShiftCode, ShiftName, StartTime, SortOrder, IsActive FROM qa.ShiftDefinitions ORDER BY SortOrder;
GO
