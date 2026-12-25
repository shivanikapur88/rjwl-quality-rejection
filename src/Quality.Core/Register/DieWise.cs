using System.Globalization;
using System.Text.Json.Serialization;

namespace Quality.Core.Register;

/// <summary>
/// R127. The die-wise rejection report: casting-related rejection of each model and cavity over the casting production of the same cavity.
/// One row per pair of master ids, never per displayed cavity number. Rejects stay on the day they were found and production is the casting of
/// the same period, as the other reports count; whether the plant wants a casting-date cohort is an open decision. Machining MR is not in these
/// totals (the plant's cavity sheet has no MR block); the bridge to the plant rejection states it.
/// </summary>
public sealed record DieWiseReport(IReadOnlyList<DieWiseReport.Line> Lines)
{
    public const string CastingBlock = "Casting", AfterBlock = "After machining", WarmUp = "Warm-up shots", Above = "Rejects above casting";

    /// <param name="Casting">Defects found at GDC and Post Operations and the warm-up shots, by name.</param>
    /// <param name="After">Casting defects found at the Machine Shop, PT and FI, by name.</param>
    public sealed record Line(int? ModelId, int? DieId, string Model, string Cavity, bool Mapped, long? Production,
        IReadOnlyDictionary<string, long> Casting, IReadOnlyDictionary<string, long> After, long PostOps, string State, bool Unreadable = false)
    {
        /// <summary>At least one casting count of this row has no number.</summary>
        public bool Blank { get; init; }
        public long CastingTotal => Casting.Values.Sum();
        public long AfterTotal => After.Values.Sum();
        public long Total => CastingTotal + AfterTotal;
        public decimal? Percent => Mapped ? PlantRates.Percent(Total, Production) : null;
    }

    /// <summary>Which block of the plant's cavity sheet a reject belongs to; null: not a casting-related reject. Placing Post Operations with
    /// casting, and PT and FI with after-machining, is the register's proposal until the plant confirms it.</summary>
    public static string? Block(PostedFact f) => f.Kind != RegisterKinds.Rejection ? null : f.Payload.Category switch
    {
        RejectCategory.WarmUp or RejectCategory.Casting => CastingBlock,
        RejectCategory.CRAM => AfterBlock,
        _ => null,
    };
    public static string Defect(PostedFact f) => f.Payload.Category == RejectCategory.WarmUp ? WarmUp : string.IsNullOrWhiteSpace(f.Payload.Defect) ? "Not recorded" : f.Payload.Defect.Trim();

