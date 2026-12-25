using System.Text.Json;
using Quality.Core.Abstractions;
using Quality.Core.Services;

namespace Quality.Core.Analysis;

/// <summary>A published dataset as stored: the bundle plus its revision metadata.</summary>
public sealed record StoredAnalysisDataset(Guid Revision, AnalysisBundle Bundle, DateTime PublishedAtUtc, int PublishedBy, IReadOnlyDictionary<string, int> TableRows);

public enum PublishConflict { None, RevisionChanged, PeriodChanged }

/// <summary>Read-only store of analysis datasets: one current version per kind; publishing a new one is atomic.</summary>
public interface IAnalysisDatasetStore
{
    Task<StoredAnalysisDataset?> GetCurrentAsync(string kind, CancellationToken ct = default);
    /// <summary>
    /// Makes <paramref name="next"/> the current dataset in ONE transaction, under a publication lock, after re-reading the current one:
    /// refused when the current revision is not <paramref name="basedOn"/> (another editor published meanwhile) or when the period
    /// changes without <paramref name="confirmPeriodChange"/>. The previous version stays stored.
    /// </summary>
    Task<(PublishConflict Conflict, StoredAnalysisDataset? Current)> PublishAsync(string kind, StoredAnalysisDataset next, Guid? basedOn, bool confirmPeriodChange, CancellationToken ct = default);
}

public static class AnalysisJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    public static string Serialize(AnalysisBundle b) => JsonSerializer.Serialize(b, Options);
    public static AnalysisBundle Deserialize(string json) => JsonSerializer.Deserialize<AnalysisBundle>(json, Options)!;
}

/// <summary>Checks a whole bundle before anything becomes visible.</summary>
public static class AnalysisValidator
{
    public const int MaxRowsPerTable = 50_000, MaxQuantity = 10_000_000, MaxPeriodDays = 92;
    /// <summary>R128 (L17): the most that the quantities of one table may add up to. The screens add them as 32-bit numbers, and at most two tables together
    /// (the defects and the setting of the register), so that a dataset that was accepted can always be read.</summary>
    public const long MaxTotal = 1_000_000_000;

    private static IEnumerable<(string Table, long Total)> Totals(AnalysisBundle b)
    {
        static long N(int? v) => v is > 0 ? v.Value : 0;
        yield return ("register", b.Register.Where(r => r is not null).Sum(r => N(r.GdcProduction) + N(r.WarmUp) + N(r.CastingDefects) + N(r.MachineSetting) + N(r.CrRegister) + N(r.MachiningProduction) + N(r.MrRegister) + N(r.CramMachining) + N(r.CramPt) + N(r.CramFinal)));
        yield return ("stageDefects", b.StageDefects.Where(r => r is not null).Sum(r => N(r.Quantity)));
        yield return ("volumes", b.Volumes.Where(r => r is not null).Sum(r => N(r.Quantity)));
        yield return ("defectSummary", b.DefectSummary.Where(r => r is not null).Sum(r => N(r.Quantity)));
        yield return ("rework", b.Rework.Where(r => r is not null).Sum(r => N(r.Operations) + N(r.Minutes)));
        yield return ("wip", b.Wip.Where(r => r is not null).Sum(r => N(r.Opening) + N(r.Cast) + N(r.Transferred) + N(r.ClosingReported) + Math.Abs((long)(r.Adjustments ?? 0))));
        if (b.Leak is not { } t) yield break;
        yield return ("leak.consolidate", t.Consolidate.Where(r => r is not null).Sum(r => N(r.Failures)));
        yield return ("leak.daily", t.Daily.Where(r => r is not null).Sum(r => N(r.Failures)));
        yield return ("leak.castByDie", t.CastByDie.Where(r => r is not null).Sum(r => N(r.Cast)));
        yield return ("leak.castByDate", t.CastByDate.Where(r => r is not null).Sum(r => N(r.Cast)));
        yield return ("leak.tested", t.Tested.Where(r => r is not null).Sum(r => N(r.Tested)));
    }

