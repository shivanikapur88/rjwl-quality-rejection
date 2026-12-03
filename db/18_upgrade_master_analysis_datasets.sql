/* ============================================================================
   18_upgrade_master_analysis_datasets.sql  -  master database (QualityMasterDB). Idempotent.

   Analysis release (pilot): workbook-derived analysis datasets (register, stage sheets, model-wise production, rework, casting
   WIP, air-leakage tracker), kept apart from live rejection entries. Each row is ONE complete bundle for one reporting period;
   the API validates the whole bundle before inserting it, and makes it current in the same transaction (under an app lock), so
   readers never see a partial or mixed dataset. Revision, period and data-through date are columns, present even when a table
   in the bundle has zero rows. Earlier versions stay stored (IsCurrent = 0). Input contract: docs/ANALYSIS_DATASETS.md.
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO
IF OBJECT_ID(N'qa.AnalysisDatasets', N'U') IS NULL
CREATE TABLE qa.AnalysisDatasets (
    Id              bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_AnalysisDatasets PRIMARY KEY,
    Kind            nvarchar(40)     NOT NULL,
    Revision        uniqueidentifier NOT NULL CONSTRAINT UQ_AnalysisDatasets_Revision UNIQUE,
    PeriodFrom      date             NOT NULL,
    PeriodTo        date             NOT NULL,
    DataThrough     date             NOT NULL,
    Source          nvarchar(200)    NOT NULL,
    TableRows       nvarchar(2000)   NOT NULL,       -- JSON: rows per table (zero-row tables included)
    Payload         nvarchar(max)    NOT NULL,       -- JSON: the validated bundle
    IsCurrent       bit              NOT NULL,
    BasedOnRevision uniqueidentifier NULL,
    PublishedAt     datetime2(3)     NOT NULL,
    PublishedBy     int              NOT NULL CONSTRAINT FK_AnalysisDatasets_Users REFERENCES qa.Users(Id),
    CONSTRAINT CK_AnalysisDatasets_Period CHECK (PeriodFrom <= PeriodTo AND DataThrough BETWEEN PeriodFrom AND PeriodTo)
);
GO
-- At most one visible dataset per kind.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_AnalysisDatasets_Current' AND object_id = OBJECT_ID(N'qa.AnalysisDatasets'))
    CREATE UNIQUE INDEX UX_AnalysisDatasets_Current ON qa.AnalysisDatasets (Kind) WHERE IsCurrent = 1;
GO
IF OBJECT_ID(N'qa.SchemaVersions', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM qa.SchemaVersions WHERE Script = N'18_upgrade_master_analysis_datasets')
    INSERT INTO qa.SchemaVersions (Script) VALUES (N'18_upgrade_master_analysis_datasets');
GO
PRINT N'18_upgrade_master_analysis_datasets.sql complete.';
