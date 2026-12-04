using System.IO.Compression;
using System.Text;
using Quality.Core.Analysis;
using Quality.Core.Register;

namespace Quality.Tests.Unit;

/// <summary>
/// Stage B3: the register beside the plant's sheets, on SYNTHETIC figures, models and defect names only. The DPR export is read
/// back by the same reader that reads the plant's workbook and agrees with itself figure by figure; a changed cell is found;
/// the export's numbers satisfy the morning dashboard's own reconciliation rules; the analysis bundle passes the publish checks.
/// </summary>
public sealed class RegisterSheetsTests
{
    private const int Gdc = 1, Cnc = 2;
    private static readonly DateOnly D1 = new(2031, 5, 1), D2 = new(2031, 5, 2), D5 = new(2031, 5, 5);
    private static int _n;

    /// <summary>A synthetic catalogue in the plant's layout: two casting defects (F, G), one MR defect (E) and SETTING (F), two
    /// CRAM defects (E, F), and the rework operations and causes of Detailed Rework Data.</summary>
    private static readonly IReadOnlyList<DefectOption> Options =
    [
        new(1, "GDC", RejectCategory.Casting, null, "SYN-CAST-A", 1, DprSheets.Gdc, "F", false, null),
        new(2, "GDC", RejectCategory.Casting, null, "SYN-CAST-B", 2, DprSheets.Gdc, "G", false, null),
        new(3, "MC", RejectCategory.MR, null, "SYN-MR-A", 3, DprSheets.Mr, "E", false, null),
        new(4, "MC", RejectCategory.Setting, null, "SETTING", 4, DprSheets.Mr, "F", false, null),
        new(5, "MC", RejectCategory.CRAM, null, "SYN-CRAM-A", 5, DprSheets.CramMc, "E", false, null),
        new(6, "MC", RejectCategory.CRAM, null, "SYN-CRAM-B", 6, DprSheets.CramMc, "F", false, null),
        new(7, "GDC", "ReworkOperation", "Welding", "Welding", 7, DprSheets.Rework, "D", false, null),
        new(8, "MC", "ReworkOperation", "BearingBore", "Bearing Bore U/S", 8, DprSheets.Rework, "G", false, null),
        new(9, "PT", "ReworkOperation", "Welding", "Welding", 9, DprSheets.Rework, "J", false, null),
        new(10, "PT", "ReworkOperation", "Runout", "Runout", 10, DprSheets.Rework, "L", false, null),
        new(11, "FI", "ReworkOperation", "Casting", "Casting Rework", 11, DprSheets.Rework, "O", false, null),
        new(12, "FI", "ReworkOperation", "Paint", "Paint Rework", 12, DprSheets.Rework, "AA", false, null),
        new(13, "FI", "ReworkCause", "Casting", "SYN-CAUSE-1", 13, DprSheets.Rework, "O", false, null),
        new(14, "FI", "ReworkCause", "Casting", "SYN-CAUSE-2", 14, DprSheets.Rework, "Q", false, null),
        new(15, "FI", "ReworkCause", "Paint", "SYN-PAINT-1", 15, DprSheets.Rework, "AA", false, null),
    ];
    private static readonly DprLayout Layout = DprLayout.FromOptions(Options);

    private static PostedFact F(string kind, int shop, DateOnly d, RegisterPayload p) => new(Guid.NewGuid(), kind, shop, d, "A", p, new DateTime(2031, 5, 1, 8, 0, 0, DateTimeKind.Utc).AddMinutes(_n++));
    private static PostedFact Prod(int shop, DateOnly d, int n, int model) => F(RegisterKinds.Production, shop, d, new RegisterPayload { MachineId = shop * 10, Produced = n, ModelId = model });
    private static PostedFact Rej(DateOnly d, string cat, int q, int model, string? defect = null, string? det = null) =>
        F(RegisterKinds.Rejection, cat is RejectCategory.MR or RejectCategory.Setting || det == Stages.Machining ? Cnc : Gdc, d,
            new RegisterPayload { MachineId = 10, Category = cat, Quantity = q, ModelId = model, Defect = defect, DetectionStage = det });
    private static PostedFact Rw(DateOnly d, string stage, string op, int n, string? cause = null) =>
        F(RegisterKinds.Rework, Cnc, d, new RegisterPayload { ReworkStage = stage, ReworkOperation = op, Operations = n, Defect = cause });
    private static string Model(int? id) => id switch { 1 => "SYN-MODEL-A", 2 => "SYN-MODEL-B", _ => RegisterDpr.NoModel };

