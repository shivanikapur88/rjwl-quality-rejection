using System.Diagnostics;
using Quality.Core.Register;
using Xunit;
using static Quality.Tests.Unit.RegisterR128Cells;
using static Quality.Tests.Unit.RegisterR128Dpr;

namespace Quality.Tests.Unit;

/// <summary>R129: what the deep check of R128 found in the reading of a workbook. All figures are synthetic.</summary>
public class RegisterR129DprTests
{
    private const string Trends = DprSheets.Trends;
    private static byte[] Earlier(string heading, double rate) => With(Old(), new Cell(Trends, "D40", heading), new Cell(Trends, "D41", rate, Format: "0.00%"));   // the day has 60 of 1,000: 6.00%

    [Theory]
    [InlineData("Casting Rej %")]
    [InlineData("Casting Rejection %")]
    [InlineData("Casting Rejection Rate")]
    [InlineData("CR Rate")]
    [InlineData("CR %")]
    public void A_wrong_rate_of_an_earlier_sheet_is_found_under_every_name_of_its_count(string heading)
    {
        var bad = Read(Earlier(heading, 0.5)); Assert.Contains(bad.Checks.Open, c => c.Where == Trends + "!D41" && c.Kind == DprControl.Review && c.Expected == "6.00%");
        Assert.False(DprReconcile.Compare(Month(), bad).Clean);
        Assert.DoesNotContain(Read(Earlier(heading, 0.06)).Checks.Open, c => c.Where == Trends + "!D41");
    }

    [Theory]
    [InlineData("Rej %")]
    [InlineData("Rejection rate")]
    [InlineData("Casting PPM")]
    public void A_rate_whose_heading_names_no_counts_is_a_point_to_look_at_and_is_not_guessed(string heading)
    {
        var m = Read(Earlier(heading, 0.06)); var open = Assert.Single(m.Checks.Open, c => c.Where == Trends + "!D41");
        Assert.Equal(DprControl.Review, open.Kind); Assert.Contains("does not say which counts", open.What); Assert.Null(open.Expected); Assert.False(DprReconcile.Compare(Month(), m).Clean);
    }

    [Theory]
    [InlineData("Target %")]
    [InlineData("Average")]
    public void A_target_or_an_average_stays_a_note(string heading)
    {
        var m = Read(Earlier(heading, 0.05)); Assert.DoesNotContain(m.Checks.Open, c => c.Where.StartsWith(Trends + "!D")); Assert.Contains(m.Notes, n => n.Contains("not checked"));
    }

    [Fact]
    public void A_formula_or_a_text_of_a_million_characters_costs_nothing()
    {
        var time = Stopwatch.StartNew();
        var brackets = Read(With(New(), new Cell(Trends, "D46", 0.06, new string('[', 1_000_000) + "]", "0.00%")));
        Assert.Contains(brackets.Checks.Open, c => c.Where == Trends + "!D46" && c.What.Contains("too long"));
        // one long text, taken as a number by two thousand formulas
        var cells = new List<Cell> { new(Trends, "AB1", new string('1', 1_000_000)) };
        for (var i = 0; i < 2000; i++) cells.Add(new(Trends, $"AA{100 + i}", 1, "1+0*AB1"));
        cells.Add(new(Trends, "D46", 0.06, "C46/B46+0*SUM(AA100:AA2099)", "0.00%"));
        var text = Read(With(New(), [.. cells])); Assert.Contains(text.Checks.Open, c => c.Kind == DprControl.Unverified && c.What.Contains("long text"));
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(10), $"{time.Elapsed}");   // 13.7 s for the brackets alone before
    }

    [Theory]   // the search from left to right gives what the search bracket by bracket gave
    [InlineData("[1]Sheet!A1", true)]
    [InlineData("1+'[Book.xlsx]Sheet'!A1", true)]
    [InlineData("'C:\\x\\[Book.xlsx]Sheet 1'!A1", true)]
    [InlineData("SUM(Table1[Qty])", false)]
    [InlineData("Table1[Qty]+Sheet2!A1", false)]
    [InlineData("Table1[Qty]*[1]Sheet!A1", true)]
    [InlineData("\"[1]Sheet!A1\"", false)]
    [InlineData("[1]!Name", false)]
    [InlineData("Sheet2!A1+[", false)]
    public void Another_workbook_is_recognised(string formula, bool other)
    {
        var m = Read(With(New(), new Cell(Trends, "D46", 0.06, formula, "0.00%")));
        Assert.Equal(other, m.Checks.Open.Any(c => c.What.Contains("another workbook")));
    }

    [Theory]
    [InlineData("IF(B46>0,0.06,C46/B46)")]
    [InlineData("C46/B46*0+0.06")]
    [InlineData("IF(B46>999999,C46/B46,0.06)")]
    public void R130_Cached_constant_is_not_proof(string formula)
    {
        var m = Read(With(New(), new Cell(Trends, "D46", 0.06, formula, "0.00%")));
        Assert.Contains(m.Checks.Open, c => c.Where == Trends + "!D46" && c.Kind == DprControl.Unverified);
    }

    [Theory]   // a condition that no cell can change: the other branch is never the one that is shown
    [InlineData("IF(TRUE,0.06,C46/B46)", true)]
    [InlineData("IF(1=1,0.06,C46/B46)", true)]
    [InlineData("IF(OR(1,FALSE),0.06,C46/B46)", true)]
    [InlineData("IF(B46=0,0,C46/B46)", false)]
    public void A_choice_with_a_fixed_condition_is_not_verified(string formula, bool open)
    {
        var m = Read(With(New(), new Cell(Trends, "D46", 0.06, formula, "0.00%")));
        Assert.Equal(open, m.Checks.Open.Any(c => c.Where == Trends + "!D46" && c.What.Contains("fixed condition")));
    }
}
