namespace Quality.Core.Register;

/// <summary>
/// Stage B3: the month in the shape of the plant's Daily Production Rejection Report (DPR) workbook. Built from the register's
/// approved entries (<see cref="RegisterDpr.Build"/>), or read from the plant's own workbook (<see cref="DprWorkbook.Read"/>), so
/// the two can be reconciled figure by figure (<see cref="DprReconcile"/>) while the sheets and the register run in parallel.
/// The same summary is written as a DPR workbook the morning dashboard's "Upload sheets" reads (<see cref="DprWorkbook.Write"/>)
/// and as the app's analysis dataset (<see cref="RegisterAnalysis.Bundle"/>).
/// A null figure is "nothing recorded", never 0.
/// </summary>
public static class DprSheets
{
    public const string Trends = "Rej. Trends", Gdc = "GDC Stage", Mr = "Machine shop MR", CramMc = "Machine shop CRAM", Pt = "PT", Fi = "FI", Rework = "Detailed Rework Data";
    public static readonly IReadOnlyList<string> Stage = [Gdc, Mr, CramMc, Pt, Fi];
    /// <summary>The DPR stage sheet of a register reject (warm-up and casting at GDC; setting and MR in machining; CRAM where found).</summary>
    public static string? ForReject(string? category, string? detection) => category switch
    {
        RejectCategory.WarmUp or RejectCategory.Casting => Gdc,
        RejectCategory.Setting or RejectCategory.MR => Mr,
        RejectCategory.CRAM => detection switch { Stages.Machining => CramMc, Stages.PreTreatment => Pt, Stages.Final => Fi, _ => null },
        _ => null,
    };
    /// <summary>The DPR sheet of a defect option (db/19 SourceSheet), by register stage and category.</summary>
    public static string ForOption(DefectOption o) => o.SourceSheet;
}

/// <summary>One day of "Rej. Trends". CR = warm-up + casting defects + machine setting (setting is booked once, under CR).
/// Machining production is NET of setting, as the register counts it and as "Rej. Trends" keeps it.</summary>
public sealed record DprDay(DateOnly Date, int? GdcProduction, int? WarmUp, int? CastingDefects, int? MachineSetting, int? MachiningProduction, int? Mr,
    int? CramMachining, int? CramPt, int? CramFinal, int? CrRecorded = null, int? CramRecorded = null)
{
    /// <summary>CR as the register computes it, or (read from a workbook) as "Rej. Trends" records it.</summary>
    public int? Cr => CrRecorded ?? (GdcProduction is null && WarmUp is null && CastingDefects is null && MachineSetting is null ? null : (WarmUp ?? 0) + (CastingDefects ?? 0) + (MachineSetting ?? 0));
    public int? Cram => CramRecorded ?? (CramMachining is null && CramPt is null && CramFinal is null ? null : (CramMachining ?? 0) + (CramPt ?? 0) + (CramFinal ?? 0));
}

/// <summary>One model row of a stage sheet on one day. Processed = column D (GDC production; "received" in machining, which is
/// net production + setting). Defects are keyed by the sheet's column heading.</summary>
public sealed record DprStageRow(DateOnly Date, string Sheet, string Model, int? Processed, int WarmUp, IReadOnlyDictionary<string, int> Defects, int Setting)
{
    public int Rejected => Defects.Values.Sum() + (Sheet == DprSheets.Gdc ? WarmUp : 0);
}

/// <summary>Rework operations of one day, as Detailed Rework Data keeps them: by stage and operation ("PT Welding",
/// "FI Casting") and, for final casting and paint rework, by cause.</summary>
public sealed record DprReworkRow(DateOnly Date, string Stage, string Operation, string? Cause, int Operations)
{
    public string Key => Cause is null ? $"{Stage} {Operation}" : $"{Stage} {Operation}: {Cause}";
}

public sealed record DprMonth(string Month, IReadOnlyList<DprDay> Days, IReadOnlyList<DprStageRow> Rows, IReadOnlyList<DprReworkRow> Rework, IReadOnlyList<string> Notes)
{
    public DateOnly First => DateOnly.ParseExact(Month + "-01", "yyyy-MM-dd");
    public DateOnly Last => First.AddMonths(1).AddDays(-1);
}

