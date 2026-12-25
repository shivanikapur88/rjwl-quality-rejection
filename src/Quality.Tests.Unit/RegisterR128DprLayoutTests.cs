using System.Globalization;
using Quality.Core.Register;
using Xunit;
using static Quality.Tests.Unit.RegisterR128Cells;
using static Quality.Tests.Unit.RegisterR128Dpr;

namespace Quality.Tests.Unit;

/// <summary>R128 (WS5): both DPR layouts, written and read back. With R128_DPR_DIR set the workbooks are kept and
/// tools/register/practice/r128_dpr_roundtrip.py has LibreOffice calculate them again and compares every filled cell; with R128_DPR_READ set the
/// recalculated ones are read here. All figures are synthetic.</summary>
public class RegisterR128DprLayoutTests
{
    private const string Trends = DprSheets.Trends;
    private static readonly DprLayout Sheets = new() { Stage = Layout.Stage, Version = Layout.Version, Rework = [new(2, "PT Welding", DprLayout.ReworkQty, "PT", "Welding", null)] };
    /// <summary>Months made of random counts: the whole month; one that starts with a holiday and is not finished; one with a stopped day, a day without a count and
    /// two models whose names differ in a space inside only.</summary>
    private static IEnumerable<(string Name, DprMonth Month)> Months()
    {
        yield return ("complete", Make(1, 1, 31)); yield return ("partial", Make(2, 3, 11)); yield return ("holes", Make(3, 1, 20, holes: true)); yield return ("empty-first-day", Month() with { Days = [.. Month().Days.Where(d => d.Date != D1)], Rows = [.. Month().Rows.Where(r => r.Date != D1)] });
    }
    private static DprMonth Make(int seed, int from, int to, bool holes = false)
    {
        var rnd = new Random(1280 + seed); var days = new List<DprDay>(); var rows = new List<DprStageRow>();
        string[] models = ["SYN 100 A", "SYN 100  A", "SYN 100 B", "SYN-200"];
        for (var n = from; n <= to; n++)
        {
            var d = new DateOnly(2031, 5, n); if (n % 7 == 4) continue;   // the weekly holiday
            long cast = 0, net = 0; int warm = 0, casting = 0, mr = 0, mc = 0, pt = 0, fi = 0, setting = 0; var noCount = holes && n % 5 == 0; var stopped = holes && n % 6 == 0;
            foreach (var model in models.Skip(rnd.Next(2)))
            {
                int Q() => stopped ? 0 : rnd.Next(4); int made = stopped ? 0 : rnd.Next(100, 900), w = Q(), a = Q(), b = Q(), po = Math.Min(a, Q()), m = Q(), c = Q(), p = Q(), f = Q(), s = stopped ? 0 : rnd.Next(6), kept = Math.Max(0, made - 20 - s);
                Dictionary<string, int> D(params (string, int)[] x) => x.Where(y => y.Item2 > 0).ToDictionary(y => y.Item1, y => y.Item2);
                rows.Add(new(d, DprSheets.Gdc, model, noCount ? null : made, w, D(("SYN-CAST-A", a), ("SYN-CAST-B", b)), 0) { PostOps = D(("SYN-CAST-A", po)) });
                rows.Add(new(d, DprSheets.Mr, model, noCount ? null : kept, 0, D(("SYN-MR-A", m)), 0) { SettingUsage = noCount ? 0 : s }); rows.Add(new(d, DprSheets.CramMc, model, noCount ? null : kept, 0, D(("SYN-CRAM-A", c)), 0));
                if (p > 0) rows.Add(new(d, DprSheets.Pt, model, null, 0, D(("SYN-CRAM-A", p)), 0)); if (f > 0) rows.Add(new(d, DprSheets.Fi, model, null, 0, D(("SYN-CRAM-A", f)), 0));
                cast += made; net += kept; warm += w; casting += a + b; mr += m; mc += c; pt += p; fi += f; setting += noCount ? 0 : s;
            }
            days.Add(new(d, noCount ? null : cast, warm, casting, 0, noCount ? null : net, mr, mc, pt, fi, SettingUsage: setting));
        }
        return new("2031-05", days, rows, [new(new(2031, 5, from == 3 ? 5 : 2), "PT", "Welding", null, 3)], []);
    }
    private static (DprProfile Profile, byte[] File) Written(DprMonth m, DprProfile p)
    {
        var (file, _, problems) = DprWorkbook.Write(m, Sheets, "Synthetic test", profile: p); Assert.Empty(problems); return (p, file);
    }
    private static void Same(string name, DprMonth m, DprProfile p, byte[] file)
    {
        var back = DprWorkbook.Read(Xlsx.Read(new MemoryStream(file)), Sheets); var r = DprReconcile.Compare(m, back);
        // two names that differ in spaces only are one model in the comparison (and in the earlier layout): the register names them as ambiguous
        var other = r.Controls.Where(c => c.Kind != DprControl.Ambiguous).ToList();
        Assert.True(other.Count == 0 && back.Checks.Open.Count == 0, $"{name}: {string.Join(" / ", other.Concat(back.Checks.Open).Take(4))}");
        Assert.Equal(p.Version, back.Layout); Assert.Equal(back.Checks.Formulas, back.Checks.Verified); Assert.Equal(p.IsStageWise, back.Checks.Formulas > 0);
        Assert.True(r.Problems == 0, $"{name}: {string.Join(" / ", r.Lines.Where(l => l.Status != "Agree").Take(4))}"); Assert.True(r.Compared > 20);
    }

