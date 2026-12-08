/* ============================================================================
   21_shifts_s1_s2_TEMPLATE.sql  (R55) — TEMPLATE, NOT RUN BY ANY INSTALL STEP
   The plant asked (7 Dec 2026) for two shifts, S1 and S2, in place of A, B and C, and CONFIRMED the times (7 Dec, evening):
   S1 06:00 to before 18:00, S2 18:00 to before 06:00 (Asia/Kolkata), S2 belonging to the production day it started. What is NOT
   yet agreed is the EFFECTIVE DATE (plant decision 1). Run this on the MASTER database at the S1 start (06:00) of that day, and
   set Register:ShiftCutover to the same date so reports know where booked S1/S2 begins (docs/register/DECISIONS_R59.md).
   Old A/B/C bookings keep their codes; reports map them with Register:ShiftMap (an unmapped shift is reported as Unresolved).
   - A, B and C are kept but switched off (IsActive = 0): entries saved under them keep their code and stay readable.
   - The production day starts at S1 (the active shift with the lowest SortOrder), so an S2 entry made at 02:00
     belongs to the day S2 started.
   - The API reads the table on start-up and every 5 minutes.
   - R60 (Astra M5): S1 gets SortOrder 1 and S2 SortOrder 2 (the production day starts at S1); the codes, times and order are checked
     before and after, and the script stops (nothing changed) if they are wrong. Readiness reports the shift calendar as not ready
     on and after Register:ShiftCutover until the active shifts are exactly these two, and the API rereads the table at the cutover.
   - R61 (Astra R60 M3): every check runs before the first change, and all changes, the unique rules included, are ONE transaction
     in ONE batch: a stop (50210, 50211, 50212) or any other error leaves the shift rows, constraints and indexes as they were.
   Idempotent.
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;   -- needed for the filtered index; sqlcmd defaults it to OFF
SET ANSI_NULLS ON;
GO
DECLARE @S1 time(0) = '06:00', @S2 time(0) = '18:00';   -- the plant's confirmed times (7 Dec 2026)
-- R60 (Astra M5): check the values before changing anything. S1 starts the production day, so it must start before S2.
-- R61 (Astra R60 M3): EVERY check comes before the first change, and every change (the unique rules below included) is in ONE
-- transaction in ONE batch: a failed check, or any error later on, leaves the shift rows, constraints and indexes as they were,
-- also under a runner that carries on after a failed batch (sqlcmd without -b, SSMS).
IF @S1 IS NULL OR @S2 IS NULL OR @S1 >= @S2
    THROW 50210, N'db/21: S1 must start before S2 on the same day (06:00 and 18:00 as the plant confirmed). Nothing was changed.', 1;
IF OBJECT_ID(N'qa.ShiftDefinitions', N'U') IS NOT NULL
   AND EXISTS (SELECT 1 FROM qa.ShiftDefinitions WHERE ShiftCode <> LTRIM(RTRIM(ShiftCode)) OR ShiftCode = N'')
    THROW 50211, N'db/21: qa.ShiftDefinitions has a blank shift code or one with spaces; correct it first. Nothing was changed.', 1;
BEGIN TRAN;
-- Start times and sort order need only be unique among ACTIVE shifts (a switched-off A at 06:00 / order 1 must not block S1).
IF EXISTS (SELECT 1 FROM sys.objects WHERE name = N'UQ_ShiftDefinitions_Start' AND parent_object_id = OBJECT_ID(N'qa.ShiftDefinitions'))
    ALTER TABLE qa.ShiftDefinitions DROP CONSTRAINT UQ_ShiftDefinitions_Start;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ShiftDefinitions_ActiveStart' AND object_id = OBJECT_ID(N'qa.ShiftDefinitions'))
    CREATE UNIQUE INDEX UX_ShiftDefinitions_ActiveStart ON qa.ShiftDefinitions (StartTime) WHERE IsActive = 1;
IF EXISTS (SELECT 1 FROM sys.objects WHERE name = N'UQ_ShiftDefinitions_Sort' AND parent_object_id = OBJECT_ID(N'qa.ShiftDefinitions'))
    ALTER TABLE qa.ShiftDefinitions DROP CONSTRAINT UQ_ShiftDefinitions_Sort;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ShiftDefinitions_ActiveSort' AND object_id = OBJECT_ID(N'qa.ShiftDefinitions'))
    CREATE UNIQUE INDEX UX_ShiftDefinitions_ActiveSort ON qa.ShiftDefinitions (SortOrder) WHERE IsActive = 1;
-- switch every shift off first, so no statement meets the active-only unique indexes half-way through
UPDATE qa.ShiftDefinitions SET IsActive = 0 WHERE IsActive = 1;
IF NOT EXISTS (SELECT 1 FROM qa.ShiftDefinitions WHERE ShiftCode = N'S1')
    INSERT INTO qa.ShiftDefinitions (ShiftCode, ShiftName, StartTime, SortOrder, IsActive) VALUES (N'S1', N'Shift S1', @S1, 1, 1);
IF NOT EXISTS (SELECT 1 FROM qa.ShiftDefinitions WHERE ShiftCode = N'S2')
    INSERT INTO qa.ShiftDefinitions (ShiftCode, ShiftName, StartTime, SortOrder, IsActive) VALUES (N'S2', N'Shift S2', @S2, 2, 1);
UPDATE qa.ShiftDefinitions SET StartTime = @S1, SortOrder = 1, IsActive = 1 WHERE ShiftCode = N'S1';
UPDATE qa.ShiftDefinitions SET StartTime = @S2, SortOrder = 2, IsActive = 1 WHERE ShiftCode = N'S2';
-- R60: the result is exactly S1 06:00 order 1 and S2 18:00 order 2, or nothing is kept (R61: the unique-rule changes included)
IF (SELECT COUNT(*) FROM qa.ShiftDefinitions WHERE IsActive = 1) <> 2
   OR NOT EXISTS (SELECT 1 FROM qa.ShiftDefinitions WHERE IsActive = 1 AND ShiftCode = N'S1' AND StartTime = @S1 AND SortOrder = 1)
   OR NOT EXISTS (SELECT 1 FROM qa.ShiftDefinitions WHERE IsActive = 1 AND ShiftCode = N'S2' AND StartTime = @S2 AND SortOrder = 2)
BEGIN
    ROLLBACK;
    THROW 50212, N'db/21: the active shifts are not exactly S1 06:00 (order 1) and S2 18:00 (order 2). Nothing was changed.', 1;
END
COMMIT;
SELECT ShiftCode, ShiftName, StartTime, SortOrder, IsActive FROM qa.ShiftDefinitions ORDER BY IsActive DESC, SortOrder;
PRINT N'db/21 completed: S1 06:00 and S2 18:00 are the active shifts. Set Register:ShiftCutover to this production day.';
GO