    public static DieWiseReport Build(IReadOnlyCollection<PostedFact> facts, Func<PostedFact, string?> stage, IReadOnlyList<ModelInfo> models, Func<PostedFact, bool>? conflict = null)
    {
        var names = models.ToDictionary(m => m.Id, m => m.ModelName);
        var dies = models.SelectMany(m => m.Dies).ToDictionary(d => (d.ModelId, d.Id));
        // two master cavities of one model can show the same number: they stay two rows, told apart by their id
        var twice = models.SelectMany(m => m.Dies).GroupBy(d => (d.ModelId, No: d.CavityNo.Trim().ToUpperInvariant())).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        bool Made(PostedFact f) => f.Kind == RegisterKinds.Production && f.Payload.ProductionStage == null && stage(f) == Stages.Gdc;
        static bool Idle(PostedFact f) => f.Payload.ModelId == null && f.Payload.DieId == null && f.Payload.Produced == 0;
        string Cavity(int? model, int? die, bool unreadable) => die is not int d ? unreadable ? "Unreadable" : "Not recorded" :
            !dies.TryGetValue((model ?? 0, d), out var x) ? $"#{d}" : twice.Contains((x.ModelId, x.CavityNo.Trim().ToUpperInvariant())) ? $"{x.CavityNo} (ID {d})" : x.CavityNo;
        var lines = new List<Line>();
        foreach (var g in facts.Where(f => Made(f) && !Idle(f) || Block(f) != null).GroupBy(f => (f.Payload.ModelId, f.Payload.DieId, Unreadable: f.Payload.DieId == null && f.Payload.CavityUnreadable == true)))
        {
            var mapped = g.Key.ModelId is int m && g.Key.DieId is int d && dies.ContainsKey((m, d));
            var made = g.Where(Made).ToArray(); var lost = g.Where(f => Block(f) != null && f.Payload.Quantity is > 0).ToArray();
            // as everywhere: a count without a number is missing, so the row has no production and no rate
            long? production = made.Length > 0 && made.All(f => f.Payload.Produced is not null) ? made.Sum(f => (long)f.Payload.Produced!.Value) : null;
            Dictionary<string, long> Sum(string block) => lost.Where(f => Block(f) == block).GroupBy(Defect, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Sum(f => (long)f.Payload.Quantity!.Value), StringComparer.Ordinal);
            var units = lost.Sum(f => (long)f.Payload.Quantity!.Value);
            var days = made.Where(f => f.Payload.Produced is not null).Select(f => f.ProductionDate).ToHashSet();
            // A reject found at GDC was cast that day: its cavity should have a count. One found later was cast on another day.
            var gap = lost.Any(f => f.Payload.DetectionStage == Stages.Gdc && !days.Contains(f.ProductionDate));
            // R128 (L13): two counts that contradict each other are said here as in every other casting table
            string[] flags = [mapped ? "" : "Mapping pending", conflict != null && made.Any(conflict) ? "Conflicting counts" : "", production == null ? units > 0 || made.Length > 0 ? "Missing production" : "" : production == 0 ? units > 0 ? "Rejects at zero" : "Zero production" :
                units > production ? Above : "", gap && production is not null ? ManagementReport.MissingDay : ""];
            lines.Add(new(g.Key.ModelId, g.Key.DieId, g.Key.ModelId is int id ? names.GetValueOrDefault(id, $"#{id}") : "Unassigned", Cavity(g.Key.ModelId, g.Key.DieId, g.Key.Unreadable), mapped, production,
                Sum(CastingBlock), Sum(AfterBlock), lost.Where(f => f.Payload.DetectionStage == Stages.PostOps && Block(f) == CastingBlock).Sum(f => (long)f.Payload.Quantity!.Value),
                flags.Any(x => x != "") ? string.Join(" · ", flags.Where(x => x != "")) : "Recorded", g.Key.Unreadable) { Blank = made.Any(f => f.Payload.Produced is null) });
        }
        return new(lines.OrderBy(x => x.Model, StringComparer.Ordinal).ThenBy(x => x.ModelId).ThenBy(x => int.TryParse(x.Cavity, out var n) ? n : int.MaxValue).ThenBy(x => x.Cavity, StringComparer.Ordinal).ThenBy(x => x.DieId).ToArray());
    }

    // ------------------------------------------------------------------------------------------------ the plant's cavity sheet
    // A model, B cavity, C casting production, D:AE casting defects with warm-up, AF total, AG:BN defects after machining, BO total, BP overall, BQ rate.
    public const int CastingFirst = 3, CastingLast = 30, CastingTotalAt = 31, AfterFirst = 32, AfterLast = 65, AfterTotalAt = 66, OverallAt = 67, RateAt = 68, FirstRow = 6;
    public const string SheetName = "Die-wise layout";

