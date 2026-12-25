using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace Quality.Core.Register;

/// <summary>A cell that cannot be trusted as a value (a formula without a saved result, an Excel error, a bad text reference).</summary>
/// <param name="Error">R128: the Excel error itself ("#DIV/0!"), when the cell shows one.</param>
/// <param name="NoResult">R128: a formula that was saved without its result.</param>
public sealed record XlsxBad(string Reason, string? Error = null, bool NoResult = false);

/// <summary>R128 (M3): the formula of a cell that was read. The rows and columns by which its references are moved are those of a shared formula
/// that Excel writes once for many cells. It is never executed in Excel's sense: <see cref="XlsxCalc"/> works a few plain functions out again.</summary>
public readonly record struct XlsxReadFormula(string Text, int Down = 0, int Right = 0, string? Unsupported = null);

/// <summary>R127. A formula to write, with the value it has now, so that a reader that does not calculate shows the same figure. A fraction is
/// stored as it is and shown as a percentage. The text comes from the code only, never from a booking.</summary>
public sealed record XlsxFormula(string Text, object Value, bool Fraction = false);

/// <summary>
/// Stage B3: the smallest .xlsx (and .xlsm) reader and writer the DPR export and the reconciliation need, on
/// System.IO.Compression and XmlReader only. Values: double, string, bool or <see cref="XlsxBad"/>; a date is its serial number
/// (1900 system; 1904 workbooks are converted). Rows and columns are 0-based here.
/// </summary>
public static class Xlsx
{
    public const long MaxFile = 40L * 1024 * 1024, MaxPart = 120L * 1024 * 1024, MaxTotal = 400L * 1024 * 1024;
    /// <summary>R128 (L12): the filled cells of the sheets that are read. The plant's largest workbook has about 400,000; one cell takes about 100 bytes here.</summary>
    public const int MaxCells = 750_000, MaxRows = 1_048_576, MaxCols = 16_384, MaxMerges = 100_000, MaxText = 60_000_000;
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static string ColName(int c) { var s = ""; for (c += 1; c > 0; c = (c - 1) / 26) s = (char)('A' + (c - 1) % 26) + s; return s; }
    public static int ColIndex(string letters)
    {
        var c = 0; foreach (var ch in letters.ToUpperInvariant()) { if (ch < 'A' || ch > 'Z') break; c = c * 26 + (ch - 'A' + 1); }
        return c - 1;
    }
    public static double Serial(DateOnly d) => d.DayNumber - new DateOnly(1899, 12, 30).DayNumber;
    public static DateOnly FromSerial(double s) => new DateOnly(1899, 12, 30).AddDays((int)Math.Round(s));

    // ------------------------------------------------------------------------------------------------ writing
    /// <summary>One sheet to write: cells by (row, column); DateOnly values are written as dates.</summary>
    public sealed class SheetBuilder(string name)
    {
        public string Name { get; } = name;
        public List<string> BarRanges { get; } = [];
        public string? FilterRange { get; init; }
        public bool CompactPage { get; init; }
        // Internal references only. Link text is stored as text, never as a formula.
        public Dictionary<string,(string Tab,int Row)> Links { get; } = [];
        public bool MeasureRows { get; init; }
        public bool IndexPage { get; init; }
        public int FrozenRows { get; init; }
        /// <summary>R127: the heading row of a plain data sheet: bold, wrapped, with readable column widths and a landscape page. Null leaves the sheet as before.</summary>
        public int? HeadRow { get; init; }
        public HashSet<(int Row, int Column)> RightHeaders { get; } = [];
        public HashSet<(int Row,int Column)> WarningCells { get; } = [];
        public HashSet<int> HeaderRows { get; } = [];
        public HashSet<int> TotalRows { get; } = [];
        public HashSet<int> NoteRows { get; } = [];
        public HashSet<int> VerticalRows { get; } = [];
        public IReadOnlyList<int> ColumnWidths { get; init; } = [];
        public SortedDictionary<int, SortedDictionary<int, object>> Rows { get; } = new();
        /// <summary>Merged ranges ("A5:C5"), written after the cells.</summary>
        public List<string> Merges { get; } = [];
        public SheetBuilder Set(int row, int col, object? value)
        {
            if (value is null) return this;
            if (!Rows.TryGetValue(row, out var r)) Rows[row] = r = new SortedDictionary<int, object>();
            r[col] = value is string text ? Storable(text) : value;
            return this;
        }
    }

