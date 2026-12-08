using Quality.Core.Entities;
using Quality.Core.Services;

namespace Quality.Core.Register;

/// <summary>
/// R59 revised (plant rule, 7 Dec): two shifts on the plant clock (Asia/Kolkata). S1 runs from 06:00 to before 18:00. S2 runs from
/// 18:00 to before 06:00 the next morning, and its production date is the date it STARTED (02:00 on 8 Dec is S2 of 7 Dec). There
/// is one resolver for every screen and report: <see cref="ShiftCalendar"/> built from these definitions (db/21 sets them at the
/// cutover). Detection, casting, verification and approval times are stored separately on each record; none of them re-dates
/// another.
/// </summary>
public static class PlantShifts
{
    public const string S1 = "S1", S2 = "S2";
    /// <summary>The reconciliation bucket for booked quantities whose old shift has no agreed S1/S2 mapping.</summary>
    public const string Unresolved = "Unresolved";
    public static readonly TimeOnly S1Start = new(6, 0), S2Start = new(18, 0);

    public static IReadOnlyList<ShiftDefinition> Definitions =>
    [
        new ShiftDefinition { ShiftCode = S1, ShiftName = "Shift S1", StartTime = S1Start, SortOrder = 1 },
        new ShiftDefinition { ShiftCode = S2, ShiftName = "Shift S2", StartTime = S2Start, SortOrder = 2 },
    ];

    public static ShiftCalendar Calendar(TimeZoneInfo zone) => new(Definitions, zone);

    /// <summary>R60 (Astra M5): the cutover is enforced, not only described. On and after <c>Register:ShiftCutover</c> the active
    /// shifts must be exactly S1 06:00 (order 1) and S2 18:00 (order 2), as db/21 sets them; otherwise readiness reports the shift
    /// calendar as not ready and says why. Before the cutover an S1/S2 table means db/21 ran early: a warning only.</summary>
    public static string? CutoverProblem(ShiftCalendar calendar, DateOnly? cutover, DateOnly plantToday) =>
        cutover is DateOnly cut ? Problem(calendar, cut, plantToday >= cut) : null;

    /// <summary>R61 (Astra R60 M4): the instant the S1/S2 production day of <paramref name="cutover"/> starts: S1's start (06:00) on
    /// that date, plant clock, in UTC. It does not depend on the calendar in use: with a legacy calendar whose day starts at 08:00,
    /// that calendar's production date is still the day before between 06:00 and 08:00, although S1 of the cutover day has begun.</summary>
    public static DateTime CutoverStartsUtc(DateOnly cutover, TimeZoneInfo zone) => Calendar(zone).DayWindow(cutover).FromUtc;

    /// <summary>R61 (Astra R60 M4): true from <see cref="CutoverStartsUtc"/> on; false when no cutover is configured.</summary>
    public static bool CutoverReached(DateOnly? cutover, DateTime utcNow, TimeZoneInfo zone) =>
        cutover is DateOnly cut && utcNow >= CutoverStartsUtc(cut, zone);

    /// <summary>R61 (Astra R60 M4): <see cref="CutoverProblem(ShiftCalendar, DateOnly?, DateOnly)"/> at the instant
    /// <paramref name="utcNow"/>, compared with the cutover instant on the plant clock of <paramref name="calendar"/> (never with the
    /// production date of the calendar in use).</summary>
    public static string? CutoverProblem(ShiftCalendar calendar, DateOnly? cutover, DateTime utcNow) =>
        cutover is DateOnly cut ? Problem(calendar, cut, CutoverReached(cut, utcNow, calendar.Zone)) : null;

    /// <summary>R61 (Astra R60 M4): <see cref="RanEarly(ShiftCalendar, DateOnly?, DateOnly)"/> at the instant <paramref name="utcNow"/>.</summary>
    public static bool RanEarly(ShiftCalendar calendar, DateOnly? cutover, DateTime utcNow) =>
        cutover is not null && !CutoverReached(cutover, utcNow, calendar.Zone) && calendar.Shifts.Any(s => s.ShiftCode is S1 or S2);

    private static string? Problem(ShiftCalendar calendar, DateOnly cut, bool reached)
    {
        var matches = calendar.Shifts.Count == Definitions.Count && calendar.Shifts.Zip(Definitions).All(p =>
            p.First.ShiftCode == p.Second.ShiftCode && p.First.StartTime == p.Second.StartTime && p.First.SortOrder == p.Second.SortOrder);
        var active = string.Join(", ", calendar.Shifts.Select(s => $"{s.ShiftCode} {s.StartTime:HH\\:mm} (order {s.SortOrder})"));
        if (reached && !matches)
            return $"Register:ShiftCutover is {cut:yyyy-MM-dd}, but the active shifts are {active}; run db/21 so they are S1 06:00 (order 1) and S2 18:00 (order 2).";
        return null;
    }

    /// <summary>True when the active shifts are already S1/S2 before the configured cutover (db/21 ran early).</summary>
    public static bool RanEarly(ShiftCalendar calendar, DateOnly? cutover, DateOnly plantToday) =>
        cutover is DateOnly cut && plantToday < cut && calendar.Shifts.Any(s => s.ShiftCode is S1 or S2);
}

/// <summary>
/// R59 revised: how booked A/B/C shifts are REPORTED as S1/S2. Stored records keep the shift code and date they were booked with;
/// only reports map them. The mapping is the plant's to agree (decision 1): a shift with no agreed mapping (for example B, which
/// spans both S1 and S2) is reported in the <see cref="PlantShifts.Unresolved"/> bucket, never split and never re-dated from upload
/// or approval times. Configuration: <c>Register:ShiftMap:A = S1</c>, <c>Register:ShiftMap:C = S2</c>; <c>Register:ShiftCutover</c>
/// is the first production day booked as S1/S2.
/// </summary>
public sealed record ShiftMapOptions(DateOnly? Cutover, IReadOnlyDictionary<string, string> Map)
{
    public static readonly ShiftMapOptions None = new(null, new Dictionary<string, string>());