    /// <summary>The plant's columns AG to BN, the same at the Machine Shop, PT and FI.</summary>
    public static readonly IReadOnlyList<string> AfterHeads = ["C.I. RING UNCLEAN", "C.I. RING SHIFT", "C.I. RING CRACK", "C.I. RING BROKEN", "C.I. RING BLOW HOLE", "B.H ON RIM", "RIM PROFILE UNCLEAN", "HUB BEND", "B.H. ON HUB", "PIN DEEP",
        "LUG HEIGHT O/S /UNCLEAN", "OD UNCLEAN", "NON FILLING", "RISER CUT", "BORE SHIFT", "SPOKE B/H", "COLD SHOT", "CASTING CRACK", "BORE BLOW HOLE", "AIR LEAKAGE", "POROSITY", "DENT", "SHRINKAGE", "HARDNESS LOW", "BORE FACE U/C",
        "RISER FACE UNCLEAN", "OVER DIE COAT", "GAS BLOCK", "CATCHING", "RUN OUT", "SPOKE BEND", "PAINT PEEL OFF", "OVER DFT", "OTHERS"];

    /// <summary>The plant's own columns, each in its place, also where the register's list lacks one or has them in another order. A recorded name the
    /// plant has no column for is counted in the last one, which then reads "Other defects"; its own name is in the report's table. A list that
    /// shares no name with the plant's keeps its own order.</summary>
    /// <remarks>R129: a defect with an export name stands under that name, as in the DPR export. When the same name has two export names in one block,
    /// it stands under its own.</remarks>
    internal static IReadOnlyDictionary<string, string> ExportNames(IEnumerable<DefectOption> options, string category) => options.Where(o => o.Category == category)
        .GroupBy(o => DprReconcile.Norm(o.Name)).Where(g => g.Select(o => o.Heading.Trim()).Distinct(StringComparer.Ordinal).Count() == 1 && DprReconcile.Norm(g.First().Heading) != g.Key)
        .ToDictionary(g => g.Key, g => g.First().Heading.Trim());
    internal static List<string> Placed(IReadOnlyList<string> plant, IEnumerable<string> catalogue, IEnumerable<string> recorded)
    {
        var used = recorded.ToList(); var own = catalogue.Select(x => x.Trim()).ToList(); var known = plant.Select(DprReconcile.Norm).ToHashSet();
        if (!own.Concat(used).Any(x => x != WarmUp && known.Contains(DprReconcile.Norm(x)))) return Headings(own, used, plant.Count);
        return used.All(x => known.Contains(DprReconcile.Norm(x))) ? [.. plant] : [.. plant.Take(plant.Count - 1), Other];
    }

    /// <summary>The headings of one block in catalogue order. Every defect recorded has a column of its own, or is counted in the last one, "Other
    /// defects", when there are more names than columns: no quantity is left out.</summary>
    internal static List<string> Headings(IEnumerable<string> catalogue, IEnumerable<string> recorded, int room)
    {
        var used = recorded.ToHashSet(StringComparer.Ordinal);
        var known = catalogue.Select(x => x.Trim()).Distinct(StringComparer.Ordinal).ToList();
        var all = known.Concat(used.Except(known).Order(StringComparer.Ordinal)).ToList();
        if (all.Count <= room) return all;
        // not enough room: the recorded names come first, still in catalogue order
        var first = all.Where(used.Contains).Concat(all.Where(x => !used.Contains(x))).ToList();
        return used.Count <= room ? all.Where(first.Take(room).ToHashSet(StringComparer.Ordinal).Contains).ToList() : [.. first.Where(x => x != Other).Take(room - 1), Other];
    }
    public const string Other = "Other defects";

