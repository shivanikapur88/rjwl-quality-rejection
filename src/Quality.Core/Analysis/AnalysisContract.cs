namespace Quality.Core.Analysis;

// =====================================================================================================================
// Analysis release (pilot): the INPUT CONTRACT of a workbook-derived analysis dataset.
//
// A dataset is ONE bundle of tables for one reporting period, read from the plant's monthly workbooks (register sheet, stage
// sheets, model-wise production, rework, casting WIP) and the air-leakage tracker. It is kept apart from live rejection
// entries: nothing here is written through the inspector entry endpoint. A bundle is validated COMPLETELY before it becomes
// visible; a refused bundle leaves the last complete version in place. Revision, period and data-through date are metadata
// of the bundle, so a table with zero rows still carries them. See docs/ANALYSIS_DATASETS.md.
// =====================================================================================================================

/// <summary>Stage where a defect was FOUND (never its confirmed cause).</summary>
public static class AnalysisStages
{
    public const string Gdc = "GDC", Machining = "MACHINING", PostOps = "POSTOPS", Pt = "PT", Final = "FINAL";
    public static readonly string[] All = [Gdc, Machining, PostOps, Pt, Final];
    /// <summary>R125: stages whose rejects are rated on wheels cast.</summary>
    public static bool OnCasting(string stage) => stage is Gdc or PostOps;
    public static string Label(string stage) => stage switch
    {
        Gdc => "GDC stage (casting)", Machining => "Machining stage", PostOps => "Post Operations", Pt => "PT (pressure / leak test)", Final => "Final inspection", _ => stage,
    };
}

/// <summary>How a stage-sheet quantity is accounted for.</summary>
public static class DefectClasses
{
    /// <summary>Casting defects read from the GDC Stage sheet (plant answer, 30 Nov 2026).</summary>
    public const string CastingDefect = "CastingDefect";
    /// <summary>Warm-up shots: part of CR, not a defect.</summary>
    public const string WarmUp = "WarmUp";
    /// <summary>Machine-setting wheels: casting rejections booked to CR once (plant rule, 30 Nov 2026).</summary>
    public const string MachineSetting = "MachineSetting";
    /// <summary>Machining rejections (MR).</summary>
    public const string MachiningDefect = "MachiningDefect";
    /// <summary>Casting rejections found after machining (CRAM): at machining, PT or final inspection (Astra, PR #13: the November
    /// workbook's "Machine shop CRAM" is CRAM found at machining).</summary>
    public const string Cram = "Cram";
    public static readonly string[] All = [CastingDefect, WarmUp, MachineSetting, MachiningDefect, Cram];
}

/// <summary>The level a production or processed quantity is recorded at (each denominator is used only at its level).</summary>
public static class VolumeBases
{
    public const string Cast = "Cast", MachiningProcessed = "MachiningProcessed", PtTested = "PtTested", FinalInspected = "FinalInspected";
    public static readonly string[] All = [Cast, MachiningProcessed, PtTested, FinalInspected];
    public static string Label(string basis) => basis switch
    {
        Cast => "wheels cast (GDC)", MachiningProcessed => "machining pieces", PtTested => "wheels PT-tested", FinalInspected => "wheels final-inspected", _ => basis,
    };
}

