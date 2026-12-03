/* ============================================================================
   17_upgrade_master_phenomenon_report_class.sql  -  master database (QualityMasterDB). Idempotent.

   Plant rule (30 Nov 2026): machine-setting wheels are casting rejections used in setting; their rejections count in CR (the
   casting shop) only. Reports recognise them by a STABLE reporting class on the phenomenon, not by its display name, so renaming
   the phenomenon later never rewrites historical CR (Astra seventeenth recheck).

   The class is set once, here, for the machining-stage phenomenon named "SETTING" at the time the script runs. A phenomenon that
   already has a class keeps it. To classify another phenomenon, set ReportClass = N'MachineSetting' on it explicitly.
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO
IF COL_LENGTH(N'qa.RejectionPhenomena', N'ReportClass') IS NULL
    ALTER TABLE qa.RejectionPhenomena ADD ReportClass nvarchar(30) NULL;
GO
UPDATE p SET ReportClass = N'MachineSetting'
FROM qa.RejectionPhenomena AS p
JOIN qa.InspectionStages AS s ON s.Id = p.InspectionStageId
WHERE p.ReportClass IS NULL AND p.NormalizedName = N'SETTING' AND s.StageCode <> N'GDC_SHOP';
PRINT CONCAT(N'Machine-setting phenomena classified: ', @@ROWCOUNT);
GO
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'17_upgrade_master_phenomenon_report_class')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'17_upgrade_master_phenomenon_report_class');
GO
PRINT N'17_upgrade_master_phenomenon_report_class.sql complete.';
