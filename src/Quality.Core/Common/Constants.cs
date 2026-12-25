namespace Quality.Core.Common;

public static class RoleNames
{
    public static readonly string[] All = { Administrator, QualityInspector, Supervisor, PlantQualityManager, Management };
    public const string Administrator = "Administrator";
    public const string QualityInspector = "QualityInspector";
    public const string Supervisor = "Supervisor";
    /// <summary>db/19 (shop-floor register): covers every shop, approves amendments, reopens closed shifts.</summary>
    public const string PlantQualityManager = "PlantQualityManager";
    /// <summary>db/19 (shop-floor register): read-only reports and drill-down.</summary>
    public const string Management = "Management";
}

public static class StageCodes
{
    public const string GdcShop = "GDC_SHOP";
    public const string CncShop = "CNC_SHOP";
    public const string PreTreatment = "PRE_TREATMENT";
    public const string Final = "FINAL";
}

public static class ShopCodes
{
    public const string Gdc = "GDC";   // entries -> GDC_AndonDB
    public const string Cnc = "CNC";   // entries -> MachineShopDB
    public const string Pre = "PRE";   // Pre-treatment Inspection shop; entries -> database chosen in configuration
    public const string Final = "FINAL"; // FINAL Inspection shop; entries -> database chosen in configuration
}

public static class AuditActions
{
    public const string PhenomenonCreated = "PHENOMENON_CREATED";
    public const string PhenomenonEdited = "PHENOMENON_EDITED";
    public const string PhenomenonActivated = "PHENOMENON_ACTIVATED";
    public const string PhenomenonDeactivated = "PHENOMENON_DEACTIVATED";
    public const string PhenomenonDeleted = "PHENOMENON_DELETED";
    public const string ExcelImport = "EXCEL_IMPORT";
    public const string MachineCreated = "MACHINE_CREATED";
    public const string MachineEdited = "MACHINE_EDITED";
    public const string MachineActivated = "MACHINE_ACTIVATED";
    public const string MachineDeactivated = "MACHINE_DEACTIVATED";
    public const string MachineDeleted = "MACHINE_DELETED";
    public const string UserCreated = "USER_CREATED";
    public const string UserEdited = "USER_EDITED";
    public const string UserActivated = "USER_ACTIVATED";
    public const string UserDeactivated = "USER_DEACTIVATED";
    public const string UserPasswordReset = "USER_PASSWORD_RESET";
    public const string CorrectionRequested = "CORRECTION_REQUESTED";
    public const string CorrectionApproved = "CORRECTION_APPROVED";
    public const string CorrectionRejected = "CORRECTION_REJECTED";
    public const string CorrectionWithdrawn = "CORRECTION_WITHDRAWN";
    /// <summary>A half-applied approval was found and completed while someone else acted on the request (UserId = that caller).</summary>
    public const string CorrectionApprovalCompleted = "CORRECTION_APPROVAL_COMPLETED";
    public const string ProductionCountsImported = "PRODUCTION_COUNTS_IMPORTED";
    // R128: the register's own administration (who may book where; the model and die master)
    public const string MakerStationsSet = "MAKER_STATIONS_SET";
    public const string DieActivated = "DIE_ACTIVATED";
    public const string DieDeactivated = "DIE_DEACTIVATED";
    public const string DiesAdded = "DIES_ADDED";
    public const string AnalysisDatasetPublished = "ANALYSIS_DATASET_PUBLISHED";   // analysis release (db/18)
}
