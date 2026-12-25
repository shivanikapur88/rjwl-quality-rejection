using System.Diagnostics;
using System.IO.Compression;
using Quality.Core.Register;
using Xunit;
using static Quality.Tests.Unit.RegisterR128Cells;
using static Quality.Tests.Unit.RegisterR128Dpr;

namespace Quality.Tests.Unit;

/// <summary>R128, separate review: rates on rows of sums, small files made to keep the server busy, and formulas that Excel reads in another way.</summary>
public class RegisterR128ReviewTests
{
    private const string T = DprSheets.Trends, G = DprSheets.Gdc;
    private static (string Outcome, List<DprControl> Points) Look(byte[] file)
    {
        var x = Read(file); return (DprReconcile.Compare(Month(), x).Outcome, [.. x.Controls, .. x.Checks.Open]);
    }
    private static void Named(byte[] file, string cell, string kind, string outcome)
    {
        var (code, points) = Look(file); Assert.Contains(points, p => p.Where == cell && p.Kind == kind); Assert.Equal(outcome, code);
    }
    private static string RateColumn { get { var g = Xlsx.Read(new MemoryStream(New())).Sheet(G); return Xlsx.ColName(Enumerable.Range(0, 60).First(c => g.Text(2, c) == "Rej. Qty") + 1); } }

