using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R127: the plant's new "Rej. Trends" layout beside the earlier one. All figures are synthetic.</summary>
public class RegisterR127DprTests
{
    private static readonly DateOnly D1 = new(2031, 5, 1), D2 = new(2031, 5, 2), D3 = new(2031, 5, 3);
    private const int Gdc = 1, Cnc = 2;
    private static readonly DefectOption[] Options =
    [
        new(1, "GDC", "Casting", null, "SYN-CAST-A", 1, "GDC Stage", "F", false, null), new(2, "GDC", "Casting", null, "SYN-CAST-B", 2, "GDC Stage", "G", false, null),
        new(3, "MC", "Setting", null, "SETTING", 1, "Machine shop MR", "E", false, null), new(4, "MC", "MR", null, "SYN-MR-A", 2, "Machine shop MR", "F", false, null),
        new(5, "MC", "CRAM", null, "SYN-CRAM-A", 1, "Machine shop CRAM", "E", false, null), new(6, "PT", "CRAM", null, "SYN-CRAM-A", 1, "PT", "E", false, null), new(7, "FI", "CRAM", null, "SYN-CRAM-A", 1, "FI", "E", false, null),
    ];
    private static readonly DprLayout Layout = DprLayout.FromOptions(Options);

    private static DprMonth Month()
    {
        DprStageRow Row(DateOnly d, string sheet, long? made, int warm, params (string, int)[] x) => new(d, sheet, "SYN-M1", made, warm, x.ToDictionary(y => y.Item1, y => y.Item2), 0);
        return new DprMonth("2031-05",
            // day 1: 1,000 cast, CR 60 (warm-up 10, casting 30, Post Operations 20), 900 machined, MR 18, CRAM 9 + 6 + 3, 25 setting wheels
            [new DprDay(D1, 1000, 10, 50, 0, 900, 18, 9, 6, 3, SettingUsage: 25),
             new DprDay(D2, null, 4, 3, 0, null, 2, 1, 0, 0, SettingUsage: 0),
             new DprDay(D3, 500, 0, 0, 0, 400, 0, 0, 0, 0, SettingUsage: 0)],
            [Row(D1, DprSheets.Gdc, 1000, 10, ("SYN-CAST-A", 35), ("SYN-CAST-B", 15)) with { PostOps = new Dictionary<string, int> { ["SYN-CAST-A"] = 20 } },
             Row(D1, DprSheets.Mr, 900, 0, ("SYN-MR-A", 18)) with { SettingUsage = 25 }, Row(D1, DprSheets.CramMc, 900, 0, ("SYN-CRAM-A", 9)),
             Row(D1, DprSheets.Pt, null, 0, ("SYN-CRAM-A", 6)), Row(D1, DprSheets.Fi, null, 0, ("SYN-CRAM-A", 3)),
             Row(D2, DprSheets.Gdc, null, 4, ("SYN-CAST-B", 3)), Row(D2, DprSheets.Mr, null, 0, ("SYN-MR-A", 2)), Row(D2, DprSheets.CramMc, null, 0, ("SYN-CRAM-A", 1)),
             Row(D3, DprSheets.Gdc, 500, 0), Row(D3, DprSheets.Mr, 400, 0), Row(D3, DprSheets.CramMc, 400, 0)], [], []);
    }
    private static byte[] New(DprMonth? m = null)
    {
        var (file, _, problems) = DprWorkbook.Write(m ?? Month(), Layout, "Synthetic test", profile: DprProfile.StageWise);
        Assert.Empty(problems); return file;
    }
    private static byte[] Old() => DprWorkbook.Write(Month(), Layout, "Synthetic test").File;
    private static Xlsx.Book Open(byte[] f) => Xlsx.Read(new MemoryStream(f));
    private static DprMonth Read(byte[] f) => DprWorkbook.Read(Open(f), Layout);
    private static string Refused(Xlsx.SheetBuilder trends) =>
        Assert.Throws<InvalidDataException>(() => DprWorkbook.Read(Open(Xlsx.Write([trends])), Layout)).Message;
    private static readonly string[] Heads = ["Date", "Casting Production", "Consolidated CR", "CR %", "Target", "Heat Treatment Qty", "Machining Production (Excluding Setting)", "Actual MR", "MR%", "Target",
        "Consolidated CRAM", "CRAM %", "Target", "Overall Rejection %", "Target", "Dispatch", "", "Warm-up", "Setting Wheels", "Total Rejection Qty"];
    private static Xlsx.SheetBuilder Trends(Action<Xlsx.SheetBuilder>? change = null, string[]? heads = null, int first = 45)
    {
        var s = new Xlsx.SheetBuilder(DprSheets.Trends); heads ??= Heads;
        for (var c = 0; c < heads.Length; c++) if (heads[c] != "") s.Set(first - 1, c, heads[c]);
        s.Set(first, 0, D1).Set(first, 1, 1000).Set(first, 2, 60).Set(first, 3, 0.06).Set(first, 6, 900).Set(first, 7, 18).Set(first, 8, 0.02).Set(first, 10, 18).Set(first, 11, 0.02)
            .Set(first, 13, 0.096).Set(first, 17, 10).Set(first, 18, 25).Set(first, 19, 96);
        change?.Invoke(s); return s;
    }

    [Fact]
    public void New_layout_puts_each_figure_in_its_column()
    {
        var g = Open(New()).Sheet(DprSheets.Trends);
        Assert.Equal((1000d, 60d, 900d, 18d, 18d), ((double)g[45, 1]!, (double)g[45, 2]!, (double)g[45, 6]!, (double)g[45, 7]!, (double)g[45, 10]!));
        Assert.Equal((10d, 25d, 96d), ((double)g[45, 17]!, (double)g[45, 18]!, (double)g[45, 19]!));
        Assert.Equal(new[] { 0.06, 0.02, 0.02, 0.096 }, new[] { 3, 8, 11, 13 }.Select(c => Math.Round(Convert.ToDouble(g[45, c]), 9)));
        // a day without a count: the rejects stay, no rate is made up; a day with a count and no rejects is a true zero
        Assert.Equal((7d, null, ""), (g[46, 2], g[46, 1], g[46, 3] as string ?? ""));
        Assert.Equal(0d, Convert.ToDouble(g[47, 3]));
        // the month: added quantities, not an average of daily rates; 60 + 7 over 1,500
        Assert.Equal(67d, Convert.ToDouble(g[76, 2])); Assert.Equal(67d / 1500, Convert.ToDouble(g[76, 3]), 9);
        Assert.Equal(106d, Convert.ToDouble(g[76, 19])); Assert.Equal(106d / 1500, Convert.ToDouble(g[76, 13]), 9);
        // what the register does not hold stays blank
        foreach (var c in new[] { 4, 5, 9, 12, 14, 15 }) Assert.Null(g[45, c]);
    }

