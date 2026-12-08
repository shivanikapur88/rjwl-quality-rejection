-- R61 screenshot: synthetic CNC rows around the plant rule date (7 Dec 2026). Invented machine and quantities only.
SET NOCOUNT ON;
DECLARE @shop int = (SELECT Id FROM QRREG_Master.qa.Shops WHERE ShopCode = N'CNC');
DECLARE @m int = (SELECT TOP 1 Id FROM QRREG_Master.qa.Machines WHERE ShopId = @shop ORDER BY Id);
DECLARE @mc nvarchar(50) = (SELECT MachineCode FROM QRREG_Master.qa.Machines WHERE Id = @m);
DECLARE @set int = (SELECT TOP 1 Id FROM QRREG_Master.qa.RejectionPhenomena WHERE ReportClass = N'MachineSetting' ORDER BY Id);
DECLARE @rej int = (SELECT TOP 1 Id FROM QRREG_Master.qa.RejectionPhenomena WHERE (ReportClass IS NULL OR ReportClass <> N'MachineSetting') AND IsActive = 1 ORDER BY Id);
DECLARE @rn nvarchar(100) = (SELECT PhenomenonName FROM QRREG_Master.qa.RejectionPhenomena WHERE Id = @rej);
DECLARE @t TABLE (d date, p int, n nvarchar(100), q int);
INSERT @t VALUES ('2026-12-06', @set, N'SETTING', 3), ('2026-12-06', @rej, @rn, 4), ('2026-12-07', @rej, @rn, 5), ('2026-12-07', @set, N'SETTING', 2),
                 ('2026-12-08', @set, N'SETTING', 1), ('2026-12-08', @rej, @rn, 2), ('2026-12-08', @set, N'SETTING', 2);
INSERT INTO QRREG_Cnc.qa.QualityRejectionEntries (SubmissionId, ShopId, ShopCode, InspectionStageId, StageCode, StageName, MachineId, MachineCode, MachineName,
  RejectionPhenomenonId, PhenomenonNameSnapshot, Quantity, InspectorId, InspectorEmployeeCode, ServerCreatedAt, ProductionDate, ShiftCode, ReversedAt, ReversedByCorrectionId)
SELECT NEWID(), @shop, N'CNC', 1, N'CNC_SHOP', N'CNC_SHOP', @m, @mc, N'Synthetic machine', p, n, q, 1, N'SYN', DATEADD(HOUR, 8, CAST(d AS datetime2)), d, N'A', NULL, NULL FROM @t;
SELECT COUNT(*) AS rows_added FROM @t;
