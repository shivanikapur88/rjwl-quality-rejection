using System.IO.Compression;
using Quality.Core.Register;
using Xunit;
using static Quality.Tests.Unit.RegisterR128Cells;
using static Quality.Tests.Unit.RegisterR128Dpr;

namespace Quality.Tests.Unit;

/// <summary>R128: faults of the DPR reader as R127 had them. This file uses only what R127 already offered, so it can be run against R127 to see them fail.
/// All figures are synthetic.</summary>
public class RegisterR128DprFaultTests
{
    private const string Trends = DprSheets.Trends;
    private static DprControl[] At(byte[] f, string cell) => [.. Read(f).Controls.Where(c => c.Where == $"{Trends}!{cell}")];

    // ---- M1: a rate is what the sheet shows, not the number behind it
    [Theory]
    [InlineData("D46", 6)]      // 60 over 1,000 is 6.00%; a cell with 6 and the format 0.00% shows 600.00%
    [InlineData("I46", 2)]
    [InlineData("L46", 2)]
    [InlineData("N46", 9.6)]
    public void A_rate_shown_a_hundred_times_too_high_fails(string cell, double value)
    {
        foreach (var format in new[] { "0.00%", "0%", "0.00\\ %", "[Red]0.0%", "0.00%;-0.00%", "#,##0.00%" })
            Assert.Contains(At(With(Plant(), new Cell(Trends, cell, value, Format: format)), cell), c => c.Kind == DprControl.Fails);
    }

    [Fact]
    public void The_example_of_the_assignment_fails_and_its_right_form_passes()
    {
        // 2.95 shown as 295%: 295 rejects of 10,000
        var f = Plant((1, 10000), (2, 295), (19, 331));
        Assert.Empty(At(With(f, new Cell(Trends, "D46", 0.0295, Format: "0.00%")), "D46"));
        Assert.NotEmpty(At(With(f, new Cell(Trends, "D46", 2.95, Format: "0.00%")), "D46"));
    }

    // ---- M2: a production column is what its heading positively says
    [Theory]
    [InlineData("Machining production after deduction of setting")]
    [InlineData("Machining prod. after deducting setting")]
    [InlineData("Production (setting deducted)")]
    [InlineData("Production (after deduction of setting)")]
    [InlineData("Machining production (no setting)")]
    [InlineData("Machining production less setting wheels")]
    [InlineData("Machining production, setting removed")]
    [InlineData("Machining prod. setting wheels not counted")]
    [InlineData("MACHINING  PROD.\n(SETTING   DEDUCTED)")]
    [InlineData("Machining production Q3 plan")]
    public void A_net_or_unknown_heading_over_the_gross_count_is_refused(string heading)
    {
        var why = Refused(With(New(), new Cell(DprSheets.Mr, "D3", heading)));
        Assert.StartsWith("Machine shop MR!D3:", why); Assert.Contains("gross machining production", why);
    }

    [Theory]
    [InlineData("Machining prod. - setting included")]
    [InlineData("Machining production, setting wheels included")]
    [InlineData("Gross machining production")]
    [InlineData("M/C production (incl. setting)")]
    public void A_gross_heading_is_not_refused(string heading) => Assert.Empty(Read(With(New(), new Cell(DprSheets.Mr, "D3", heading))).Controls);

    // ---- M3: a saved result that is not the result of its formula
    [Fact]
    public void An_old_saved_result_and_a_broken_reference_are_named()
    {
        // the formula was changed and the workbook saved without calculating: the old, right result hides it
        Assert.NotEmpty(At(With(New(), new Cell(Trends, "D46", 0.06, "IF(N(B46)>0,H46/B46,\"\")", "0.00%")), "D46"));
        Assert.NotEmpty(At(With(New(), new Cell(Trends, "D46", 0.06, "C46/#REF!", "0.00%")), "D46"));
        Assert.NotEmpty(At(With(New(), new Cell(Trends, "I46", 0.02, "IF(N(B46)>0,H46/B46,\"\")", "0.00%")), "I46"));      // over casting production
        Assert.NotEmpty(At(With(New(), new Cell(Trends, "C77", 67, "SUM(C47:C76)")), "C77"));                              // without the first day: 7, saved as 67
        Assert.NotEmpty(At(With(New(), new Cell(Trends, "C77", 67, "SUM(C46:C46)")), "C77"));                              // without the later days
    }

