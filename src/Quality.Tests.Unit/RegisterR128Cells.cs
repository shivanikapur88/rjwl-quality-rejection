using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace Quality.Tests.Unit;

/// <summary>R128: changes cells of a synthetic workbook as a person or a program would leave them in the file: a number format, a formula with
/// its saved result, a formula without one, an Excel error. It writes the parts itself, so that the reader is not tested with its own writer.</summary>
internal static class RegisterR128Cells
{
    /// <param name="Value">the saved value: a number, text, "#..." for an Excel error, or null for none</param>
    /// <param name="Format">a number format code; null leaves the cell its own</param>
    internal sealed record Cell(string Sheet, string Ref, object? Value, string? Formula = null, string? Format = null);
    private static readonly XNamespace M = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    internal static byte[] With(byte[] file, params Cell[] cells)
    {
        using var ms = new MemoryStream(); ms.Write(file);
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Update, true))
        {
            XDocument Load(string path) { using var s = zip.GetEntry(path)!.Open(); return XDocument.Load(s, LoadOptions.PreserveWhitespace); }
            void Save(string path, XDocument d) { zip.GetEntry(path)!.Delete(); using var s = zip.CreateEntry(path).Open(); d.Save(s, SaveOptions.DisableFormatting); }
            var book = Load("xl/workbook.xml"); var rels = Load("xl/_rels/workbook.xml.rels").Root!.Elements().ToDictionary(e => (string)e.Attribute("Id")!, e => "xl/" + (string)e.Attribute("Target")!);
            var styles = Load("xl/styles.xml"); var xfs = styles.Root!.Element(M + "cellXfs")!; var made = new Dictionary<string, int>();
            int Style(string code)
            {
                if (made.TryGetValue(code, out var s)) return s;
                var fmts = styles.Root!.Element(M + "numFmts"); if (fmts is null) styles.Root.AddFirst(fmts = new XElement(M + "numFmts"));
                var id = 200 + made.Count; fmts.Add(new XElement(M + "numFmt", new XAttribute("numFmtId", id), new XAttribute("formatCode", code)));
                xfs.Add(new XElement(M + "xf", new XAttribute("numFmtId", id), new XAttribute("fontId", 0), new XAttribute("fillId", 0), new XAttribute("borderId", 0), new XAttribute("applyNumberFormat", 1)));
                return made[code] = xfs.Elements().Count() - 1;
            }
            foreach (var sheet in cells.GroupBy(c => c.Sheet))
            {
                var path = rels[(string)book.Descendants(M + "sheet").Single(s => (string?)s.Attribute("name") == sheet.Key).Attribute(R + "id")!]; var doc = Load(path); var data = doc.Descendants(M + "sheetData").Single();
                foreach (var c in sheet)
                {
                    var letters = new string(c.Ref.TakeWhile(char.IsLetter).ToArray()); var n = c.Ref[letters.Length..]; var at = int.Parse(n, CultureInfo.InvariantCulture);
                    var row = data.Elements(M + "row").FirstOrDefault(r => (string?)r.Attribute("r") == n);
                    if (row is null)
                    {
                        row = new XElement(M + "row", new XAttribute("r", n)); var after = data.Elements(M + "row").LastOrDefault(r => (int)r.Attribute("r")! < at);
                        if (after is null) data.AddFirst(row); else after.AddAfterSelf(row);
                    }
                    int Col(string a) => Quality.Core.Register.Xlsx.ColIndex(new string(a.TakeWhile(char.IsLetter).ToArray()));
                    var had = row.Elements(M + "c").FirstOrDefault(x => (string?)x.Attribute("r") == c.Ref); var style = c.Format is null ? (string?)had?.Attribute("s") : Style(c.Format).ToString(CultureInfo.InvariantCulture);
                    var cell = new XElement(M + "c", new XAttribute("r", c.Ref)); if (style is not null) cell.Add(new XAttribute("s", style));
                    if (c.Formula is not null) cell.Add(new XElement(M + "f", c.Formula));
                    if (c.Value is string t) { cell.Add(new XAttribute("t", t.StartsWith('#') ? "e" : "str")); cell.Add(new XElement(M + "v", t)); }
                    else if (c.Value is not null) cell.Add(new XElement(M + "v", Convert.ToDouble(c.Value, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture)));
                    if (had is not null) had.ReplaceWith(cell);
                    else if (row.Elements(M + "c").LastOrDefault(x => Col((string)x.Attribute("r")!) < Col(c.Ref)) is { } left) left.AddAfterSelf(cell); else row.AddFirst(cell);
                }
                Save(path, doc);
            }
            Save("xl/styles.xml", styles);
        }
        return ms.ToArray();
    }
}

