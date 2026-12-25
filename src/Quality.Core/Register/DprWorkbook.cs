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
    public const int TrendsFirstRow = 40, TrendsHeadRows = 2, StageFirstRow = 4, DayBlock = 39, ReworkFirstRow = 5, ReworkTotalRow = 36, ReworkDateCol = 1, StageHeadRow = 2;
    public const int TDate = 0, TGdc = 1, TCr = 2, TMc = 6, TMr = 7, TCram = 10, TDispatch = 15, TWarm = 17, TSetting = 18, TLeftOut = 19;
    /// <summary>The reader looks at columns A..BH (60); nothing is written further right.</summary>
    public const int MaxCol = 60;
    public const int GdcWarm = 4, GdcFirstDefect = 5, GdcLastDefect = 29, GdcRejQty = 30;
    public const string ReworkQty = "Rework Qty", Setting = "SETTING", RejQty = "Rej. Qty";

    /// <summary>Defect headings by sheet: heading → 0-based column.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<(string Heading, int Col)>> Stage { get; init; } = new Dictionary<string, IReadOnlyList<(string, int)>>();
    public IReadOnlyList<DprReworkColumn> Rework { get; init; } = [];
    /// <summary>R59: the mapping version. 2 (current): PT and FI have their own defect lists (the revised sheets); 1: PT and FI use
    /// the Machine shop CRAM headings, as exports made before R59 did (kept to read and re-create old exports).</summary>
    public int Version { get; init; } = 2;
    /// <summary>R59: by DPR sheet, an option's label (normalised) → the sheet heading it is exported under (its ExportAlias), e.g. a
    /// Post Operations defect booked on the GDC Stage sheet under the GDC heading the plant chose.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Aliases { get; init; } = new Dictionary<string, IReadOnlyDictionary<string, string>>();
    /// <summary>R59: rework operations of the matrix that have no Detailed Rework Data column (stage, operation) → label. They are
    /// reported as unmapped, never dropped silently and never put in a column the dashboard reads as something else.</summary>
    public IReadOnlyDictionary<(string Stage, string Operation), string> UnmappedRework { get; init; } = new Dictionary<(string, string), string>();
    public const int CurrentVersion = 2;

    public static DprLayout FromOptions(IReadOnlyList<DefectOption> options, int version = CurrentVersion)
    {
        var stage = new Dictionary<string, IReadOnlyList<(string, int)>>();
        (string, int) H(DefectOption o) => (o.Name, Xlsx.ColIndex(o.SourceColumn));
        static bool Mapped(DefectOption o) => !string.IsNullOrWhiteSpace(o.SourceColumn);
        options = options.Where(o => Mapped(o) || o.Category is "ReworkOperation" or "ReworkCause" || !string.IsNullOrWhiteSpace(o.ExportAlias)).ToList();
        var placed = options.Where(Mapped).ToList();
        stage[DprSheets.Gdc] = placed.Where(o => o.Category == RejectCategory.Casting && o.Stage == Stages.Gdc && o.SourceSheet == DprSheets.Gdc).OrderBy(o => o.SortOrder).Select(H).ToList();
        stage[DprSheets.Mr] = placed.Where(o => o.Category is RejectCategory.MR or RejectCategory.Setting && o.SourceSheet == DprSheets.Mr).OrderBy(o => o.SortOrder)
            .Select(o => o.Category == RejectCategory.Setting ? (Setting, Xlsx.ColIndex(o.SourceColumn)) : H(o)).ToList();
        var cram = placed.Where(o => o.Category == RejectCategory.CRAM && o.SourceSheet == DprSheets.CramMc).OrderBy(o => o.SortOrder).Select(H).ToList();
        stage[DprSheets.CramMc] = cram;
        // v1 (before R59): CRAM found at PT and at final inspection was booked on the PT and FI sheets with the Machine shop CRAM
        // headings. v2: each has its own list (its catalogue rows, retired ones included so old columns are still read).
        List<(string, int)> Own(string sheet, string st) => placed.Where(o => o.Category == RejectCategory.CRAM && o.Stage == st && o.SourceSheet == sheet).OrderBy(o => o.SortOrder).Select(H).ToList();
        stage[DprSheets.Pt] = version >= 2 && Own(DprSheets.Pt, Stages.PreTreatment) is { Count: > 0 } pt ? pt : cram;
        stage[DprSheets.Fi] = version >= 2 && Own(DprSheets.Fi, Stages.Final) is { Count: > 0 } fi ? fi : cram;
        var aliases = new Dictionary<string, Dictionary<string, string>>();
        foreach (var o in options.Where(o => !string.IsNullOrWhiteSpace(o.ExportAlias) && o.Category is not ("ReworkOperation" or "ReworkCause")))
            if (DprSheets.ForReject(o.Category, o.Stage) is string sh)
                (aliases.TryGetValue(sh, out var a) ? a : aliases[sh] = new Dictionary<string, string>(StringComparer.Ordinal))[DprReconcile.Norm(o.Name)] = o.ExportAlias!;
        var unmapped = new Dictionary<(string, string), string>();
        var rework = new List<DprReworkColumn>();
        foreach (var op in options.Where(o => o.Category == "ReworkOperation").OrderBy(o => o.SortOrder))
        {
            // R59: a matrix operation with no column of its own is unmapped (plant decision), reported, never guessed
            if (!Mapped(op)) { unmapped[(op.Stage, op.Operation!)] = op.Name; continue; }
            var causes = options.Where(o => o.Category == "ReworkCause" && o.Stage == op.Stage && o.Operation == op.Operation).OrderBy(o => o.SortOrder).ToList();
            // RCM welding at the casting shop has its own column; "Welding" alone is PT welding (as the dashboard reads it)
            var category = op.Stage == "GDC" && !op.Name.StartsWith("RCM", StringComparison.OrdinalIgnoreCase) ? "RCM " + op.Name : op.Name;
            causes = causes.Where(Mapped).ToList();
            if (causes.Count == 0) rework.Add(new DprReworkColumn(Xlsx.ColIndex(op.SourceColumn), category, ReworkQty, op.Stage, op.Operation!, null));
            else rework.AddRange(causes.Select(c => new DprReworkColumn(Xlsx.ColIndex(c.SourceColumn), category, c.Name, op.Stage, op.Operation!, c.Name)));
        }
        return new DprLayout { Stage = stage, Rework = rework.OrderBy(c => c.Col).ToList(), Version = version, UnmappedRework = unmapped,
            Aliases = aliases.ToDictionary(x => x.Key, x => (IReadOnlyDictionary<string, string>)x.Value) };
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
    /// <returns>Problems: B4 (Astra H8) anything the workbook cannot hold (a day with more models than its block, a defect with
    /// no free column, setting with no SETTING column, rework with no cause where the sheet books by cause, a column past the
    /// last one the reader looks at). The caller refuses an export with problems: it would not represent every row.</returns>
    /// <summary>R59 revised: the export's sheet of machine-setting usage (operational, not a rejection).</summary>
    public const string SettingUsageSheet = "Setting usage";

    public static (byte[] File, IReadOnlyList<string> Notes, IReadOnlyList<string> Problems) Write(DprMonth m, DprLayout layout, string source, bool sharedStrings = false, DprProfile? profile = null)
    {
        var notes = new List<string>(m.Notes); var problems = new List<string>();
        var stageWise = profile?.IsStageWise == true;
        var trends = stageWise ? DprProfile.Trends(m, source, problems, notes) : EarlierTrends(m, source);
        if (!stageWise && m.LeftOut.Values.Sum() is int lo && lo > 0)
            notes.Add($"{lo} rejects are booked but left out of the rejection rate (a machine-shift with no production count), as on the morning screen; they are in Rej. Trends column {Xlsx.ColName(DprLayout.TLeftOut)}, not in CR, MR or the stage sheets.");
        var sheets = new List<Xlsx.SheetBuilder> { trends };
        if (stageWise) notes.AddRange(m.Rows.Where(x => x.Unusable is not null).Select(x => $"{x.Date:d MMM yyyy} · {x.Model}: {x.Unusable}. There is no {(x.Sheet == DprSheets.Gdc ? "casting production" : "machining production without setting")} and no rate for this model on that day."));
        // R127: the new layout has a sheet of its own for Post Operations; the earlier one books them on GDC Stage
        var stageRows = !stageWise ? m.Rows : m.Rows.Select(x => x.PostOps.Count == 0 ? x : x with { Defects = x.Defects.Select(d => (d.Key, Left: d.Value - x.PostOps.GetValueOrDefault(d.Key))).Where(d => d.Left > 0).ToDictionary(d => d.Key, d => d.Left) })
            .Select(x => x.Sheet == DprSheets.Mr ? x with { Setting = x.SettingUsage } : x)
            .Concat(m.Rows.Where(x => x.PostOps.Values.Sum() > 0).Select(x => new DprStageRow(x.Date, DprProfile.PostOps, x.Model, null, 0, x.PostOps, 0))).ToList();
        // the model's production of the day, which the plant repeats on the later sheets: cast wheels for Post Operations, machined wheels without setting for CRAM
        var madeBy = m.Rows.Where(x => x.Sheet is DprSheets.Gdc or DprSheets.Mr && x.Processed is not null).GroupBy(x => (x.Sheet, x.Date, x.Model)).ToDictionary(x => x.Key, x => x.First().Processed);
        if (stageWise)
            stageRows = [.. stageRows, .. stageRows.Where(x => x.Sheet is DprSheets.CramMc or DprSheets.Pt or DprSheets.Fi).GroupBy(x => (x.Date, x.Model)).Select(x => new DprStageRow(x.Key.Date, DprProfile.CramAll, x.Key.Model, null, 0,
                x.SelectMany(y => y.Defects).GroupBy(d => DprReconcile.Norm(d.Key)).ToDictionary(d => d.First().Key, d => d.Sum(y => y.Value)), 0))];
        // the new casting sheets have their own order of columns; a name of the register that they do not have gets a column of its own after them
        IReadOnlyList<(string Heading, int Col)> Heads(string sheet)
        {
            IReadOnlyList<(string Heading, int Col)> own = layout.Stage.TryGetValue(sheet is DprProfile.PostOps ? DprSheets.Gdc : sheet is DprProfile.CramAll ? DprSheets.CramMc : sheet, out var found) ? found : [];
            if (stageWise) own = [.. own.DistinctBy(x => DprReconcile.Norm(x.Heading))];   // two names of the list that differ in case or spaces only share a column: the reader takes a heading once
            if (!stageWise || sheet is not (DprSheets.Gdc or DprProfile.PostOps)) return own;
            var plant = DprProfile.CastingHeads.Select((h, i) => (Heading: h, Col: DprLayout.GdcFirstDefect + i)).ToList(); var known = plant.Select(x => DprReconcile.Norm(x.Heading)).ToHashSet();
            return [.. plant, .. own.Where(x => known.Add(DprReconcile.Norm(x.Heading))).Select((x, i) => (x.Heading, DprLayout.GdcFirstDefect + plant.Count + i))];
        }
        foreach (var name in stageWise ? [.. DprProfile.StageWise.StageSheets, DprProfile.CramAll] : DprSheets.Stage)
        {
            var gdc = name == DprSheets.Gdc;
            var sh = new Xlsx.SheetBuilder(name) { HeadRow = stageWise ? 2 : null };
            // R128 (WS5): what this sheet's production is, on the sheet
            sh.Set(0, 0, $"{(profile ?? DprProfile.Earlier).Title}, {m.First.ToString("MMMM yyyy", CultureInfo.InvariantCulture)}. Column D: " + (gdc || name == DprProfile.PostOps ? "casting production" : name == DprSheets.Mr ? stageWise ? "gross machining production, with the setting wheels; the column SETTING takes them off once" : "machining production without the setting wheels"
                : name == DprSheets.CramMc || stageWise ? "machining production without the setting wheels" : "not used") + (stageWise ? name == DprSheets.Mr ? ". Rej. %: over production without setting." : ". Rej. %: over column D." : "."));
            sh.Set(1, 0, name + ": exported from the shop-floor register");
            var cols = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var (h, c) in Heads(name)) cols.TryAdd(DprReconcile.Norm(h), c);
            var headings = Heads(name).ToDictionary(x => x.Col, x => x.Heading);
            // a defect the catalogue no longer lists (retired) gets the next free column before Rej. Qty
            int Next() { var c = gdc || name == DprProfile.PostOps ? DprLayout.GdcFirstDefect : 4; while (headings.ContainsKey(c)) c++; return c; }
            foreach (var key in stageRows.Where(r => r.Sheet == name).SelectMany(r => r.Defects.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.Ordinal))
            {
                if (cols.ContainsKey(DprReconcile.Norm(key))) continue;
                var c = Next();
                if (gdc && !stageWise && c > DprLayout.GdcLastDefect || c >= DprLayout.MaxCol - 1) { problems.Add($"{name}: no free defect column for \"{key}\"."); continue; }
                cols[DprReconcile.Norm(key)] = c; headings[c] = key;
            }
            var exact = headings.GroupBy(x => x.Value, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Min(y => y.Key), StringComparer.Ordinal);
            var rejCol = gdc && !stageWise ? DprLayout.GdcRejQty : (headings.Count == 0 ? 4 : headings.Keys.Max() + 1);
            foreach (var (c, t) in new[] { (0, "Date"), (1, "Customer"), (2, "Model"), (3, !stageWise ? gdc ? "Production" : "Received" : name is DprSheets.Gdc or DprProfile.PostOps ? "Casting production" : name == DprSheets.Mr ? "Machining production (including setting)" : DprProfile.NetHead) }) sh.Set(2, c, t);
            if (gdc) sh.Set(2, DprLayout.GdcWarm, "Warm-up");
            foreach (var (c, h) in headings) sh.Set(2, c, h);
            sh.Set(2, rejCol, DprLayout.RejQty); if (stageWise) sh.Set(2, rejCol + 1, "Rej. %").Set(DprProfile.StageTotalRow, 2, "Total");
            var sums = new SortedDictionary<int, long>();
            var settingCol = cols.TryGetValue(DprReconcile.Norm(DprLayout.Setting), out var sc) ? sc : (int?)null;
            foreach (var g in stageRows.Where(r => r.Sheet == name).GroupBy(r => r.Date).OrderBy(g => g.Key))
            {
                var top = DprLayout.StageFirstRow + DprLayout.DayBlock * (g.Key.Day - 1); var i = 0;
                foreach (var row in g)
                {
                    if (i >= DprLayout.DayBlock) { problems.Add($"{name}, {g.Key:d MMM}: more than {DprLayout.DayBlock} models (the day block's rows); \"{row.Model}\" does not fit."); continue; }
                    var r = top + i++;
                    sh.Set(r, 0, g.Key).Set(r, 2, row.Model);
                    // R127: the plant's machining sheet counts the setting wheels in and shows them in a column of their own
                    long? made = !stageWise ? row.Processed : name == DprSheets.Gdc ? row.Processed : name == DprProfile.PostOps ? madeBy.GetValueOrDefault((DprSheets.Gdc, row.Date, row.Model))
                        : name == DprSheets.Mr ? row.Gross ?? row.Processed + row.Setting : row.Processed ?? madeBy.GetValueOrDefault((DprSheets.Mr, row.Date, row.Model));
                    sh.Set(r, 3, made); void Sum(int c, long q) => sums[c] = sums.GetValueOrDefault(c) + q; if (made is long all) Sum(3, all);
                    if (gdc && row.WarmUp > 0) { sh.Set(r, DprLayout.GdcWarm, row.WarmUp); Sum(DprLayout.GdcWarm, row.WarmUp); }
                    var placed = 0; var cells = new SortedDictionary<int, int>();
                    foreach (var (k, q) in row.Defects)   // its own heading first, then one that differs in case, spaces or quotes only; two such names in one column are added
                        if (q > 0 && (exact.TryGetValue(k, out var c) || cols.TryGetValue(DprReconcile.Norm(k), out c))) { cells[c] = cells.GetValueOrDefault(c) + q; placed += q; Sum(c, q); }
                    foreach (var (c, q) in cells) sh.Set(r, c, q);
                    if (row.Setting > 0)
                    {
                        if (settingCol is int s) { sh.Set(r, s, row.Setting); Sum(s, row.Setting); }
                        else problems.Add($"{name}, {g.Key:d MMM}, {row.Model}: no SETTING column for {row.Setting} setting rejects.");
                    }
                    sh.Set(r, rejCol, placed + (gdc ? row.WarmUp : 0)); Sum(rejCol, placed + (gdc ? row.WarmUp : 0));
                    if (!stageWise) continue;
                    var (n, q1) = (r + 1, Xlsx.ColName(rejCol)); var net = name == DprSheets.Mr ? made - row.Setting : made; var over = name == DprSheets.Mr && settingCol is int sc1 ? $"(N(D{n})-N({Xlsx.ColName(sc1)}{n}))" : $"N(D{n})";
                    sh.Set(r, rejCol + 1, new XlsxFormula($"IF({over}>0,{q1}{n}/{over},\"\")", net > 0 ? (object)((decimal)(placed + (gdc ? row.WarmUp : 0)) / net.Value) : "", true));
                }
            }
            if (stageWise) foreach (var (c, sum) in sums) sh.Set(DprProfile.StageTotalRow, c, new XlsxFormula($"SUM({Xlsx.ColName(c)}{DprLayout.StageFirstRow + 1}:{Xlsx.ColName(c)}{DprProfile.SummaryRow})", sum));
            sheets.Add(sh);
        }
        var rw = new Xlsx.SheetBuilder(DprSheets.Rework) { HeadRow = stageWise ? 4 : null };
        rw.Set(0, 0, "Detailed Rework Data: exported from the shop-floor register (operations)");
        var rcols = layout.Rework.ToList();
        int NextRw() => rcols.Count == 0 ? 2 : rcols.Max(c => c.Col) + 2;
        DprReworkColumn? ColFor(DprReworkRow x) =>
            rcols.FirstOrDefault(c => c.Stage == x.Stage && c.Operation == x.Operation && (c.Cause is null ? x.Cause is null : x.Cause is not null && DprReconcile.Norm(c.Cause) == DprReconcile.Norm(x.Cause)));
        foreach (var x in m.Rework)
            if (ColFor(x) is null)
            {
                // B4 (Astra M5): rework with no cause where Detailed Rework Data books that operation by cause cannot be placed
                // (a "Rework Qty" column there is not read back, nor by the dashboard): the export is refused, not shortened
                if (x.Cause is null && rcols.Any(c => c.Stage == x.Stage && c.Operation == x.Operation && c.Cause is not null))
                { problems.Add($"{DprSheets.Rework}, {x.Date:d MMM}: {x.Operations} {x.Stage} {x.Operation} rework operation{(x.Operations == 1 ? "" : "s")} with no cause; this operation is booked by cause."); continue; }
                var cat = rcols.FirstOrDefault(c => c.Stage == x.Stage && c.Operation == x.Operation)?.Category ?? $"{x.Stage} {x.Operation}";
                var col = NextRw();
                if (col >= DprLayout.MaxCol) { problems.Add($"{DprSheets.Rework}: no free column for \"{x.Key}\"."); continue; }
                rcols.Add(new DprReworkColumn(col, cat, x.Cause ?? DprLayout.ReworkQty, x.Stage, x.Operation, x.Cause));
            }
        var rcm = m.Rework.Where(x => x.Stage == "GDC" && x.Operation == "Welding").Sum(x => x.Operations);
        if (rcm > 0) notes.Add($"RCM welding at the casting shop: {rcm} operation{(rcm == 1 ? "" : "s")} this month, in Detailed Rework Data's RCM Welding column. The register's total rework includes them once (\"of which RCM\", plant rule 7 Dec); the morning dashboard v39 leaves that column out of its rework total, so the two differ by exactly this figure.");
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
        // R59 revised (plant rule, 7 Dec): machine setting adds 0 to MR, CR and total rejection. Rej. Trends "Machine setting" and the
        // MR sheet's SETTING column therefore carry 0; the wheels used to set machines are an operational count on their own sheet,
        // which the morning dashboard does not read (it reads its sheets by name).
        var usageRows = m.Rows.Where(r => r.SettingUsage > 0).OrderBy(r => r.Date).ThenBy(r => r.Model, StringComparer.OrdinalIgnoreCase).ToList();
        var su = new Xlsx.SheetBuilder(SettingUsageSheet) { HeadRow = stageWise ? 2 : null };
        su.Set(0, 0, "Machine setting usage: an operational count, not a rejection (adds 0 to MR, CR and total rejection)");
        foreach (var (c, t) in new[] { (0, "Date"), (1, "Model"), (2, "Wheels used for setting") }) su.Set(2, c, t);
        for (var i = 0; i < usageRows.Count; i++) su.Set(3 + i, 0, usageRows[i].Date).Set(3 + i, 1, usageRows[i].Model).Set(3 + i, 2, usageRows[i].SettingUsage);
        su.Set(3 + usageRows.Count, 0, "Total").Set(3 + usageRows.Count, 2, usageRows.Sum(r => r.SettingUsage));
        sheets.Add(su);
        if (stageWise) sheets.AddRange(DprProfile.Summaries(m));
        if (stageWise) notes.Add("Not held by the register, so left blank or left out: heat treatment, dispatch, the CR, MR and CRAM targets, and the Transfer & Return sheet.");
        else if (usageRows.Count > 0) notes.Add($"Machine setting usage: {usageRows.Sum(r => r.SettingUsage)} wheels this month, on the \"{SettingUsageSheet}\" sheet. Setting adds 0 to MR, CR and total rejection (plant rule), so Rej. Trends \"Machine setting\" and the MR SETTING column are 0.");
        var info = new Xlsx.SheetBuilder("Register export");
        var lines = new List<string> { "Exported from the shop-floor register", source, $"Month: {m.Month}",
            $"Days exported: {(m.Days.Count == 0 ? "none" : string.Join(", ", m.Days.Select(d => d.Date.Day.ToString(CultureInfo.InvariantCulture))))}",
            "A day is exported once every expected shift of the casting and machining shops is closed or confirmed as not worked.",
            "Empty cells: nothing recorded (never 0)." + (stageWise ? "" : $" Setting wheels are counted on the \"{SettingUsageSheet}\" sheet.") };
        lines.AddRange((profile ?? DprProfile.Earlier).About(m)); lines.Add("");
        lines.AddRange(notes.Count == 0 ? ["No notes."] : notes);
        for (var i = 0; i < lines.Count; i++) info.Set(i, 0, lines[i]);
        sheets.Add(info);
        return (Xlsx.Write(sheets, sharedStrings), notes, problems);
    }

    private static Xlsx.SheetBuilder EarlierTrends(DprMonth m, string source)
    {
        var trends = new Xlsx.SheetBuilder(DprSheets.Trends);
        trends.Set(0, 0, "Rejection trends: exported from the shop-floor register").Set(1, 0, source);
        var about = DprProfile.Earlier.About(m); for (var i = 0; i < about.Count; i++) trends.Set(2 + i, 0, about[i]);
        foreach (var (c, t) in new[] { (DprLayout.TDate, "Date"), (DprLayout.TGdc, "GDC Production"), (DprLayout.TCr, "CR"), (DprLayout.TMc, "M/C Production (net of setting)"),
                     (DprLayout.TMr, "MR"), (DprLayout.TCram, "CRAM"), (DprLayout.TDispatch, "Dispatch"), (DprLayout.TWarm, "Warm-up"), (DprLayout.TSetting, "Machine setting"),
                     (DprLayout.TLeftOut, "Rejects left out of the rate (no production count)") })
            trends.Set(DprLayout.TrendsFirstRow - 1, c, t);
        var days = m.Days.ToDictionary(d => d.Date);
        for (var d = m.First; d <= m.Last; d = d.AddDays(1))
        {
            var r = DprLayout.TrendsFirstRow + d.Day - 1;
            trends.Set(r, DprLayout.TDate, d);
            if (!days.TryGetValue(d, out var x)) continue;
            trends.Set(r, DprLayout.TGdc, x.GdcProduction).Set(r, DprLayout.TCr, x.Cr).Set(r, DprLayout.TMc, x.MachiningProduction).Set(r, DprLayout.TMr, x.Mr)
                .Set(r, DprLayout.TCram, x.Cram).Set(r, DprLayout.TWarm, x.WarmUp).Set(r, DprLayout.TSetting, x.MachineSetting);
            if (m.LeftOut.TryGetValue(d, out var left) && left > 0) trends.Set(r, DprLayout.TLeftOut, left);
        }
        return trends;
    }

    /// <summary>
    /// The plant's DPR workbook read into the register's shape, the way the morning dashboard reads it: Rej. Trends day rows, the
    /// five stage sheets' day blocks, and Detailed Rework Data. A cell that is counted must be empty, a dash, or a whole
    /// non-negative number. B4 (Astra H1): anything else, and every check of the sheet's own arithmetic that fails, is a
    /// <see cref="DprControl"/>, which blocks the all-clear: a cell that cannot be read, Rej. Qty that is not its defects, a row
    /// dated outside its day block, quantities with no model, a sheet, column or date missing, a cell given twice, cells merged
    /// in the data area, a rework total that is not its days. Blank Rej. Trends cells stay blank (a blank CR is not 0).
    /// </summary>
    public static DprMonth Read(Xlsx.Book book, DprLayout layout)
    {
        var notes = new List<string>(); var controls = new List<DprControl>();
        // R128 (M1, M3): a point that is open but is no failed check; the same point down a column is told once, with the number of its cells
        var points = new Dictionary<(string Kind, string Place, string What), (DprControl First, int Cells)>();
        void Open(string kind, string sheet, int r, int c, DateOnly? date, string what, string? rec = null, string? exp = null)
        {
            var key = (kind, $"{sheet}!{Xlsx.ColName(c)}", what);
            points[key] = points.TryGetValue(key, out var had) ? (had.First, had.Cells + 1) : (new DprControl(kind, $"{key.Item2}{r + 1}", date, what, rec, exp), 1);
        }
        void Control(string kind, string where, DateOnly? date, string what, string? rec = null, string? exp = null) { if (controls.Count < 500) controls.Add(new DprControl(kind, where, date, what, rec, exp)); }
        long? Production(object? value, string sheet, int r, int c, DateOnly? date)
        {
            // Excel numbers have at most 15 significant decimal digits.
            if (value is double n && n >= 0 && n <= 999_999_999_999_999 && n == Math.Truncate(n))
                return (long)n;
            return Count(value, sheet, r, c, date, blankIsNull: true);
        }
        int? Count(object? v, string sheet, int r, int c, DateOnly? date, bool blankIsNull = false)
        {
            switch (v)
            {
                case null: return blankIsNull ? null : 0;
                case string s when string.IsNullOrWhiteSpace(s): return blankIsNull ? null : 0;
                case string s when s.Trim() is "-" or "--" or "—" or "–": return 0;
                case double d when d >= 0 && d <= MaxCount && Math.Abs(d - Math.Round(d)) < 1e-9: return (int)Math.Round(d);
            }
            var why = v switch { XlsxBad b => b.Reason, double d => d < 0 ? "a negative number" : d > MaxCount ? $"a number above {MaxCount}" : "not a whole number", bool => "TRUE/FALSE", _ => $"text \"{Trunc(v.ToString() ?? "", 20)}\"" };
            Control(DprControl.Unknown, $"{sheet}!{Xlsx.ColName(c)}{r + 1}", date, $"{why}; the cell cannot be counted", Trunc(v switch { XlsxBad => "", _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "" }, 40));
            return blankIsNull ? null : 0;
        }
        bool IsSerial(object? v) => v is double d && d > 36000 && d < 60000;
        // B5 (Astra M2): a merge is a problem only where it covers a cell that is read; a merge in a notes area beside the data is not
        void Grid(Xlsx.Grid g, int firstDataRow, int lastDataRow, Func<int, bool> readCol, bool dayBlocks = false)
        {
            foreach (var b in g.Bad) Control(DprControl.Fails, g.Name, null, b + "; only the last one is read");
            foreach (var (mref, top, left, bottom, right) in g.MergeRanges())
            {
                // R127: the plant's new sheets merge the date down its own day block; the reader takes the day from the block
                if (dayBlocks && left == 0 && right == 0 && top >= firstDataRow && (top - firstDataRow) / DprLayout.DayBlock == (bottom - firstDataRow) / DprLayout.DayBlock) continue;
                if (bottom >= firstDataRow && top <= lastDataRow && (bottom > top || right > left) && Enumerable.Range(left, right - left + 1).Any(readCol))
                    Control(DprControl.Fails, $"{g.Name}!{mref}", null, "cells merged in the data area; only the first cell of a merge holds a value, the others read as blank");
            }
        }
        // B5 (Astra H4): a cell holding a positive number that the reader does not count
        static bool Positive(object? v) => v is double d && d > 0;
        // B6 (Astra H4): a figure where none is counted: any number other than 0, a number typed as text ("23"), an Excel error or a
        // formula with no saved value. Plain words (a remark) are not figures.
        // B7 (Astra H5): text that reads as a quantity also when grouped with spaces, no-break spaces, commas or apostrophes ("1 234",
        // "1,234") or followed by a unit ("23 nos", "23 pcs") is a figure
        static bool Figure(object? v) => v switch
        {
            double d => d != 0,
            string s => NumericText(s) is double x && x != 0,
            XlsxBad => true,
            _ => false,
        };
        static string Shown(object? v) => v switch { XlsxBad b => b.Reason, string s => $"\"{Trunc(s, 20)}\" (text)", _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "" };
        // B6 (Astra M2): a footer's label is its first text in the label cells only (left of the first counted column), never a note
        // typed elsewhere on the row; percentage and other calculated rows are recognised before totals ("Total rejection %").
        static string Label(Xlsx.Grid g, int r, int upTo) => Enumerable.Range(0, upTo).Select(c => g[r, c] is string t ? Xlsx.Ws(t) : "").FirstOrDefault(t => t.Length > 0) ?? "";
        // B7 (Astra H5): a calculated label is one of the reviewed labels as a whole ("Rej. %", "Total rejection %", "Rate", "Average"),
        // never any text containing "%" ("Additional pieces from 5% sample" is a quantity row)
        static bool IsCalculatedLabel(string t) => CalculatedLabel.IsMatch(Xlsx.Ws(t));
        static bool IsTotalLabel(string t) => !IsCalculatedLabel(t) && TotalLabel.IsMatch(t);
        // B6 (Astra H5): every populated cell of a sheet, by row, so that nothing outside the columns and rows the layout names is missed
        static Dictionary<int, int[]> ByRow(Xlsx.Grid g) => g.Cells.Keys.GroupBy(k => k.Row).ToDictionary(x => x.Key, x => x.Select(k => k.Col).OrderBy(c => c).ToArray());

        var profile = DprProfile.Detect(book); var stageWise = profile.IsStageWise; var firstRow = profile.FirstRow;
        profile.CheckStages(book);
        var tr = book.Sheet(DprSheets.Trends); var trEnd = stageWise ? DprProfile.DailyEnd(tr) : int.MaxValue; var plantTotals = new Dictionary<DateOnly, long>();
        string? month = null; var days = new List<DprDay>(); var trRow = new Dictionary<DateOnly, int>();
        int[] counted = [DprLayout.TGdc, DprLayout.TCr, DprLayout.TMc, DprLayout.TMr, DprLayout.TCram, DprLayout.TWarm, DprLayout.TSetting, .. stageWise ? [DprProfile.PlantTotal] : Array.Empty<int>()];
        Grid(tr, firstRow, trEnd == int.MaxValue ? trEnd : trEnd - 1, c => c == DprLayout.TDate || counted.Contains(c));
        // B6 (Astra H5): every populated row from the first day row, however far down (a total on row 603 is read and checked)
        var trRows = ByRow(tr);
        // R127: the plant's new sheet has a table of earlier months below the days, whose columns from N have other meanings
        if (trEnd < int.MaxValue) { notes.Add($"{DprSheets.Trends}!A{trEnd + 1}: the table of earlier months from here on has columns of its own. It was not read."); foreach (var r in trRows.Keys.Where(r => r >= trEnd).ToList()) trRows.Remove(r); }
        // B7 (Astra H5): every populated column of Rej. Trends is classified by its heading (B13: the text in the two heading rows above the first day row).
        // Counted columns are read; Dispatch (P) and the left-out rejects (T) are informational; a column headed by a reviewed
        // calculated label (%, rate, PPM, average, target) is calculated. A figure in any other column, on a day row or a footer,
        // is a failed check naming the cell: the register does not count it.
        // B9 (Astra M5): a heading merged across columns (O40:P40 "Total Dispatch Nos.") is read from its first cell for every column it
        // covers. It counts as a column's own heading only when the merge cannot mean two measures: it covers no counted column and not
        // both informational columns. Otherwise the column has no heading of its own and its figures are named.
        var trMerges = tr.MergeRanges().Where(m => m.Top < firstRow).ToList();
        var mergedOnly = new HashSet<int>();
        var headMerge = new Dictionary<int, string>();   // B11 (Astra H5): the merge a column's heading is read from
        string TrendsHead(int c)
        {
            bool TwoMeasures((string Ref, int Top, int Left, int Bottom, int Right) m)
            {
                var cols = Enumerable.Range(m.Left, m.Right - m.Left + 1).ToList();
                return cols.Count > 1 && (cols.Any(x => counted.Contains(x)) || (cols.Contains(DprLayout.TDispatch) && cols.Contains(DprLayout.TLeftOut)));
            }
            // B13 (Astra M3): the heading is read from the reviewed heading rows only (rows 39 and 40, just above the first day row),
            // measure and unit together ("Warm-up" over "Nos." reads "Warm-up Nos."). Text further up (a sheet title in row 1) never
            // gives a populated column its meaning: a column with nothing in those rows has no heading, and its figures are named.
            var parts = new List<string>(); var seen = new HashSet<(int, int)>();
            for (var r = firstRow - DprLayout.TrendsHeadRows; r < firstRow; r++)
            {
                // the cells of a merge at this row: its first cell holds the text (also when c is that first cell); a merge that
                // covers both heading rows is read once
                var merge = trMerges.FirstOrDefault(m => m.Top <= r && r <= m.Bottom && m.Left <= c && c <= m.Right);
                var at = merge.Ref is null ? (r, c) : (merge.Top, merge.Left);
                if (!seen.Add(at)) continue;
                if (tr[at.Item1, at.Item2] is string t && Xlsx.Ws(t) is { Length: > 0 } h)
                {
                    if (merge.Ref is not null && TwoMeasures(merge)) mergedOnly.Add(c);
                    if (merge.Ref is not null && !(headMerge.TryGetValue(c, out var had) && trMerges.Any(m => m.Ref == had && m.Right > m.Left))) headMerge[c] = merge.Ref;
                    parts.Add(h);
                }
            }
            if (parts.Count > 0) return string.Join(" ", parts);
            return "";
        }
        var trHeads = new Dictionary<int, string>();
        // B8 (Astra H4): Dispatch (P) and the left-out rejects (T) are informational only under their own heading; the position alone
        // exempts nothing ("Additional casting rejections" typed over column P is a quantity the register does not count)
        string Head(int c) => trHeads.TryGetValue(c, out var h) ? h : trHeads[c] = stageWise ? DprProfile.Head(tr, c).Text : TrendsHead(c);
        bool Informational(int c)
        {
            var h = Head(c);   // reads the heading first: it notes a merge that may mean two measures
            if (mergedOnly.Contains(c)) return false;
            if (stageWise) return DprProfile.Other.TryGetValue(c, out var own) && own.IsMatch(h);
            return (c == DprLayout.TDispatch && DispatchHead.IsMatch(h)) || (c == DprLayout.TLeftOut && LeftOutHead.IsMatch(h));
        }
        // B10 (Astra H5): a merge that may mean two measures decides FIRST: a column under it is neither informational nor calculated
        // ("Rejection % of production" merged over P40:R40, which covers a counted column), so its figures are named
        bool Uncounted(int c)
        {
            if (c == DprLayout.TDate || counted.Contains(c)) return false;
            var h = Head(c);
            return mergedOnly.Contains(c) || (!Informational(c) && !IsCalculatedLabel(h));
        }
        void UncountedFigures(int r, DateOnly? date, string why)
        {
            foreach (var c in trRows[r].Where(c => Uncounted(c) && Figure(tr[r, c])))
            {
                var head = trHeads[c];
                Control(DprControl.Fails, $"{DprSheets.Trends}!{Xlsx.ColName(c)}{r + 1}", date, $"{why} under {(head == "" ? "no heading" : $"\"{Trunc(head, 40)}\"")}, a column the register does not count", Shown(tr[r, c]));
            }
        }
        var footers = new List<int>(); var totalRows = new HashSet<int>(); var unchecked1 = new SortedSet<int>();
        void EarlierRates(int r, DprDay day, DateOnly? date)
        {
            foreach (var c in trRows[r].Where(c => c > 0 && !counted.Contains(c)))
            {
                // R128 (M1): the earlier sheet's rates. Their basis there is not confirmed, so another value is a point to look at; one that is a hundred times off is wrong on any basis
                var head = Head(c); if (mergedOnly.Contains(c)) continue;
                if (tr[r, c] is XlsxBad { Error: not null } bad && IsCalculatedLabel(head)) { Open(DprControl.Error, DprSheets.Trends, r, c, date, $"{bad.Reason} under \"{Trunc(head, 40)}\"", bad.Error); continue; }
                long all = (day.CrRecorded ?? 0L) + (day.Mr ?? 0) + (day.CramRecorded ?? 0);
                (string Name, long? Lost, long?[] Made)? rate = DprProfile.EarlierCr.IsMatch(head) ? ("CR %", day.CrRecorded, [day.GdcProduction]) : DprProfile.EarlierMr.IsMatch(head) ? ("MR %", day.Mr, [day.MachiningProduction])
                    : DprProfile.Other[DprProfile.CramRate].IsMatch(head) ? ("CRAM %", day.CramRecorded, [day.MachiningProduction, day.GdcProduction]) : DprProfile.Other[DprProfile.PlantRate].IsMatch(head) ? ("overall %", all, [day.GdcProduction]) : null;
                if (rate is { Lost: long lost } x)
                    DprRate.Check(tr, r, c, x.Name, true, lost, x.Made, false, false, (kind, why, had, right) => Control(kind, $"{DprSheets.Trends}!{Xlsx.ColName(c)}{r + 1}", date, date is null ? why.Replace(" of the day", " of the row") : why, had, right), (kind, why, had, right) => Open(kind, DprSheets.Trends, r, c, date, date is null ? why.Replace(" of the day", " of the row") : why, had, right), notes.Add);
                else if (IsCalculatedLabel(head) && Figure(tr[r, c]))
                {
                    // R129: a target or an average is named in the notes; a rate that cannot be matched to its counts is a point to look at, or a wrong one passed unseen
                    if (DprProfile.Aim.IsMatch(head)) unchecked1.Add(c);
                    else Open(DprControl.Review, DprSheets.Trends, r, c, null, $"the heading \"{Trunc(head, 40)}\" does not say which counts this rate is made from, so it was not checked", Shown(tr[r, c]));
                }
            }
        }
        foreach (var r in trRows.Keys.Where(r => r >= firstRow).OrderBy(r => r))
        {
            if (!IsSerial(tr[r, 0])) { if (counted.Any(c => tr[r, c] is not null) || trRows[r].Any(c => Uncounted(c) && Figure(tr[r, c]))) footers.Add(r); continue; }
            var date = book.DateOf((double)tr[r, 0]!);
            UncountedFigures(r, date, "a figure on a day row");
            var typed = counted.Any(c => tr[r, c] is not null && !(tr[r, c] is string s && string.IsNullOrWhiteSpace(s)));
            if (!typed) continue;
            month ??= date.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            if (date.ToString("yyyy-MM", CultureInfo.InvariantCulture) != month) { Control(DprControl.Fails, $"{DprSheets.Trends}!A{r + 1}", date, $"a row dated {date:d MMM yyyy} in the {month} sheet; it is not read"); continue; }
            if (days.Any(d => d.Date == date)) { Control(DprControl.Fails, $"{DprSheets.Trends}!A{r + 1}", date, $"{date:d MMM} appears twice; the first row is used"); continue; }
            int? C(int c) => Count(tr[r, c], DprSheets.Trends, r, c, date, blankIsNull: true);
            var day = new DprDay(date, Production(tr[r, DprLayout.TGdc], DprSheets.Trends, r, DprLayout.TGdc, date), C(DprLayout.TWarm), null, C(DprLayout.TSetting), Production(tr[r, DprLayout.TMc], DprSheets.Trends, r, DprLayout.TMc, date), C(DprLayout.TMr), null, null, null,
                CrRecorded: C(DprLayout.TCr), CramRecorded: C(DprLayout.TCram), FromSheet: true);
            if (stageWise)
            {
                // setting is a count of wheels here, not a part of CR
                day = day with { SettingUsage = day.MachineSetting, MachineSetting = day.MachineSetting is null ? null : 0 };
                var total = Production(tr[r, DprProfile.PlantTotal], DprSheets.Trends, r, DprProfile.PlantTotal, date); if (total is long tt) plantTotals[date] = tt;
                DprProfile.CheckDay(tr, r, day, total, true, (c, kind, why, had, right) => Control(kind, $"{DprSheets.Trends}!{Xlsx.ColName(c)}{r + 1}", date, why, had, right), (c, kind, why, had, right) => Open(kind, DprSheets.Trends, r, c, date, why, had, right), notes.Add);
            }
            else EarlierRates(r, day, date);
            days.Add(day); trRow[date] = r;
        }
        // B11 (Astra H5) / B12 (Astra H5): the heading of a counted column must name THAT column's own measure ("GDC Production" over
        // B, "Warm-up" over R, …; CountedHead), on its own: not a merge across columns. Any other heading ("Rejection % of production"
        // merged over P40:R40, "Total Dispatch Nos." or "Additional casting rejects" typed over R) cannot tell the register what the
        // column counts, so each figure in it is a failed check naming the cell, the heading and its merge, and the all-clear is
        // withheld. The figures are still read as counts.
        foreach (var c in counted)
        {
            var h = Head(c);
            var merged = headMerge.TryGetValue(c, out var mr) && trMerges.Any(m => m.Ref == mr && m.Right > m.Left);
            if (stageWise || !merged && CountedHead.TryGetValue(c, out var ok) && ok.IsMatch(h)) continue;   // the new layout: checked before anything was read
            var why = h == "" ? "no heading" : IsCalculatedLabel(h) ? "a heading that reads as a calculated figure" : merged ? "a heading merged across columns" : $"a heading that does not name its measure ({CountedName[c]})";
            foreach (var r in trRows.Keys.Where(r => r >= firstRow && trRows[r].Contains(c) && Figure(tr[r, c])).OrderBy(r => r))
                Control(DprControl.Fails, $"{DprSheets.Trends}!{Xlsx.ColName(c)}{r + 1}", IsSerial(tr[r, 0]) ? book.DateOf((double)tr[r, 0]!) : null,
                    $"a figure in counted column {Xlsx.ColName(c)} under {(h == "" ? "no heading" : $"\"{Trunc(h, 40)}\"")}{(merged ? $" (merged {mr})" : "")}, {why}: the register cannot tell what this column counts",
                    Shown(tr[r, c]));
        }
        if (month is null) throw new InvalidDataException("No production or rejection days were found in the \"Rej. Trends\" sheet.");
        var first = DateOnly.ParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture); var nDays = DateTime.DaysInMonth(first.Year, first.Month);
        // B5 (Astra H4, M3): a Rej. Trends row with figures but no date of the month. A labelled total must be the sum of the days; an
        // average, percentage or target row is calculated and not read; any other row's figures (a number in the date cell that is
        // not a date, an unlabelled row) are named, since they are not counted.
        foreach (var r in footers)
        {
            var label = Label(tr, r, DprLayout.TGdc);   // B6 (Astra M2): the label cell (column A), not notes elsewhere on the row
            if (IsTotalLabel(label) || stageWise && DprProfile.TillDate.IsMatch(label))
            {
                totalRows.Add(r);
                foreach (var c in counted)
                {
                    if (tr[r, c] is null || tr[r, c] is string sb && string.IsNullOrWhiteSpace(sb)) continue;
                    var tot = Production(tr[r, c], DprSheets.Trends, r, c, null);
                    var sum = stageWise && c == DprProfile.PlantTotal ? plantTotals.Values.Sum() : days.Sum(d => (stageWise && c == DprProfile.SettingWheels ? d.SettingUsage : TrendsValue(d, c)) ?? 0);
                    // R127: setting is deducted from the month also on a day without a sufficient count, which has no production of its own to add.
                    // The total can be lower than the days by at most those setting wheels; the exact count of such a day is not in the workbook.
                    if (stageWise && c == DprLayout.TMc && tot is long whole && days.Where(DprProfile.Uncovered).ToList() is { Count: > 0 } open && whole <= sum && whole >= sum - open.Sum(d => (long)d.SettingUsage!.Value))
                        notes.Add($"{DprSheets.Trends}!{Xlsx.ColName(c)}{r + 1}: the total is {whole}, the days add up to {sum}. Setting wheels without a sufficient count on {string.Join(", ", open.Select(d => d.Date.ToString("d MMM", CultureInfo.InvariantCulture)))}.");
                    else if (tot is long t && t != sum)
                        Control(DprControl.Fails, $"{DprSheets.Trends}!{Xlsx.ColName(c)}{r + 1}", null, $"the \"{Trunc(label, 30)}\" row is not the sum of the days", t.ToString(CultureInfo.InvariantCulture), sum.ToString(CultureInfo.InvariantCulture));
                }
                {
                    long? T(int c) => tr[r, c] is double v && v >= 0 ? (long)Math.Round(v) : null;   // the rates of the total row follow from its own sums, never from the daily rates
                    int? I(int c) => T(c) is long v ? (int)Math.Min(v, int.MaxValue) : null;
                    if (!stageWise) EarlierRates(r, new DprDay(DateOnly.MinValue, T(DprLayout.TGdc), null, null, null, T(DprLayout.TMc), I(DprLayout.TMr), null, null, null, CrRecorded: I(DprLayout.TCr), CramRecorded: I(DprLayout.TCram), FromSheet: true), null);
                    else DprProfile.CheckDay(tr, r, new DprDay(DateOnly.MinValue, T(DprLayout.TGdc), null, null, 0, T(DprLayout.TMc), I(DprLayout.TMr), null, null, null, I(DprLayout.TCr), I(DprLayout.TCram), true, I(DprProfile.SettingWheels)), T(DprProfile.PlantTotal), DprProfile.IsMarked(tr),
                        (c, kind, why, had, right) => Control(kind, $"{DprSheets.Trends}!{Xlsx.ColName(c)}{r + 1}", null, why.Replace(" of the day", " of the row"), had, right), (c, kind, why, had, right) => Open(kind, DprSheets.Trends, r, c, null, why.Replace(" of the day", " of the row"), had, right), notes.Add);
                }
                UncountedFigures(r, null, $"a figure on the \"{Trunc(label, 30)}\" row");
                continue;
            }
            // B8 (Astra H4): a calculated row ("Total rejection %") is not read in its counted columns, but a figure in a column the
            // register does not count is still named
            if (label.Length > 0 && IsCalculatedLabel(label)) { UncountedFigures(r, null, $"a figure on the calculated \"{Trunc(label, 30)}\" row"); continue; }
            var why = tr[r, 0] is double dv ? $"the date cell holds {dv.ToString(CultureInfo.InvariantCulture)}, which is not a date" : label.Length > 0 ? $"a row labelled \"{Trunc(label, 40)}\", not a date" : "a row with no date";
            foreach (var c in counted.Where(c => Figure(tr[r, c])))
                Control(tr[r, 0] is double ? DprControl.Unknown : DprControl.Fails, $"{DprSheets.Trends}!{Xlsx.ColName(c)}{r + 1}", null, $"{why}; this figure is not counted", Shown(tr[r, c]));
            UncountedFigures(r, null, why);
        }
        var dayset = days.Select(d => d.Date).ToHashSet();

        var rows = new List<DprStageRow>();
        var combined = new Dictionary<(DateOnly, string), (int Row, int Qty, long Total, Dictionary<string, (long Q, int Col)> By)>(); var machined = new Dictionary<(DateOnly, string), (long Gross, long? Net, List<(int Row, long Gross, long Net)> Rows)>();
        if (unchecked1.Count > 0) notes.Add($"{DprSheets.Trends}: the calculated figures in column {string.Join(", ", unchecked1.Select(Xlsx.ColName))} are not worked out by the register. They were not checked.");
        var own = DprProfile.IsMarked(tr); var quantity = new Dictionary<string, int>(StringComparer.Ordinal); var read = new HashSet<string>();
        foreach (var name in stageWise && book.HasSheet(DprProfile.CramAll) ? [.. profile.StageSheets, DprProfile.CramAll] : profile.StageSheets)
        {
            if (!book.HasSheet(name)) { Control(DprControl.Missing, name, null, "the sheet is missing; it is not compared"); continue; }
            var g = book.Sheet(name);
            var gdc = name == DprSheets.Gdc;
            var hdr = Enumerable.Range(0, DprLayout.MaxCol).Select(c => g.Text(2, c)).ToArray();
            var rq = gdc && !stageWise ? DprLayout.GdcRejQty : Array.FindIndex(hdr, h => h.Contains("REJ", StringComparison.OrdinalIgnoreCase) && h.Contains("QTY", StringComparison.OrdinalIgnoreCase));
            if (rq < 0) { Grid(g, DprLayout.StageFirstRow, int.MaxValue, _ => true); Control(DprControl.Missing, name, null, "no Rej. Qty column; the sheet is not compared"); continue; }
            read.Add(name); quantity[name] = rq; var rateCol = rq + 1 < DprLayout.MaxCol && IsCalculatedLabel(hdr[rq + 1]) && (hdr[rq + 1].Contains('%') || hdr[rq + 1].Contains("percent", StringComparison.OrdinalIgnoreCase)) ? rq + 1 : -1;
            // R128 (M2): the earlier sheets have headings of their own; one that names no production, or the other shop's, is a point to look at
            if (!stageWise && ProductionHeading.Stage(g) is { Length: > 0 } made0 && (ProductionHeading.Read(made0) is not { } meant ? !EarlierProduction.IsMatch(made0) : meant.Of == (gdc ? ProductionHeading.Of.Machining : ProductionHeading.Of.Casting)))
                Open(DprControl.Review, name, DprLayout.StageHeadRow, 3, null, $"\"{Trunc(made0, 40)}\" is not a known heading for {(gdc ? ProductionHeading.CastingBasis : "machining production")}", made0);
            var repeats = new Dictionary<(DateOnly, string), List<(int Row, long D)>>(); var counts = new Dictionary<(DateOnly Date, string Model), List<(int Row, long? D, int Setting, int At)>>();
            Grid(g, DprLayout.StageFirstRow, stageWise ? DprProfile.SummaryRow - 1 : int.MaxValue, c => c <= rq, dayBlocks: stageWise);
            var from = gdc ? DprLayout.GdcFirstDefect : 4;
            var stageOnly = new List<int>(); var helpers = new List<(int Row, int Col)>(); var byModel = new Dictionary<string, long[]>(StringComparer.Ordinal); var summary = new Dictionary<string, (int Row, long?[] Sum)>(StringComparer.Ordinal);
            var colSum = new long[rq + 1];
            var cellsByRow = ByRow(g);
            // B5 (Astra H4): right of Rej. Qty only calculated percentage columns ("Rej. %") are expected; a figure in any other is named.
            // B6 (Astra H4, H5): every populated column of the row, also beyond the reader's columns (BI and further right), and a number
            // typed as text, an Excel error or a formula with no saved value, not only a positive number.
            void Beyond(int r, DateOnly? date)
            {
                if (!cellsByRow.TryGetValue(r, out var cols)) return;
                foreach (var c in cols.Where(c => c > rq))
                {
                    var head = g.Text(2, c);
                    // R127: the plant's own sheet keeps charts and rankings right of its table, without a heading in the heading row. They are named once
                    if (stageWise && head == "" && Figure(g[r, c])) { helpers.Add((r, c)); continue; }
                    if (stageWise && gdc && DprProfile.Other[DprProfile.HeatTreated].IsMatch(head)) continue;
                    if (c != rateCol && g[r, c] is XlsxBad { Error: not null } shown && IsCalculatedLabel(head)) Open(DprControl.Error, name, r, c, date, $"{shown.Reason} under \"{Trunc(head, 30)}\"", shown.Error);
                    if (Figure(g[r, c]) && !IsCalculatedLabel(head))
                        Control(DprControl.Unknown, $"{name}!{Xlsx.ColName(c)}{r + 1}", date, $"{(c >= DprLayout.MaxCol ? "a figure beyond the columns the register reads" : "a figure right of Rej. Qty")} under {(head == "" ? "no heading" : $"\"{Trunc(head, 30)}\"")}; it is not counted", Shown(g[r, c]));
                }
            }
            // R128 (M1): the rate beside Rej. Qty. The plant's own sheet divides by production with the setting wheels; ours never does
            void Rate(int r, DateOnly? date, long lost, long? made, long setting, long? net, bool blankMatters = true)
            {
                var without = name == DprSheets.Mr && made is long m0 ? Math.Max(0, m0 - setting) : (long?)null; long?[] over = stageWise && own ? [name == DprSheets.Mr ? without : made] : name == DprSheets.Mr ? [without, made] : [made, net];
                DprRate.Check(g, r, rateCol, "the rejection %", true, lost, over, stageWise && own, blankMatters && stageWise && own, (kind, why, had, right) => Control(kind, $"{name}!{Xlsx.ColName(rateCol)}{r + 1}", date, why.Replace(" of the day", " of the row"), had, right),
                    (kind, why, had, right) => Open(kind, name, r, rateCol, date, why.Replace(" of the day", " of the row"), had, right), notes.Add);
            }
            // the same rate on a row of sums: the month above or below the days, or one model of the month summary
            void SumRate(int r, string? of)
            {
                if (rateCol < 0 || g[r, rateCol] is null) return;
                var sum = of is null ? colSum : byModel[of]; long Of(int c) => g[r, c] is double v && v >= 0 && v < 1e12 ? (long)Math.Round(v) : sum[c];
                var setting = Enumerable.Range(from, Math.Max(0, rq - from)).Where(c => string.Equals(hdr[c], DprLayout.Setting, StringComparison.OrdinalIgnoreCase)).Sum(Of);
                var nets = machined.Where(x => of is null || x.Key.Item2 == of).Select(x => x.Value.Net).ToList();
                Rate(r, null, Of(rq), Of(3), setting, name == DprSheets.CramMc || nets.Count == 0 || nets.Contains(null) ? null : nets.Sum(), blankMatters: false);
            }
            for (var day = 1; day <= nDays; day++)
            {
                var date = first.AddDays(day - 1);
                for (var r = DprLayout.StageFirstRow + DprLayout.DayBlock * (day - 1); r < DprLayout.StageFirstRow + DprLayout.DayBlock * day; r++)
                {
                    // B4 (Astra M1): the model name as typed (quotes kept): "AB" and "A'B" are two names, flagged if both appear
                    var written = g[r, 2] as string ?? Convert.ToString(g[r, 2], CultureInfo.InvariantCulture) ?? "";
                    var model = own && stageWise && Xlsx.Ws(written) != "" ? written.Trim() : Xlsx.Ws(written);   // our own export writes the name as the register has it: two names that differ in the spaces inside them are two models there (R128 L10: a space typed after a name is not)
                    Beyond(r, date);
                    if (model is "" or "0" or "---")
                    {
                        if (Enumerable.Range(3, rq - 2).Any(c => Count(g[r, c], name, r, c, date) > 0))
                            Control(DprControl.Fails, $"{name}!C{r + 1}", date, "quantities in a row with no model; they are not counted");
                        continue;
                    }
                    if (IsSerial(g[r, 0]) && book.DateOf((double)g[r, 0]!) is var rowDate && rowDate != date)
                        Control(DprControl.Fails, $"{name}!A{r + 1}", date, $"a row dated {rowDate:d MMM} inside the {date:d MMM} block; it is counted on {date:d MMM}", rowDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                    else if (g[r, 0] is double dn && !IsSerial(dn))   // B5 (Astra M3): a number that is not a date of the date system (3, 45.7e6) is not a date
                        Control(DprControl.Unknown, $"{name}!A{r + 1}", date, $"the date cell holds {dn.ToString(CultureInfo.InvariantCulture)}, which is not a date", dn.ToString(CultureInfo.InvariantCulture), date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                    else if (g[r, 0] is not null and not double && !(g[r, 0] is string s0 && string.IsNullOrWhiteSpace(s0)))
                        Control(DprControl.Unknown, $"{name}!A{r + 1}", date, "the date cell is not a date");
                    var defects = new Dictionary<string, int>(StringComparer.Ordinal); var setting = 0; var rowSum = 0;
                    for (var c = from; c < rq; c++)
                    {
                        var q = Count(g[r, c], name, r, c, date) ?? 0; if (q == 0) continue;
                        if (hdr[c] == "") { Control(DprControl.Unknown, $"{name}!{Xlsx.ColName(c)}{r + 1}", date, "a count in a column with no defect heading; it is not counted", q.ToString(CultureInfo.InvariantCulture)); continue; }
                        if (string.Equals(hdr[c], DprLayout.Setting, StringComparison.OrdinalIgnoreCase)) { setting += q; continue; }
                        defects[hdr[c]] = (defects.TryGetValue(hdr[c], out var o) ? o : 0) + q; rowSum += q;
                    }
                    var warm = gdc ? Count(g[r, DprLayout.GdcWarm], name, r, DprLayout.GdcWarm, date) ?? 0 : 0;
                    var total = Count(g[r, rq], name, r, rq, date) ?? 0;
                    if (total != rowSum + warm)
                        Control(DprControl.Fails, $"{name}!{Xlsx.ColName(rq)}{r + 1}", date, $"Rej. Qty is not the sum of its defects{(gdc ? " and warm-up" : "")}", total.ToString(CultureInfo.InvariantCulture), (rowSum + warm).ToString(CultureInfo.InvariantCulture));
                    var typed = Production(g[r, 3], name, r, 3, date); var processed = stageWise ? Net(typed) : typed;
                    // R127: what column D of the plant's new sheets stands for. Machining includes the setting wheels of column J; the later sheets repeat it, so
                    // it is compared with the machining sheet and never taken as a count of their own
                    long? Net(long? d)
                    {
                        if (gdc) return d;
                        if (name != DprSheets.Mr) { var again = !repeats.TryAdd((date, model), []); if (d > 0) repeats[(date, model)].Add((r, d.Value)); return name == DprSheets.CramMc && !again && machined.TryGetValue((date, model), out var mc) ? mc.Net : null; }
                        if (!counts.TryGetValue((date, model), out var all)) counts[(date, model)] = all = [];
                        all.Add((r, d, setting, rows.Count)); return d is long wheels ? Math.Max(0, wheels - setting) : null;   // a count of 0 with setting wheels: a stopped day
                    }
                    for (var c = 3; c <= rq; c++) colSum[c] += Cell(c);
                    if (rateCol > 0) Rate(r, date, total, typed, setting, name == DprSheets.CramMc || !machined.TryGetValue((date, model), out var known0) ? null : known0.Net);
                    if (stageWise) { if (!byModel.TryGetValue(model, out var mine)) byModel[model] = mine = new long[rq + 1]; for (var c = 3; c <= rq; c++) mine[c] += Cell(c); }
                    long Cell(int c) => c == 3 ? typed ?? 0 : c == rq ? total : c == DprLayout.GdcWarm && gdc ? warm : Positive(g[r, c]) && (double)g[r, c]! <= MaxCount && hdr[c] != "" ? (int)Math.Round((double)g[r, c]!) : 0;
                    if (name == DprProfile.CramAll) 
                    {
                        var all = combined.TryGetValue((date, model), out var sofar) ? sofar : (Row: r, Qty: rq, Total: 0L, By: new Dictionary<string, (long Q, int Col)>());
                        for (var c = from; c < rq; c++) if (hdr[c] != "" && Cell(c) is > 0 and var q) all.By[DprReconcile.Norm(hdr[c])] = (all.By.GetValueOrDefault(DprReconcile.Norm(hdr[c])).Q + q, c);
                        combined[(date, model)] = all with { Total = all.Total + total }; continue;
                    }
                    if (processed is null && warm == 0 && rowSum == 0 && setting == 0) continue;
                    if (!dayset.Contains(date)) { if (!stageOnly.Contains(day)) stageOnly.Add(day); }
                    rows.Add(new DprStageRow(date, name, model, processed, warm, defects, stageWise ? 0 : setting) { SettingUsage = stageWise ? setting : 0 });
                }
            }
            // a model can stand on more than one row of a day: its counts and its setting wheels are added before one is taken from the other
            foreach (var ((date, model), all) in counts.Where(x => x.Value.Any(y => y.D is not null)))
            {
                var with = all.Where(x => x.D is not null).ToList(); long gross = with.Sum(x => x.D!.Value), setting = all.Sum(x => (long)x.Setting); long? net = gross > 0 && setting > gross ? null : Math.Max(0, gross - setting);
                machined[(date, model)] = (gross, net, [.. with.Select(x => (x.Row, x.D!.Value, Math.Max(0, x.D!.Value - x.Setting)))]);
                if (net is null && own) notes.Add($"{name}!D{with[0].Row + 1}: more setting wheels ({setting}) than wheels machined ({gross}); there is no production without setting.");
                else if (net is null) Control(DprControl.Fails, $"{name}!D{with[0].Row + 1}", date, "more setting wheels than wheels machined", N(gross), N(setting));
                if (net is null || with.Sum(x => rows[x.At].Processed ?? 0) != net) for (var i = 0; i < with.Count; i++) rows[with[i].At] = rows[with[i].At] with { Processed = i == 0 ? net : null };
            }
            // the production that the plant repeats on the later sheets: the rows of a model together, the whole on each of its rows, or that of one of its rows
            foreach (var ((date, model), at) in repeats.Where(x => x.Value.Count > 0))
            {
                var post = name == DprProfile.PostOps; var cast = post ? rows.Where(x => x.Date == date && x.Model == model && x.Sheet == DprSheets.Gdc && x.Processed is not null).Select(x => x.Processed!.Value).ToList() : [];
                var known = machined.TryGetValue((date, model), out var mc); long?[] right = post ? [cast.Count == 0 ? null : cast.Sum()] : known ? [mc.Net, mc.Gross] : [null];
                bool Some(IEnumerable<long> of) { var left = of.ToList(); return at.All(y => left.Remove(y.D)); }   // each row of the first sheet once
                if (right.Any(x => x is not null && (at.Sum(y => y.D) == x || at.All(y => y.D == x))) || (post ? Some(cast) : known && (Some(mc.Rows.Select(x => x.Net)) || Some(mc.Rows.Select(x => x.Gross))))) continue;
                Control(DprControl.Fails, $"{name}!D{at[0].Row + 1}", date, $"not the {(post ? "casting" : "machining")} production of this model on {(post ? DprSheets.Gdc : DprSheets.Mr)}", N(at.Sum(y => y.D)), right[0]?.ToString(CultureInfo.InvariantCulture));
            }
            foreach (var day in stageOnly) Control(DprControl.Missing, $"{DprSheets.Trends}", first.AddDays(day - 1), $"{name} has entries on {first.AddDays(day - 1):d MMM} but Rej. Trends has no figures for that day");
            // B5 (Astra H4): rows below the last day block. A labelled total must be the sum of the month's rows column by column; a
            // percentage or average row is calculated; a model row or any other figure there is outside every day and not counted.
            var end = DprLayout.StageFirstRow + DprLayout.DayBlock * nDays;
            foreach (var r in cellsByRow.Keys.Where(r => r >= end).OrderBy(r => r))   // B6 (Astra H5): however far down
            {
                Beyond(r, null);
                var label = Label(g, r, 3);
                if (stageWise && r >= DprProfile.SummaryRow && !IsTotalLabel(label))
                {
                    // the plant's month summary by model repeats the days: it is checked against them. The rankings around it are not read.
                    var summed = r >= DprProfile.SummaryFirst && r < DprProfile.SummaryFirst + DprLayout.DayBlock;
                    if (summed && g[r, 2] is string t && Xlsx.Ws(t) is { Length: > 0 } of && byModel.ContainsKey(of))
                    {
                        var had = summary.TryGetValue(of, out var h) ? h : summary[of] = (r, new long?[rq + 1]);
                        for (var c = 3; c <= rq; c++) if ((c == 3 || hdr[c] != "") && Production(g[r, c], name, r, c, null) is long v) had.Sum[c] = (had.Sum[c] ?? 0) + v;
                    }
                    else if (summed && g[r, 2] is string t2 && Xlsx.Ws(t2) is { Length: > 0 } other && other is not ("0" or "---") && !IsCalculatedLabel(other) && Enumerable.Range(3, rq - 2).FirstOrDefault(c => Figure(g[r, c]), -1) is >= 0 and var at)
                        Control(DprControl.Fails, $"{name}!{Xlsx.ColName(at)}{r + 1}", null, $"\"{Trunc(other, 30)}\" has figures in the month summary but no row on any day", Shown(g[r, at]));
                    else helpers.AddRange(cellsByRow[r].Where(c => c >= 3 && c <= rq && Figure(g[r, c])).Select(c => (r, c)));
                    continue;
                }
                if (IsTotalLabel(label))
                {
                    for (var c = 3; c <= rq; c++)
                    {
                        if (g[r, c] is null || g[r, c] is string sb && string.IsNullOrWhiteSpace(sb)) continue;
                        if (Production(g[r, c], name, r, c, null) is long t && t != colSum[c])
                            Control(DprControl.Fails, $"{name}!{Xlsx.ColName(c)}{r + 1}", null, $"the \"{Trunc(label, 30)}\" row is not the sum of the month's rows", t.ToString(CultureInfo.InvariantCulture), colSum[c].ToString(CultureInfo.InvariantCulture));
                    }
                    SumRate(r, null);
                    continue;
                }
                // B8 (Astra H4) / B9 (Astra M2): a calculated row of this stage sheet ("Total rejection %") is not read in its counted
                // columns (a percentage there is accepted); a figure right of Rej. Qty on it was named above (Beyond), by its stage cell
                if (label.Length > 0 && IsCalculatedLabel(label)) continue;
                var cells = Enumerable.Range(3, rq - 2).Where(c => Figure(g[r, c])).ToList();
                if (cells.Count > 0)
                    Control(DprControl.Fails, $"{name}!{Xlsx.ColName(cells[0])}{r + 1}", null, $"{(g[r, 2] is null ? "figures" : $"model \"{Trunc(Convert.ToString(g[r, 2], CultureInfo.InvariantCulture) ?? "", 30)}\"")} below the last day block (row {r + 1}, {cells.Count} cell{(cells.Count == 1 ? "" : "s")}: {string.Join(", ", cells.Take(6).Select(c => Xlsx.ColName(c) + (r + 1)))}); not counted on any day");
            }
            SumRate(DprProfile.StageTotalRow, null);
            if (!stageWise) continue;
            foreach (var (of, (r, _)) in summary) SumRate(r, of);
            foreach (var (of, (r, sum)) in summary)
                for (var c = 3; c <= rq; c++)
                    if (sum[c] is long v && v != byModel[of][c]) Control(DprControl.Fails, $"{name}!{Xlsx.ColName(c)}{r + 1}", null, $"the month summary of \"{Trunc(of, 30)}\" is not the sum of its days", N(v), N(byModel[of][c]));
            if (summary.Count > 0) foreach (var (of, sum) in byModel.Where(x => !summary.ContainsKey(x.Key) && x.Value.Any(v => v > 0)))
                Control(DprControl.Fails, $"{name}!C{DprProfile.SummaryFirst + 1}", null, $"the month summary has no row for \"{Trunc(of, 30)}\", which has figures on the days", null, N(sum[rq]));
            for (var c = 3; c <= rq; c++)   // the totals above the days
                if ((c == 3 || hdr[c] != "") && Production(g[DprProfile.StageTotalRow, c], name, DprProfile.StageTotalRow, c, null) is long v && v != colSum[c]) Control(DprControl.Fails, $"{name}!{Xlsx.ColName(c)}{DprProfile.StageTotalRow + 1}", null, "the total above the days is not their sum", N(v), N(colSum[c]));
            if (helpers.Count > 0) notes.Add($"{name}: {helpers.Count} figures outside the table, from {Xlsx.ColName(helpers[0].Col)}{helpers[0].Row + 1}, stand under no heading of the table (rankings and charts). They were not read.");
        }
        if (stageWise && book.HasSheet(DprProfile.CramAll))
        {
            // the combined sheet repeats the three later sheets: a check, never a second source
            var three = rows.Where(x => x.Sheet is DprSheets.CramMc or DprSheets.Pt or DprSheets.Fi).GroupBy(x => (x.Date, x.Model)).ToDictionary(x => x.Key, x => (Total: x.Sum(y => (long)y.Rejected),
                By: x.SelectMany(y => y.Defects).GroupBy(d => DprReconcile.Norm(d.Key)).ToDictionary(d => d.Key, d => d.Sum(y => (long)y.Value))));
            foreach (var key in three.Keys.Union(combined.Keys).OrderBy(k => k))
            {
                var want = three.GetValueOrDefault(key); var there = combined.TryGetValue(key, out var has); string Cell(int col) => $"{DprProfile.CramAll}!{(there ? $"{Xlsx.ColName(col)}{has.Row + 1}" : $"C{DprLayout.StageFirstRow + DprLayout.DayBlock * (key.Item1.Day - 1) + 1}")}";
                if (want.Total != has.Total) { Control(DprControl.Fails, Cell(has.Qty), key.Item1, $"\"{Trunc(key.Item2, 30)}\": the combined sheet is not {DprSheets.CramMc} + PT + FI", N(has.Total), N(want.Total)); continue; }
                foreach (var d in (want.By?.Keys ?? Enumerable.Empty<string>()).Union(has.By?.Keys ?? Enumerable.Empty<string>()).Order(StringComparer.Ordinal))
                    if ((want.By?.GetValueOrDefault(d) ?? 0, has.By?.GetValueOrDefault(d) ?? (0, 0)) is var (a, b) && a != b.Q)
                        Control(DprControl.Fails, Cell(b.Col > 0 ? b.Col : has.Qty), key.Item1, $"\"{Trunc(key.Item2, 30)}\", {Trunc(d, 30)}: the combined sheet is not {DprSheets.CramMc} + PT + FI", N(b.Q), N(a));
            }
        }
        else if (stageWise) notes.Add($"{DprProfile.CramAll}: the sheet is missing, so the later stages were not checked against it.");
        if (stageWise)
            foreach (var d in days)
            {
                // "Rej. Trends" repeats the stage sheets: each figure of the day is compared with them
                long Of(string sheet, Func<DprStageRow, long> f) => rows.Where(x => x.Date == d.Date && x.Sheet == sheet).Sum(f);
                void Same(int c, long? day, long stage, string what, params string[] from)
                {
                    if (from.All(read.Contains) && (day ?? 0) != stage) Control(DprControl.Fails, $"{DprSheets.Trends}!{Xlsx.ColName(c)}{trRow[d.Date] + 1}", d.Date, $"{what} is not that of {string.Join(" + ", from)}", day?.ToString(CultureInfo.InvariantCulture), N(stage));
                }
                Same(DprLayout.TWarm, d.WarmUp, Of(DprSheets.Gdc, x => x.WarmUp), "warm-up", DprSheets.Gdc); Same(DprLayout.TCr, d.CrRecorded, Of(DprSheets.Gdc, x => x.Rejected) + Of(DprProfile.PostOps, x => x.Rejected), "consolidated CR", DprSheets.Gdc, DprProfile.PostOps);
                Same(DprLayout.TMr, d.Mr, Of(DprSheets.Mr, x => x.Rejected), "actual MR", DprSheets.Mr); Same(DprProfile.SettingWheels, d.SettingUsage, Of(DprSheets.Mr, x => x.SettingUsage), "the count of setting wheels", DprSheets.Mr);
                Same(DprLayout.TCram, d.CramRecorded, Of(DprSheets.CramMc, x => x.Rejected) + Of(DprSheets.Pt, x => x.Rejected) + Of(DprSheets.Fi, x => x.Rejected), "consolidated CRAM", DprSheets.CramMc, DprSheets.Pt, DprSheets.Fi);
                // our own export leaves a day's production blank when one model's count cannot be used: there the blank is noted, not failed
                void Repeated(int c, long? day, long stage, string what, string sheet)
                {
                    if (day is not null || !own) Same(c, day, stage, what, sheet);
                    else if (stage > 0 && read.Contains(sheet)) notes.Add($"{DprSheets.Trends}!{Xlsx.ColName(c)}{trRow[d.Date] + 1}: no {what}, while {sheet} has {N(stage)}.");
                }
                Repeated(DprLayout.TGdc, d.GdcProduction, Of(DprSheets.Gdc, x => x.Processed ?? 0), "casting production", DprSheets.Gdc);
                // setting wheels of a model without a count: taken off the day's production when the counts include setting, and not when they are older counts without
                // it. Our own export has both kinds and does not say which; the plant's sheet counts setting in.
                var made = machined.Where(x => x.Key.Item1 == d.Date).Select(x => x.Value).ToList(); var less = Math.Max(0, made.Sum(x => x.Gross) - Of(DprSheets.Mr, x => x.SettingUsage));
                Repeated(DprLayout.TMc, d.MachiningProduction, own && d.MachiningProduction == made.Sum(x => x.Net ?? 0) ? d.MachiningProduction!.Value : less, "machining production without setting", DprSheets.Mr);
            }
        if (stageWise && !own)
            // the plant's formula over empty cells shows 0: without a count on the stage sheet, the day's production is missing, not zero (our own export leaves the cell blank)
            for (var i = 0; i < days.Count; i++)
            {
                bool Counted(string sheet) => !book.HasSheet(sheet) || rows.Any(x => x.Date == days[i].Date && x.Sheet == sheet && x.Processed is not null);
                var noCast = days[i].GdcProduction is 0 && !Counted(DprSheets.Gdc); var noMade = days[i].MachiningProduction is 0 && !Counted(DprSheets.Mr);
                if (!noCast && !noMade) continue;
                days[i] = days[i] with { GdcProduction = noCast ? null : days[i].GdcProduction, MachiningProduction = noMade ? null : days[i].MachiningProduction };
                notes.Add($"{days[i].Date:d MMM}: {DprSheets.Trends} shows a {(noCast && noMade ? "casting and machining" : noCast ? "casting" : "machining")} production of 0, but the stage sheet has no count. It was read as missing.");
            }

        var rework = new List<DprReworkRow>();
        if (!book.HasSheet(DprSheets.Rework)) Control(DprControl.Missing, DprSheets.Rework, null, "the sheet is missing; rework is not compared");
        else
        {
            var g = book.Sheet(DprSheets.Rework);
            var dc = Enumerable.Range(0, DprLayout.MaxCol).FirstOrDefault(c => IsSerial(g[DprLayout.ReworkFirstRow, c]), -1);
            Grid(g, DprLayout.ReworkFirstRow, DprLayout.ReworkTotalRow, c => dc < 0 || c >= dc);
            if (dc < 0) Control(DprControl.Missing, DprSheets.Rework, null, "no dates were found; rework is not compared");
            else
            {
                var byHeading = layout.Rework.GroupBy(c => DprReconcile.Norm(c.Category) + "|" + DprReconcile.Norm(c.Subtype)).ToDictionary(x => x.Key, x => x.First());
                // B5 (Astra H4): every column right of the dates is accounted for. A column the register records is read. A
                // percentage column is calculated. A category's closing "Rework Qty" (where the category is booked by cause) must be
                // the sum of its cause columns, row by row; an overall total ("Overall RW Qty", "Total") must be the sum of every
                // operation column, with or without RCM welding. Any other column holding a number is named: it is not counted.
                var kinds = new List<(int Col, string Cat, string Sub, string Kind, DprReworkColumn? Known)>();
                string? cat = null;
                for (var c = dc + 1; c < DprLayout.MaxCol; c++)
                {
                    if (g.Text(3, c) is { Length: > 0 } t) cat = t;
                    var sub = g.Text(4, c);
                    var isQty = sub.StartsWith(DprLayout.ReworkQty, StringComparison.OrdinalIgnoreCase);
                    var key = cat is null ? "" : DprReconcile.Norm(cat) + "|" + DprReconcile.Norm(isQty ? DprLayout.ReworkQty : sub);
                    if (IsCalculatedLabel(sub) || (sub == "" && cat is not null && IsCalculatedLabel(cat))) { kinds.Add((c, cat ?? "", sub, "Percent", null)); continue; }   // B7 (Astra H5): whole labels
                    if (cat is not null && sub != "" && byHeading.TryGetValue(key, out var known)) { kinds.Add((c, cat, sub, "Known", known)); continue; }
                    if (IsTotalHeading(sub) || (cat is not null && (cat.Contains("OVERALL", StringComparison.OrdinalIgnoreCase) || IsTotalHeading(cat)))) { kinds.Add((c, cat ?? "", sub, "Overall", null)); continue; }
                    if (isQty && cat is not null && layout.Rework.Any(x => x.Cause is not null && DprReconcile.Norm(x.Category) == DprReconcile.Norm(cat))) { kinds.Add((c, cat, sub, "CategoryQty", null)); continue; }
                    kinds.Add((c, cat ?? "", sub, "Unknown", null));
                }
                int Cell(int r, int c) => g[r, c] is double v && v >= 0 && v <= MaxCount && Math.Abs(v - Math.Round(v)) < 1e-9 ? (int)Math.Round(v) : 0;
                for (var r = DprLayout.ReworkFirstRow; r <= DprLayout.ReworkTotalRow; r++)
                {
                    var knownCols = kinds.Where(k => k.Kind == "Known").ToList();
                    foreach (var k in kinds)
                    {
                        var v = g[r, k.Col];
                        if (v is null || v is string blank && string.IsNullOrWhiteSpace(blank) || k.Kind is "Known" or "Percent") continue;
                        var heading = $"{(k.Cat == "" ? "(no category)" : k.Cat)} · {(k.Sub == "" ? "(no heading)" : k.Sub)}";
                        if (k.Kind == "Unknown")
                        {
                            if (Figure(v)) Control(DprControl.Unknown, $"{DprSheets.Rework}!{Xlsx.ColName(k.Col)}{r + 1}", null, $"rework under \"{Trunc(heading, 50)}\", a heading the register does not record; it is not counted", Shown(v));
                            continue;
                        }
                        // B6 (Astra H4): a control cell (a category's Rework Qty, an overall total) that is populated must be readable:
                        // text such as "999", an Excel error or a formula with no saved value is a failed check, never skipped
                        var before = controls.Count;
                        var q = Count(v, DprSheets.Rework, r, k.Col, null) ?? 0;
                        if (controls.Count > before) continue;
                        if (k.Kind == "CategoryQty")
                        {
                            var causes = knownCols.Where(x => DprReconcile.Norm(x.Cat) == DprReconcile.Norm(k.Cat)).Sum(x => Cell(r, x.Col));
                            if (q != causes)
                                Control(DprControl.Fails, $"{DprSheets.Rework}!{Xlsx.ColName(k.Col)}{r + 1}", null, $"{k.Cat} · {DprLayout.ReworkQty} is not the sum of its causes", q.ToString(CultureInfo.InvariantCulture), causes.ToString(CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            var all = knownCols.Sum(x => Cell(r, x.Col));
                            var noRcm = knownCols.Where(x => !(x.Known!.Stage == "GDC" && x.Known.Operation == "Welding")).Sum(x => Cell(r, x.Col));
                            if (q != all && q != noRcm)
                                Control(DprControl.Fails, $"{DprSheets.Rework}!{Xlsx.ColName(k.Col)}{r + 1}", null, $"\"{Trunc(heading, 50)}\" is not the sum of the operation columns (with or without RCM welding)", q.ToString(CultureInfo.InvariantCulture), noRcm == all ? all.ToString(CultureInfo.InvariantCulture) : $"{noRcm} or {all}");
                        }
                    }
                }
                // B6 (Astra H5): figures outside the rework area: below the month total row (D38), or beyond the reader's columns. A
                // percentage or average row below the total is calculated; anything else there is named with its first cell.
                var rwRows = ByRow(g);
                foreach (var r in rwRows.Keys.Where(r => r >= DprLayout.ReworkFirstRow).OrderBy(r => r))
                {
                    var below = r > DprLayout.ReworkTotalRow;
                    if (below && IsCalculatedLabel(Label(g, r, dc + 1))) continue;
                    var stray = rwRows[r].Where(c => c > dc && (below || c >= DprLayout.MaxCol) && Figure(g[r, c]) && !(c < DprLayout.MaxCol && kinds.Any(k => k.Col == c && k.Kind == "Percent"))).ToList();
                    if (stray.Count > 0)
                        Control(DprControl.Fails, $"{DprSheets.Rework}!{Xlsx.ColName(stray[0])}{r + 1}", null,
                            $"{(below ? $"figures below the month total row (row {r + 1})" : "figures beyond the columns the register reads")}, {stray.Count} cell{(stray.Count == 1 ? "" : "s")}: {string.Join(", ", stray.Take(6).Select(c => Xlsx.ColName(c) + (r + 1)))}; not counted", Shown(g[r, stray[0]]));
                }
                foreach (var (c, catName, sub, _, col0) in kinds.Where(k => k.Kind == "Known"))
                {
                    var col = col0!;
                    var sum = 0;
                    for (var r = DprLayout.ReworkFirstRow; r < DprLayout.ReworkTotalRow; r++)
                    {
                        if (!IsSerial(g[r, dc])) { if (Count(g[r, c], DprSheets.Rework, r, c, null) > 0) Control(DprControl.Fails, $"{DprSheets.Rework}!{Xlsx.ColName(c)}{r + 1}", null, "a count in a row with no date; it is not counted"); continue; }
                        var date = book.DateOf((double)g[r, dc]!);
                        var q = Count(g[r, c], DprSheets.Rework, r, c, date) ?? 0;
                        if (date.ToString("yyyy-MM", CultureInfo.InvariantCulture) != month) { if (q > 0) Control(DprControl.Fails, $"{DprSheets.Rework}!{Xlsx.ColName(dc)}{r + 1}", date, $"a row dated {date:d MMM yyyy} in the {month} sheet; it is not counted"); continue; }
                        sum += q;
                        if (q > 0) rework.Add(new DprReworkRow(date, col.Stage, col.Operation, col.Cause, q));
                    }
                    // the month total row: when the sheet gives one, it must be the sum of its days
                    if (g[DprLayout.ReworkTotalRow, c] is not null && Count(g[DprLayout.ReworkTotalRow, c], DprSheets.Rework, DprLayout.ReworkTotalRow, c, null) is int tot && tot != sum)
                        Control(DprControl.Fails, $"{DprSheets.Rework}!{Xlsx.ColName(c)}{DprLayout.ReworkTotalRow + 1}", null, $"the month total of {catName} · {sub} is not the sum of its days", tot.ToString(CultureInfo.InvariantCulture), sum.ToString(CultureInfo.InvariantCulture));
                }
                rework = rework.GroupBy(x => (x.Date, x.Stage, x.Operation, x.Cause)).Select(x => x.First() with { Operations = x.Sum(y => y.Operations) }).OrderBy(x => x.Date).ThenBy(x => x.Key, StringComparer.Ordinal).ToList();
            }
        }
        // R128 (M3): the formulas behind the figures are worked out again, last, so that a sheet they refer to cannot stop the figures from being read
        (string Sheet, int Row, int Col) At(string where) { var cut = where.LastIndexOf('!'); var cell = where[(cut + 1)..]; var letters = new string(cell.TakeWhile(char.IsLetter).ToArray()); return (where[..cut], int.Parse(cell[letters.Length..], CultureInfo.InvariantCulture) - 1, Xlsx.ColIndex(letters)); }
        var formulas = new DprFormulas(book, (kind, where, what, had, right) => { if (controls.All(c => c.Where != where)) Control(kind, where, null, what, had, right); }, (kind, where, what, had, right) => { var a = At(where); Open(kind, a.Sheet, a.Row, a.Col, null, what, had, right); })
        {
            Expected = (sheet, _, c) => !stageWise ? null : sheet == DprSheets.Trends ? DprProfile.MadeFrom(c)
                : own && quantity.TryGetValue(sheet, out var qty) && c == qty + 1 ? ("the rejection %", sheet == DprSheets.Mr ? [3, qty, .. Enumerable.Range(4, qty - 4).Where(x => DprReconcile.Norm(book.Sheet(sheet).Text(2, x)) == DprReconcile.Norm(DprLayout.Setting))] : [3, qty], 3) : null,
            TotalOf = (sheet, r, c) => sheet == DprSheets.Trends ? totalRows.Contains(r) && counted.Contains(c) ? (firstRow, IsTotalLabel(Label(tr, r, DprLayout.TGdc)) ? firstRow + nDays - 1 : firstRow) : null
                : quantity.TryGetValue(sheet, out var q) && c >= 3 && c <= q && (stageWise ? r == DprProfile.StageTotalRow : r >= DprLayout.StageFirstRow + DprLayout.DayBlock * nDays) ? (DprLayout.StageFirstRow, DprLayout.StageFirstRow + DprLayout.DayBlock * nDays - 1) : null,
        };
        formulas.Add(tr, (r, c) => r >= firstRow && r < trEnd && c <= DprProfile.PlantTotal);
        foreach (var (name, q) in quantity) formulas.Add(book.Sheet(name), (r, c) => r >= DprProfile.StageTotalRow && c <= q + 1 && (!stageWise || r < DprProfile.SummaryFirst + DprLayout.DayBlock + 2));
        if (book.HasSheet(DprSheets.Rework)) formulas.Add(book.Sheet(DprSheets.Rework), (r, c) => r >= DprLayout.ReworkFirstRow && r <= DprLayout.ReworkTotalRow && c < DprLayout.MaxCol);
        if (stageWise && own)
        {
            foreach (var name in new[] { DprProfile.WarmUps, DprProfile.CramDays }.Where(book.HasSheet)) formulas.Add(book.Sheet(name), (_, _) => true);
            // our own export writes these as formulas: a number typed over one no longer follows its counts
            void Typed(Xlsx.Grid g, int r, int c) { if (g[r, c] is not null && !g.Formulas.ContainsKey((r, c))) Open(DprControl.Review, g.Name, r, c, null, "a value typed over the formula of the export", Shown(g[r, c])); }
            foreach (var r in trRow.Values.Concat(totalRows)) foreach (var c in new[] { DprProfile.CrRate, DprProfile.MrRate, DprProfile.CramRate, DprProfile.PlantRate, DprProfile.PlantTotal }) Typed(tr, r, c);
            foreach (var r in totalRows) foreach (var c in counted.Where(c => c != DprProfile.PlantTotal)) Typed(tr, r, c);
            foreach (var (name, q) in quantity) for (var c = 3; c <= q; c++) Typed(book.Sheet(name), DprProfile.StageTotalRow, c);
            if (book.HasSheet(DprProfile.CramDays) && book.Sheet(DprProfile.CramDays) is var cramDays) foreach (var r in cramDays.Cells.Keys.Where(k => k.Row >= 3).Select(k => k.Row).Distinct().ToList()) for (var c = 5; c <= 9; c++) Typed(cramDays, r, c);
            if (book.HasSheet(DprProfile.WarmUps) && book.Sheet(DprProfile.WarmUps) is var shots) foreach (var r in shots.Cells.Keys.Where(k => k.Row >= 2 && k.Col == 1).Select(k => k.Row).ToList()) Typed(shots, r, 33);
        }
        formulas.Run();
        List<DprControl> stillOpen = [.. points.Values.Take(200).Select(x => x.Cells == 1 ? x.First : x.First with { What = $"{x.First.What} (and {x.Cells - 1} more cell{(x.Cells == 2 ? "" : "s")} in this column)" })];
        if (points.Count > 200) notes.Add("More than 200 points are open; only the first 200 are listed.");
        if (controls.Count >= 500) notes.Add("More than 500 checks failed; only the first 500 are listed.");
        return new DprMonth(month, days.OrderBy(d => d.Date).ToList(), stageWise ? WithPostOps(rows, layout) : rows, rework, notes) { Controls = controls, Layout = profile.Version, Checks = new(formulas.Formulas, formulas.Verified, stillOpen) };
    }

    private static string N(long n) => n.ToString(CultureInfo.InvariantCulture);

    /// <summary>R127: the rows of the Post Operation sheet joined to the casting rows of the same day and model, as the register keeps them: the
    /// total under the casting heading, and the part found at Post Operations.</summary>
    private static List<DprStageRow> WithPostOps(List<DprStageRow> rows, DprLayout layout)
    {
        var alias = layout.Aliases.GetValueOrDefault(DprSheets.Gdc);
        var result = rows.Where(x => x.Sheet != DprProfile.PostOps).ToList();
        foreach (var x in rows.Where(x => x.Sheet == DprProfile.PostOps))
        {
            var found = x.Defects.GroupBy(d => alias?.GetValueOrDefault(DprReconcile.Norm(d.Key)) ?? d.Key).ToDictionary(g => g.Key, g => g.Sum(d => d.Value));
            var at = result.FindIndex(y => y.Sheet == DprSheets.Gdc && y.Date == x.Date && y.Model == x.Model);
            if (at < 0) { result.Add(new DprStageRow(x.Date, DprSheets.Gdc, x.Model, null, 0, found, 0) { PostOps = found }); continue; }
            var y0 = result[at];
            Dictionary<string, int> Join(IReadOnlyDictionary<string, int> a) => a.Concat(found).GroupBy(d => d.Key).ToDictionary(g => g.Key, g => g.Sum(d => d.Value));
            result[at] = y0 with { Defects = Join(y0.Defects), PostOps = Join(y0.PostOps) };
        }
        return result;
    }

    /// <summary>R128 (L11): more than any count of wheels in one cell; the sums of a month then stay far inside a whole number.</summary>
    public const int MaxCount = 200_000;
    private static readonly System.Text.RegularExpressions.Regex EarlierProduction = new(@"\bprod|\brec(?:eive)?d\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static string Trunc(string s, int n) => s.Length <= n ? s : s[..n];
    // B6 (Astra M2): approved footer labels, read in the label cell: a total ("Total", "Grand total", "Month total", "MTD", "Total qty"),
    // or a calculated row (a percentage, an average, a target, a PPM or a rate). A free-text note is neither.
    private static readonly System.Text.RegularExpressions.Regex TotalLabel = new(@"^(grand |month(ly)? |mtd )?total( (qty|quantity|nos\.?|rejection|rejections|rej\.?))?:?$|^mtd:?$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    // B7 (Astra H5): the whole label must be a reviewed calculated label: optional qualifiers (total, daily, MTD, a stage or measure such
    // as GDC, CR, MR, CRAM, rejection, rework) followed by %, percentage, rate or PPM (B8: optionally "of production" and the like);
    // or an average or target of the same. Anything
    // else (a sentence that happens to contain "%") is not calculated, and its figures are named.
    private const string Qualifiers = @"(?:(?:total|overall|daily|day|monthly|month|mtd|ytd|cum\.?|cumulative|gdc|casting|cr|mr|cram|m/?c|machining|machine shop|pt|fi|final|in-?house|customer|rej\.?|rejection|rejections|rework|rw|warm-?up|setting|dispatch|production|prod\.?)\s*)*";
    private static readonly System.Text.RegularExpressions.Regex CalculatedLabel = new(
        @"^" + Qualifiers + @"(?:%|percent|percentage|rate|ppm)(?:\s+(?:of|on)\s+(?:production|prod\.?|dispatch|casting|machining|gdc|cnc|total))?(?:\s*\(\s*(?:%|ppm)\s*\))?\s*:?$|^(?:avg\.?|average|target)(?:\s+(?:of\s+)?" + Qualifiers + @"(?:%|percent|percentage|rate|ppm|per day|qty|quantity)?)?\s*:?$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    // B12 (Astra H5): the headings that name each counted column's own measure (the export's wording and its plain variants). A
    // counted column under any other heading is named, never read silently. Variants met at the first supervised reconciliation
    // are added here, one reviewed pattern per column.
    private const string QtySuffix = @"(?:\s*\(?\s*(?:qty|quantity|nos\.?|pcs\.?)\s*\)?)?\.?";
    private static System.Text.RegularExpressions.Regex Rx(string p) => new("^" + p + QtySuffix + "$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly Dictionary<int, System.Text.RegularExpressions.Regex> CountedHead = new()
    {
        [DprLayout.TGdc] = Rx(@"(?:gdc|casting)\s+(?:production|prod\.?)"),
        [DprLayout.TCr] = Rx(@"(?:cr|casting\s+rej(?:\.|ection|ections|ects)?)"),
        [DprLayout.TMc] = Rx(@"(?:m/?c|machining|machine\s+shop)\s+(?:production|prod\.?)(?:\s*\(\s*net\s+of\s+setting\s*\))?"),
        [DprLayout.TMr] = Rx(@"(?:mr|machining\s+rej(?:\.|ection|ections|ects)?)"),
        [DprLayout.TCram] = Rx(@"cram"),
        [DprLayout.TWarm] = Rx(@"warm[-\s]?up(?:\s+shots)?"),
        [DprLayout.TSetting] = Rx(@"(?:machine\s+)?setting"),
    };
    private static readonly Dictionary<int, string> CountedName = new()
    {
        [DprLayout.TGdc] = "GDC production", [DprLayout.TCr] = "CR", [DprLayout.TMc] = "machining production", [DprLayout.TMr] = "MR",
        [DprLayout.TCram] = "CRAM", [DprLayout.TWarm] = "warm-up", [DprLayout.TSetting] = "machine setting",
    };
    // B8 (Astra H4): the informational headings of Rej. Trends P (dispatch) and T (rejects left out of the rate, as the export writes it)
    private static readonly System.Text.RegularExpressions.Regex DispatchHead = new(@"^(?:total\s+)?(?:dispatch|despatch|desp\.?)(?:\s*(?:qty|quantity|nos\.?))?\.?$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    // B9 (Astra H5): the whole reviewed heading only (the export's exact wording, or without its bracket); any other text after it
    // ("… + additional casting rejects") is not this column's heading, and its figures are named
    private static readonly System.Text.RegularExpressions.Regex LeftOutHead = new(@"^rejects left out of the rate(?:\s*\(no production count\))?\.?$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    // B8 (Astra H4): scientific notation ("1e3", "2.5E+2") also reads as a number
    private static readonly System.Text.RegularExpressions.Regex NumericLike = new(@"^[+-]?(?:\d[\d\s\u00A0\u202F,'’]*(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?(?:\s*(?:nos?\.?|pcs\.?|pieces|wheels|qty))?$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    /// <summary>B7 (Astra H5): the number a text cell spells, allowing grouping by spaces, no-break spaces, commas or apostrophes and a
    /// trailing unit; null when the text is words.</summary>
    public static double? NumericText(string s)
    {
        var t = s.Trim();
        if (t.Length == 0 || !NumericLike.IsMatch(t)) return null;
        var digits = System.Text.RegularExpressions.Regex.Replace(t, @"(?i)\s*(nos?\.?|pcs\.?|pieces|wheels|qty)$", "");
        digits = new string(digits.Where(ch => !(char.IsWhiteSpace(ch) || ch is ',' or '\'' or '’' or '\u00A0' or '\u202F')).ToArray());
        return double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : null;
    }
    // a rework column heading that names a total ("Total", "Total RW Qty") is an overall total column
    private static bool IsTotalHeading(string t) => t.Contains("TOTAL", StringComparison.OrdinalIgnoreCase) && !t.Contains('%');
    private static long? TrendsValue(DprDay d, int c) => c switch
    {
        DprLayout.TGdc => d.GdcProduction, DprLayout.TCr => d.CrRecorded, DprLayout.TMc => d.MachiningProduction, DprLayout.TMr => d.Mr,
        DprLayout.TCram => d.CramRecorded, DprLayout.TWarm => d.WarmUp, DprLayout.TSetting => d.MachineSetting, _ => null,
    };
}