    [Theory]
    [InlineData("#REF!")]
    [InlineData("#DIV/0!")]
    [InlineData("#VALUE!")]
    public void An_Excel_error_in_a_rate_beside_its_counts_fails(string error) => Assert.NotEmpty(At(With(New(), new Cell(Trends, "D46", error, "C46/B46", "0.00%")), "D46"));

    [Fact]
    public void A_rate_that_uses_another_column_fails_also_when_the_two_are_equal_today()
    {
        // MR and CRAM are both 18 on day 1: K/G gives the right MR % by chance
        Assert.NotEmpty(At(With(New(), new Cell(Trends, "I46", 0.02, "IF(N(G46)>0,K46/G46,\"\")", "0.00%")), "I46"));
    }

    [Fact]
    public void A_wrong_text_percentage_fails() => Assert.NotEmpty(At(With(Plant(), new Cell(Trends, "D46", "60.00%")), "D46"));

    // ---- L10, L11, L12
    [Fact]
    public void L10_a_space_typed_after_a_model_name_does_not_make_a_second_model()
    {
        var back = Read(With(New(), new Cell(DprSheets.Gdc, "C5", "SYN-M1 ")));
        Assert.Equal(["SYN-M1"], back.Rows.Select(r => r.Model).Distinct());
        Assert.True(DprReconcile.Compare(Month(), back).AllAgree);
    }

    [Fact]
    public void L11_counts_no_plant_can_have_are_named_and_stop_nothing()
    {
        var back = Read(With(New(), new Cell(DprSheets.Gdc, "G5", 2_000_000_000), new Cell(DprSheets.Gdc, "H5", 2_000_000_000), new Cell(Trends, "C46", 2_147_483_647), new Cell(Trends, "H46", 2_147_483_647)));
        Assert.Contains(back.Controls, c => c.Where == "GDC Stage!G5");
        Assert.False(DprReconcile.Compare(Month(), back).AllAgree);
        // the largest counts that are read, in every cell of two day blocks, stay inside the sums
        var full = new Xlsx.SheetBuilder(DprSheets.Gdc); full.Set(2, 3, "Production").Set(2, 4, "Warm-up"); for (var c = 5; c < 30; c++) full.Set(2, c, $"SYN-{c}"); full.Set(2, 30, "Rej. Qty");
        for (var r = 4; r < 82; r++) { full.Set(r, 0, r < 43 ? D1 : D2).Set(r, 2, $"SYN-M{r}"); for (var c = 3; c <= 30; c++) full.Set(r, c, 200_000); }
        var trends = new Xlsx.SheetBuilder(Trends).Set(39, 0, "Date").Set(39, 1, "GDC Production").Set(40, 0, D1).Set(40, 1, 5).Set(41, 0, D2).Set(41, 1, 5);
        _ = DprReconcile.Compare(Month(), Read(Xlsx.Write([trends, full]))).Verdict;
    }

    [Fact]
    public void L12_a_small_file_with_very_many_cells_is_refused()
    {
        using var ms = new MemoryStream(); ms.Write(Plant());
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, true))
        {
            zip.GetEntry("xl/worksheets/sheet1.xml")!.Delete(); using var w = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open());
            w.Write("<worksheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'><sheetData>");
            for (var r = 1; r <= 16_000; r++) { w.Write($"<row r='{r}'>"); for (var c = 0; c < 50; c++) w.Write($"<c r='{Xlsx.ColName(c)}{r}'><v>1</v></c>"); w.Write("</row>"); }
            w.Write("</sheetData></worksheet>");
        }
        Assert.Contains("filled cells", Refused(ms.ToArray()));
    }
}
