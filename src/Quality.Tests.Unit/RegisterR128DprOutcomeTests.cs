using Quality.Core.Register;
using Xunit;
using static Quality.Tests.Unit.RegisterR128Cells;
using static Quality.Tests.Unit.RegisterR128Dpr;

namespace Quality.Tests.Unit;

/// <summary>R128 (M1, M2, M3): the outcome of a reconciliation, and what a rate, a heading and a formula are taken for. All figures are synthetic.</summary>
public class RegisterR128DprOutcomeTests
{
    private const string Trends = DprSheets.Trends;
    private static ReconSummary Compare(byte[] f) => DprReconcile.Compare(Month(), Read(f));
    private static string Outcome(byte[] f) => Compare(f).Outcome;
    private static string What(byte[] f, string cell, string kind)
    {
        var m = Read(f); var hit = m.Controls.Concat(m.Checks.Open).Where(c => c.Where == $"{Trends}!{cell}" || c.Where == cell).ToList();
        Assert.True(hit.Count == 1, $"{cell}: {string.Join(" | ", m.Controls.Concat(m.Checks.Open).Select(c => $"{c.Kind} {c.Where} {c.What}"))}"); Assert.Equal(kind, hit[0].Kind); return hit[0].What;
    }

    // ---------------------------------------------------------------- outcomes
    [Fact]
    public void A_clean_export_has_every_formula_worked_out_again()
    {
        var r = Compare(New());
        Assert.Empty(r.Checks.Open); Assert.True(r.Checks.Formulas > 40); Assert.Equal(r.Checks.Formulas, r.Checks.Verified);
        Assert.Equal(DprOutcome.Calculated, r.Outcome); Assert.True(r.Clean); Assert.Equal("Monthly reconciliation complete: agrees", r.Status);
        // the earlier layout is written without formulas: nothing is claimed about any
        var old = Compare(Old()); Assert.Equal((DprOutcome.Saved, 0, true), (old.Outcome, old.Checks.Formulas, old.Clean));
    }

    [Fact]
    public void Each_outcome_is_said_and_only_a_clear_workbook_agrees_without_a_reserve()
    {
        Assert.Equal(DprOutcome.Errors, Outcome(With(New(), new Cell(Trends, "D46", "#DIV/0!", "C46/B46", "0.00%"))));
        Assert.Equal(DprOutcome.Errors, Outcome(With(New(), new Cell(Trends, "D46", 6, Format: "0.00%"))));
        Assert.Equal(DprOutcome.Review, Outcome(With(New(), new Cell(Trends, "D46", "6.00%"))));
        Assert.Equal(DprOutcome.FormulasOpen, Outcome(With(New(), new Cell(Trends, "D46", null, "IF(N(B46)>0,C46/B46,\"\")", "0.00%"))));
        Assert.Equal(DprOutcome.Differs, DprReconcile.Compare(Month() with { Days = [.. Month().Days.Select(d => d.Date == D3 ? d with { GdcProduction = 501 } : d)] }, Read(New())).Outcome);
        foreach (var f in new[] { With(New(), new Cell(Trends, "D46", "6.00%")), With(New(), new Cell(Trends, "D46", null, "C46/B46", "0.00%")) })
        {
            var r = Compare(f); Assert.True(r.AllAgree); Assert.False(r.Clean);   // the figures do agree
            Assert.StartsWith("Monthly reconciliation complete: the figures agree, ", r.Status); Assert.Contains(r.OutcomeTitle, r.Verdict);
        }
    }

    // ---------------------------------------------------------------- M1: value, format, heading
    private static byte[] Rate(object? value, string? format, int lost = 60, int made = 1000, int col = 3) =>
        With(Plant((1, made), (2, lost), (19, lost + 36)), new Cell(Trends, $"{Xlsx.ColName(col)}46", value, Format: format));

    [Theory]   // rejects, production, the number in the cell, its format
    [InlineData(0, 1000, 0, "0.00%")]
    [InlineData(5, 1000, 0.005, "0.00%")]           // under 1%
    [InlineData(5, 1000, 0.5, "0.00")]
    [InlineData(10, 1000, 0.01, "0.00%")]           // exactly 1%
    [InlineData(10, 1000, 1, "0.00")]
    [InlineData(306, 10000, 0.0306, "0.00%")]       // 3.06%
    [InlineData(306, 10000, 3.06, "0.00")]
    [InlineData(306, 10000, 3.06, "0.00\"%\"")]     // the sign written as text: the number is not multiplied
    [InlineData(306, 10000, 3.06, "0.00\\%")]
    [InlineData(500, 1000, 0.5, "0%")]
    [InlineData(500, 1000, 50, null)]
    [InlineData(1000, 1000, 1, "0.00%")]            // 100%
    [InlineData(1000, 1000, 100, "0")]
    [InlineData(1, 3, 0.33333333333333331, "[Blue]0.0%;[Red]-0.0%")]
    [InlineData(1, 3, 33.33, "0.00")]               // rounded to the two decimals shown
    [InlineData(60, 1000, 0.06, "0.00%;-0.00%;\"-\"")]
    public void A_rate_that_shows_what_the_counts_give_is_accepted(int lost, int made, double value, string? format) => Assert.DoesNotContain(
        Read(Rate(value, format, lost, made)) is var m ? m.Controls.Concat(m.Checks.Open) : [], c => c.Where == Trends + "!D46");

