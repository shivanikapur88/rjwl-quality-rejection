using System.Globalization;

namespace Quality.Core.Register;

/// <summary>A column of Detailed Rework Data: its headings (row 4 category, row 5 sub-heading) and the register rework it holds.</summary>
public sealed record DprReworkColumn(int Col, string Category, string Subtype, string Stage, string Operation, string? Cause);

/// <summary>
/// Where each register figure sits in the plant's DPR workbook. Built from the defect catalogue (db/19 qa.RegisterDefects: every
/// option carries the sheet and column it replaces), so the export has the plant's own columns and the reader finds them again.
/// Stage sheets: day blocks of 39 rows from row 5, Date A, Customer B, Model C, production or received quantity D; on GDC Stage
/// warm-up E, defects F..AD and Rej. Qty AE (defects + warm-up); elsewhere defects from E and Rej. Qty after the last defect
/// (defects only; SETTING on Machine shop MR is not in Rej. Qty). "Rej. Trends": one row per day from row 41.
/// </summary>
public sealed class DprLayout
{
    public const int TrendsFirstRow = 40, StageFirstRow = 4, DayBlock = 39, ReworkFirstRow = 5, ReworkTotalRow = 36, ReworkDateCol = 1;
    public const int TDate = 0, TGdc = 1, TCr = 2, TMc = 6, TMr = 7, TCram = 10, TDispatch = 15, TWarm = 17, TSetting = 18;
    public const int GdcWarm = 4, GdcFirstDefect = 5, GdcLastDefect = 29, GdcRejQty = 30;
    public const string ReworkQty = "Rework Qty", Setting = "SETTING", RejQty = "Rej. Qty";

    /// <summary>Defect headings by sheet: heading → 0-based column.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<(string Heading, int Col)>> Stage { get; init; } = new Dictionary<string, IReadOnlyList<(string, int)>>();
    public IReadOnlyList<DprReworkColumn> Rework { get; init; } = [];

    public static DprLayout FromOptions(IReadOnlyList<DefectOption> options)
    {
        var stage = new Dictionary<string, IReadOnlyList<(string, int)>>();
        (string, int) H(DefectOption o) => (o.Name, Xlsx.ColIndex(o.SourceColumn));
        stage[DprSheets.Gdc] = options.Where(o => o.Category == RejectCategory.Casting && o.SourceSheet == DprSheets.Gdc).OrderBy(o => o.SortOrder).Select(H).ToList();
        stage[DprSheets.Mr] = options.Where(o => o.Category is RejectCategory.MR or RejectCategory.Setting && o.SourceSheet == DprSheets.Mr).OrderBy(o => o.SortOrder)
            .Select(o => o.Category == RejectCategory.Setting ? (Setting, Xlsx.ColIndex(o.SourceColumn)) : H(o)).ToList();
        var cram = options.Where(o => o.Category == RejectCategory.CRAM && o.SourceSheet == DprSheets.CramMc).OrderBy(o => o.SortOrder).Select(H).ToList();
        stage[DprSheets.CramMc] = cram;
        // CRAM found at PT and at final inspection is booked on the PT and FI sheets with the same CRAM headings
        stage[DprSheets.Pt] = cram; stage[DprSheets.Fi] = cram;
        var rework = new List<DprReworkColumn>();
        foreach (var op in options.Where(o => o.Category == "ReworkOperation").OrderBy(o => o.SortOrder))
        {
            var causes = options.Where(o => o.Category == "ReworkCause" && o.Stage == op.Stage && o.Operation == op.Operation).OrderBy(o => o.SortOrder).ToList();
            // RCM welding at the casting shop has its own column; "Welding" alone is PT welding (as the dashboard reads it)
            var category = op.Stage == "GDC" && !op.Name.StartsWith("RCM", StringComparison.OrdinalIgnoreCase) ? "RCM " + op.Name : op.Name;
            if (causes.Count == 0) rework.Add(new DprReworkColumn(Xlsx.ColIndex(op.SourceColumn), category, ReworkQty, op.Stage, op.Operation!, null));
            else rework.AddRange(causes.Select(c => new DprReworkColumn(Xlsx.ColIndex(c.SourceColumn), category, c.Name, op.Stage, op.Operation!, c.Name)));
        }
        return new DprLayout { Stage = stage, Rework = rework.OrderBy(c => c.Col).ToList() };
    }
}

