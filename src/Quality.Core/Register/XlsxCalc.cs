using System.Globalization;

namespace Quality.Core.Register;

/// <summary>
/// R128 (M3): works a formula of a workbook out again from the saved values of the cells it names, to see whether its own saved result still
/// follows from it. Each formula is worked out on its own, so a wrong one is named where it stands. It knows the arithmetic and the plain
/// functions of a rejection sheet; anything else (another function, a name, an array, a link to another workbook) is said to be
/// unverified, never guessed. No macro is run, no link is opened, and nothing is written.
/// </summary>
public sealed class XlsxCalc(Xlsx.Book book)
{
    /// <summary>A reference of a formula, with the sheet it is on. One cell: Top = Bottom, Left = Right.</summary>
    public readonly record struct Ref(string Sheet, int Top, int Left, int Bottom, int Right) { public bool One => Top == Bottom && Left == Right; }
    /// <param name="Value">what the formula gives: null, a number, text, true or false, or <see cref="XlsxBad"/> for an Excel error</param>
    /// <param name="Unsupported">why the formula was not worked out; then Value says nothing</param>
    public sealed record Result(object? Value, string? Unsupported, IReadOnlyList<Ref> Refs, bool External, bool Broken, Node? Tree);

    // ---- the parsed formula
    public abstract record Node;
    public sealed record Num(double V) : Node;
    public sealed record Str(string V) : Node;
    public sealed record Bool(bool V) : Node;
    public sealed record Err(string V) : Node;
    public sealed record Area(string? Sheet, int R1, int C1, int R2, int C2, bool Dr1, bool Dc1, bool Dr2, bool Dc2) : Node;   // D: a "$" fixes it
    public sealed record Unary(char Op, Node A) : Node;
    public sealed record Binary(string Op, Node A, Node B) : Node;
    public sealed record Call(string Name, IReadOnlyList<Node> Args) : Node;
    private sealed class Unknown(string why) : Exception(why);

    private readonly Dictionary<string, (Node? Tree, string? Why, bool External, bool Broken)> _parsed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Xlsx.Grid?> _grids = new(StringComparer.OrdinalIgnoreCase);
    private long _left = 20_000_000, _steps = 60_000_000;   // cells looked at, and parts and characters worked on, over the whole workbook
    private const int MaxText = 32_767, MaxFormula = 8192, MaxNumber = 400;   // Excel's own limits for the text of a cell and of a formula; no number is written longer than the third
    /// <summary>Paid before the work is done: a small file made to keep the server busy is stopped, and its formulas are named as not checked.</summary>
    private static void Pay(ref long of, long n) { if ((of -= n) < 0) { of = 0; throw new Unknown("the workbook has more formulas than are worked out"); } }

    public Result Of(string sheet, int row, int col, XlsxReadFormula f)
    {
        // R129: the length first. A text of a million characters was searched before it was refused, once for every cell that shares it
        if (f.Text.Length > MaxFormula) return new(null, "it is too long", [], false, false, null);
        if (!_parsed.TryGetValue(f.Text, out var p))
        {
            bool other = IsExternal(f.Text), lost = OutsideText(f.Text).Contains("#REF!", StringComparison.OrdinalIgnoreCase);
            try { p = (new Parser(f.Text).All(), null, other, lost); } catch (Unknown e) { p = (null, e.Message, other, lost); }
            if (_parsed.Count < 50_000) _parsed[f.Text] = p;
        }
        var broken = p.Broken;
        if (p.External) return new(null, "it refers to another workbook, which is never opened or refreshed", [], true, broken, null);
        if (f.Unsupported is string why) return new(null, $"it is {why}", [], false, broken, null);
        if (p.Tree is null) return new(null, p.Why, [], false, broken, null);
        var refs = new List<Ref>();
        try
        {
            Collect(p.Tree, sheet, f, refs);
            var v = One(Eval(p.Tree, sheet, f), row, col);
            CheckLiveBranches(p.Tree);
            return new(v ?? 0d, null, refs, false, broken, p.Tree);
        }
        catch (Unknown e) { return new(null, e.Message, refs, false, broken, p.Tree); }
    }