    public static IReadOnlyDictionary<string, int> TableRows(AnalysisBundle b) => new Dictionary<string, int>
    {
        ["register"] = b.Register?.Count ?? 0, ["stageDefects"] = b.StageDefects?.Count ?? 0, ["volumes"] = b.Volumes?.Count ?? 0, ["defectSummary"] = b.DefectSummary?.Count ?? 0,
        ["rework"] = b.Rework?.Count ?? 0, ["wip"] = b.Wip?.Count ?? 0, ["leak.consolidate"] = b.Leak?.Consolidate?.Count ?? 0, ["leak.daily"] = b.Leak?.Daily?.Count ?? 0,
        ["leak.castByDie"] = b.Leak?.CastByDie?.Count ?? 0, ["leak.castByDate"] = b.Leak?.CastByDate?.Count ?? 0, ["leak.dieMachine"] = b.Leak?.DieMachine?.Count ?? 0,
        ["leak.testDays"] = b.Leak?.TestDays?.Count ?? 0, ["leak.tested"] = b.Leak?.Tested?.Count ?? 0,
    };

    public static List<AnalysisProblem> Validate(AnalysisBundle? b)
    {
        var p = new List<AnalysisProblem>();
        if (b is null) { p.Add(new("bundle", null, "No dataset in the request.")); return p; }
        void Bad(string table, int? row, string msg) { if (p.Count < 200) p.Add(new(table, row, msg)); }
        // Fable check: a table sent as null (instead of []) is a problem in the list, never a server error or a published hole.
        static bool Missing(object? o) => o is null;   // (a helper keeps the declared non-null types for the code below)
        var nulls = new List<string>();
        if (Missing(b.ShopCodes)) nulls.Add("shopCodes"); if (Missing(b.Register)) nulls.Add("register"); if (Missing(b.StageDefects)) nulls.Add("stageDefects");
        if (Missing(b.Volumes)) nulls.Add("volumes"); if (Missing(b.DefectSummary)) nulls.Add("defectSummary"); if (Missing(b.Rework)) nulls.Add("rework"); if (Missing(b.Wip)) nulls.Add("wip");
        if (b.Leak is { } lk)
        {
            if (Missing(lk.Models)) nulls.Add("leak.models"); if (Missing(lk.Consolidate)) nulls.Add("leak.consolidate"); if (Missing(lk.Daily)) nulls.Add("leak.daily");
            if (Missing(lk.CastByDie)) nulls.Add("leak.castByDie"); if (Missing(lk.CastByDate)) nulls.Add("leak.castByDate"); if (Missing(lk.DieMachine)) nulls.Add("leak.dieMachine");
            if (Missing(lk.TestDays)) nulls.Add("leak.testDays"); if (Missing(lk.Tested)) nulls.Add("leak.tested");
        }
        if (nulls.Count > 0) { foreach (var n in nulls) Bad(n, null, "Must be a list (use [] for a table with no rows)."); return p; }
        if (string.IsNullOrWhiteSpace(b.Source) || b.Source.Length > 200) Bad("bundle", null, "Source is required (at most 200 characters).");
        if (b.PeriodFrom == default || b.PeriodTo == default || b.PeriodFrom > b.PeriodTo) Bad("bundle", null, "Give periodFrom and periodTo, with periodFrom not after periodTo.");
        else if (b.PeriodTo.DayNumber - b.PeriodFrom.DayNumber + 1 > MaxPeriodDays) Bad("bundle", null, $"A dataset covers at most {MaxPeriodDays} days.");
        if (b.DataThrough < b.PeriodFrom || b.DataThrough > b.PeriodTo) Bad("bundle", null, "dataThrough must fall inside the period.");
        if (b.ShopCodes.Count == 0 || b.ShopCodes.Any(string.IsNullOrWhiteSpace)) Bad("bundle", null, "List the shop codes the workbook covers (shopCodes).");
        if (b.Calculation is not null && !b.IsConfirmed) Bad("bundle", null, $"calculation is \"{AnalysisBundle.Confirmed}\" or left out (the earlier workbook basis).");
        if (b.InventoryStatus is not null && b.InventoryStatus is not ("provisional" or "corrected")) Bad("bundle", null, "inventoryStatus is \"provisional\", \"corrected\" or omitted.");
        foreach (var (name, n) in TableRows(b)) if (n > MaxRowsPerTable) Bad(name, null, $"At most {MaxRowsPerTable:N0} rows.");
        foreach (var (name, total) in Totals(b)) if (total > MaxTotal) Bad(name, null, $"The quantities add up to {total:N0}. The most is {MaxTotal:N0}.");
        bool InPeriod(DateOnly d) => d >= b.PeriodFrom && d <= b.PeriodTo;
        void Qty(string t, int row, int? v, string field) { if (v is < 0 or > MaxQuantity) Bad(t, row, $"{field} must be 0 to {MaxQuantity:N0}."); }
        void Text(string t, int row, string? v, string field, bool required = true) { if ((required && string.IsNullOrWhiteSpace(v)) || v?.Length > 100) Bad(t, row, $"{field} is {(required ? "required, " : "")}at most 100 characters."); }

        var seen = new HashSet<DateOnly>();
        for (var i = 0; i < b.Register.Count; i++)
        {
            var r = b.Register[i]; var n = i + 1;
            if (r is null) { Bad("register", n, "Empty row."); continue; }
            if (!InPeriod(r.Date)) Bad("register", n, "Date outside the period.");
            if (!seen.Add(r.Date)) Bad("register", n, "The same date appears twice.");
            foreach (var (v, f) in new[] { (r.GdcProduction, "gdcProduction"), (r.WarmUp, "warmUp"), (r.CastingDefects, "castingDefects"), (r.MachineSetting, "machineSetting"),
                (r.CrRegister, "crRegister"), (r.MachiningProduction, "machiningProduction"), (r.MrRegister, "mrRegister"), (r.CramMachining, "cramMachining"), (r.CramPt, "cramPt"), (r.CramFinal, "cramFinal") }) Qty("register", n, v, f);
            if (r.OverallRegister is < 0 or > 1) Bad("register", n, "overallRegister is a fraction from 0 to 1.");
            if (r.NoCastingConfirmed && r.GdcProduction != 0) Bad("register", n, "A confirmed no-casting day has gdcProduction 0.");
            if (r.Date > b.DataThrough && InPeriod(r.Date)) Bad("register", n, "Date after dataThrough: the register covers days up to dataThrough.");
        }
        for (var i = 0; i < b.StageDefects.Count; i++)
        {
            var r = b.StageDefects[i]; var n = i + 1;
            if (r is null) { Bad("stageDefects", n, "Empty row."); continue; }
            if (!InPeriod(r.Date)) Bad("stageDefects", n, "Date outside the period.");
            if (!AnalysisStages.All.Contains(r.Stage)) Bad("stageDefects", n, $"Unknown stage '{r.Stage}' ({string.Join(", ", AnalysisStages.All)}).");
            if (!DefectClasses.All.Contains(r.DefectClass)) Bad("stageDefects", n, $"Unknown defectClass '{r.DefectClass}'.");
            if (r.DefectClass == DefectClasses.CastingDefect && !AnalysisStages.OnCasting(r.Stage)) Bad("stageDefects", n, "Casting defects are read from the GDC Stage sheet (stage GDC, or POSTOPS when found at Post Operations).");
            if (r.DefectClass == DefectClasses.Cram && AnalysisStages.OnCasting(r.Stage)) Bad("stageDefects", n, "CRAM rows are found after casting: at MACHINING, PT or FINAL.");
            // Fable check (r4): each class belongs to the sheet that records it (a misplaced class would land in the wrong figure).
            if (r.DefectClass == DefectClasses.MachiningDefect && r.Stage != AnalysisStages.Machining) Bad("stageDefects", n, "Machining defects (MR) are read from the Machining Stage sheet (stage MACHINING).");
            if (r.DefectClass == DefectClasses.WarmUp && r.Stage != AnalysisStages.Gdc) Bad("stageDefects", n, "Warm-up is read from the GDC Stage sheet (stage GDC).");
            Text("stageDefects", n, r.Defect, "defect"); Text("stageDefects", n, r.Sheet, "sheet"); Text("stageDefects", n, r.Model, "model", false);
            Qty("stageDefects", n, r.Quantity, "quantity");
        }
        var volSeen = new HashSet<(DateOnly, string, string)>();
        for (var i = 0; i < b.Volumes.Count; i++)
        {
            var r = b.Volumes[i]; var n = i + 1;
            if (r is null) { Bad("volumes", n, "Empty row."); continue; }
            if (!InPeriod(r.Date)) Bad("volumes", n, "Date outside the period.");
            if (!VolumeBases.All.Contains(r.Basis)) Bad("volumes", n, $"Unknown basis '{r.Basis}' ({string.Join(", ", VolumeBases.All)}).");
            Text("volumes", n, r.Model, "model", false); Text("volumes", n, r.Sheet, "sheet"); Qty("volumes", n, r.Quantity, "quantity");
            if (!volSeen.Add((r.Date, (r.Model ?? "").Trim().ToUpperInvariant(), r.Basis))) Bad("volumes", n, "The same date, model and basis appear twice.");
        }
        for (var i = 0; i < b.DefectSummary.Count; i++) { var r = b.DefectSummary[i]; if (r is null) { Bad("defectSummary", i + 1, "Empty row."); continue; } Text("defectSummary", i + 1, r.Heading, "heading"); Qty("defectSummary", i + 1, r.Quantity, "quantity"); }
        for (var i = 0; i < b.Rework.Count; i++)
        {
            var r = b.Rework[i]; var n = i + 1;
            if (r is null) { Bad("rework", n, "Empty row."); continue; }
            if (!InPeriod(r.Date)) Bad("rework", n, "Date outside the period.");
            Text("rework", n, r.Cause, "cause"); Text("rework", n, r.Model, "model", false); Qty("rework", n, r.Operations, "operations"); Qty("rework", n, r.Minutes, "minutes");
            if (r.Operations == 0) Bad("rework", n, "operations must be at least 1 (a row records rework that took place).");
            if (r.Attempt is < 1 or > 100) Bad("rework", n, "attempt is 1 to 100.");
        }
        var wipSeen = new HashSet<(DateOnly, string)>();
        for (var i = 0; i < b.Wip.Count; i++)
        {
            var r = b.Wip[i]; var n = i + 1;
            if (r is null) { Bad("wip", n, "Empty row."); continue; }
            if (!InPeriod(r.Date)) Bad("wip", n, "Date outside the period.");
            Text("wip", n, r.Model, "model");
            foreach (var (v, f) in new[] { (r.Opening, "opening"), (r.Cast, "cast"), (r.Transferred, "transferred"), (r.ClosingReported, "closingReported") }) Qty("wip", n, v, f);
            if (r.Adjustments is < -MaxQuantity or > MaxQuantity) Bad("wip", n, "adjustments out of range.");
            if (r.Status is not null and not ("provisional" or "corrected")) Bad("wip", n, "status is \"provisional\", \"corrected\" or omitted.");
            if (!wipSeen.Add((r.Date, (r.Model ?? "").Trim().ToUpperInvariant()))) Bad("wip", n, "The same date and model appear twice.");
        }
        if (b.Leak is { } t)
        {
            var earliest = b.PeriodFrom.AddDays(-62);
            bool InLeak(DateOnly d) => d >= earliest && d <= b.PeriodTo;
            for (var i = 0; i < t.Models.Count; i++) Text("leak.models", i + 1, t.Models[i], "model");
            for (var i = 0; i < t.Consolidate.Count; i++) { var r = t.Consolidate[i]; var n = i + 1; if (r is null) { Bad("leak.consolidate", n, "Empty row."); continue; } Text("leak.consolidate", n, r.Model, "model"); Text("leak.consolidate", n, r.Die, "die"); Qty("leak.consolidate", n, r.Failures, "failures"); if (r.CastingDate < earliest || r.CastingDate > b.PeriodTo) Bad("leak.consolidate", n, "Casting date outside the tracker's range."); }
            for (var i = 0; i < t.Daily.Count; i++)
            {
                var r = t.Daily[i]; var n = i + 1;
                if (r is null) { Bad("leak.daily", n, "Empty row."); continue; }
                Text("leak.daily", n, r.Model, "model"); Text("leak.daily", n, r.Die, "die"); Qty("leak.daily", n, r.Failures, "failures");
                if (!InPeriod(r.TestDate)) Bad("leak.daily", n, "Test date outside the period.");
                if (r.CastingDate > r.TestDate) Bad("leak.daily", n, "Casting date after the test date.");
                if (r.CastingDate < earliest) Bad("leak.daily", n, "Casting date more than 62 days before the period.");
            }
            for (var i = 0; i < t.CastByDie.Count; i++) { var r = t.CastByDie[i]; var n = i + 1; if (r is null) { Bad("leak.castByDie", n, "Empty row."); continue; } Text("leak.castByDie", n, r.Model, "model"); Text("leak.castByDie", n, r.Die, "die"); Qty("leak.castByDie", n, r.Cast, "cast"); if (r.From > r.To) Bad("leak.castByDie", n, "from after to."); if (!InLeak(r.From) || !InLeak(r.To)) Bad("leak.castByDie", n, "Period outside the tracker's range."); }
            if (t.CastByDie.Where(r => r is not null && r.Model is not null && r.Die is not null).GroupBy(r => (r.Model.Trim().ToUpperInvariant(), r.Die.Trim().ToUpperInvariant(), r.From, r.To)).Any(g => g.Count() > 1)) Bad("leak.castByDie", null, "A model, die and period appear twice.");
            for (var i = 0; i < t.CastByDate.Count; i++) { var r = t.CastByDate[i]; var n = i + 1; if (r is null) { Bad("leak.castByDate", n, "Empty row."); continue; } Text("leak.castByDate", n, r.Model, "model"); Qty("leak.castByDate", n, r.Cast, "cast"); if (!InLeak(r.CastingDate)) Bad("leak.castByDate", n, "Casting date outside the tracker's range."); }
            if (t.CastByDate.Where(r => r is not null && r.Model is not null).GroupBy(r => (r.Model.Trim().ToUpperInvariant(), r.CastingDate)).Any(g => g.Count() > 1)) Bad("leak.castByDate", null, "A model and casting date appear twice.");
            for (var i = 0; i < t.DieMachine.Count; i++) { var r = t.DieMachine[i]; var n = i + 1; if (r is null) { Bad("leak.dieMachine", n, "Empty row."); continue; } Text("leak.dieMachine", n, r.Model, "model"); Text("leak.dieMachine", n, r.Die, "die"); Text("leak.dieMachine", n, r.Machine, "machine"); if (!InLeak(r.Date)) Bad("leak.dieMachine", n, "Date outside the tracker's range."); }
            if (t.DieMachine.Where(r => r is not null && r.Model is not null && r.Die is not null).GroupBy(r => (r.Model.Trim().ToUpperInvariant(), r.Die.Trim().ToUpperInvariant(), r.Date)).Any(g => g.Count() > 1)) Bad("leak.dieMachine", null, "A die has two machines on one date.");
            for (var i = 0; i < t.TestDays.Count; i++) { var r = t.TestDays[i]; var n = i + 1; if (r is null) { Bad("leak.testDays", n, "Empty row."); continue; } if (r.Status is not ("Run" or "NotRun")) Bad("leak.testDays", n, "status is Run or NotRun."); if (!InPeriod(r.TestDate)) Bad("leak.testDays", n, "Test date outside the period."); }
            if (t.TestDays.Where(r => r is not null).GroupBy(r => (r.TestDate, M: r.Model?.Trim().ToUpperInvariant())).Any(g => g.Count() > 1)) Bad("leak.testDays", null, "A test date appears twice for the same model (or for all models): one record per date and scope.");
                        for (var i = 0; i < t.Tested.Count; i++) { var r = t.Tested[i]; var n = i + 1; if (r is null) { Bad("leak.tested", n, "Empty row."); continue; } Text("leak.tested", n, r.Model, "model"); Qty("leak.tested", n, r.Tested, "tested"); if (r.CastingFrom > r.CastingTo) Bad("leak.tested", n, "castingFrom after castingTo."); if (!InLeak(r.CastingFrom) || !InLeak(r.CastingTo) || r.TestedThrough < r.CastingFrom || r.TestedThrough > b.PeriodTo) Bad("leak.tested", n, "Dates outside the tracker's range."); }
        }
        return p;
    }
}