    public Xlsx.SheetBuilder Sheet(string title, IReadOnlyList<ModelInfo> models, IEnumerable<string> castingDefects, IEnumerable<string> afterDefects,
        (IReadOnlyDictionary<string, string> Casting, IReadOnlyDictionary<string, string> After)? exported = null)
    {
        string Named(bool casting, string name) => (casting ? exported?.Casting : exported?.After)?.GetValueOrDefault(DprReconcile.Norm(name)) ?? name;
        IReadOnlyDictionary<string, long> Heads(bool casting, IReadOnlyDictionary<string, long> block) => block.GroupBy(x => Named(casting, x.Key), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(x => x.Value), StringComparer.Ordinal);
        var casting = Placed([WarmUp, .. DprProfile.CastingHeads], [WarmUp, .. castingDefects.Select(n => Named(true, n))], Lines.SelectMany(x => Heads(true, x.Casting).Keys));
        var after = Placed(AfterHeads, afterDefects.Select(n => Named(false, n)), Lines.SelectMany(x => Heads(false, x.After).Keys));
        var widths = Enumerable.Repeat(9, RateAt + 1).ToArray();
        (widths[0], widths[1], widths[2], widths[CastingTotalAt], widths[AfterTotalAt], widths[OverallAt], widths[RateAt]) = (30, 14, 14, 13, 13, 13, 13);
        // a column without a heading stays in its place, narrow and in view: nothing is hidden, and the sums of the plant's layout hold
        var spare = Enumerable.Range(CastingFirst + casting.Count, CastingTotalAt - CastingFirst - casting.Count).Concat(Enumerable.Range(AfterFirst + after.Count, AfterTotalAt - AfterFirst - after.Count));
        foreach (var c in spare) widths[c] = 2;
        var sheet = new Xlsx.SheetBuilder(SheetName) { FrozenRows = FirstRow, ColumnWidths = [.. widths, 13, 34], MeasureRows = true };
        sheet.HeaderRows.Add(FirstRow - 1); sheet.VerticalRows.Add(FirstRow - 1); sheet.NoteRows.UnionWith([1, 2, 3, 4]);
        sheet.Merges.AddRange(["A1:L1", "A2:L2", "A3:L3", "A4:L4", "A5:L5"]);
        sheet.Set(0, 0, title).Set(1, 0, "OPEN REPORT INDEX    /    AF = sum of D to AE. BO = sum of AG to BN. BP = AF + BO. BQ = BP ÷ C.")
            .Set(2, 0, "Casting-related rejection only. Machining MR is not in BP. See Cavity and plant totals for the link to plant rejection.")
            .Set(3, 0, "Awaiting plant confirmation: Post Operations in D to AE, PT and FI in AG to BN, and period or casting-date basis.")
            .Set(4, 0, "A blank count is missing, not zero. A blank rate has no usable casting production.");
        int head = FirstRow - 1;
        sheet.Set(head, 0, "Model").Set(head, 1, "Cavity").Set(head, 2, "Casting production").Set(head, CastingTotalAt, "Total casting rejection").Set(head, AfterTotalAt, "Total after-machining rejection")
            .Set(head, OverallAt, "Overall cavity rejection").Set(head, RateAt, "Overall cavity rejection %").Set(head, RateAt + 1, "Of which Post Operations").Set(head, RateAt + 2, "Coverage");
        for (var i = 0; i < casting.Count; i++) sheet.Set(head, CastingFirst + i, casting[i]);
        for (var i = 0; i < after.Count; i++) sheet.Set(head, AfterFirst + i, after[i]);
        // every cavity of the master has a row, as on the plant's sheet: one without entries is blank
        var listed = Lines.Where(x => x.Mapped).Select(x => (x.ModelId!.Value, x.DieId!.Value)).ToHashSet();
        var empty = models.Where(m => m.IsActive).SelectMany(m => m.Dies.Where(d => d.IsActive && !listed.Contains((m.Id, d.Id))).Select(d => new Line(m.Id, d.Id, m.ModelName, d.CavityNo, true, null,
            new Dictionary<string, long>(), new Dictionary<string, long>(), 0, "No entries")));
        var rows = Lines.Concat(empty).Select(x => x with { Casting = Heads(true, x.Casting), After = Heads(false, x.After) }).OrderBy(x => x.Model, StringComparer.Ordinal).ThenBy(x => x.ModelId).ThenBy(x => int.TryParse(x.Cavity, out var n) ? n : int.MaxValue).ThenBy(x => x.Cavity, StringComparer.Ordinal).ThenBy(x => x.DieId).ToArray();
        void Totals(int r, long castingTotal, long afterTotal, long? made, bool rated)
        {
            var n = (r + 1).ToString(CultureInfo.InvariantCulture);
            sheet.Set(r, CastingTotalAt, new XlsxFormula($"SUM(D{n}:AE{n})", castingTotal)).Set(r, AfterTotalAt, new XlsxFormula($"SUM(AG{n}:BN{n})", afterTotal))
                .Set(r, OverallAt, new XlsxFormula($"AF{n}+BO{n}", castingTotal + afterTotal))
                .Set(r, RateAt, rated && made > 0 ? new XlsxFormula($"BP{n}/C{n}", (castingTotal + afterTotal) / (decimal)made.Value, true) : null);
        }
        // each recorded name has exactly one column: its own, else the one that differs in case or spaces only, else the last one
        static string Place(IReadOnlyList<string> heads, string name) => heads.Contains(name) ? name : heads.FirstOrDefault(h => DprReconcile.Norm(h) == DprReconcile.Norm(name)) ?? Other;
        static long Value(IReadOnlyDictionary<string, long> block, IReadOnlyList<string> heads, string head) => block.Where(x => Place(heads, x.Key) == head).Sum(x => x.Value);
        for (var i = 0; i < rows.Length; i++)
        {
            var x = rows[i]; var r = FirstRow + i;
            sheet.Set(r, 0, x.Model).Set(r, 1, x.Cavity).Set(r, 2, x.Production);
            for (var c = 0; c < casting.Count; c++) if (Value(x.Casting, casting, casting[c]) is > 0 and var q) sheet.Set(r, CastingFirst + c, q);
            for (var c = 0; c < after.Count; c++) if (Value(x.After, after, after[c]) is > 0 and var q) sheet.Set(r, AfterFirst + c, q);
            Totals(r, x.CastingTotal, x.AfterTotal, x.Production, x.Mapped);
            sheet.Set(r, RateAt + 1, x.PostOps).Set(r, RateAt + 2, x.State);
            if (x.State is not ("Recorded" or "No entries")) sheet.WarningCells.Add((r, RateAt + 2));
        }
        int last = FirstRow + rows.Length;
        if (rows.Length > 0)
        {
            sheet.TotalRows.Add(last); sheet.Set(last, 0, "Total");
            void Sum(int c, long v) { var l = Xlsx.ColName(c); sheet.Set(last, c, new XlsxFormula($"SUM({l}{FirstRow + 1}:{l}{last})", v)); }
            long? made = Lines.Any(x => x.Blank) || !rows.Any(x => x.Production is not null) ? null : rows.Sum(x => x.Production ?? 0);
            if (made is long m) Sum(2, m);
            for (var c = 0; c < casting.Count; c++) Sum(CastingFirst + c, rows.Sum(x => Value(x.Casting, casting, casting[c])));
            for (var c = 0; c < after.Count; c++) Sum(AfterFirst + c, rows.Sum(x => Value(x.After, after, after[c])));
            Totals(last, rows.Sum(x => x.CastingTotal), rows.Sum(x => x.AfterTotal), made, true);
            Sum(RateAt + 1, rows.Sum(x => x.PostOps));
        }
        for (var c = 1; c <= RateAt + 1; c++) sheet.RightHeaders.Add((head, c));
        return sheet;
    }
}