    /// <summary>The cells a reference covers, as they stand for the formula of this cell.</summary>
    public static Ref At(Area a, string sheet, XlsxReadFormula f)
    {
        int R(int r, bool fix) => fix ? r : r + f.Down; int C(int c, bool fix) => fix ? c : c + f.Right;
        int r1 = R(a.R1, a.Dr1), r2 = R(a.R2, a.Dr2), c1 = C(a.C1, a.Dc1), c2 = C(a.C2, a.Dc2);
        return new(a.Sheet ?? sheet, Math.Min(r1, r2), Math.Min(c1, c2), Math.Max(r1, r2), Math.Max(c1, c2));
    }

    private static string OutsideText(string f)
    {
        var parts = f.Split('"'); return string.Join(' ', parts.Where((_, i) => i % 2 == 0));
    }
    private static bool IsExternal(string f)
    {
        // [1]Sheet!A1, '[Book.xlsx]Sheet'!A1, 'C:\folder\[Book.xlsx]Sheet'!A1; a table column (Table1[Qty]) is no other workbook
        // R129: once from left to right (the first "]" after a "[", then the first "!" after it), so a run of brackets costs no more than its length
        var t = OutsideText(f); bool open = false; var end = -1;
        for (var i = 0; i < t.Length; i++)
            switch (t[i])
            {
                case '[': open = true; end = -1; break;
                case ']' when open: open = false; end = i; break;
                case '!': if (end >= 0 && i > end + 1) return true; end = -1; break;
                case '(' or ',' or '+' or '*' or '/' or '&' or '=' or '<' or '>': end = -1; break;
            }
        return false;
    }

    private void Collect(Node n, string sheet, XlsxReadFormula f, List<Ref> into)
    {
        switch (n)
        {
            case Area a: Pay(ref _steps, 1); if (into.Count > 2000) throw new Unknown("it has too many references"); into.Add(At(a, sheet, f)); break;
            case Unary u: Collect(u.A, sheet, f, into); break;
            case Binary b: Collect(b.A, sheet, f, into); Collect(b.B, sheet, f, into); break;
            case Call c: foreach (var x in c.Args) Collect(x, sheet, f, into); break;
        }
    }

    // ---- working out
    private static XlsxBad E(string e) => new($"an Excel error value ({e})", e);
    private Xlsx.Grid Grid(string sheet)
    {
        if (!_grids.TryGetValue(sheet, out var g))
        {
            var name = book.SheetNames.FirstOrDefault(x => x.Equals(sheet, StringComparison.OrdinalIgnoreCase));
            try { g = name is null ? null : book.Sheet(name); } catch (Exception e) when (e is InvalidDataException or System.Xml.XmlException) { g = null; }
            _grids[sheet] = g;
        }
        return g ?? throw new Unknown($"it refers to the sheet \"{(sheet.Length > 40 ? sheet[..40] : sheet)}\", which cannot be read");
    }
    private object? Saved(Xlsx.Grid g, int r, int c)
    {
        Pay(ref _left, 1);
        return g[r, c] is XlsxBad { Error: null } b ? throw new Unknown(b.NoResult ? $"it refers to {g.Name}!{Xlsx.ColName(c)}{r + 1}, a formula without a saved result" : $"it refers to {g.Name}!{Xlsx.ColName(c)}{r + 1}, which cannot be read") : g[r, c];
    }
    private IEnumerable<object> Cells(Ref a)
    {
        var g = Grid(a.Sheet);
        if ((long)(a.Bottom - a.Top + 1) * (a.Right - a.Left + 1) > g.Cells.Count)
        {
            Pay(ref _left, g.Cells.Count);
            foreach (var k in g.Cells.Keys.Where(k => k.Row >= a.Top && k.Row <= a.Bottom && k.Col >= a.Left && k.Col <= a.Right).ToList()) if (Saved(g, k.Row, k.Col) is { } v) yield return v;
            yield break;
        }
        for (var r = a.Top; r <= a.Bottom; r++) for (var c = a.Left; c <= a.Right; c++) if (Saved(g, r, c) is { } v) yield return v;
    }
    /// <summary>One value of a result. A range stands for one value only where Excel would take the cell in the formula's own row or column; that is not guessed.</summary>
    private object? One(object? v, int row = -1, int col = -1) => v is Ref a ? a.One ? Saved(Grid(a.Sheet), a.Top, a.Left) : throw new Unknown("it uses a range as one value") : v;