    [Fact]
    public void New_layout_reads_back_as_the_same_month()
    {
        var m = Month(); var back = Read(New());
        Assert.Equal(DprProfile.StageWise.Version, back.Layout);
        Assert.Empty(back.Controls);
        var day = back.Days.Single(d => d.Date == D1);
        Assert.Equal((60, 25, 0, 900L), (day.Cr, day.SettingUsage, day.MachineSetting, day.MachiningProduction));
        var gdc = back.Rows.Single(r => r.Date == D1 && r.Sheet == DprSheets.Gdc);
        Assert.Equal((35, 20, 1000L), (gdc.Defects["SYN-CAST-A"], gdc.PostOps["SYN-CAST-A"], gdc.Processed));
        Assert.Equal(25, back.Rows.Single(r => r.Date == D1 && r.Sheet == DprSheets.Mr).SettingUsage);
        var summary = DprReconcile.Compare(m, back);
        Assert.DoesNotContain(summary.Lines, l => l.Status == "Differs");
        Assert.Contains(summary.Lines, l => l is { Figure: "Setting wheels", Register: 25, Sheet: 25 });
        Assert.Contains(summary.Lines, l => l is { Figure: "Post Operations rejects", Register: 20, Sheet: 20 });
    }

    [Fact]
    public void New_layout_shows_each_later_stage_and_Post_Operations_apart()
    {
        var book = Open(New());
        var all = book.Sheet(DprProfile.CramDays);
        Assert.Equal(new[] { 900d, 9, 6, 3, 18 }, Enumerable.Range(1, 5).Select(c => Convert.ToDouble(all[3, c])));
        Assert.Equal(new[] { .01, 6d / 900, 3d / 900, .02 }, Enumerable.Range(6, 4).Select(c => Convert.ToDouble(all[3, c])));
        // warm-up by model and day: 10 on day 1, 4 on day 2, 14 in the month
        var warm = book.Sheet(DprProfile.WarmUps); Assert.Equal(new[] { 10d, 4, 14 }, new[] { 2, 3, 33 }.Select(c => Convert.ToDouble(warm[2, c])));
        Assert.True(book.HasSheet(DprProfile.PostOps));
        Assert.False(book.HasSheet("Transfer & Return"));
    }

    [Fact]
    public void Earlier_layout_is_unchanged_and_still_the_default()
    {
        Assert.Equal(Old(), DprWorkbook.Write(Month(), Layout, "Synthetic test", profile: DprProfile.Earlier).File);
        var back = Read(Old());
        Assert.Equal(DprProfile.Earlier.Version, back.Layout);
        // column S keeps its earlier meaning there: a part of CR, not setting wheels
        Assert.Null(back.Days[0].SettingUsage); Assert.Equal(0, back.Days[0].MachineSetting);
    }

    [Fact]
    public void Plant_headings_are_recognised_without_the_registers_marker()
    {
        var back = DprWorkbook.Read(Open(Xlsx.Write([Trends()])), Layout);
        Assert.Equal(DprProfile.StageWise.Version, back.Layout);
        Assert.DoesNotContain(back.Controls, c => c.Where.StartsWith(DprSheets.Trends));
        Assert.Equal((60, 18, 18, 25), (back.Days[0].Cr, back.Days[0].Mr, back.Days[0].Cram, back.Days[0].SettingUsage));
    }

    [Fact]
    public void Uncertain_layouts_are_refused_with_sheet_and_cell()
    {
        string[] With(int c, string h) { var x = (string[])Heads.Clone(); x[c] = h; return x; }
        Assert.StartsWith("Rej. Trends!A46:", Refused(Trends(s => s.Set(40, 0, D1))));
        Assert.StartsWith("Rej. Trends!S45:", Refused(Trends(heads: With(18, "Machine downtime"))));
        Assert.StartsWith("Rej. Trends!T45:", Refused(Trends(heads: With(19, "Rejects left out of the rate (no production count)"))));
        Assert.StartsWith("Rej. Trends!G45:", Refused(Trends(heads: With(6, "Machining production including setting"))));
        Assert.StartsWith("Rej. Trends!H45:", Refused(Trends(heads: With(7, ""))));
        // new headings on the earlier rows: column T would otherwise be read as rejects left out
        Assert.StartsWith("Rej. Trends!T40:", Refused(Trends(first: 40)));
        Assert.StartsWith("Rej. Trends!A3:", Refused(Trends(s => s.Set(2, 0, DprProfile.Marker + "stage-wise-9"))));
        Assert.StartsWith("Rej. Trends!A3:", Refused(Trends(s => s.Set(2, 0, DprProfile.Marker + DprProfile.Earlier.Version))));
    }

    [Fact]
    public void Faults_in_the_plant_sheet_are_named_and_not_copied()
    {
        DprMonth M(Action<Xlsx.SheetBuilder> change) => DprWorkbook.Read(Open(Xlsx.Write([Trends(change)])), Layout);
        DprControl One(DprMonth m, string cell) => Assert.Single(m.Controls, c => c.Where == "Rej. Trends!" + cell);
        Assert.Contains("including setting", One(M(s => s.Set(45, 8, 18d / 925)), "I46").What);           // MR over gross production
        Assert.Contains("including setting", One(M(s => s.Set(45, 11, 18d / 925)), "L46").What);
        Assert.Equal(("114", "96"), (One(M(s => s.Set(45, 19, 114)), "T46").Recorded, One(M(s => s.Set(45, 19, 114)), "T46").Expected));   // a subtotal added twice
        Assert.Contains("counts of the day", One(M(s => s.Set(45, 13, 0.10)), "N46").What);               // percentages added together: 6 + 2 + 2
        // a zero where there is no production is reported, and production stays missing
        var none = M(s => { s.Set(46, 0, D2).Set(46, 2, 7).Set(46, 3, 0).Set(46, 19, 7); });
        Assert.Null(none.Days.Single(d => d.Date == D2).GdcProduction);
        Assert.Contains(none.Notes, n => n.StartsWith("Rej. Trends!D47:") && n.Contains("no production"));
        // a month total that misses a day
        Assert.Contains(M(s => { s.Set(46, 0, D2).Set(46, 1, 500).Set(46, 18, 5).Set(47, 0, "Total").Set(47, 18, 25); }).Controls, c => c.Where == "Rej. Trends!S48" && c.Expected == "30");
    }