public sealed record AnalysisBundle
{
    /// <summary>Where the figures come from, e.g. "Daily Production Rejection Report Nov-26 (workbook)".</summary>
    public string Source { get; init; } = "";
    public DateOnly PeriodFrom { get; init; }
    public DateOnly PeriodTo { get; init; }
    /// <summary>The last production day the register covers.</summary>
    public DateOnly DataThrough { get; init; }
    /// <summary>Shops the workbook covers; a supervisor sees the dataset only when assigned to all of them.</summary>
    public IReadOnlyList<string> ShopCodes { get; init; } = [];
    /// <summary>Status of the plant's daily inventory ("provisional" or "corrected"), as the plant states it.</summary>
    public string? InventoryStatus { get; init; }
    /// <summary>R127: which calculation the figures are on. <see cref="Confirmed"/>: the plant's stage-wise calculation (warm-up and Post Operations are in
    /// CR, machine setting is not). Null: the documented basis of the earlier workbooks, in which setting is a part of CR. A dataset is never moved from
    /// one basis to the other.</summary>
    public string? Calculation { get; init; }
    public const string Confirmed = "stage-wise-1";
    public bool IsConfirmed => Calculation == Confirmed;
    public IReadOnlyList<RegisterDay> Register { get; init; } = [];
    public IReadOnlyList<StageDefectRow> StageDefects { get; init; } = [];
    public IReadOnlyList<VolumeRow> Volumes { get; init; } = [];
    /// <summary>The old Defect Summary sheet: shown for reference only, never counted.</summary>
    public IReadOnlyList<DefectSummaryRow> DefectSummary { get; init; } = [];
    public IReadOnlyList<ReworkRow> Rework { get; init; } = [];
    public IReadOnlyList<WipRow> Wip { get; init; } = [];
    public LeakTracker? Leak { get; init; }
}

/// <summary>One production day of the plant's register sheet. A null value is "not in the register" (never 0).</summary>
public sealed record RegisterDay
{
    public DateOnly Date { get; init; }
    public int? GdcProduction { get; init; }
    public int? WarmUp { get; init; }
    public int? CastingDefects { get; init; }
    public int? MachineSetting { get; init; }
    public int? CrRegister { get; init; }
    public int? MachiningProduction { get; init; }
    public int? MrRegister { get; init; }
    /// <summary>CRAM found at machining ("Machine shop CRAM").</summary>
    public int? CramMachining { get; init; }
    public int? CramPt { get; init; }
    public int? CramFinal { get; init; }
    /// <summary>The plant's own daily overall rejection %, as a fraction (0.064 = 6.4%).</summary>
    public decimal? OverallRegister { get; init; }
    /// <summary>The plant confirmed there was no casting that day (Sunday or holiday working). GdcProduction must be 0.</summary>
    public bool NoCastingConfirmed { get; init; }
    /// <summary>R127: castings were counted, but at least one count has no number. The period then has no plant rate, as in the management report.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CastingCountWithoutNumber { get; init; }
    public string Sheet { get; init; } = "Daily";
}

public sealed record StageDefectRow
{
    public DateOnly Date { get; init; }
    public string? Model { get; init; }
    public string Stage { get; init; } = "";
    public string Defect { get; init; } = "";
    public string DefectClass { get; init; } = "";
    public int Quantity { get; init; }
    public string Sheet { get; init; } = "";
    /// <summary>A confirmed source or cause, when the plant recorded one (kept apart from the stage where it was found).</summary>
    public string? ConfirmedCause { get; init; }
    /// <summary>Lot, heat or wheel identifier: only this links a late reject to a casting batch.</summary>
    public string? Lot { get; init; }
}

public sealed record VolumeRow
{
    public DateOnly Date { get; init; }
    public string? Model { get; init; }
    public string Basis { get; init; } = "";
    public int Quantity { get; init; }
    public string Sheet { get; init; } = "";
}

public sealed record DefectSummaryRow
{
    public string Heading { get; init; } = "";
    public int Quantity { get; init; }
    public string Sheet { get; init; } = "Defect Sum";
}

public sealed record ReworkRow
{
    public DateOnly Date { get; init; }
    public string? Model { get; init; }
    public string Cause { get; init; } = "";
    public int Operations { get; init; }
    public string Sheet { get; init; } = "Rework";
    /// <summary>Optional: identifies the wheel (unlocks unique wheels and repeat attempts).</summary>
    public string? WheelId { get; init; }
    /// <summary>Optional: recovery result (null = pending / not recorded).</summary>
    public bool? Recovered { get; init; }
    public int? Attempt { get; init; }
    public int? Minutes { get; init; }
}