    [Fact]
    public void A_true_rate_above_100_is_accepted_with_a_warning()
    {
        var m = Read(Rate(1.5, "0.00%", 1500, 1000));
        Assert.DoesNotContain(m.Controls.Concat(m.Checks.Open), c => c.Where == Trends + "!D46");
        Assert.Contains(m.Notes, n => n.StartsWith("Rej. Trends!D46:") && n.Contains("above 100%") && n.Contains("deduction"));
        Assert.Contains("hundred times", What(Rate(1.5, "0.00", 1500, 1000), "D46", DprControl.Review));   // 1.5 without a sign under "CR %"
    }

    [Theory]
    [InlineData(6, "0.00%", "too high")]
    [InlineData(600, "0.00", "too high")]
    [InlineData(0.0006, "0.00%", "too low")]
    [InlineData(-0.06, "0.00%", "does not follow")]
    [InlineData(0.0602, "0.00%", "does not follow")]    // 6.02 against 6.00
    [InlineData(0.06, "0.00\"%\"", "too low")]            // shows 0.06%
    public void A_rate_that_shows_something_else_fails(double value, string format, string why) => Assert.Contains(why, What(Rate(value, format), "D46", DprControl.Fails));

    [Theory]
    [InlineData(0.06, null)]                // the right fraction, shown as 0.06 under "CR %"
    [InlineData(0.06, "0.00")]
    [InlineData(0.06, "0.000E+00")]
    [InlineData(6, "d-mmm-yy")]
    [InlineData(0.06, ";;;")]              // shows nothing
    [InlineData("6.00%", null)]
    [InlineData("6", null)]
    [InlineData("n/a", null)]
    [InlineData(null, null)]                // blank beside its counts
    public void An_uncertain_rate_is_a_point_to_look_at(object? value, string? format) => What(Rate(value, format), "D46", DprControl.Review);

    [Fact]
    public void A_rate_without_production_is_never_clear()
    {
        var f = With(Plant((2, 0), (19, 36)), new Cell(Trends, "B46", null), new Cell(Trends, "D46", 0.05, Format: "0.00%"));
        What(f, "D46", DprControl.Review);
        Assert.Empty(Read(With(Plant((2, 0), (19, 36)), new Cell(Trends, "B46", null))).Checks.Open.Where(c => c.Where.EndsWith("!D46")));
    }

    [Fact]
    public void The_hundredfold_fails_in_the_earlier_layout_too_and_another_value_there_is_only_looked_at()
    {
        byte[] With1(double v, string format) => With(Old(), new Cell(Trends, "D40", "CR %"), new Cell(Trends, "D41", v, Format: format));
        Assert.DoesNotContain(Read(With1(0.06, "0.00%")) is var m ? m.Controls.Concat(m.Checks.Open) : [], c => c.Where == Trends + "!D41");
        Assert.Contains("too high", What(With1(6, "0.00%"), "D41", DprControl.Fails));
        What(With1(0.0625, "0.00%"), "D41", DprControl.Review);   // the basis of that column is not confirmed
        Assert.True(Compare(With1(0.0625, "0.00%")).AllAgree); Assert.False(Compare(With1(0.0625, "0.00%")).Clean);
    }

    [Theory]
    [InlineData("General", 0.06, 0.06, "Number")]
    [InlineData("0.00%", 0.06, 6, "Percent")]
    [InlineData("0.00%%", 0.06, 600, "Percent")]
    [InlineData("#,##0,", 5000, 5, "Number")]
    [InlineData("#,##0", 5000, 5000, "Number")]
    [InlineData("[<1]0.00%;0.00", 0.06, 6, "Percent")]
    [InlineData("[<1]0.00%;0.00", 6, 6, "Number")]
    [InlineData("0.00;-0.00%", -0.06, -6, "Percent")]
    [InlineData("yyyy-mm-dd", 6, 6, "Date")]
    [InlineData("\"%\"0.00", 6, 6, "Percent")]
    public void A_number_format_is_read_for_what_it_shows(string code, double v, double shown, string kind)
    {
        var d = XlsxNumberFormat.Of(code)?.Show(v) ?? new(XlsxNumberFormat.Kind.Number, v);
        Assert.Equal(kind, d.Kind.ToString()); Assert.Equal(shown, d.Value, 9);
    }