    [Fact]
    public void Every_sheet_of_the_earlier_layout_is_wide_enough_for_a_date()
    {
        using var zip = new ZipArchive(new MemoryStream(Old())); var n = 0;
        foreach (var e in zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/sheet")))
        {
            using var r = new StreamReader(e.Open()); var head = r.ReadToEnd().Split("<sheetData")[0]; n++;
            Assert.Matches("(defaultColWidth|<col [^>]*width)=.1[3-9]", head);   // a date needs 11; the program default of 8.43 shows ###
        }
        Assert.True(n > 5);
    }

    [Theory]
    [InlineData(67 / 1500d, null, DprOutcome.Saved)]
    [InlineData(100 * 67 / 1500d, DprControl.Fails, DprOutcome.Errors)]
    [InlineData(2.95, DprControl.Review, DprOutcome.Review)]
    [InlineData("295%", DprControl.Fails, DprOutcome.Errors)]
    [InlineData("#REF!", DprControl.Error, DprOutcome.Errors)]
    public void The_total_row_of_the_earlier_layout_is_checked(object rate, string? kind, string outcome)
    {
        var file = With(Old(), new Cell(T, "D40", "CR %"), new Cell(T, "A72", "Total"), new Cell(T, "B72", 1500), new Cell(T, "C72", 67), new Cell(T, "D72", rate, Format: "0.00%"));
        if (kind is null) Assert.Equal(outcome, Look(file).Outcome); else Named(file, T + "!D72", kind, outcome);
    }

    [Theory]
    [InlineData(2.95, DprControl.Review, DprOutcome.Review)]
    [InlineData("#REF!", DprControl.Error, DprOutcome.Errors)]
    public void The_sums_above_and_below_the_days_are_checked_on_a_stage_sheet(object rate, string kind, string outcome)
    {
        var col = RateColumn; var n = DprProfile.SummaryFirst + 1; var qty = Xlsx.ColName(Xlsx.ColIndex(col) - 1);
        byte[] Plain(params Cell[] cells) => With(New(), [new Cell(T, "A3", "Plant sheet"), .. cells]);   // without the mark of our export
        Cell[] Summary(object value) => [new(G, "C" + n, "SYN-M1"), new(G, "D" + n, 1500), new(G, qty + n, 47), new(G, col + n, value, Format: "0.00%")];
        Assert.Equal(DprOutcome.Calculated, Look(Plain(Summary(47 / 1500d))).Outcome);
        Named(Plain(Summary(rate)), $"{G}!{col}{n}", kind, outcome);
        Named(Plain(new Cell(G, col + "4", rate, Format: "0.00%")), $"{G}!{col}4", kind, outcome);
        Assert.Equal(DprOutcome.Calculated, Look(Plain(new Cell(G, col + "4", 47 / 1500d, Format: "0.00%"))).Outcome);
    }

    [Fact]
    public void In_our_own_export_a_typed_rate_is_named_on_every_sheet()
    {
        Named(With(New(), new Cell(G, RateColumn + "4", 2.95, Format: "0.00%")), $"{G}!{RateColumn}4", DprControl.Fails, DprOutcome.Errors);
        Named(With(New(), new Cell(DprProfile.CramDays, "J4", 2.0, Format: "0.00%")), DprProfile.CramDays + "!J4", DprControl.Review, DprOutcome.Review);
        Named(With(New(), new Cell(DprProfile.WarmUps, "AH3", 14)), DprProfile.WarmUps + "!AH3", DprControl.Review, DprOutcome.Review);
        Assert.Equal(DprOutcome.Calculated, Look(New()).Outcome);
    }

    [Theory]
    [InlineData("+A3", "word")]            // =+A3 leaves the value as it is
    [InlineData("+A4", "")]
    [InlineData("0.1+0.2=0.3", true)]
    [InlineData("1.1-1=0.1", true)]
    [InlineData("IF(0.1+0.2-0.3=0,1,2)", 1d)]
    [InlineData("1=1.00000000001", false)]
    [InlineData("AND(A1>1,A3)", true)]     // a text or an empty cell has no say
    [InlineData("AND(A1>1,A9)", true)]
    [InlineData("AND(A9)", "#VALUE!")]
    [InlineData("A3*1", "#VALUE!")]
    [InlineData("A5*1", "#VALUE!")]
    [InlineData("A6*1", null)]             // "5%" and "1,234" depend on the settings of the computer: not worked out
    [InlineData("A7*1", null)]
    public void A_formula_gives_what_Excel_gives_or_is_not_worked_out(string formula, object? want)
    {
        var book = Xlsx.Read(new MemoryStream(Xlsx.Write([new Xlsx.SheetBuilder("S").Set(0, 0, 2).Set(2, 0, "word").Set(3, 0, "").Set(4, 0, "NaN").Set(5, 0, "5%").Set(6, 0, "1,234")])));
        var r = new XlsxCalc(book).Of("S", 9, 9, new XlsxReadFormula(formula));
        if (want is null) { Assert.Contains("text as a number", r.Unsupported); return; }
        Assert.Null(r.Unsupported); Assert.Equal(want, r.Value is XlsxBad b ? b.Error : r.Value);
    }

    /// <summary>The plant sheet with more rows, written as they are.</summary>
    private static byte[] Rows(Action<StreamWriter> rows, string merges = "")
    {
        using var ms = new MemoryStream(); ms.Write(Plant());
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, true))
        {
            var part = zip.Entries.Single(e => e.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)); string xml; using (var r = new StreamReader(part.Open())) xml = r.ReadToEnd();
            var path = part.FullName; part.Delete(); var at = xml.IndexOf("</sheetData>", StringComparison.Ordinal);
            using var w = new StreamWriter(zip.CreateEntry(path).Open()); w.Write(xml[..at]); rows(w); w.Write("</sheetData>" + merges + xml[(at + 12)..]);
        }
        return ms.ToArray();
    }
    /// <summary>Read or refused in a time that no other user notices, and never called clean. On the first build of R128 the first two took minutes and gigabytes.</summary>
    private static void Bounded(byte[] file)
    {
        Assert.True(file.Length < 1_000_000, $"{file.Length} bytes"); var before = GC.GetAllocatedBytesForCurrentThread(); var clock = Stopwatch.StartNew(); DprMonth? x = null;
        try { x = Read(file); } catch (InvalidDataException) { }
        var made = (GC.GetAllocatedBytesForCurrentThread() - before) / 1_000_000;
        Assert.True(clock.Elapsed.TotalSeconds < 30, $"{clock.Elapsed.TotalSeconds:0.0} s"); Assert.True(made < 2000, $"{made} MB allocated");
        if (x is not null) Assert.False(DprOutcome.IsClean(DprReconcile.Compare(Month(), x).Outcome));
    }
    [Fact]
    public void A_long_text_joined_to_itself_does_not_use_up_the_memory() => Bounded(Rows(w =>
    {
        w.Write("<row r='100'><c r='E100' t='str'><f>" + string.Join("&amp;", Enumerable.Repeat("F100", 400)) + "</f><v>x</v></c><c r='F100' t='str'><v>"); for (var i = 0; i < 400; i++) w.Write(new string('x', 10_000)); w.Write("</v></c></row>");
    }));
    [Fact]
    public void Sums_over_empty_ranges_stop_at_the_limit() => Bounded(Rows(w =>
    {
        for (var r = 0; r < 2000; r++) { w.Write($"<row r='{r + 200}'>"); for (var c = 30; c < 90; c++) w.Write($"<c r='{Xlsx.ColName(c)}{r + 200}'><v>1</v></c>"); w.Write("</row>"); }
        w.Write("<row r='5000'>"); for (var c = 0; c < 200; c++) w.Write($"<c r='{Xlsx.ColName(c)}5000'><f>SUM({string.Join(",", Enumerable.Range(0, 250).Select(i => $"A{6000 + i}:D{900000 + i}"))})</f><v>0</v></c>"); w.Write("</row>");
    }));
    [Fact]
    public void Very_many_merged_cells_are_read_once() => Bounded(Rows(w =>
    {
        w.Write("<row r='47'><c r='A47'><v>48000</v></c>"); for (var c = 30; c < 2000; c++) w.Write($"<c r='{Xlsx.ColName(c)}47'><v>1</v></c>"); w.Write("</row>");
    }, "<mergeCells>" + string.Concat(Enumerable.Range(0, 20_000).Select(i => $"<mergeCell ref='A{i + 2000}:B{i + 2000}'/>")) + "</mergeCells>"));
}
