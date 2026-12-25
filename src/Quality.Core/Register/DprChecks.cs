using System.Globalization;
using System.Text.RegularExpressions;

namespace Quality.Core.Register;

/// <summary>
/// R128 (M1, M3). What was looked at in a DPR workbook beside its counts, and what is still open. A failed check is a <see cref="DprControl"/> of the
/// month and stops the all-clear; the points here do not say that a count is wrong, but the workbook is not clean while one is open.
/// </summary>
/// <param name="Formulas">formulas behind the figures that were read</param>
/// <param name="Verified">those that were worked out again and give their saved result, from the cells they should use</param>
/// <param name="Open">what needs a person: a rate saved as text, a rate without its percent format, a formula that could not be worked out, an Excel error</param>
public sealed record DprChecks(int Formulas, int Verified, IReadOnlyList<DprControl> Open)
{
    public static readonly DprChecks None = new(0, 0, []);
    public bool Has(string kind) => Open.Any(x => x.Kind == kind);
}

/// <summary>R128. The outcome of reading and comparing a workbook, one of these and never two. "Calculated" is said only when every formula behind
/// the figures was worked out again; a figure that merely agrees with the counts is "Saved values reconciled".</summary>
public static class DprOutcome
{
    public const string Calculated = "calculated", Saved = "saved", FormulasOpen = "formulas_open", Errors = "errors", Review = "review", Differs = "differs", Nothing = "nothing";
    public static bool IsClean(string code) => code is Calculated or Saved;
    public static string Of(ReconSummary s)
    {
        bool Any(params string[] kinds) => s.Controls.Any(c => kinds.Contains(c.Kind));
        if (Any(DprControl.Fails, DprControl.Unknown, DprControl.Error) || s.Checks.Has(DprControl.Error)) return Errors;
        if (s.Controls.Count > 0 || s.Checks.Has(DprControl.Review)) return Review;
        if (s.Problems > 0) return Differs;
        if (s.Compared == 0) return Nothing;
        return s.Checks.Has(DprControl.Unverified) ? FormulasOpen : s.Checks.Formulas > 0 ? Calculated : Saved;
    }
    public static string Title(string code) => code switch
    {
        Calculated => "Calculation reconciled", Saved => "Saved values reconciled", FormulasOpen => "Formula verification incomplete", Errors => "Workbook contains errors", Review => "Workbook requires review",
        Differs => "Figures differ from the register", _ => "Nothing compared",
    };
    /// <summary>What was checked, in one sentence, so that no more is claimed than was done.</summary>
    public static string Meaning(string code) => code switch
    {
        Calculated => "The saved figures agree, and every formula behind them was worked out again and gives its saved result.",
        Saved => "The saved figures agree. The sheets hold typed values and no formulas, so there was no formula to check.",
        FormulasOpen => "The saved figures agree, but not every formula could be worked out again. Those results were read as saved, not confirmed.",
        Errors => "The workbook has failed checks or Excel errors. Correct them and compare again.",
        Review => "The workbook has points that a person must look at before its figures are used.",
        Differs => "The workbook is consistent in itself, but figures differ from the register.",
        _ => "No figure was compared.",
    };
}

/// <summary>R128 (M1): a rate as the sheet shows it, against the rate that follows from the counts.</summary>
internal static class DprRate
{
    /// <summary>Half of the last digit of a percentage with two decimals, and a little for the binary fraction.</summary>
    private const double Points = 0.0051;
    private static readonly Regex Percentage = new(@"^([+-]?(?:\d+(?:[.,]\d*)?|[.,]\d+))\s*(%?)$", RegexOptions.CultureInvariant);