    /// <summary>Two days: day 1 both models cast and machined with every kind of reject and rework; day 2 no casting (0 confirmed),
    /// machining only. Day 5 has entries but its shifts are still open: it is not exported.</summary>
    private static DprMonth Month()
    {
        List<PostedFact> f =
        [
            Prod(Gdc, D1, 100, 1), Prod(Gdc, D1, 60, 2), Prod(Cnc, D1, 80, 1), Prod(Cnc, D1, 50, 2),
            Rej(D1, RejectCategory.WarmUp, 3, 1), Rej(D1, RejectCategory.WarmUp, 1, 2),
            Rej(D1, RejectCategory.Casting, 2, 1, "SYN-CAST-A"), Rej(D1, RejectCategory.Casting, 1, 2, "SYN-CAST-B"),
            Rej(D1, RejectCategory.Setting, 2, 1), Rej(D1, RejectCategory.MR, 1, 1, "SYN-MR-A"),
            Rej(D1, RejectCategory.CRAM, 2, 1, "SYN-CRAM-A", Stages.Machining), Rej(D1, RejectCategory.CRAM, 1, 2, "SYN-CRAM-B", Stages.PreTreatment),
            Rej(D1, RejectCategory.CRAM, 1, 1, "SYN-CRAM-B", Stages.Final),
            Rw(D1, "PT", "Welding", 2), Rw(D1, "PT", "Runout", 1), Rw(D1, "GDC", "Welding", 1), Rw(D1, "FI", "Casting", 1, "SYN-CAUSE-2"), Rw(D1, "FI", "Paint", 3, "SYN-PAINT-1"),
            Prod(Gdc, D2, 0, 1), Prod(Cnc, D2, 20, 1), Rej(D2, RejectCategory.CRAM, 1, 1, "SYN-CRAM-A", Stages.Machining), Rw(D2, "MC", "BearingBore", 4),
            Prod(Gdc, D5, 70, 1),
        ];
        return RegisterDpr.Build("2031-05", f, new HashSet<DateOnly> { D1, D2 }, new HashSet<int> { Gdc }, new HashSet<int> { Cnc }, Model,
            new Dictionary<DateOnly, string> { [D5] = "shifts not final: GDC A: Open" });
    }

    private static DprMonth ReadBack(byte[] file) => DprWorkbook.Read(Xlsx.Read(new MemoryStream(file)), Layout);

    [Fact]
    public void The_register_month_has_the_DPR_figures_of_the_complete_days()
    {
        var m = Month();
        Assert.Equal([D1, D2], m.Days.Select(d => d.Date));
        var d1 = m.Days[0];
        Assert.Equal((160, 4, 3, 2), (d1.GdcProduction!.Value, d1.WarmUp!.Value, d1.CastingDefects!.Value, d1.MachineSetting!.Value));
        Assert.Equal(4 + 3 + 2, d1.Cr);                                   // CR = warm-up + casting defects + setting
        Assert.Equal((130, 1, 4), (d1.MachiningProduction!.Value, d1.Mr!.Value, d1.Cram!.Value));
        Assert.Equal(0, m.Days[1].GdcProduction);                         // no casting: a confirmed 0, not blank
        Assert.Contains(m.Notes, n => n.Contains("left out") && n.Contains("shifts not final"));
        var mr = m.Rows.Single(r => r.Date == D1 && r.Sheet == DprSheets.Mr && r.Model == "SYN-MODEL-A");
        Assert.Equal((82, 2), (mr.Processed!.Value, mr.Setting));         // received = net 80 + setting 2
    }

    [Fact]
    public void The_DPR_export_reads_back_through_the_plant_workbook_reader_and_agrees_on_every_figure()
    {
        var m = Month();
        var (file, notes, problems) = DprWorkbook.Write(m, Layout, "Synthetic test");
        Assert.Empty(problems);
        var back = ReadBack(file);
        Assert.Equal("2031-05", back.Month);
        Assert.Empty(back.Notes);
        Assert.Empty(back.Controls);
        var r = DprReconcile.Compare(m, back);
        Assert.True(r.AllAgree, string.Join("\n", r.Lines.Where(l => l.Status != "Agree").Select(l => $"{l.Date} {l.Figure}: {l.Register} vs {l.Sheet}")));
        Assert.True(r.Compared > 30);
        Assert.Equal([D1, D2], r.DaysCompared);
        Assert.Contains(r.Lines, l => l.Level == "Rework" && l.Figure.Contains("FI CASTING: SYN-CAUSE-2") && l.Register == 1 && l.Sheet == 1);
        Assert.Contains(r.Lines, l => l.Level == "Rework" && l.Figure.Contains("GDC WELDING") && l.Register == 1);
        Assert.Contains(r.Lines, l => l.Level == "Rework" && l.Figure.Contains("MC BEARINGBORE") && l.Register == 4);
    }