    // A cached value can agree by accident. Do not certify dead arithmetic or
    // a rate that only uses its ratio in the fallback of a conditional.
    private static void CheckLiveBranches(Node n)
    {
        switch (n)
        {
            case Binary { Op: "*", A: Num { V: 0 } } or Binary { Op: "*", B: Num { V: 0 } }:
                throw new Unknown("a zero multiplier suppresses the input");
            case Binary b:
                CheckLiveBranches(b.A); CheckLiveBranches(b.B); break;
            case Unary u: CheckLiveBranches(u.A); break;
            case Call c:
                if (c.Name == "IF" && c.Args.Count >= 2 &&
                    (Fixed(c.Args[1]) && c.Args[1] is not (Num { V: 0 } or Str { V: "" }) && c.Args.Count == 3 && !Fixed(c.Args[2]) ||
                     c.Args.Count == 3 && c.Args[2] is Num { V: not 0 } && !Fixed(c.Args[1])))
                    throw new Unknown("the selected rate can be a fixed value");
                foreach (var a in c.Args) CheckLiveBranches(a);
                break;
        }
    }
    private static bool Fixed(Node n) => n switch { Area => false, Unary u => Fixed(u.A), Binary b => Fixed(b.A) && Fixed(b.B), Call c => c.Args.All(Fixed), _ => true };
    private object? Eval(Node n, string sheet, XlsxReadFormula f)
    {
        object? Go(Node x) => One(Eval(x, sheet, f));
        Pay(ref _steps, 1);
        switch (n)
        {
            case Num x: return x.V;
            case Str x: return x.V;
            case Bool x: return x.V;
            case Err x: return E(x.V);
            case Area x: { var a = At(x, sheet, f); return a.Top < 0 || a.Left < 0 || a.Bottom >= Xlsx.MaxRows || a.Right >= Xlsx.MaxCols ? E("#REF!") : a; }
            case Unary { Op: '+' } u: return Go(u.A);   // Excel leaves the value as it is, text too: =+A1 is a common way to begin a formula
            case Unary u:
                { var v = Number(Go(u.A)); return v is double d ? u.Op switch { '-' => -d, '%' => d / 100, _ => d } : v; }
            case Binary b: return Join(b.Op, Go(b.A), Go(b.B));
            case Call c: return Function(c, sheet, f);
            default: throw new Unknown("it cannot be read");
        }
    }
    private static object Number(object? v) => v switch
    {
        null => 0d, double d => d, bool b => b ? 1d : 0d, XlsxBad e => e,
        string { Length: > MaxNumber } => throw new Unknown("it takes a long text as a number"),   // R129: not read again by every formula that names it
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) => d,
        // "5%", "1,234" or "1/5/2031": Excel makes a number of it by the settings of the computer
        string s when s.Length < 40 && s.Any(char.IsAsciiDigit) && s.All(c => char.IsAsciiDigit(c) || char.IsWhiteSpace(c) || ".,%/:+-()".Contains(c)) => throw new Unknown("it takes a text as a number"),
        string => E("#VALUE!"),
        _ => E("#VALUE!"),
    };
    private static object Checked(double d) => double.IsFinite(d) ? d : E("#NUM!");
    private object? Join(string op, object? a, object? b)
    {
        if (a is XlsxBad) return a; if (b is XlsxBad) return b;
        if (op == "&") { string l = Words(a), r = Words(b); if ((long)l.Length + r.Length > MaxText) return E("#VALUE!"); Pay(ref _steps, (l.Length + r.Length) / 64); return l + r; }
        if (op is "=" or "<>" or "<" or ">" or "<=" or ">=")
        {
            if (a is string { Length: > 64 } la && b is string { Length: > 64 } lb) Pay(ref _steps, Math.Min(la.Length, lb.Length) / 64);
            var c = Compare(a, b);
            return op switch { "=" => c == 0, "<>" => c != 0, "<" => c < 0, ">" => c > 0, "<=" => c <= 0, _ => c >= 0 };
        }
        object x = Number(a), y = Number(b); if (x is not double p) return x; if (y is not double q) return y;
        return op switch { "+" => Checked(Sum(p, q)), "-" => Checked(Sum(p, -q)), "*" => Checked(p * q), "/" => q == 0 ? E("#DIV/0!") : Checked(p / q), _ => p == 0 && q <= 0 ? E(q == 0 ? "#NUM!" : "#DIV/0!") : Checked(Math.Pow(p, q)) };
    }
    /// <summary>Excel shows and compares 15 digits. A sum that is zero but for the last binary digits is zero there, and 0.1 + 0.2 equals 0.3.</summary>
    private static double Sum(double p, double q) { var s = p + q; return Math.Abs(s) < 1e-15 * Math.Max(Math.Abs(p), Math.Abs(q)) ? 0 : s; }
    private static double Digits(double d) => double.Parse(d.ToString("G15", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    private static string Words(object? v) => v switch { null => "", string s => s, bool b => b ? "TRUE" : "FALSE", double d => d.ToString("G15", CultureInfo.InvariantCulture), _ => "" };
    private static int Compare(object? a, object? b)
    {
        a ??= b switch { string => "", bool => false, _ => 0d }; b ??= a switch { string => "", bool => false, _ => 0d };
        static int Rank(object x) => x switch { double => 0, string => 1, _ => 2 };
        return (a, b) switch
        {
            (double x, double y) => x == y ? 0 : Digits(x).CompareTo(Digits(y)), (string x, string y) => string.Compare(x, y, StringComparison.OrdinalIgnoreCase), (bool x, bool y) => x.CompareTo(y),
            _ => Rank(a).CompareTo(Rank(b)),
        };
    }
    private object? Function(Call c, string sheet, XlsxReadFormula f)
    {
        var n = c.Args.Count; object? At(int i) => One(Eval(c.Args[i], sheet, f));
        void Need(int least, int most) { if (n < least || n > most) throw new Unknown($"{c.Name} has {n} arguments"); }
        object Truth(object? v) => v switch { null => false, bool b => b, double d => d != 0, XlsxBad e => e, _ => E("#VALUE!") };
        switch (c.Name)
        {
            case "IF":
                {
                    // R129: IF(TRUE,0.06,C46/B46) gives the right figure today and never another one
                    Need(2, 3); if (Fixed(c.Args[0]) && !c.Args.All(Fixed)) throw new Unknown("it chooses by a fixed condition"); var t = Truth(At(0)); return t is not bool yes ? t : yes ? At(1) : n == 3 ? At(2) : false;
                }
            case "IFERROR": { Need(2, 2); var v = At(0); return v is XlsxBad ? At(1) : v; }
            case "ISERROR": Need(1, 1); return At(0) is XlsxBad;
            case "N": { Need(1, 1); var v = At(0); return v is double or XlsxBad ? v : v is true ? 1d : 0d; }
            case "ABS": { Need(1, 1); var v = Number(At(0)); return v is double d ? Math.Abs(d) : v; }
            case "ROUND":
                {
                    Need(2, 2); object x = Number(At(0)), p = Number(At(1)); if (x is not double d) return x; if (p is not double k) return p;
                    if (Math.Abs(k) > 15) throw new Unknown("ROUND has unusual digits");
                    var by = Math.Pow(10, Math.Abs(Math.Truncate(k))); var up = k >= 0 ? d * by : d / by;
                    up = Math.Sign(up) * Math.Floor(Math.Abs(up) * (1 + 1e-15) + 0.5); return Checked(k >= 0 ? up / by : up * by);
                }
            case "NOT": { Need(1, 1); var v = Truth(At(0)); return v is bool b ? !b : v; }
            case "AND" or "OR":
                {
                    Need(1, 30); var all = true; var any = false; var seen = false;
                    for (var i = 0; i < n; i++)
                    {
                        var at = Eval(c.Args[i], sheet, f); var one = One(at); if (at is Ref && one is null or string) continue;   // an empty or a text cell has no say
                        var v = Truth(one); if (v is not bool b) return v; all &= b; any |= b; seen = true;
                    }
                    return !seen ? E("#VALUE!") : c.Name == "AND" ? all : any;
                }
            case "SUM" or "MAX" or "MIN" or "COUNT" or "AVERAGE":
                {
                    Need(1, 255); double sum = 0, max = double.NegativeInfinity, min = double.PositiveInfinity; long count = 0;
                    void Add(double d) { sum += d; max = Math.Max(max, d); min = Math.Min(min, d); count++; }
                    for (var i = 0; i < n; i++)
                    {
                        var v = Eval(c.Args[i], sheet, f);
                        if (v is Ref a)   // in a range only numbers count; an error is passed on (COUNT leaves it out)
                        { foreach (var x in Cells(a)) if (x is double d) Add(d); else if (x is XlsxBad e && c.Name != "COUNT") return e; continue; }
                        var one = Number(v); if (one is double q) Add(q); else if (c.Name != "COUNT") return one;
                    }
                    return c.Name switch { "SUM" => Checked(sum), "COUNT" => (double)count, "AVERAGE" => count == 0 ? E("#DIV/0!") : sum / count, _ => count == 0 ? 0d : c.Name == "MAX" ? max : min };
                }
            case "SUMIF":
                {
                    Need(2, 3); if (Eval(c.Args[0], sheet, f) is not Ref by || (n == 3 ? Eval(c.Args[2], sheet, f) : by) is not Ref of) throw new Unknown("SUMIF without ranges");
                    var want = At(1); if (want is XlsxBad) return want;
                    if (want is string s && (s.IndexOfAny(['*', '?', '~']) >= 0 || s.Length > 0 && s[0] is '<' or '>' or '=')) throw new Unknown("SUMIF with a condition other than an equal value");
                    Xlsx.Grid gb = Grid(by.Sheet), gs = Grid(of.Sheet); double sum = 0; if ((long)(by.Bottom - by.Top + 1) * (by.Right - by.Left + 1) > 200_000) throw new Unknown("SUMIF over a whole column");
                    for (var r = 0; r <= by.Bottom - by.Top; r++) for (var k = 0; k <= by.Right - by.Left; k++)
                        {
                            var has = Saved(gb, by.Top + r, by.Left + k); if (has is null or XlsxBad || !(has is double hd && Number(want) is double wd ? hd == wd : has is string hs && want is string ws && hs.Equals(ws, StringComparison.OrdinalIgnoreCase))) continue;
                            var add = Saved(gs, of.Top + r, of.Left + k); if (add is XlsxBad) return add; if (add is double d) sum += d;
                        }
                    return Checked(sum);
                }
            default: throw new Unknown($"the register does not work out {(c.Name.Length > 30 ? c.Name[..30] : c.Name)}");
        }
    }

    // ---- reading the text. Order: comparison, &, + -, * /, ^, %, sign
    private sealed class Parser(string f)
    {
        private int _i, _deep, _steps;
        public Node All()
        {
            if (f.Length is 0 or > MaxFormula) throw new Unknown(f.Length == 0 ? "the workbook does not give its text" : "it is too long");
            if (f[0] == '=') _i = 1;
            var n = Level(0); Skip(); return _i == f.Length ? n : throw new Unknown("it cannot be read");
        }
        private void Skip() { while (_i < f.Length && char.IsWhiteSpace(f[_i])) _i++; }
        private static readonly string[][] Ops = [["<>", "<=", ">=", "=", "<", ">"], ["&"], ["+", "-"], ["*", "/"], ["^"]];
        private Node Level(int k)
        {
            if (k == Ops.Length) return Postfix();
            if (k == 0 && ++_deep > 60) throw new Unknown("it is nested too deeply");
            var a = Level(k + 1);
            for (; ; )
            {
                Skip(); var op = Ops[k].FirstOrDefault(o => string.CompareOrdinal(f, _i, o, 0, o.Length) == 0);
                if (op is null) { if (k == 0) _deep--; return a; }
                if (++_steps > 500) throw new Unknown("it has too many parts");   // a chain is a tree as deep as it is long
                _i += op.Length; a = new Binary(op, a, Level(k + 1));
            }
        }
        private Node Postfix()
        {
            var a = Signed();
            for (; ; ) { Skip(); if (_i < f.Length && f[_i] == '%') { _i++; if (++_steps > 500) throw new Unknown("it has too many parts"); a = new Unary('%', a); } else return a; }
        }
        private Node Signed()
        {
            Skip();
            if (_i < f.Length && f[_i] is '-' or '+')
            {
                var op = f[_i++]; if (++_deep > 60) throw new Unknown("it is nested too deeply"); var a = Signed(); _deep--; return new Unary(op, a);
            }
            return Primary();
        }
        private Node Primary()
        {
            Skip(); if (_i >= f.Length) throw new Unknown("it cannot be read");
            var ch = f[_i];
            if (ch == '(') { _i++; var n = Level(0); Skip(); Want(')'); return n; }
            if (ch == '"') return new Str(Quoted('"'));
            if (ch == '#') { foreach (var e in new[] { "#REF!", "#DIV/0!", "#VALUE!", "#N/A", "#NAME?", "#NUM!", "#NULL!" }) if (string.Compare(f, _i, e, 0, e.Length, StringComparison.OrdinalIgnoreCase) == 0) { _i += e.Length; return new Err(e); } throw new Unknown("it cannot be read"); }
            if (char.IsAsciiDigit(ch) || ch == '.')
            {
                var start = _i; while (_i < f.Length && (char.IsAsciiDigit(f[_i]) || f[_i] == '.')) _i++;
                if (_i < f.Length && f[_i] is 'E' or 'e' && _i + 1 < f.Length && (char.IsAsciiDigit(f[_i + 1]) || f[_i + 1] is '+' or '-')) { _i += 2; while (_i < f.Length && char.IsAsciiDigit(f[_i])) _i++; }
                if (_i < f.Length && f[_i] == ':') throw new Unknown("it uses whole rows");
                return double.TryParse(f[start.._i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? new Num(v) : throw new Unknown("it cannot be read");
            }
            string? sheet = null;
            if (ch == '\'') { sheet = Quoted('\''); Want('!'); }
            var word = Word();
            if (sheet is null && _i < f.Length && f[_i] == '!') { sheet = word; _i++; word = Word(); }
            if (sheet is not null && word == "" && _i < f.Length && f[_i] == '#') return Primary();   // 'Sheet'!#REF!
            if (sheet?.Contains(':') == true) throw new Unknown("it adds over several sheets");
            if (sheet is null && _i < f.Length && f[_i] == '(')
            {
                _i++; var args = new List<Node>(); Skip();
                if (_i < f.Length && f[_i] == ')') { _i++; return new Call(word.ToUpperInvariant(), args); }
                for (; ; )
                {
                    Skip(); if (args.Count > 255) throw new Unknown("it cannot be read");
                    args.Add(_i < f.Length && f[_i] is ',' or ')' ? new Num(0) : Level(0)); Skip();   // an empty argument is 0
                    if (_i < f.Length && f[_i] == ',') { _i++; continue; }
                    Want(')'); return new Call(word.ToUpperInvariant(), args);
                }
            }
            if (sheet is null && word.ToUpperInvariant() is "TRUE" or "FALSE") return new Bool(word.Equals("TRUE", StringComparison.OrdinalIgnoreCase));
            if (!Cell(word, out var r1, out var c1, out var dr1, out var dc1)) throw new Unknown(word == "" ? "it cannot be read" : $"it uses the name \"{(word.Length > 30 ? word[..30] : word)}\"");
            if (_i < f.Length && f[_i] == ':')
            {
                _i++; var to = Word(); if (!Cell(to, out var r2, out var c2, out var dr2, out var dc2)) throw new Unknown("it uses a range that cannot be read");
                return new Area(sheet, r1, c1, r2, c2, dr1, dc1, dr2, dc2);
            }
            return new Area(sheet, r1, c1, r1, c1, dr1, dc1, dr1, dc1);
        }
        private void Want(char ch) { if (_i >= f.Length || f[_i] != ch) throw new Unknown("it cannot be read"); _i++; }
        private string Quoted(char q)
        {
            var s = new System.Text.StringBuilder(); _i++;
            for (; _i < f.Length; _i++) if (f[_i] != q) s.Append(f[_i]); else if (_i + 1 < f.Length && f[_i + 1] == q) { s.Append(q); _i++; } else { _i++; return s.ToString(); }
            throw new Unknown("it cannot be read");
        }
        private string Word() { var start = _i; while (_i < f.Length && (char.IsLetterOrDigit(f[_i]) || f[_i] is '_' or '.' or '$')) _i++; return f[start.._i]; }
        private static bool Cell(string w, out int row, out int col, out bool fixRow, out bool fixCol)
        {
            row = col = -1; fixRow = fixCol = false; var i = 0;
            if (i < w.Length && w[i] == '$') { fixCol = true; i++; }
            var a = i; while (i < w.Length && char.IsAsciiLetter(w[i])) i++; if (i == a || i - a > 3) return false; col = Xlsx.ColIndex(w[a..i]);
            if (i < w.Length && w[i] == '$') { fixRow = true; i++; }
            var b = i; while (i < w.Length && char.IsAsciiDigit(w[i])) i++; if (i == b || i != w.Length || i - b > 7) return false;
            row = int.Parse(w[b..i], CultureInfo.InvariantCulture) - 1; return row >= 0 && row < Xlsx.MaxRows && col < Xlsx.MaxCols;
        }
    }
}