    [Fact]
    public void Post_Operations_rejects_without_a_casting_row_are_kept()
    {
        var m = Month(); var only = m with { Rows = [.. m.Rows.Where(r => !(r.Date == D2 && r.Sheet == DprSheets.Gdc)),
            new DprStageRow(D2, DprSheets.Gdc, "SYN-M2", null, 0, new Dictionary<string, int> { ["SYN-CAST-B"] = 7 }, 0) { PostOps = new Dictionary<string, int> { ["SYN-CAST-B"] = 7 } }] };
        var back = Read(New(only)).Rows.Single(r => r.Model == "SYN-M2" && r.Sheet == DprSheets.Gdc);
        Assert.Equal((7, 7), (back.Defects["SYN-CAST-B"], back.PostOps["SYN-CAST-B"]));
    }

    [Fact]
    public void New_layout_has_the_plants_casting_columns_and_binds_each_defect_by_its_name()
    {
        // a catalogue with the earlier sheet's columns: "Spk Non-Filling" stood in L there and stands in N now, behind the two crack columns
        DefectOption[] options = [new(1, "GDC", "Casting", null, "Bore B/H", 1, "GDC Stage", "F", false, null), new(2, "GDC", "Casting", null, "CI Ring Crack", 6, "GDC Stage", "K", false, null), new(3, "GDC", "Casting", null, "Spk Non-Filling", 7, "GDC Stage", "L", false, null),
            new(4, "GDC", "Casting", null, "Others", 25, "GDC Stage", "AD", true, null), new(5, "GDC", "Casting", null, "SYN-EXTRA", 26, "GDC Stage", "", false, null)];
        var layout = DprLayout.FromOptions(options); var found = new Dictionary<string, int> { ["CI Ring Crack"] = 5, ["Spk Non-Filling"] = 7, ["Others"] = 2, ["SYN-EXTRA"] = 1 };
        var m = new DprMonth("2031-05", [new DprDay(D1, 100, 3, 15, 0, null, null, null, null, null)], [new DprStageRow(D1, DprSheets.Gdc, "SYN-M1", 100, 3, found, 0) { PostOps = new Dictionary<string, int> { ["Spk Non-Filling"] = 4 } }], [], []);
        var (file, _, problems) = DprWorkbook.Write(m, layout, "Synthetic test", profile: DprProfile.StageWise); Assert.Empty(problems);
        var book = Open(file); var g = book.Sheet(DprSheets.Gdc); var po = book.Sheet(DprProfile.PostOps);
        Assert.Equal(DprProfile.CastingHeads, Enumerable.Range(5, 27).Select(c => g.Text(2, c)));
        Assert.Equal(("Hub Crack", "Spoke Crack", "Spk Non-Filling", "Others", "SYN-EXTRA", "Rej. Qty"), (g.Text(2, 11), g.Text(2, 12), g.Text(2, 13), g.Text(2, 31), g.Text(2, 32), g.Text(2, 33)));
        Assert.Equal((5d, null, null, 3d, 2d, 1d, 14d), (g[4, 10], g[4, 11], g[4, 12], g[4, 13], g[4, 31], g[4, 32], g[4, 33]));
        Assert.Equal((100d, 4d, 4d), (po[4, 3], po[4, 13], po[4, 32]));
        // the earlier layout of the same month keeps the earlier columns
        var old = Open(DprWorkbook.Write(m, layout, "Synthetic test").File).Sheet(DprSheets.Gdc);
        Assert.Equal(("Spk Non-Filling", 7d), (old.Text(2, 11), old[4, 11]));
        // both are read back to the same defects
        foreach (var f in new[] { file, DprWorkbook.Write(m, layout, "Synthetic test").File })
        {
            var row = Assert.Single(DprWorkbook.Read(Open(f), layout).Rows, r => r.Sheet == DprSheets.Gdc);
            Assert.Equal(found.OrderBy(x => x.Key), row.Defects.OrderBy(x => x.Key));
        }
    }

    [Fact]
    public void New_stage_sheets_show_gross_machining_setting_and_the_rate_without_setting()
    {
        var book = Open(New()); var mr = book.Sheet(DprSheets.Mr); var cram = book.Sheet(DprSheets.CramMc); var pt = book.Sheet(DprSheets.Pt); var all = book.Sheet(DprProfile.CramAll);
        Assert.Equal((925d, 25d, 18d, 18d), (mr[4, 3], mr[4, 4], mr[4, 5], mr[4, 6])); Assert.Equal(18d / 900, Convert.ToDouble(mr[4, 7]), 12);
        Assert.Equal((900d, 9d, 9d), (cram[4, 3], cram[4, 4], cram[4, 5])); Assert.Equal(9d / 900, Convert.ToDouble(cram[4, 6]), 12);
        Assert.Equal((900d, 6d), (pt[4, 3], pt[4, 5])); Assert.Equal((900d, 18d, 18d), (all[4, 3], all[4, 4], all[4, 5]));
        Assert.Equal((1325d, 25d, 20d), (Convert.ToDouble(mr[3, 3]), Convert.ToDouble(mr[3, 4]), Convert.ToDouble(mr[3, 6])));
    }

    [Fact]
    public void A_count_of_zero_with_setting_wheels_stays_zero_on_the_new_machining_sheet()
    {
        var m = new DprMonth("2031-05", [new DprDay(D1, null, null, null, 0, 0, 1, 0, null, null, SettingUsage: 2)],
            [new DprStageRow(D1, DprSheets.Mr, "SYN-M1", 0, 0, new Dictionary<string, int> { ["SYN-MR-A"] = 1 }, 0) { SettingUsage = 2, Gross = 0 }], [], []);
        var mr = Open(New(m)).Sheet(DprSheets.Mr); Assert.Equal((0d, 2d, 1d, ""), (mr[4, 3], mr[4, 4], mr[4, 6], mr.Text(4, 7)));
        var back = Read(New(m)); Assert.Empty(back.Controls); Assert.Equal(0, Assert.Single(back.Rows).Processed);
    }