    [Fact]
    public void The_export_follows_the_morning_dashboard_layout_and_rules()
    {
        var book = Xlsx.Read(new MemoryStream(DprWorkbook.Write(Month(), Layout, "Synthetic test").File));
        var tr = book.Sheet(DprSheets.Trends);
        // Rej. Trends from row 41: B GDC production, C CR (setting included), G machining net of setting, H MR, K CRAM, R warm-up, S setting
        Assert.Equal(Xlsx.Serial(D1), (double)tr[40, 0]!);
        Assert.Equal([160d, 9d, 130d, 1d, 4d, 4d, 2d], new[] { 1, 2, 6, 7, 10, 17, 18 }.Select(c => (double)tr[40, c]!));
        Assert.Null(tr[44, 1]);                                           // day 5 not exported: its date only, every count blank
        Assert.Equal(Xlsx.Serial(D5), (double)tr[44, 0]!);
        var gdc = book.Sheet(DprSheets.Gdc);
        Assert.Equal(("Model", "Production", "Warm-up", "SYN-CAST-A", "Rej. Qty"), (gdc.Text(2, 2), gdc.Text(2, 3), gdc.Text(2, 4), gdc.Text(2, 5), gdc.Text(2, 30)));
        Assert.Equal(("SYN-MODEL-A", 100d, 3d, 2d, 5d), (gdc.Text(4, 2), (double)gdc[4, 3]!, (double)gdc[4, 4]!, (double)gdc[4, 5]!, (double)gdc[4, 30]!));   // Rej. Qty = defects + warm-up
        Assert.Equal("SYN-MODEL-A", gdc.Text(4 + 39, 2));                 // day 2 starts its own 39-row block
        var mr = book.Sheet(DprSheets.Mr);
        Assert.Equal(("Received", "SYN-MR-A", "SETTING", "Rej. Qty"), (mr.Text(2, 3), mr.Text(2, 4), mr.Text(2, 5), mr.Text(2, 6)));
        Assert.Equal((82d, 1d, 2d, 1d), ((double)mr[4, 3]!, (double)mr[4, 4]!, (double)mr[4, 5]!, (double)mr[4, 6]!));   // Rej. Qty leaves setting out
        var rw = book.Sheet(DprSheets.Rework);
        Assert.Equal(("RCM Welding", "Rework Qty", "Welding", "Casting Rework", "SYN-CAUSE-2"), (rw.Text(3, 3), rw.Text(4, 3), rw.Text(3, 9), rw.Text(3, 14), rw.Text(4, 16)));
        Assert.Equal((2d, 3d), ((double)rw[5, 9]!, (double)rw[36, 26]!));   // PT welding on day 1 (row 6); the month total in row 37
        // the dashboard's checks: CR = warm-up + casting defects + setting; net machining = received - setting; CRAM = the three CRAM sheets
        double Sum(string sheet, int col) => Enumerable.Range(4, 39 * 31).Sum(r => book.Sheet(sheet)[r, col] is double d ? d : 0);
        Assert.Equal((double)tr[40, 2]! + (double)tr[41, 2]!, Sum(DprSheets.Gdc, 30) + (double)tr[40, 18]!);
        Assert.Equal((double)tr[40, 6]! + (double)tr[41, 6]!, Sum(DprSheets.Mr, 3) - Sum(DprSheets.Mr, 5));
        Assert.Equal((double)tr[40, 10]! + (double)tr[41, 10]!, Sum(DprSheets.CramMc, 6) + Sum(DprSheets.Pt, 6) + Sum(DprSheets.Fi, 6));
        Assert.Contains(book.Sheet("Register export").Cells.Values.OfType<string>(), s => s.Contains("left out") && s.Contains("shifts not final"));
        // the dashboard check (tools/register/e2e/dashboard_upload.js) reads this synthetic export through the dashboard's own Upload sheets
        if (Environment.GetEnvironmentVariable("REGISTER_SYNTHETIC_EXPORT") is { Length: > 0 } outPath) File.WriteAllBytes(outPath, DprWorkbook.Write(Month(), Layout, "Synthetic test").File);
    }