/// <summary>Builds the DPR month from the register's approved (posted) facts.</summary>
public static class RegisterDpr
{
    public const string NoModel = "(no model)";

    /// <param name="facts">posted facts of the month (the amended view)</param>
    /// <param name="included">the days to export (shifts closed); every other day with entries is named in the notes</param>
    public static DprMonth Build(string month, IReadOnlyList<PostedFact> facts, ISet<DateOnly> included, ISet<int> castingShops, ISet<int> machiningShops,
        Func<int?, string> modelName, IReadOnlyDictionary<DateOnly, string>? omitted = null)
    {
        var first = DateOnly.ParseExact(month + "-01", "yyyy-MM-dd"); var last = first.AddMonths(1).AddDays(-1);
        var inMonth = facts.Where(f => f.ProductionDate >= first && f.ProductionDate <= last).ToList();
        var notes = new List<string>();
        foreach (var (d, why) in (omitted ?? new Dictionary<DateOnly, string>()).OrderBy(x => x.Key)) notes.Add($"{d:d MMM yyyy} left out: {why}");
        var days = new List<DprDay>(); var rows = new List<DprStageRow>(); var rework = new List<DprReworkRow>();
        foreach (var date in inMonth.Select(f => f.ProductionDate).Distinct().OrderBy(d => d))
        {
            if (!included.Contains(date)) continue;
            var day = inMonth.Where(f => f.ProductionDate == date).ToList();
            var gdcProd = day.Where(f => f.Kind == RegisterKinds.Production && castingShops.Contains(f.ShopId)).ToList();
            var mcProd = day.Where(f => f.Kind == RegisterKinds.Production && machiningShops.Contains(f.ShopId)).ToList();
            var rej = day.Where(f => f.Kind == RegisterKinds.Rejection).ToList();
            int Sum(IEnumerable<PostedFact> x) => x.Sum(f => f.Payload.Quantity ?? 0);
            IEnumerable<PostedFact> Cat(string c, string? det = null) => rej.Where(f => f.Payload.Category == c && (det is null || f.Payload.DetectionStage == det));
            bool gdcAny = gdcProd.Count > 0 || Cat(RejectCategory.WarmUp).Any() || Cat(RejectCategory.Casting).Any();
            bool mcAny = mcProd.Count > 0 || Cat(RejectCategory.MR).Any() || Cat(RejectCategory.Setting).Any() || Cat(RejectCategory.CRAM, Stages.Machining).Any();
            bool ptAny = Cat(RejectCategory.CRAM, Stages.PreTreatment).Any(), fiAny = Cat(RejectCategory.CRAM, Stages.Final).Any();
            days.Add(new DprDay(date,
                gdcProd.Count > 0 ? gdcProd.Sum(f => f.Payload.Produced ?? 0) : null,
                gdcAny ? Sum(Cat(RejectCategory.WarmUp)) : null,
                gdcAny ? Sum(Cat(RejectCategory.Casting)) : null,
                mcAny ? Sum(Cat(RejectCategory.Setting)) : null,
                mcProd.Count > 0 ? mcProd.Sum(f => f.Payload.Produced ?? 0) : null,
                mcAny ? Sum(Cat(RejectCategory.MR)) : null,
                mcAny ? Sum(Cat(RejectCategory.CRAM, Stages.Machining)) : null,
                mcAny || ptAny ? Sum(Cat(RejectCategory.CRAM, Stages.PreTreatment)) : null,
                mcAny || ptAny || fiAny ? Sum(Cat(RejectCategory.CRAM, Stages.Final)) : null));

            // stage-sheet rows: one per model and sheet
            var keys = new HashSet<(string Sheet, string Model)>();
            foreach (var f in gdcProd) keys.Add((DprSheets.Gdc, modelName(f.Payload.ModelId)));
            foreach (var f in mcProd) { keys.Add((DprSheets.Mr, modelName(f.Payload.ModelId))); keys.Add((DprSheets.CramMc, modelName(f.Payload.ModelId))); }
            foreach (var f in rej) if (DprSheets.ForReject(f.Payload.Category, f.Payload.DetectionStage) is string s) keys.Add((s, modelName(f.Payload.ModelId)));
            foreach (var (sheet, model) in keys.OrderBy(k => DprSheets.Stage.ToList().IndexOf(k.Sheet)).ThenBy(k => k.Model, StringComparer.OrdinalIgnoreCase))
            {
                bool Mine(PostedFact f) => modelName(f.Payload.ModelId) == model;
                var mine = rej.Where(f => Mine(f) && DprSheets.ForReject(f.Payload.Category, f.Payload.DetectionStage) == sheet).ToList();
                var defects = mine.Where(f => f.Payload.Category is RejectCategory.Casting or RejectCategory.MR or RejectCategory.CRAM)
                    .GroupBy(f => f.Payload.Defect ?? "").ToDictionary(g => g.Key, g => g.Sum(f => f.Payload.Quantity ?? 0));
                var warm = sheet == DprSheets.Gdc ? mine.Where(f => f.Payload.Category == RejectCategory.WarmUp).Sum(f => f.Payload.Quantity ?? 0) : 0;
                var setting = sheet == DprSheets.Mr ? mine.Where(f => f.Payload.Category == RejectCategory.Setting).Sum(f => f.Payload.Quantity ?? 0) : 0;
                int? processed = sheet switch
                {
                    DprSheets.Gdc => gdcProd.Where(Mine).ToList() is { Count: > 0 } g ? g.Sum(f => f.Payload.Produced ?? 0) : null,
                    // "received" in machining: net production + the setting rejects of the model that day (net = received - setting)
                    DprSheets.Mr or DprSheets.CramMc => mcProd.Where(Mine).ToList() is { Count: > 0 } m
                        ? m.Sum(f => f.Payload.Produced ?? 0) + rej.Where(f => Mine(f) && f.Payload.Category == RejectCategory.Setting).Sum(f => f.Payload.Quantity ?? 0) : null,
                    _ => null,
                };
                rows.Add(new DprStageRow(date, sheet, model, processed, warm, defects, setting));
            }
            foreach (var f in day.Where(f => f.Kind == RegisterKinds.Rework))
                rework.Add(new DprReworkRow(date, f.Payload.ReworkStage ?? "", f.Payload.ReworkOperation ?? "", string.IsNullOrWhiteSpace(f.Payload.Defect) ? null : f.Payload.Defect, f.Payload.Operations ?? 0));
        }
        if (rows.Any(r => r.Model == NoModel)) notes.Add("Some entries name no model; they are on rows called \"(no model)\".");
        rework = rework.GroupBy(r => (r.Date, r.Stage, r.Operation, r.Cause)).Select(g => g.First() with { Operations = g.Sum(x => x.Operations) }).OrderBy(r => r.Date).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();
        return new DprMonth(month, days, rows, rework, notes);
    }
}