    [Fact]
    public void Both_layouts_of_every_month_are_read_back_with_the_same_figures()
    {
        var dir = Environment.GetEnvironmentVariable("R128_DPR_DIR");
        foreach (var (name, m) in Months())
            foreach (var p in new[] { DprProfile.Earlier, DprProfile.StageWise })
            {
                var file = Written(m, p).File; Same($"{name}, {p.Version}", m, p, file);
                if (dir is { Length: > 0 }) File.WriteAllBytes(Path.Combine(dir, $"{name}_{p.Version}.xlsx"), file);
            }
    }

    /// <summary>The same workbooks after LibreOffice has calculated and saved them: other styles, other shared strings, its own saved results.</summary>
    [Fact]
    public void The_recalculated_workbooks_give_the_same_figures()
    {
        if (Environment.GetEnvironmentVariable("R128_DPR_READ") is not { Length: > 0 } dir) return;
        foreach (var (name, m) in Months())
            foreach (var p in new[] { DprProfile.Earlier, DprProfile.StageWise }) Same($"recalculated {name}, {p.Version}", m, p, File.ReadAllBytes(Path.Combine(dir, $"{name}_{p.Version}.xlsx")));
        // a formula changed after the export: LibreOffice calculates the wrong one again, so its saved result is right for the formula and wrong for the day
        Assert.Contains(DprWorkbook.Read(Xlsx.Read(new MemoryStream(File.ReadAllBytes(Path.Combine(dir, "altered.xlsx")))), Sheets).Controls, c => c.Where == Trends + "!I48");
    }

    [Fact]
    public void An_exported_workbook_says_what_its_figures_are()
    {
        foreach (var (p, file) in new[] { Written(Month(), DprProfile.Earlier), Written(Month(), DprProfile.StageWise) })
        {
            var book = Xlsx.Read(new MemoryStream(file)); string All(string sheet) => string.Join("\n", Enumerable.Range(0, 20).Select(r => book.Sheet(sheet).Text(r, 0)));
            foreach (var sheet in new[] { Trends, "Register export" })
            {
                var text = All(sheet);
                Assert.Contains("Layout version: " + p.Version, text); Assert.Contains($"Layout: {p.Title}", text); Assert.Contains("Period: 1 May 2031 to 31 May 2031. 3 of 31 days", text);
                Assert.Contains(p.IsStageWise ? "Setting is not in CR" : "no setting wheel is in CR", text); Assert.Contains("Machining production", text); Assert.Contains("ercentages", text);
                Assert.Equal(p.IsStageWise, text.Contains("Not for the morning dashboard"));
            }
            Assert.Contains(p.IsStageWise ? "gross machining production, with the setting wheels" : "machining production without the setting wheels", book.Sheet(DprSheets.Mr).Text(0, 0));
            if (p.IsStageWise) Assert.Null(ProductionHeading.Fault(DprSheets.Mr, book.Sheet(DprSheets.Mr).Text(2, 3), ""));   // what is printed over the column is what the contract reads
        }
        Assert.True(DprProfile.Earlier.DashboardReads); Assert.False(DprProfile.StageWise.DashboardReads);
    }

    [Fact]
    public void Each_layout_is_refused_as_the_other()
    {
        // the marker says one thing and the rows another
        Assert.StartsWith("Rej. Trends!A3:", Refused(With(New(), new Cell(Trends, "A3", DprProfile.Marker + DprProfile.Earlier.Version))));
        Assert.StartsWith("Rej. Trends!A3:", Refused(With(Old(), new Cell(Trends, "A3", DprProfile.Marker + DprProfile.StageWise.Version))));
        Assert.StartsWith("Rej. Trends!A3:", Refused(With(New(), new Cell(Trends, "A3", DprProfile.Marker + "stage-wise-2"))));
        // a column moved: MR and its rate changed places
        Assert.StartsWith("Rej. Trends!H45:", Refused(With(New(), new Cell(Trends, "H45", "MR %"), new Cell(Trends, "I45", "Actual MR"))));
    }

    [Fact]
    public void Setting_is_taken_off_once_in_every_place()
    {
        var book = Xlsx.Read(new MemoryStream(New())); var mr = book.Sheet(DprSheets.Mr); var trends = book.Sheet(Trends);
        Assert.Equal((925d, 25d, 900d), ((double)mr[4, 3]!, (double)mr[4, 4]!, (double)trends[45, 6]!));   // 925 gross, 25 setting, 900 net
        Assert.Equal(900, Read(New()).Rows.Single(r => r.Date == D1 && r.Sheet == DprSheets.Mr).Processed);
        // a sheet that already has the net count under the gross heading: 875 would follow. The day's own 900 shows it
        Assert.Contains(Read(With(New(), new Cell(DprSheets.Mr, "D5", 900))).Controls, c => c.Where.StartsWith(DprSheets.Mr) || c.Where.StartsWith(Trends));
    }

    [Fact]
    public void Names_that_differ_only_in_a_space_inside_them_stay_two_models()
    {
        var back = Read(Written(Make(1, 1, 31), DprProfile.StageWise).File);
        Assert.Contains(back.Rows, r => r.Model == "SYN 100 A"); Assert.Contains(back.Rows, r => r.Model == "SYN 100  A"); Assert.Contains(back.Rows, r => r.Model == "SYN 100 B");
    }

    [Fact]
    public void A_figure_in_a_column_the_layout_does_not_have_and_a_subtotal_that_is_not_one_are_named()
    {
        Assert.Contains(Read(With(New(), new Cell(Trends, "V45", "Extra rejects"), new Cell(Trends, "V46", 12))).Controls, c => c.Where == Trends + "!V46");
        // the subtotal of the sheet, typed twice as high
        Assert.Contains(Read(With(New(), new Cell(DprSheets.Mr, "G4", 40))).Controls, c => c.Where.StartsWith("Machine shop MR!"));
    }
}