/// <summary>R128: one synthetic month in both layouts, for the tests of the DPR workbook.</summary>
internal static class RegisterR128Dpr
{
    internal static readonly DateOnly D1 = new(2031, 5, 1), D2 = new(2031, 5, 2), D3 = new(2031, 5, 3);
    internal static readonly Quality.Core.Register.DprLayout Layout = Quality.Core.Register.DprLayout.FromOptions(
    [
        new(1, "GDC", "Casting", null, "SYN-CAST-A", 1, "GDC Stage", "F", false, null), new(2, "GDC", "Casting", null, "SYN-CAST-B", 2, "GDC Stage", "G", false, null),
        new(3, "MC", "Setting", null, "SETTING", 1, "Machine shop MR", "E", false, null), new(4, "MC", "MR", null, "SYN-MR-A", 2, "Machine shop MR", "F", false, null),
        new(5, "MC", "CRAM", null, "SYN-CRAM-A", 1, "Machine shop CRAM", "E", false, null), new(6, "PT", "CRAM", null, "SYN-CRAM-A", 1, "PT", "E", false, null), new(7, "FI", "CRAM", null, "SYN-CRAM-A", 1, "FI", "E", false, null),
    ]);
    private static Quality.Core.Register.DprStageRow Row(DateOnly d, string sheet, long? made, int warm, params (string, int)[] x) => new(d, sheet, "SYN-M1", made, warm, x.ToDictionary(y => y.Item1, y => y.Item2), 0);
    private const string Gdc = "GDC Stage", Mr = "Machine shop MR", Cram = "Machine shop CRAM";
    /// <summary>Day 1: 1,000 cast, CR 60, 900 machined without 25 setting wheels, MR 18, CRAM 18. Day 2: rejects without a count. Day 3: 500 cast, 400 machined, no rejects.</summary>
    internal static Quality.Core.Register.DprMonth Month() => new("2031-05",
        [new(D1, 1000, 10, 50, 0, 900, 18, 9, 6, 3, SettingUsage: 25), new(D2, null, 4, 3, 0, null, 2, 1, 0, 0, SettingUsage: 0), new(D3, 500, 0, 0, 0, 400, 0, 0, 0, 0, SettingUsage: 0)],
        [Row(D1, Gdc, 1000, 10, ("SYN-CAST-A", 35), ("SYN-CAST-B", 15)) with { PostOps = new Dictionary<string, int> { ["SYN-CAST-A"] = 20 } },
         Row(D1, Mr, 900, 0, ("SYN-MR-A", 18)) with { SettingUsage = 25 }, Row(D1, Cram, 900, 0, ("SYN-CRAM-A", 9)), Row(D1, "PT", null, 0, ("SYN-CRAM-A", 6)), Row(D1, "FI", null, 0, ("SYN-CRAM-A", 3)),
         Row(D2, Gdc, null, 4, ("SYN-CAST-B", 3)), Row(D2, Mr, null, 0, ("SYN-MR-A", 2)), Row(D2, Cram, null, 0, ("SYN-CRAM-A", 1)),
         Row(D3, Gdc, 500, 0), Row(D3, Mr, 400, 0), Row(D3, Cram, 400, 0)], [], []);
    internal static byte[] New(Quality.Core.Register.DprMonth? m = null)
    {
        var (file, _, problems) = Quality.Core.Register.DprWorkbook.Write(m ?? Month(), Layout, "Synthetic test", profile: Quality.Core.Register.DprProfile.StageWise);
        Xunit.Assert.Empty(problems); return file;
    }
    internal static byte[] Old() => Quality.Core.Register.DprWorkbook.Write(Month(), Layout, "Synthetic test").File;
    internal static Quality.Core.Register.DprMonth Read(byte[] f) => Quality.Core.Register.DprWorkbook.Read(Quality.Core.Register.Xlsx.Read(new MemoryStream(f)), Layout);
    internal static string Refused(byte[] f) => Xunit.Assert.Throws<InvalidDataException>(() => Read(f)).Message;
    /// <summary>A plant sheet of the new layout with typed figures, not marked as an export: one day, 1,000 cast and 900 machined unless told otherwise.</summary>
    internal static byte[] Plant(params (int Col, object Value)[] change)
    {
        string[] heads = ["Date", "Casting Production", "Consolidated CR", "CR %", "Target", "Heat Treatment Qty", "Machining Production (Excluding Setting)", "Actual MR", "MR%", "Target",
            "Consolidated CRAM", "CRAM %", "Target", "Overall Rejection %", "Target", "Dispatch", "", "Warm-up", "Setting Wheels", "Total Rejection Qty"];
        var s = new Quality.Core.Register.Xlsx.SheetBuilder("Rej. Trends"); for (var c = 0; c < heads.Length; c++) if (heads[c] != "") s.Set(44, c, heads[c]);
        s.Set(45, 0, D1).Set(45, 1, 1000).Set(45, 2, 60).Set(45, 6, 900).Set(45, 7, 18).Set(45, 10, 18).Set(45, 17, 10).Set(45, 18, 25).Set(45, 19, 96);
        foreach (var (c, v) in change) s.Set(45, c, v);
        return Quality.Core.Register.Xlsx.Write([s]);
    }
}