    /// <summary>The shift a stored record is reported under: S1/S2 as booked; an old code by the agreed mapping; otherwise Unresolved.</summary>
    public string Report(string storedShift) =>
        storedShift is PlantShifts.S1 or PlantShifts.S2 ? storedShift
        : Map.TryGetValue(storedShift, out var to) && to is PlantShifts.S1 or PlantShifts.S2 ? to
        : PlantShifts.Unresolved;

    /// <summary>The historical shifts a mapping may name (db/11 seeded A, B and C; nothing else was ever booked before S1/S2).</summary>
    public static readonly IReadOnlySet<string> HistoricalShifts = new HashSet<string>(StringComparer.Ordinal) { "A", "B", "C" };

    /// <summary>Problems in a configured mapping, each naming its configuration key: a key that is not one of the historical shifts
    /// A, B or C (S1/S2 themselves, a typo such as AA, a lower-case a), a blank value, or a target other than S1/S2 (R60, Astra L1).</summary>
    public IReadOnlyList<string> Problems() => Map
        .Select(kv => !HistoricalShifts.Contains(kv.Key)
                ? $"Register:ShiftMap:{kv.Key} is not one of the historical shifts A, B or C (keys are upper case)."
            : string.IsNullOrWhiteSpace(kv.Value)
                ? $"Register:ShiftMap:{kv.Key} has no value; give S1 or S2, or remove the key to report {kv.Key} as Unresolved."
            : kv.Value is not (PlantShifts.S1 or PlantShifts.S2)
                ? $"Register:ShiftMap:{kv.Key} = {kv.Value} is not a mapping of an old shift to S1 or S2."
            : null)
        .OfType<string>().ToList();
}

/// <summary>One production day and booked shift, with the shift it is reported under. Wheels: approved rejections that count in
/// total rejection (machine setting adds 0). Operations: approved rework. Bookings: every approved entry of the two.</summary>
public sealed record ShiftMapRow(DateOnly Date, string Booked, string Reported, int Wheels, int Operations, int Bookings, bool BeforeCutover);
public sealed record ShiftMapTotal(string Shift, int Wheels, int Operations, int Bookings);
public sealed record ShiftMapReport(DateOnly From, DateOnly To, DateOnly? Cutover, IReadOnlyDictionary<string, string> Map,
    IReadOnlyList<ShiftMapRow> Rows, IReadOnlyList<ShiftMapTotal> ByBooked, IReadOnlyList<ShiftMapTotal> ByReported, bool Balanced, IReadOnlyList<string> Notes);

public static class ShiftMapRules
{
    public static ShiftMapReport Build(IEnumerable<PostedFact> facts, DateOnly from, DateOnly to, ShiftMapOptions o)
    {
        var rows = facts.Where(f => f.ProductionDate >= from && f.ProductionDate <= to && f.Kind is RegisterKinds.Rejection or RegisterKinds.Rework)
            .GroupBy(f => (f.ProductionDate, f.ShiftCode))
            .Select(g => new ShiftMapRow(g.Key.ProductionDate, g.Key.ShiftCode, o.Report(g.Key.ShiftCode),
                g.Where(f => f.Kind == RegisterKinds.Rejection && f.Payload.Category != RejectCategory.Setting).Sum(f => f.Payload.Quantity ?? 0),
                g.Where(f => f.Kind == RegisterKinds.Rework).Sum(f => f.Payload.Operations ?? 0),
                g.Count(), o.Cutover is DateOnly c && g.Key.ProductionDate < c))
            .OrderBy(r => r.Date).ThenBy(r => r.Booked, StringComparer.Ordinal).ToList();
        static IReadOnlyList<ShiftMapTotal> Sum(IEnumerable<IGrouping<string, ShiftMapRow>> g) =>
            g.Select(x => new ShiftMapTotal(x.Key, x.Sum(r => r.Wheels), x.Sum(r => r.Operations), x.Sum(r => r.Bookings))).OrderBy(t => t.Shift, StringComparer.Ordinal).ToList();
        var byBooked = Sum(rows.GroupBy(r => r.Booked));
        var byReported = Sum(rows.GroupBy(r => r.Reported));
        // the mapping only relabels: the totals across all reported shifts (Unresolved included) equal the booked totals
        var balanced = byBooked.Sum(t => t.Wheels) == byReported.Sum(t => t.Wheels) && byBooked.Sum(t => t.Operations) == byReported.Sum(t => t.Operations)
            && byBooked.Sum(t => t.Bookings) == byReported.Sum(t => t.Bookings);
        var notes = new List<string>();
        if (byReported.FirstOrDefault(t => t.Shift == PlantShifts.Unresolved) is { } u)
            notes.Add($"{u.Bookings} booking{(u.Bookings == 1 ? "" : "s")} ({u.Wheels} wheels, {u.Operations} operations) of shifts with no agreed S1/S2 mapping are reported as Unresolved.");
        if (o.Cutover is DateOnly cut && rows.Any(r => r.Date >= cut && r.Booked is not (PlantShifts.S1 or PlantShifts.S2)))
            notes.Add($"Bookings under an old shift code on or after the S1/S2 cutover ({cut:yyyy-MM-dd}) are listed for review.");
        return new ShiftMapReport(from, to, o.Cutover, o.Map, rows, byBooked, byReported, balanced, notes);
    }
}