    /// <summary>R123. A workbook part is XML, which cannot hold most control characters or half of a surrogate pair. One of them in a
    /// reason or remark stopped the whole workbook; it is shown as the replacement mark instead.</summary>
    internal static string Storable(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i])) continue;
            if (i + 1 < text.Length && char.IsSurrogatePair(text[i], text[i + 1])) { i++; continue; }
            var chars = text.ToCharArray();
            for (var k = i; k < chars.Length; k++)
                if (XmlConvert.IsXmlChar(chars[k])) { }
                else if (k + 1 < chars.Length && char.IsSurrogatePair(chars[k], chars[k + 1])) k++;
                else chars[k] = '\uFFFD';
            return new string(chars);
        }
        return text;
    }

    /// <param name="sharedStrings">B4: text in a shared-strings part (as Excel saves it, compact XML) instead of inline strings.</param>
    private static string ReviewStyles()
    {
        static string Font(string color, int size, bool bold = false) =>
            $"<font>{(bold ? "<b/>" : "")}<sz val='{size}'/><color rgb='FF{color}'/><name val='Calibri'/></font>";
        static string Fill(string color) => $"<fill><patternFill patternType='solid'><fgColor rgb='FF{color}'/><bgColor indexed='64'/></patternFill></fill>";
        static string Style(int font, int fill, int fmt = 0, int angle = 0, string align = "general") =>
            $"<xf numFmtId='{fmt}' fontId='{font}' fillId='{fill}' borderId='0' xfId='0' applyAlignment='1' applyFill='1' applyFont='1' applyNumberFormat='1'><alignment horizontal='{align}' vertical='center' wrapText='1' indent='1' textRotation='{angle}'/></xf>";
        var formats = new List<string> { Style(0,0), Style(0,0,14), Style(3,0),
            Style(1,2), Style(2,3), Style(0,4), Style(0,4), Style(0,0), Style(3,5),
            Style(0,0), Style(0,0), Style(2,3,0,90) };
        foreach (var fmt in new[]{164, 3})
            formats.AddRange([Style(0,4,fmt), Style(0,0,fmt), Style(3,5,fmt)]);
        formats.Add(Style(2,3,align:"right"));
        formats.Add(Style(4,6));
        formats.AddRange([Style(0,4,10), Style(0,0,10), Style(3,5,10)]);   // R127: a true fraction shown as a percentage
        return $"<styleSheet xmlns='{Main}'><numFmts count='1'><numFmt numFmtId='164' formatCode='0.00&quot;%&quot;'/></numFmts>" +
            $"<fonts count='5'>{Font("173349",11)}{Font("FFFFFF",14,true)}{Font("FFFFFF",11,true)}{Font("07574E",11,true)}{Font("663301",11,true)}</fonts>" +
            $"<fills count='7'><fill><patternFill patternType='none'/></fill><fill><patternFill patternType='gray125'/></fill>{Fill("12324A")}{Fill("106762")}{Fill("EDF4F8")}{Fill("D6F1EB")}{Fill("FFEDCC")}</fills>" +
            "<borders count='1'><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
            "<cellStyleXfs count='1'><xf numFmtId='0' fontId='0' fillId='0' borderId='0'/></cellStyleXfs>" +
            $"<cellXfs count='{formats.Count}'>{string.Concat(formats)}</cellXfs>" +
            "<cellStyles count='1'><cellStyle name='Normal' xfId='0' builtinId='0'/></cellStyles></styleSheet>";
    }

    internal static int TextHeight(string text,int width)
    {
        // Allow for cell padding and wide glyphs. Excel limits a row to 409 points.
        int limit=Math.Max(6,(width-4)*7/10), lines=0;
        foreach (var line in text.Replace("\r\n","\n").Replace('\r','\n').Split('\n'))
        {
            int used=0;
            lines++;
            foreach(var word in line.Split(' '))
            {
                int size=word.Sum(ch=>ch>255 || ch is 'W' or 'M' ? 2 : 1);
                if(used>0 && used+1+size>limit) { lines++; used=0; }
                used+=size+(used>0?1:0);
                while(used>limit) { lines++; used-=limit; }
            }
        }
        return Math.Min(409,lines*18+9);
    }

    public static byte[] Write(IReadOnlyList<SheetBuilder> sheets, bool sharedStrings = false)
    {
        var sst = new List<string>(); var sstIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        if (sharedStrings)
            foreach (var v in sheets.SelectMany(sh => sh.Rows.Values.SelectMany(r => r.Values)).OfType<string>())
                if (sstIndex.TryAdd(v, sst.Count)) sst.Add(v);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Part(string path, Action<XmlWriter> body, bool raw = false)
            {
                var e = zip.CreateEntry(path, CompressionLevel.Optimal);
                e.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);   // the same workbook gives the same bytes
                using var s = e.Open();
                using var w = XmlWriter.Create(s, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false, ConformanceLevel = raw ? ConformanceLevel.Fragment : ConformanceLevel.Document });
                if (raw) { w.WriteRaw("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"); body(w); return; }
                w.WriteStartDocument(true); body(w); w.WriteEndDocument();
            }
            Part("[Content_Types].xml", w =>
            {
                const string ct = "http://schemas.openxmlformats.org/package/2006/content-types";
                w.WriteStartElement("Types", ct);
                void Def(string ext, string type) { w.WriteStartElement("Default", ct); w.WriteAttributeString("Extension", ext); w.WriteAttributeString("ContentType", type); w.WriteEndElement(); }
                void Over(string part, string type) { w.WriteStartElement("Override", ct); w.WriteAttributeString("PartName", part); w.WriteAttributeString("ContentType", type); w.WriteEndElement(); }
                Def("rels", "application/vnd.openxmlformats-package.relationships+xml"); Def("xml", "application/xml");
                Over("/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
                Over("/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
                for (var i = 0; i < sheets.Count; i++) Over($"/xl/worksheets/sheet{i + 1}.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
                if (sharedStrings) Over("/xl/sharedStrings.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml");
                w.WriteEndElement();
            });
            Part("_rels/.rels", w =>
            {
                const string pr = "http://schemas.openxmlformats.org/package/2006/relationships";
                w.WriteStartElement("Relationships", pr); w.WriteStartElement("Relationship", pr);
                w.WriteAttributeString("Id", "rId1"); w.WriteAttributeString("Type", RelNs + "/officeDocument"); w.WriteAttributeString("Target", "xl/workbook.xml");
                w.WriteEndElement(); w.WriteEndElement();
            });
            Part("xl/workbook.xml", w =>
            {
                w.WriteStartElement("workbook", Main); w.WriteAttributeString("xmlns", "r", null, RelNs);
                w.WriteStartElement("sheets", Main);
                for (var i = 0; i < sheets.Count; i++)
                {
                    w.WriteStartElement("sheet", Main); w.WriteAttributeString("name", sheets[i].Name); w.WriteAttributeString("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("id", RelNs, $"rId{i + 1}"); w.WriteEndElement();
                }
                w.WriteEndElement();
                if (sheets.Any(s=>s.FrozenRows>0))
                {
                    w.WriteStartElement("definedNames",Main);
                    for (int i=0;i<sheets.Count;i++)
                    {
                        var sheet=sheets[i];
                        if (sheet.FrozenRows==0) continue;
                        var last=sheet.FrozenRows;
                        w.WriteStartElement("definedName",Main);
                        w.WriteAttributeString("name","_xlnm.Print_Titles");
                        w.WriteAttributeString("localSheetId",i.ToString(CultureInfo.InvariantCulture));
                        w.WriteString($"'{sheet.Name.Replace("'","''")}'!$1:${last}");
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            });
            Part("xl/_rels/workbook.xml.rels", w =>
            {
                const string pr = "http://schemas.openxmlformats.org/package/2006/relationships";
                w.WriteStartElement("Relationships", pr);
                void Rel(string id, string type, string target) { w.WriteStartElement("Relationship", pr); w.WriteAttributeString("Id", id); w.WriteAttributeString("Type", RelNs + "/" + type); w.WriteAttributeString("Target", target); w.WriteEndElement(); }
                for (var i = 0; i < sheets.Count; i++) Rel($"rId{i + 1}", "worksheet", $"worksheets/sheet{i + 1}.xml");
                Rel($"rId{sheets.Count + 1}", "styles", "styles.xml");
                if (sharedStrings) Rel($"rId{sheets.Count + 2}", "sharedStrings", "sharedStrings.xml");
                w.WriteEndElement();
            });
            var headed = sheets.Any(sh => sh.HeadRow is not null);
            if (sheets.Any(sh => sh.FrozenRows > 0))
                Part("xl/styles.xml", w => w.WriteRaw(ReviewStyles()), raw: true);
            else
                Part("xl/styles.xml", w => w.WriteRaw(
                $"<styleSheet xmlns=\"{Main}\"><fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>" +
                "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>" +
                "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
                "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
                $"<cellXfs count=\"{(headed ? 5 : 4)}\">" + "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/><xf numFmtId=\"14\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +
                "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/><xf numFmtId=\"10\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +
                (headed ? "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\" wrapText=\"1\"/></xf>" : "") + "</cellXfs>" +
                "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>"), raw: true);
            void Text(XmlWriter w, string s)
            {
                w.WriteStartElement("t", Main);
                if (s.Length > 0 && (char.IsWhiteSpace(s[0]) || char.IsWhiteSpace(s[^1]))) w.WriteAttributeString("xml", "space", null, "preserve");
                w.WriteString(s); w.WriteEndElement();
            }
            if (sharedStrings)
                Part("xl/sharedStrings.xml", w =>
                {
                    w.WriteStartElement("sst", Main); w.WriteAttributeString("count", sst.Count.ToString(CultureInfo.InvariantCulture)); w.WriteAttributeString("uniqueCount", sst.Count.ToString(CultureInfo.InvariantCulture));
                    foreach (var v in sst) { w.WriteStartElement("si", Main); Text(w, v); w.WriteEndElement(); }
                    w.WriteEndElement();
                });
            for (var i = 0; i < sheets.Count; i++)
            {
                var sh = sheets[i];
                Part($"xl/worksheets/sheet{i + 1}.xml", w =>
                {
                    w.WriteStartElement("worksheet", Main);
                    if (sh.FrozenRows > 0)
                    {
                        var n = sh.FrozenRows;
                        w.WriteRaw($"<sheetPr><tabColor rgb='FF087568'/><pageSetUpPr fitToPage='1'/></sheetPr><sheetViews><sheetView workbookViewId='0' showGridLines='0'><pane ySplit='{n}' topLeftCell='A{n+1}' activePane='bottomLeft' state='frozen'/></sheetView></sheetViews>");
                    }
                    if (sh.HeadRow is int head)
                    {
                        // a heading far down the page is not frozen: it would leave no room for the days
                        var pane = head < 10 ? $"<pane ySplit='{head + 1}' topLeftCell='A{head + 2}' activePane='bottomLeft' state='frozen'/>" : "";
                        w.WriteRaw($"<sheetPr><pageSetUpPr fitToPage='1'/></sheetPr><sheetViews><sheetView workbookViewId='0'>{pane}</sheetView></sheetViews>");
                        var last = sh.Rows.TryGetValue(head, out var names) ? names.Keys.Max() : 0;
                        w.WriteRaw($"<cols><col min='1' max='{last + 1}' width='13' customWidth='1'/></cols>");
                    }
                    // R128: without a width a date shows as ### in the earlier DPR layout
                    if (sh.HeadRow is null && sh.ColumnWidths.Count == 0) w.WriteRaw("<sheetFormatPr defaultColWidth='13' defaultRowHeight='15'/>");
                    if (sh.ColumnWidths.Count > 0)
                    {
                        w.WriteStartElement("cols", Main);
                        for (var column = 0; column < sh.ColumnWidths.Count; column++)
                        {
                            var number = (column + 1).ToString(CultureInfo.InvariantCulture);
                            w.WriteStartElement("col", Main);
                            w.WriteAttributeString("min", number);
                            w.WriteAttributeString("max", number);
                            w.WriteAttributeString("width", sh.ColumnWidths[column].ToString(CultureInfo.InvariantCulture));
                            w.WriteAttributeString("customWidth", "1");
                            w.WriteEndElement();
                        }
                        w.WriteEndElement();
                    }
                    w.WriteStartElement("sheetData", Main);
                    var warnings = sh.WarningCells.Select(c=>c.Row).ToHashSet();
                    foreach (var (r, cells) in sh.Rows)
                    {
                        w.WriteStartElement("row", Main); w.WriteAttributeString("r", (r + 1).ToString(CultureInfo.InvariantCulture));
                        if (sh.HeadRow == r) { w.WriteAttributeString("ht", "62"); w.WriteAttributeString("customHeight", "1"); }
                        var header = sh.HeaderRows.Contains(r);
                        var total = sh.TotalRows.Contains(r);
                        var note = sh.NoteRows.Contains(r);
                        var vertical = sh.VerticalRows.Contains(r);
                        if (sh.FrozenRows > 0)
                        {
                            int height=vertical?146:r==0?36:header || note?40:warnings.Contains(r)?74:30;
                            if(sh.MeasureRows && !vertical)
                                foreach(var (col,value) in cells)
                                    if(value is string text)
                                        height=Math.Max(height,TextHeight(text,r<5 || note ? sh.ColumnWidths.Take(7).Sum() :
                                            col<sh.ColumnWidths.Count ? sh.ColumnWidths[col] : 18));
                            w.WriteAttributeString("ht",height.ToString(CultureInfo.InvariantCulture));
                            w.WriteAttributeString("customHeight", "1");
                        }
                        foreach (var (c, v) in cells)
                        {
                            w.WriteStartElement("c", Main); w.WriteAttributeString("r", ColName(c) + (r + 1).ToString(CultureInfo.InvariantCulture));
                            if (sh.FrozenRows > 0 && v is not DateOnly)
                            {
                                var style = sh.WarningCells.Contains((r,c)) ? 19 : r == 0 ? 3 : vertical ? 11 : header ? (sh.RightHeaders.Contains((r, c)) ? 18 : 4) : note ? 5 :
                                    v is XlsxFormula { Fraction: true } ? total ? 22 : r % 2 == 0 ? 20 : 21 :
                                    (total ? 8 : r % 2 == 0 ? 6 : 7) + (v is decimal ? 6 : v is string ? 0 : 9);
                                w.WriteAttributeString("s", style.ToString(CultureInfo.InvariantCulture));
                            }
                            switch (v)
                            {
                                case string s when sh.HeadRow == r:
                                    w.WriteAttributeString("s", "4"); w.WriteAttributeString("t", sharedStrings ? "s" : "inlineStr");
                                    if (sharedStrings) w.WriteElementString("v", Main, sstIndex[s].ToString(CultureInfo.InvariantCulture));
                                    else { w.WriteStartElement("is", Main); Text(w, s); w.WriteEndElement(); }
                                    break;
                                case string s when sharedStrings:
                                    w.WriteAttributeString("t", "s"); w.WriteElementString("v", Main, sstIndex[s].ToString(CultureInfo.InvariantCulture)); break;
                                case string s:
                                    w.WriteAttributeString("t", "inlineStr"); w.WriteStartElement("is", Main); Text(w, s); w.WriteEndElement(); break;
                                case XlsxFormula f:
                                    if (sh.FrozenRows == 0 && f.Fraction) w.WriteAttributeString("s", "3");
                                    if (f.Value is string) w.WriteAttributeString("t", "str");
                                    w.WriteElementString("f", Main, f.Text);
                                    w.WriteElementString("v", Main, f.Value as string ?? Convert.ToDouble(f.Value, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture)); break;
                                case DateOnly d:
                                    w.WriteAttributeString("s", "1"); w.WriteElementString("v", Main, Serial(d).ToString(CultureInfo.InvariantCulture)); break;
                                case bool b:
                                    w.WriteAttributeString("t", "b"); w.WriteElementString("v", Main, b ? "1" : "0"); break;
                                default:
                                    w.WriteElementString("v", Main, Convert.ToDouble(v, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture)); break;
                            }
                            w.WriteEndElement();
                        }
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                    if (sh.FilterRange is string filter) w.WriteRaw($"<autoFilter ref='{filter}'/>");
                    if (sh.Merges.Count > 0)
                    {
                        w.WriteStartElement("mergeCells", Main); w.WriteAttributeString("count", sh.Merges.Count.ToString(CultureInfo.InvariantCulture));
                        foreach (var m in sh.Merges) { w.WriteStartElement("mergeCell", Main); w.WriteAttributeString("ref", m); w.WriteEndElement(); }
                        w.WriteEndElement();
                    }
                    for (int bar=0; bar<sh.BarRanges.Count; ++bar)
                        w.WriteRaw($"<conditionalFormatting sqref='{sh.BarRanges[bar]}'><cfRule type='dataBar' priority='{bar+1}'><dataBar minLength='0' maxLength='100'><cfvo type='num' val='0'/><cfvo type='max'/><color rgb='FF74CFBE'/></dataBar></cfRule></conditionalFormatting>");
                    if (sh.Links.Count>0)
                    {
                        w.WriteStartElement("hyperlinks",Main);
                        foreach(var (address,target) in sh.Links)
                        {
                            w.WriteStartElement("hyperlink",Main);
                            w.WriteAttributeString("ref",address);
                            w.WriteAttributeString("location","'"+target.Tab.Replace("'","''")+"'!A"+target.Row);
                            w.WriteAttributeString("tooltip","Go to "+target.Tab);
                            w.WriteEndElement();
                        }
                        w.WriteEndElement();
                    }
                    if (sh.HeadRow is not null) w.WriteRaw("<pageSetup paperSize='9' orientation='landscape' fitToWidth='1' fitToHeight='0'/>");
                    if (sh.FrozenRows > 0)
                        w.WriteRaw("<printOptions horizontalCentered='1'/><pageMargins left='0.32' right='0.32' top='0.55' bottom='0.55' header='0.22' footer='0.22'/><pageSetup paperSize='9' orientation='" + (sh.IndexPage ? "portrait" : "landscape") + "' fitToWidth='1' fitToHeight='" + (sh.CompactPage ? "1" : sh.IndexPage ? "2" : "0") + "'/><headerFooter><oddHeader>&amp;LQUALITY   /   REGISTER&amp;R&amp;A</oddHeader><oddFooter>&amp;LREVIEW COPY&amp;R&amp;P / &amp;N</oddFooter></headerFooter>");
                    w.WriteEndElement();
                });
            }
        }
        return ms.ToArray();
    }

    // ------------------------------------------------------------------------------------------------ reading
    public sealed class Book
    {
        /// <summary>R128 (L12): the workbook stays packed; a sheet is unpacked while it is read, not kept beside its cells.</summary>
        internal byte[] File = []; internal readonly Dictionary<string, int> Parts = new(StringComparer.Ordinal);
        internal T? Part<T>(string path, Func<Stream, T> read) where T : class
        {
            if (!Parts.TryGetValue(path, out var at)) return null;
            using var zip = new ZipArchive(new MemoryStream(File, false), ZipArchiveMode.Read); using var s = zip.Entries[at].Open(); return read(s);
        }
        /// <summary>R128 (M1): the number formats by the style number of a cell; null where the number is shown as it is.</summary>
        internal XlsxNumberFormat?[] Formats = []; private int _cells; private long _text;
        internal readonly Dictionary<string, string> SheetPaths = new(StringComparer.Ordinal);
        internal readonly List<string> Shared = [];
        private readonly Dictionary<string, Grid> _cache = new(StringComparer.Ordinal);
        public bool Date1904 { get; internal set; }
        public IReadOnlyList<string> SheetNames => SheetPaths.Keys.ToList();
        public bool HasSheet(string name) => SheetPaths.ContainsKey(name);
        public DateOnly DateOf(double serial) => Date1904 ? new DateOnly(1904, 1, 1).AddDays((int)Math.Round(serial)) : FromSerial(serial);

        /// <summary>The sheet's cells; problems (a cell or row given twice) are listed in <see cref="Grid.Bad"/>.</summary>
        public Grid Sheet(string name)
        {
            if (_cache.TryGetValue(name, out var g)) return g;
            if (!SheetPaths.TryGetValue(name, out var path)) throw new InvalidDataException($"The workbook has no \"{name}\" sheet.");
            g = Part(path, s => Read(name, s)) ?? throw new InvalidDataException($"The \"{name}\" sheet is missing from the workbook file.");
            return _cache[name] = g;
        }
        private Grid Read(string name, Stream raw)
        {
            var g = new Grid(name); using var xr = XmlReader.Create(raw, Settings);
            var row = -1; var shared = new Dictionary<string, (string Text, int Row, int Col)>(StringComparer.Ordinal); var copies = new List<(int Row, int Col, string Si)>();
            InvalidDataException Large(string what) => new($"The workbook has {what}. It was not read.");
            void Kept(string? text) { if (text is not null && (_text += text.Length) > MaxText) throw Large("too much text"); }
            while (xr.Read())
            {
                if (xr.NodeType != XmlNodeType.Element) continue;
                if (xr.LocalName == "row")
                {
                    row = int.TryParse(xr.GetAttribute("r"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var rr) ? rr - 1 : row + 1;
                    if (g.SeenRows.Count > MaxRows) throw Large($"more than {MaxRows} rows on \"{name}\"");
                    if (!g.SeenRows.Add(row) && g.Bad.Count < 500) g.Bad.Add($"{name}!row {row + 1} appears twice");
                    continue;
                }
                if (xr.LocalName == "mergeCell") { if (xr.GetAttribute("ref") is string mref) { if (g.Merges.Count >= MaxMerges) throw Large($"more than {MaxMerges} merged ranges on \"{name}\""); g.Merges.Add(mref); } continue; }
                if (xr.LocalName != "c") continue;
                var cref = xr.GetAttribute("r") ?? ""; var type = xr.GetAttribute("t"); var style = xr.GetAttribute("s");
                bool hasF = false; string? v = null, f = null, fType = null, fShared = null; var inline = new StringBuilder();
                if (!xr.IsEmptyElement)
                    using (var sub = xr.ReadSubtree())
                    {
                        // B4 (Astra H3): ReadElementContentAsString already moves past the element, so the loop must not Read()
                        // again after it: on compact XML (no whitespace between elements, as Excel saves) that skipped the next node.
                        var inIs = false; var rph = 0;
                        sub.Read();
                        while (!sub.EOF)
                        {
                            if (sub.NodeType == XmlNodeType.EndElement && sub.LocalName == "is") inIs = false;
                            else if (sub.NodeType == XmlNodeType.EndElement && sub.LocalName == "rPh") rph--;
                            else if (sub.NodeType == XmlNodeType.Element)
                            {
                                if (sub.LocalName == "f") { hasF = true; fType = sub.GetAttribute("t"); fShared = sub.GetAttribute("si"); f = sub.ReadElementContentAsString(); continue; }
                                else if (sub.LocalName == "is") inIs = !sub.IsEmptyElement;
                                else if (sub.LocalName == "rPh" && !sub.IsEmptyElement) rph++;
                                else if (sub.LocalName == "v") { v = sub.ReadElementContentAsString(); continue; }
                                else if (sub.LocalName == "t" && inIs && rph == 0) { inline.Append(sub.ReadElementContentAsString()); continue; }
                            }
                            sub.Read();
                        }
                    }
                var letters = new string(cref.TakeWhile(char.IsLetter).ToArray());
                var col = ColIndex(letters);
                var r = int.TryParse(cref[letters.Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var rn) ? rn - 1 : row;
                object? val = type switch
                {
                    "s" => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var si) && si >= 0 && si < Shared.Count ? Shared[si] : new XlsxBad("invalid text reference"),
                    "inlineStr" => inline.ToString(),
                    "str" => v ?? "",
                    "b" => v == "1",
                    "e" => Error(v),
                    _ when hasF && string.IsNullOrEmpty(v) => new XlsxBad("formula without a saved value (open and save the workbook in Excel)", NoResult: true),
                    _ => string.IsNullOrEmpty(v) ? null : double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : new XlsxBad("not a number"),
                };
                if (col < 0 || r < 0 || col >= MaxCols || r >= MaxRows) continue;
                if (g.Cells.ContainsKey((r, col)) && g.Bad.Count < 500) g.Bad.Add($"{name}!{cref} appears twice");
                if (val is null) continue;
                if (++_cells > MaxCells) throw Large($"more than {MaxCells} filled cells");
                g.Cells[(r, col)] = val; if (type is not "s") Kept(val as string);
                if (val is double && int.TryParse(style, NumberStyles.None, CultureInfo.InvariantCulture, out var xf) && xf < Formats.Length && Formats[xf] is { } shown) g.Formats[(r, col)] = shown;
                if (!hasF) continue;
                Kept(f);
                if (fType == "shared" && fShared is not null)
                {
                    if (!string.IsNullOrEmpty(f)) { shared[fShared] = (f, r, col); g.Formulas[(r, col)] = new(f); }
                    else copies.Add((r, col, fShared));
                }
                else g.Formulas[(r, col)] = new(f ?? "", Unsupported: fType is null or "normal" ? null : "an array formula or a data table");
            }
            foreach (var (r, c, si) in copies) g.Formulas[(r, c)] = shared.TryGetValue(si, out var of) ? new(of.Text, r - of.Row, c - of.Col) : new("", Unsupported: "a shared formula whose text is missing");
            return g;
        }
        private static XlsxBad Error(string? v) => v is "#REF!" or "#DIV/0!" or "#VALUE!" or "#N/A" or "#NAME?" or "#NUM!" or "#NULL!" ? new($"an Excel error value ({v})", v) : new("an Excel error value", "#ERROR!");
    }

    public sealed class Grid(string name)
    {
        public string Name { get; } = name;
        public Dictionary<(int Row, int Col), object> Cells { get; } = new();
        /// <summary>R128 (M3): the formulas of the filled cells.</summary>
        public Dictionary<(int Row, int Col), XlsxReadFormula> Formulas { get; } = new();
        /// <summary>R128 (M1): number formats that show something else than the number itself (a percentage, a date, nothing).</summary>
        internal Dictionary<(int Row, int Col), XlsxNumberFormat> Formats { get; } = new();
        public List<string> Bad { get; } = [];
        public List<string> Merges { get; } = [];
        internal HashSet<int> SeenRows { get; } = [];
        public object? this[int row, int col] => Cells.TryGetValue((row, col), out var v) ? v : null;
        public string Text(int row, int col) => this[row, col] switch { null => "", string s => Ws(s), double d => d.ToString(CultureInfo.InvariantCulture), bool b => b ? "TRUE" : "FALSE", _ => "" };
        public int MaxRow => Cells.Count == 0 ? -1 : Cells.Keys.Max(k => k.Row);
        /// <summary>Merged ranges as 0-based (top, left, bottom, right); a bad reference is skipped.</summary>
        public IReadOnlyList<(string Ref, int Top, int Left, int Bottom, int Right)> MergeRanges()
        {
            if (_ranges is null || _rangesOf != Merges.Count) { _ranges = Ranges().ToList(); _rangesOf = Merges.Count; }   // asked for once a column
            return _ranges;
        }
        private List<(string Ref, int Top, int Left, int Bottom, int Right)>? _ranges; private int _rangesOf;
        private IEnumerable<(string Ref, int Top, int Left, int Bottom, int Right)> Ranges()
        {
            foreach (var m in Merges)
            {
                var p = m.Split(':');
                if (p.Length != 2 || !TryRef(p[0], out var a) || !TryRef(p[1], out var b)) continue;
                yield return (m, Math.Min(a.Row, b.Row), Math.Min(a.Col, b.Col), Math.Max(a.Row, b.Row), Math.Max(a.Col, b.Col));
            }
        }
        private static bool TryRef(string r, out (int Row, int Col) at)
        {
            var letters = new string(r.TakeWhile(char.IsLetter).ToArray());
            at = (int.TryParse(r[letters.Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n - 1 : -1, ColIndex(letters));
            return at is { Row: >= 0 and < MaxRows, Col: >= 0 and < MaxCols };
        }
    }

    /// <summary>Whitespace runs collapsed to one space, trimmed (as the dashboard reads headings).</summary>
    public static string Ws(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    internal static readonly XmlReaderSettings Settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreWhitespace = false, CloseInput = true };

    /// <summary>Reads a workbook. Refuses a file that is not a workbook, is too large, or unpacks beyond the limits (zip bomb).</summary>
    public static Book Read(Stream input)
    {
        using var buf = new MemoryStream();
        var tmp = new byte[81920]; int n; long total = 0;
        while ((n = input.Read(tmp, 0, tmp.Length)) > 0) { total += n; if (total > MaxFile) throw new InvalidDataException($"The workbook is larger than {MaxFile / 1048576} MB."); buf.Write(tmp, 0, n); }
        buf.Position = 0;
        ZipArchive zip;
        try { zip = new ZipArchive(buf, ZipArchiveMode.Read, leaveOpen: true); }
        catch (InvalidDataException) { throw new InvalidDataException("This file is not an Excel workbook (.xlsx or .xlsm)."); }
        var book = new Book { File = buf.ToArray() }; long unpacked = 0;
        using (zip)
        {
            var at = -1;
            foreach (var e in zip.Entries)
            {
                at++;
                var path = e.FullName;
                if (!(path == "xl/workbook.xml" || path == "xl/_rels/workbook.xml.rels" || path == "xl/sharedStrings.xml" || path == "xl/styles.xml" || path.StartsWith("xl/worksheets/", StringComparison.Ordinal) && path.EndsWith(".xml", StringComparison.Ordinal))) continue;
                if (e.Length > MaxPart) throw new InvalidDataException("A sheet in the workbook is too large to read.");
                using var s = e.Open(); long part = 0;
                while ((n = s.Read(tmp, 0, tmp.Length)) > 0)
                {
                    unpacked += n; part += n;
                    if (part > MaxPart || unpacked > MaxTotal) throw new InvalidDataException("A sheet in the workbook unpacks to more than the limit; it was not read.");
                }
                book.Parts[path] = at;
            }
        }
        if (!book.Parts.ContainsKey("xl/workbook.xml")) throw new InvalidDataException("This file is not an Excel workbook (.xlsx or .xlsm).");
        var targets = new Dictionary<string, string>(StringComparer.Ordinal);
        book.Part("xl/_rels/workbook.xml.rels", rels =>
        {
            using (var xr = XmlReader.Create(rels, Settings))
                while (xr.Read()) if (xr.NodeType == XmlNodeType.Element && xr.LocalName == "Relationship" && xr.GetAttribute("Id") is string id && xr.GetAttribute("Target") is string t) targets[id] = t;
            return targets;
        });
        book.Part("xl/workbook.xml", wb =>
        {
            using var xr = XmlReader.Create(wb, Settings);
            while (xr.Read())
            {
                if (xr.NodeType != XmlNodeType.Element) continue;
                if (xr.LocalName == "workbookPr" && xr.GetAttribute("date1904") is "1" or "true") book.Date1904 = true;
                if (xr.LocalName == "sheet" && xr.GetAttribute("name") is string name)
                {
                    var rid = xr.GetAttribute("id", RelNs);
                    if (rid is null || !targets.TryGetValue(rid, out var t)) continue;
                    book.SheetPaths[name] = t.StartsWith('/') ? t[1..] : "xl/" + (t.StartsWith("./", StringComparison.Ordinal) ? t[2..] : t);
                }
            }
            return targets;
        });
        book.Formats = book.Part("xl/styles.xml", XlsxNumberFormat.Read) ?? [];
        book.Part("xl/sharedStrings.xml", ss =>
        {
            using (var xr = XmlReader.Create(ss, Settings))
            {
                long text = 0;
                // B4 (Astra H3): no Read() after ReadElementContentAsString (it is already past the element); on compact XML the
                // old loop skipped the </si> that followed a <t>, so texts were lost and later shared-string numbers shifted.
                StringBuilder? cur = null; var depthRph = 0;
                xr.Read();
                while (!xr.EOF)
                {
                    if (xr.NodeType == XmlNodeType.Element && xr.LocalName == "si") { if (xr.IsEmptyElement) book.Shared.Add(""); else cur = new StringBuilder(); }
                    else if (xr.NodeType == XmlNodeType.Element && xr.LocalName == "rPh" && !xr.IsEmptyElement) depthRph++;
                    else if (xr.NodeType == XmlNodeType.EndElement && xr.LocalName == "rPh") depthRph--;
                    else if (xr.NodeType == XmlNodeType.Element && xr.LocalName == "t" && cur is not null && depthRph == 0) { var part = xr.ReadElementContentAsString(); text += part.Length; if (text > MaxText) throw new InvalidDataException("The workbook has too much text. It was not read."); cur.Append(part); continue; }
                    else if (xr.NodeType == XmlNodeType.EndElement && xr.LocalName == "si" && cur is not null) { book.Shared.Add(cur.ToString()); cur = null; }
                    if (book.Shared.Count > MaxCells) throw new InvalidDataException("The workbook has too many texts. It was not read.");
                    xr.Read();
                }
            }
            return targets;
        });
        return book;
    }
}
