using System.Text.RegularExpressions;

namespace Quality.Core.Register;

/// <summary>
/// R128 (M2). What a production column stands for, by a positive contract: the whole heading must be made of words this list knows, and they must
/// say one thing. Looking for forbidden words ("excluding", "net") let every wording through that nobody had thought of ("after deduction of
/// setting"), and setting would have been taken off twice.
/// <list type="bullet">
/// <item>GDC Stage and Post Operation, column D: casting production.</item>
/// <item>Machine shop MR, column D of the stage-wise layout: gross machining production, with the setting wheels, which column "SETTING" takes off once.
/// "Machining prod." alone is the plant's own heading there and stands for the gross count.</item>
/// <item>"Rej. Trends", column G, both layouts: machining production without setting. "Machining production" alone (and "Prod." under the plant's title of
/// the machine shop) is the plant's own heading there and stands for the net count.</item>
/// <item>Machine shop CRAM, PT, FI and CRAM+PT+FI, column D: the machining production repeated, on either basis; it is compared with the
/// machining sheet and is never a count of its own.</item>
/// </list>
/// A plain heading is never taken on trust: "Rej. Trends" is compared with the stage sheets, so a net count under a gross heading is found.
/// </summary>
public static class ProductionHeading
{
    public enum Of { Unstated, Casting, Machining, Later }
    public enum Setting { Unstated, Included, Excluded }
    public sealed record Meaning(Of Of, Setting Setting);