    /// <summary>A workbook made like the plant's own: titles over the groups, short headings, day rows, a row of month sums, the months before, a month
    /// summary and rankings below the day blocks. Figures are synthetic.</summary>
    private static List<Xlsx.SheetBuilder> Plant(Action<Dictionary<string, Xlsx.SheetBuilder>>? change = null)
    {
        var all = new Dictionary<string, Xlsx.SheetBuilder>(); Xlsx.SheetBuilder New(string n) => all[n] = new Xlsx.SheetBuilder(n);
        var t = New(DprSheets.Trends); t.Set(43, 1, "GDC").Set(43, 6, "MC SHOP& PT & FINAL"); t.Merges.AddRange(["B44:F44", "G44:W44", "A61:U61", "B62:F62", "G62:U62"]);
        string[] heads = ["Date", "Prod.", "CR", "CR Rej. %", "Target %", "H.T. Qty.", "Prod.", "MR", "  MR Rej. %", "Target %", "CRAM", "CRAM Rej %", "Target %", "Total Plant Rej.", "Target %", "Dispatch Qty.", "", "Warm Up", "Machine setting", "CR+MR+CRAM"];
        for (var c = 0; c < heads.Length; c++) if (heads[c] != "") { t.Set(44, c, heads[c]); t.Set(62, c, heads[c]); }
        void Day(int r, DateOnly d, int cast, int cr, int made, int mr, int cram, int warm, int setting)
        {
            t.Set(r, 0, d).Set(r, 1, cast).Set(r, 2, cr).Set(r, 3, cast > 0 ? (double)cr / cast : 0).Set(r, 4, .02).Set(r, 5, 40).Set(r, 6, made).Set(r, 7, mr).Set(r, 8, made > 0 ? (double)mr / made : 0).Set(r, 9, .003).Set(r, 10, cram).Set(r, 11, made > 0 ? (double)cram / made : 0)
                .Set(r, 12, .027).Set(r, 13, cast > 0 ? (double)(cr + mr + cram) / cast : 0).Set(r, 14, .05).Set(r, 17, warm).Set(r, 18, setting).Set(r, 19, cr + mr + cram);
        }
        Day(45, D1, 1000, 60, 900, 18, 18, 10, 25); Day(46, D2, 0, 0, 0, 0, 0, 0, 0);
        t.Set(47, 0, "Description").Set(47, 3, "Rej% = CR/Casting prod.");
        t.Set(58, 0, "Average till date").Set(58, 1, 1000).Set(58, 2, 60).Set(58, 6, 900).Set(58, 7, 18).Set(58, 10, 18).Set(58, 17, 10).Set(58, 18, 25).Set(58, 19, 96).Set(58, 4, .02);
        // the months before: column N is a customer return there, column S a rate
        t.Set(60, 0, "HISTORICAL DATA").Set(61, 1, "GDC").Set(61, 6, "MC SHOP& PT & FINAL").Set(63, 0, "Apr'31").Set(63, 1, 20000).Set(63, 2, 800).Set(63, 13, 33).Set(63, 18, 286);
        string[] casting = [.. DprProfile.CastingHeads], cram = ["SYN-CRAM-A"];
        void Stage(string name, string? d, string? warm, string[] defects, int from, int[] row, int qtyCol)
        {
            var s = New(name); if (d is not null) s.Set(2, 3, d); else s.Set(1, 3, "Machining prod."); if (warm is not null) s.Set(2, 4, warm); s.Set(2, 2, "Model /\nPart Name");
            for (var i = 0; i < defects.Length; i++) s.Set(2, from + i, defects[i]);
            s.Set(2, qtyCol, "Rej. Qty.").Set(2, qtyCol + 1, " Rej. %"); s.Merges.Add("A5:A43"); s.Set(4, 0, D1);
            foreach (var r in new[] { 3, 4, DprProfile.SummaryFirst, DprProfile.SummaryFirst + 39 }) for (var i = 0; i < row.Length; i++) s.Set(r, 3 + i, row[i]);
            for (var b = 0; b < 31; b++) for (var i = 0; i < 39; i++) s.Set(4 + 39 * b + i, 2, i == 0 ? "SYN-M1" : i == 1 ? "SYN-M2" : "---");
            s.Set(DprProfile.SummaryFirst, 2, "SYN-M1").Set(DprProfile.SummaryFirst + 39, 2, "Total").Set(DprProfile.SummaryFirst + 40, 2, "Rej%").Set(DprProfile.SummaryFirst + 40, 4, .01);
            s.Set(6, qtyCol + 4, 1).Set(7, qtyCol + 4, 2).Set(1270, 4, "SYN-M1").Set(1270, 5, 1000);   // rankings: numbers without a heading of the table
        }
        int[] Cast(int made, int warm, int a, int b, int hub) { var x = new int[30]; x[0] = made; x[1] = warm; x[2] = a; x[8] = hub; x[10] = b; x[29] = warm + a + b + hub; return x; }
        Stage(DprSheets.Gdc, "PRODUCTION QTY.", "Warm-Up", casting, 5, Cast(1000, 10, 15, 12, 3), 32);
        Stage(DprProfile.PostOps, "PRODUCTION QTY.", null, casting, 5, Cast(1000, 0, 20, 0, 0), 32);
        Stage(DprSheets.Mr, "Machining prod.", null, ["SETTING", "SYN-MR-A"], 4, [925, 25, 18, 18], 6);
        Stage(DprSheets.CramMc, null, null, cram, 4, [925, 9, 9], 5); Stage(DprSheets.Pt, null, null, cram, 4, [925, 6, 6], 5); Stage(DprSheets.Fi, null, null, cram, 4, [925, 3, 3], 5); Stage(DprProfile.CramAll, null, null, cram, 4, [925, 18, 18], 5);
        change?.Invoke(all); return [.. all.Values];
    }
    private static DprMonth ReadPlant(Action<Dictionary<string, Xlsx.SheetBuilder>>? change = null) => DprWorkbook.Read(Open(Xlsx.Write(Plant(change))), Layout);
    private static List<DprControl> Faults(DprMonth m) => [.. m.Controls.Where(c => c.Where != DprSheets.Rework)];

