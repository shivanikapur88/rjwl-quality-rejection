using System.Globalization;

namespace Quality.Core.Analysis;

/// <summary>
/// The shared definitions of the analysis screens. Pure functions of a validated bundle: the overview card, the drill-downs and
/// the reconciliation all call these, so one measure has one definition. Rules:
/// <list type="bullet">
/// <item>Casting defects come from the GDC Stage sheet; the old summary sheet is reference only (plant answer, 30 Nov 2026).</item>
/// <item>A denominator is used only at its recorded level; a missing denominator gives no rate (never 0%).</item>
/// <item>CR = warm-up + casting defects + machine setting, with the exact-match rule for register days (setting added only when the
///   register equals warm-up + casting defects; kept when it equals base + setting; otherwise unresolved, original shown).
///   R127: that is the basis of the earlier workbooks. A dataset on the plant's stage-wise calculation (<see cref="AnalysisBundle.Confirmed"/>)
///   has CR = warm-up + casting defects, Post Operations included, and setting never enters it.</item>
/// <item>The period overall rate is (CR + MR + CRAM) ÷ GDC production summed over the period, never an average of daily rates.</item>
/// <item>Difference = calculated − register.</item>
/// </list>
/// </summary>
public static class AnalysisCalculator
{
    public const int LowVolumeThreshold = 100;
    public const int WarmUpTarget = 60;
    public const double OverallTarget = 0.05;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static string D(DateOnly d) => d.ToString("d MMM", Inv);
    private static string N(long n) => n.ToString("N0", Inv);
    private static bool In(DateOnly d, DateOnly from, DateOnly to) => d >= from && d <= to;
    private static bool Same(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    public static AnalysisHeaderDto Header(StoredAnalysisDataset ds, DateOnly from, DateOnly to, IReadOnlyList<string> missing, IReadOnlyList<string> notes) =>
        new(ds.Bundle.Source, ds.Revision, ds.Bundle.PeriodFrom, ds.Bundle.PeriodTo, ds.Bundle.DataThrough, ds.PublishedAtUtc, from, to, ds.Bundle.InventoryStatus, missing, notes, ds.Bundle.Calculation);

    // =================================================================================================================
    // Model & Defect
    // =================================================================================================================
    public static ModelDefectDto ModelDefect(StoredAnalysisDataset ds, DateOnly from, DateOnly to, string? stage, string? model, string mode)
    {
        var b = ds.Bundle;
        var inRange = b.StageDefects.Where(r => In(r.Date, from, to)).ToList();
        var excludedWarm = inRange.Where(r => r.DefectClass == DefectClasses.WarmUp).Sum(r => r.Quantity);
        var excludedSetting = inRange.Where(r => r.DefectClass == DefectClasses.MachineSetting).Sum(r => r.Quantity);
        var defects = inRange.Where(r => r.DefectClass != DefectClasses.WarmUp && r.DefectClass != DefectClasses.MachineSetting).ToList();
        var models = defects.Select(r => r.Model).Concat(b.Volumes.Where(v => In(v.Date, from, to)).Select(v => v.Model))
            .Where(m => m is not null).Select(m => m!).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.Ordinal).ToList();
        if (stage is not null) defects = defects.Where(r => r.Stage == stage).ToList();
        var modelFiltered = model is null ? defects : defects.Where(r => Same(r.Model, model)).ToList();
        var total = modelFiltered.Sum(r => r.Quantity);

        var vols = b.Volumes.Where(v => In(v.Date, from, to) && v.Model is not null).ToList();
        long? Vol(string? m, string basis)
        {
            if (m is null) return null;
            var rows = vols.Where(v => v.Basis == basis && Same(v.Model, m)).ToList();
            return rows.Count == 0 ? null : rows.Sum(v => (long)v.Quantity);
        }
        // Astra, PR #13: numerator and denominator cover the same dates. Rejects on a date with no recorded quantity for that model and
        // basis are left out of the rate and counted as excluded (shown beside it).
        // Astra, PR #14: ... and the stage sheet covers them (its span): a date the sheet says nothing about is never a clean day.
        // Fable check (r4): a sheet is one stage AND class (the Machining Stage sheet and the Machine shop CRAM sheet are two sheets),
        // as in the day resolution; a date is comparable only inside the span of every sheet the rejects come from.
        var defectRows = b.StageDefects.Where(x => x.DefectClass != DefectClasses.WarmUp && x.DefectClass != DefectClasses.MachineSetting).ToList();
        var spans = defectRows.GroupBy(x => (x.Stage, x.DefectClass)).ToDictionary(g => g.Key, g => (Lo: g.Min(x => x.Date), Hi: g.Max(x => x.Date)));
        // R123: a month published from the register says for every day which figures are recorded, a zero included. Its days are covered by
        // those figures, not by the first and last reject: one PT reject in a month is a rate over the month, not over one day.
        var recorded = RegisterDays(b);
        bool Covers1((string Stage, string Class) k, DateOnly d) => recorded is null ? spans.TryGetValue(k, out var sp) && d >= sp.Lo && d <= sp.Hi
            : recorded.TryGetValue(d, out var day) && Recorded(day, k.Stage, k.Class) is not null;
        bool CoveredBy(IEnumerable<(string Stage, string Class)> keys, DateOnly d) { var any = false; foreach (var k in keys) { any = true; if (!Covers1(k, d)) return false; } return any; }
        HashSet<DateOnly> Dates(string? m, string basis, Func<DateOnly, bool> covered) => m is null ? [] : vols.Where(v => v.Basis == basis && Same(v.Model, m) && covered(v.Date)).Select(v => v.Date).ToHashSet();
        long VolOn(string m, string basis, HashSet<DateOnly> dates) => vols.Where(v => v.Basis == basis && Same(v.Model, m) && dates.Contains(v.Date)).Sum(v => (long)v.Quantity);
        var keysInView = spans.Keys.Where(k => stage is null || k.Stage == stage).ToList();
        var gdcKeys = keysInView.Where(k => k.Stage == AnalysisStages.Gdc).ToList(); var poKeys = keysInView.Where(k => k.Stage == AnalysisStages.PostOps).ToList();
        var laterKeys = keysInView.Where(k => !AnalysisStages.OnCasting(k.Stage)).ToList();
        (long? Denominator, string Basis, string Label, string RateLabel, string? Unavailable) DenominatorFor(string? m, string st)
        {
            if (m is null) return (null, "", "—", "—", "Model not recorded on these rows: no denominator.");
            switch (st)
            {
                case AnalysisStages.Gdc or AnalysisStages.PostOps:
                {
                    var v = Vol(m, VolumeBases.Cast);
                    return (v, VolumeBases.Cast, VolumeBases.Label(VolumeBases.Cast), "Rejects ÷ wheels cast",
                        v is null ? "No wheels-cast count for this model in the period." : v == 0 ? "No wheels cast in the period." : null);
                }
                case AnalysisStages.Machining:
                {
                    var v = Vol(m, VolumeBases.MachiningProcessed);
                    return (v, VolumeBases.MachiningProcessed, VolumeBases.Label(VolumeBases.MachiningProcessed), "Rejects ÷ machining pieces",
                        v is null ? "No machining count for this model in the period." : v == 0 ? "No machining pieces in the period." : null);
                }
                default:
                {
                    var own = st == AnalysisStages.Pt ? VolumeBases.PtTested : VolumeBases.FinalInspected;
                    var v = Vol(m, own);
                    if (v is not null) return (v, own, VolumeBases.Label(own), st == AnalysisStages.Pt ? "PT inspection rate (rejects ÷ wheels PT-tested)" : "Rejects ÷ wheels final-inspected",
                        v == 0 ? "None tested in the period." : null);
                    var mv = Vol(m, VolumeBases.MachiningProcessed);
                    return (mv, VolumeBases.MachiningProcessed, VolumeBases.Label(VolumeBases.MachiningProcessed),
                        "Rejects per machining piece (not a " + (st == AnalysisStages.Pt ? "PT" : "final") + " inspection rate)",
                        mv is null ? "Neither a tested quantity nor a machining count for this model." : mv == 0 ? "No machining pieces in the period." : null);
                }
            }
        }

        var rows = modelFiltered.GroupBy(r => (Model: r.Model?.Trim(), r.Stage, Defect: r.Defect.Trim()), new KeyComparer())
            .Select(g =>
            {
                var qty = g.Sum(r => r.Quantity);
                var (total0, basis, label, rateLabel, unavailable) = DenominatorFor(g.Key.Model, g.Key.Stage);
                var keys = g.Select(r => (r.Stage, r.DefectClass)).Distinct().ToList();
                var dates = total0 is null ? [] : Dates(g.Key.Model, basis, d => CoveredBy(keys, d));
                long? den = total0 is null ? null : dates.Count == 0 ? null : VolOn(g.Key.Model!, basis, dates);
                if (total0 is not null && dates.Count == 0) unavailable = $"No comparable dates: the {AnalysisStages.Label(g.Key.Stage)} sheet and the {label} counts share no dates.";
                else if (den == 0) unavailable = $"No {label} on the comparable dates.";
                var covered = den is null ? 0 : g.Where(r => dates.Contains(r.Date)).Sum(r => r.Quantity);
                // Fable check (r4): every reject on a date without a count is no evidence of a clean 0% (never ranked as 0).
                if (den is > 0 && covered == 0 && qty > 0) { den = null; unavailable = $"All {N(qty)} rejects are on dates without a {label} count."; }
                double? rate = den is > 0 ? (double)covered / den.Value : null;
                // R125: the management report counts these rejects on their detection day, over the same wheels. Neither rule changes; both figures are given.
                var apart = recorded is not null && rate is not null && covered < qty && total0 is > 0;
                var causes = g.Select(r => r.ConfirmedCause).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
                return new ModelDefectRowDto(g.Key.Model, g.Key.Stage, AnalysisStages.Label(g.Key.Stage), g.Key.Defect, qty, total > 0 ? (double)qty / total : 0,
                    den, basis, label, rate, rateLabel, rate is null ? unavailable : null, den is > 0 and < LowVolumeThreshold, causes.Count == 0 ? null : string.Join("; ", causes),
                    rate is null ? 0 : covered, rate is null ? 0 : qty - covered,
                    apart ? (double)qty / total0!.Value : null, apart ? total0 : null);
            }).ToList();
        rows = mode == "rate"
            ? rows.OrderBy(r => r.Rate is null).ThenByDescending(r => r.Rate ?? 0).ThenByDescending(r => r.Rejected).ThenBy(r => r.Model, StringComparer.Ordinal).ThenBy(r => r.Defect, StringComparer.Ordinal).ToList()
            : rows.OrderByDescending(r => r.Rejected).ThenBy(r => r.Model, StringComparer.Ordinal).ThenBy(r => r.Stage, StringComparer.Ordinal).ThenBy(r => r.Defect, StringComparer.Ordinal).ToList();

        var modelTotals = defects.GroupBy(r => r.Model?.Trim(), StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var byStage = g.GroupBy(r => r.Stage).ToDictionary(x => x.Key, x => x.Sum(r => r.Quantity));
            var castDates = Dates(g.Key, VolumeBases.Cast, d => CoveredBy(gdcKeys, d)); var machDates = Dates(g.Key, VolumeBases.MachiningProcessed, d => CoveredBy(laterKeys, d));
            long? cast = g.Key is null || Vol(g.Key, VolumeBases.Cast) is null || castDates.Count == 0 ? null : VolOn(g.Key, VolumeBases.Cast, castDates);
            long? mach = g.Key is null || Vol(g.Key, VolumeBases.MachiningProcessed) is null || machDates.Count == 0 ? null : VolOn(g.Key, VolumeBases.MachiningProcessed, machDates);
            var gdc = byStage.GetValueOrDefault(AnalysisStages.Gdc); var later = g.Where(r => !AnalysisStages.OnCasting(r.Stage)).Sum(r => r.Quantity);
            var gdcCovered = g.Where(r => r.Stage == AnalysisStages.Gdc && castDates.Contains(r.Date)).Sum(r => r.Quantity);
            var laterCovered = g.Where(r => !AnalysisStages.OnCasting(r.Stage) && machDates.Contains(r.Date)).Sum(r => r.Quantity);
            // R125: Post Operations is rated on wheels cast too, in a column of its own
            var po = byStage.GetValueOrDefault(AnalysisStages.PostOps); var poDates = Dates(g.Key, VolumeBases.Cast, d => CoveredBy(poKeys, d));
            var poCovered = g.Where(r => r.Stage == AnalysisStages.PostOps && poDates.Contains(r.Date)).Sum(r => r.Quantity);
            long? poCast = g.Key is null || Vol(g.Key, VolumeBases.Cast) is null || poDates.Count == 0 ? null : VolOn(g.Key, VolumeBases.Cast, poDates);
            var poRate = po > 0 && poCovered > 0 && poCast is > 0 ? (double)poCovered / poCast.Value : (double?)null;
            var all = defects.Sum(r => r.Quantity);
            // Fable check: with a stage filter, a column outside it has no rate (never a false 0%).
            var gdcIn = stage is null || stage == AnalysisStages.Gdc; var laterIn = stage is null || !AnalysisStages.OnCasting(stage);
            // Fable check (r4): no rate when every reject of the column falls on dates without a count.
            var gdcRate = gdcIn && cast is > 0 && !(gdcCovered == 0 && gdc > 0) ? (double)gdcCovered / cast.Value : (double?)null;
            var laterRate = laterIn && mach is > 0 && !(laterCovered == 0 && later > 0) ? (double)laterCovered / mach.Value : (double?)null;
            // Fable re-check (r4): each column says why it has no rate, and how many rejects its rate leaves out.
            string? Why(bool inView, long? den, long? total, int covered, int rejected, int dateCount) => !inView ? "not in this filter"
                : total is null ? "no count" : dateCount == 0 ? "no comparable dates" : covered == 0 && rejected > 0 ? "all on dates without a count" : den is null or 0 ? "no count" : null;
            return new ModelTotalDto(g.Key, g.Sum(r => r.Quantity), all > 0 ? (double)g.Sum(r => r.Quantity) / all : 0, byStage, cast, mach,
                gdc, gdcRate, later, laterRate, gdcCovered, laterCovered,
                cast is > 0 and < LowVolumeThreshold, mach is > 0 and < LowVolumeThreshold,
                gdcRate is null ? Why(gdcIn, cast, g.Key is null ? null : Vol(g.Key, VolumeBases.Cast), gdcCovered, gdc, castDates.Count) : null,
                laterRate is null ? Why(laterIn, mach, g.Key is null ? null : Vol(g.Key, VolumeBases.MachiningProcessed), laterCovered, later, machDates.Count) : null,
                po, poRate, poRate is null ? 0 : poCovered, po > 0 && poRate is null ? Why(true, poCast, g.Key is null ? null : Vol(g.Key, VolumeBases.Cast), poCovered, po, poDates.Count) : null, poRate is null ? null : poCast);
        }).OrderByDescending(m => m.Rejected).ThenBy(m => m.Model, StringComparer.Ordinal).ToList();

