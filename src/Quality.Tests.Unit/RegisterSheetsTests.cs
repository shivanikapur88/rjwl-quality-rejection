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

    [Theory]
    [InlineData(null, 0)]
    [InlineData("PT", 1)]
    [InlineData("PT", 2)]
    [InlineData("FI", 1)]
    [InlineData("FI", 2)]
    public void Worked_wheel_trace_reaches_only_the_selected_DPR_cells(string? stage, int day)
    {
        // All rows below represent approved facts. The first observation and FI reinspection
        // are evidence for one wheel; neither contributes a second loss.
        var facts = new List<PostedFact> { Prod(Gdc, D1, 100, 1), Prod(Cnc, D1, 100, 1),
            Prod(Gdc, D2, 100, 1), Prod(Cnc, D2, 100, 1), Rw(D1, "PT", "Welding", 1), Rw(D1, "PT", "Welding", 1) };
        if (stage != null) facts.Add(Rej(day == 1 ? D1 : D2, RejectCategory.CRAM, 1, 1, "SYN-CRAM-A",
            stage == "PT" ? Stages.PreTreatment : Stages.Final));
        var month = RegisterDpr.Build("2031-05", facts, new HashSet<DateOnly> { D1, D2 },
            new HashSet<int> { Gdc }, new HashSet<int> { Cnc }, Model, new Dictionary<DateOnly, string>());
        var export = DprWorkbook.Write(month, Layout, "Synthetic W-201");
        Assert.Empty(export.Problems);
        var book = Xlsx.Read(new MemoryStream(export.File));
        var trends = book.Sheet(DprSheets.Trends);
        for (int d = 1; d <= 2; d++)
        {
            var loss = day == d ? 1d : 0d;
            Assert.Equal(100d, trends[39 + d, 1]);
            Assert.Equal(100d, trends[39 + d, 6]);
            Assert.Equal(0d, trends[39 + d, 2]);
            Assert.Equal(0d, trends[39 + d, 7]);
            Assert.Equal(loss, trends[39 + d, 10]);
            foreach (var sheet in new[] { DprSheets.Pt, DprSheets.Fi, DprSheets.CramMc })
            {
                var r = 4 + 39 * (d - 1);
                double expected = sheet == stage ? loss : 0d;
                Assert.Equal(expected, Convert.ToDouble(book.Sheet(sheet)[r, 4]));
                Assert.Equal(expected, Convert.ToDouble(book.Sheet(sheet)[r, 6]));
            }
        }
        Assert.Equal(2d, book.Sheet(DprSheets.Rework)[5, 9]);
        Assert.Equal(2d, book.Sheet(DprSheets.Rework)[36, 9]);
        if (Environment.GetEnvironmentVariable("REGISTER_WORKED_EXPORT_DIR") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, (stage ?? "accepted") + day + ".xlsx"), export.File);
        }
    }

    [Fact]
    public void R103_Wide_production_roundtrips_through_DPR()
    {
        const long units = 21476L * 99999;
        var month = Month();
        var wide = month with { Days = month.Days.Select(d => d with { GdcProduction = units, MachiningProduction = units }).ToList(),
            Rows = month.Rows.Select(r => r.Processed != null ? r with { Processed = units } : r).ToList() };
        var parsed = ReadBack(DprWorkbook.Write(wide, Layout, "Synthetic wide totals").File);
        Assert.Contains(parsed.Days, d => d.GdcProduction == units && d.MachiningProduction == units);
        Assert.Contains(parsed.Rows, r => r.Processed == units);
    }

    private static DprMonth ReadBack(byte[] file) => DprWorkbook.Read(Xlsx.Read(new MemoryStream(file)), Layout);

    [Fact]
    public void The_register_month_has_the_DPR_figures_of_the_complete_days()
    {
        var m = Month();
        Assert.Equal([D1, D2], m.Days.Select(d => d.Date));
        var d1 = m.Days[0];
        // R59 revised (plant rule): setting adds 0 to rejection; its usage (2 wheels) is kept apart
        Assert.Equal((160, 4, 3, 0, 2), (d1.GdcProduction!.Value, d1.WarmUp!.Value, d1.CastingDefects!.Value, d1.MachineSetting!.Value, d1.SettingUsage!.Value));
        Assert.Equal(4 + 3, d1.Cr);                                       // CR = warm-up + casting defects
        Assert.Equal((130, 1, 4), (d1.MachiningProduction!.Value, d1.Mr!.Value, d1.Cram!.Value));
        Assert.Equal(0, m.Days[1].GdcProduction);                         // no casting: a confirmed 0, not blank
        Assert.Contains(m.Notes, n => n.Contains("left out") && n.Contains("shifts not final"));
        var mr = m.Rows.Single(r => r.Date == D1 && r.Sheet == DprSheets.Mr && r.Model == "SYN-MODEL-A");
        Assert.Equal((80, 0, 2), (mr.Processed!.Value, mr.Setting, mr.SettingUsage));   // received = net 80; setting 0, usage 2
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
        // Rej. Trends from row 41: B GDC production, C CR, G machining (net), H MR, K CRAM, R warm-up, S machine setting (0: adds 0)
        Assert.Equal(Xlsx.Serial(D1), (double)tr[40, 0]!);
        Assert.Equal([160d, 7d, 130d, 1d, 4d, 4d, 0d], new[] { 1, 2, 6, 7, 10, 17, 18 }.Select(c => (double)tr[40, c]!));
        Assert.Null(tr[44, 1]);                                           // day 5 not exported: its date only, every count blank
        Assert.Equal(Xlsx.Serial(D5), (double)tr[44, 0]!);
        var gdc = book.Sheet(DprSheets.Gdc);
        Assert.Equal(("Model", "Production", "Warm-up", "SYN-CAST-A", "Rej. Qty"), (gdc.Text(2, 2), gdc.Text(2, 3), gdc.Text(2, 4), gdc.Text(2, 5), gdc.Text(2, 30)));
        Assert.Equal(("SYN-MODEL-A", 100d, 3d, 2d, 5d), (gdc.Text(4, 2), (double)gdc[4, 3]!, (double)gdc[4, 4]!, (double)gdc[4, 5]!, (double)gdc[4, 30]!));   // Rej. Qty = defects + warm-up
        Assert.Equal("SYN-MODEL-A", gdc.Text(4 + 39, 2));                 // day 2 starts its own 39-row block
        var mr = book.Sheet(DprSheets.Mr);
        Assert.Equal(("Received", "SYN-MR-A", "SETTING", "Rej. Qty"), (mr.Text(2, 3), mr.Text(2, 4), mr.Text(2, 5), mr.Text(2, 6)));
        Assert.Equal((80d, 1d, null, 1d), ((double)mr[4, 3]!, (double)mr[4, 4]!, mr[4, 5], (double)mr[4, 6]!));   // SETTING blank: setting adds 0
        // the usage is on its own sheet, which the dashboard does not read
        var su = book.Sheet(DprWorkbook.SettingUsageSheet);
        Assert.Equal(("Wheels used for setting", "SYN-MODEL-A", 2d), (su.Text(2, 2), su.Text(3, 1), (double)su[3, 2]!));
        Assert.Contains(book.Sheet("Register export").Cells.Values.OfType<string>(), s => s.Contains("Machine setting usage: 2 wheels"));
        var rw = book.Sheet(DprSheets.Rework);
        Assert.Equal(("RCM Welding", "Rework Qty", "Welding", "Casting Rework", "SYN-CAUSE-2"), (rw.Text(3, 3), rw.Text(4, 3), rw.Text(3, 9), rw.Text(3, 14), rw.Text(4, 16)));
        Assert.Equal((2d, 3d), ((double)rw[5, 9]!, (double)rw[36, 26]!));   // PT welding on day 1 (row 6); the month total in row 37
        // the dashboard's checks: CR = warm-up + casting defects + setting (0); net machining = received - setting (0); CRAM = the three CRAM sheets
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
        Assert.Equal(7, b.Register[0].CrRegister);   // setting adds 0
        Assert.DoesNotContain(b.StageDefects, s => s.DefectClass == DefectClasses.MachineSetting);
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

    // ------------------------------------------------------------------------------------------------ B5: Astra's B4 findings

    private static byte[] WithMerges(byte[] file, string sheet, params string[] merges)
    {
        var sheets = new List<Xlsx.SheetBuilder>();
        var book = Xlsx.Read(new MemoryStream(file));
        foreach (var name in book.SheetNames)
        {
            var g = book.Sheet(name); var sb = new Xlsx.SheetBuilder(name);
            foreach (var (k, v) in g.Cells) sb.Set(k.Row, k.Col, v);
            if (name == sheet) sb.Merges.AddRange(merges);
            sheets.Add(sb);
        }
        return Xlsx.Write(sheets);
    }

    /// <summary>B5 (Astra H4): rework under a heading the register does not record is named, not dropped; a category's closing
    /// Rework Qty and an overall total must add up; percentage columns are calculated and not read.</summary>
    [Fact]
    public void B5_H4_every_rework_column_is_accounted_for()
    {
        // an unknown operation with 23 operations on day 1 and a matching month total
        var unknown = CompareWith(Patch(Export(), DprSheets.Rework, ("BA4", "\"SYN-OTHER-OP\""), ("BA5", "\"Qty\""), ("BA6", "23"), ("BA37", "23")));
        Assert.False(unknown.AllAgree);
        Assert.Contains(unknown.Controls, c => c.Kind == DprControl.Unknown && c.Where == "Detailed Rework Data!BA6" && c.Recorded == "23" && c.What.Contains("SYN-OTHER-OP"));
        Assert.Contains(unknown.Controls, c => c.Where == "Detailed Rework Data!BA37");
        // permitted calculated columns: Paint Rework's closing Rework Qty (3 on day 1), a %, and an overall total without RCM welding
        // (day 1: PT welding 2 + runout 1 + casting 1 + paint 3 = 7; with RCM welding 8; day 2: bearing bore 4; month 11 or 12)
        var calc = Patch(Export(), DprSheets.Rework, ("AB5", "\"Rework Qty\""), ("AB6", "3"), ("AB37", "3"), ("AC5", "\"%\""), ("AC6", "37.5"),
            ("AD4", "\"Overall RW Qty\""), ("AD6", "7"), ("AD7", "4"), ("AD37", "12"));
        var ok = CompareWith(calc);
        Assert.True(ok.AllAgree, string.Join("; ", ok.Controls.Select(c => c.Where + " " + c.What)));
        var wrong = CompareWith(Patch(calc, DprSheets.Rework, ("AB6", "4"), ("AD7", "5")));
        Assert.Contains(wrong.Controls, c => c.Where == "Detailed Rework Data!AB6" && c.Recorded == "4" && c.Expected == "3" && c.What.Contains("not the sum of its causes"));
        Assert.Contains(wrong.Controls, c => c.Where == "Detailed Rework Data!AD7" && c.Recorded == "5" && c.Expected == "4");
        Assert.Equal(2, wrong.Controls.Count);
    }

    /// <summary>B5 (Astra H4): a model row below the last day block is named; a labelled total row must be the month's sum; a
    /// "Rej. %" column right of Rej. Qty is calculated, an unheaded number there is named.</summary>
    [Fact]
    public void B5_H4_stage_rows_below_the_blocks_and_columns_right_of_Rej_Qty_are_accounted_for()
    {
        // May: 31 blocks of 39 rows from row 5, so the last block ends on row 1213
        var r = CompareWith(Patch(Export(), DprSheets.Gdc, ("C1215", "\"SYN-MODEL-A\""), ("D1215", "50"), ("F1215", "2"), ("AE1215", "2"),
            ("C1216", "\"Total\""), ("D1216", "160"), ("F1216", "999"), ("AF3", "\"Rej. %\""), ("AF5", "3.1"), ("AG5", "7")));
        Assert.False(r.AllAgree);
        Assert.Contains(r.Controls, c => c.Kind == DprControl.Fails && c.Where == "GDC Stage!D1215" && c.What.Contains("SYN-MODEL-A") && c.What.Contains("below the last day block"));
        Assert.Contains(r.Controls, c => c.Where == "GDC Stage!F1216" && c.Recorded == "999" && c.Expected == "2");
        Assert.DoesNotContain(r.Controls, c => c.Where == "GDC Stage!D1216");   // the total production agrees
        Assert.DoesNotContain(r.Controls, c => c.Where.StartsWith("GDC Stage!AF"));
        Assert.Contains(r.Controls, c => c.Kind == DprControl.Unknown && c.Where == "GDC Stage!AG5" && c.Recorded == "7");
        Assert.Equal(3, r.Controls.Count);
    }

    /// <summary>B5 (Astra H4, M3): a labelled Rej. Trends total that conflicts with the days fails; an average row is calculated; a
    /// number in the date cell that is not a date is named, in Rej. Trends and in a stage sheet.</summary>
    [Fact]
    public void B5_H4_M3_Rej_Trends_footers_and_numeric_dates_are_checked()
    {
        // days are rows 41-71; GDC production 160 + 0, CR 7 + 0 (setting adds 0)
        var r = CompareWith(Patch(Export(), DprSheets.Trends, ("A73", "\"Total\""), ("B73", "999"), ("C73", "7"), ("A74", "\"Avg\""), ("B74", "80"), ("A75", "3"), ("B75", "5")));
        Assert.Contains(r.Controls, c => c.Kind == DprControl.Fails && c.Where == "Rej. Trends!B73" && c.Recorded == "999" && c.Expected == "160");
        Assert.DoesNotContain(r.Controls, c => c.Where is "Rej. Trends!C73" or "Rej. Trends!B74");
        Assert.Contains(r.Controls, c => c.Kind == DprControl.Unknown && c.Where == "Rej. Trends!B75" && c.What.Contains("holds 3, which is not a date"));
        Assert.Equal(2, r.Controls.Count);
        var stage = CompareWith(Patch(Export(), DprSheets.Gdc, ("A5", "3")));
        var c = Assert.Single(stage.Controls);
        Assert.Equal((DprControl.Unknown, "GDC Stage!A5", "3"), (c.Kind, c.Where, c.Recorded));
        Assert.False(stage.AllAgree);
    }

    /// <summary>B5 (Astra M2): a merge beside the data (notes, AZ44:BA44) is not a control; one over a counted cell is.</summary>
    [Fact]
    public void B5_M2_only_merges_over_counted_cells_are_controls()
    {
        Assert.True(CompareWith(WithMerges(Export(), DprSheets.Trends, "AZ44:BA44")).AllAgree);
        var c = Assert.Single(CompareWith(WithMerges(Export(), DprSheets.Trends, "B44:C44")).Controls);
        Assert.Equal("Rej. Trends!B44:C44", c.Where);
        Assert.True(CompareWith(WithMerges(Export(), DprSheets.Gdc, "AH10:AJ12")).AllAgree);
    }

    /// <summary>B6 (Astra H4): a control cell that is populated but cannot be read (text "999", a formula with no saved value, an
    /// Excel error) is a failed check, not skipped; a number typed as text right of Rej. Qty is named; a remark and a calculated
    /// column's error are not figures.</summary>
    [Fact]
    public void B6_H4_unreadable_control_cells_and_text_figures_withhold_the_all_clear()
    {
        var calc = Patch(Export(), DprSheets.Rework, ("AD4", "\"Overall RW Qty\""), ("AD6", "7"), ("AD7", "4"), ("AD37", "12"));
        Assert.True(CompareWith(calc).AllAgree);
        foreach (var bad in new[] { "\"999\"", "=SUM(C6:AA6)", "#VALUE!" })
        {
            var r = CompareWith(Patch(calc, DprSheets.Rework, ("AD6", bad)));
            Assert.False(r.AllAgree, bad);
            var c = Assert.Single(r.Controls);
            Assert.Equal((DprControl.Unknown, "Detailed Rework Data!AD6"), (c.Kind, c.Where));
        }
        var cat = CompareWith(Patch(Export(), DprSheets.Rework, ("AB5", "\"Rework Qty\""), ("AB6", "\"3\"")));
        Assert.Equal("Detailed Rework Data!AB6", Assert.Single(cat.Controls).Where);
        // GDC Stage: a text "23" right of Rej. Qty is a figure; a remark is not; a "Rej. %" column's #DIV/0! is calculated
        var stage = CompareWith(Patch(Export(), DprSheets.Gdc, ("AF5", "\"23\""), ("AG3", "\"Remarks\""), ("AG5", "\"die changed\""), ("AH3", "\"Rej. %\""), ("AH5", "#DIV/0!")));
        var s = Assert.Single(stage.Controls);
        Assert.Equal((DprControl.Unknown, "GDC Stage!AF5"), (s.Kind, s.Where));
        Assert.Contains("(text)", s.Recorded);
        Assert.False(stage.AllAgree);
    }

    /// <summary>B6 (Astra H5): figures just outside the reader's columns and rows are named with their first cell: GDC Stage BI5
    /// (the first column beyond the reader's 60), Detailed Rework Data D38 (below the month total row) and a Rej. Trends total on
    /// row 603 (beyond the old 600-row limit) that conflicts with the days.</summary>
    [Fact]
    public void B6_H5_figures_just_outside_the_read_area_are_named()
    {
        var right = CompareWith(Patch(Export(), DprSheets.Gdc, ("BI5", "23")));
        var c1 = Assert.Single(right.Controls);
        Assert.Equal("GDC Stage!BI5", c1.Where);
        Assert.Contains("beyond the columns the register reads", c1.What);
        var below = CompareWith(Patch(Export(), DprSheets.Rework, ("D38", "23")));
        var c2 = Assert.Single(below.Controls);
        Assert.Equal("Detailed Rework Data!D38", c2.Where);
        Assert.Contains("below the month total row (row 38)", c2.What);
        var far = CompareWith(Patch(Export(), DprSheets.Trends, ("A603", "\"Total\""), ("B603", "999")));
        var c3 = Assert.Single(far.Controls);
        Assert.Equal(("Rej. Trends!B603", "999", "160"), (c3.Where, c3.Recorded, c3.Expected));
        // a percentage row below the rework total is calculated
        Assert.True(CompareWith(Patch(Export(), DprSheets.Rework, ("B38", "\"Rework %\""), ("D38", "0.4"))).AllAgree);
        foreach (var r in new[] { right, below, far }) Assert.False(r.AllAgree);
    }

    /// <summary>B6 (Astra M2): a footer is classified by its own label cell. A "Late adjustment" row with a note "see target"
    /// elsewhere on the row is not exempt; a percentage-formatted "Total rejection %" row is calculated, not a quantity total.</summary>
    [Fact]
    public void B6_M2_footer_labels_are_read_from_their_label_cell()
    {
        var late = CompareWith(Patch(Export(), DprSheets.Trends, ("A73", "\"Late adjustment\""), ("B73", "22"), ("M73", "\"see target\"")));
        var c = Assert.Single(late.Controls);
        Assert.Equal(("Rej. Trends!B73", "22"), (c.Where, c.Recorded));
        Assert.Contains("Late adjustment", c.What);
        var pct = CompareWith(Patch(Export(), DprSheets.Trends, ("A73", "\"Total rejection %\""), ("C73", "0.0562")));
        Assert.True(pct.AllAgree, string.Join("; ", pct.Controls.Select(x => x.Where + " " + x.What)));
        var total = CompareWith(Patch(Export(), DprSheets.Trends, ("A73", "\"Grand Total\""), ("B73", "160"), ("C73", "7")));
        Assert.True(total.AllAgree, string.Join("; ", total.Controls.Select(x => x.Where + " " + x.What)));
        // a note in the label cell is not a recognised label: its figure is named
        Assert.Single(CompareWith(Patch(Export(), DprSheets.Trends, ("A73", "\"see target\""), ("B73", "22"))).Controls);
    }

    /// <summary>B6 (Astra M3): a run of two chosen dates says so ("2 selected dates reconciled (1 and 31 May)"), never "1–31 May";
    /// the other dates are "not selected", apart from dates before cutover.</summary>
    [Fact]
    public void B6_M3_a_run_of_selected_dates_names_only_those_dates()
    {
        var back = ReadBack(Export());
        var m = Month();
        var states = m.DayStates.ToDictionary(x => x.Key, x => x.Value); states[D5] = DprDayState.NoEntries;
        var may31 = new DateOnly(2031, 5, 31);
        var r = DprReconcile.Compare(m with { DayStates = states }, back, new HashSet<DateOnly> { D1, may31 });
        Assert.Equal("Selected", r.CoveredKind);
        Assert.Equal("1 and 31 May", r.CoveredPeriod);
        Assert.Equal("2 selected dates reconciled (1 and 31 May): agrees; monthly reconciliation incomplete", r.Status);
        Assert.Equal(29, r.NotSelectedDays.Count);
        Assert.Empty(r.WorkbookOnlyDays);
        Assert.Contains("Not selected for this run, not compared: 2–30 May (29 dates).", r.Verdict);
        Assert.DoesNotContain("1–31 May", r.Status + r.Verdict);
        Assert.Equal("1–3, 9 and 31 May", ReconSummary.Ranges([new(2031, 5, 1), new(2031, 5, 2), new(2031, 5, 3), new(2031, 5, 9), may31]));
    }

    /// <summary>B7 (Astra H5): Astra's three edits to an agreeing month each withhold agreement and name the cell: a footer
    /// "Additional pieces from 5% sample" (a sentence with "%" is not a calculated label), a grouped number "1 234" typed as text
    /// beyond the read columns, and a quantity column (U) on a day row that the register does not count. Reviewed calculated
    /// labels and informational columns stay quiet.</summary>
    [Fact]
    public void B7_H5_uncounted_quantities_withhold_the_monthly_all_clear()
    {
        var sample = CompareWith(Patch(Export(), DprSheets.Trends, ("A603", "\"Additional pieces from 5% sample\""), ("C603", "23")));
        var c1 = Assert.Single(sample.Controls);
        Assert.Equal(("Rej. Trends!C603", "23"), (c1.Where, c1.Recorded));
        Assert.Contains("Additional pieces from 5% sample", c1.What);
        foreach (var text in new[] { "1 234", "1\u00A0234", "1,234", "23 nos" })
        {
            var grouped = CompareWith(Patch(Export(), DprSheets.Gdc, ("BI5", $"\"{text}\"")));
            var c2 = Assert.Single(grouped.Controls);
            Assert.Equal("GDC Stage!BI5", c2.Where);
            Assert.False(grouped.AllAgree, text);
        }
        var col = CompareWith(Patch(Export(), DprSheets.Trends, ("U40", "\"Additional rejected wheels\""), ("U41", "23")));
        var c3 = Assert.Single(col.Controls);
        Assert.Equal(("Rej. Trends!U41", "23", DprControl.Fails), (c3.Where, c3.Recorded, c3.Kind));
        Assert.Contains("Additional rejected wheels", c3.What);
        Assert.Contains("does not count", c3.What);
        // the same column with no heading, and its figure on a total row, are named too
        Assert.Single(CompareWith(Patch(Export(), DprSheets.Trends, ("U41", "23"))).Controls);
        Assert.Single(CompareWith(Patch(Export(), DprSheets.Trends, ("A73", "\"Total\""), ("U73", "23"))).Controls);
        foreach (var r in new[] { sample, col }) { Assert.False(r.AllAgree); Assert.DoesNotContain("agrees", r.Status.Replace("does not agree", "")); }
        // quiet: reviewed calculated columns and rows, Dispatch (P), left-out rejects (T), a note, a "Rej. %" stage column
        Assert.True(CompareWith(Patch(Export(), DprSheets.Trends, ("D40", "\"CR %\""), ("D41", "0.0625"), ("E40", "\"Rej. Rate\""), ("E41", "6.25"), ("P41", "180"), ("T41", "2"),
            ("V40", "\"Remarks\""), ("V41", "\"die changed\""), ("A73", "\"Average\""), ("B73", "40"), ("A74", "\"PPM\""), ("C74", "56250"), ("A75", "\"MTD Rejection %\""), ("C75", "5.6"))).AllAgree);
        Assert.True(CompareWith(Patch(Export(), DprSheets.Gdc, ("AH3", "\"Rej. %\""), ("AH5", "3.1"), ("AI3", "\"Remarks\""), ("AI5", "\"see 5% sample\""))).AllAgree);
        // the label rules: whole reviewed labels only
        foreach (var calc in new[] { "%", "Rej. %", "Rejection %", "Total rejection %", "CR %", "MR%", "Rate", "Rej. Rate", "Rejection rate", "PPM", "Avg", "Average", "Target", "Target %", "Rework %" })
            Assert.False(CompareWith(Patch(Export(), DprSheets.Trends, ("A73", $"\"{calc}\""), ("C73", "7"))).Controls.Any(), calc);
        foreach (var words in new[] { "Additional pieces from 5% sample", "Rate contract pieces", "Target missed by", "Average shift adds", "5%" })
            Assert.NotEmpty(CompareWith(Patch(Export(), DprSheets.Trends, ("A73", $"\"{words}\""), ("C73", "7"))).Controls);
    }

    /// <summary>B8 (Astra H4): Dispatch (P) and the left-out rejects (T) are skipped only under their own heading; a calculated footer
    /// still names a figure in a column the register does not count; numeric text in scientific notation is a figure. Each control
    /// keeps its cell address.</summary>
    [Fact]
    public void B8_H4_a_renamed_informational_column_a_calculated_footer_and_scientific_text_withhold_the_all_clear()
    {
        foreach (var col in new[] { "P", "T" })
        {
            var renamed = CompareWith(Patch(Export(), DprSheets.Trends, ($"{col}40", "\"Additional casting rejections\""), ($"{col}41", "23")));
            var c = Assert.Single(renamed.Controls);
            Assert.Equal(($"Rej. Trends!{col}41", "23", DprControl.Fails), (c.Where, c.Recorded, c.Kind));
            Assert.Contains("Additional casting rejections", c.What);
            Assert.False(renamed.AllAgree, col);
        }
        var footer = CompareWith(Patch(Export(), DprSheets.Trends, ("A73", "\"Total rejection %\""), ("C73", "5.6"), ("U40", "\"Extra\""), ("U73", "23")));
        var f = Assert.Single(footer.Controls);
        Assert.Equal(("Rej. Trends!U73", "23"), (f.Where, f.Recorded));
        Assert.Contains("Total rejection %", f.What);
        Assert.False(footer.AllAgree);
        foreach (var text in new[] { "1e3", "2.5E+2", "1E3 nos" })
        {
            var sci = CompareWith(Patch(Export(), DprSheets.Gdc, ("BI5", $"\"{text}\"")));
            Assert.Equal("GDC Stage!BI5", Assert.Single(sci.Controls).Where);
            Assert.False(sci.AllAgree, text);
        }
        Assert.Equal(1000d, DprWorkbook.NumericText("1e3"));
        Assert.Null(DprWorkbook.NumericText("e3"));
        Assert.Null(DprWorkbook.NumericText("die 3e"));
        // quiet: the reviewed informational headings, a "% of production" column, and the calculated footer's own columns
        Assert.True(CompareWith(Patch(Export(), DprSheets.Trends, ("P40", "\"Dispatch Qty\""), ("P41", "180"), ("D40", "\"Rejection % of production\""), ("D41", "6.25"),
            ("A73", "\"Total rejection %\""), ("C73", "5.6"), ("D73", "5.6"))).AllAgree);
        Assert.True(CompareWith(Patch(Export(), DprSheets.Trends, ("P40", "\"Despatch\""), ("P41", "180"))).AllAgree);
    }

    /// <summary>B9 (Astra H5, M2, M5): column T is exempt only under its whole reviewed heading; a "Total rejection %" row on a stage
    /// sheet is read as calculated (no crash) while a figure right of Rej. Qty on it is still named; a dispatch heading merged over
    /// O:P is P's heading, but a merge that also covers a counted column is not.</summary>
    [Fact]
    public void B9_H5_M2_M5_whole_headings_stage_percentage_footers_and_merged_dispatch_headings()
    {
        // H5: a suffix after the reviewed words is not the heading
        var suffix = CompareWith(Patch(Export(), DprSheets.Trends, ("T40", "\"Rejects left out of the rate + additional casting rejects\""), ("T41", "23")));
        var c = Assert.Single(suffix.Controls);
        Assert.Equal(("Rej. Trends!T41", "23", DprControl.Fails), (c.Where, c.Recorded, c.Kind));
        Assert.False(suffix.AllAgree);
        foreach (var ok in new[] { "Rejects left out of the rate (no production count)", "Rejects left out of the rate" })
            Assert.True(CompareWith(Patch(Export(), DprSheets.Trends, ("T40", $"\"{ok}\""), ("T41", "6"))).AllAgree, ok);
        // M2: a percentage footer far down a stage sheet is calculated; a figure right of Rej. Qty on it is named by its stage cell
        Assert.True(CompareWith(Patch(Export(), DprSheets.Gdc, ("A1300", "\"Total rejection %\""), ("D1300", "0.05"))).AllAgree);
        var beside = CompareWith(Patch(Export(), DprSheets.Gdc, ("A1300", "\"Total rejection %\""), ("D1300", "0.05"), ("BI1300", "23")));
        Assert.Equal("GDC Stage!BI1300", Assert.Single(beside.Controls).Where);
        Assert.False(beside.AllAgree);
        // M5: "Total Dispatch Nos." merged over O40:P40 heads P (quiet); a heading merged over P:R (R is counted) does not
        Assert.True(CompareWith(Patch(Export(), DprSheets.Trends, ("O40", "\"Total Dispatch Nos.\""), ("P40", ""), ("MERGE", "O40:P40"), ("P41", "23"))).AllAgree);
        var wide = CompareWith(Patch(Export(), DprSheets.Trends, ("P40", "\"Total Dispatch Nos.\""), ("Q40", ""), ("MERGE", "P40:R40"), ("P41", "23")));
        // B12 (Astra H5): the counted R41 under that merge is named too
        Assert.Equal(["Rej. Trends!P41", "Rej. Trends!R41"], wide.Controls.Select(x => x.Where).OrderBy(x => x).ToArray());
        Assert.False(wide.AllAgree);
    }

    /// <summary>B10 (Astra H5): a calculated-looking heading merged over a counted column ("Rejection % of production" over P40:R40)
    /// still names a figure under it; a heading merged over informational columns alone stays quiet.</summary>
    [Fact]
    public void B10_H5_a_percentage_heading_merged_over_a_counted_column_names_its_figure()
    {
        var pct = CompareWith(Patch(Export(), DprSheets.Trends, ("P40", "\"Rejection % of production\""), ("Q40", ""), ("MERGE", "P40:R40"), ("P41", "23")));
        Assert.Contains(pct.Controls, c => c.Where == "Rej. Trends!P41");
        Assert.False(pct.AllAgree);
        // the same words on P alone (not merged) are calculated, as before
        Assert.True(CompareWith(Patch(Export(), DprSheets.Trends, ("P40", "\"Rejection % of production\""), ("P41", "0.05"))).AllAgree);
        // the B9 M5 merge over O40:P40 stays quiet
        Assert.True(CompareWith(Patch(Export(), DprSheets.Trends, ("O40", "\"Total Dispatch Nos.\""), ("P40", ""), ("MERGE", "O40:P40"), ("P41", "23"))).AllAgree);
    }

    /// <summary>B11 (Astra H5): the heading of a counted column is checked too. With "Rejection % of production" merged over P40:R40,
    /// P41 blank and the export's own warm-up 4 left in R41, the reader no longer gives an all-clear: R41 is named with the heading
    /// and its merge. A calculated heading typed over a counted column alone is named the same way; the dispatch merge O40:P40 and the
    /// export's own headings stay quiet.</summary>
    [Fact]
    public void B11_H5_a_counted_column_under_a_percentage_heading_is_named()
    {
        var export = Export();
        var r41 = ReadBack(export).Days.Single(d => d.Date == D1).WarmUp;
        Assert.Equal(4, r41);   // the synthetic export's own warm-up figure on day 1
        var merged = CompareWith(Patch(export, DprSheets.Trends, ("P40", "\"Rejection % of production\""), ("Q40", ""), ("MERGE", "P40:R40")));
        Assert.False(merged.AllAgree);
        var c = Assert.Single(merged.Controls, x => x.Where == "Rej. Trends!R41");
        Assert.Equal(DprControl.Fails, c.Kind);
        Assert.Contains("merged P40:R40", c.What);
        Assert.Contains("Rejection % of production", c.What);
        Assert.Equal("4", c.Recorded);
        Assert.DoesNotContain(merged.Controls, x => x.Where == "Rej. Trends!P41");
        // a calculated heading over a counted column alone (no merge)
        var typed = CompareWith(Patch(export, DprSheets.Trends, ("R40", "\"Rate\"")));
        Assert.False(typed.AllAgree);
        Assert.Contains(typed.Controls, x => x.Where == "Rej. Trends!R41" && !x.What.Contains("merged"));
        // controls: the export's own headings, and the dispatch merge, still agree
        Assert.True(CompareWith(export).AllAgree);
        Assert.True(CompareWith(Patch(export, DprSheets.Trends, ("O40", "\"Total Dispatch Nos.\""), ("P40", ""), ("MERGE", "O40:P40"), ("P41", "23"))).AllAgree);
    }

    /// <summary>B12 (Astra H5): a counted column must be headed by its OWN measure. "Total Dispatch Nos." or "Additional casting
    /// rejects" typed over R (warm-up), with no merge, was read as warm-up and all-clear; now each figure is named. The export's own
    /// headings, plain variants of them, and the O40:P40 dispatch merge still agree.</summary>
    [Fact]
    public void B12_H5_a_counted_column_under_another_measure_is_named()
    {
        var export = Export();
        foreach (var head in new[] { "Total Dispatch Nos.", "Additional casting rejects", "Rejection % of production", "" })
        {
            var r = CompareWith(Patch(export, DprSheets.Trends, ("R40", head == "" ? "" : $"\"{head}\"")));
            Assert.False(r.AllAgree);
            var c = Assert.Single(r.Controls, x => x.Where == "Rej. Trends!R41");
            Assert.Equal(DprControl.Fails, c.Kind);
            Assert.Equal("4", c.Recorded);
            Assert.Contains(head == "" ? "no heading" : head, c.What);
            Assert.Contains("cannot tell what this column counts", c.What);
        }
        // "Warm-up" merged over Q40:R40: the right words, but shared with another column
        var shared = CompareWith(Patch(export, DprSheets.Trends, ("Q40", "\"Warm-up\""), ("R40", ""), ("MERGE", "Q40:R40")));
        Assert.Contains(shared.Controls, x => x.Where == "Rej. Trends!R41" && x.What.Contains("merged Q40:R40"));
        // a heading over GDC production that names another measure
        var gdc = CompareWith(Patch(export, DprSheets.Trends, ("B40", "\"Dispatch\"")));
        Assert.Contains(gdc.Controls, x => x.Where == "Rej. Trends!B41" && x.What.Contains("does not name its measure (GDC production)"));
        // controls: plain variants of each measure's own heading, the export's headings, and the dispatch merge
        Assert.True(CompareWith(Patch(export, DprSheets.Trends, ("B40", "\"GDC Prod.\""), ("R40", "\"WARM UP\""), ("S40", "\"Setting Qty\""), ("H40", "\"MR (Nos.)\""))).AllAgree);
        Assert.True(CompareWith(export).AllAgree);
        Assert.True(CompareWith(Patch(export, DprSheets.Trends, ("O40", "\"Total Dispatch Nos.\""), ("P40", ""), ("MERGE", "O40:P40"), ("P41", "23"))).AllAgree);
    }

    /// <summary>B13 (Astra M3): a column's heading is read from the two heading rows above the first day row only (measure and unit
    /// together); a distant title (row 1) never gives a populated column its meaning.</summary>
    [Fact]
    public void B13_M3_headings_come_from_the_heading_rows_only()
    {
        var export = Export();
        // R40 cleared, "Warm-up" typed in R1 (far above): the column has no heading and its figures are named
        var far = CompareWith(Patch(export, DprSheets.Trends, ("R40", ""), ("R1", "\"Warm-up\"")));
        Assert.False(far.AllAgree);
        var c = Assert.Single(far.Controls, x => x.Where == "Rej. Trends!R41");
        Assert.Contains("no heading", c.What);
        // the same title in row 38 (outside the two heading rows) does not count either
        Assert.Contains(CompareWith(Patch(export, DprSheets.Trends, ("R40", ""), ("R38", "\"Warm-up\""))).Controls, x => x.Where == "Rej. Trends!R41" && x.What.Contains("no heading"));
        // a two-line heading: measure in row 39, unit in row 40, reads "Warm-up Nos." and agrees
        Assert.True(CompareWith(Patch(export, DprSheets.Trends, ("R39", "\"Warm-up\""), ("R40", "\"Nos.\""))).AllAgree);
        Assert.True(CompareWith(Patch(export, DprSheets.Trends, ("B39", "\"GDC Production\""), ("B40", "\"(Qty)\""))).AllAgree);
        // a heading merged down both heading rows (R39:R40) is read once
        Assert.True(CompareWith(Patch(export, DprSheets.Trends, ("R39", "\"Warm-up\""), ("R40", ""), ("MERGE", "R39:R40"))).AllAgree);
        // a unit alone (no measure) is not a heading of the column's measure
        Assert.Contains(CompareWith(Patch(export, DprSheets.Trends, ("R40", "\"Nos.\""))).Controls, x => x.Where == "Rej. Trends!R41" && x.What.Contains("does not name its measure (warm-up)"));
        // two measures over one column (row 39 says one thing, row 40 another) are named
        Assert.Contains(CompareWith(Patch(export, DprSheets.Trends, ("R39", "\"Dispatch\""), ("R40", "\"Warm-up\""))).Controls, x => x.Where == "Rej. Trends!R41");
        // the export itself still agrees
        Assert.True(CompareWith(export).AllAgree);
    }

    /// <summary>B7 (Astra M4): a final date selected alone with nothing on either side is "no figures to compare", not "does not
    /// agree"; a failed workbook check still withholds it.</summary>
    [Fact]
    public void B7_M4_an_empty_final_selection_has_no_figures_to_compare()
    {
        var back = ReadBack(Export());
        var may31 = new DateOnly(2031, 5, 31);
        var r = DprReconcile.Compare(Month(), back, new HashSet<DateOnly> { may31 });
        Assert.Equal(0, r.Compared);
        Assert.True(r.NothingToCompare);
        Assert.False(r.AllAgree);
        Assert.Equal("1 selected date reconciled (31 May): no figures to compare; monthly reconciliation incomplete", r.Status);
        Assert.StartsWith("No figures to compare: neither the register nor the sheets record a figure on the covered date (31 May).", r.Verdict);
        Assert.DoesNotContain("does not agree", r.Status + r.Verdict);
        // with a failed check on the sheets it is no longer "nothing to compare"
        var bad = DprReconcile.Compare(Month(), ReadBack(Patch(Export(), DprSheets.Trends, ("U71", "23"))), new HashSet<DateOnly> { may31 });
        Assert.False(bad.NothingToCompare);
        Assert.Contains("does not agree", bad.Status);
        // dates with figures still compare as before
        Assert.False(DprReconcile.Compare(Month(), back, new HashSet<DateOnly> { D1, may31 }).NothingToCompare);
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

    /// <summary>B5 (Astra H5): 1 May is before the register's cutover and has figures in the workbook. The register covers 2–31 May
    /// and every one of those dates is final: the run reconciles the covered period, names the workbook-only date and is never a
    /// complete monthly reconciliation.</summary>
    [Fact]
    public void B5_H5_a_month_starting_before_cutover_reconciles_its_covered_period_and_is_never_complete()
    {
        var back = ReadBack(Export());
        var m = Month();
        var states = m.DayStates.ToDictionary(x => x.Key, x => x.Value); states[D1] = DprDayState.BeforeCutover; states[D5] = DprDayState.NoEntries;
        var r = DprReconcile.Compare(m with { DayStates = states }, back);
        Assert.Equal(DprDayState.BeforeCutover, r.Coverage.Single(c => c.Date == D1).Coverage);
        Assert.True(r.Coverage.Single(c => c.Date == D1).OnSheet);
        Assert.DoesNotContain(r.Lines, l => l.Date == D1);                    // 1 May is not compared with the register
        Assert.Equal([D1], r.WorkbookOnlyDays);
        Assert.True(r.PeriodComplete);
        Assert.False(r.MonthComplete);
        Assert.Equal("2–31 May", r.CoveredPeriod);
        Assert.Equal("Register-covered period reconciled (2–31 May): agrees; monthly reconciliation incomplete", r.Status);
        Assert.Contains("Register-covered period reconciled (2–31 May); the month is not complete.", r.Verdict);
        Assert.Contains("Before the register's cutover, workbook only, not compared: 1 May (1 date).", r.Verdict);
        Assert.DoesNotContain("Every date of the month is accounted for", r.Verdict);
        // with a date still open inside the covered period, the result is interim
        states[D5] = DprDayState.Open;
        var interim = DprReconcile.Compare(m with { DayStates = states }, back);
        Assert.False(interim.PeriodComplete);
        Assert.Equal("Interim: monthly reconciliation incomplete", interim.Status);
        // a run limited to some dates is never complete either
        states[D5] = DprDayState.NoEntries;
        var some = DprReconcile.Compare(m with { DayStates = states }, back, new HashSet<DateOnly> { D2 });
        Assert.False(some.MonthComplete);
        Assert.Contains(D5, some.NotSelectedDays);                            // B6 (Astra M3): not selected, not "workbook only"
        Assert.DoesNotContain(D5, some.WorkbookOnlyDays);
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
        // R59 revised: setting adds 0, so a layout with no SETTING column can still hold the month (the usage has its own sheet)
        Assert.DoesNotContain(DprWorkbook.Write(Month(), noSetting, "x").Problems, p => p.Contains("no SETTING column"));
        var crowded = Month() with { Rows = [.. Month().Rows, new DprStageRow(D1, DprSheets.Gdc, "SYN-MODEL-A", null, 0, Enumerable.Range(0, 30).ToDictionary(i => $"SYN-RETIRED-{i:00}", _ => 1), 0)] };
        Assert.Contains(DprWorkbook.Write(crowded, Layout, "x").Problems, p => p.StartsWith("GDC Stage: no free defect column"));
        var noCause = Month() with { Rework = [.. Month().Rework, new DprReworkRow(D2, "FI", "Casting", null, 2)] };
        Assert.Contains(DprWorkbook.Write(noCause, Layout, "x").Problems, p => p.Contains("2 FI Casting rework operations with no cause"));
    }

    [Fact]
    public void B4_M5_the_RCM_welding_the_dashboard_leaves_out_is_named_beside_the_export()
    {
        // R59 revised (plant rule): the register's total rework includes RCM once; the note names the dashboard v39 difference
        Assert.Contains(DprWorkbook.Write(Month(), Layout, "x").Notes, n => n.StartsWith("RCM welding at the casting shop: 1 operation this month") && n.Contains("of which RCM") && n.Contains("differ by exactly this figure"));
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

    /// <summary>Replaces cells of one sheet in an exported workbook (a number, "quoted" text, =formula with no saved value, or #ERROR!).</summary>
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
                if (cref == "MERGE")   // B9: a merged range, e.g. ("MERGE", "O40:P40")
                {
                    xml = xml.Contains("<mergeCells") ? System.Text.RegularExpressions.Regex.Replace(xml, "<mergeCells[^>]*>", m => m.Value + $"<mergeCell ref=\"{v}\"/>")
                        : xml.Replace("</sheetData>", $"</sheetData><mergeCells count=\"1\"><mergeCell ref=\"{v}\"/></mergeCells>");
                    continue;
                }
                var row = int.Parse(new string(cref.SkipWhile(char.IsLetter).ToArray()));
                var cell = v == "" ? "" : v.StartsWith('"') ? $"<c r=\"{cref}\" t=\"inlineStr\"><is><t>{v.Trim('"')}</t></is></c>" : v.StartsWith('=') ? $"<c r=\"{cref}\"><f>{v[1..]}</f></c>" : v.StartsWith('#') ? $"<c r=\"{cref}\" t=\"e\"><v>{v}</v></c>" : $"<c r=\"{cref}\"><v>{v}</v></c>";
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