/// <summary>One compared figure. Status: Agree, Differs, "Register only" (the sheet has nothing there), "Sheet only" (the
/// register has nothing there).</summary>
public sealed record ReconLine(string Level, DateOnly? Date, string Figure, int? Register, int? Sheet, string Status)
{
    public int? Difference => Register is int r && Sheet is int s ? r - s : null;
}

public sealed record ReconSummary(string Month, int Compared, int Agree, int Differ, int RegisterOnly, int SheetOnly, IReadOnlyList<DateOnly> DaysCompared,
    IReadOnlyList<DateOnly> DaysWithDifferences, IReadOnlyList<ReconLine> Lines, IReadOnlyList<string> Notes)
{
    public bool AllAgree => Differ == 0 && RegisterOnly == 0 && SheetOnly == 0 && Compared > 0;
    public string Verdict => Compared == 0 ? "Nothing to compare: the register and the sheets share no day in this month."
        : AllAgree ? $"The register and the sheets agree on all {Compared} figures compared."
        : $"{Differ + RegisterOnly + SheetOnly} of {Compared} figures do not agree, on {DaysWithDifferences.Count} day{(DaysWithDifferences.Count == 1 ? "" : "s")}.";
}

/// <summary>
/// Register against the plant's sheets, for the days both cover: the "Rej. Trends" figures day by day, the stage sheets'
/// totals day by day (casting defects, CRAM where found), each model's production and rejects by sheet and day, each defect's
/// month total by sheet and model, and rework operations by day. Model and defect names are compared ignoring case, spaces and
/// quotes, as the dashboard reads them.
/// </summary>
public static class DprReconcile
{
    public static string Norm(string s) => string.Join(' ', s.Replace("'", "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    public static ReconSummary Compare(DprMonth register, DprMonth sheet, ISet<DateOnly>? onlyDays = null)
    {
        var notes = new List<string>();
        if (register.Month != sheet.Month) notes.Add($"The register month is {register.Month}; the workbook's is {sheet.Month}. Only common days are compared.");
        var regDays = register.Days.Select(d => d.Date).ToHashSet(); var sheetDays = sheet.Days.Select(d => d.Date).ToHashSet();
        var days = regDays.Intersect(sheetDays).Where(d => onlyDays is null || onlyDays.Contains(d)).OrderBy(d => d).ToList();
        foreach (var d in regDays.Except(sheetDays).OrderBy(d => d)) notes.Add($"{d:d MMM}: in the register, not in the workbook's Rej. Trends (not compared).");
        foreach (var d in sheetDays.Except(regDays).OrderBy(d => d)) notes.Add($"{d:d MMM}: in the workbook, not exported by the register (open shifts or no entries; not compared).");
        notes.AddRange(sheet.Notes.Select(n => "Workbook: " + n));
        var set = days.ToHashSet(); var lines = new List<ReconLine>();
        void Add(string level, DateOnly? date, string figure, int? r, int? s)
        {
            if (r is null && s is null) return;
            var status = r is null ? "Sheet only" : s is null ? "Register only" : r == s ? "Agree" : "Differs";
            // a recorded 0 against an empty cell is not a difference worth naming in the stage sheets (an empty count cell is nothing booked)
            if (level != "Day" && ((r ?? 0) == 0 && (s ?? 0) == 0)) return;
            lines.Add(new ReconLine(level, date, figure, r, s, status));
        }
        foreach (var d in days)
        {
            var a = register.Days.First(x => x.Date == d); var b = sheet.Days.First(x => x.Date == d);
            Add("Day", d, "GDC production", a.GdcProduction, b.GdcProduction);
            Add("Day", d, "Warm-up", a.WarmUp, b.WarmUp);
            Add("Day", d, "Machine setting", a.MachineSetting, b.MachineSetting);
            Add("Day", d, "CR (warm-up + casting defects + setting)", a.Cr, b.Cr);
            Add("Day", d, "Machining production (net of setting)", a.MachiningProduction, b.MachiningProduction);
            Add("Day", d, "MR", a.Mr, b.Mr);
            Add("Day", d, "CRAM (machining + PT + final)", a.Cram, b.Cram);
            int? Tot(DprMonth m, string sh, Func<DprStageRow, int> f) => m.Rows.Where(r => r.Date == d && r.Sheet == sh).ToList() is { Count: > 0 } x ? x.Sum(f) : null;
            Add("Day", d, "Casting defects (GDC Stage)", Tot(register, DprSheets.Gdc, r => r.Defects.Values.Sum()), Tot(sheet, DprSheets.Gdc, r => r.Defects.Values.Sum()));
            Add("Day", d, "CRAM found at machining (Machine shop CRAM)", Tot(register, DprSheets.CramMc, r => r.Rejected), Tot(sheet, DprSheets.CramMc, r => r.Rejected));
            Add("Day", d, "CRAM found at PT", Tot(register, DprSheets.Pt, r => r.Rejected), Tot(sheet, DprSheets.Pt, r => r.Rejected));
            Add("Day", d, "CRAM found at final (FI)", Tot(register, DprSheets.Fi, r => r.Rejected), Tot(sheet, DprSheets.Fi, r => r.Rejected));
        }
        // each model by sheet and day: production (column D) and rejects
        var modelKeys = register.Rows.Concat(sheet.Rows).Where(r => set.Contains(r.Date)).Select(r => (r.Date, r.Sheet, M: Norm(r.Model))).Distinct()
            .OrderBy(k => k.Date).ThenBy(k => DprSheets.Stage.ToList().IndexOf(k.Sheet)).ThenBy(k => k.M, StringComparer.Ordinal).ToList();
        foreach (var (date, sh, m) in modelKeys)
        {
            DprStageRow[] Of(DprMonth x) => x.Rows.Where(r => r.Date == date && r.Sheet == sh && Norm(r.Model) == m).ToArray();
            var ra = Of(register); var rb = Of(sheet);
            int? P(DprStageRow[] x) => x.Length == 0 || x.All(r => r.Processed is null) ? null : x.Sum(r => r.Processed ?? 0);
            int? R(DprStageRow[] x) => x.Length == 0 ? null : x.Sum(r => r.Rejected);
            if (sh is DprSheets.Gdc or DprSheets.Mr or DprSheets.CramMc) Add("Model", date, $"{sh} · {m} · {(sh == DprSheets.Gdc ? "production" : "received")}", P(ra), P(rb));
            Add("Model", date, $"{sh} · {m} · rejects{(sh == DprSheets.Gdc ? " (with warm-up)" : "")}", R(ra), R(rb));
            if (sh == DprSheets.Mr) Add("Model", date, $"{sh} · {m} · setting", ra.Length == 0 ? null : ra.Sum(r => r.Setting), rb.Length == 0 ? null : rb.Sum(r => r.Setting));
        }
        // each defect's total over the compared days, by sheet and model
        var defKeys = register.Rows.Concat(sheet.Rows).Where(r => set.Contains(r.Date)).SelectMany(r => r.Defects.Keys.Select(k => (r.Sheet, M: Norm(r.Model), D: Norm(k)))).Distinct()
            .OrderBy(k => DprSheets.Stage.ToList().IndexOf(k.Sheet)).ThenBy(k => k.M, StringComparer.Ordinal).ThenBy(k => k.D, StringComparer.Ordinal).ToList();
        foreach (var (sh, m, dn) in defKeys)
        {
            int? Q(DprMonth x)
            {
                var v = x.Rows.Where(r => set.Contains(r.Date) && r.Sheet == sh && Norm(r.Model) == m).SelectMany(r => r.Defects.Where(kv => Norm(kv.Key) == dn)).Select(kv => kv.Value).ToList();
                return v.Count == 0 ? null : v.Sum();
            }
            Add("Defect", null, $"{sh} · {m} · {dn}", Q(register), Q(sheet));
        }
        // rework operations by day and operation (and cause)
        var rwKeys = register.Rework.Concat(sheet.Rework).Where(r => set.Contains(r.Date)).Select(r => (r.Date, K: Norm(r.Key))).Distinct().OrderBy(k => k.Date).ThenBy(k => k.K, StringComparer.Ordinal).ToList();
        foreach (var (date, k) in rwKeys)
        {
            int? O(DprMonth x) => x.Rework.Where(r => r.Date == date && Norm(r.Key) == k).ToList() is { Count: > 0 } v ? v.Sum(r => r.Operations) : null;
            Add("Rework", date, "Rework operations · " + k, O(register), O(sheet));
        }
        var bad = lines.Where(l => l.Status != "Agree").ToList();
        var badDays = bad.Where(l => l.Date is not null).Select(l => l.Date!.Value).Distinct().OrderBy(d => d).ToList();
        return new ReconSummary(sheet.Month, lines.Count, lines.Count(l => l.Status == "Agree"), lines.Count(l => l.Status == "Differs"), lines.Count(l => l.Status == "Register only"),
            lines.Count(l => l.Status == "Sheet only"), days, badDays, lines, notes);
    }
}
