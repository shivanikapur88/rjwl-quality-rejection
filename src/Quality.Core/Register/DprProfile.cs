using System.Globalization;
using System.Text.RegularExpressions;

namespace Quality.Core.Register;

/// <summary>
/// R127. The two layouts of the plant's "Rej. Trends" sheet. They use some of the same columns for different things: column S is the setting
/// counted in CR on the earlier sheet and the setting wheels on the new one; column T is the rejects left out of the rate on the earlier sheet and
/// the total plant rejection on the new one. A workbook is therefore recognised by its first day row and its headings, never by its name, and one
/// that fits neither layout exactly is refused with the cell that decided it.
/// </summary>
public sealed record DprProfile(string Version, int FirstRow)
{
    public static readonly DprProfile Earlier = new("earlier", DprLayout.TrendsFirstRow), StageWise = new("stage-wise-1", 45);
    public bool IsStageWise => this == StageWise;
    /// <summary>R128 (WS5): the layout's name on the workbook and on the screen.</summary>
    public string Title => IsStageWise ? "New plant layout (stage-wise)" : "Earlier plant layout";
    /// <summary>The published morning dashboard reads the earlier layout only (decision 35). It refuses this one: column AE of "GDC Stage" is not the rejected quantity there.</summary>
    public bool DashboardReads => !IsStageWise;
    public const string Marker = "Layout version: ", PostOps = "Post Operation", WarmUps = "Warm-Up shot details", CramAll = "CRAM+PT+FI", CramDays = "CRAM by day", NetHead = "Machining production (excluding setting)";

    // columns of the new layout (0-based) that the earlier one does not have, or has with another meaning
    public const int CrRate = 3, CrTarget = 4, HeatTreated = 5, MrRate = 8, MrTarget = 9, CramRate = 11, CramTarget = 12, PlantRate = 13, PlantTarget = 14, SettingWheels = 18, PlantTotal = 19;

    /// <summary>The casting defects of the plant's new sheets "GDC Stage" and "Post Operation", in the order of their columns F to AF. The earlier sheet has
    /// neither crack column, so everything after them stands two columns further left there: a defect is always found by its heading, never by its
    /// position.</summary>
    public static readonly IReadOnlyList<string> CastingHeads = ["Bore B/H", "Spoke B.H", "Rim Non Filling", "Hub Non Filling", "Pin Deep", "CI Ring Crack", "Hub Crack", "Spoke Crack", "Spk Non-Filling",
        "Spoke Bend", "Cold Shot", "Gate Broken", "Hub Bend", "Riser Cut", "Gas Block", "Casting Jam", "Hub B/H", "CI Ring Shift", "CI Ring Flash", "Rim Bend/Casting bend", "Dent", "Shrinkage", "Side Mould M/M",
        "Riser Non Filling", "Sand Drop", "Engraving Not Visible", "Others"];
    /// <summary>The headings that only the new casting columns have.</summary>
    public static readonly IReadOnlyList<string> NewCasting = ["Hub Crack", "Spoke Crack"];
    /// <summary>The five stage sheets of the layout and, in the new one, Post Operations.</summary>
    public IReadOnlyList<string> StageSheets => IsStageWise ? [DprSheets.Gdc, PostOps, .. DprSheets.Stage.Skip(1)] : DprSheets.Stage;
    /// <summary>The month's first 31 day blocks end here; the plant keeps its month summary by model below them, one row for each row of a day block.</summary>
    public const int SummaryRow = DprLayout.StageFirstRow + 31 * DprLayout.DayBlock, SummaryFirst = SummaryRow + 3, StageTotalRow = 3;