/// <summary>Writes the register month as a DPR workbook, and reads the plant's DPR workbook into the same shape.</summary>
public static class DprWorkbook
{
    /// <summary>
    /// The register month as a DPR workbook that the morning dashboard's "Upload sheets" reads unchanged: Rej. Trends, GDC Stage,
    /// Machine shop MR, Machine shop CRAM, PT, FI and Detailed Rework Data in the plant's layout, plus a "Register export" sheet
    /// with the source and notes (the dashboard does not read it). A day that is not exported (shifts still open) keeps its date
    /// with empty cells: empty is "nothing recorded", never 0. Notes say what could not be placed.
    /// </summary>
    public static (byte[] File, IReadOnlyList<string> Notes) Write(DprMonth m, DprLayout layout, string source)
    {
        var notes = new List<string>(m.Notes);
        var trends = new Xlsx.SheetBuilder(DprSheets.Trends);
        trends.Set(0, 0, "Rejection trends: exported from the shop-floor register").Set(1, 0, source);
        foreach (var (c, t) in new[] { (DprLayout.TDate, "Date"), (DprLayout.TGdc, "GDC Production"), (DprLayout.TCr, "CR"), (DprLayout.TMc, "M/C Production (net of setting)"),
                     (DprLayout.TMr, "MR"), (DprLayout.TCram, "CRAM"), (DprLayout.TDispatch, "Dispatch"), (DprLayout.TWarm, "Warm-up"), (DprLayout.TSetting, "Machine setting") })
            trends.Set(DprLayout.TrendsFirstRow - 1, c, t);
        var days = m.Days.ToDictionary(d => d.Date);
        for (var d = m.First; d <= m.Last; d = d.AddDays(1))
        {
            var r = DprLayout.TrendsFirstRow + d.Day - 1;
            trends.Set(r, DprLayout.TDate, d);
            if (!days.TryGetValue(d, out var x)) continue;
            trends.Set(r, DprLayout.TGdc, x.GdcProduction).Set(r, DprLayout.TCr, x.Cr).Set(r, DprLayout.TMc, x.MachiningProduction).Set(r, DprLayout.TMr, x.Mr)
                .Set(r, DprLayout.TCram, x.Cram).Set(r, DprLayout.TWarm, x.WarmUp).Set(r, DprLayout.TSetting, x.MachineSetting);
        }
        var sheets = new List<Xlsx.SheetBuilder> { trends };
        foreach (var name in DprSheets.Stage)
        {
            var gdc = name == DprSheets.Gdc;
            var sh = new Xlsx.SheetBuilder(name);
            sh.Set(1, 0, name + ": exported from the shop-floor register");
            var cols = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var (h, c) in layout.Stage.TryGetValue(name, out var l) ? l : []) cols.TryAdd(DprReconcile.Norm(h), c);
            var headings = (layout.Stage.TryGetValue(name, out var l2) ? l2 : []).ToDictionary(x => x.Col, x => x.Heading);
            // a defect the catalogue no longer lists (retired) gets the next free column before Rej. Qty
            int Next() { var c = gdc ? DprLayout.GdcFirstDefect : 4; while (headings.ContainsKey(c)) c++; return c; }
            foreach (var key in m.Rows.Where(r => r.Sheet == name).SelectMany(r => r.Defects.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.Ordinal))
            {
                if (cols.ContainsKey(DprReconcile.Norm(key))) continue;
                var c = Next();
                if (gdc && c > DprLayout.GdcLastDefect) { notes.Add($"{name}: no free defect column for \"{key}\"; its quantities are not in the export."); continue; }
                cols[DprReconcile.Norm(key)] = c; headings[c] = key;
            }
            var rejCol = gdc ? DprLayout.GdcRejQty : (headings.Count == 0 ? 4 : headings.Keys.Max() + 1);
            foreach (var (c, t) in new[] { (0, "Date"), (1, "Customer"), (2, "Model"), (3, gdc ? "Production" : "Received") }) sh.Set(2, c, t);
            if (gdc) sh.Set(2, DprLayout.GdcWarm, "Warm-up");
            foreach (var (c, h) in headings) sh.Set(2, c, h);
            sh.Set(2, rejCol, DprLayout.RejQty);
            var settingCol = cols.TryGetValue(DprReconcile.Norm(DprLayout.Setting), out var sc) ? sc : (int?)null;
            foreach (var g in m.Rows.Where(r => r.Sheet == name).GroupBy(r => r.Date).OrderBy(g => g.Key))
            {
                var top = DprLayout.StageFirstRow + DprLayout.DayBlock * (g.Key.Day - 1); var i = 0;
                foreach (var row in g)
                {
                    if (i >= DprLayout.DayBlock) { notes.Add($"{name}, {g.Key:d MMM}: more than {DprLayout.DayBlock} models; \"{row.Model}\" is not in the export."); continue; }
                    var r = top + i++;
                    sh.Set(r, 0, g.Key).Set(r, 2, row.Model).Set(r, 3, row.Processed);
                    if (gdc && row.WarmUp > 0) sh.Set(r, DprLayout.GdcWarm, row.WarmUp);
                    var placed = 0;
                    foreach (var (k, q) in row.Defects)
                        if (q > 0 && cols.TryGetValue(DprReconcile.Norm(k), out var c)) { sh.Set(r, c, q); placed += q; }
                    if (row.Setting > 0)
                    {
                        if (settingCol is int s) sh.Set(r, s, row.Setting);
                        else notes.Add($"{name}, {g.Key:d MMM}, {row.Model}: no SETTING column; {row.Setting} setting rejects are not in the export.");
                    }
                    sh.Set(r, rejCol, placed + (gdc ? row.WarmUp : 0));
                }
            }
            sheets.Add(sh);
        }
        var rw = new Xlsx.SheetBuilder(DprSheets.Rework);
        rw.Set(0, 0, "Detailed Rework Data: exported from the shop-floor register (operations)");
        var rcols = layout.Rework.ToList();
        int NextRw() => rcols.Count == 0 ? 2 : rcols.Max(c => c.Col) + 2;
        DprReworkColumn? ColFor(DprReworkRow x) =>
            rcols.FirstOrDefault(c => c.Stage == x.Stage && c.Operation == x.Operation && (c.Cause is null ? x.Cause is null : x.Cause is not null && DprReconcile.Norm(c.Cause) == DprReconcile.Norm(x.Cause)));
        foreach (var x in m.Rework)
            if (ColFor(x) is null)
            {
                var cat = rcols.FirstOrDefault(c => c.Stage == x.Stage && c.Operation == x.Operation)?.Category ?? $"{x.Stage} {x.Operation}";
                rcols.Add(new DprReworkColumn(NextRw(), cat, x.Cause ?? DprLayout.ReworkQty, x.Stage, x.Operation, x.Cause));
            }
        string? lastCat = null;
        foreach (var c in rcols.OrderBy(c => c.Col))
        {
            if (c.Category != lastCat) rw.Set(3, c.Col, c.Category);   // the category heads its group; the columns to its right carry it
            lastCat = c.Category;
            rw.Set(4, c.Col, c.Subtype);
        }
        for (var d = m.First; d <= m.Last; d = d.AddDays(1)) rw.Set(DprLayout.ReworkFirstRow + d.Day - 1, DprLayout.ReworkDateCol, d);
        foreach (var x in m.Rework.Where(x => x.Operations > 0))
            if (ColFor(x) is { } c) rw.Set(DprLayout.ReworkFirstRow + x.Date.Day - 1, c.Col, x.Operations);
        foreach (var c in rcols) rw.Set(DprLayout.ReworkTotalRow, c.Col, m.Rework.Where(x => ColFor(x) == c).Sum(x => x.Operations));
        rw.Set(DprLayout.ReworkTotalRow, DprLayout.ReworkDateCol, "Total");
        sheets.Add(rw);
        var info = new Xlsx.SheetBuilder("Register export");
        var lines = new List<string> { "Exported from the shop-floor register", source, $"Month: {m.Month}",
            $"Days exported: {(m.Days.Count == 0 ? "none" : string.Join(", ", m.Days.Select(d => d.Date.Day.ToString(CultureInfo.InvariantCulture))))}",
            "A day is exported once every expected shift of the casting and machining shops is closed or confirmed as not worked.",
            "Empty cells: nothing recorded (never 0). Machining production is net of machine setting; CR includes setting.", "" };
        lines.AddRange(notes.Count == 0 ? ["No notes."] : notes);
        for (var i = 0; i < lines.Count; i++) info.Set(i, 0, lines[i]);
        sheets.Add(info);
        return (Xlsx.Write(sheets), notes);
    }

    /// <summary>
    /// The plant's DPR workbook read into the register's shape, the way the morning dashboard reads it: Rej. Trends day rows, the
    /// five stage sheets' day blocks, and Detailed Rework Data. A cell that is counted must be empty, a dash, or a whole
    /// non-negative number; anything else is named in the notes (and read as nothing). Blank Rej. Trends cells stay null.
    /// </summary>
    public static DprMonth Read(Xlsx.Book book, DprLayout layout)
    {
        var notes = new List<string>();
        int? Count(object? v, string sheet, int r, int c, bool blankIsNull = false)
        {
            switch (v)
            {
                case null: return blankIsNull ? null : 0;
                case string s when string.IsNullOrWhiteSpace(s): return blankIsNull ? null : 0;
                case string s when s.Trim() is "-" or "--" or "—" or "–": return 0;
                case double d when d >= 0 && Math.Abs(d - Math.Round(d)) < 1e-9: return (int)Math.Round(d);
            }
            var why = v switch { XlsxBad b => b.Reason, double d => d < 0 ? "a negative number" : "not a whole number", bool => "TRUE/FALSE", _ => $"text \"{Trunc(v.ToString() ?? "", 20)}\"" };
            if (notes.Count < 200) notes.Add($"{sheet}!{Xlsx.ColName(c)}{r + 1}: {why} (not counted)");
            return blankIsNull ? null : 0;
        }
        bool IsSerial(object? v) => v is double d && d > 36000 && d < 60000;

        var tr = book.Sheet(DprSheets.Trends); notes.AddRange(tr.Bad);
        string? month = null; var days = new List<DprDay>();
        int[] counted = [DprLayout.TGdc, DprLayout.TCr, DprLayout.TMc, DprLayout.TMr, DprLayout.TCram, DprLayout.TWarm, DprLayout.TSetting];
        var maxRow = Math.Min(tr.MaxRow, 600);
        for (var r = DprLayout.TrendsFirstRow; r <= maxRow; r++)
        {
            if (!IsSerial(tr[r, 0])) continue;
            var date = book.DateOf((double)tr[r, 0]!);
            var typed = counted.Any(c => tr[r, c] is not null && !(tr[r, c] is string s && string.IsNullOrWhiteSpace(s)));
            if (!typed) continue;
            month ??= date.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            if (date.ToString("yyyy-MM", CultureInfo.InvariantCulture) != month) continue;
            if (days.Any(d => d.Date == date)) { notes.Add($"{DprSheets.Trends}: {date:d MMM} appears twice; the first row is used."); continue; }
            int? C(int c) => Count(tr[r, c], DprSheets.Trends, r, c, blankIsNull: true);
            days.Add(new DprDay(date, C(DprLayout.TGdc), C(DprLayout.TWarm), null, C(DprLayout.TSetting), C(DprLayout.TMc), C(DprLayout.TMr), null, null, null,
                CrRecorded: C(DprLayout.TCr), CramRecorded: C(DprLayout.TCram)));
        }
        if (month is null) throw new InvalidDataException("No production or rejection days were found in the \"Rej. Trends\" sheet.");
        var first = DateOnly.ParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture); var nDays = DateTime.DaysInMonth(first.Year, first.Month);
        var dayset = days.Select(d => d.Date).ToHashSet();

        var rows = new List<DprStageRow>();
        foreach (var name in DprSheets.Stage)
        {
            if (!book.HasSheet(name)) { notes.Add($"The workbook has no \"{name}\" sheet; it is not compared."); continue; }
            var g = book.Sheet(name); notes.AddRange(g.Bad);
            var gdc = name == DprSheets.Gdc;
            var hdr = Enumerable.Range(0, 60).Select(c => g.Text(2, c)).ToArray();
            var rq = gdc ? DprLayout.GdcRejQty : Array.FindIndex(hdr, h => h.Contains("REJ", StringComparison.OrdinalIgnoreCase) && h.Contains("QTY", StringComparison.OrdinalIgnoreCase));
            if (rq < 0) { notes.Add($"{name}: no Rej. Qty column; the sheet is not compared."); continue; }
            var from = gdc ? DprLayout.GdcFirstDefect : 4;
            var stageOnly = new List<int>();
            for (var day = 1; day <= nDays; day++)
            {
                var date = first.AddDays(day - 1);
                for (var r = DprLayout.StageFirstRow + DprLayout.DayBlock * (day - 1); r < DprLayout.StageFirstRow + DprLayout.DayBlock * day; r++)
                {
                    var model = g[r, 2] is null ? "" : Xlsx.Ws((g[r, 2] as string ?? Convert.ToString(g[r, 2], CultureInfo.InvariantCulture) ?? "").Replace("'", ""));
                    if (model is "" or "0" or "---")
                    {
                        if (Enumerable.Range(3, rq - 2).Any(c => Count(g[r, c], name, r, c) > 0)) notes.Add($"{name}!{Xlsx.ColName(3)}{r + 1}: quantities in a row with no model (not counted).");
                        continue;
                    }
                    if (IsSerial(g[r, 0]) && book.DateOf((double)g[r, 0]!) != date) notes.Add($"{name}!A{r + 1}: dated {book.DateOf((double)g[r, 0]!):d MMM} inside the {date:d MMM} block.");
                    var defects = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); var setting = 0; var rowSum = 0;
                    for (var c = from; c < rq; c++)
                    {
                        var q = Count(g[r, c], name, r, c) ?? 0; if (q == 0) continue;
                        if (hdr[c] == "") { notes.Add($"{name}!{Xlsx.ColName(c)}{r + 1}: a count in a column with no defect heading (not counted)."); continue; }
                        if (string.Equals(hdr[c], DprLayout.Setting, StringComparison.OrdinalIgnoreCase)) { setting += q; continue; }
                        defects[hdr[c]] = (defects.TryGetValue(hdr[c], out var o) ? o : 0) + q; rowSum += q;
                    }
                    var warm = gdc ? Count(g[r, DprLayout.GdcWarm], name, r, DprLayout.GdcWarm) ?? 0 : 0;
                    var total = Count(g[r, rq], name, r, rq) ?? 0;
                    if (total != rowSum + warm) notes.Add($"{name}!{Xlsx.ColName(rq)}{r + 1}: Rej. Qty {total} is not its defects{(gdc ? " + warm-up" : "")} ({rowSum + warm}).");
                    var processed = g[r, 3] is null ? (int?)null : Count(g[r, 3], name, r, 3);
                    if (processed is null && warm == 0 && rowSum == 0 && setting == 0) continue;
                    if (!dayset.Contains(date)) { if (!stageOnly.Contains(day)) stageOnly.Add(day); }
                    rows.Add(new DprStageRow(date, name, model, processed, warm, defects, setting));
                }
            }
            foreach (var day in stageOnly) notes.Add($"{name} has entries on {first.AddDays(day - 1):d MMM} but Rej. Trends has no row for that day.");
        }

        var rework = new List<DprReworkRow>();
        if (!book.HasSheet(DprSheets.Rework)) notes.Add("The workbook has no \"Detailed Rework Data\" sheet; rework is not compared.");
        else
        {
            var g = book.Sheet(DprSheets.Rework); notes.AddRange(g.Bad);
            var dc = Enumerable.Range(0, 60).FirstOrDefault(c => IsSerial(g[DprLayout.ReworkFirstRow, c]), -1);
            if (dc < 0) notes.Add("No dates were found in the \"Detailed Rework Data\" sheet; rework is not compared.");
            else
            {
                var byHeading = layout.Rework.GroupBy(c => DprReconcile.Norm(c.Category) + "|" + DprReconcile.Norm(c.Subtype)).ToDictionary(x => x.Key, x => x.First());
                string? cat = null;
                for (var c = dc + 1; c < 60; c++)
                {
                    if (g.Text(3, c) is { Length: > 0 } t) cat = t;
                    var sub = g.Text(4, c);
                    if (cat is null || sub is "" or "%") continue;
                    var key = DprReconcile.Norm(cat) + "|" + DprReconcile.Norm(sub.StartsWith(DprLayout.ReworkQty, StringComparison.OrdinalIgnoreCase) ? DprLayout.ReworkQty : sub);
                    if (!byHeading.TryGetValue(key, out var col)) continue;   // a percentage, an overall total, or a heading the register does not record
                    for (var r = DprLayout.ReworkFirstRow; r < DprLayout.ReworkTotalRow; r++)
                    {
                        if (!IsSerial(g[r, dc])) continue;
                        var date = book.DateOf((double)g[r, dc]!);
                        if (date.ToString("yyyy-MM", CultureInfo.InvariantCulture) != month) continue;
                        var q = Count(g[r, c], DprSheets.Rework, r, c) ?? 0;
                        if (q > 0) rework.Add(new DprReworkRow(date, col.Stage, col.Operation, col.Cause, q));
                    }
                }
                rework = rework.GroupBy(x => (x.Date, x.Stage, x.Operation, x.Cause)).Select(x => x.First() with { Operations = x.Sum(y => y.Operations) }).OrderBy(x => x.Date).ThenBy(x => x.Key, StringComparer.Ordinal).ToList();
            }
        }
        return new DprMonth(month, days.OrderBy(d => d.Date).ToList(), rows, rework, notes);
    }

    private static string Trunc(string s, int n) => s.Length <= n ? s : s[..n];
}
