using System.Globalization;
using System.Xml;

namespace Quality.Core.Register;

/// <summary>
/// R128 (M1): what a number format makes of a number. 2.95 is a rate of 2.95% in a cell formatted 0.00, and 295.00% in a cell formatted 0.00%;
/// the number alone does not say which. Only what decides the size and the kind of the figure is read: percent signs, thousands commas, a
/// percent sign written as text, dates, and sections that hide the number. Decimals, colours and spacing change neither.
/// </summary>
public sealed class XlsxNumberFormat
{
    public enum Kind { Number, Percent, Date, Hidden, Other }
    /// <param name="Value">the number as it is shown, without rounding: 0.0295 as 2.95 under 0.00%</param>
    public readonly record struct Display(Kind Kind, double Value);
    private sealed record Section(Kind Kind, double Times, Func<double, bool>? When);

    public string Code { get; }
    private readonly List<Section> _sections;
    private XlsxNumberFormat(string code) { Code = code; _sections = [.. Split(code).Take(4).Select(Parse)]; }

    /// <summary>The format, or null for one that shows the number as it is.</summary>
    public static XlsxNumberFormat? Of(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Length > 400 || code.Trim().Equals("General", StringComparison.OrdinalIgnoreCase)) return null;
        var f = new XlsxNumberFormat(code);
        return f._sections.All(s => s is { Kind: Kind.Number, Times: 1 }) ? null : f;
    }

    public Display Show(double v)
    {
        var s = _sections;
        Section? pick;
        if (s.Any(x => x.When is not null)) pick = s.FirstOrDefault(x => x.When?.Invoke(v) == true) ?? s.Where((x, i) => x.When is null && i < 3).LastOrDefault();
        else pick = v < 0 && s.Count > 1 ? s[1] : v == 0 && s.Count > 2 ? s[2] : s[0];
        return pick is null ? new(Kind.Hidden, v) : new(pick.Kind, v * pick.Times);
    }

    private static List<string> Split(string code)
    {
        var parts = new List<string>(); var start = 0; char? until = null;
        for (var i = 0; i < code.Length; i++)
        {
            var ch = code[i];
            if (until is not null) { if (ch == until) until = null; }
            else if (ch == '"') until = '"';
            else if (ch == '[') until = ']';
            else if (ch is '\\' or '_' or '*') i++;
            else if (ch == ';') { parts.Add(code[start..i]); start = i + 1; }
        }
        parts.Add(code[Math.Min(start, code.Length)..]); return parts;
    }

    private static Section Parse(string code)
    {
        double times = 1; bool digits = false, sign = false, date = false, other = false; var commas = 0; Func<double, bool>? when = null; var words = "";
        for (var i = 0; i < code.Length; i++)
        {
            var ch = code[i];
            if (ch == '"') { var end = code.IndexOf('"', i + 1); if (end < 0) end = code.Length; words += code[(i + 1)..end]; i = end; continue; }
            if (ch == '\\') { if (++i < code.Length) words += code[i]; continue; }
            if (ch is '_' or '*') { i++; continue; }
            if (ch == '[')
            {
                var end = code.IndexOf(']', i); if (end < 0) end = code.Length; var inside = code[(i + 1)..end].Trim(); i = end;
                if (inside.Length > 0 && inside[0] is '<' or '>' or '=') when = Condition(inside);
                else if (inside.ToLowerInvariant() is "h" or "hh" or "m" or "mm" or "s" or "ss") date = true;
                continue;
            }
            if (ch is '0' or '#' or '?') { digits = true; commas = 0; continue; }
            if (ch == ',') { if (digits) commas++; continue; }
            if (ch == '.') { if (commas > 0) { times /= Math.Pow(1000, commas); commas = 0; } continue; }
            if (ch == '%') { times *= 100; sign = true; continue; }
            if (ch is 'E' or 'e' && i + 1 < code.Length && code[i + 1] is '+' or '-') { other = true; i++; continue; }
            if (code.AsSpan(i).StartsWith("General", StringComparison.OrdinalIgnoreCase)) { digits = true; i += 6; continue; }
            if (ch == '/' && digits || ch == '@') { other = true; continue; }
            if (char.ToLowerInvariant(ch) is 'y' or 'm' or 'd' or 'h' or 's') { date = true; continue; }
            words += ch;
        }
        if (commas > 0) times /= Math.Pow(1000, commas);
        if (words.Contains('%')) sign = true;   // "2.95%" with the sign written as text: the number is not multiplied
        return new(date ? Kind.Date : !digits ? Kind.Hidden : other ? Kind.Other : sign ? Kind.Percent : Kind.Number, times, when);
    }

    private static Func<double, bool>? Condition(string c)
    {
        var op = new string(c.TakeWhile(x => x is '<' or '>' or '=').ToArray());
        if (!double.TryParse(c[op.Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return null;
        return op switch { "<" => v => v < n, "<=" => v => v <= n, ">" => v => v > n, ">=" => v => v >= n, "=" => v => v == n, "<>" => v => v != n, _ => null };
    }

    /// <summary>The number formats of the cell styles of a workbook (xl/styles.xml), by style number.</summary>
    internal static XlsxNumberFormat?[] Read(Stream styles)
    {
        var codes = new Dictionary<int, string>(); var ids = new List<int>(); var inXfs = false;
        using var xr = XmlReader.Create(styles, Xlsx.Settings);
        while (xr.Read())
        {
            if (xr.NodeType == XmlNodeType.EndElement && xr.LocalName == "cellXfs") inXfs = false;
            if (xr.NodeType != XmlNodeType.Element) continue;
            int Id() => int.TryParse(xr.GetAttribute("numFmtId"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;
            if (xr.LocalName == "numFmt" && codes.Count < 10_000) { if (xr.GetAttribute("formatCode") is string code) codes.TryAdd(Id(), code); }   // the first list is that of the cells
            else if (xr.LocalName == "cellXfs") inXfs = !xr.IsEmptyElement;
            else if (inXfs && xr.LocalName == "xf" && ids.Count < 70_000) ids.Add(Id());
        }
        var made = new Dictionary<int, XlsxNumberFormat?>();
        return [.. ids.Select(id => made.TryGetValue(id, out var f) ? f : made[id] = Of(codes.GetValueOrDefault(id) ?? BuiltIn(id)))];
    }
    /// <summary>The formats that Excel gives a number and does not write out. Those left out show the number as it is.</summary>
    private static string? BuiltIn(int id) => id switch
    {
        9 => "0%", 10 => "0.00%", 11 => "0.00E+00", 12 => "# ?/?", 13 => "# ??/??", >= 14 and <= 17 => "d-mmm-yy", >= 18 and <= 21 => "h:mm:ss", 22 => "m/d/yy h:mm", 45 or 46 or 47 => "mm:ss", 48 => "##0.0E+0", 49 => "@",
        >= 27 and <= 36 or >= 50 and <= 58 => "d-mmm-yy", _ => null,   // the dates of the East Asian lists
    };
}
