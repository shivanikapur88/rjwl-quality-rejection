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
        var all = book.Sheet(DprProfile.CramAll);
        Assert.Equal(new[] { 900d, 9, 6, 3, 18 }, Enumerable.Range(1, 5).Select(c => Convert.ToDouble(all[3, c])));
        Assert.Equal(new[] { .01, 6d / 900, 3d / 900, .02 }, Enumerable.Range(6, 4).Select(c => Convert.ToDouble(all[3, c])));
        Assert.Equal(14d, Convert.ToDouble(book.Sheet(DprProfile.WarmUps)[5, 2]));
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
}
