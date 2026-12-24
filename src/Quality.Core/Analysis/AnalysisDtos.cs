namespace Quality.Core.Analysis;

// Output of the analysis screens. Rates are FRACTIONS (0.012 = 1.2%); "per 100" values are already per 100.
// Every screen carries its source, reporting period and data-through date, and names the fields it is missing.

public sealed record AnalysisHeaderDto(string Source, Guid Revision, DateOnly PeriodFrom, DateOnly PeriodTo, DateOnly DataThrough,
    DateTime PublishedAtUtc, DateOnly From, DateOnly To, string? InventoryStatus, IReadOnlyList<string> Missing, IReadOnlyList<string> Notes,
    string? Calculation = null);

// ---------------- Model & Defect ----------------
/// <summary>R125: PeriodRate is every reject of the row over every counted wheel of the period, as the management report rates it. Given only for a
/// register month whose rate leaves rejects out, so the two percentages can be read together.</summary>
public sealed record ModelDefectRowDto(string? Model, string Stage, string StageLabel, string Defect, int Rejected, double ShareOfRejects,
    long? Denominator, string DenominatorBasis, string DenominatorLabel, double? Rate, string RateLabel, string? RateUnavailable, bool LowVolume,
    string? ConfirmedCause, int RateNumerator, int ExcludedFromRate, double? PeriodRate = null, long? PeriodDenominator = null);
public sealed record ModelTotalDto(string? Model, int Rejected, double ShareOfRejects, IReadOnlyDictionary<string, int> ByStage, long? Cast, long? MachiningPieces,
    int GdcRejected, double? GdcRate, int LaterRejected, double? LaterPerMachiningPiece, int GdcInRate = 0, int LaterInRate = 0, bool GdcLowVolume = false, bool LaterLowVolume = false,
    string? GdcRateNote = null, string? LaterRateNote = null, int PostOpsRejected = 0, double? PostOpsRate = null, int PostOpsInRate = 0, string? PostOpsRateNote = null, long? PostOpsCast = null);
public sealed record SummaryCheckDto(string Sheet, string Heading, int SummaryQuantity, int GdcStageQuantity, int WarmUpTotal, bool EqualsWarmUp, string Explanation);
public sealed record ModelDefectDto(AnalysisHeaderDto Header, string Mode, string? Stage, string? Model, int TotalRejects, int ExcludedWarmUp, int ExcludedSetting,
    IReadOnlyList<ModelDefectRowDto> Rows, IReadOnlyList<ModelTotalDto> Models, IReadOnlyList<SummaryCheckDto> SummaryChecks, IReadOnlyList<string> AvailableModels,
    int LowVolumeThreshold, DateOnly? StageSheetsFrom, DateOnly? StageSheetsTo);

// ---------------- Air leakage ----------------
public sealed record LeakDieDto(string Die, int? CastCohort, string CastNote, int FailuresTestPeriod, int FailuresCohort, double? Per100, double ShareOfCohortFailures,
    IReadOnlyList<string> Machines, string Attribution);
public sealed record LeakCastingDateDto(DateOnly Date, int? Cast, int Failures, double? Per100, string Status);
public sealed record LeakTestDayDto(DateOnly Date, string Status, int Failures);
public sealed record LeakMachineDto(string Machine, int Failures, IReadOnlyList<string> Dies, string Kind);
public sealed record LeakMismatchDto(string Model, string Die, DateOnly CastingDate, int Consolidate, int Daily, int Difference);
public sealed record LeakSuppressedDto(string Model, string Die, IReadOnlyList<DateOnly> Dates, IReadOnlyList<string> Machines, string Reason);
public sealed record LeakReconciliationDto(int KeysCompared, int KeysMatched, IReadOnlyList<LeakMismatchDto> Mismatches,
    IReadOnlyList<string> DieTotalsBalancedButDatesDiffer, IReadOnlyList<LeakSuppressedDto> Suppressed, bool Verified);
public sealed record LeakCastComparisonDto(string Model, int? ByDie, string ByDiePeriod, int? ByDate, int? Difference, string Note);
public sealed record LeakLagDto(int KnownFailures, double? MedianDays, int? P90Days, IReadOnlyList<LeakLagBucketDto> Buckets);
public sealed record LeakLagBucketDto(string Label, int Failures);
public sealed record LeakAttributionDto(int CohortFailures, int Assigned, int UnknownMachine, int Suppressed, double? Coverage);
public sealed record LeakTestPeriodDto(int Failures, int CastBeforePeriod, int CastInCohort, int CastOtherwise);
public sealed record AirLeakageDto(AnalysisHeaderDto Header, IReadOnlyList<string> Models, string? Model, string? Die, IReadOnlyList<string> AllDies, DateOnly CohortFrom, DateOnly CohortTo, DateOnly? LastTestDate,
    int ProvisionalDays, string MeasureLabel, int CohortFailures, int? CohortCast, double? CohortPer100, DateOnly? RateCastFrom, DateOnly? RateCastTo, double UntestedShareOfDieCast,
    double? LeakTestRate, string LeakTestRateNote,
    LeakTestPeriodDto TestPeriod, IReadOnlyList<LeakDieDto> Dies, IReadOnlyList<LeakCastingDateDto> CastingDates, IReadOnlyList<LeakTestDayDto> TestDays,
    LeakLagDto Lag, IReadOnlyList<LeakMachineDto> Machines, LeakAttributionDto Attribution, IReadOnlyList<LeakCastComparisonDto> CastComparison,
    LeakReconciliationDto Reconciliation, double? AllDiesPer100 = null, int? AllDiesCast = null, int? AllDiesFailures = null, bool AllDiesComplete = true,
    IReadOnlyList<string>? AllDiesMissing = null, int FailuresNotInRate = 0);