    /// <param name="percentHeading">the heading says that the column is in per cent</param>
    /// <param name="made">the production the rate may be taken over; the first is the right one, and is named when the rate is wrong</param>
    /// <param name="strict">a rate that does not follow from the counts fails; otherwise it is a point to look at (a sheet whose basis is not confirmed)</param>
    internal static void Check(Xlsx.Grid g, int r, int c, string name, bool percentHeading, long lost, IReadOnlyList<long?> made, bool strict, bool blankMatters, Action<string, string, string?, string?> fails, Action<string, string, string?, string?> open, Action<string> note, string? gross = null, long? grossMade = null)
    {
        var v = g[r, c]; var cell = $"{g.Name}!{Xlsx.ColName(c)}{r + 1}"; var bases = made.Where(x => x > 0).Select(x => 100d * lost / x!.Value).ToList();
        void Wrong(string why, string? had, string? right) { if (strict) fails(DprControl.Fails, why, had, right); else open(DprControl.Review, why, had, right); }
        if (v is string t0 && (t0.Trim() is "" or "-" or "--" or "—" or "–")) v = null;
        if (v is XlsxBad bad)
        {
            if (bad.NoResult) return;   // named with the formulas
            if (bases.Count > 0 && strict) fails(DprControl.Error, $"{name}: {bad.Reason}", bad.Error, P(bases[0])); else open(DprControl.Error, $"{name}: {bad.Reason}. It was not used.", bad.Error, bases.Count > 0 ? P(bases[0]) : null);
            return;
        }
        if (bases.Count == 0)
        {
            if (v is null) return;
            if (v is double z) { if (lost > 0 || z != 0) note($"{cell}: {name} shows {N(z)} but there is no production to divide by. It was not used."); if (lost == 0 && z == 0) return; }
            open(DprControl.Review, $"{name} is shown, but there is no production to divide by", Shown(g, r, c, v), null); return;
        }
        var right = bases[0];
        if (v is null) { if (blankMatters) open(DprControl.Review, $"{name} is blank, although there is production", null, P(right)); return; }
        bool Same(double points) => bases.Any(b => Math.Abs(points - b) < Points);
        if (v is string t)
        {
            var m = Percentage.Match(t.Trim());
            if (!m.Success || !double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var typed)) { open(DprControl.Review, $"{name} is text that cannot be read as a percentage", Cut(t), P(right)); return; }
            if (Same(typed)) open(DprControl.Review, $"{name} is saved as text, not as a number; it is right now, but no formula can use or renew it", Cut(t), P(right));
            else fails(DprControl.Fails, $"{name} is saved as text and does not follow from the counts of the day", Cut(t), P(right));
            return;
        }
        if (v is not double d) { open(DprControl.Review, $"{name} is not a number", Shown(g, r, c, v), P(right)); return; }
        var show = g.Formats.TryGetValue((r, c), out var format) ? format.Show(d) : new(XlsxNumberFormat.Kind.Number, d); var had = Shown(g, r, c, v);
        void Warn() { if (right > 100 + Points) note($"{cell}: {name} is above 100% ({P(right)}): more rejects than wheels. Check the deduction and the counts."); }
        switch (show.Kind)
        {
            case XlsxNumberFormat.Kind.Hidden when d == 0 && Same(0): return;   // a format that leaves zeros empty
            case XlsxNumberFormat.Kind.Date or XlsxNumberFormat.Kind.Hidden or XlsxNumberFormat.Kind.Other:
                if (Same(100 * d) || Same(d)) open(DprControl.Review, $"{name} has a number format that does not show a percentage", had, P(right)); else Wrong($"{name} does not follow from the counts of the day", had, P(right));
                return;
            case XlsxNumberFormat.Kind.Percent when Same(show.Value): Warn(); return;
            case XlsxNumberFormat.Kind.Number when Same(show.Value):
                if (percentHeading) Warn(); else open(DprControl.Review, $"{name}: neither the heading nor the cell says that this is a percentage", had, P(right));
                return;
            // a fraction without its percent format: 0.0295 under "MR %" reads as 0.03%. The value is right, what the sheet shows is not certain
            case XlsxNumberFormat.Kind.Number when Same(100 * show.Value): open(DprControl.Review, $"{name} is a fraction without a percent format; under a percentage heading it reads a hundred times too low", had, P(right)); return;
        }
        var over = gross is not null && grossMade > 0 ? 100d * lost / grossMade.Value : double.NaN; var points = show.Value;
        if (Math.Abs(points - over) < Points || show.Kind == XlsxNumberFormat.Kind.Number && Math.Abs(100 * points - over) < Points) { Wrong($"{name} is {gross}", had, P(right)); return; }
        // a hundred times too high or too low is an error of the display on either kind of sheet
        if (bases.Any(b => b != 0 && Math.Abs(points / 100 - b) < Points)) fails(DprControl.Fails, $"{name} is shown a hundred times too high", had, P(right));
        else if (bases.Any(b => b != 0 && Math.Abs(points * 100 - b) < Points)) fails(DprControl.Fails, $"{name} is shown a hundred times too low", had, P(right));
        else Wrong($"{name} does not follow from the counts of the day", had, P(right));
    }

    internal static string Shown(Xlsx.Grid g, int r, int c, object? v)
    {
        if (v is not double d) return v switch { null => "", XlsxBad b => b.Reason, string s => Cut(s), bool b => b ? "TRUE" : "FALSE", _ => "" };
        if (!g.Formats.TryGetValue((r, c), out var f)) return N(d);
        var s1 = f.Show(d);
        return s1.Kind switch { XlsxNumberFormat.Kind.Percent => P(s1.Value), XlsxNumberFormat.Kind.Number => N(s1.Value), _ => $"{N(d)} (format {Cut(f.Code)})" };
    }
    private static string Cut(string s) => s.Length <= 40 ? s : s[..40];
    private static string N(double d) => d.ToString("0.######", CultureInfo.InvariantCulture);
    private static string P(double points) => (points == 0 || Math.Abs(points) >= 0.01 ? points.ToString("0.00", CultureInfo.InvariantCulture) : points.ToString("0.######", CultureInfo.InvariantCulture)) + "%";
}