/// <summary>Cast-wheel stock awaiting machining, by model and day, on the plant's recorded stock basis.</summary>
public sealed record WipRow
{
    public DateOnly Date { get; init; }
    public string Model { get; init; } = "";
    public int? Opening { get; init; }
    public int? Cast { get; init; }
    public int? Transferred { get; init; }
    public int? Adjustments { get; init; }
    public int? ClosingReported { get; init; }
    public string? Status { get; init; }
    public string Sheet { get; init; } = "Casting WIP";
}

public sealed record LeakTracker
{
    public IReadOnlyList<string> Models { get; init; } = [];
    public IReadOnlyList<LeakConsolidateRow> Consolidate { get; init; } = [];
    public IReadOnlyList<LeakDailyRow> Daily { get; init; } = [];
    public IReadOnlyList<LeakCastByDieRow> CastByDie { get; init; } = [];
    public IReadOnlyList<LeakCastByDateRow> CastByDate { get; init; } = [];
    public IReadOnlyList<DieMachineRow> DieMachine { get; init; } = [];
    public IReadOnlyList<LeakTestDayRow> TestDays { get; init; } = [];
    public IReadOnlyList<LeakTestedRow> Tested { get; init; } = [];
}

/// <summary>Consolidate sheet: failures by model, die and ACTUAL casting date.</summary>
public sealed record LeakConsolidateRow { public string Model { get; init; } = ""; public string Die { get; init; } = ""; public DateOnly CastingDate { get; init; } public int Failures { get; init; } }
/// <summary>Daily leak-test sheet: failures found on a test date, by model, die and casting date.</summary>
public sealed record LeakDailyRow { public DateOnly TestDate { get; init; } public string Model { get; init; } = ""; public string Die { get; init; } = ""; public DateOnly CastingDate { get; init; } public int Failures { get; init; } public string Sheet { get; init; } = ""; }
/// <summary>Die matrix: wheels cast per die over the stated casting period.</summary>
public sealed record LeakCastByDieRow { public string Model { get; init; } = ""; public string Die { get; init; } = ""; public int Cast { get; init; } public DateOnly From { get; init; } public DateOnly To { get; init; } }
public sealed record LeakCastByDateRow { public string Model { get; init; } = ""; public DateOnly CastingDate { get; init; } public int Cast { get; init; } }
/// <summary>The GDC machine a die ran on, on a casting date, as recorded by the plant (never inferred).</summary>
public sealed record DieMachineRow { public string Model { get; init; } = ""; public string Die { get; init; } = ""; public DateOnly Date { get; init; } public string Machine { get; init; } = ""; }
/// <summary>Evidence of a leak-test run on a date ("Run" or "NotRun"); a date with no row has no record.</summary>
public sealed record LeakTestDayRow { public DateOnly TestDate { get; init; } public string? Model { get; init; } public string Status { get; init; } = ""; }
/// <summary>Wheels leak-tested from a casting cohort (wheels are tested once): unlocks the leak-test failure rate.</summary>
public sealed record LeakTestedRow { public string Model { get; init; } = ""; public DateOnly CastingFrom { get; init; } public DateOnly CastingTo { get; init; } public int Tested { get; init; } public DateOnly TestedThrough { get; init; } }

/// <summary>Request body of the administrator publish endpoint.</summary>
public sealed record AnalysisPublishRequest(AnalysisBundle? Bundle, bool DryRun = true, Guid? BasedOnRevision = null, bool ConfirmPeriodChange = false);

public sealed record AnalysisProblem(string Table, int? Row, string Message);

public sealed record AnalysisPublishResult(bool Published, Guid? Revision, DateOnly? PeriodFrom, DateOnly? PeriodTo, DateOnly? DataThrough,
    IReadOnlyDictionary<string, int> TableRows, IReadOnlyList<AnalysisProblem> Problems, Guid? CurrentRevision, string? CurrentPeriod);

/// <summary>Metadata of the visible dataset (present even for tables with zero rows).</summary>
public sealed record AnalysisDatasetInfoDto(Guid Revision, string Source, DateOnly PeriodFrom, DateOnly PeriodTo, DateOnly DataThrough, DateTime PublishedAtUtc,
    string? InventoryStatus, IReadOnlyDictionary<string, int> TableRows, IReadOnlyList<string> ShopCodes);
