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
        var (file, notes) = DprWorkbook.Write(m, Layout, "Synthetic test");
        Assert.DoesNotContain(notes, n => n.Contains("not in the export"));
        var back = ReadBack(file);
        Assert.Equal("2031-05", back.Month);
        Assert.Empty(back.Notes);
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
        Assert.Contains(back.Notes, n => n.StartsWith("GDC Stage!G5: text \"two\""));
        Assert.Contains(back.Notes, n => n.StartsWith("GDC Stage!H5: formula without a saved value"));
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
                var cell = v.StartsWith('"') ? $"<c r=\"{cref}\" t=\"inlineStr\"><is><t>{v.Trim('"')}</t></is></c>" : v.StartsWith('=') ? $"<c r=\"{cref}\"><f>{v[1..]}</f></c>" : $"<c r=\"{cref}\"><v>{v}</v></c>";
                var existing = System.Text.RegularExpressions.Regex.Match(xml, $"<c r=\"{cref}\"[^>]*?(/>|>.*?</c>)");
                if (existing.Success) xml = xml.Remove(existing.Index, existing.Length).Insert(existing.Index, cell);
                else
                {
                    var rowTag = System.Text.RegularExpressions.Regex.Match(xml, $"<row r=\"{row}\"[^>]*>");
                    xml = xml.Insert(rowTag.Index + rowTag.Length, cell);   // cells out of column order are fine for the reader
                }
            }
            e.Delete();
            using var w = new StreamWriter(z.CreateEntry($"xl/worksheets/sheet{idx}.xml").Open(), new UTF8Encoding(false));
            w.Write(xml);
        }
        return ms.ToArray();
    }
}
