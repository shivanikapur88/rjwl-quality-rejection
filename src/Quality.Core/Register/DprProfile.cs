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
    public const string Marker = "Layout version: ", PostOps = "Post Operation", WarmUps = "Warm-Up shot details", CramAll = "CRAM+PT+FI";

    // columns of the new layout (0-based) that the earlier one does not have, or has with another meaning
    public const int CrRate = 3, CrTarget = 4, HeatTreated = 5, MrRate = 8, MrTarget = 9, CramRate = 11, CramTarget = 12, PlantRate = 13, PlantTarget = 14, SettingWheels = 18, PlantTotal = 19;

    private const string Qty = @"(?:\s*\(?\s*(?:qty|quantity|nos\.?|pcs\.?)\s*\)?)?\.?", Pct = @"\s*(?:\(\s*%\s*\)|%|percent|percentage)\s*(?:age)?", Rej = @"rej(?:\.|ection|ections|ects)?";
    private static Regex Rx(string p) => new("^(?:" + p + ")$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    /// <summary>The counted columns of the new layout: their own heading and name.</summary>
    public static readonly IReadOnlyDictionary<int, (Regex Head, string Name)> Counted = new Dictionary<int, (Regex, string)>
    {
        [DprLayout.TGdc] = (Rx(@"(?:gdc|casting)\s+(?:production|prod\.?)" + Qty), "casting production"),
        [DprLayout.TCr] = (Rx(@"(?:consolidated\s+|total\s+)?(?:cr|casting\s+" + Rej + ")" + Qty), "consolidated CR"),
        [DprLayout.TMc] = (Rx(@"(?:actual\s+)?(?:m/?c|machining|machine\s+shop)\s+(?:production|prod\.?)(?:\s*\(?\s*(?:net\s+of|excl(?:\.|uding)?|without)\s+setting(?:\s+wheels?)?\s*\)?)?" + Qty), "machining production excluding setting"),
        [DprLayout.TMr] = (Rx(@"(?:actual\s+)?(?:mr|machining\s+" + Rej + ")" + Qty), "actual MR"),
        [DprLayout.TCram] = (Rx(@"(?:consolidated\s+|overall\s+|total\s+)?cram(?:\s+" + Rej + ")?" + Qty), "consolidated CRAM"),
        [DprLayout.TWarm] = (Rx(@"warm[-\s]?up(?:\s+(?:shots?|" + Rej + "))?" + Qty), "warm-up rejection"),
        [SettingWheels] = (Rx(@"(?:actual\s+)?(?:machine\s+)?setting(?:\s+wheels?)?" + Qty), "setting wheels"),
        [PlantTotal] = (Rx(@"(?:total|overall)\s+(?:plant\s+)?" + Rej + Qty), "total plant rejection"),
    };
    /// <summary>The other columns of the new layout: calculated, a target, or not recorded by the register.</summary>
    public static readonly IReadOnlyDictionary<int, Regex> Other = new Dictionary<int, Regex>
    {
        [CrRate] = Rx(@"(?:consolidated\s+)?cr" + Pct), [CrTarget] = Rx(@"(?:cr\s+)?target(?:" + Pct + ")?"), [HeatTreated] = Rx(@"(?:heat[-\s]?treat(?:ed|ment)|h/?t)(?:\s+(?:production|prod\.?))?" + Qty),
        [MrRate] = Rx(@"(?:actual\s+)?mr" + Pct), [MrTarget] = Rx(@"(?:mr\s+)?target(?:" + Pct + ")?"), [CramRate] = Rx(@"(?:consolidated\s+|overall\s+|total\s+)?cram" + Pct), [CramTarget] = Rx(@"(?:cram\s+)?target(?:" + Pct + ")?"),
        [PlantRate] = Rx(@"(?:overall|total)(?:\s+plant)?(?:\s+" + Rej + ")?" + Pct), [PlantTarget] = Rx(@"(?:overall\s+|total\s+)?target(?:" + Pct + ")?"),
        [DprLayout.TDispatch] = Rx(@"(?:total\s+)?(?:dispatch|despatch|desp\.?)" + Qty),
    };

    private static string Head(Xlsx.Grid g, int firstRow, int c) => string.Join(" ", Enumerable.Range(firstRow - DprLayout.TrendsHeadRows, DprLayout.TrendsHeadRows).Select(r => g.Text(r, c)).Where(t => t.Length > 0));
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
            var h = Head(g, StageWise.FirstRow, c);
            if (!head.IsMatch(h)) throw Refuse($"{Xlsx.ColName(c)}{StageWise.FirstRow}", $"{Shown(h)} is not a heading for {name}, which the new layout has in this column.");
            if (g.MergeRanges().FirstOrDefault(m => m.Top < StageWise.FirstRow && m.Bottom >= StageWise.FirstRow - DprLayout.TrendsHeadRows && m.Left <= c && c <= m.Right && m.Right > m.Left) is { Ref: not null } merge)
                throw Refuse(merge.Ref, $"the heading of {name} is merged across columns.");
        }
        return StageWise;
    }

    /// <summary>The calculated columns of one day are checked against the plant's confirmed calculation: a rate on another basis, a subtotal added
    /// twice or a zero that stands for a missing count is named, never copied.</summary>
    public static void CheckDay(Xlsx.Grid g, int r, DprDay d, long? total, Action<int, string, string?, string?> fails, Action<string> note)
    {
        long? sum = d.CrRecorded is null && d.Mr is null && d.CramRecorded is null ? null : (d.CrRecorded ?? 0L) + (d.Mr ?? 0) + (d.CramRecorded ?? 0);
        if (total is long t && sum is long s && t != s) fails(PlantTotal, "the total plant rejection is not CR + MR + CRAM", N(t), N(s));
        foreach (var (c, name, lost, made) in new[] { (CrRate, "CR %", (long?)d.CrRecorded, d.GdcProduction), (MrRate, "MR %", d.Mr, d.MachiningProduction),
                     (CramRate, "CRAM %", d.CramRecorded, d.MachiningProduction), (PlantRate, "overall %", sum, d.GdcProduction) })
        {
            var cell = Xlsx.ColName(c) + (r + 1);
            if (g[r, c] is XlsxBad) { note($"{DprSheets.Trends}!{cell}: {name} shows an Excel error. It was not used."); continue; }
            if (g[r, c] is not double v) continue;
            if (made is not > 0) { if (lost > 0 || v != 0) note($"{DprSheets.Trends}!{cell}: {name} shows {v.ToString(CultureInfo.InvariantCulture)} but there is no production to divide by. It was not used."); continue; }
            bool Same(double rate) => Math.Abs(v - rate) < 0.000051 || Math.Abs(v - 100 * rate) < 0.0051;   // a fraction, or a number of percent
            var right = (double)(lost ?? 0) / made.Value;
            if (Same(right)) continue;
            var gross = c is MrRate or CramRate && d.SettingUsage is > 0 and var used && Same((double)(lost ?? 0) / (made.Value + used));
            fails(c, gross ? $"{name} is divided by production including setting" : $"{name} does not follow from the counts of the day", v.ToString("0.######", CultureInfo.InvariantCulture), right.ToString("0.######", CultureInfo.InvariantCulture));
        }
    }
    private static string N(long n) => n.ToString(CultureInfo.InvariantCulture);

    /// <summary>"Rej. Trends" in the new layout. Rates are formulas on true fractions; a rate without production stays blank.</summary>
    internal static Xlsx.SheetBuilder Trends(DprMonth m, string source, List<string> problems, List<string> notes)
    {
        var s = new Xlsx.SheetBuilder(DprSheets.Trends) { HeadRow = StageWise.FirstRow - 1 };
        s.Set(0, 0, "Rejection trends: exported from the shop-floor register").Set(1, 0, source).Set(2, 0, Marker + StageWise.Version);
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
            s.Set(r, DprLayout.TGdc, x.GdcProduction).Set(r, DprLayout.TCr, x.Cr).Set(r, DprLayout.TMc, x.MachiningProduction).Set(r, DprLayout.TMr, x.Mr).Set(r, DprLayout.TCram, x.Cram)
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
        var (cr, mr, cram) = (Total(DprLayout.TCr, x => x.Cr), Total(DprLayout.TMr, x => x.Mr), Total(DprLayout.TCram, x => x.Cram));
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
        var warm = new Xlsx.SheetBuilder(WarmUps) { HeadRow = 2 }; warm.Set(0, 0, "Warm-up shots by day and model (counted once, in CR)").Set(2, 0, "Date").Set(2, 1, "Model").Set(2, 2, "Warm-up shots");
        var rows = m.Rows.Where(x => x.Sheet == DprSheets.Gdc && x.WarmUp > 0).OrderBy(x => x.Date).ThenBy(x => x.Model, StringComparer.OrdinalIgnoreCase).ToList();
        for (var i = 0; i < rows.Count; i++) warm.Set(3 + i, 0, rows[i].Date).Set(3 + i, 1, rows[i].Model).Set(3 + i, 2, rows[i].WarmUp);
        warm.Set(3 + rows.Count, 0, "Total").Set(3 + rows.Count, 2, rows.Count == 0 ? 0 : new XlsxFormula($"SUM(C4:C{3 + rows.Count})", rows.Sum(x => (long)x.WarmUp)));
        yield return warm;
        var cram = new Xlsx.SheetBuilder(CramAll) { HeadRow = 2 }; cram.Set(0, 0, "Casting rejection found after casting, over machining production without setting");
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