public sealed partial record ManagementReport
{
    public const string DieWise = "Die-wise rejection";
    /// <summary>The same figures in the plant's column layout, for the workbook. The tables carry everything the screen shows.</summary>
    [JsonIgnore] internal (DieWiseReport Report, IReadOnlyList<ModelInfo> Models, string[] Casting, string[] After,
        (IReadOnlyDictionary<string, string> Casting, IReadOnlyDictionary<string, string> After) Aliases)? CavitySheet { get; private set; }

    private void AddDieWise(PlantContext x, IReadOnlyList<ModelInfo> models, IReadOnlyList<DefectOption>? catalogue)
    {
        var report = DieWiseReport.Build(x.Facts, x.Stage, models, x.CastingConflict); var q = PlantRates.Of(x.Facts, x.Stage);
        string[] Names(params string[] categories) => (catalogue ?? []).Where(o => categories.Contains(o.Category)).OrderBy(o => o.SortOrder).ThenBy(o => o.Id).Select(o => o.Name).Distinct(StringComparer.Ordinal).ToArray();
        CavitySheet = (report, models, Names(RejectCategory.Casting), Names(RejectCategory.CRAM),
            (DieWiseReport.ExportNames(catalogue ?? [], RejectCategory.Casting), DieWiseReport.ExportNames(catalogue ?? [], RejectCategory.CRAM)));
        var table = new ManagementTable(DieWise, ["Model", "Cavity", "Casting production", "Total casting rejection", "Of which Post Operations", "Total after-machining rejection",
            "Overall cavity rejection", "Overall cavity rejection %", "Coverage"], []);
        Tables.Add(table);
        foreach (var l in report.Lines) table.Rows.Add([l.Model, l.Cavity, l.Production, l.CastingTotal, l.PostOps, l.AfterTotal, l.Total, l.Percent, l.State]);
        long total = report.Lines.Sum(l => l.Total);
        if (report.Lines.Count > 0)
            table.Rows.Add(["Total", null, q.Casting, report.Lines.Sum(l => l.CastingTotal), report.Lines.Sum(l => l.PostOps), report.Lines.Sum(l => l.AfterTotal), total, PlantRates.Percent(total, q.Casting),
                report.Lines.Any(l => l.State != "Recorded") ? "Review required" : "Recorded"]);

        table.Detail("Cavity and plant totals", "Measure", "Quantity", "Calculation").Rows.AddRange([
            ["Overall cavity rejection", total, "Casting rejection + after-machining casting rejection"],
            ["Actual MR", q.Mr, "Machining rejection. Not in the cavity total."],
            ["Plant rejection", q.Plant, "Overall cavity rejection + actual MR"]]);

        var byDefect = table.Detail("Cavity rejection by defect", "Model", "Cavity", "Block", "Defect", "Rejects");
        foreach (var l in report.Lines)
            foreach (var (block, values) in new[] { (DieWiseReport.CastingBlock, l.Casting), (DieWiseReport.AfterBlock, l.After) })
                foreach (var (defect, n) in values.OrderByDescending(v => v.Value).ThenBy(v => v.Key, StringComparer.Ordinal))
                    byDefect.Rows.Add([l.Model, l.Cavity, block, defect, n]);

        var label = report.Lines.ToDictionary(l => (l.ModelId, l.DieId, l.Unreadable), l => (l.Model, l.Cavity));
        var behind = table.Detail("Bookings behind cavity rejection", "Model", "Cavity", "Block", "Defect", "Day", "Shift", "Stage", "Rejects", "Booking");
        foreach (var f in x.Facts.Where(f => DieWiseReport.Block(f) != null && f.Payload.Quantity is > 0)
            .Select(f => (Fact: f, Name: label[(f.Payload.ModelId, f.Payload.DieId, f.Payload.DieId == null && f.Payload.CavityUnreadable == true)]))
            .OrderBy(r => r.Name.Model, StringComparer.Ordinal).ThenBy(r => r.Name.Cavity, StringComparer.Ordinal).ThenBy(r => r.Fact.ProductionDate).ThenBy(r => r.Fact.ShiftCode, StringComparer.Ordinal).ThenBy(r => r.Fact.SubmissionId))
            behind.Rows.Add([f.Name.Model, f.Name.Cavity, DieWiseReport.Block(f.Fact), DieWiseReport.Defect(f.Fact), f.Fact.ProductionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), f.Fact.ShiftCode,
                f.Fact.Payload.DetectionStage ?? "Unknown", f.Fact.Payload.Quantity, f.Fact.SubmissionId.ToString("D")]);
    }
}