/// <summary>
/// Analysis screens (pilot). Supervisors assigned to every shop the dataset covers, and administrators; inspectors have no access.
/// The data is a workbook-derived dataset, isolated from live rejection entries.
/// </summary>
public sealed class AnalysisService
{
    public const string Kind = "workbook-month";
    private readonly IAnalysisDatasetStore _store; private readonly ShopAccessGuard _guard; private readonly TimeProvider _time; private readonly IShiftCalendarProvider? _calendar;
    public AnalysisService(IAnalysisDatasetStore store, ShopAccessGuard guard, TimeProvider time, IShiftCalendarProvider? calendar = null) => (_store, _guard, _time, _calendar) = (store, guard, time, calendar);

    private static ServiceError Forbidden(string msg) => new(ErrorKind.Forbidden, "forbidden", msg);

    /// <summary>The current dataset if the caller may see it.</summary>
    private async Task<(StoredAnalysisDataset? Ds, ServiceError? Error)> LoadAsync(CurrentUser user)
    {
        if (!user.IsSupervisor && !user.IsAdministrator) return (null, Forbidden("Analysis is available to supervisors and administrators."));
        var ds = await _store.GetCurrentAsync(Kind);
        if (ds is null) return (null, new ServiceError(ErrorKind.NotFound, "no_analysis_dataset", "No analysis dataset has been published yet. An administrator publishes one under Overview → Analysis data."));
        if (!user.IsAdministrator)
        {
            var mine = (await _guard.AccessibleShopsAsync(user)).Select(s => s.ShopCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var outside = ds.Bundle.ShopCodes.Where(c => !mine.Contains(c)).ToList();
            if (outside.Count > 0) return (null, Forbidden($"This analysis covers shops you are not assigned to ({string.Join(", ", outside)}). Ask an administrator."));
        }
        return (ds, null);
    }

    private static (DateOnly From, DateOnly To, ServiceError? Error) Range(StoredAnalysisDataset ds, DateOnly? from, DateOnly? to)
    {
        var f = from ?? ds.Bundle.PeriodFrom; var t = to ?? ds.Bundle.PeriodTo;
        if (f > t) return (f, t, new ServiceError(ErrorKind.Validation, "date_range_invalid", "The start date must not be after the end date."));
        if (f < ds.Bundle.PeriodFrom || t > ds.Bundle.PeriodTo)
            return (f, t, new ServiceError(ErrorKind.Validation, "outside_dataset", $"The dataset covers {ds.Bundle.PeriodFrom:yyyy-MM-dd} to {ds.Bundle.PeriodTo:yyyy-MM-dd}."));
        return (f, t, null);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public async Task<ServiceResult<AnalysisDatasetInfoDto>> InfoAsync(CurrentUser user)
    {
        var (ds, err) = await LoadAsync(user);
        if (err is not null) return ServiceResult<AnalysisDatasetInfoDto>.Fail(err);
        return ServiceResult<AnalysisDatasetInfoDto>.Ok(new AnalysisDatasetInfoDto(ds!.Revision, ds.Bundle.Source, ds.Bundle.PeriodFrom, ds.Bundle.PeriodTo, ds.Bundle.DataThrough,
            ds.PublishedAtUtc, ds.Bundle.InventoryStatus, ds.TableRows, ds.Bundle.ShopCodes));
    }

    public async Task<ServiceResult<ModelDefectDto>> ModelDefectAsync(CurrentUser user, DateOnly? from, DateOnly? to, string? stage, string? model, string? mode)
    {
        var (ds, err) = await LoadAsync(user); if (err is not null) return ServiceResult<ModelDefectDto>.Fail(err);
        var (f, t, rerr) = Range(ds!, from, to); if (rerr is not null) return ServiceResult<ModelDefectDto>.Fail(rerr);
        stage = Clean(stage)?.ToUpperInvariant();
        if (stage is not null && !AnalysisStages.All.Contains(stage)) return ServiceResult<ModelDefectDto>.Fail(ErrorKind.Validation, "stage_invalid", "Unknown stage.");
        return ServiceResult<ModelDefectDto>.Ok(AnalysisCalculator.ModelDefect(ds!, f, t, stage, Clean(model), mode == "rate" ? "rate" : "count"));
    }

    public async Task<ServiceResult<AirLeakageDto>> AirLeakageAsync(CurrentUser user, string? model, DateOnly? from, DateOnly? to, string? die = null)
    {
        var (ds, err) = await LoadAsync(user); if (err is not null) return ServiceResult<AirLeakageDto>.Fail(err);
        if (ds!.Bundle.Leak is null) return ServiceResult<AirLeakageDto>.Fail(ErrorKind.NotFound, "no_leak_tracker", "This dataset has no air-leakage tracker. Publish one with the die matrix, Consolidate and daily leak-test sheets.");
        var (f, t, rerr) = Range(ds, from, to); if (rerr is not null) return ServiceResult<AirLeakageDto>.Fail(rerr);
        // Fable check: an unknown model or die is an error, not a silent switch to another one.
        var models = ds.Bundle.Leak.Models.Count > 0 ? ds.Bundle.Leak.Models : ds.Bundle.Leak.Daily.Select(r => r.Model).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (Clean(model) is string m && !models.Any(x => string.Equals(x.Trim(), m, StringComparison.OrdinalIgnoreCase)))
            return ServiceResult<AirLeakageDto>.Fail(ErrorKind.Validation, "model_unknown", $"The tracker has no model '{m}'. Choose one of: {string.Join(", ", models)}.");
        var r = AnalysisCalculator.AirLeakage(ds, Clean(model), f, t, Clean(die));
        if (Clean(die) is string dd && r.Die is null) return ServiceResult<AirLeakageDto>.Fail(ErrorKind.Validation, "die_unknown", $"The tracker has no die '{dd}' for {r.Model}.");
        return ServiceResult<AirLeakageDto>.Ok(r);
    }

    public async Task<ServiceResult<ReconciliationDto>> ReconciliationAsync(CurrentUser user, DateOnly? date, string? shift)
    {
        var (ds, err) = await LoadAsync(user); if (err is not null) return ServiceResult<ReconciliationDto>.Fail(err);
        var d = date ?? ds!.Bundle.DataThrough;
        var (_, _, rerr) = Range(ds!, d, d); if (rerr is not null) return ServiceResult<ReconciliationDto>.Fail(rerr);
        var sh = Clean(shift);
        if (sh is { Length: > 10 } || (sh is not null && _calendar is not null && !(await _calendar.GetAsync()).IsKnownShift(sh)))
            return ServiceResult<ReconciliationDto>.Fail(ErrorKind.Validation, "shift_invalid", "Unknown shift.");
        return ServiceResult<ReconciliationDto>.Ok(AnalysisCalculator.Reconciliation(ds!, d, sh));
    }

    public async Task<ServiceResult<CastingLossDto>> CastingLossAsync(CurrentUser user, DateOnly? from, DateOnly? to)
    {
        var (ds, err) = await LoadAsync(user); if (err is not null) return ServiceResult<CastingLossDto>.Fail(err);
        // The Overview's own range may extend beyond the dataset: the card shows the overlap, and says so.
        var f = from is null || from < ds!.Bundle.PeriodFrom ? ds!.Bundle.PeriodFrom : from.Value;
        var t = to is null || to > ds.Bundle.PeriodTo ? ds.Bundle.PeriodTo : to.Value;
        if (f > t) return ServiceResult<CastingLossDto>.Fail(ErrorKind.Validation, "outside_dataset", $"The dataset covers {ds.Bundle.PeriodFrom:yyyy-MM-dd} to {ds.Bundle.PeriodTo:yyyy-MM-dd}.");
        return ServiceResult<CastingLossDto>.Ok(AnalysisCalculator.CastingLoss(ds, f, t));
    }

    public async Task<ServiceResult<ReworkDto>> ReworkAsync(CurrentUser user, DateOnly? from, DateOnly? to, string? cause)
    {
        var (ds, err) = await LoadAsync(user); if (err is not null) return ServiceResult<ReworkDto>.Fail(err);
        var (f, t, rerr) = Range(ds!, from, to); if (rerr is not null) return ServiceResult<ReworkDto>.Fail(rerr);
        return ServiceResult<ReworkDto>.Ok(AnalysisCalculator.Rework(ds!, f, t, Clean(cause)));
    }

    public async Task<ServiceResult<WipDto>> WipAsync(CurrentUser user, DateOnly? from, DateOnly? to, string? model)
    {
        var (ds, err) = await LoadAsync(user); if (err is not null) return ServiceResult<WipDto>.Fail(err);
        var (f, t, rerr) = Range(ds!, from, to); if (rerr is not null) return ServiceResult<WipDto>.Fail(rerr);
        return ServiceResult<WipDto>.Ok(AnalysisCalculator.Wip(ds!, f, t, Clean(model)));
    }

    /// <summary>Validate (dry run, the default) or publish a dataset. Administrators only. All-or-nothing.</summary>
    public async Task<ServiceResult<AnalysisPublishResult>> PublishAsync(CurrentUser user, AnalysisPublishRequest? req)
    {
        if (!user.IsAdministrator) return ServiceResult<AnalysisPublishResult>.Fail(ErrorKind.Forbidden, "forbidden", "Administrator access is required.");
        var b = req?.Bundle;
        var problems = AnalysisValidator.Validate(b);
        // Fable check: a shop code that is not a shop would hide the dataset from every supervisor.
        if (b?.ShopCodes is { } codes)
        {
            var known = (await _guard.AccessibleShopsAsync(user)).Select(s => s.ShopCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var c in codes.Where(c => !string.IsNullOrWhiteSpace(c) && !known.Contains(c.Trim()))) problems.Add(new("bundle", null, $"Unknown shop code '{c}'."));
        }
        var current = await _store.GetCurrentAsync(Kind);
        string? Period(StoredAnalysisDataset? c) => c is null ? null : $"{c.Bundle.PeriodFrom:yyyy-MM-dd}..{c.Bundle.PeriodTo:yyyy-MM-dd}";
        var rows = b is null ? new Dictionary<string, int>() : AnalysisValidator.TableRows(b);
        if (problems.Count > 0 || req!.DryRun)
            return ServiceResult<AnalysisPublishResult>.Ok(new AnalysisPublishResult(false, null, b?.PeriodFrom, b?.PeriodTo, b?.DataThrough, rows, problems, current?.Revision, Period(current)));
        var next = new StoredAnalysisDataset(Guid.NewGuid(), b!, _time.GetUtcNow().UtcDateTime, user.Id, rows);
        var (conflict, now) = await _store.PublishAsync(Kind, next, req.BasedOnRevision, req.ConfirmPeriodChange);
        return conflict switch
        {
            PublishConflict.RevisionChanged => ServiceResult<AnalysisPublishResult>.Fail(ErrorKind.Conflict, "revision_changed",
                $"Another dataset was published since you checked this one (now {now?.Revision.ToString()[..8] ?? "none"}). Nothing was changed: check the file again."),
            PublishConflict.PeriodChanged => ServiceResult<AnalysisPublishResult>.Fail(ErrorKind.Conflict, "period_changed",
                $"The visible dataset covers {Period(now)}; this one covers {b!.PeriodFrom:yyyy-MM-dd}..{b.PeriodTo:yyyy-MM-dd}. Confirm the period change to publish it."),
            _ => ServiceResult<AnalysisPublishResult>.Ok(new AnalysisPublishResult(true, next.Revision, b!.PeriodFrom, b.PeriodTo, b.DataThrough, rows, [], next.Revision, Period(next))),
        };
    }
}