    [Fact]
    public void A_changed_cell_in_the_plants_sheets_is_found_on_its_day_model_and_defect()
    {
        var m = Month();
        var file = DprWorkbook.Write(m, Layout, "Synthetic test").File;
        // the plant's sheet books 3 SYN-CAST-A on day 1 for SYN-MODEL-A where the register has 2 (and Rej. Qty follows)
        var edited = Patch(file, DprSheets.Gdc, ("F5", "3"), ("AE5", "6"));
        var r = DprReconcile.Compare(m, ReadBack(edited));
        Assert.False(r.AllAgree);
        Assert.Equal([D1], r.DaysWithDifferences);
        Assert.Contains(r.Lines, l => l.Status == "Differs" && l.Figure == "Casting defects (GDC Stage)" && l.Register == 3 && l.Sheet == 4);
        Assert.Contains(r.Lines, l => l.Status == "Differs" && l.Level == "Defect" && l.Figure.Contains("SYN-MODEL-A · SYN-CAST-A") && l.Register == 2 && l.Sheet == 3);
        Assert.Contains("do not agree", r.Verdict);
    }

    [Fact]
    public void A_cell_that_cannot_be_counted_is_named_and_a_file_that_is_not_a_workbook_is_refused()
    {
        var file = DprWorkbook.Write(Month(), Layout, "Synthetic test").File;
        var back = ReadBack(Patch(file, DprSheets.Gdc, ("G5", "\"two\""), ("H5", "=1+1")));
        Assert.Contains(back.Controls, c => c.Kind == DprControl.Unknown && c.Where == "GDC Stage!G5" && c.What.StartsWith("text \"two\""));
        Assert.Contains(back.Controls, c => c.Kind == DprControl.Unknown && c.Where == "GDC Stage!H5" && c.What.StartsWith("formula without a saved value"));
        Assert.False(DprReconcile.Compare(Month(), back).AllAgree);
        Assert.Throws<InvalidDataException>(() => Xlsx.Read(new MemoryStream(Encoding.UTF8.GetBytes("not a zip file"))));
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true)) z.CreateEntry("hello.txt");
        Assert.Throws<InvalidDataException>(() => Xlsx.Read(new MemoryStream(ms.ToArray())));
    }

    [Fact]
    public void A_sheet_that_unpacks_beyond_the_limit_is_not_read()
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            using (var w = new StreamWriter(z.CreateEntry("xl/workbook.xml").Open())) w.Write("<workbook/>");
            using var s = z.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.SmallestSize).Open();
            var zeros = new byte[1 << 20];
            for (var i = 0; i < 121; i++) s.Write(zeros);   // 121 MB of zeros, a few hundred KB packed
        }
        var e = Assert.Throws<InvalidDataException>(() => Xlsx.Read(new MemoryStream(ms.ToArray())));
        Assert.Contains("too large", e.Message);
    }

    [Fact]
    public void The_register_month_publishes_as_a_valid_analysis_dataset()
    {
        var b = RegisterAnalysis.Bundle(Month(), ["CNC", "GDC"], "Synthetic register");
        Assert.Empty(AnalysisValidator.Validate(b));
        Assert.Equal((new DateOnly(2031, 5, 1), new DateOnly(2031, 5, 31), D2), (b.PeriodFrom, b.PeriodTo, b.DataThrough));
        Assert.Equal(2, b.Register.Count);
        Assert.True(b.Register[1].NoCastingConfirmed);
        Assert.Equal(9, b.Register[0].CrRegister);
        Assert.Equal(160, b.Volumes.Where(v => v.Date == D1 && v.Basis == VolumeBases.Cast).Sum(v => v.Quantity));
        Assert.Equal(130, b.Volumes.Where(v => v.Date == D1 && v.Basis == VolumeBases.MachiningProcessed).Sum(v => v.Quantity));   // net of setting
        Assert.Equal(4, b.StageDefects.Where(s => s.Date == D1 && s.DefectClass == DefectClasses.WarmUp).Sum(s => s.Quantity));
        Assert.Equal(4, b.StageDefects.Where(s => s.DefectClass == DefectClasses.Cram && s.Date == D1).Sum(s => s.Quantity));   // 2 at machining, 1 PT, 1 final
        Assert.Equal(12, b.Rework.Sum(r => r.Operations));
    }

    [Fact]
    public void Cells_round_trip_through_the_xlsx_writer_and_reader()
    {
        var sh = new Xlsx.SheetBuilder("Sheet one").Set(0, 0, "text <&> \"quoted\"").Set(0, 1, 12.5).Set(1, 27, D1).Set(2, 2, true).Set(3, 3, " padded ");
        var book = Xlsx.Read(new MemoryStream(Xlsx.Write([sh])));
        var g = book.Sheet("Sheet one");
        Assert.Equal(("text <&> \"quoted\"", 12.5, Xlsx.Serial(D1), true, " padded "), ((string)g[0, 0]!, (double)g[0, 1]!, (double)g[1, 27]!, (bool)g[2, 2]!, (string)g[3, 3]!));
        Assert.Equal(D1, book.DateOf((double)g[1, 27]!));
        Assert.Equal(("AB", 27), (Xlsx.ColName(27), Xlsx.ColIndex("AB")));
        Assert.Equal(DprWorkbook.Write(Month(), Layout, "same").File, DprWorkbook.Write(Month(), Layout, "same").File);   // the same month gives the same bytes
    }

    // ------------------------------------------------------------------------------------------------ B4: Astra's B3 findings

    private static ReconSummary CompareWith(byte[] file) => DprReconcile.Compare(Month(), ReadBack(file));
    private static byte[] Export() => DprWorkbook.Write(Month(), Layout, "Synthetic test").File;

    /// <summary>B4 H1: a wrong or unreadable sheet control never gets the all-clear.</summary>
    [Fact]
    public void B4_H1_a_Rej_Qty_that_is_not_its_defects_fails_a_control_and_blocks_the_all_clear()
    {
        Assert.True(CompareWith(Export()).AllAgree);
        var r = CompareWith(Patch(Export(), DprSheets.Gdc, ("AE5", "91")));   // 5 (2 defects + 3 warm-up) typed as 91
        Assert.False(r.AllAgree);
        var c = Assert.Single(r.Controls);
        Assert.Equal((DprControl.Fails, "GDC Stage!AE5", "91", "5"), (c.Kind, c.Where, c.Recorded, c.Expected));
        Assert.Equal(0, r.Problems);                                          // every compared figure still agrees: only the control stops it
        Assert.Contains("workbook check", r.Verdict);
    }

    [Fact]
    public void B4_H1_a_formula_with_no_saved_value_a_misdated_row_and_quantities_with_no_model_are_controls()
    {
        var r = CompareWith(Patch(Export(), DprSheets.Gdc, ("D5", "=100"), ("A6", Xlsx.Serial(D2).ToString(System.Globalization.CultureInfo.InvariantCulture)), ("F7", "4")));
        Assert.False(r.AllAgree);
        Assert.Contains(r.Controls, c => c.Kind == DprControl.Unknown && c.Where == "GDC Stage!D5" && c.What.Contains("formula without a saved value"));
        Assert.Contains(r.Controls, c => c.Kind == DprControl.Fails && c.Where == "GDC Stage!A6" && c.Recorded == "2031-05-02" && c.Expected == "2031-05-01");
        Assert.Contains(r.Controls, c => c.Where == "GDC Stage!C7" && c.What.Contains("no model"));
    }

    [Fact]
    public void B4_H1_a_blank_recorded_CR_stays_blank_and_is_not_filled_in_from_the_other_cells()
    {
        // day 2: no casting (a confirmed 0), CR 0 in the register; the sheet's CR cell is blank
        var back = ReadBack(Patch(Export(), DprSheets.Trends, ("C42", "")));
        var d2 = back.Days.Single(d => d.Date == D2);
        Assert.Null(d2.Cr);
        Assert.Null(new DprDay(D2, 0, 0, null, 0, 20, 0, null, null, null, FromSheet: true).Cr);
        Assert.Equal(0, new DprDay(D2, 0, 0, null, 0, 20, 0, null, null, null).Cr);   // the register computes its own
        var r = DprReconcile.Compare(Month(), back);
        Assert.False(r.AllAgree);
        Assert.Contains(r.Lines, l => l.Date == D2 && l.Figure.StartsWith("CR") && l.Status == "Register only" && l.Register == 0);
    }

    [Fact]
    public void B4_H1_merged_cells_in_the_data_area_a_duplicate_cell_and_a_wrong_rework_total_are_controls()
    {
        var m = Month();
        var file = Export();
        var r = CompareWith(Patch(file, DprSheets.Rework, ("J37", "9")));      // PT welding total 2, typed 9
        Assert.Contains(r.Controls, c => c.Where == "Detailed Rework Data!J37" && c.Recorded == "9" && c.Expected == "2");
        // a workbook written with a merge over day 1's model cells, and one written with a header merge (fine)
        var sheets = new List<Xlsx.SheetBuilder>();
        var book = Xlsx.Read(new MemoryStream(file));
        foreach (var name in book.SheetNames)
        {
            var g = book.Sheet(name); var sb = new Xlsx.SheetBuilder(name);
            foreach (var (k, v) in g.Cells) sb.Set(k.Row, k.Col, v);
            if (name == DprSheets.Gdc) { sb.Merges.Add("A1:E2"); sb.Merges.Add("C5:C6"); }
            sheets.Add(sb);
        }
        var merged = DprReconcile.Compare(m, ReadBack(Xlsx.Write(sheets)));
        var c = Assert.Single(merged.Controls);
        Assert.Equal("GDC Stage!C5:C6", c.Where);
        Assert.Contains("merged", c.What);
    }

    /// <summary>B4 H2: every date of the month is accounted for; a missing day is a difference, not silence.</summary>
    [Fact]
    public void B4_H2_a_day_missing_from_the_sheet_is_compared_against_blanks_and_named_in_the_coverage()
    {
        var back = ReadBack(Export());
        var noD2 = back with { Days = back.Days.Where(d => d.Date != D2).ToList(), Rows = back.Rows.Where(x => x.Date != D2).ToList(), Rework = back.Rework.Where(x => x.Date != D2).ToList() };
        var r = DprReconcile.Compare(Month(), noD2);
        Assert.False(r.AllAgree);
        Assert.Contains(D2, r.DaysWithDifferences);
        Assert.Contains(r.Lines, l => l.Date == D2 && l.Figure == "Machining production (net of setting)" && l.Status == "Register only" && l.Register == 20);
        Assert.Equal(31, r.Coverage.Count);
        Assert.Equal(ReconDay.RegisterOnly, r.Coverage.Single(c => c.Date == D2).Coverage);
        Assert.Equal(ReconDay.Compared, r.Coverage.Single(c => c.Date == D1).Coverage);
        Assert.Equal(DprDayState.Open, r.Coverage.Single(c => c.Date == D5).Coverage);
        Assert.Equal(ReconDay.Neither, r.Coverage.Single(c => c.Date == new DateOnly(2031, 5, 3)).Coverage);
    }

    [Fact]
    public void B4_H2_a_day_the_register_has_no_entries_for_but_the_sheet_has_is_a_sheet_only_difference()
    {
        var back = ReadBack(Export());
        var d3 = new DateOnly(2031, 5, 3);
        var extra = back with { Days = [.. back.Days, new DprDay(d3, 40, 1, null, 0, null, null, null, null, null, CrRecorded: 1, FromSheet: true)] };
        var r = DprReconcile.Compare(Month(), extra);
        Assert.Equal(ReconDay.SheetOnly, r.Coverage.Single(c => c.Date == d3).Coverage);
        Assert.Contains(r.Lines, l => l.Date == d3 && l.Figure == "GDC production" && l.Status == "Sheet only" && l.Sheet == 40);
        Assert.DoesNotContain(r.Lines, l => l.Date == d3 && l.Figure == "Machine setting");   // a 0 on the sheet for a day with nothing in the register
        Assert.False(r.AllAgree);
    }

    [Fact]
    public void B4_H2_an_interim_result_is_never_a_complete_monthly_reconciliation()
    {
        var back = ReadBack(Export());
        var interim = DprReconcile.Compare(Month(), back);
        Assert.True(interim.AllAgree);
        Assert.False(interim.MonthComplete);                                  // 5 May is still open in the register
        Assert.Equal([D5], interim.DaysNotFinal);
        Assert.Equal("Interim: monthly reconciliation incomplete", interim.Status);
        Assert.Contains("Interim result: monthly reconciliation incomplete, 1 date not final in the register (5 May)", interim.Verdict);
        var m = Month();
        var states = m.DayStates.ToDictionary(x => x.Key, x => x.Value); states[D5] = DprDayState.NoEntries;
        var complete = DprReconcile.Compare(m with { DayStates = states }, back);
        Assert.True(complete.MonthComplete);
        Assert.Equal("Monthly reconciliation complete: agrees", complete.Status);
        Assert.Contains("Every date of the month is accounted for", complete.Verdict);
    }

    /// <summary>B4 H3: compact shared strings (as Excel saves them) are read in order, with rich text, empty and phonetic runs.</summary>
    [Fact]
    public void B4_H3_shared_strings_in_compact_XML_read_the_same_as_inline_strings()
    {
        var inline = Xlsx.Write([new Xlsx.SheetBuilder("S").Set(0, 0, "first").Set(0, 1, "second").Set(1, 0, " third ").Set(1, 1, "first")]);
        var shared = Xlsx.Write([new Xlsx.SheetBuilder("S").Set(0, 0, "first").Set(0, 1, "second").Set(1, 0, " third ").Set(1, 1, "first")], sharedStrings: true);
        Assert.Contains("xl/sharedStrings.xml", new ZipArchive(new MemoryStream(shared)).Entries.Select(e => e.FullName));
        var a = Xlsx.Read(new MemoryStream(inline)).Sheet("S"); var b = Xlsx.Read(new MemoryStream(shared)).Sheet("S");
        Assert.Equal(a.Cells.OrderBy(x => x.Key).Select(x => x.Value), b.Cells.OrderBy(x => x.Key).Select(x => x.Value));
        // hand-written compact parts: plain, rich text (two runs), empty, phonetic run (skipped), then a plain one after them
        const string sst = "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><si><t>A1</t></si><si><r><t>B</t></r><r><t>2</t></r></si><si/><si><t/></si>"
            + "<si><t>C3</t><rPh sb=\"0\" eb=\"1\"><t>x</t></rPh></si><si><t>D4</t></si></sst>";
        var cells = string.Join("", Enumerable.Range(0, 6).Select(i => $"<c r=\"{Xlsx.ColName(i)}1\" t=\"s\"><v>{i}</v></c>"));
        var file = Swap(shared, ("xl/sharedStrings.xml", sst), ("xl/worksheets/sheet1.xml",
            $"<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\">{cells}</row><row r=\"2\"><c r=\"A2\" t=\"inlineStr\"><is><r><t>in</t></r><r><t>line</t></r></is></c><c r=\"B2\"><v>7</v></c></row></sheetData></worksheet>"));
        var g = Xlsx.Read(new MemoryStream(file)).Sheet("S");
        Assert.Equal(["A1", "B2", "", "", "C3", "D4"], Enumerable.Range(0, 6).Select(c => (string)g[0, c]!));
        Assert.Equal(("inline", 7d), ((string)g[1, 0]!, (double)g[1, 1]!));
        // the whole DPR export written with shared strings reconciles exactly as the inline one
        var r = DprReconcile.Compare(Month(), ReadBack(DprWorkbook.Write(Month(), Layout, "Synthetic test", sharedStrings: true).File));
        Assert.True(r.AllAgree, string.Join("; ", r.Controls.Select(c => c.Where + " " + c.What)));
        Assert.Equal(CompareWith(Export()).Compared, r.Compared);
    }

    /// <summary>B4 H4: the export is on the morning screen's rate basis and shows what was left out.</summary>
    [Fact]
    public void B4_H4_rejects_left_out_of_the_rate_are_shown_in_their_own_column_and_named()
    {
        var m = Month() with { LeftOut = new Dictionary<DateOnly, int> { [D1] = 6 } };
        var (file, notes, _) = DprWorkbook.Write(m, Layout, "Synthetic test");
        var tr = Xlsx.Read(new MemoryStream(file)).Sheet(DprSheets.Trends);
        Assert.Equal((6d, "Rejects left out of the rate (no production count)"), ((double)tr[40, DprLayout.TLeftOut]!, tr.Text(39, DprLayout.TLeftOut)));
        Assert.Null(tr[41, DprLayout.TLeftOut]);
        Assert.Contains(notes, n => n.StartsWith("6 rejects are booked but left out of the rejection rate"));
        Assert.True(DprReconcile.Compare(Month(), ReadBack(file)).AllAgree);   // the extra column is not a figure of the sheets
    }

    /// <summary>B4 H8 and M5: a workbook that cannot hold every row is refused, never shortened.</summary>
    [Fact]
    public void B4_H8_an_export_that_cannot_represent_every_row_lists_its_problems()
    {
        Assert.Empty(DprWorkbook.Write(Month(), Layout, "x").Problems);
        var many = Month() with { Rows = [.. Month().Rows, .. Enumerable.Range(0, 40).Select(i => new DprStageRow(D1, DprSheets.Fi, $"SYN-MODEL-{i:00}", null, 0, new Dictionary<string, int> { ["SYN-CRAM-A"] = 1 }, 0))] };
        Assert.Contains(DprWorkbook.Write(many, Layout, "x").Problems, p => p.StartsWith("FI, 1 May: more than 39 models"));
        var noSetting = DprLayout.FromOptions(Options.Where(o => o.Category != RejectCategory.Setting).ToList());
        Assert.Contains(DprWorkbook.Write(Month(), noSetting, "x").Problems, p => p.Contains("no SETTING column"));
        var crowded = Month() with { Rows = [.. Month().Rows, new DprStageRow(D1, DprSheets.Gdc, "SYN-MODEL-A", null, 0, Enumerable.Range(0, 30).ToDictionary(i => $"SYN-RETIRED-{i:00}", _ => 1), 0)] };
        Assert.Contains(DprWorkbook.Write(crowded, Layout, "x").Problems, p => p.StartsWith("GDC Stage: no free defect column"));
        var noCause = Month() with { Rework = [.. Month().Rework, new DprReworkRow(D2, "FI", "Casting", null, 2)] };
        Assert.Contains(DprWorkbook.Write(noCause, Layout, "x").Problems, p => p.Contains("2 FI Casting rework operations with no cause"));
    }

    [Fact]
    public void B4_M5_the_RCM_welding_the_dashboard_leaves_out_is_named_beside_the_export()
    {
        Assert.Contains(DprWorkbook.Write(Month(), Layout, "x").Notes, n => n.StartsWith("RCM welding at the casting shop: 1 operation this month") && n.Contains("question 13"));
    }

    /// <summary>B4 M1: two names on one side that compare as the same are ambiguous, not silently added together.</summary>
    [Fact]
    public void B4_M1_names_that_differ_only_by_quotes_case_or_spaces_on_one_side_are_flagged_as_ambiguous()
    {
        var back = ReadBack(Export());
        var twin = back.Rows.First(x => x.Sheet == DprSheets.Gdc && x.Date == D1);
        var sheet = back with { Rows = [.. back.Rows, twin with { Model = "SYN-MODEL-'A'", Defects = new Dictionary<string, int>(), WarmUp = 0, Processed = 1 }] };
        var r = DprReconcile.Compare(Month(), sheet);
        Assert.False(r.AllAgree);
        Assert.Contains(r.Controls, c => c.Kind == DprControl.Ambiguous && c.Where == "Workbook" && c.What.Contains("\"SYN-MODEL-'A'\"") && c.What.Contains("\"SYN-MODEL-A\""));
        // the reader keeps the quotes as typed, so the two names stay two names until the check
        var typed = ReadBack(Patch(Export(), DprSheets.Gdc, ("C6", "\"SYN-MODEL-'B'\"")));
        Assert.Contains(typed.Rows, x => x.Model == "SYN-MODEL-'B'");
        // across the two sides a difference in case only is matched (as the dashboard reads), and named in the notes
        var cased = back with { Rows = back.Rows.Select(x => x.Model == "SYN-MODEL-B" ? x with { Model = "syn-model-b" } : x).ToList() };
        var rc = DprReconcile.Compare(Month(), cased);
        Assert.True(rc.AllAgree);
        Assert.Contains(rc.Notes, n => n.Contains("\"syn-model-b\" in the workbook is matched with \"SYN-MODEL-B\""));
    }

    /// <summary>Replaces whole parts of a workbook.</summary>
    private static byte[] Swap(byte[] file, params (string Path, string Xml)[] parts)
    {
        using var ms = new MemoryStream(); ms.Write(file);
        using (var z = new ZipArchive(ms, ZipArchiveMode.Update, true))
            foreach (var (path, xml) in parts)
            {
                z.GetEntry(path)?.Delete();
                using var w = new StreamWriter(z.CreateEntry(path).Open(), new UTF8Encoding(false));
                w.Write(xml);
            }
        return ms.ToArray();
    }

    /// <summary>Replaces cells of one sheet in an exported workbook (a number, "quoted" text, or =formula with no saved value).</summary>
    private static byte[] Patch(byte[] file, string sheet, params (string Ref, string Value)[] cells)
    {
        var book = Xlsx.Read(new MemoryStream(file));
        var idx = book.SheetNames.ToList().IndexOf(sheet) + 1;
        using var ms = new MemoryStream(); ms.Write(file);
        using (var z = new ZipArchive(ms, ZipArchiveMode.Update, true))
        {
            var e = z.GetEntry($"xl/worksheets/sheet{idx}.xml")!;
            string xml; using (var r = new StreamReader(e.Open())) xml = r.ReadToEnd();
            foreach (var (cref, v) in cells)
            {
                var row = int.Parse(new string(cref.SkipWhile(char.IsLetter).ToArray()));
                var cell = v == "" ? "" : v.StartsWith('"') ? $"<c r=\"{cref}\" t=\"inlineStr\"><is><t>{v.Trim('"')}</t></is></c>" : v.StartsWith('=') ? $"<c r=\"{cref}\"><f>{v[1..]}</f></c>" : $"<c r=\"{cref}\"><v>{v}</v></c>";
                var existing = System.Text.RegularExpressions.Regex.Match(xml, $"<c r=\"{cref}\"[^>]*?(/>|>.*?</c>)");
                if (existing.Success) xml = xml.Remove(existing.Index, existing.Length).Insert(existing.Index, cell);
                else
                {
                    var rowTag = System.Text.RegularExpressions.Regex.Match(xml, $"<row r=\"{row}\"[^>]*>");
                    if (rowTag.Success) xml = xml.Insert(rowTag.Index + rowTag.Length, cell);   // cells out of column order are fine for the reader
                    else xml = xml.Replace("</sheetData>", $"<row r=\"{row}\">{cell}</row></sheetData>");   // rows out of order too
                }
            }
            e.Delete();
            using var w = new StreamWriter(z.CreateEntry($"xl/worksheets/sheet{idx}.xml").Open(), new UTF8Encoding(false));
            w.Write(xml);
        }
        return ms.ToArray();
    }
}