    // ---------------------------------------------------------------- M2: the contract of the headings
    [Theory]
    [InlineData("Machining prod.")]
    [InlineData("PRODUCTION QTY.")]
    [InlineData("Received")]
    [InlineData("Gross production")]
    [InlineData("M/C PROD. (INCL. SETTING)")]
    [InlineData("Machining production including the setting wheels")]
    [InlineData("Machining prod. – setting included")]
    [InlineData("Total machining production before deducting setting")]
    [InlineData("Production of machining\nincl.\nsetting")]
    [InlineData("Machine shop production with setting pcs")]
    public void Headings_of_the_gross_count(string h) => Assert.Null(ProductionHeading.Fault(DprSheets.Mr, h, h));

    [Theory]
    [InlineData("Machining production excluding setting")]
    [InlineData("MACHINING PRODUCTION(EXCL.SETTING)")]
    [InlineData("M/C Production (net of setting)")]
    [InlineData("Net machining production")]
    [InlineData("Actual machining production")]
    [InlineData("Machining production after deduction of setting")]
    [InlineData("Machining prod. w/o setting wheels")]
    [InlineData("Machining\r\nproduction\r\n(excluding   setting wheels)")]
    public void Headings_of_the_net_count(string h)
    {
        Assert.True(ProductionHeading.IsNetMachining(h)); Assert.Contains("taken off once", ProductionHeading.Fault(DprSheets.Mr, h, h));
        Assert.Null(ProductionHeading.Fault(DprSheets.CramMc, h, h));
    }

    [Theory]
    [InlineData("Machining production incl. setting excl. setting")]
    [InlineData("Gross machining production (setting deducted)")]
    [InlineData("Net production including setting")]
    [InlineData("Machining production target")]
    [InlineData("Machining rejection")]
    [InlineData("Casting and machining production")]
    [InlineData("Setting")]
    [InlineData("")]
    public void Headings_that_say_nothing_certain(string h)
    {
        Assert.False(ProductionHeading.IsNetMachining(h)); Assert.False(ProductionHeading.IsCasting(h));
        foreach (var sheet in new[] { DprSheets.Gdc, DprSheets.Mr, DprSheets.CramMc }) Assert.Contains("Expected here", ProductionHeading.Fault(sheet, h, h));
    }

    [Fact]
    public void A_basis_written_over_the_heading_counts_and_the_net_column_cannot_take_the_gross_count()
    {
        var why = Refused(With(New(), new Cell(DprSheets.Mr, "D2", "Net of setting"), new Cell(DprSheets.Mr, "D3", "Machining prod.")));
        Assert.StartsWith("Machine shop MR!D3:", why);
        Assert.Contains("Machining production incl. setting", Refused(With(New(), new Cell(Trends, "G45", "Machining production incl. setting"))));
        // the net count under the plain, gross heading: the setting would be taken off twice, 850 instead of 900; "Rej. Trends" shows it
        var m = Read(With(New(), new Cell(DprSheets.Mr, "D3", "Machining prod."), new Cell(DprSheets.Mr, "D5", 875)));
        Assert.NotEmpty(m.Controls); Assert.Equal(DprOutcome.Errors, DprReconcile.Compare(Month(), m).Outcome);
    }

    [Fact]
    public void An_unusual_heading_of_an_earlier_sheet_is_looked_at_and_not_refused()
    {
        var m = Read(With(Old(), new Cell(DprSheets.Gdc, "D3", "Machining production")));
        Assert.Empty(m.Controls); Assert.Equal(("GDC Stage!D3", DprControl.Review), (Assert.Single(m.Checks.Open).Where, m.Checks.Open[0].Kind));
    }

    // ---------------------------------------------------------------- M3: formulas
    [Theory]   // a formula in D46 with the right saved result (0.06)
    [InlineData("'[Other.xlsx]Sheet1'!A1", DprControl.Unverified, "another workbook")]
    [InlineData("'C:\\plant\\[Other.xlsx]Sheet1'!A1", DprControl.Unverified, "another workbook")]
    [InlineData("VLOOKUP(A46,A46:C46,3,FALSE)/B46", DprControl.Unverified, "VLOOKUP")]
    [InlineData("CrRate", DprControl.Unverified, "the name")]
    [InlineData("C46/B46*1.0", null, "")]
    [InlineData("IFERROR(C46/B46,0)", null, "")]
    [InlineData("SUM(C46)/$B$46", null, "")]
    [InlineData("ROUND(C46/B46,4)", null, "")]
    [InlineData("0.06", DprControl.Review, "does not use its production")]
    [InlineData("C46/G46", DprControl.Fails, "does not follow from the formula")]
    [InlineData("C46/A20", DprControl.Error, "#DIV/0!")]
    public void A_formula_is_worked_out_again_or_said_to_be_unverified(string formula, string? kind, string why)
    {
        var f = With(New(), new Cell(Trends, "D46", 0.06, formula, "0.00%"));
        if (kind is null) { Assert.Equal(DprOutcome.Calculated, Outcome(f)); return; }
        Assert.Contains(why, What(f, "D46", kind)); Assert.False(Compare(f).Clean);
    }