/// <summary>R128 (M3): the formulas behind the figures that were read. Each one is worked out again from the saved values of the cells it names
/// (<see cref="XlsxCalc"/>); where the layout says which cells a figure is made from, its references are compared with them too.</summary>
internal sealed class DprFormulas(Xlsx.Book book, Action<string, string, string, string?, string?> fails, Action<string, string, string, string?, string?> open)
{
    private readonly XlsxCalc _calc = new(book);
    private readonly HashSet<(string Sheet, int Row, int Col)> _seen = [];
    private readonly Queue<(string Sheet, int Row, int Col, bool Read)> _next = new();
    private readonly Dictionary<(string Sheet, string Why), (string First, int Count)> _unverified = [];
    /// <summary>The cells a calculated figure is made from: its numerator and denominator on the same row. Null for a figure that is only worked out again.</summary>
    public Func<string, int, int, (string Name, int[] Allowed, int Needed)?> Expected { get; init; } = (_, _, _) => null;
    /// <summary>The first and the last data row that a total in this cell must add up (a "till date" row may stop early); null when the cell is no total.</summary>
    public Func<string, int, int, (int First, int Last)?> TotalOf { get; init; } = (_, _, _) => null;
    public int Formulas { get; private set; }
    public int Verified { get; private set; }

    public void Add(Xlsx.Grid g, Func<int, int, bool> read)
    {
        foreach (var (r, c) in g.Formulas.Keys.Where(k => read(k.Row, k.Col)).OrderBy(k => k.Row).ThenBy(k => k.Col)) if (_seen.Add((g.Name, r, c))) _next.Enqueue((g.Name, r, c, true));
    }

    public void Run()
    {
        while (_next.TryDequeue(out var at))
        {
            var g = book.Sheet(at.Sheet); var f = g.Formulas[(at.Row, at.Col)]; var where = $"{g.Name}!{Xlsx.ColName(at.Col)}{at.Row + 1}"; Formulas++;
            var saved = g[at.Row, at.Col]; var x = _calc.Of(g.Name, at.Row, at.Col, f);
            void Later(string why) { var key = (g.Name, why); _unverified[key] = _unverified.TryGetValue(key, out var had) ? (had.First, had.Count + 1) : (where, 1); }
            foreach (var a in x.Refs) Follow(a);
            if (saved is XlsxBad { Error: not null } shown)
            {
                // the reader names an error in a cell it counts, and the check of the rates one in a rate; an error behind them is named here
                if (x.Broken) open(DprControl.Error, where, "the formula has a broken reference (#REF!)", shown.Error, null); else if (!at.Read) open(DprControl.Error, where, $"a cell that a figure is made from shows {shown.Error}", shown.Error, null);
                continue;
            }
            if (x.Broken) { fails(DprControl.Error, where, "the formula has a broken reference (#REF!); its saved result cannot be renewed", Text(saved), "#REF!"); continue; }
            if (x.Unsupported is not null) { Later(saved is XlsxBad ? $"the formula has no saved result, and {x.Unsupported}" : x.Unsupported); continue; }
            if (saved is XlsxBad)
            {
                if (x.Value is XlsxBad { Error: { } wrong }) fails(DprControl.Error, where, "the formula has no saved result and gives an Excel error", null, wrong);
                else Later("the formula has no saved result; open and save the workbook in Excel");
                continue;
            }
            if (!Same(saved, x.Value))
            {
                fails(x.Value is XlsxBad ? DprControl.Error : DprControl.Fails, where, x.Value is XlsxBad { Error: { } now } ? $"the formula gives {now}; the saved result is an old one" : "the saved result does not follow from the formula", Text(saved), Text(x.Value)); continue;
            }
            if (Structure(g.Name, at.Row, at.Col, where, x)) Verified++;
        }
        if (_cut) open(DprControl.Unverified, DprSheets.Trends + "!A1", "the workbook has more formulas behind its figures than are worked out again; the others were not checked", null, null);
        foreach (var ((_, why), (first, count)) in _unverified) open(DprControl.Unverified, first, $"{(why.StartsWith("the ", StringComparison.Ordinal) ? why : "the formula was not checked: " + why)}{(count > 1 ? $" ({count} cells of this sheet, the first is named)" : "")}", null, null);
    }