    private const string Qty = @"(?:\s*\(?\s*(?:qty|quantity|nos\.?|pcs\.?)\s*\)?)?\.?", Pct = @"\s*(?:\(\s*%\s*\)|%|percent|percentage)\s*(?:age)?", Rej = @"rej(?:\.|ection|ections|ects)?", Rate = "(?:" + Pct + @"|\s+rate(?:\s*\(\s*%\s*\))?)";
    private static Regex Rx(string p) => new("^(?:" + p + ")$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    /// <summary>R128 (M2): a heading that a column may have: a pattern, or the contract of the production headings.</summary>
    public sealed class Heading(Func<string, bool> known)
    {
        public bool IsMatch(string heading) => known(heading);
        public static implicit operator Heading(Regex r) => new(r.IsMatch);
    }
    /// <summary>The counted columns of the new layout: their own heading and name.</summary>
    public static readonly IReadOnlyDictionary<int, (Heading Head, string Name)> Counted = new Dictionary<int, (Heading, string)>
    {
        [DprLayout.TGdc] = (new(ProductionHeading.IsCasting), "casting production"),
        [DprLayout.TCr] = (Rx(@"(?:consolidated\s+|total\s+)?(?:cr|casting\s+" + Rej + ")" + Qty), "consolidated CR"),
        [DprLayout.TMc] = (new(ProductionHeading.IsNetMachining), "machining production excluding setting"),
        [DprLayout.TMr] = (Rx(@"(?:actual\s+)?(?:mr|machining\s+" + Rej + ")" + Qty), "actual MR"),
        [DprLayout.TCram] = (Rx(@"(?:consolidated\s+|overall\s+|total\s+)?cram(?:\s+" + Rej + ")?" + Qty), "consolidated CRAM"),
        [DprLayout.TWarm] = (Rx(@"warm[-\s]?up(?:\s+(?:shots?|" + Rej + "))?" + Qty), "warm-up rejection"),
        [SettingWheels] = (Rx(@"(?:actual\s+)?(?:machine\s+)?setting(?:\s+wheels?)?" + Qty), "setting wheels"),
        [PlantTotal] = (Rx(@"(?:total|overall)\s+(?:plant\s+)?" + Rej + Qty + @"|cr\s*\+\s*mr\s*\+\s*cram" + Qty), "total plant rejection"),
    };
    /// <summary>The other columns of the new layout: calculated, a target, or not recorded by the register.</summary>
    public static readonly IReadOnlyDictionary<int, Regex> Other = new Dictionary<int, Regex>
    {
        [CrRate] = Rx(@"(?:consolidated\s+)?cr(?:\s+" + Rej + ")?" + Pct), [CrTarget] = Rx(@"(?:cr\s+)?target(?:" + Pct + ")?"), [HeatTreated] = Rx(@"(?:heat[-\s]?treat(?:ed|ment)|h\.?/?t\.?)(?:\s+(?:production|prod\.?))?" + Qty),
        [MrRate] = Rx(@"(?:actual\s+)?mr(?:\s+" + Rej + ")?" + Pct), [MrTarget] = Rx(@"(?:mr\s+)?target(?:" + Pct + ")?"), [CramRate] = Rx(@"(?:consolidated\s+|overall\s+|total\s+)?cram(?:\s+" + Rej + ")?" + Pct), [CramTarget] = Rx(@"(?:cram\s+)?target(?:" + Pct + ")?"),
        [PlantRate] = Rx(@"(?:overall|total)(?:\s+plant)?(?:\s+" + Rej + ")?" + Pct + @"|(?:overall|total)\s+plant\s+" + Rej), [PlantTarget] = Rx(@"(?:overall\s+|total\s+)?target(?:" + Pct + ")?"),
        [DprLayout.TDispatch] = Rx(@"(?:total\s+)?(?:dispatch|despatch|desp\.?)" + Qty),
    };

    /// <summary>R129: the rates of the earlier layout by the same names as its counts: "CR" is also "casting rejection" there, "MR" "machining rejection".
    /// A plain "Rej. %" names no counts and is not guessed.</summary>
    public static readonly Regex EarlierCr = Rx(@"(?:consolidated\s+)?(?:cr(?:\s+" + Rej + @")?|casting\s+" + Rej + ")" + Rate), EarlierMr = Rx(@"(?:actual\s+)?(?:mr(?:\s+" + Rej + @")?|machining\s+" + Rej + ")" + Rate);
    /// <summary>A target or an average: no rate of the row's own counts.</summary>
    public static readonly Regex Aim = Rx(@"(?:avg\.?|average|target)\b.*|.*\btarget");

    // the plant's own sheet has a title over each group of columns (row 44) and short headings under it ("Prod." twice): the title says which one it is
    private static readonly Regex GdcGroup = Rx(@"gdc|casting(?:\s+shop)?|gdc\s*&\s*post\s+operations?"), LaterGroup = Rx(@"(?:m/?c|machine|machining)(?:\s+shop)?\s*&\s*pt\s*&\s*(?:final|fi)(?:\s+inspection)?"), Prod = Rx(@"prod(?:\.|uction)?" + Qty);
    /// <summary>The daily table's end: the plant keeps a table of earlier months below it, whose columns N to S have other meanings.</summary>
    private static readonly Regex History = Rx(@"historical(?:\s+data)?|date");
    /// <summary>A row of month sums that the plant calls "Average till date".</summary>
    public static readonly Regex TillDate = Rx(@"(?:average|avg\.?|total|month)\s+(?:till|to)\s+date\s*:?");
    public static int DailyEnd(Xlsx.Grid g) => g.Cells.Keys.Where(k => k.Col == 0 && k.Row > StageWise.FirstRow && History.IsMatch(g.Text(k.Row, 0))).Select(k => k.Row).DefaultIfEmpty(int.MaxValue).Min();

    /// <summary>Our own export says so above the table.</summary>
    internal static bool IsMarked(Xlsx.Grid g) => Enumerable.Range(0, 8).Any(r => g.Text(r, 0).StartsWith(Marker, StringComparison.OrdinalIgnoreCase));

    /// <summary>The heading of a column of the new layout, with the group it stands under. A heading merged across columns has no single meaning.</summary>
    internal static (string Text, string? Merge, string? WrongGroup) Head(Xlsx.Grid g, int c)
    {
        (string Text, string? Merge) At(int r)
        {
            var m = g.MergeRanges().FirstOrDefault(m => m.Top <= r && r <= m.Bottom && m.Left <= c && c <= m.Right);
            return m.Ref is null ? (g.Text(r, c), null) : (g.Text(m.Top, m.Left), m.Right > m.Left ? m.Ref : null);
        }
        var (own, ownMerge) = At(StageWise.FirstRow - 1); var (above, aboveMerge) = At(StageWise.FirstRow - 2);
        bool cast = GdcGroup.IsMatch(above), later = LaterGroup.IsMatch(above);
        if (!cast && !later) return (above == own ? own : $"{above} {own}".Trim(), ownMerge ?? (above == "" ? null : aboveMerge), null);
        if (cast != c <= HeatTreated) return (own, ownMerge, above);
        return (Prod.IsMatch(own) ? (cast ? "Casting " : "Machining ") + own : own, ownMerge, null);
    }
    private static string Shown(string h) => h == "" ? "no heading" : $"\"{(h.Length > 40 ? h[..40] : h)}\"";

    /// <exception cref="InvalidDataException">the sheet fits neither layout, or could be either; the message names the sheet and the cell</exception>
    public static DprProfile Detect(Xlsx.Book book)
    {
        const string sheet = DprSheets.Trends;
        if (!book.HasSheet(sheet)) return Earlier;   // the reader names the missing sheet
        var g = book.Sheet(sheet);
        bool FirstDay(int row) => g[row, 0] is double d && d > 36000 && d < 60000 && book.DateOf(d).Day == 1;
        InvalidDataException Refuse(string cell, string why) => new($"{sheet}!{cell}: {why} The workbook was not read.");
        bool old = FirstDay(Earlier.FirstRow), now = FirstDay(StageWise.FirstRow);
        if (old && now) throw Refuse("A46", "the month starts on row 41 and again on row 46, so its layout is not certain.");

        // our own export says which layout it is; the headings must agree with it
        var marked = Enumerable.Range(0, 8).Select(r => (Row: r, Text: g.Text(r, 0))).FirstOrDefault(x => x.Text.StartsWith(Marker, StringComparison.OrdinalIgnoreCase));
        if (marked.Text is { Length: > 0 } text)
        {
            var version = text[Marker.Length..].Trim();
            if (version != StageWise.Version && version != Earlier.Version) throw Refuse($"A{marked.Row + 1}", $"layout version \"{(version.Length > 40 ? version[..40] : version)}\" is not supported.");
            if ((version == StageWise.Version) != now) throw Refuse($"A{marked.Row + 1}", $"the workbook says layout version \"{version}\", but the first day of the month is not on row {(version == StageWise.Version ? 46 : 41)}.");
        }
        if (!now)
        {
            // a total-rejection heading in column T belongs to the new layout: read as the earlier one it would be taken for rejects left out
            for (var r = Earlier.FirstRow - 6; r <= StageWise.FirstRow + 10; r++)
                if (g.Text(r, PlantTotal) is { Length: > 0 } t && Counted[PlantTotal].Head.IsMatch(t))
                    throw Refuse($"T{r + 1}", $"the heading {Shown(t)} is from the new layout, but the first day of the month is not on row 46.");
            return Earlier;
        }
        foreach (var (c, (head, name)) in Counted.OrderBy(x => x.Key))
        {
            var (h, merged, wrong) = Head(g, c);
            if (merged is not null) throw Refuse(merged, $"the heading of {name} is merged across columns.");
            if (wrong is not null) throw Refuse($"{Xlsx.ColName(c)}{StageWise.FirstRow}", $"the heading of {name} stands under {Shown(wrong)}.");
            if (!head.IsMatch(h)) throw Refuse($"{Xlsx.ColName(c)}{StageWise.FirstRow}", $"{Shown(h)} is not a heading for {name}, which the new layout has in this column.");
        }
        return StageWise;
    }

    /// <summary>The defect columns of the stage sheets must belong to the layout of "Rej. Trends": the new casting sheets have two columns more, so
    /// every defect after them moved. A mixed workbook, or a heading that is there twice, is refused.</summary>
    /// <exception cref="InvalidDataException">the message names the sheet and the cell</exception>
    public void CheckStages(Xlsx.Book book)
    {
        if (!IsStageWise && book.HasSheet(PostOps) && book.Sheet(PostOps) is var extra)
            foreach (var (cell, v) in extra.Cells.Where(x => x.Key.Row > StageTotalRow && x.Key.Col > 2 && x.Value is double and > 0).OrderBy(x => x.Key.Row).ThenBy(x => x.Key.Col).Take(1))
                throw new InvalidDataException($"{PostOps}!{Xlsx.ColName(cell.Col)}{cell.Row + 1}: this sheet belongs to the new layout, but \"{DprSheets.Trends}\" has the earlier one, which counts Post Operations on {DprSheets.Gdc}. The workbook was not read.");
        static bool IsRejQty(string h) => h.Contains("REJ", StringComparison.OrdinalIgnoreCase) && h.Contains("QTY", StringComparison.OrdinalIgnoreCase);
        foreach (var name in (IsStageWise ? [.. StageSheets, CramAll] : StageSheets).Where(book.HasSheet))
        {
            var g = book.Sheet(name); var heads = Enumerable.Range(4, DprLayout.MaxCol - 4).Select(c => (Col: c, Text: g.Text(2, c))).ToList();
            var qty = heads.FirstOrDefault(h => IsRejQty(h.Text)).Col; if (qty == 0) continue;   // the reader names a sheet without this column
            InvalidDataException Refuse(int c, string why) => new($"{name}!{Xlsx.ColName(c)}3: {why} The workbook was not read.");
            var casting = name is DprSheets.Gdc or PostOps; var fresh = heads.Where(h => NewCasting.Any(n => DprReconcile.Norm(n) == DprReconcile.Norm(h.Text))).ToList();
            // warm-up is counted apart from the defects: its heading has one place only
            if ((casting && IsStageWise || name == DprSheets.Gdc) && heads.FirstOrDefault(h => h.Col < qty && h.Col != (name == DprSheets.Gdc ? DprLayout.GdcWarm : 0) && Counted[DprLayout.TWarm].Head.IsMatch(h.Text)) is { Col: > 0 } moved)
                throw Refuse(moved.Col, $"the heading {Shown(moved.Text)} stands among the casting defects.");
            if (!IsStageWise)
            {
                if (casting && qty > DprLayout.GdcRejQty && fresh.Count > 0) throw Refuse(fresh[0].Col, $"{Shown(fresh[0].Text)} is a column of the new layout, but \"{DprSheets.Trends}\" has the earlier one.");
                continue;
            }
            if (name == DprSheets.Gdc && !Counted[DprLayout.TWarm].Head.IsMatch(g.Text(2, DprLayout.GdcWarm))) throw Refuse(DprLayout.GdcWarm, $"{Shown(g.Text(2, DprLayout.GdcWarm))} is not a heading for warm-up, which the new layout has in this column.");
            var made = ProductionHeading.Stage(g);   // the plant's later sheets have it one row higher
            if (ProductionHeading.Fault(name, made, Shown(made)) is string fault) throw Refuse(3, fault);
            if (casting && fresh.Count < NewCasting.Count) throw Refuse(qty, $"the casting columns are those of the earlier layout ({string.Join(" and ", NewCasting.Where(n => fresh.All(h => DprReconcile.Norm(h.Text) != DprReconcile.Norm(n))))} missing), but \"{DprSheets.Trends}\" has the new one.");
            foreach (var twice in heads.Where(h => h.Col < qty && h.Text != "").GroupBy(h => DprReconcile.Norm(h.Text)).Where(x => x.Count() > 1))
                throw Refuse(twice.Last().Col, $"the heading {Shown(twice.Last().Text)} is there twice (also {Xlsx.ColName(twice.First().Col)}3), so its count is not certain.");
        }
    }

    /// <summary>The calculated columns of one day are checked against the plant's confirmed calculation: a rate on another basis or shown a hundred times
    /// too high, a subtotal added twice or a zero that stands for a missing count is named, never copied.</summary>
    /// <param name="blankMatters">a day row: a rate that is missing beside a count is a point to look at</param>
    internal static void CheckDay(Xlsx.Grid g, int r, DprDay d, long? total, bool blankMatters, Action<int, string, string, string?, string?> fails, Action<int, string, string, string?, string?> open, Action<string> note)
    {
        long? sum = d.CrRecorded is null && d.Mr is null && d.CramRecorded is null ? null : (d.CrRecorded ?? 0L) + (d.Mr ?? 0) + (d.CramRecorded ?? 0);
        if (total is long t && sum is long s && t != s) fails(PlantTotal, DprControl.Fails, "the total plant rejection is not CR + MR + CRAM", N(t), N(s));
        foreach (var (c, name, lost, made) in new[] { (CrRate, "CR %", (long?)d.CrRecorded, d.GdcProduction), (MrRate, "MR %", d.Mr, d.MachiningProduction),
                     (CramRate, "CRAM %", d.CramRecorded, d.MachiningProduction), (PlantRate, "overall %", sum, d.GdcProduction) })
        {
            var head = Head(g, c).Text;
            if (g[r, c] is not null && head != "" && !Other[c].IsMatch(head)) { fails(c, DprControl.Fails, $"{Shown(head)} is not a heading for {name}, which the new layout has in this column", null, null); continue; }
            var setting = c is MrRate or CramRate && d.SettingUsage is > 0 ? d.SettingUsage : null;
            DprRate.Check(g, r, c, name, head.Contains('%') || head.Contains("percent", StringComparison.OrdinalIgnoreCase), lost ?? 0, [made], true, blankMatters && lost is not null,
                (k, what, had, right) => fails(c, k, what, had, right), (k, what, had, right) => open(c, k, what, had, right), note, setting is null ? null : "divided by production including setting", made + setting);
        }
    }
    /// <summary>R128 (M3): the cells that a calculated figure of "Rej. Trends" is made from.</summary>
    internal static (string Name, int[] Allowed, int Needed)? MadeFrom(int c) => c switch
    {
        CrRate => ("CR %", [DprLayout.TGdc, DprLayout.TCr], DprLayout.TGdc), MrRate => ("MR %", [DprLayout.TMc, DprLayout.TMr], DprLayout.TMc), CramRate => ("CRAM %", [DprLayout.TMc, DprLayout.TCram], DprLayout.TMc),
        PlantRate => ("the overall %", [DprLayout.TGdc, DprLayout.TCr, DprLayout.TMr, DprLayout.TCram, PlantTotal], DprLayout.TGdc), PlantTotal => ("the total plant rejection", [DprLayout.TCr, DprLayout.TMr, DprLayout.TCram], -1), _ => null,
    };
    private static string N(long n) => n.ToString(CultureInfo.InvariantCulture);

    /// <summary>R128 (WS5): what the figures of the exported workbook stand for, on the sheet itself: rows 3 to 8 of "Rej. Trends", the version first.</summary>
    internal IReadOnlyList<string> About(DprMonth m) =>
    [
        Marker + Version, $"Layout: {Title}." + (DashboardReads ? "" : " Not for the morning dashboard, which reads the earlier layout only."),
        $"Period: {m.First.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)} to {m.Last.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}. {m.Days.Count} of {m.Last.Day} days have figures; an empty cell means nothing recorded, never 0.",
        IsStageWise ? "CR = warm-up + casting defects + Post Operations. Setting is not in CR; the setting wheels have a column of their own."
            : "CR = warm-up + casting defects (with those found at Post Operations) + the column \"Machine setting\". The register writes 0 there: no setting wheel is in CR.",
        IsStageWise ? $"Machining production on this sheet is net, without the setting wheels. On \"{DprSheets.Mr}\" it is gross, with the setting wheels, and their column takes them off once."
            : $"Machining production is net, without the setting wheels, here and on \"{DprSheets.Mr}\".",
        IsStageWise ? "Percentages: CR and overall rejection over casting production, MR and CRAM over machining production without setting. Each is a quantity over a quantity; percentages are never added."
            : "This layout is exported without percentages. Taken from it, CR is over casting production, MR and CRAM over machining production without setting.",
    ];

    /// <summary>"Rej. Trends" in the new layout. Rates are formulas on true fractions; a rate without production stays blank.</summary>
    internal static Xlsx.SheetBuilder Trends(DprMonth m, string source, List<string> problems, List<string> notes)
    {
        var s = new Xlsx.SheetBuilder(DprSheets.Trends) { HeadRow = StageWise.FirstRow - 1 };
        s.Set(0, 0, "Rejection trends: exported from the shop-floor register").Set(1, 0, source);
        var about = StageWise.About(m); for (var i = 0; i < about.Count; i++) s.Set(2 + i, 0, about[i]);
        string[] heads = ["Date", "Casting production", "Consolidated CR", "CR %", "CR target", "Heat treatment qty", "Machining production (excluding setting)", "Actual MR", "MR %", "MR target",
            "Consolidated CRAM", "CRAM %", "CRAM target", "Overall plant rejection %", "Overall target", "Dispatch qty", "", "Warm-up rejection", "Setting wheels", "Total plant rejection qty"];
        for (var c = 0; c < heads.Length; c++) if (heads[c] != "") s.Set(StageWise.FirstRow - 1, c, heads[c]);
        var days = m.Days.ToDictionary(d => d.Date);
        void Rates(int r, long cr, long mr, long cram, long? cast, long? machined)
        {
            var n = (r + 1).ToString(CultureInfo.InvariantCulture);
            s.Set(r, PlantTotal, new XlsxFormula($"C{n}+H{n}+K{n}", cr + mr + cram));
            void Rate(int c, string top, string bottom, long lost, long? made) =>
                s.Set(r, c, new XlsxFormula($"IF(N({bottom}{n})>0,{top}{n}/{bottom}{n},\"\")", made > 0 ? (object)((decimal)lost / made.Value) : "", true));
            Rate(CrRate, "C", "B", cr, cast); Rate(MrRate, "H", "G", mr, machined); Rate(CramRate, "K", "G", cram, machined); Rate(PlantRate, "T", "B", cr + mr + cram, cast);
        }
        for (var d = m.First; d <= m.Last; d = d.AddDays(1))
        {
            var r = StageWise.FirstRow + d.Day - 1;
            s.Set(r, 0, d);
            if (!days.TryGetValue(d, out var x)) continue;
            s.Set(r, DprLayout.TGdc, x.GdcProduction).Set(r, DprLayout.TCr, x.CrBooked).Set(r, DprLayout.TMc, x.MachiningProduction).Set(r, DprLayout.TMr, x.Mr).Set(r, DprLayout.TCram, x.Cram)
                .Set(r, DprLayout.TWarm, x.WarmUp).Set(r, SettingWheels, x.SettingUsage);
            Rates(r, x.Cr ?? 0, x.Mr ?? 0, x.Cram ?? 0, x.GdcProduction, x.MachiningProduction);
        }
        var last = StageWise.FirstRow + m.Last.Day; s.Set(last, 0, "Total");
        long? Total(int c, Func<DprDay, long?> of)
        {
            long? v = m.Days.Any(x => of(x) != null) ? m.Days.Sum(x => of(x) ?? 0) : null;
            if (v is long sum) { var l = Xlsx.ColName(c); s.Set(last, c, new XlsxFormula($"SUM({l}{StageWise.FirstRow + 1}:{l}{last})", sum)); }
            return v;
        }
        var cast = Made(m, s, last, DprLayout.TGdc, StageWise.FirstRow + 1, x => x.GdcProduction, m.Official?.Casting, notes, "Casting production");
        var made = Made(m, s, last, DprLayout.TMc, StageWise.FirstRow + 1, x => x.MachiningProduction, m.Official?.Machining, notes, "Machining production without setting");
        var (cr, mr, cram) = (Total(DprLayout.TCr, x => x.CrBooked), Total(DprLayout.TMr, x => x.Mr), Total(DprLayout.TCram, x => x.Cram));
        Total(DprLayout.TWarm, x => x.WarmUp); Total(SettingWheels, x => x.SettingUsage);
        Rates(last, cr ?? 0, mr ?? 0, cram ?? 0, cast, made);
        if (m.LeftOut.Values.Sum() is > 0 and var left) problems.Add($"{DprSheets.Trends}: {left} rejects are left out of the rate; the new layout has every reject in its totals. Use the earlier layout for this month.");
        return s;
    }

    /// <summary>R127: the month's production as the management report has it. Where the days do not add up to it, the cell shows the correction and a note
    /// names the days; where the month has no usable count, the cell and every rate over it stay blank.</summary>
    private static long? Made(DprMonth m, Xlsx.SheetBuilder s, int row, int col, int firstRow, Func<DprDay, long?> of, long? official, List<string>? notes, string name)
    {
        if (!m.Days.Any(d => of(d) is not null) && (m.Official is null || official is null)) return null;
        var sum = m.Days.Sum(d => of(d) ?? 0); var whole = m.Official is null ? sum : official;
        if (whole is null) { notes?.Add($"{name}: no usable count for the month (a count without a number, counts with and without setting, or more setting than wheels), so there is no total and no rate over it."); return null; }
        var l = Xlsx.ColName(col); var gap = whole.Value - sum;
        s.Set(row, col, new XlsxFormula($"SUM({l}{firstRow}:{l}{row}){(gap == 0 ? "" : gap.ToString("+0;-0", CultureInfo.InvariantCulture))}", whole.Value));
        if (gap != 0) notes?.Add($"{name}: the month has {N(whole.Value)}, the days add up to {N(sum)}. Setting wheels are deducted from the month also on days without a sufficient count: " +
            string.Join(", ", m.Days.Where(Uncovered).Select(d => $"{d.Date:d MMM} ({N(d.SettingUsage!.Value)})")) + ".");
        return whole;
    }
    /// <summary>Setting wheels on a day without a sufficient machining count: none, too few, or a stopped day with a count of 0.</summary>
    internal static bool Uncovered(DprDay d) => d.SettingUsage is > 0 && (d.MachiningProduction ?? 0) == 0;

    /// <summary>The new layout's summary sheets that the register can fill. "Transfer &amp; Return" is not one of them: the register does not record
    /// transfers or returns, so the sheet is left out rather than written empty.</summary>
    internal static IEnumerable<Xlsx.SheetBuilder> Summaries(DprMonth m)
    {
        var warm = new Xlsx.SheetBuilder(WarmUps) { HeadRow = 1 }; warm.Set(0, 0, "Warm-up shots by model and day (counted once, in CR)").Set(1, 0, "Customer").Set(1, 1, "Model").Set(1, 33, "Total");
        for (var d = m.First; d <= m.Last; d = d.AddDays(1)) warm.Set(1, 1 + d.Day, d);
        var models = m.Rows.Where(x => x.Sheet == DprSheets.Gdc && x.WarmUp > 0).GroupBy(x => x.Model).OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToList();
        for (var i = 0; i < models.Count; i++)
        {
            warm.Set(2 + i, 1, models[i].Key).Set(2 + i, 33, new XlsxFormula($"SUM(C{3 + i}:AG{3 + i})", models[i].Sum(x => (long)x.WarmUp)));
            foreach (var x in models[i]) warm.Set(2 + i, 1 + x.Date.Day, x.WarmUp);
        }
        warm.Set(2 + models.Count, 0, "Total").Set(2 + models.Count, 33, models.Count == 0 ? 0 : new XlsxFormula($"SUM(AH3:AH{2 + models.Count})", models.SelectMany(x => x).Sum(x => (long)x.WarmUp)));
        yield return warm;
        var cram = new Xlsx.SheetBuilder(CramDays) { HeadRow = 2 }; cram.Set(0, 0, "Casting rejection found after casting, over machining production without setting");
        foreach (var (c, h) in new[] { "Date", "Machining production (excluding setting)", "Machine shop CRAM", "PT", "FI", "Consolidated CRAM", "Machine shop CRAM %", "PT %", "FI %", "CRAM %" }.Select((h, c) => (c, h))) cram.Set(2, c, h);
        void Row(int r, long? made, long mc, long pt, long fi)
        {
            var n = (r + 1).ToString(CultureInfo.InvariantCulture); cram.Set(r, 5, new XlsxFormula($"SUM(C{n}:E{n})", mc + pt + fi));
            foreach (var (c, top, v) in new[] { (6, "C", mc), (7, "D", pt), (8, "E", fi), (9, "F", mc + pt + fi) })
                cram.Set(r, c, new XlsxFormula($"IF(N(B{n})>0,{top}{n}/B{n},\"\")", made > 0 ? (object)((decimal)v / made.Value) : "", true));
        }
        var days = m.Days.Where(d => d.Cram is not null || d.MachiningProduction is not null).OrderBy(d => d.Date).ToList();
        for (var i = 0; i < days.Count; i++)
        {
            var d = days[i]; cram.Set(3 + i, 0, d.Date).Set(3 + i, 1, d.MachiningProduction).Set(3 + i, 2, d.CramMachining).Set(3 + i, 3, d.CramPt).Set(3 + i, 4, d.CramFinal);
            Row(3 + i, d.MachiningProduction, d.CramMachining ?? 0, d.CramPt ?? 0, d.CramFinal ?? 0);
        }
        if (days.Count > 0)
        {
            var r = 3 + days.Count; cram.Set(r, 0, "Total"); long S(Func<DprDay, long?> f) => days.Sum(d => f(d) ?? 0);
            var made = Made(m with { Days = days }, cram, r, 1, 4, d => d.MachiningProduction, m.Official?.Machining, null, "");
            foreach (var (c, v) in new[] { (2, S(d => d.CramMachining)), (3, S(d => d.CramPt)), (4, S(d => d.CramFinal)) }) cram.Set(r, c, new XlsxFormula($"SUM({Xlsx.ColName(c)}4:{Xlsx.ColName(c)}{r})", v));
            Row(r, made, S(d => d.CramMachining), S(d => d.CramPt), S(d => d.CramFinal));
        }
        yield return cram;
    }
}