    [Fact]
    public void Plants_own_sheet_is_read_with_its_titles_short_headings_history_and_rankings()
    {
        var m = ReadPlant(); Assert.Equal(DprProfile.StageWise.Version, m.Layout); Assert.Empty(Faults(m));
        Assert.Equal((1000L, 60, 900L, 18, 18, 10, 25), (m.Days[0].GdcProduction, m.Days[0].Cr, m.Days[0].MachiningProduction, m.Days[0].Mr, m.Days[0].Cram, m.Days[0].WarmUp, m.Days[0].SettingUsage));
        var gdc = Assert.Single(m.Rows, r => r.Sheet == DprSheets.Gdc);
        Assert.Equal((1000L, 10, 35, 20, 12, 3), (gdc.Processed, gdc.WarmUp, gdc.Defects["Bore B/H"], gdc.PostOps["Bore B/H"], gdc.Defects["Spk Non-Filling"], gdc.Defects["Hub Crack"]));
        // machining is without the setting wheels, also where the later sheets repeat the count with them; PT and FI give no count of their own
        Assert.Equal(new long?[] { 900, 900, null, null }, new[] { DprSheets.Mr, DprSheets.CramMc, DprSheets.Pt, DprSheets.Fi }.Select(n => Assert.Single(m.Rows, r => r.Sheet == n).Processed));
        // the combined sheet is a check, not a second source
        Assert.Equal(18, m.Rows.Where(r => r.Sheet is DprSheets.CramMc or DprSheets.Pt or DprSheets.Fi).Sum(r => r.Rejected)); Assert.DoesNotContain(m.Rows, r => r.Sheet == DprProfile.CramAll);
        // a formula over empty cells shows 0 on the second day: that is a missing count
        Assert.Equal((null, null), (m.Days[1].GdcProduction, m.Days[1].MachiningProduction));
        Assert.Contains(m.Notes, n => n.StartsWith("Rej. Trends!A61:")); Assert.Contains(m.Notes, n => n.StartsWith("GDC Stage:") && n.Contains("rankings")); Assert.Contains(m.Notes, n => n.StartsWith("2 May") && n.Contains("missing"));
    }

    [Theory]
    [InlineData("GDC Stage", 3, 32, 37, "GDC Stage!AG4")]                       // a month total that leaves the two crack columns out
    [InlineData("GDC Stage", 1216, 5, 14, "GDC Stage!F1217")]                   // a month summary that is not its days
    [InlineData("GDC Stage", 1217, 2, "SYN-M9", "GDC Stage!D1218")]             // a model of the summary that is on no day
    [InlineData("Machine shop CRAM", 5, 3, 4, "Machine shop CRAM!D6")]          // a count typed over the copied one
    [InlineData("CRAM+PT+FI", 4, 5, 19, "CRAM+PT+FI!F5")]                          // the combined sheet does not agree with its three sheets
    [InlineData("Machine shop MR", 4, 3, 20, "Machine shop MR!D5")]             // more setting wheels than wheels
    [InlineData("Post Operation", 4, 3, 900, "Post Operation!D5")]              // another casting production
    [InlineData("Rej. Trends", 58, 18, 20, "Rej. Trends!S59")]                  // a sum that misses days
    public void Faults_in_the_plants_own_sheet_are_named(string sheet, int row, int col, object value, string cell)
    {
        var m = ReadPlant(x => { x[sheet].Set(row, col, value); if (value is "SYN-M9") x[sheet].Set(row, 3, 7); });
        Assert.Contains(Faults(m), c => c.Where == cell);
    }

    [Fact]
    public void Mixed_moved_and_repeated_headings_of_the_plants_sheet_are_refused()
    {
        string Why(Action<Dictionary<string, Xlsx.SheetBuilder>> change) => Assert.Throws<InvalidDataException>(() => ReadPlant(change)).Message;
        // the earlier casting columns under the new Rej. Trends: every defect after CI Ring Crack would be read two columns off
        Assert.StartsWith("GDC Stage!AG3:", Why(x => x[DprSheets.Gdc].Set(2, 11, "Spk Non-Filling").Set(2, 12, "Spoke Bend").Set(2, 13, "Cold Shot").Set(2, 14, "Gate Broken")));
        Assert.StartsWith("GDC Stage!N3:", Why(x => x[DprSheets.Gdc].Set(2, 13, "bore  b/h")));
        // "Prod." without the title over it could be either production; a title over the wrong columns decides nothing
        Assert.StartsWith("Rej. Trends!B45:", Why(x => x[DprSheets.Trends].Set(43, 1, "")));
        Assert.StartsWith("Rej. Trends!G45:", Why(x => x[DprSheets.Trends].Set(43, 6, "GDC")));
        Assert.StartsWith("Rej. Trends!H45:I45:", Why(x => x[DprSheets.Trends].Merges.Add("H45:I45")));
        // the new casting columns under the earlier Rej. Trends
        var mixed = Assert.Throws<InvalidDataException>(() => DprWorkbook.Read(Open(Xlsx.Write([new Xlsx.SheetBuilder(DprSheets.Trends).Set(39, 0, "Date").Set(39, 1, "GDC Production").Set(40, 0, D1).Set(40, 1, 5), Plant().Single(x => x.Name == DprSheets.Gdc)])), Layout)).Message;
        Assert.StartsWith("GDC Stage!L3:", mixed);
    }

    /// <summary>Third review, 1: a model on two rows of one day. Its rows are added; the second one does not replace the first.</summary>
    [Fact]
    public void A_model_on_two_rows_of_a_day_is_added()
    {
        void Twice(Dictionary<string, Xlsx.SheetBuilder> x)
        {
            void Put(string n, params int[] v) { foreach (var i in new[] { 4, 5 }) { x[n].Set(i, 2, "SYN-M1"); for (var c = 0; c < v.Length / 2; c++) x[n].Set(i, 3 + c, v[(i - 4) * (v.Length / 2) + c]); } }
            Put(DprSheets.Mr, 625, 20, 10, 10, 300, 5, 8, 8); foreach (var n in new[] { DprSheets.CramMc, DprSheets.Pt, DprSheets.Fi, DprProfile.CramAll }) x[n].Set(4, 3, 625).Set(5, 2, "SYN-M1").Set(5, 3, 300);
        }
        var m = ReadPlant(Twice); Assert.Empty(Faults(m));
        Assert.Equal([605L, 295L], m.Rows.Where(r => r.Sheet == DprSheets.Mr).Select(r => r.Processed!.Value)); Assert.Equal(900, m.Rows.Where(r => r.Sheet == DprSheets.CramMc).Sum(r => r.Processed ?? 0));
        Assert.Contains(Faults(ReadPlant(x => { Twice(x); x[DprSheets.CramMc].Set(5, 3, 301); })), c => c.Where == "Machine shop CRAM!D5");
    }