// ---------------- Daily reconciliation ----------------
public sealed record ReconContributorDto(string Sheet, DateOnly Date, string? Model, string Item, int Quantity);
public sealed record ReconRowDto(string Key, string Measure, decimal? Register, decimal? Calculated, decimal? Difference, string Status, string Explanation,
    string RegisterSource, string CalculatedSource, IReadOnlyList<ReconContributorDto> Contributors, bool IsRate);
public sealed record ReconDayDto(DateOnly Date, string Status, string Label, int? GdcProduction, int Rejects, double? DisplayRate, string Tone);
public sealed record ReconPeriodDto(DateOnly From, DateOnly To, long CastingRejects, long MachiningRejects, long Cram, long GdcProduction, double? OverallRate,
    int DaysWithRegister, int NoCastingDays, int NoCastingRejects, IReadOnlyList<DateOnly> AwaitingRegister, IReadOnlyList<ReconDayDto> Days, int UnresolvedCrDays,
    int MissingCountRejects, IReadOnlyList<DateOnly> MissingCountDays, IReadOnlyList<DateOnly> MissingRejectionDays, long MissingRejectionDaysGdc,
    IReadOnlyList<DateOnly>? UnconfirmedZeroDays = null, int UnconfirmedZeroRejects = 0);
public sealed record ReconciliationDto(AnalysisHeaderDto Header, DateOnly Date, string? Shift, string ShiftNote, string DayStatus, string DayLabel,
    IReadOnlyList<ReconRowDto> Rows, ReconPeriodDto Period);

// ---------------- Casting loss ----------------
public sealed record CastingLossDayDto(DateOnly Date, int? GdcProduction, int? WarmUp, int? CastingDefects, int? Setting, int? Cr, int? CrRegister, string Rule,
    double? WarmUpShare, bool OverWarmUpTarget, bool NoCasting);
public sealed record CastingLossDto(AnalysisHeaderDto Header, int WarmUp, int CastingDefects, int Setting, int Cr, int CrRegister, int SettingAdded,
    int UnresolvedDays, long GdcProduction, double? CrRate, double? OverallRate, double OverallTarget, int WarmUpTarget, int DaysOverWarmUpTarget,
    IReadOnlyList<CastingLossDayDto> Days, int UnresolvedAdjustment, int CrInRate, IReadOnlyList<DateOnly> MissingCountDays, long OverallRejectsInRate,
    long OverallGdcInRate, IReadOnlyList<DateOnly> MissingRejectionDays, long CrGdcInRate = 0, IReadOnlyList<DateOnly>? MissingCrDays = null,
    IReadOnlyList<DateOnly>? UnconfirmedZeroDays = null, IReadOnlyList<DateOnly>? PartsUnknownDays = null, int PostOps = 0,
    long PlantRejects = 0, long PlantProduction = 0, double? PlantRate = null, double? PlantCrRate = null);   // R127: every reject over all casting production, as the management report

// ---------------- Rework ----------------
public sealed record ReworkCauseDto(string Cause, int Operations, double Share);
public sealed record ReworkDateDto(DateOnly Date, int Operations, IReadOnlyDictionary<string, int> ByCause);
public sealed record ReworkModelDto(string Model, int Operations);
public sealed record ReworkMeasureDto(string Name, bool Available, double? Value, string Detail);
public sealed record ReworkDto(AnalysisHeaderDto Header, string? Cause, int TotalOperations, long? MachiningPieces, string MachiningPiecesSource, double? OperationsPer100,
    IReadOnlyList<ReworkCauseDto> Causes, IReadOnlyList<ReworkDateDto> ByDate, IReadOnlyList<ReworkModelDto> ByModel, int OperationsWithoutModel,
    IReadOnlyList<ReworkMeasureDto> Measures, IReadOnlyList<string> AllCauses, int OperationsInRate = 0, int OperationsExcluded = 0);

// ---------------- Casting WIP & late detection ----------------
public sealed record WipStockDto(DateOnly Date, string Model, int? Opening, int? Cast, int? Transferred, int? Adjustments, int? ClosingReported, int? ClosingCalculated,
    int? Unexplained, string Status, string Note, bool AdjustmentAssumed = false);
public sealed record LateDetectionDto(DateOnly Date, string? Model, string Stage, string Defect, int Quantity, string Link);
public sealed record WipDto(AnalysisHeaderDto Header, bool StockAvailable, string StockNote, IReadOnlyList<WipStockDto> Stock, bool LateAvailable, string LateNote,
    IReadOnlyList<LateDetectionDto> Late, IReadOnlyDictionary<string, int> LateByStage, IReadOnlyList<string> AvailableModels);