        // The old Defect Summary sheet is checked against GDC Stage and the warm-up total, never counted.
        var periodWarm = b.StageDefects.Where(r => r.DefectClass == DefectClasses.WarmUp).Sum(r => r.Quantity);
        var checks = b.DefectSummary.Select(s =>
        {
            var gdc = b.StageDefects.Where(r => AnalysisStages.OnCasting(r.Stage) && r.DefectClass == DefectClasses.CastingDefect && Same(r.Defect, s.Heading)).Sum(r => r.Quantity);
            var eqWarm = s.Quantity == periodWarm && periodWarm > 0;
            var expl = s.Quantity == gdc ? "Agrees with GDC Stage."
                : eqWarm ? $"Differs from GDC Stage ({N(gdc)}) and equals the warm-up total: this heading reads the warm-up column. Counts use GDC Stage."
                : $"Differs from GDC Stage ({N(gdc)}). Counts use GDC Stage.";
            return new SummaryCheckDto(s.Sheet, s.Heading, s.Quantity, gdc, periodWarm, eqWarm, expl);
        }).Where(c => c.SummaryQuantity != c.GdcStageQuantity).ToList();

        var missing = new List<string>();
        var noModel = modelFiltered.Where(r => r.Model is null).Sum(r => r.Quantity);
        if (noModel > 0) missing.Add($"Model not recorded for {N(noModel)} rejects (shown as \"Model not recorded\"; no rate).");
        if (!vols.Any(v => v.Basis == VolumeBases.PtTested)) missing.Add("PT-tested quantity: not in the source, so a PT inspection rate is unavailable. PT rejects are shown per machining piece, labelled.");
        if (!vols.Any(v => v.Basis == VolumeBases.FinalInspected)) missing.Add("Final-inspected quantity: not in the source. Final rejects are shown per machining piece, labelled.");
        if (!defects.Any(r => r.ConfirmedCause is not null)) missing.Add("Confirmed source or cause: not recorded. The stage is where a defect was FOUND.");
        var notes = new List<string> { "Live app entries record shop, machine, stage and phenomenon, not model: this screen reads the workbook dataset." };
        DateOnly? sFrom = b.StageDefects.Count == 0 ? null : b.StageDefects.Min(r => r.Date), sTo = b.StageDefects.Count == 0 ? null : b.StageDefects.Max(r => r.Date);
        if (excludedWarm > 0 || excludedSetting > 0) notes.Add(b.IsConfirmed ? $"Rejection percentages here use days with recorded production. Warm-up ({N(excludedWarm)}) is shown apart and is part of the official CR. Setting is no rejection{(excludedSetting > 0 ? $" ({N(excludedSetting)} wheels)" : "")}."
            : $"Warm-up ({N(excludedWarm)}) and machine setting ({N(excludedSetting)}) are casting losses, not defects: see Casting loss on Overview"
            + (sTo > b.DataThrough ? $" (stage sheets run to {D(sTo!.Value)}; the register, and so the Casting loss card, to {D(b.DataThrough)})." : "."));
        return new ModelDefectDto(Header(ds, from, to, missing, notes), mode, stage, model, total, excludedWarm, excludedSetting, rows, modelTotals, checks, models, LowVolumeThreshold, sFrom, sTo);
    }

    private sealed class KeyComparer : IEqualityComparer<(string? Model, string Stage, string Defect)>
    {
        public bool Equals((string? Model, string Stage, string Defect) x, (string? Model, string Stage, string Defect) y) =>
            Same(x.Model, y.Model) && x.Stage == y.Stage && Same(x.Defect, y.Defect);
        public int GetHashCode((string? Model, string Stage, string Defect) k) =>
            HashCode.Combine(k.Model?.ToUpperInvariant(), k.Stage, k.Defect.ToUpperInvariant());
    }

    // =================================================================================================================
    // Air leakage by die and casting date
    // =================================================================================================================
    public static AirLeakageDto AirLeakage(StoredAnalysisDataset ds, string? model, DateOnly? cohortFrom, DateOnly? cohortTo, string? die = null)
    {
        var b = ds.Bundle; var t = b.Leak!;
        var models = t.Models.Count > 0 ? t.Models.ToList()
            : t.Daily.Select(r => r.Model).Concat(t.CastByDate.Select(r => r.Model)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.Ordinal).ToList();
        model = models.FirstOrDefault(m => Same(m, model)) ?? models.FirstOrDefault();
        var cf = cohortFrom ?? b.PeriodFrom; var ct = cohortTo ?? b.PeriodTo;
        var modelDaily = t.Daily.Where(r => Same(r.Model, model)).ToList();
        var allDies = t.CastByDie.Where(r => Same(r.Model, model)).Select(r => r.Die).Concat(modelDaily.Select(r => r.Die))
            .Concat(t.Consolidate.Where(r => Same(r.Model, model)).Select(r => r.Die)).Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.Ordinal).ToList();
        die = allDies.FirstOrDefault(x => Same(x, die));   // Fable check: a die drill-down (casting dates and machines of that die)
        var daily = die is null ? modelDaily : modelDaily.Where(r => Same(r.Die, die)).ToList();
        // Astra, PR #14: test EVIDENCE on a date is a recorded failure of this model, or a recorded run that applies to it (a model's own
        // record overrides an all-models record). "NotRun" is never evidence; a date with both a run/failure and "NotRun" is flagged.
        string? RunStatus(DateOnly d) => (t.TestDays.FirstOrDefault(x => x.TestDate == d && x.Model is not null && Same(x.Model, model))
            ?? t.TestDays.FirstOrDefault(x => x.TestDate == d && x.Model is null))?.Status;
        var failDates = modelDaily.Where(r => r.Failures > 0).Select(r => r.TestDate).ToHashSet();
        var logDates = t.TestDays.Where(x => x.Model is null || Same(x.Model, model)).Select(x => x.TestDate).Distinct().ToList();
        var runDates = logDates.Where(d => RunStatus(d) == "Run").ToHashSet();
        // Fable check (r4): a conflict is a failure on a date the applicable record says "not run", or "run" and "not run" in the SAME
        // scope (the model's own records, or the all-models records). A model's own record overriding an all-models one is no conflict.
        bool Both(DateOnly d, Func<LeakTestDayRow, bool> scope) => t.TestDays.Any(x => x.TestDate == d && scope(x) && x.Status == "Run") && t.TestDays.Any(x => x.TestDate == d && scope(x) && x.Status == "NotRun");
        var conflicts = logDates.Where(d => failDates.Contains(d) && RunStatus(d) == "NotRun"
            || Both(d, x => x.Model is not null && Same(x.Model, model)) || Both(d, x => x.Model is null)).OrderBy(d => d).ToList();
        var evidenceDays = failDates.Concat(runDates).ToHashSet();
        DateOnly? lastTest = evidenceDays.Count == 0 ? null : evidenceDays.Max();

        // ---- reconciliation: Consolidate vs the daily sheets on model + die + actual casting date (all models) ----
        // Fable check (r3): the tracker check shown is the selected model's (another model's conflict is not this model's warning).
        var rec = Reconcile(t with { Consolidate = t.Consolidate.Where(r => Same(r.Model, model)).ToList(), Daily = t.Daily.Where(r => Same(r.Model, model)).ToList(),
            DieMachine = t.DieMachine.Where(r => Same(r.Model, model)).ToList() });
        var suppressed = rec.Suppressed.Where(s => Same(s.Model, model)).Select(s => s.Die).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // ---- lag from casting to test (cohort failures with both dates) ----
        var cohortRows = daily.Where(r => In(r.CastingDate, cf, ct)).ToList();
        // Fable check (r4): the lag and the follow-up window are the MODEL's (a die drill-down uses the same dates as the model view).
        var lags = modelDaily.Where(r => In(r.CastingDate, cf, ct)).Select(r => (Lag: r.TestDate.DayNumber - r.CastingDate.DayNumber, r.Failures)).Where(x => x.Lag >= 0).OrderBy(x => x.Lag).ToList();
        var known = lags.Sum(x => x.Failures);
        int? Pct(double p) { if (known == 0) return null; var acc = 0; foreach (var (lag, f) in lags) { acc += f; if (acc >= p * known) return lag; } return lags[^1].Lag; }
        var p90 = Pct(0.9); var median = Pct(0.5);
        // Astra, PR #14: the follow-up window is the measured 90% lag itself (0 = same day); only without any measured lag is a
        // 3-day window assumed, and that is stated.
        var provisionalDays = p90 ?? 3;
        var buckets = Enumerable.Range(0, 11).Select(i => new LeakLagBucketDto(i + (i == 1 ? " day" : " days"), lags.Where(x => x.Lag == i).Sum(x => x.Failures)))
            .Append(new LeakLagBucketDto("11+ days", lags.Where(x => x.Lag > 10).Sum(x => x.Failures))).ToList();

        // ---- cohort numerator: failures from wheels cast in the cohort, found by the last test date ----
        var cutoff = lastTest ?? ct;
        var cohortFound = cohortRows.Where(r => r.TestDate <= cutoff).ToList();
        var cohortFailures = cohortFound.Sum(r => r.Failures);
        // Fable check: the headline uses wheels cast by date over the cohort's casting dates UP TO the last test date (later wheels cannot
        // have been tested), so untested wheels never dilute it; it works for any cohort the by-date counts cover.
        var rateTo = lastTest is null || lastTest > ct ? ct : lastTest.Value;
        var measure = $"Known failures per 100 wheels cast, cast {D(cf)}–{D(rateTo)}, tests through {(lastTest is null ? "—" : D(lastTest.Value))}";

        // ---- casting dates ----
        var castByDate = t.CastByDate.Where(r => Same(r.Model, model)).GroupBy(r => r.CastingDate).ToDictionary(g => g.Key, g => g.Sum(r => r.Cast));
        // Astra, PR #13: a casting date counts as tested only with test EVIDENCE for this model inside its follow-up window
        // [casting date, + the 90% lag]: a recorded test run, or failures of this model found on a test date in that window.
        bool Evidence(DateOnly d) { for (var x = d; x <= d.AddDays(provisionalDays) && (lastTest is null || x <= lastTest); x = x.AddDays(1)) if (evidenceDays.Contains(x)) return true; return false; }
        var dates = new List<LeakCastingDateDto>();
        for (var d = cf; d <= ct; d = d.AddDays(1))
        {
            var cast = castByDate.TryGetValue(d, out var c) ? c : (int?)null;
            var f = cohortFound.Where(r => r.CastingDate == d).Sum(r => r.Failures);
            string status;
            if (cast is null) status = f > 0 ? "NoCastRecord" : "NoCastingRecord";
            else if (cast == 0) status = "NoCasting";
            else if (lastTest is null || d > lastTest) status = "AwaitingTests";
            else if (!Evidence(d)) status = "NoTestEvidence";
            else if (provisionalDays > 0 && d > lastTest.Value.AddDays(-provisionalDays)) status = "Provisional";
            else status = "Covered";
            double? per100 = die is null && cast is > 0 && status is "Covered" or "Provisional" ? 100.0 * f / cast.Value : null;   // per die: no per-date cast count
            dates.Add(new LeakCastingDateDto(d, cast, f, per100, status));
        }

        // ---- test days: a failure-only tracker cannot show that every wheel passed ----
        var testDays = new List<LeakTestDayDto>();
        for (var d = b.PeriodFrom; d <= b.PeriodTo; d = d.AddDays(1))
        {
            var f = daily.Where(r => r.TestDate == d).Sum(r => r.Failures);
            var fm = modelDaily.Where(r => r.TestDate == d).Sum(r => r.Failures);   // a test day is a model's (another die's failure shows the test ran)
            var run = RunStatus(d);
            var status = conflicts.Contains(d) ? "Conflict" : lastTest is null || d > lastTest ? "AfterLastTest" : fm > 0 ? (f > 0 || die is null ? "FailuresRecorded" : "RunNoFailures") : run == "Run" ? "RunNoFailures" : run == "NotRun" ? "NotRun" : "NoRecord";
            testDays.Add(new LeakTestDayDto(d, status, f));
        }

        // ---- dies ----
        var dieNames = die is null ? allDies : [die];
        var dieMachine = t.DieMachine.Where(r => Same(r.Model, model) && (die is null || Same(r.Die, die))).ToList();
        // Fable check (r4): the die matrix counts every wheel of the cohort, also those cast on dates WITHOUT test evidence (awaiting
        // tests or no evidence). Their share is stated; with half or more of the cohort untested, die rates (and the dies reference)
        // are withheld (a die would read cleaner than it is).
        var untestedCast = dates.Where(x => x.Cast is > 0 && x.Status is "AwaitingTests" or "NoTestEvidence").Sum(x => x.Cast!.Value);
        var cohortCastAll = dates.Where(x => x.Cast is > 0).Sum(x => x.Cast!.Value);
        var untestedShare = cohortCastAll > 0 ? (double)untestedCast / cohortCastAll : 0;
        var anyEvidence = dates.Any(x => x.Status is "Covered" or "Provisional");
        var dieRates = anyEvidence && untestedShare < 0.5;
        var dies = dieNames.Select(die =>
        {
            var rows = t.CastByDie.Where(r => Same(r.Model, model) && Same(r.Die, die)).ToList();
            var match = rows.FirstOrDefault(r => r.From == cf && r.To == ct);
            var note = match is not null ? $"Wheels cast {D(cf)}–{D(ct)} (die matrix)" + (untestedShare > 0 ? $"; {untestedShare:P0} cast on dates without test evidence (understated)" : "")
                : rows.Count > 0 ? $"Die matrix covers {D(rows[0].From)}–{D(rows[0].To)}, not the selected cohort: counts only"
                : "No wheels-cast count for this die: counts only";
            var fc = cohortFound.Where(r => Same(r.Die, die)).Sum(r => r.Failures);
            var ftp = daily.Where(r => Same(r.Die, die) && In(r.TestDate, b.PeriodFrom, b.PeriodTo)).Sum(r => r.Failures);
            var machines = dieMachine.Where(r => Same(r.Die, die) && In(r.Date, cf, ct)).Select(r => r.Machine).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.Ordinal).ToList();
            var attribution = suppressed.Contains(die) ? "Suppressed: tracker conflict" : machines.Count == 0 ? "No machine recorded" : "Recorded";
            // Fable check (r3): without test evidence for any casting date of the cohort, a die has no rate (never a perfect 0).
            if (!anyEvidence && match is not null) note = "No test evidence for this cohort yet: no rate";
            else if (!dieRates && match is not null) note = $"{untestedShare:P0} of the cohort cast on dates without test evidence: no die rate";
            return new LeakDieDto(die, match?.Cast, note, ftp, fc, dieRates && match is { Cast: > 0 } ? 100.0 * fc / match.Cast : null,
                cohortFailures > 0 ? (double)fc / cohortFailures : 0, machines, attribution);
        }).OrderBy(x => x.Per100 is null).ThenByDescending(x => x.Per100 ?? 0).ThenByDescending(x => x.FailuresCohort).ThenBy(x => x.Die, StringComparer.Ordinal).ToList();

        // ---- machines (counts only: machine-level production is not in the source) ----
        var machineCounts = new Dictionary<string, (int F, HashSet<string> Dies, string Kind)>(StringComparer.OrdinalIgnoreCase);
        void Add(string key, string die, int f, string kind)
        {
            if (!machineCounts.TryGetValue(key, out var v)) v = (0, new HashSet<string>(StringComparer.OrdinalIgnoreCase), kind);
            v.Dies.Add(die); machineCounts[key] = (v.F + f, v.Dies, v.Kind);
        }
        int assigned = 0, unknown = 0, supp = 0;
        foreach (var r in cohortFound)
        {
            if (suppressed.Contains(r.Die)) { Add("Attribution suppressed (tracker conflict)", r.Die, r.Failures, "suppressed"); supp += r.Failures; continue; }
            var m = dieMachine.FirstOrDefault(x => Same(x.Die, r.Die) && x.Date == r.CastingDate);
            if (m is null) { Add("Unknown machine", r.Die, r.Failures, "unknown"); unknown += r.Failures; }
            else { Add(m.Machine, r.Die, r.Failures, "machine"); assigned += r.Failures; }
        }
        var machinesOut = machineCounts.Select(kv => new LeakMachineDto(kv.Key, kv.Value.F, kv.Value.Dies.OrderBy(x => x, StringComparer.Ordinal).ToList(), kv.Value.Kind))
            .OrderBy(m => m.Kind == "machine" ? 0 : 1).ThenByDescending(m => m.Failures).ThenBy(m => m.Machine, StringComparer.Ordinal).ToList();

        // ---- wheels cast by die vs by casting date ----
        var comparison = models.Select(m =>
        {
            var byDieRows = t.CastByDie.Where(r => Same(r.Model, m)).ToList();
            var periods = byDieRows.Select(r => $"{D(r.From)}–{D(r.To)}").Distinct().ToList();
            int? byDie = byDieRows.Count == 0 ? null : byDieRows.Sum(r => r.Cast);
            var dateRows = t.CastByDate.Where(r => Same(r.Model, m) && (byDieRows.Count == 0 ? In(r.CastingDate, cf, ct) : byDieRows.Any(x => In(r.CastingDate, x.From, x.To)))).ToList();
            int? byDate = dateRows.Count == 0 ? null : dateRows.Sum(r => r.Cast);
            int? diff = byDie is not null && byDate is not null ? byDate - byDie : null;
            var note = diff is null ? "One of the two counts is missing." : diff == 0 ? "The two counts agree." : "The counts differ: each is used only for its own view (dies or casting dates). Kept for reconciliation.";
            return new LeakCastComparisonDto(m, byDie, periods.Count == 0 ? "—" : string.Join(", ", periods), byDate, diff, note);
        }).ToList();

        // ---- whole-cohort rate and the leak-test failure rate (only with a tested count for the same population) ----
        // Astra, PR #13: the headline covers only casting dates with test evidence (Tested or Provisional): failures from those dates ÷
        // wheels cast on those dates. No evidence at all: no rate.
        var evidenced = dates.Where(x => x.Status is "Covered" or "Provisional").Select(x => x.Date).ToHashSet();
        var rateDates = castByDate.Where(kv => evidenced.Contains(kv.Key)).ToList();
        int? cohortCast;
        if (die is null) cohortCast = rateDates.Count > 0 ? rateDates.Sum(kv => kv.Value) : null;
        else { var m = t.CastByDie.FirstOrDefault(r => Same(r.Model, model) && Same(r.Die, die) && r.From == cf && r.To == ct); cohortCast = dieRates ? m?.Cast : null; }
        var rateFailures = die is null ? cohortFound.Where(r => evidenced.Contains(r.CastingDate)).Sum(r => r.Failures) : cohortFailures;
        if (die is null && rateDates.Count > 0) rateTo = rateDates.Max(kv => kv.Key);
        measure = lastTest is null ? "Known failures per 100 wheels cast: no test evidence for this model yet"
            : $"Known failures per 100 wheels cast, casting dates with test evidence {D(cf)}–{D(rateTo)}, tests through {D(lastTest.Value)}";
        var tested = t.Tested.FirstOrDefault(r => Same(r.Model, model) && r.CastingFrom == cf && r.CastingTo == ct);
        double? testRate = null; string testNote;
        if (die is not null)
            testNote = $"Leak-test failure rate for die {die} unavailable: the tested count is recorded for the model, not the die (the model's rate is on the model view).";
        else if (tested is { Tested: > 0 })
        {
            var f = cohortRows.Where(r => r.TestDate <= tested.TestedThrough).Sum(r => r.Failures);
            testRate = (double)f / tested.Tested;
            testNote = $"Leak-test failure rate: {N(f)} failures ÷ {N(tested.Tested)} wheels tested (each wheel tested once), tests through {D(tested.TestedThrough)}.";
        }
        else testNote = "Leak-test failure rate unavailable: the number of wheels tested from this cohort is not in the source.";

        // Fable check (r3): the model on the dies' own basis (die matrix, same cohort), so the die bars have a comparable reference.
        // Astra, PR #14: the reference uses the same population on both sides: failures of dies WITH a matching die-matrix count ÷ their
        // wheels cast. It is "all dies" only when every die with cohort failures has that count; otherwise it is labelled partial.
        var matrix = t.CastByDie.Where(r => Same(r.Model, model) && r.From == cf && r.To == ct).ToList();
        var matrixDies = matrix.Select(r => r.Die.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var failingDies = cohortFound.Where(r => r.Failures > 0).Select(r => r.Die.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var allDiesComplete = failingDies.All(matrixDies.Contains);
        int? allDiesCast = die is null && dieRates && matrix.Count > 0 ? matrix.Sum(r => r.Cast) : null;
        int? allDiesFailures = allDiesCast is null ? null : cohortFound.Where(r => matrixDies.Contains(r.Die.Trim())).Sum(r => r.Failures);
        double? allDiesPer100 = allDiesCast is > 0 ? 100.0 * allDiesFailures!.Value / allDiesCast.Value : null;
        var allDiesMissing = failingDies.Where(x => !matrixDies.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var tpRows = daily.Where(r => In(r.TestDate, b.PeriodFrom, b.PeriodTo)).ToList();
        var testPeriod = new LeakTestPeriodDto(tpRows.Sum(r => r.Failures), tpRows.Where(r => r.CastingDate < b.PeriodFrom).Sum(r => r.Failures),
            tpRows.Where(r => In(r.CastingDate, cf, ct)).Sum(r => r.Failures), tpRows.Where(r => r.CastingDate >= b.PeriodFrom && !In(r.CastingDate, cf, ct)).Sum(r => r.Failures));

        var missing = new List<string>();
        if (tested is null) missing.Add("Wheels leak-tested per cohort: not in the source (needed for a leak-test failure rate).");
        if (!t.TestDays.Any()) missing.Add("Test-run log: not in the source. Days without failures cannot be shown as tested.");
        if (unknown > 0) missing.Add($"Machine for the die on the casting date: not recorded for {N(unknown)} failures (Unknown machine).");
        missing.Add("Machine-level production: not in the source, so machines show failure counts only (for investigation, not a ranking).");
        var notes = new List<string>
        {
            provisionalDays == 0 ? "90% of known failures are found the same day they are cast: no casting date is provisional."
                : $"Casting dates within {provisionalDays} day{(provisionalDays == 1 ? "" : "s")} of the last test are provisional (90% of failures are found within that lag); later dates await tests.",
        };
        if (conflicts.Count > 0) missing.Add($"Test log contradicts itself on {string.Join(", ", conflicts.Select(D))} (not run, but a run or failure is recorded): check the log.");
        if (p90 is null) notes.Add("No failure has both dates yet: a 3-day follow-up window is assumed.");
        if (!rec.Verified) notes.Add("The tracker's Consolidate sheet and daily sheets disagree on some casting dates: see Reconciliation. Affected machine attribution is suppressed.");
        if (die is not null) notes.Add($"Die {die}: casting dates show failure counts only (wheels cast per die per date are not recorded); its rate uses the die matrix.");
        if (die is not null) measure = lastTest is null ? $"Known failures per 100 wheels cast on die {die}: no test evidence for this model yet"
            : $"Known failures per 100 wheels cast on die {die}, cast {D(cf)}–{D(ct)} (die matrix), tests through {D(lastTest.Value)}";
        return new AirLeakageDto(Header(ds, cf, ct, missing, notes), models, model, die, allDies, cf, ct, lastTest, provisionalDays, measure, rateFailures, cohortCast,
            cohortCast is > 0 ? 100.0 * rateFailures / cohortCast.Value : null, die is null && rateDates.Count > 0 ? rateDates.Min(kv => kv.Key) : null, die is null && rateDates.Count > 0 ? rateTo : null, untestedShare,
            testRate, testNote, testPeriod, dies, dates, testDays,
            new LeakLagDto(known, median, p90, buckets), machinesOut, new LeakAttributionDto(cohortFailures, assigned, unknown, supp, cohortFailures > 0 ? (double)assigned / cohortFailures : null),
            comparison, rec, allDiesPer100, allDiesCast, allDiesFailures, allDiesComplete, allDiesMissing,
            die is null ? cohortFailures - rateFailures : 0);
    }

    /// <summary>
    /// Compares the Consolidate sheet with the daily sheets on the union of (model, die, actual casting date). A die whose totals agree
    /// can still have failures on the wrong dates; when those dates had the die on different machines (or on no recorded machine), the
    /// die's machine attribution is suppressed until the plant resolves it. Unaffected dies stay available.
    /// </summary>
    public static LeakReconciliationDto Reconcile(LeakTracker t)
    {
        static string K(string s) => s.Trim().ToUpperInvariant();
        var cons = t.Consolidate.GroupBy(r => (M: K(r.Model), Die: K(r.Die), r.CastingDate)).ToDictionary(g => g.Key, g => (Model: g.First().Model, Die: g.First().Die, F: g.Sum(r => r.Failures)));
        var day = t.Daily.GroupBy(r => (M: K(r.Model), Die: K(r.Die), r.CastingDate)).ToDictionary(g => g.Key, g => (Model: g.First().Model, Die: g.First().Die, F: g.Sum(r => r.Failures)));
        var keys = cons.Keys.Union(day.Keys).ToList();
        var mismatches = new List<LeakMismatchDto>();
        foreach (var k in keys.OrderBy(k => k.M, StringComparer.Ordinal).ThenBy(k => k.Die, StringComparer.Ordinal).ThenBy(k => k.CastingDate))
        {
            var c = cons.TryGetValue(k, out var cv) ? cv.F : 0; var d = day.TryGetValue(k, out var dv) ? dv.F : 0;
            if (c != d) mismatches.Add(new LeakMismatchDto(cv.Model ?? dv.Model, cv.Die ?? dv.Die, k.CastingDate, c, d, d - c));
        }
        var balanced = new List<string>(); var suppressed = new List<LeakSuppressedDto>();
        foreach (var g in mismatches.GroupBy(m => (M: K(m.Model), Die: K(m.Die))))
        {
            var first = g.First();
            var consTotal = t.Consolidate.Where(r => K(r.Model) == g.Key.M && K(r.Die) == g.Key.Die).Sum(r => r.Failures);
            var dayTotal = t.Daily.Where(r => K(r.Model) == g.Key.M && K(r.Die) == g.Key.Die).Sum(r => r.Failures);
            if (consTotal == dayTotal) balanced.Add($"{first.Model} die {first.Die}: totals agree ({consTotal}) but casting dates differ");
            var dates = g.Select(m => m.CastingDate).OrderBy(d => d).ToList();
            var machines = dates.Select(d => t.DieMachine.FirstOrDefault(x => K(x.Model) == g.Key.M && K(x.Die) == g.Key.Die && x.Date == d)?.Machine).ToList();
            var named = machines.Where(m => m is not null).Select(m => m!).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.Ordinal).ToList();
            if (named.Count > 1 || machines.Any(m => m is null))
                suppressed.Add(new LeakSuppressedDto(first.Model, first.Die, dates, named, named.Count > 1
                    ? $"Failures differ between casting dates when the die ran on {string.Join(" and ", named)}: machine attribution withheld until resolved."
                    : "Failures differ on a casting date with no recorded machine: machine attribution withheld until resolved."));
        }
        return new LeakReconciliationDto(keys.Count, keys.Count - mismatches.Count, mismatches, balanced, suppressed, mismatches.Count == 0);
    }

    // =================================================================================================================
    // Casting loss (CR = warm-up + casting defects + machine setting)
    // =================================================================================================================
    public sealed record CrParts(int? WarmUp, int? CastingDefects, int? Setting, int? Cr, int? Register, string Rule);

    /// <summary>
    /// Astra, PR #14: every component of a register day is resolved ONCE, with whether it is known, and every screen (Casting loss,
    /// Daily Reconciliation, the period rate) reads this resolution. A component is known from the register, or from its own stage
    /// sheet when that sheet covers the date (a covered date with no rows is a recorded zero, A11). CRAM is known only when machining,
    /// PT and final are each known. Casting defects come from GDC Stage first (plant answer), the register figure is kept for comparison.
    /// </summary>
    public sealed record DayFigures(DateOnly Date, int? WarmUp, int? CastingDefects, int? Setting, int? Cr, string CrRule, int? CrRegister, int? Mr,
        int? CramMachining, int? CramPt, int? CramFinal, IReadOnlyList<string> Missing)
    {
        public int? Cram => CramMachining is int a && CramPt is int p && CramFinal is int f ? a + p + f : null;
        public int? Rejects => Cr is int c && Mr is int m && Cram is int x ? c + m + x : null;
        /// <summary>Rejects that ARE recorded (shown beside an incomplete day, never used in a rate).</summary>
        public int KnownRejects => (Cr ?? 0) + (Mr ?? 0) + (CramMachining ?? 0) + (CramPt ?? 0) + (CramFinal ?? 0);
        public bool Complete => Missing.Count == 0;
    }

    public static readonly Func<StageDefectRow, bool> WarmUpRows = x => x.DefectClass == DefectClasses.WarmUp;
    public static readonly Func<StageDefectRow, bool> CastingDefectRows = x => x.DefectClass == DefectClasses.CastingDefect;
    public static readonly Func<StageDefectRow, bool> SettingRows = x => x.DefectClass == DefectClasses.MachineSetting;
    public static readonly Func<StageDefectRow, bool> MrRows = x => x.DefectClass == DefectClasses.MachiningDefect;
    public static Func<StageDefectRow, bool> CramRows(string stage) => x => x.Stage == stage && x.DefectClass == DefectClasses.Cram;

    /// <summary>R123. The days of a dataset published from the register, by date; null for uploaded workbooks (their sheets list only rejects).</summary>
    private static Dictionary<DateOnly, RegisterDay>? RegisterDays(AnalysisBundle b) =>
        b.Register.Count > 0 && b.Register.All(r => r.Sheet == Register.RegisterAnalysis.RegisterSheet) && b.StageDefects.All(r => r.Sheet == Register.RegisterAnalysis.Stage)
            ? b.Register.ToDictionary(r => r.Date) : null;

    private static int? Recorded(RegisterDay r, string stage, string cls) => (stage, cls) switch
    {
        (AnalysisStages.Gdc or AnalysisStages.PostOps, DefectClasses.CastingDefect) => r.CastingDefects,
        (AnalysisStages.Machining, DefectClasses.MachiningDefect) => r.MrRegister,
        (AnalysisStages.Machining, DefectClasses.Cram) => r.CramMachining,
        (AnalysisStages.Pt, DefectClasses.Cram) => r.CramPt,
        (AnalysisStages.Final, DefectClasses.Cram) => r.CramFinal,
        _ => null,
    };

    /// <summary>A stage-sheet figure for a date: its rows that day, 0 on a covered date with no rows, unknown outside the sheet's span.</summary>
    public static int? SheetFigure(AnalysisBundle b, DateOnly d, Func<StageDefectRow, bool> kind)
    {
        var rows = b.StageDefects.Where(kind).ToList();
        if (rows.Count == 0) return null;
        var day = rows.Where(x => x.Date == d).ToList();
        if (day.Count > 0) return day.Sum(x => x.Quantity);
        return d >= rows.Min(x => x.Date) && d <= rows.Max(x => x.Date) ? 0 : null;
    }

    public static DayFigures Resolve(AnalysisBundle b, RegisterDay r)
    {
        var d = r.Date;
        var warm = r.WarmUp ?? SheetFigure(b, d, WarmUpRows);
        var defects = SheetFigure(b, d, CastingDefectRows) ?? r.CastingDefects;   // GDC Stage first, its covered zero included
        var setting = r.MachineSetting ?? SheetFigure(b, d, SettingRows);
        int? cr; string rule;
        // R127: on the stage-wise calculation setting is a deduction from machining. It never adds to CR, and a day without it is complete.
        if (b.IsConfirmed && warm is int cw && defects is int cd)
        {
            if (r.CrRegister is not int reg) { cr = cw + cd; rule = "NoRegister"; }
            else { cr = reg; rule = reg == cw + cd ? "Matches" : "Unresolved"; }
        }
        else if (!b.IsConfirmed && warm is int w && defects is int df && setting is int st)
        {
            var b0 = w + df;
            if (r.CrRegister is not int reg) { cr = b0 + st; rule = "NoRegister"; }
            else if (reg == b0 + st) { cr = reg; rule = st == 0 ? "Matches" : "AlreadyIncluded"; }
            else if (reg == b0) { cr = reg + st; rule = "SettingAdded"; }
            else { cr = reg; rule = "Unresolved"; }   // original register value kept and flagged
        }
        else if (r.CrRegister is int reg2) { cr = reg2; rule = "RegisterTotal"; }   // parts not all recorded: CR as recorded, parts unknown
        else { cr = null; rule = "Missing"; }
        var mr = r.MrRegister ?? SheetFigure(b, d, MrRows);
        var cm = r.CramMachining ?? SheetFigure(b, d, CramRows(AnalysisStages.Machining));
        var cp = r.CramPt ?? SheetFigure(b, d, CramRows(AnalysisStages.Pt));
        var cf = r.CramFinal ?? SheetFigure(b, d, CramRows(AnalysisStages.Final));
        var missing = new List<string>();
        if (cr is null) missing.Add("CR");
        if (mr is null) missing.Add("MR");
        var cramGap = new List<string>();
        if (cm is null) cramGap.Add("machining"); if (cp is null) cramGap.Add("PT"); if (cf is null) cramGap.Add("final");
        if (cramGap.Count == 3) missing.Add("CRAM"); else if (cramGap.Count > 0) missing.Add("CRAM " + string.Join(", ", cramGap));
        return new DayFigures(d, warm, defects, setting, cr, rule, r.CrRegister, mr, cm, cp, cf, missing);
    }

    /// <summary>The CR of a register day under the plant's exact-match rule (from the day's resolution).</summary>
    public static CrParts CrFor(AnalysisBundle b, RegisterDay r)
    {
        var f = Resolve(b, r);
        return new CrParts(f.WarmUp, f.CastingDefects, f.Setting, f.Cr, f.CrRegister, f.CrRule);
    }

    /// <summary>The components a day lacks (CR, MR, CRAM or CRAM at named stages). A day missing any of them has no rate.</summary>
    public static IReadOnlyList<string> MissingRejectionData(AnalysisBundle b, RegisterDay r) => Resolve(b, r).Missing;

    /// <summary>
    /// A stage sheet COVERS a date when it has rows of that kind and the date lies within its first and last dated row: a covered date
    /// with no rows is a recorded zero (sheets list only non-zero defects). Outside its span, or with no such rows at all, the sheet
    /// says nothing about the date (no independent figure).
    /// </summary>
    public static bool Covers(AnalysisBundle b, DateOnly d, Func<StageDefectRow, bool> kind) => SheetFigure(b, d, kind) is not null;
    /// <summary>A day that can enter a rate: a GDC count, and a zero only when the plant confirmed no casting (Astra, PR #14).</summary>
    private static bool RateDay(RegisterDay r) => r.GdcProduction is > 0 || NoCasting(r);
    private static bool UnconfirmedZero(RegisterDay r) => r.GdcProduction == 0 && !r.NoCastingConfirmed;
    private static bool NoCasting(RegisterDay r) => r.NoCastingConfirmed && r.GdcProduction == 0;

    public static CastingLossDto CastingLoss(StoredAnalysisDataset ds, DateOnly from, DateOnly to)
    {
        var b = ds.Bundle;
        var reg = b.Register.Where(r => In(r.Date, from, to)).OrderBy(r => r.Date).ToList();
        var res = reg.ToDictionary(r => r.Date, r => Resolve(b, r));
        var days = reg.Select(r =>
        {
            var f = res[r.Date];
            // Astra, PR #14: the warm-up share needs a recorded warm-up count (a CR total alone says nothing about warm-up).
            double? share = r.GdcProduction is > 0 && f.WarmUp is int w ? (double)w / r.GdcProduction.Value : null;
            return new CastingLossDayDto(r.Date, r.GdcProduction, f.WarmUp, f.CastingDefects, f.Setting, f.Cr, f.CrRegister, f.CrRule, share, f.WarmUp > WarmUpTarget, NoCasting(r));
        }).ToList();
        long gdc = reg.Sum(r => (long)(r.GdcProduction ?? 0));
        var cr = days.Sum(d => d.Cr ?? 0);
        // The CR rate uses days with a known CR and a rate-able GDC count (a zero only when no casting is confirmed), on both sides.
        var crDays = reg.Where(r => RateDay(r) && res[r.Date].Cr is not null).Select(r => r.Date).ToHashSet();
        var crCounted = days.Where(d => crDays.Contains(d.Date)).Sum(d => d.Cr!.Value);
        long gdcCr = reg.Where(r => crDays.Contains(r.Date)).Sum(r => (long)r.GdcProduction!.Value);
        // The overall rate uses only days whose rejects are all recorded (as the period rate does).
        var complete = reg.Where(r => RateDay(r) && res[r.Date].Complete).ToList();
        var rejects = complete.Sum(r => (long)res[r.Date].Rejects!.Value);
        var gdcComplete = complete.Sum(r => (long)r.GdcProduction!.Value);
        // R127: a register month holds every booking, so a part without entries is no reject. A workbook's missing part stays unknown.
        var every = reg.Select(r => res[r.Date]).Sum(f => (long)f.KnownRejects); var known = b.IsConfirmed ? !reg.Any(r => r.CastingCountWithoutNumber) : reg.All(r => res[r.Date].Complete);
        var missing = new List<string>();
        var noGdc = reg.Where(r => r.GdcProduction is null).Select(r => D(r.Date)).ToList();
        if (noGdc.Count > 0) missing.Add("GDC count missing: " + string.Join(", ", noGdc) + ".");
        if (reg.Where(r => r.CastingCountWithoutNumber).Select(r => D(r.Date)).ToList() is { Count: > 0 } blank) missing.Add("A casting count has no number: " + string.Join(", ", blank) + ". The period has no plant rejection rate.");
        var zeros = reg.Where(UnconfirmedZero).Select(r => r.Date).ToList();
        if (zeros.Count > 0) missing.Add("0 cast, not confirmed as no casting: " + string.Join(", ", zeros.Select(D)) + ". " + (b.IsConfirmed ? "No rate for these days." : "Left out of the rates."));
        var partsUnknown = days.Where(d => d.Rule == "RegisterTotal").Select(d => d.Date).ToList();
        if (partsUnknown.Count > 0) missing.Add("CR parts not recorded (register CR used): " + string.Join(", ", partsUnknown.Select(D)) + ".");
        List<string> notes = b.IsConfirmed ? [
            "CR = warm-up + casting defects, Post Operations included. Setting is not part of it.",
            "Machining production is without setting. MR is without setting."] :
        [
            "CR = warm-up + casting defects (GDC Stage) + machine setting. Setting counts once.",
            "Register CR = warm-up + defects: setting added. = all three: kept. Otherwise unresolved, shown as recorded.",
            "Machining production is used as uploaded; no second setting deduction.",
        ];
        // The parts add up to CR except on unresolved register days: that difference is stated (days with every part known).
        var adjustment = days.Where(d => d.Rule == "Unresolved").Sum(d => d.Cr!.Value - (d.WarmUp!.Value + d.CastingDefects!.Value + (b.IsConfirmed ? 0 : d.Setting!.Value)));
        return new CastingLossDto(Header(ds, from, to, missing, notes), days.Sum(d => d.WarmUp ?? 0), days.Sum(d => d.CastingDefects ?? 0), days.Sum(d => d.Setting ?? 0), cr,
            days.Sum(d => d.CrRegister ?? 0), days.Where(d => d.Rule == "SettingAdded").Sum(d => d.Setting ?? 0), days.Count(d => d.Rule == "Unresolved"), gdc,
            gdcCr > 0 ? (double)crCounted / gdcCr : null, gdcComplete > 0 ? (double)rejects / gdcComplete : null, OverallTarget, WarmUpTarget, days.Count(d => d.OverWarmUpTarget), days,
            adjustment, crCounted, days.Where(d => d.GdcProduction is null).Select(d => d.Date).ToList(), rejects,
            gdcComplete, reg.Where(r => RateDay(r) && !res[r.Date].Complete).Select(r => r.Date).ToList(),
            gdcCr, reg.Where(r => RateDay(r) && res[r.Date].Cr is null).Select(r => r.Date).ToList(), zeros, partsUnknown,
            b.StageDefects.Where(x => x.Stage == AnalysisStages.PostOps && In(x.Date, from, to)).Sum(x => x.Quantity),
            every, gdc, gdc > 0 && known ? (double)every / gdc : null, gdc > 0 && (b.IsConfirmed ? known : days.All(d => d.Cr is not null)) ? (double)cr / gdc : null);
    }

    // =================================================================================================================
    // Daily reconciliation (difference = calculated − register)
    // =================================================================================================================
    public static ReconciliationDto Reconciliation(StoredAnalysisDataset ds, DateOnly date, string? shift)
    {
        var b = ds.Bundle;
        var reg = b.Register.FirstOrDefault(r => r.Date == date);
        var stage = b.StageDefects.Where(x => x.Date == date).ToList();
        var vols = b.Volumes.Where(v => v.Date == date).ToList();
        var rows = new List<ReconRowDto>();
        List<ReconContributorDto> FromStage(IEnumerable<StageDefectRow> xs) => xs.Select(x => new ReconContributorDto(x.Sheet, x.Date, x.Model, x.Defect, x.Quantity)).ToList();
        List<ReconContributorDto> FromVol(IEnumerable<VolumeRow> xs) => xs.Select(x => new ReconContributorDto(x.Sheet, x.Date, x.Model, VolumeBases.Label(x.Basis), x.Quantity)).ToList();
        string Status(decimal? register, decimal? calc, bool needsCount = false)
        {
            if (reg is null) return "Awaiting register";
            if (needsCount && reg.GdcProduction is null) return "Missing production count";
            if (register is null && calc is null) return "Not recorded";
            if (register is null) return "Not in register";
            if (calc is null) return "No independent comparison available";
            return register == calc ? "Matched" : "Differs";
        }
        void Row(string key, string measure, decimal? register, decimal? calc, string regSrc, string calcSrc, List<ReconContributorDto> contrib, string? explain = null, bool isRate = false, bool needsCount = false)
        {
            var st = Status(register, calc, needsCount);
            var diff = register is not null && calc is not null ? calc - register : null;
            var ex = explain ?? st switch
            {
                "Matched" => "Both sources agree.",
                "Differs" => $"Calculated {(diff > 0 ? "exceeds" : "is below")} the register by {Math.Abs(diff!.Value):N0}. Open the contributing rows to trace it.",
                "No independent comparison available" => "Only the register gives this figure.",
                "Not in register" => "The register has no value for this measure on this day.",
                "Awaiting register" => "No register row for this production day yet.",
                _ => "",
            };
            rows.Add(new ReconRowDto(key, measure, register, calc, diff, st, ex, regSrc, calcSrc, contrib, isRate));
        }
        int? SumOrNull(IEnumerable<int> xs) { var l = xs.ToList(); return l.Count == 0 ? null : l.Sum(); }
        // A stage-sheet figure: its rows that day, 0 on a covered day with no rows, unknown outside the sheet's span (see Covers).
        int? Sheet(List<StageDefectRow> dayRows, Func<StageDefectRow, bool> kind) => dayRows.Count > 0 ? dayRows.Sum(x => x.Quantity) : Covers(b, date, kind) ? 0 : null;

        var castRows = vols.Where(v => v.Basis == VolumeBases.Cast).ToList();
        Row("gdc", "GDC production", reg?.GdcProduction, SumOrNull(castRows.Select(v => v.Quantity)), "Register: GDC production", "Model-wise production: wheels cast", FromVol(castRows),
            reg is not null && NoCasting(reg) ? (castRows.Count == 0 ? "Confirmed no-casting day: the register shows 0; the model-wise sheet has no casting rows for this day."
                : castRows.Sum(v => v.Quantity) == 0 ? "Confirmed no-casting day: both sources show no casting." : null) : null);
        var warm = stage.Where(x => x.DefectClass == DefectClasses.WarmUp).ToList();
        Row("warmup", "Warm-up shots", reg?.WarmUp, Sheet(warm, x => x.DefectClass == DefectClasses.WarmUp), "Register: warm-up", "GDC Stage: warm-up column", FromStage(warm));
        var castDef = stage.Where(x => x.DefectClass == DefectClasses.CastingDefect).ToList();
        Row("castingdefects", "Casting defects", reg?.CastingDefects, Sheet(castDef, x => x.DefectClass == DefectClasses.CastingDefect), "Register: casting defects", "GDC Stage: defect columns", FromStage(castDef));
        var setRows = stage.Where(x => x.DefectClass == DefectClasses.MachineSetting).ToList();
        if (!b.IsConfirmed || setRows.Count > 0 || reg?.MachineSetting > 0)   // R127: the stage-wise calculation has no setting in it, and the register sends none
        Row("setting", "Machine setting", reg?.MachineSetting, Sheet(setRows, x => x.DefectClass == DefectClasses.MachineSetting), "Register: machine setting", "Machining stage: setting column", FromStage(setRows));
        // Astra, PR #14: the calculated CR needs all three sheet figures (an unknown part is never read as 0).
        var wS = Sheet(warm, WarmUpRows); var dS = Sheet(castDef, CastingDefectRows); var sS = Sheet(setRows, SettingRows);
        int? crCalc = wS is int w1 && dS is int d1 ? b.IsConfirmed ? w1 + d1 : sS is int s1 ? w1 + d1 + s1 : null : null;
        var fig = reg is null ? null : Resolve(b, reg);
        string? crExplain = fig?.CrRule switch
        {
            "SettingAdded" => $"Register CR = warm-up + defects; the plant rule adds {fig.Setting:N0} setting (CR {fig.Cr:N0}).",
            "AlreadyIncluded" => "Register CR already includes setting; kept.",
            "Unresolved" when b.IsConfirmed => $"Register CR {fig.CrRegister:N0} is not warm-up + defects ({fig.WarmUp + fig.CastingDefects:N0}): unresolved, kept as recorded.",
            "NoRegister" when b.IsConfirmed => $"No register CR: {fig.Cr:N0} = warm-up {fig.WarmUp:N0} + defects {fig.CastingDefects:N0} is used.",
            "Unresolved" => $"Register CR {fig.CrRegister:N0} is neither warm-up + defects ({fig.WarmUp + fig.CastingDefects:N0}) nor that + setting ({fig.WarmUp + fig.CastingDefects + fig.Setting:N0}): unresolved, kept as recorded.",
            "RegisterTotal" => "CR parts not all recorded: register CR used as recorded.",
            "NoRegister" => $"No register CR: {fig.Cr:N0} = warm-up {fig.WarmUp:N0} + defects {fig.CastingDefects:N0} + setting {fig.Setting:N0} is used.",
            _ => null,
        };
        if (fig is not null && crExplain is not null && fig.CrRegister is not null && crCalc is not null && crCalc != fig.CrRegister && fig.CrRule is "SettingAdded" or "AlreadyIncluded")
            crExplain += $" Difference {crCalc - fig.CrRegister:+#,0;-#,0;0}.";
        Row("cr", "CR (casting rejection)", reg?.CrRegister, crCalc, "Register: CR", b.IsConfirmed ? "Warm-up + casting defects (stage sheets)" : "Warm-up + casting defects + setting (stage sheets)", FromStage(b.IsConfirmed ? warm.Concat(castDef) : warm.Concat(castDef).Concat(setRows)), crExplain);
        var machRows = vols.Where(v => v.Basis == VolumeBases.MachiningProcessed).ToList();
        Row("machining", "Machining production", reg?.MachiningProduction, SumOrNull(machRows.Select(v => v.Quantity)), "Register: machining production (as uploaded)", "Model-wise production: machining pieces", FromVol(machRows));
        var mrRows = stage.Where(MrRows).ToList();
        var mrS = Sheet(mrRows, MrRows);
        Row("mr", "MR (machining rejection)", reg?.MrRegister, mrS, "Register: MR", "Machining stage sheet", FromStage(mrRows));
        var cmRows = stage.Where(CramRows(AnalysisStages.Machining)).ToList(); var cmS = Sheet(cmRows, CramRows(AnalysisStages.Machining));
        Row("cram_machining", "CRAM found at machining", reg?.CramMachining, cmS, "Register: CRAM machining", "Machine shop CRAM sheet", FromStage(cmRows));
        var ptRows = stage.Where(CramRows(AnalysisStages.Pt)).ToList(); var ptS = Sheet(ptRows, CramRows(AnalysisStages.Pt));
        Row("cram_pt", "CRAM found at PT", reg?.CramPt, ptS, "Register: CRAM PT", "PT stage sheet", FromStage(ptRows));
        var finRows = stage.Where(CramRows(AnalysisStages.Final)).ToList(); var fnS = Sheet(finRows, CramRows(AnalysisStages.Final));
        Row("cram_final", "CRAM found at final", reg?.CramFinal, fnS, "Register: CRAM final", "Final stage sheet", FromStage(finRows));

        // Overall rejection of the day: (CR + MR + CRAM) ÷ GDC production. A confirmed no-casting day displays 0% (plant convention), neutral.
        string dayStatus, dayLabel;
        var gapText = fig is null ? "" : string.Join(", ", fig.Missing);
        if (reg is null || fig is null) { dayStatus = "AwaitingRegister"; dayLabel = "Awaiting register"; }
        else if (!fig.Complete && reg.GdcProduction is not null) { dayStatus = "MissingRejectionData"; dayLabel = $"Rejection data missing ({gapText})"; }
        else if (NoCasting(reg)) { dayStatus = "NoCasting"; dayLabel = "No casting"; }
        else if (reg.GdcProduction is null) { dayStatus = "MissingProductionCount"; dayLabel = "Missing production count"; }
        else if (UnconfirmedZero(reg)) { dayStatus = "UnconfirmedZero"; dayLabel = "0 cast, not confirmed"; }
        else { dayStatus = "Normal"; dayLabel = "Production day"; }
        if (reg is not null && fig is not null)
        {
            decimal? calcRate = null; string expl;
            // The independent figure needs every sheet figure (CR parts, MR and each CRAM stage) and the model-wise wheels cast.
            var calcParts = crCalc is int c0 && mrS is int m0 && cmS is int a0 && ptS is int p0 && fnS is int f0 && castRows.Count > 0
                ? (c0 + m0 + a0 + p0 + f0, castRows.Sum(v => v.Quantity)) : ((int, int)?)null;
            var known = fig.KnownRejects;
            if (!fig.Complete && reg.GdcProduction is not null)
                expl = $"Rejection data missing ({gapText}): no daily rate; left out of the month rate.";
            else if (NoCasting(reg))
                expl = $"No casting: shown as 0% (plant convention). Its {fig.Rejects:N0} rejects count in the month.";
            else if (reg.GdcProduction is null) expl = "No GDC count: no daily rate.";
            else if (UnconfirmedZero(reg))
                expl = $"0 cast but not confirmed as a no-casting day: no rate. Its {known:N0} rejects are left out of the month rate until the plant confirms.";
            else
            {
                if (calcParts is { Item2: > 0 } cp) calcRate = Math.Round((decimal)cp.Item1 / cp.Item2, 6);
                var month = (decimal)fig.Rejects!.Value / reg.GdcProduction!.Value;
                expl = $"Register {(reg.OverallRegister is decimal o ? (o * 100).ToString("0.00", Inv) + "%" : "not recorded")}."
                    + $" Month (plant rule): {fig.Rejects:N0} ÷ {reg.GdcProduction:N0} = {(month * 100).ToString("0.00", Inv)}%."
                    + (calcParts is { Item2: > 0 } c2 ? $" Sheets: {c2.Item1:N0} ÷ {c2.Item2:N0} = {((decimal)c2.Item1 / c2.Item2 * 100).ToString("0.00", Inv)}%." : "")
                    + (fig.CrRule == "SettingAdded" ? $" The register % leaves out the {fig.Setting:N0} setting the rule adds." : "");
            }
            var blocked = !fig.Complete || UnconfirmedZero(reg);
            var st = !fig.Complete ? "Rejection data missing" : NoCasting(reg) ? "No casting" : reg.GdcProduction is null ? "Missing production count" : UnconfirmedZero(reg) ? "Not confirmed"
                : reg.OverallRegister is null ? "Not in register" : calcRate is null ? "No independent comparison available"
                : Math.Round(reg.OverallRegister.Value, 4) == Math.Round(calcRate.Value, 4) ? "Matched" : "Differs";
            var regRate = blocked ? null : NoCasting(reg) ? 0m : reg.OverallRegister;
            if (blocked) calcRate = null;
            rows.Add(new ReconRowDto("overall", "Overall rejection (day)", regRate, NoCasting(reg) ? null : calcRate,
                st is "Matched" or "Differs" ? calcRate - reg.OverallRegister : null, st, expl, "Register: overall %", "Stage sheets ÷ model-wise wheels cast", [], true));
        }
        else rows.Add(new ReconRowDto("overall", "Overall rejection (day)", null, null, null, "Awaiting register", "No register row for this day yet.", "Register: overall %", "Stage sheets", [], true));

        var shiftNote = shift is null ? "The register is daily." : $"The register is daily: shift {shift} applies only to live app records.";
        var missing = new List<string>();
        if (!b.Volumes.Any(v => v.Basis == VolumeBases.Cast)) missing.Add("Model-wise wheels cast: not in the source (no independent GDC production).");
        var notes = new List<string> { "Difference = calculated − register. \"Matched\" only when both sides exist and agree." };
        var wipStatus = b.Wip.FirstOrDefault(w => w.Date == date)?.Status ?? b.InventoryStatus;
        if (wipStatus is not null && wipStatus.Equals("provisional", StringComparison.OrdinalIgnoreCase)) notes.Add("Provisional inventory: the plant's daily inventory for this period is provisional.");
        return new ReconciliationDto(Header(ds, date, date, missing, notes), date, shift, shiftNote, dayStatus, dayLabel, rows, Period(b, b.PeriodFrom, b.PeriodTo));
    }

    /// <summary>
    /// Period overall = Σ(CR + MR + CRAM) ÷ Σ GDC production over register days (no averaging of daily %). Rejects on a confirmed
    /// no-casting day count in the numerator (plant answer, 30 Nov 2026). A day whose GDC production is MISSING is left out of both
    /// sides and its rejects are reported separately (a missing count must not change the rate; decision 13).
    /// </summary>
    public static ReconPeriodDto Period(AnalysisBundle b, DateOnly from, DateOnly to)
    {
        var days = new List<ReconDayDto>(); var awaiting = new List<DateOnly>(); var missingDays = new List<DateOnly>(); var zeroDays = new List<DateOnly>();
        long cr = 0, mr = 0, cram = 0, gdc = 0; int nc = 0, ncRej = 0, unresolved = 0, withReg = 0, missingRej = 0, zeroRej = 0; var incomplete = new List<DateOnly>(); long incompleteGdc = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var r = b.Register.FirstOrDefault(x => x.Date == d);
            if (r is null) { awaiting.Add(d); days.Add(new ReconDayDto(d, "AwaitingRegister", "Awaiting register", null, 0, null, "missing")); continue; }
            withReg++;
            var f = Resolve(b, r);
            if (f.CrRule == "Unresolved") unresolved++;
            if (r.GdcProduction is null)
            {
                missingRej += f.KnownRejects; missingDays.Add(d);
                days.Add(new ReconDayDto(d, "MissingProductionCount", "Missing production count", null, f.KnownRejects, null, "missing")); continue;
            }
            if (!f.Complete)
            {
                incomplete.Add(d); incompleteGdc += r.GdcProduction.Value;
                days.Add(new ReconDayDto(d, "MissingRejectionData", "Rejection data missing (" + string.Join(", ", f.Missing) + ")", r.GdcProduction, f.KnownRejects, null, "missing")); continue;
            }
            var rej = f.Rejects!.Value;
            // Astra, PR #14: 0 cast without a confirmed no-casting day is not a rate day: left out of both sides and named.
            if (UnconfirmedZero(r)) { zeroDays.Add(d); zeroRej += rej; days.Add(new ReconDayDto(d, "UnconfirmedZero", "0 cast, not confirmed", 0, rej, null, "missing")); continue; }
            cr += f.Cr!.Value; mr += f.Mr!.Value; cram += f.Cram!.Value; gdc += r.GdcProduction.Value;
            if (NoCasting(r)) { nc++; ncRej += rej; days.Add(new ReconDayDto(d, "NoCasting", "No casting", 0, rej, 0, "neutral")); }
            else days.Add(new ReconDayDto(d, "Normal", "Production day", r.GdcProduction, rej, (double)rej / r.GdcProduction.Value,
                (double)rej / r.GdcProduction.Value <= OverallTarget ? "good" : "over"));
        }
        return new ReconPeriodDto(from, to, cr, mr, cram, gdc, gdc > 0 ? (double)(cr + mr + cram) / gdc : null, withReg, nc, ncRej, awaiting, days, unresolved, missingRej, missingDays,
            incomplete, incompleteGdc, zeroDays, zeroRej);
    }

    // =================================================================================================================
    // Rework workload
    // =================================================================================================================
    public static ReworkDto Rework(StoredAnalysisDataset ds, DateOnly from, DateOnly to, string? cause)
    {
        var b = ds.Bundle;
        var all = b.Rework.Where(r => In(r.Date, from, to)).ToList();
        var allCauses = all.Select(r => r.Cause.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.Ordinal).ToList();
        var rows = cause is null ? all : all.Where(r => Same(r.Cause, cause)).ToList();
        var total = rows.Sum(r => r.Operations);
        var causes = all.GroupBy(r => r.Cause.Trim(), StringComparer.OrdinalIgnoreCase).Select(g => new ReworkCauseDto(g.Key, g.Sum(r => r.Operations), 0))
            .OrderByDescending(c => c.Operations).ThenBy(c => c.Cause, StringComparer.Ordinal).ToList();
        var allTotal = all.Sum(r => r.Operations);
        causes = causes.Select(c => c with { Share = allTotal > 0 ? (double)c.Operations / allTotal : 0 }).ToList();
        var byDate = rows.GroupBy(r => r.Date).OrderBy(g => g.Key).Select(g => new ReworkDateDto(g.Key, g.Sum(r => r.Operations),
            g.GroupBy(r => r.Cause.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.Sum(r => r.Operations)))).ToList();
        var byModel = rows.Where(r => r.Model is not null).GroupBy(r => r.Model!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new ReworkModelDto(g.Key, g.Sum(r => r.Operations))).OrderByDescending(m => m.Operations).ThenBy(m => m.Model, StringComparer.Ordinal).ToList();
        var noModel = rows.Where(r => r.Model is null).Sum(r => r.Operations);
        // Astra, PR #14 / Fable check (r4): ONE denominator at one level, chosen from ALL rework rows (a cause filter never switches it),
        // over the rework sheet's own dates inside the range (machining after the sheet ends has no rework to compare). The model-wise
        // sheet is used only when it has a count on every one of those dates the register has (and every date with rework); otherwise
        // the register when it covers every date with rework; otherwise the one covering more operations, the rest shown as left out.
        DateOnly? rwFrom = b.Rework.Count == 0 ? null : b.Rework.Min(r => r.Date), rwTo = b.Rework.Count == 0 ? null : b.Rework.Max(r => r.Date);
        bool InSheet(DateOnly d) => rwFrom is not null && d >= rwFrom && d <= rwTo && In(d, from, to);
        var machVols = b.Volumes.Where(v => InSheet(v.Date) && v.Basis == VolumeBases.MachiningProcessed).GroupBy(v => v.Date).ToDictionary(g => g.Key, g => g.Sum(v => (long)v.Quantity));
        var regMach = b.Register.Where(r => InSheet(r.Date) && r.MachiningProduction is not null).ToDictionary(r => r.Date, r => (long)r.MachiningProduction!.Value);
        var allOpsByDate = all.GroupBy(r => r.Date).ToDictionary(g => g.Key, g => g.Sum(r => r.Operations));
        int Uncovered(Dictionary<DateOnly, long> den, Dictionary<DateOnly, int> ops) => ops.Where(kv => !den.ContainsKey(kv.Key)).Sum(kv => kv.Value);
        Dictionary<DateOnly, long>? chosen; string src;
        if (machVols.Count > 0 && Uncovered(machVols, allOpsByDate) == 0 && regMach.Keys.All(machVols.ContainsKey)) { chosen = machVols; src = "Model-wise production: machining pieces"; }
        else if (regMach.Count > 0 && Uncovered(regMach, allOpsByDate) == 0) { chosen = regMach; src = "Register: machining production (as uploaded)"; }
        else if (machVols.Count + regMach.Count == 0) { chosen = null; src = "Not in the source"; }
        else if (machVols.Count > 0 && Uncovered(machVols, allOpsByDate) <= Uncovered(regMach, allOpsByDate)) { chosen = machVols; src = "Model-wise production: machining pieces (part of the range)"; }
        else { chosen = regMach; src = "Register: machining production (part of the range)"; }
        if (chosen is not null && chosen.Count > 0) src += $", {D(chosen.Keys.Min())}–{D(chosen.Keys.Max())}";
        if (rows.Count == 0 && b.Rework.Count > 0) { chosen = null; src = "No rework records in these dates"; }   // Fable re-check (r4): the reason, not "no count"
        long? pieces = chosen is null || chosen.Count == 0 ? null : chosen.Values.Sum();
        var opsByDate = rows.GroupBy(r => r.Date).ToDictionary(g => g.Key, g => g.Sum(r => r.Operations));
        var excludedOps = chosen is null ? total : Uncovered(chosen, opsByDate);
        var opsInRate = total - excludedOps;
        var measures = new List<ReworkMeasureDto>();
        var ids = rows.Where(r => r.WheelId is not null).ToList();
        var allIds = rows.Count > 0 && ids.Count == rows.Count;
        measures.Add(allIds ? new ReworkMeasureDto("Unique wheels reworked", true, ids.Where(r => r.Operations > 0).Select(r => r.WheelId!).Distinct().Count(), "Distinct wheel identifiers.")
            : new ReworkMeasureDto("Unique wheels reworked", false, null, "Needs a wheel identifier on every rework row (the source records operations only). A wheel at welding and runout counts as two operations."));
        var withResult = rows.Where(r => r.Recovered is not null).ToList(); var pending = rows.Where(r => r.Recovered is null).Sum(r => r.Operations);
        // Astra, PR #13: no operations with a result → no yield (never a division by zero).
        measures.Add(withResult.Sum(r => r.Operations) > 0 ? new ReworkMeasureDto("Recovery yield", true, (double)withResult.Where(r => r.Recovered == true).Sum(r => r.Operations) / withResult.Sum(r => r.Operations),
                $"Recovered ÷ operations with a result. Pending (no result recorded): {pending:N0} operations.")
            : new ReworkMeasureDto("Recovery yield", false, null, $"Needs the recovery result of each operation. Pending: {pending:N0} operations."));
        measures.Add(allIds || rows.Any(r => r.Attempt is not null)
            ? new ReworkMeasureDto("Repeat attempts", true, allIds ? b.Rework.Where(r => r.WheelId is not null && ids.Any(x => x.WheelId == r.WheelId) && (cause is null || Same(r.Cause, cause))).GroupBy(r => (r.WheelId, Cause: r.Cause.Trim().ToUpperInvariant())).Where(g => g.Sum(r => r.Operations) > 1).Select(g => g.Key.WheelId).Distinct().Count() : rows.Where(r => r.Attempt > 1).Sum(r => r.Operations),
                allIds ? "Wheels in view reworked more than once for the same cause, any date (welding then runout is two causes)." : "Operations recorded as a repeat attempt (attempt > 1); wheels are not identified, so this is not a wheel count.")
            : new ReworkMeasureDto("Repeat attempts", false, null, "Needs a wheel identifier or an attempt number."));
        // Astra, PR #13: every attempt on a wheel that was eventually recovered counts (15 failed minutes + 5 successful = 20), and the
        // measure is withheld when any of those attempts has no minutes recorded.
        var recoveredWheels = allIds ? rows.Where(r => r.Recovered == true).Select(r => r.WheelId!).ToHashSet() : [];
        // Fable check (r3): every attempt on those wheels, whatever its cause (a cause filter selects the wheels, not their minutes).
        // Astra, PR #14: ... and on any date in the dataset (an earlier failed attempt outside the selected dates still took time).
        var attempts = b.Rework.Where(r => r.WheelId is not null && recoveredWheels.Contains(r.WheelId)).ToList();
        measures.Add(recoveredWheels.Count == 0 ? new ReworkMeasureDto("Minutes per recovered wheel", false, null, "Needs minutes, a recovery result and a wheel identifier.")
            : attempts.Any(r => r.Minutes is null) ? new ReworkMeasureDto("Minutes per recovered wheel", false, null, $"Minutes missing on {attempts.Count(r => r.Minutes is null)} attempt(s) of recovered wheels: withheld.")
            : new ReworkMeasureDto("Minutes per recovered wheel", true, (double)attempts.Sum(r => r.Minutes!.Value) / recoveredWheels.Count, "Minutes of every recorded attempt (any date, any cause) on wheels recovered in view ÷ those wheels."));
        var missing = new List<string>();
        if (noModel > 0) missing.Add($"Model not recorded for {noModel:N0} operations.");
        if (!allIds) missing.Add("Wheel identifier: not recorded (operations only).");
        var notes = new List<string> { "Counts are rework OPERATIONS (plant answer, 30 Nov 2026): a wheel sent to welding and to runout counts twice." };
        if (excludedOps > 0 && pieces is not null) missing.Add($"Machining count missing on dates with {excludedOps:N0} operations: left out of the rate.");
        return new ReworkDto(Header(ds, from, to, missing, notes), cause, total, pieces, src, pieces is > 0 ? 100.0 * opsInRate / pieces.Value : null,
            causes, byDate, byModel, noModel, measures, allCauses, opsInRate, excludedOps);
    }

    // =================================================================================================================
    // Casting WIP & late detection
    // =================================================================================================================
    public static WipDto Wip(StoredAnalysisDataset ds, DateOnly from, DateOnly to, string? model)
    {
        var b = ds.Bundle;
        var stock = b.Wip.Where(w => In(w.Date, from, to) && (model is null || Same(w.Model, model))).OrderBy(w => w.Date).ThenBy(w => w.Model, StringComparer.Ordinal).Select(w =>
        {
            int? calc = w.Opening is int o && w.Cast is int c && w.Transferred is int t ? o + c - t + (w.Adjustments ?? 0) : null;
            var assumed = calc is not null && w.Adjustments is null;   // Astra, PR #13: a missing adjustment is an assumption, never a verified match
            int? unexplained = calc is not null && w.ClosingReported is int rep ? rep - calc : null;
            var parts = new List<string>();
            if (w.Cast == 0 && w.Transferred > 0) parts.Add($"No casting this day: machining drew {w.Transferred:N0} from opening stock ({w.Opening?.ToString("N0", Inv) ?? "not recorded"}).");
            parts.Add(calc is null ? "A movement is missing: closing stock cannot be calculated." : unexplained is null ? "No reported closing stock."
                : unexplained == 0 ? (assumed ? "Matches only if there was no adjustment: none is recorded (provisional)." : "Movements reconcile.")
                : $"Unexplained difference {unexplained:+#,0;-#,0}: reported closing differs from opening + cast − transferred + adjustments" + (assumed ? " (no adjustment recorded; 0 assumed)." : "."));
            var note = string.Join(" ", parts);
            return new WipStockDto(w.Date, w.Model, w.Opening, w.Cast, w.Transferred, w.Adjustments, w.ClosingReported, calc, unexplained,
                w.Status ?? b.InventoryStatus ?? "as recorded", note, assumed);
        }).ToList();
        var lateRows = b.StageDefects.Where(r => In(r.Date, from, to) && (r.Stage == AnalysisStages.Pt || r.Stage == AnalysisStages.Final) && (model is null || Same(r.Model, model))).ToList();
        var late = lateRows.GroupBy(r => (r.Date, Model: r.Model?.Trim(), r.Stage, Defect: r.Defect.Trim(), r.Lot)).OrderBy(g => g.Key.Date).ThenBy(g => g.Key.Model, StringComparer.Ordinal)
            .Select(g => new LateDetectionDto(g.Key.Date, g.Key.Model, g.Key.Stage, g.Key.Defect, g.Sum(r => r.Quantity),
                g.Key.Lot is null ? "Not linked: no lot, heat or wheel identifier" : $"Lot {g.Key.Lot}")).ToList();
        var stockOk = b.Wip.Count > 0;
        var lateOk = b.StageDefects.Any(r => r.Stage == AnalysisStages.Pt || r.Stage == AnalysisStages.Final);
        var missing = new List<string>();
        if (!stockOk) missing.Add("Casting WIP: no stock records. Upload the Casting WIP sheet (opening, cast, transferred to machining, adjustments, closing, by model and day).");
        if (!lateOk) missing.Add("PT and final stage records: none. Upload the PT and Final stage sheets.");
        if (lateOk && !lateRows.Any(r => r.Lot is not null)) missing.Add("Lot, heat or wheel identifier: not recorded, so late rejects are not linked to a casting batch.");
        var notes = new List<string> { "Reported closing stock is the plant's figure; calculated closing = opening + cast − transferred + adjustments. Each view works without the other." };
        if (stockOk && stock.Count == 0) notes.Add("No casting-WIP records in the selected dates: the sheet has records on " + string.Join(", ", b.Wip.Select(w => w.Date).Distinct().OrderBy(d => d).Select(D)) + ".");
        return new WipDto(Header(ds, from, to, missing, notes), stockOk,
            stockOk ? (stock.Count == 0 ? "No casting-WIP records in the selected dates." : $"Stock basis as recorded by the plant; inventory {(b.InventoryStatus ?? "status not stated")}.") : "No casting-WIP records in this dataset.",
            stock, lateOk, lateOk ? "Rejects by the date and stage where they were found." : "No PT or final stage records in this dataset.", late,
            lateRows.GroupBy(r => r.Stage).ToDictionary(g => g.Key, g => g.Sum(r => r.Quantity)),
            b.Wip.Select(w => w.Model).Concat(b.StageDefects.Where(r => r.Stage is AnalysisStages.Pt or AnalysisStages.Final && r.Model is not null).Select(r => r.Model!))
                .Select(m => m.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.Ordinal).ToList());
    }
}