    /// <summary>Third review, 2, 3 and 5: what a column stands for is decided by its heading.</summary>
    [Fact]
    public void Production_and_warm_up_headings_of_the_stage_sheets_are_checked()
    {
        string Why(Action<Dictionary<string, Xlsx.SheetBuilder>> change) => Assert.Throws<InvalidDataException>(() => ReadPlant(change)).Message;
        foreach (var net in new[] { "Machining production (excluding setting)", "Actual machining prod.", "Machining prod. net of setting", "Machining prod. without setting" }) Assert.StartsWith("Machine shop MR!D3:", Why(x => x[DprSheets.Mr].Set(2, 3, net)));
        Assert.StartsWith("Machine shop MR!D3:", Why(x => x[DprSheets.Mr].Set(2, 3, "Casting production"))); Assert.StartsWith("GDC Stage!D3:", Why(x => x[DprSheets.Gdc].Set(2, 3, "Machining prod.")));
        Assert.StartsWith("Post Operation!D3:", Why(x => x[DprProfile.PostOps].Set(2, 3, "Target"))); Assert.StartsWith("PT!D3:", Why(x => x[DprSheets.Pt].Set(1, 3, "")));
        Assert.StartsWith("GDC Stage!E3:", Why(x => x[DprSheets.Gdc].Set(2, 4, ""))); Assert.Contains("warm-up", Why(x => x[DprSheets.Gdc].Set(2, 4, "Others 2")), StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("GDC Stage!F3:", Why(x => x[DprSheets.Gdc].Set(2, 4, "Bore B/H").Set(2, 5, "Warm-Up"))); Assert.StartsWith("CRAM+PT+FI!G3:", Why(x => x[DprProfile.CramAll].Set(2, 5, "SYN-X").Set(2, 6, "syn-cram-a").Set(2, 7, "Rej. Qty.")));
        // the earlier Rej. Trends counts Post Operations on GDC Stage: a sheet of its own would never be read
        var earlier = new Xlsx.SheetBuilder(DprSheets.Trends).Set(39, 0, "Date").Set(39, 1, "GDC Production").Set(40, 0, D1).Set(40, 1, 5); var post = Plant().Single(x => x.Name == DprProfile.PostOps);
        Assert.StartsWith("Post Operation!D5:", Assert.Throws<InvalidDataException>(() => DprWorkbook.Read(Open(Xlsx.Write([earlier, post])), Layout)).Message);
        Assert.Equal(DprProfile.Earlier.Version, DprWorkbook.Read(Open(Xlsx.Write([earlier, new Xlsx.SheetBuilder(DprProfile.PostOps).Set(0, 0, "note")])), Layout).Layout);
    }

    /// <summary>Third review, 4: a count that gives no production without setting is shown as counted, without a rate, and named.</summary>
    [Fact]
    public void An_unusable_machining_count_is_shown_and_named()
    {
        DprStageRow Row(string model, long? made, long? gross, int setting, string? why) => new(D1, DprSheets.Mr, model, made, 0, new Dictionary<string, int> { ["SYN-MR-A"] = 1 }, 0) { SettingUsage = setting, Gross = gross, Unusable = why };
        var m = new DprMonth("2031-05", [new DprDay(D1, null, null, null, 0, null, 2, 0, 0, 0, SettingUsage: 15)], [Row("SYN-M1", null, 10, 15, "more setting wheels (15) than wheels counted (10)"), Row("SYN-M2", null, null, 0, "counts with and without setting wheels on one day (30 together)")], [], []);
        var (file, notes, _) = DprWorkbook.Write(m, Layout, "x", profile: DprProfile.StageWise); var mr = Open(file).Sheet(DprSheets.Mr);
        Assert.Equal((10d, 15d, "", null, ""), (mr[4, 3], mr[4, 4], mr.Text(4, 7), mr[5, 3], mr.Text(5, 7)));
        Assert.Contains(notes, n => n.Contains("SYN-M1") && n.Contains("15") && n.Contains("10")); Assert.Contains(notes, n => n.Contains("SYN-M2") && n.Contains("30"));
        var back = Read(file); Assert.Empty(back.Controls); Assert.Null(back.Rows.First(r => r.Model == "SYN-M1").Processed);
    }

    /// <summary>Third review, 6: a total or a month summary that cannot be read, or leaves a model out, is never passed over.</summary>
    [Theory]
    [InlineData("GDC Stage", 3, 5, "35 pcs", "GDC Stage!F4")]
    [InlineData("GDC Stage", 3, 5, 15.4, "GDC Stage!F4")]
    [InlineData("GDC Stage", 1216, 5, "n/a", "GDC Stage!F1217")]
    [InlineData("GDC Stage", 1216, 5, 15.4, "GDC Stage!F1217")]
    [InlineData("GDC Stage", 1217, 2, "SYN-M2", "GDC Stage!C1217")]
    [InlineData("Rej. Trends", 58, 3, 0.061, "Rej. Trends!D59")]
    [InlineData("Rej. Trends", 45, 2, 61, "Rej. Trends!C46")]
    [InlineData("Rej. Trends", 45, 17, 9, "Rej. Trends!R46")]
    [InlineData("Rej. Trends", 45, 1, 1001, "Rej. Trends!B46")]
    [InlineData("Rej. Trends", 45, 6, 901, "Rej. Trends!G46")]
    [InlineData("Rej. Trends", 45, 10, 17, "Rej. Trends!K46")]
    public void Unreadable_totals_and_days_that_are_not_their_stage_sheets_are_named(string sheet, int row, int col, object value, string cell) =>
        Assert.Contains(Faults(ReadPlant(x => { x[sheet].Set(row, col, value); if (value is "SYN-M2") x[sheet].Set(DprProfile.SummaryFirst, 2, "SYN-M2"); })), c => c.Where == cell);

    /// <summary>Third review: a reject under another heading of the combined sheet, and a combined sheet that is missing.</summary>
    [Fact]
    public void The_combined_sheet_is_checked_by_defect()
    {
        var moved = Faults(ReadPlant(x => { var s = x[DprProfile.CramAll]; s.Set(2, 5, "SYN-CRAM-B").Set(2, 6, "Rej. Qty.").Set(2, 7, " Rej. %"); foreach (var r in new[] { 3, 4, DprProfile.SummaryFirst, DprProfile.SummaryFirst + 39 }) s.Set(r, 4, 10).Set(r, 5, 8).Set(r, 6, 18); }));
        Assert.Equal(["CRAM+PT+FI!E5", "CRAM+PT+FI!F5"], moved.Select(c => c.Where).Order(StringComparer.Ordinal));
        var none = DprWorkbook.Read(Open(Xlsx.Write([.. Plant().Where(x => x.Name != DprProfile.CramAll)])), Layout); Assert.Contains(none.Notes, n => n.StartsWith("CRAM+PT+FI:") && n.Contains("missing"));
    }

    /// <summary>Third review, 7, 8 and 10: a Post Operations name the plant's sheet does not have never takes the empty warm-up column; two names that differ in
    /// case only are added; a day without any casting entry has no CR.</summary>
    [Fact]
    public void Other_names_equal_names_and_days_without_casting_are_written_as_they_are()
    {
        Dictionary<string, int> post = new() { ["SYN-LATER"] = 4 };
        var m = new DprMonth("2031-05", [new DprDay(D1, 100, 0, 9, 0, null, null, null, null, null), new DprDay(D2, null, null, null, 0, 50, 1, 0, 0, 0, SettingUsage: 0)],
            [new DprStageRow(D1, DprSheets.Gdc, "SYN-M1", 100, 0, new Dictionary<string, int> { ["Dent"] = 2, ["DENT"] = 3, ["SYN-LATER"] = 4 }, 0) { PostOps = post },
             new DprStageRow(D2, DprSheets.Mr, "SYN-M1", 50, 0, new Dictionary<string, int> { ["SYN-MR-A"] = 1 }, 0) { Gross = 50 }], [], []);
        var file = New(m); var wb = Open(file); var po = wb.Sheet(DprProfile.PostOps); var gdc = wb.Sheet(DprSheets.Gdc);
        Assert.Equal(("", null, 4d), (po.Text(2, 4), po[4, 4], po[4, Enumerable.Range(32, 20).Single(c => po.Text(2, c) == "SYN-LATER")]));
        var dent = Enumerable.Range(5, 27).Single(c => gdc.Text(2, c) == "Dent"); Assert.Equal((5d, 5d), (gdc[4, dent], gdc[4, Enumerable.Range(5, 40).Single(c => gdc.Text(2, c) == "Rej. Qty")]));
        Assert.Null(wb.Sheet(DprSheets.Trends)[46, DprLayout.TCr]); Assert.Empty(Read(file).Controls);
    }

    // ---------------------------------------------------------------------------------------------- recheck of the third review
    private static PostedFact Fact(string kind, string stage, DateOnly d, RegisterPayload p) => new(Guid.NewGuid(), kind, stage is Stages.Gdc or Stages.PostOps ? Gdc : Cnc, d, "S1", p, new DateTime(2031, 6, 1, 0, 0, 0, DateTimeKind.Utc));
    private static PostedFact Made(string stage, int model, int? n, DateOnly d, bool? gross = null) => Fact(RegisterKinds.Production, stage, d, new() { MachineId = stage == Stages.Gdc ? 1 : 2, ModelId = model, Produced = n, GrossMachining = gross });
    private static PostedFact Lost(string stage, string category, int model, int n, DateOnly d, string? defect = null) => Fact(RegisterKinds.Rejection, stage, d, new() { MachineId = 1, ModelId = model, Quantity = n, Category = category, DetectionStage = stage, Defect = defect });
    private static DprMonth Built(params PostedFact[] f) => RegisterDpr.Build("2031-05", f, f.Select(x => x.ProductionDate).ToHashSet(), new HashSet<int> { Gdc }, new HashSet<int> { Cnc }, id => $"SYN-M{id}");

    /// <summary>Recheck, A: older counts are without setting. Setting wheels of a model without a count are not taken off them, and the correct workbook gives no alarm.</summary>
    [Theory]
    [InlineData(null, 100)]
    [InlineData(true, 97)]
    public void Setting_wheels_of_a_model_without_a_count_give_no_false_alarm(bool? gross, int made)
    {
        var m = Built(Made(Stages.Machining, 1, 100, D1, gross), Lost(Stages.Machining, RejectCategory.Setting, 2, 3, D1)); Assert.Equal(made, m.Days[0].MachiningProduction);
        Assert.Equal(gross == true, m.Notes.Any(n => n.Contains("deducts them"))); Assert.Empty(Read(New(m)).Controls);
    }

    /// <summary>Recheck, B and C: a model on two rows, with one row on a later sheet, or with the setting wheels on one of its rows only.</summary>
    [Fact]
    public void Two_rows_of_a_model_are_taken_together()
    {
        void Mr(Dictionary<string, Xlsx.SheetBuilder> x, int a, int sa, int b, int sb)
        {
            x[DprSheets.Mr].Set(4, 2, "SYN-M1").Set(4, 3, a).Set(4, 4, sa).Set(5, 2, "SYN-M1").Set(5, 3, b).Set(5, 4, sb).Set(5, 6, 0);
            foreach (var n in new[] { DprSheets.CramMc, DprSheets.Pt, DprSheets.Fi, DprProfile.CramAll }) x[n].Set(4, 3, a);
        }
        // one row on the later sheets, although machining has two
        Assert.DoesNotContain(Faults(ReadPlant(x => Mr(x, 625, 20, 300, 5))), c => c.Where.EndsWith("!D5"));
        // 922 with 20 and 3 with 5: 925 and 25 together, so 900 can be used
        var m = ReadPlant(x => Mr(x, 922, 20, 3, 5)); Assert.DoesNotContain(Faults(m), c => c.What.Contains("setting") || c.Where.EndsWith("!D5") || c.Where == "Rej. Trends!G46");
        Assert.Equal(900, m.Rows.Where(r => r.Sheet == DprSheets.Mr).Sum(r => r.Processed ?? 0)); Assert.Equal(900, m.Rows.Where(r => r.Sheet == DprSheets.CramMc).Sum(r => r.Processed ?? 0));
        Assert.Contains(Faults(ReadPlant(x => Mr(x, 10, 20, 3, 5))), c => c.Where == "Machine shop MR!D5" && c.What.Contains("setting"));
        // one of the two rows stands twice on a later sheet
        Assert.Contains(Faults(ReadPlant(x => { Mr(x, 625, 20, 300, 5); x[DprSheets.Pt].Set(5, 2, "SYN-M1").Set(5, 3, 625); })), c => c.Where == "PT!D5");
    }

    /// <summary>Last look, 49 and 50: two models whose names differ in spaces only, and a plant sheet that does not take off the setting wheels of a model without a count.</summary>
    [Fact]
    public void Names_that_differ_in_spaces_stay_two_models_and_the_plants_production_is_without_every_setting_wheel()
    {
        PostedFact[] f = [Made(Stages.Machining, 1, 200, D1, true), Made(Stages.Machining, 2, 3, D1, true), Lost(Stages.Machining, RejectCategory.Setting, 2, 5, D1), Made(Stages.Machining, 1, 100, D2), Lost(Stages.Machining, RejectCategory.Setting, 2, 3, D2)];
        var m = RegisterDpr.Build("2031-05", f, new HashSet<DateOnly> { D1, D2 }, new HashSet<int> { Gdc }, new HashSet<int> { Cnc }, id => id == 1 ? "SYN 1" : "SYN  1");
        var back = Read(New(m)); Assert.Empty(back.Controls); Assert.Equal(200, back.Rows.Single(r => r.Date == D1 && r.Sheet == DprSheets.Mr && r.Model == "SYN 1").Processed);
        void Other(Dictionary<string, Xlsx.SheetBuilder> x, int made) { x[DprSheets.Mr].Set(5, 2, "SYN-M2").Set(5, 4, 3); x[DprSheets.Trends].Set(45, 6, made).Set(45, 18, 28); }
        Assert.Contains(Faults(ReadPlant(x => Other(x, 900))), c => c.Where == "Rej. Trends!G46"); Assert.DoesNotContain(Faults(ReadPlant(x => Other(x, 897))), c => c.Where == "Rej. Trends!G46");
    }

    /// <summary>Recheck, D.</summary>
    [Theory]
    [InlineData("Machining prod. w/o setting", false)]
    [InlineData("Machining prod. after setting", false)]
    [InlineData("Machining prod. not incl. setting", false)]
    [InlineData("Machining prod. - setting", false)]
    [InlineData("Machining prod. ex setting", false)]
    [InlineData("Machining prod. - incl. setting", true)]
    [InlineData("Actual machining production incl. setting", true)]
    [InlineData("Machining production (including setting)", true)]
    public void Other_words_for_with_and_without_setting(string heading, bool read)
    {
        void Try() => ReadPlant(x => x[DprSheets.Mr].Set(2, 3, heading));
        if (read) Try(); else Assert.StartsWith("Machine shop MR!D3:", Assert.Throws<InvalidDataException>(Try).Message);
    }

    /// <summary>Recheck, E and F: a formula that shows 0 for CR on a day with machining only, and a production cleared in our own export.</summary>
    [Fact]
    public void Zero_without_a_casting_entry_and_a_cleared_production()
    {
        var register = Built(Made(Stages.Machining, 1, 50, D1, true)); var sheet = Read(New(register));
        var plant = sheet with { Days = [sheet.Days[0] with { CrRecorded = 0, WarmUp = 0 }] };
        Assert.DoesNotContain(DprReconcile.Compare(register, plant).Lines, l => l.Status != "Agree");
        Assert.Contains(DprReconcile.Compare(register, plant with { Days = [plant.Days[0] with { CrRecorded = 1 }] }).Lines, l => l.Status == "Sheet only" && l.Sheet == 1);
        var cleared = Read(New(register with { Days = [register.Days[0] with { MachiningProduction = null }], Official = null })); Assert.Contains(cleared.Notes, n => n.StartsWith("Rej. Trends!G46:") && n.Contains("50"));
        Assert.Contains(DprReconcile.Compare(register, cleared).Lines, l => l.Status == "Register only" && l.Register == 50);
    }

    /// <summary>Recheck, G and H.</summary>
    [Fact]
    public void Equal_names_of_the_list_share_a_column_and_a_casting_count_without_a_number_is_named()
    {
        var layout = DprLayout.FromOptions([.. Options, new(8, "MC", "CRAM", null, "syn-cram-a", 2, "Machine shop CRAM", "F", false, null)]);
        var m = Built(Made(Stages.Gdc, 1, 100, D1), Made(Stages.Gdc, 1, null, D1), Made(Stages.Machining, 1, 80, D1, true), Lost(Stages.Machining, RejectCategory.CRAM, 1, 2, D1, "SYN-CRAM-A"), Lost(Stages.Machining, RejectCategory.CRAM, 1, 3, D1, "syn-cram-a"));
        var (file, notes, problems) = DprWorkbook.Write(m, layout, "x", profile: DprProfile.StageWise); Assert.Empty(problems); Assert.Equal(5d, Open(file).Sheet(DprSheets.CramMc)[4, 4]);
        Assert.Contains(notes, n => n.Contains("SYN-M1") && n.Contains("100") && n.Contains("casting")); Assert.Empty(DprWorkbook.Read(Open(file), layout).Controls);
    }

    /// <summary>Our own export of any month is read back without an alarm, with the quantities that were written. Counts are missing, 0, older, below their setting
    /// wheels or on two bases; names differ in case or are not in the plant's list.</summary>
    [Fact]
    public void Two_hundred_random_months_are_read_back_without_an_alarm()
    {
        var rnd = new Random(127342); string[] names = ["Dent", "DENT", "Hub Crack", "SYN-CAST-A", "SYN-OTHER"];
        for (var k = 0; k < 200; k++)
        {
            var facts = new List<PostedFact>(); var mode = rnd.Next(3);   // machining counts with setting, older ones, or both
            for (var day = 1; day <= 6; day++)
                for (var model = 1; model <= 4; model++)
                {
                    var d = new DateOnly(2031, 5, day); bool P(int of) => rnd.Next(of) == 0; int? Count() => P(12) ? null : P(8) ? 0 : rnd.Next(1, 300);
                    if (!P(3)) facts.Add(Made(Stages.Gdc, model, Count(), d)); if (P(5)) facts.Add(Made(Stages.Gdc, model, Count(), d));
                    if (!P(3)) facts.Add(Made(Stages.Machining, model, Count(), d, mode == 0 || mode == 2 && P(2) ? true : null)); if (P(5)) facts.Add(Made(Stages.Machining, model, Count(), d, mode == 1 ? null : true));
                    if (P(3)) facts.Add(Lost(Stages.Machining, RejectCategory.Setting, model, rnd.Next(1, P(6) ? 400 : 9), d)); if (P(3)) facts.Add(Lost(Stages.Gdc, RejectCategory.WarmUp, model, rnd.Next(1, 9), d));
                    foreach (var (stage, category) in new[] { (Stages.Gdc, RejectCategory.Casting), (Stages.PostOps, RejectCategory.Casting), (Stages.Machining, RejectCategory.MR), (Stages.Machining, RejectCategory.CRAM), (Stages.PreTreatment, RejectCategory.CRAM), (Stages.Final, RejectCategory.CRAM) })
                        for (var n = rnd.Next(3); n > 0; n--) facts.Add(Lost(stage, category, model, rnd.Next(1, 9), d, names[rnd.Next(names.Length)]));
                }
            var m = Built([.. facts]); var back = Read(New(m));
            Assert.True(back.Controls.Count == 0, $"month {k}: {string.Join(" / ", back.Controls.Take(3))}");
            foreach (var sheet in DprSheets.Stage) Assert.Equal((m.Rows.Where(r => r.Sheet == sheet).Sum(r => r.Rejected), m.Rows.Where(r => r.Sheet == sheet).Sum(r => r.SettingUsage)), (back.Rows.Where(r => r.Sheet == sheet).Sum(r => r.Rejected), back.Rows.Where(r => r.Sheet == sheet).Sum(r => r.SettingUsage)));
        }
    }
}