    private const string Wheels = @"(?: (?:wheels?|shots?|pcs|pieces|qty|quantity|nos))?", Machine = @"(?:the )?(?:machine |machining |m/c )?setting" + Wheels;
    private const string Shop = @"(?<cast>gdc|casting|castings|cast)|(?<mach>machining|machine|m/c|cnc)|(?<later>pt|pre ?- ?treatment|pre treatment|fi|final|final inspection)";
    private const string Unit = @"(?: (?:qty|quantity|nos|pcs|pieces|wheels))*";
    private static readonly Regex Whole = new(@"^(?:(?<lead>total|overall|gross|net|actual|daily|day|month|monthly) )*(?:(?:" + Shop + @")(?: (?:shop|stage|dept))? )?(?:(?<lead>total|gross|net|actual) )?(?<prod>production|prod|produced|received|recd|rcvd)" + Unit +
        @"(?: (?:(?:of|in|at|for|from|-) )?(?:" + Shop + @")(?: (?:shop|stage))?)?(?<rest>(?: .+)?)$", RegexOptions.CultureInvariant);   // at most 200 characters
    private static readonly Regex With = Rx(@"(?:- )?(?:incl|includes|including|inclusive of|included|with|plus|\+|before deduction of|before deducting) " + Machine + @"|(?:- )?" + Machine + @"(?: is| are)? (?:incl|included|counted in|not deducted|not excluded)|(?:- )?gross"),
        Without = Rx(@"(?:- )?(?:excl|excludes|excluding|exclusive of|excluded|without|net of|net|less|minus|-|ex|no|not incl|not included|not including|after|after deduction of|after deducting|after deduct|after removing|after removal of|after taking off|after less|deducting) " + Machine +
            @"|(?:- )?" + Machine + @"(?: is| are)? (?:excl|excluded|deducted|removed|less|taken off|subtracted|not incl|not included|not counted)|(?:- )?(?:after )?" + Machine + @" deduction|(?:- )?net");
    private static Regex Rx(string p) => new("^(?:" + p + ")" + Unit + "$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Case, spaces, line breaks, points and brackets do not matter; a dash or a plus does ("- setting" is not "setting").</summary>
    internal static string Plain(string heading)
    {
        var t = heading.ToLowerInvariant();
        t = Regex.Replace(t, @"[\u2010-\u2015\u2212]", "-", RegexOptions.CultureInvariant);
        t = Regex.Replace(t, @"\bw\s*/\s*o\b\.?", " without ", RegexOptions.CultureInvariant); t = Regex.Replace(t, @"\bm\s*/\s*c\b\.?|\bmc\b", " m/c ", RegexOptions.CultureInvariant);
        t = Regex.Replace(t, @"[().\[\]{}:;,_*'""\u2019]", " ", RegexOptions.CultureInvariant); t = Regex.Replace(t, @"(-|\+)", " $1 ", RegexOptions.CultureInvariant);
        return Xlsx.Ws(t);
    }

    /// <summary>What the heading says, or null when it has words the contract does not know, says two things at once, or names no production.</summary>
    public static Meaning? Read(string heading)
    {
        if (heading.Length > 200) return null;
        var m = Whole.Match(Plain(heading)); if (!m.Success) return null;
        bool cast = m.Groups["cast"].Success, mach = m.Groups["mach"].Success, later = m.Groups["later"].Success;
        if ((cast ? 1 : 0) + (mach ? 1 : 0) + (later ? 1 : 0) > 1) return null;
        var lead = m.Groups["lead"].Captures.Select(x => x.Value).ToHashSet(); var rest = m.Groups["rest"].Value.Trim();
        bool with = rest != "" && With.IsMatch(rest), without = rest != "" && Without.IsMatch(rest);
        if (rest != "" && with == without) return null;
        if (lead.Contains("gross") && (without || lead.Contains("net") || lead.Contains("actual")) || lead.Contains("net") && with) return null;
        // "actual" is the plant's word for the count without setting; beside "including setting" it says only that the wheels were counted
        var setting = with || lead.Contains("gross") ? Setting.Included : without || lead.Contains("net") || lead.Contains("actual") && !cast ? Setting.Excluded : Setting.Unstated;
        if (cast && setting != Setting.Unstated) return null;   // casting has no setting wheels
        return new(cast ? Of.Casting : mach ? Of.Machining : later ? Of.Later : Of.Unstated, setting);
    }

    /// <summary>The heading of column D of a stage sheet: row 3, with the text over it (the plant's later sheets have the heading one row higher, or a word of
    /// it: "Machining" over "Prod.", "Net of setting" over "Machining prod."). A title that starts left of the column is not a part of it.</summary>
    internal static string Stage(Xlsx.Grid g)
    {
        string At(int r) { var m = g.MergeRanges().FirstOrDefault(m => m.Top <= r && r <= m.Bottom && m.Left <= 3 && 3 <= m.Right); return m.Ref is null ? g.Text(r, 3) : m.Left == 3 && m.Top >= 1 ? g.Text(m.Top, 3) : ""; }
        string own = At(2), above = At(1); if (own == "" || above == "" || own == above) return own == "" ? above : own;
        return Read($"{above} {own}") is not null || Basis.IsMatch(Plain(above)) ? $"{above} {own}" : own;
    }
    private static readonly Regex Basis = new(@"setting|\b(?:gross|net|actual|incl\w*|excl\w*|deduct\w*)\b", RegexOptions.CultureInvariant);

    /// <summary>"Rej. Trends", column G.</summary>
    public static bool IsNetMachining(string heading) => Read(heading) is { Of: Of.Machining, Setting: Setting.Unstated or Setting.Excluded };
    public static bool IsCasting(string heading) => Read(heading) is { Of: Of.Casting };

    public const string CastingBasis = "total casting production", GrossBasis = "gross machining production, including the setting wheels", LaterBasis = "the machining production, repeated from the machining sheet";
    /// <summary>Why the heading of column D of a stage sheet does not fit the stage-wise layout; null when it does.</summary>
    public static string? Fault(string sheet, string heading, string shown)
    {
        var m = Read(heading);
        if (sheet is DprSheets.Gdc or DprProfile.PostOps) return m is { Of: Of.Casting or Of.Unstated, Setting: Setting.Unstated } || sheet == DprProfile.PostOps && m is null && PostOps.IsMatch(Plain(heading)) ? null : $"{shown} is not a known heading for casting production. Expected here: {CastingBasis}.";
        if (sheet == DprSheets.Mr)
            return m is { Of: Of.Machining or Of.Unstated, Setting: Setting.Unstated or Setting.Included } ? null
                : m is { Setting: Setting.Excluded } ? $"{shown}: this column must have the {GrossBasis}. They are taken off once, by their own column; a count without them would lose them twice."
                : $"{shown} is not a known heading for machining production. Expected here: {GrossBasis}.";
        return m is { Of: not Of.Casting } ? null : $"{shown} is not a known heading for machining production. Expected here: {LaterBasis}.";
    }
    private static readonly Regex PostOps = new(@"^post operations? (?:production|prod|received|recd)" + Unit + "$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
}