    private void Follow(XlsxCalc.Ref a)
    {
        var name = book.SheetNames.FirstOrDefault(x => x.Equals(a.Sheet, StringComparison.OrdinalIgnoreCase)); if (name is null) return; if (_seen.Count > 400_000) { _cut = true; return; }
        Xlsx.Grid g; try { g = book.Sheet(name); } catch (Exception e) when (e is InvalidDataException or System.Xml.XmlException) { return; }
        if (g.Formulas.Count == 0) return;
        if (a.One) { if (g.Formulas.ContainsKey((a.Top, a.Left)) && _seen.Add((name, a.Top, a.Left))) _next.Enqueue((name, a.Top, a.Left, false)); return; }
        if (!_ranges.Add((name, a.Top, a.Left, a.Bottom, a.Right))) return;
        if ((_look -= Math.Min(g.Formulas.Count, (long)(a.Bottom - a.Top + 1) * (a.Right - a.Left + 1))) < 0) { _cut = true; return; }   // a workbook made to keep the server busy
        if ((long)(a.Bottom - a.Top + 1) * (a.Right - a.Left + 1) > g.Formulas.Count)
        { foreach (var k in g.Formulas.Keys.Where(k => k.Row >= a.Top && k.Row <= a.Bottom && k.Col >= a.Left && k.Col <= a.Right)) if (_seen.Add((name, k.Row, k.Col))) _next.Enqueue((name, k.Row, k.Col, false)); }
        else for (var r = a.Top; r <= a.Bottom; r++) for (var c = a.Left; c <= a.Right; c++) if (g.Formulas.ContainsKey((r, c)) && _seen.Add((name, r, c))) _next.Enqueue((name, r, c, false));
    }
    private readonly HashSet<(string, int, int, int, int)> _ranges = []; private long _look = 20_000_000; private bool _cut;

    /// <summary>The value is right; is it made from the right cells? Two different figures can be equal on one day.</summary>
    private bool Structure(string sheet, int row, int col, string where, XlsxCalc.Result x)
    {
        if (TotalOf(sheet, row, col) is var (first, last) && x.Refs.Where(a => a.Sheet == sheet && !a.One && a.Left <= col && a.Right >= col && a.Top <= last).ToList() is { Count: > 0 } own)
        {
            // rows with figures that are left out make the total wrong, which the reader names; an empty row left out is wrong as soon as it is filled in
            int from = own.Min(a => a.Top), to = own.Max(a => a.Bottom);
            if (from > first || to < last) { open(DprControl.Review, where, $"the total adds rows {from + 1} to {to + 1}, but the days are on rows {first + 1} to {last + 1}; a count entered on a row left out would be missing", null, null); return false; }
        }
        if (Expected(sheet, row, col) is not { } want || x.Refs.Any(a => a.Sheet != sheet || !a.One || a.Top != row)) return true;   // from elsewhere: the value was checked against the counts
        string Names(IEnumerable<int> of) => string.Join(", ", of.Select(c => $"{Xlsx.ColName(c)}{row + 1}"));
        var other = x.Refs.Select(a => a.Left).Where(c => !want.Allowed.Contains(c)).Distinct().Order().ToList();
        if (other.Count > 0) { fails(DprControl.Fails, where, $"the formula of {want.Name} uses {Names(other)}, which this figure is not made from; it is right today only by chance", Names(x.Refs.Select(a => a.Left).Distinct().Order()), Names(want.Allowed)); return false; }
        if (want.Needed >= 0 && x.Refs.All(a => a.Left != want.Needed)) { open(DprControl.Review, where, $"the formula of {want.Name} does not use its production ({Names([want.Needed])})", null, null); return false; }
        return true;
    }

    private static bool Same(object? saved, object? now) => (saved ?? "", now ?? "") switch
    {
        (double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b))), (bool a, bool b) => a == b, (string a, string b) => a == b, _ => false,
    };
    private static string Text(object? v) => v switch { null => "", double d => d.ToString("0.########", CultureInfo.InvariantCulture), string s => s.Length > 40 ? s[..40] : s == "" ? "(empty)" : s, bool b => b ? "TRUE" : "FALSE", XlsxBad b => b.Error ?? b.Reason, _ => "" };
}
