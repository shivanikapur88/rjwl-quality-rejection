using System.Globalization;

namespace Quality.Core.Analysis;

/// <summary>
/// The shared definitions of the analysis screens. Pure functions of a validated bundle: the overview card, the drill-downs and
/// the reconciliation all call these, so one measure has one definition. Rules:
/// <list type="bullet">
/// <item>Casting defects come from the GDC Stage sheet; the old summary sheet is reference only (plant answer, 30 Nov 2026).</item>
/// <item>A denominator is used only at its recorded level; a missing denominator gives no rate (never 0%).</item>
/// <item>CR = warm-up + casting defects + machine setting, with the exact-match rule for register days (setting added only when the
///   register equals warm-up + casting defects; kept when it equals base + setting; otherwise unresolved, original shown).</item>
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
        new(ds.Bundle.Source, ds.Revision, ds.Bundle.PeriodFrom, ds.Bundle.PeriodTo, ds.Bundle.DataThrough, ds.PublishedAtUtc, from, to, ds.Bundle.InventoryStatus, missing, notes);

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
        (long? Denominator, string Basis, string Label, string RateLabel, string? Unavailable) DenominatorFor(string? m, string st)
        {
            if (m is null) return (null, "", "—", "—", "Model not recorded on these rows: no denominator.");
            switch (st)
            {
                case AnalysisStages.Gdc:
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
                var (den, basis, label, rateLabel, unavailable) = DenominatorFor(g.Key.Model, g.Key.Stage);
                double? rate = den is > 0 ? (double)qty / den.Value : null;
                var causes = g.Select(r => r.ConfirmedCause).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
                return new ModelDefectRowDto(g.Key.Model, g.Key.Stage, AnalysisStages.Label(g.Key.Stage), g.Key.Defect, qty, total > 0 ? (double)qty / total : 0,
                    den, basis, label, rate, rateLabel, rate is null ? unavailable : null, den is > 0 and < LowVolumeThreshold, causes.Count == 0 ? null : string.Join("; ", causes));
            }).ToList();
        rows = mode == "rate"
            ? rows.OrderBy(r => r.Rate is null).ThenByDescending(r => r.Rate ?? 0).ThenByDescending(r => r.Rejected).ThenBy(r => r.Model, StringComparer.Ordinal).ThenBy(r => r.Defect, StringComparer.Ordinal).ToList()
            : rows.OrderByDescending(r => r.Rejected).ThenBy(r => r.Model, StringComparer.Ordinal).ThenBy(r => r.Stage, StringComparer.Ordinal).ThenBy(r => r.Defect, StringComparer.Ordinal).ToList();

        var modelTotals = defects.GroupBy(r => r.Model?.Trim(), StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var byStage = g.GroupBy(r => r.Stage).ToDictionary(x => x.Key, x => x.Sum(r => r.Quantity));
            var cast = Vol(g.Key, VolumeBases.Cast); var mach = Vol(g.Key, VolumeBases.MachiningProcessed);
            var gdc = byStage.GetValueOrDefault(AnalysisStages.Gdc); var later = g.Where(r => r.Stage != AnalysisStages.Gdc).Sum(r => r.Quantity);
            var all = defects.Sum(r => r.Quantity);
            // Fable check: with a stage filter, a column outside it has no rate (never a false 0%).
            var gdcIn = stage is null || stage == AnalysisStages.Gdc; var laterIn = stage != AnalysisStages.Gdc;
            return new ModelTotalDto(g.Key, g.Sum(r => r.Quantity), all > 0 ? (double)g.Sum(r => r.Quantity) / all : 0, byStage, cast, mach,
                gdc, gdcIn && cast is > 0 ? (double)gdc / cast.Value : null, later, laterIn && mach is > 0 ? (double)later / mach.Value : null);
        }).OrderByDescending(m => m.Rejected).ThenBy(m => m.Model, StringComparer.Ordinal).ToList();

        // The old Defect Summary sheet is checked against GDC Stage and the warm-up total, never counted.
        var periodWarm = b.StageDefects.Where(r => r.DefectClass == DefectClasses.WarmUp).Sum(r => r.Quantity);
        var checks = b.DefectSummary.Select(s =>
        {
            var gdc = b.StageDefects.Where(r => r.Stage == AnalysisStages.Gdc && r.DefectClass == DefectClasses.CastingDefect && Same(r.Defect, s.Heading)).Sum(r => r.Quantity);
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
        if (excludedWarm > 0 || excludedSetting > 0) notes.Add($"Warm-up ({N(excludedWarm)}) and machine setting ({N(excludedSetting)}) are casting losses, not defects: see Casting loss on Overview"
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
            .Concat(t.Consolidate.Where(r => Same(r.Model, model)).Select(r => r.Die)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.Ordinal).ToList();
        die = allDies.FirstOrDefault(x => Same(x, die));   // Fable check: a die drill-down (casting dates and machines of that die)
        var daily = die is null ? modelDaily : modelDaily.Where(r => Same(r.Die, die)).ToList();
        // Last test date covered: the latest date with a recorded run or a recorded failure.
        var runDates = t.TestDays.Where(d => d.Status == "Run" && (d.Model is null || Same(d.Model, model))).Select(d => d.TestDate);
        DateOnly? lastTest = modelDaily.Select(r => r.TestDate).Concat(runDates).DefaultIfEmpty().Max() is var lt && lt == default ? null : lt;

        // ---- reconciliation: Consolidate vs the daily sheets on model + die + actual casting date (all models) ----
        var rec = Reconcile(t);
        var suppressed = rec.Suppressed.Where(s => Same(s.Model, model)).Select(s => s.Die).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // ---- lag from casting to test (cohort failures with both dates) ----
        var cohortRows = daily.Where(r => In(r.CastingDate, cf, ct)).ToList();
        var lags = cohortRows.Select(r => (Lag: r.TestDate.DayNumber - r.CastingDate.DayNumber, r.Failures)).Where(x => x.Lag >= 0).OrderBy(x => x.Lag).ToList();
        var known = lags.Sum(x => x.Failures);
        int? Pct(double p) { if (known == 0) return null; var acc = 0; foreach (var (lag, f) in lags) { acc += f; if (acc >= p * known) return lag; } return lags[^1].Lag; }
        var p90 = Pct(0.9); var median = Pct(0.5);
        var provisionalDays = Math.Max(1, p90 ?? 3);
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
        var dates = new List<LeakCastingDateDto>();
        for (var d = cf; d <= ct; d = d.AddDays(1))
        {
            var cast = castByDate.TryGetValue(d, out var c) ? c : (int?)null;
            var f = cohortFound.Where(r => r.CastingDate == d).Sum(r => r.Failures);
            string status;
            if (cast is null) status = f > 0 ? "NoCastRecord" : "NoCastingRecord";
            else if (cast == 0) status = "NoCasting";
            else if (lastTest is null || d > lastTest) status = "AwaitingTests";
            else if (d > lastTest.Value.AddDays(-provisionalDays)) status = "Provisional";
            else status = "Covered";
            double? per100 = die is null && cast is > 0 && status is "Covered" or "Provisional" ? 100.0 * f / cast.Value : null;   // per die: no per-date cast count
            dates.Add(new LeakCastingDateDto(d, cast, f, per100, status));
        }

        // ---- test days: a failure-only tracker cannot show that every wheel passed ----
        var testDays = new List<LeakTestDayDto>();
        for (var d = b.PeriodFrom; d <= b.PeriodTo; d = d.AddDays(1))
        {
            var f = daily.Where(r => r.TestDate == d).Sum(r => r.Failures);
            var rec2 = t.TestDays.FirstOrDefault(x => x.TestDate == d && Same(x.Model, model)) ?? t.TestDays.FirstOrDefault(x => x.TestDate == d && x.Model is null);
            var status = lastTest is null || d > lastTest ? "AfterLastTest" : f > 0 ? "FailuresRecorded" : rec2?.Status == "Run" ? "RunNoFailures" : rec2?.Status == "NotRun" ? "NotRun" : "NoRecord";
            testDays.Add(new LeakTestDayDto(d, status, f));
        }

        // ---- dies ----
        var dieNames = die is null ? allDies : [die];
        var dieMachine = t.DieMachine.Where(r => Same(r.Model, model) && (die is null || Same(r.Die, die))).ToList();
        var untestedCast = castByDate.Where(kv => In(kv.Key, cf, ct) && lastTest is not null && kv.Key > lastTest).Sum(kv => kv.Value);
        var cohortCastAll = castByDate.Where(kv => In(kv.Key, cf, ct)).Sum(kv => kv.Value);
        var untestedShare = cohortCastAll > 0 ? (double)untestedCast / cohortCastAll : 0;
        var dies = dieNames.Select(die =>
        {
            var rows = t.CastByDie.Where(r => Same(r.Model, model) && Same(r.Die, die)).ToList();
            var match = rows.FirstOrDefault(r => r.From == cf && r.To == ct);
            var note = match is not null ? $"Wheels cast {D(cf)}–{D(ct)} (die matrix)" + (untestedShare > 0 ? $"; {untestedShare:P0} of them cast after the last test (provisional, understated)" : "")
                : rows.Count > 0 ? $"Die matrix covers {D(rows[0].From)}–{D(rows[0].To)}, not the selected cohort: counts only"
                : "No wheels-cast count for this die: counts only";
            var fc = cohortFound.Where(r => Same(r.Die, die)).Sum(r => r.Failures);
            var ftp = daily.Where(r => Same(r.Die, die) && In(r.TestDate, b.PeriodFrom, b.PeriodTo)).Sum(r => r.Failures);
            var machines = dieMachine.Where(r => Same(r.Die, die) && In(r.Date, cf, ct)).Select(r => r.Machine).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m, StringComparer.Ordinal).ToList();
            var attribution = suppressed.Contains(die) ? "Suppressed: tracker conflict" : machines.Count == 0 ? "No machine recorded" : "Recorded";
            return new LeakDieDto(die, match?.Cast, note, ftp, fc, match is { Cast: > 0 } ? 100.0 * fc / match.Cast : null,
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
        var rateDates = castByDate.Where(kv => kv.Key >= cf && kv.Key <= rateTo).ToList();
        int? cohortCast;
        if (die is null) cohortCast = rateDates.Count > 0 ? rateDates.Sum(kv => kv.Value) : null;
        else { var m = t.CastByDie.FirstOrDefault(r => Same(r.Model, model) && Same(r.Die, die) && r.From == cf && r.To == ct); cohortCast = m?.Cast; }
        var rateFailures = die is null ? cohortFound.Where(r => r.CastingDate <= rateTo).Sum(r => r.Failures) : cohortFailures;
        var tested = t.Tested.FirstOrDefault(r => Same(r.Model, model) && r.CastingFrom == cf && r.CastingTo == ct);
        double? testRate = null; string testNote;
        if (tested is { Tested: > 0 })
        {
            var f = cohortRows.Where(r => r.TestDate <= tested.TestedThrough).Sum(r => r.Failures);
            testRate = (double)f / tested.Tested;
            testNote = $"Leak-test failure rate: {N(f)} failures ÷ {N(tested.Tested)} wheels tested (each wheel tested once), tests through {D(tested.TestedThrough)}.";
        }
        else testNote = "Leak-test failure rate unavailable: the number of wheels tested from this cohort is not in the source.";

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
            $"Recent casting dates (within {provisionalDays} days of the last test, the lag that covers 90% of known failures) are provisional; later dates await tests.",
        };
        if (!rec.Verified) notes.Add("The tracker's Consolidate sheet and daily sheets disagree on some casting dates: see Reconciliation. Affected machine attribution is suppressed.");
        if (die is not null) notes.Add($"Die {die}: casting dates show failure counts only (wheels cast per die per date are not recorded); its rate uses the die matrix.");
        if (die is not null) measure = $"Known failures per 100 wheels cast on die {die}, cast {D(cf)}–{D(ct)} (die matrix), tests through {(lastTest is null ? "—" : D(lastTest.Value))}";
        return new AirLeakageDto(Header(ds, cf, ct, missing, notes), models, model, die, allDies, cf, ct, lastTest, provisionalDays, measure, rateFailures, cohortCast,
            cohortCast is > 0 ? 100.0 * rateFailures / cohortCast.Value : null, die is null && rateDates.Count > 0 ? cf : null, die is null && rateDates.Count > 0 ? rateTo : null, untestedShare,
            testRate, testNote, testPeriod, dies, dates, testDays,
            new LeakLagDto(known, median, p90, buckets), machinesOut, new LeakAttributionDto(cohortFailures, assigned, unknown, supp, cohortFailures > 0 ? (double)assigned / cohortFailures : null),
            comparison, rec);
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
    public sealed record CrParts(int WarmUp, int CastingDefects, int Setting, int Cr, int? Register, string Rule);

    /// <summary>The CR of a register day under the plant's exact-match rule.</summary>
    public static CrParts CrFor(AnalysisBundle b, RegisterDay r)
    {
        var stage = b.StageDefects.Where(x => x.Date == r.Date).ToList();
        var warm = r.WarmUp ?? stage.Where(x => x.DefectClass == DefectClasses.WarmUp).Sum(x => x.Quantity);
        var gdcRows = stage.Where(x => x.DefectClass == DefectClasses.CastingDefect).ToList();
        var defects = gdcRows.Count > 0 ? gdcRows.Sum(x => x.Quantity) : r.CastingDefects ?? 0;   // GDC Stage first (plant answer)
        var setting = r.MachineSetting ?? stage.Where(x => x.DefectClass == DefectClasses.MachineSetting).Sum(x => x.Quantity);
        var b0 = warm + defects;
        if (r.CrRegister is not int reg) return new CrParts(warm, defects, setting, b0 + setting, null, "NoRegister");
        if (reg == b0 + setting) return new CrParts(warm, defects, setting, reg, reg, setting == 0 ? "Matches" : "AlreadyIncluded");
        if (reg == b0) return new CrParts(warm, defects, setting, reg + setting, reg, "SettingAdded");
        return new CrParts(warm, defects, setting, reg, reg, "Unresolved");   // original register value kept and flagged
    }

    private static int Mr(AnalysisBundle b, RegisterDay r) => r.MrRegister ?? b.StageDefects.Where(x => x.Date == r.Date && x.DefectClass == DefectClasses.MachiningDefect).Sum(x => x.Quantity);
    private static int Cram(AnalysisBundle b, RegisterDay r) => (r.CramPt ?? b.StageDefects.Where(x => x.Date == r.Date && x.Stage == AnalysisStages.Pt && x.DefectClass == DefectClasses.Cram).Sum(x => x.Quantity))
        + (r.CramFinal ?? b.StageDefects.Where(x => x.Date == r.Date && x.Stage == AnalysisStages.Final && x.DefectClass == DefectClasses.Cram).Sum(x => x.Quantity));
    private static bool NoCasting(RegisterDay r) => r.NoCastingConfirmed && r.GdcProduction == 0;

    public static CastingLossDto CastingLoss(StoredAnalysisDataset ds, DateOnly from, DateOnly to)
    {
        var b = ds.Bundle;
        var days = b.Register.Where(r => In(r.Date, from, to)).OrderBy(r => r.Date).Select(r =>
        {
            var p = CrFor(b, r);
            double? share = r.GdcProduction is > 0 ? (double)p.WarmUp / r.GdcProduction.Value : null;   // that day's GDC production; undefined with no casting
            return new CastingLossDayDto(r.Date, r.GdcProduction, p.WarmUp, p.CastingDefects, p.Setting, p.Cr, p.Register, p.Rule, share, p.WarmUp > WarmUpTarget, NoCasting(r));
        }).ToList();
        var reg = b.Register.Where(r => In(r.Date, from, to)).ToList();
        long gdc = reg.Sum(r => (long)(r.GdcProduction ?? 0));
        var cr = days.Sum(d => d.Cr);
        // Rate numerators leave out days with a missing GDC count (as the period rate does); the CR total itself keeps every day.
        var crCounted = days.Where(d => d.GdcProduction is not null).Sum(d => d.Cr);
        var rejects = crCounted + reg.Where(r => r.GdcProduction is not null).Sum(r => (long)Mr(b, r) + Cram(b, r));
        var missing = new List<string>();
        var noGdc = reg.Where(r => r.GdcProduction is null).Select(r => D(r.Date)).ToList();
        if (noGdc.Count > 0) missing.Add("GDC production missing on " + string.Join(", ", noGdc) + ": no warm-up share there.");
        var notes = new List<string>
        {
            "CR = warm-up shots + casting defects (GDC Stage) + machine-setting rejects. Setting is a casting rejection booked to CR once.",
            "Register days: setting is added only where the register equals warm-up + casting defects; kept where it already equals base + setting; any other register value is unresolved and shown as recorded.",
            "Machining production is used as uploaded (gross or net of setting is still to be confirmed by the plant); no second deduction is made.",
        };
        // Fable check: the parts add up to CR except where a register day is unresolved (its CR is shown as recorded); the difference is stated.
        var parts = days.Sum(d => d.WarmUp + d.CastingDefects + d.Setting);
        return new CastingLossDto(Header(ds, from, to, missing, notes), days.Sum(d => d.WarmUp), days.Sum(d => d.CastingDefects), days.Sum(d => d.Setting), cr,
            days.Sum(d => d.CrRegister ?? 0), days.Where(d => d.Rule == "SettingAdded").Sum(d => d.Setting), days.Count(d => d.Rule == "Unresolved"), gdc,
            gdc > 0 ? (double)crCounted / gdc : null, gdc > 0 ? (double)rejects / gdc : null, OverallTarget, WarmUpTarget, days.Count(d => d.OverWarmUpTarget), days,
            cr - parts, crCounted, days.Where(d => d.GdcProduction is null).Select(d => d.Date).ToList(), rejects);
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

        var castRows = vols.Where(v => v.Basis == VolumeBases.Cast).ToList();
        Row("gdc", "GDC production", reg?.GdcProduction, SumOrNull(castRows.Select(v => v.Quantity)), "Register: GDC production", "Model-wise production: wheels cast", FromVol(castRows),
            reg is not null && NoCasting(reg) ? (castRows.Count == 0 ? "Confirmed no-casting day: the register shows 0; the model-wise sheet has no casting rows for this day."
                : castRows.Sum(v => v.Quantity) == 0 ? "Confirmed no-casting day: both sources show no casting." : null) : null);
        var warm = stage.Where(x => x.DefectClass == DefectClasses.WarmUp).ToList();
        Row("warmup", "Warm-up shots", reg?.WarmUp, SumOrNull(warm.Select(x => x.Quantity)), "Register: warm-up", "GDC Stage: warm-up column", FromStage(warm));
        var castDef = stage.Where(x => x.DefectClass == DefectClasses.CastingDefect).ToList();
        Row("castingdefects", "Casting defects", reg?.CastingDefects, SumOrNull(castDef.Select(x => x.Quantity)), "Register: casting defects", "GDC Stage: defect columns", FromStage(castDef));
        var setRows = stage.Where(x => x.DefectClass == DefectClasses.MachineSetting).ToList();
        Row("setting", "Machine setting", reg?.MachineSetting, SumOrNull(setRows.Select(x => x.Quantity)), "Register: machine setting", "Machining stage: setting column", FromStage(setRows));
        var crCalc = warm.Count + castDef.Count + setRows.Count == 0 ? (int?)null : warm.Sum(x => x.Quantity) + castDef.Sum(x => x.Quantity) + setRows.Sum(x => x.Quantity);
        string? crExplain = null;
        if (reg is not null)
        {
            var p = CrFor(b, reg);
            crExplain = p.Rule switch
            {
                "SettingAdded" => $"Register CR equals warm-up + casting defects; the plant rule adds the {p.Setting:N0} setting rejects (CR {p.Cr:N0}). Calculated is warm-up + defects + setting from the stage sheets.",
                "AlreadyIncluded" => "Register CR already includes machine setting; kept as recorded.",
                "Unresolved" => $"Register CR ({p.Register:N0}) equals neither warm-up + casting defects ({p.WarmUp + p.CastingDefects:N0}) nor that plus setting ({p.WarmUp + p.CastingDefects + p.Setting:N0}): unresolved, register value shown as recorded.",
                _ => null,
            };
            if (crExplain is not null && reg.CrRegister is not null && crCalc is not null && crCalc != reg.CrRegister && p.Rule != "Unresolved")
                crExplain += $" Difference: {crCalc - reg.CrRegister:+#,0;-#,0;0}.";
        }
        Row("cr", "CR (casting rejection)", reg?.CrRegister, crCalc, "Register: CR", "Warm-up + casting defects + setting (stage sheets)", FromStage(warm.Concat(castDef).Concat(setRows)), crExplain);
        var machRows = vols.Where(v => v.Basis == VolumeBases.MachiningProcessed).ToList();
        Row("machining", "Machining production", reg?.MachiningProduction, SumOrNull(machRows.Select(v => v.Quantity)), "Register: machining production (as uploaded)", "Model-wise production: machining pieces", FromVol(machRows));
        var mrRows = stage.Where(x => x.DefectClass == DefectClasses.MachiningDefect).ToList();
        Row("mr", "MR (machining rejection)", reg?.MrRegister, SumOrNull(mrRows.Select(x => x.Quantity)), "Register: MR", "Machining stage sheet", FromStage(mrRows));
        var ptRows = stage.Where(x => x.Stage == AnalysisStages.Pt && x.DefectClass == DefectClasses.Cram).ToList();
        Row("cram_pt", "CRAM found at PT", reg?.CramPt, SumOrNull(ptRows.Select(x => x.Quantity)), "Register: CRAM PT", "PT stage sheet", FromStage(ptRows));
        var finRows = stage.Where(x => x.Stage == AnalysisStages.Final && x.DefectClass == DefectClasses.Cram).ToList();
        Row("cram_final", "CRAM found at final", reg?.CramFinal, SumOrNull(finRows.Select(x => x.Quantity)), "Register: CRAM final", "Final stage sheet", FromStage(finRows));

        // Overall rejection of the day: (CR + MR + CRAM) ÷ GDC production. A confirmed no-casting day displays 0% (plant convention), neutral.
        string dayStatus, dayLabel;
        if (reg is null) { dayStatus = "AwaitingRegister"; dayLabel = "Awaiting register"; }
        else if (NoCasting(reg)) { dayStatus = "NoCasting"; dayLabel = "No casting"; }
        else if (reg.GdcProduction is null) { dayStatus = "MissingProductionCount"; dayLabel = "Missing production count"; }
        else { dayStatus = "Normal"; dayLabel = "Production day"; }
        if (reg is not null)
        {
            var p = CrFor(b, reg); var dayRejects = p.Cr + Mr(b, reg) + Cram(b, reg);
            decimal? calcRate = null; string expl;
            var calcParts = crCalc is not null && mrRows.Count > 0 && castRows.Count > 0 ? (crCalc.Value + mrRows.Sum(x => x.Quantity) + ptRows.Sum(x => x.Quantity) + finRows.Sum(x => x.Quantity), castRows.Sum(v => v.Quantity)) : ((int, int)?)null;
            if (NoCasting(reg))
                expl = $"No casting: the plant's daily display is 0%. This day's {dayRejects:N0} rejects count in the month total.";
            else if (reg.GdcProduction is null) expl = "Missing production count: no daily rate.";
            else
            {
                if (calcParts is { Item2: > 0 } cp) calcRate = Math.Round((decimal)cp.Item1 / cp.Item2, 6);
                // Fable check: three figures, each named: the register's own %, the month's figure (plant rule), and the independent one.
                var month = reg.GdcProduction > 0 ? (decimal)dayRejects / reg.GdcProduction.Value : 0;
                expl = $"(CR + MR + CRAM) ÷ GDC production. Register: {(reg.OverallRegister is decimal o ? (o * 100).ToString("0.00", Inv) + "%" : "not recorded")} (the plant's own figure)."
                    + $" Used in the month total, with the plant rule: {dayRejects:N0} ÷ {reg.GdcProduction:N0} = {(month * 100).ToString("0.00", Inv)}%."
                    + (calcParts is { Item2: > 0 } c2 ? $" Calculated from the stage sheets: {c2.Item1:N0} ÷ {c2.Item2:N0} = {((decimal)c2.Item1 / c2.Item2 * 100).ToString("0.00", Inv)}%." : "")
                    + (p.Rule == "SettingAdded" ? $" The register's % leaves out the {p.Setting:N0} setting rejects the rule adds to CR." : "");
            }
            var st = NoCasting(reg) ? "No casting" : reg.GdcProduction is null ? "Missing production count" : reg.OverallRegister is null ? "Not in register"
                : calcRate is null ? "No independent comparison available" : Math.Round(reg.OverallRegister.Value, 4) == Math.Round(calcRate.Value, 4) ? "Matched" : "Differs";
            var regRate = NoCasting(reg) ? 0m : reg.OverallRegister;
            rows.Add(new ReconRowDto("overall", "Overall rejection (day)", regRate, NoCasting(reg) ? null : calcRate,
                st is "Matched" or "Differs" ? calcRate - reg.OverallRegister : null, st, expl, "Register: overall %", "Stage sheets ÷ model-wise wheels cast", [], true));
        }
        else rows.Add(new ReconRowDto("overall", "Overall rejection (day)", null, null, null, "Awaiting register", "No register row for this production day yet.", "Register: overall %", "Stage sheets", [], true));

        var shiftNote = shift is null ? "The register is daily: it has no shift detail." :
            $"The register is daily: shift {shift} applies only to the live app records below. A daily register total is never shown as a shift total.";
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
        var days = new List<ReconDayDto>(); var awaiting = new List<DateOnly>(); var missingDays = new List<DateOnly>();
        long cr = 0, mr = 0, cram = 0, gdc = 0; int nc = 0, ncRej = 0, unresolved = 0, withReg = 0, missingRej = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var r = b.Register.FirstOrDefault(x => x.Date == d);
            if (r is null) { awaiting.Add(d); days.Add(new ReconDayDto(d, "AwaitingRegister", "Awaiting register", null, 0, null, "missing")); continue; }
            withReg++;
            var p = CrFor(b, r); var m = Mr(b, r); var c = Cram(b, r); var rej = p.Cr + m + c;
            if (p.Rule == "Unresolved") unresolved++;
            if (r.GdcProduction is null)
            {
                missingRej += rej; missingDays.Add(d);
                days.Add(new ReconDayDto(d, "MissingProductionCount", "Missing production count", null, rej, null, "missing")); continue;
            }
            cr += p.Cr; mr += m; cram += c; gdc += r.GdcProduction.Value;
            if (NoCasting(r)) { nc++; ncRej += rej; days.Add(new ReconDayDto(d, "NoCasting", "No casting", 0, rej, 0, "neutral")); }
            else days.Add(new ReconDayDto(d, "Normal", "Production day", r.GdcProduction, rej, r.GdcProduction > 0 ? (double)rej / r.GdcProduction.Value : null,
                r.GdcProduction > 0 && (double)rej / r.GdcProduction.Value <= OverallTarget ? "good" : "over"));
        }
        return new ReconPeriodDto(from, to, cr, mr, cram, gdc, gdc > 0 ? (double)(cr + mr + cram) / gdc : null, withReg, nc, ncRej, awaiting, days, unresolved, missingRej, missingDays);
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
        var machVols = b.Volumes.Where(v => In(v.Date, from, to) && v.Basis == VolumeBases.MachiningProcessed).ToList();
        long? pieces; string src;
        if (machVols.Count > 0) { pieces = machVols.Sum(v => (long)v.Quantity); src = "Model-wise production: machining pieces"; }
        else
        {
            var regs = b.Register.Where(r => In(r.Date, from, to) && r.MachiningProduction is not null).ToList();
            pieces = regs.Count > 0 ? regs.Sum(r => (long)r.MachiningProduction!.Value) : null; src = regs.Count > 0 ? "Register: machining production (as uploaded)" : "Not in the source";
        }
        var measures = new List<ReworkMeasureDto>();
        var ids = rows.Where(r => r.WheelId is not null).ToList();
        var allIds = rows.Count > 0 && ids.Count == rows.Count;
        measures.Add(allIds ? new ReworkMeasureDto("Unique wheels reworked", true, ids.Select(r => r.WheelId!).Distinct().Count(), "Distinct wheel identifiers.")
            : new ReworkMeasureDto("Unique wheels reworked", false, null, "Needs a wheel identifier on every rework row (the source records operations only). A wheel at welding and runout counts as two operations."));
        var withResult = rows.Where(r => r.Recovered is not null).ToList(); var pending = rows.Where(r => r.Recovered is null).Sum(r => r.Operations);
        measures.Add(withResult.Count > 0 ? new ReworkMeasureDto("Recovery yield", true, (double)withResult.Where(r => r.Recovered == true).Sum(r => r.Operations) / withResult.Sum(r => r.Operations),
                $"Recovered ÷ operations with a result. Pending (no result recorded): {pending:N0} operations.")
            : new ReworkMeasureDto("Recovery yield", false, null, $"Needs the recovery result of each operation. Pending: {pending:N0} operations."));
        measures.Add(allIds || rows.Any(r => r.Attempt is not null)
            ? new ReworkMeasureDto("Repeat attempts", true, allIds ? ids.GroupBy(r => r.WheelId).Count(g => g.Count() > 1) : rows.Where(r => r.Attempt > 1).Sum(r => r.Operations),
                allIds ? "Wheels reworked more than once." : "Operations recorded as a repeat attempt (attempt > 1); wheels are not identified, so this is not a wheel count.")
            : new ReworkMeasureDto("Repeat attempts", false, null, "Needs a wheel identifier or an attempt number."));
        var mins = rows.Where(r => r.Minutes is not null && r.Recovered == true).ToList();
        measures.Add(mins.Count > 0 && allIds ? new ReworkMeasureDto("Minutes per recovered wheel", true, (double)mins.Sum(r => r.Minutes!.Value) / mins.Select(r => r.WheelId).Distinct().Count(), "Rework minutes ÷ recovered wheels.")
            : new ReworkMeasureDto("Minutes per recovered wheel", false, null, "Needs minutes, a recovery result and a wheel identifier."));
        var missing = new List<string>();
        if (noModel > 0) missing.Add($"Model not recorded for {noModel:N0} operations.");
        if (!allIds) missing.Add("Wheel identifier: not recorded (operations only).");
        var notes = new List<string> { "Counts are rework OPERATIONS (plant answer, 30 Nov 2026): a wheel sent to welding and to runout counts twice." };
        return new ReworkDto(Header(ds, from, to, missing, notes), cause, total, pieces, src, pieces is > 0 ? 100.0 * total / pieces.Value : null,
            causes, byDate, byModel, noModel, measures, allCauses);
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
            int? unexplained = calc is not null && w.ClosingReported is int rep ? rep - calc : null;
            var parts = new List<string>();
            if (w.Cast == 0 && w.Transferred > 0) parts.Add($"No casting this day: machining drew {w.Transferred:N0} from opening stock ({w.Opening?.ToString("N0", Inv) ?? "not recorded"}).");
            parts.Add(calc is null ? "A movement is missing: closing stock cannot be calculated." : unexplained is null ? "No reported closing stock."
                : unexplained == 0 ? "Movements reconcile." : $"Unexplained difference {unexplained:+#,0;-#,0}: reported closing differs from opening + cast − transferred + adjustments.");
            var note = string.Join(" ", parts);
            return new WipStockDto(w.Date, w.Model, w.Opening, w.Cast, w.Transferred, w.Adjustments, w.ClosingReported, calc, unexplained,
                w.Status ?? b.InventoryStatus ?? "as recorded", note);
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