    [Fact]
    public void A_total_must_take_in_the_first_and_the_last_day_even_when_they_are_empty()
    {
        // 1 May not worked: a total from row 47 is right today and wrong as soon as the first day is filled in
        var m = Month() with { Days = [.. Month().Days.Where(d => d.Date != D1)], Rows = [.. Month().Rows.Where(r => r.Date != D1)] }; var f = New(m);
        Assert.Equal(DprOutcome.Calculated, DprReconcile.Compare(m, Read(f)).Outcome);
        Assert.Contains("rows 47 to 76", What(With(f, new Cell(Trends, "C77", 7, "SUM(C47:C76)")), "C77", DprControl.Review));
        Assert.Contains("rows 46 to 75", What(With(f, new Cell(Trends, "C77", 7, "SUM(C46:C75)")), "C77", DprControl.Review));
    }

    [Fact]
    public void An_error_behind_a_figure_and_a_value_typed_over_a_formula_are_named()
    {
        var behind = Read(With(New(), new Cell(Trends, "C46", 60, "IFERROR(AZ1,60)"), new Cell(Trends, "AZ1", "#REF!", "#REF!")));
        Assert.Contains(behind.Checks.Open.Concat(behind.Controls), c => c.Kind == DprControl.Error && c.Where == Trends + "!AZ1");
        Assert.Contains("typed over", What(With(New(), new Cell(Trends, "D46", 0.06, Format: "0.00%")), "D46", DprControl.Review));
        // a count changed after the export, the workbook saved without calculating again
        Assert.Equal(DprOutcome.Errors, Outcome(With(New(), new Cell(Trends, "B46", 2000))));
    }

    [Fact]
    public void The_same_point_down_a_column_is_told_once()
    {
        var f = With(New(), new Cell(Trends, "D46", null, "C46/B46", "0.00%"), new Cell(Trends, "D48", null, "C48/B48", "0.00%"));
        var open = Assert.Single(Read(f).Checks.Open); Assert.Contains("2 cells", open.What);
    }

    [Theory]
    [InlineData("1+2*3^2", 19d)]
    [InlineData("-2^2", 4d)]           // Excel takes the sign first
    [InlineData("50%*4", 2d)]
    [InlineData("IF(A1>1,\"x\",\"y\")", "x")]
    [InlineData("SUM(A1:A3)", 5d)]      // the text in A3 is left out of a range
    [InlineData("A1+A3", "#VALUE!")]
    [InlineData("SUMIF(B1:B2,\"k\",A1:A2)", 2d)]
    [InlineData("AVERAGE(A1:A2)", 2.5)]
    [InlineData("A1=2", true)]
    [InlineData("\"a\"&A1", "a2")]
    [InlineData("AND(A1>1,NOT(A2<1))", true)]
    [InlineData("A1/0", "#DIV/0!")]
    [InlineData("ROUND(2.345,2)", 2.35)]
    public void The_arithmetic_is_that_of_Excel(string formula, object want)
    {
        var g = new Xlsx.SheetBuilder("S").Set(0, 0, 2).Set(1, 0, 3).Set(2, 0, "t").Set(0, 1, "k").Set(1, 1, "m");
        var r = new XlsxCalc(Xlsx.Read(new MemoryStream(Xlsx.Write([g])))).Of("S", 9, 9, new XlsxReadFormula(formula));
        Assert.Null(r.Unsupported); Assert.Equal(want, r.Value is XlsxBad b ? b.Error : r.Value);
    }

    [Fact]
    public void A_hostile_formula_ends()
    {
        var calc = new XlsxCalc(Xlsx.Read(new MemoryStream(Xlsx.Write([new Xlsx.SheetBuilder("S").Set(0, 0, 2)]))));
        foreach (var f in new[] { new string('(', 8000), new string('-', 8000) + "1", string.Join("+", Enumerable.Repeat("1", 4000)), "1" + new string('%', 8000), "IF(", "'S", "\"", "SUM(A1:", "$", "A1:B", "S!", "=" })
            Assert.NotNull(calc.Of("S", 0, 1, new XlsxReadFormula(f)).Unsupported);
    }
}
