using Quality.Core.Entities;

namespace Quality.Core.Services;

/// <summary>
/// Maps a UTC instant to the plant's production day and shift (feature #2).
/// Shifts are given in plant local time; each runs from its start until the next shift's start (wrapping past midnight).
/// The production day starts at the start of the FIRST shift (lowest SortOrder), so with A 06:00 / B 14:00 / C 22:00
/// an entry at 02:00 on 27 Nov belongs to shift C of production day 26 Nov.
/// </summary>
public sealed class ShiftCalendar
{
    private readonly TimeZoneInfo _zone;
    private readonly (TimeOnly Start, string Code)[] _byStart;
    /// <summary>R61 (Astra R60 M7): the retired shifts as the calendar they formed (A 06:00 / B 14:00 / C 22:00 before the S1/S2
    /// cutover), so an amendment on a retired shift is checked against that shift's own hours. R62 (Astra R61 M6): flagged when that
    /// schedule cannot be established. R63 (Astra R62 M5): the schedule in force before the S1/S2 cutover is NAMED, not guessed from
    /// the table: <see cref="HistoricalCodes"/> (Register:HistoricalShifts, default A, B, C as db/11 seeded them). It is established
    /// when every one of those codes is in the table (active or retired) with its own start time; its hours apply to bookings dated
    /// before Register:ShiftCutover (<see cref="HistoricalUntil"/>). A retired shift of any other schedule (one at 02:00 kept from an
    /// older timetable, say), or a historical code on a booking dated on or after the cutover, has no established hours
    /// (<see cref="HoursUnknown"/>). R62 combined every non-S1/S2 shift with distinct start times, so such a 02:00 shift cut C short.</summary>
    private readonly (TimeOnly Start, string Code)[] _retiredByStart;
    private readonly TimeOnly _retiredDayStart;
    private readonly HashSet<string> _retiredCodes;
    /// <summary>R63 (Astra R62 M5): the codes of the schedule in force before the S1/S2 cutover.</summary>
    public IReadOnlySet<string> HistoricalCodes { get; }
    /// <summary>R63 (Astra R62 M5): the first production day of S1/S2 (Register:ShiftCutover); null when none is set.</summary>
    public DateOnly? HistoricalUntil { get; }
    public static readonly IReadOnlyList<string> DefaultHistoricalCodes = ["A", "B", "C"];
    public TimeOnly DayStart { get; }
    public IReadOnlyList<ShiftDefinition> Shifts { get; }
    public TimeZoneInfo Zone => _zone;

    /// <summary>Every shift code ever defined (active or not): old entries keep the code they were saved with.</summary>
    public IReadOnlySet<string> AllCodes { get; }
    /// <summary>True when built from the default because qa.ShiftDefinitions could not be read or was unusable.</summary>
    public bool IsFallback { get; init; }
    /// <summary>R65 (Astra R64 M4): the last read of qa.ShiftDefinitions failed and this is an older good copy kept for stamping. It is
    /// not the table as it stands now, so no machine is checked against its hours.</summary>
    public bool IsStale { get; private set; }
    /// <summary>R65 (Astra R64 M4): when the read behind this calendar started (UTC); null for a calendar not read from the table.</summary>
    public DateTime? ReadStartedUtc { get; private set; }
    /// <summary>R65 (Astra R64 M4): the S1 start of Register:ShiftCutover in UTC, when one is set.</summary>
    public DateTime? CutoverUtc { get; private set; }

    /// <summary>R65 (Astra R64 M4): this calendar as one snapshot with its freshness and cutover facts (the provider stamps every read).</summary>
    public ShiftCalendar WithFreshness(bool stale, DateTime? readStartedUtc, DateTime? cutoverUtc)
    {
        var c = (ShiftCalendar)MemberwiseClone();
        (c.IsStale, c.ReadStartedUtc, c.CutoverUtc) = (stale, readStartedUtc, cutoverUtc);
        return c;
    }

    /// <summary>R65 (Astra R64 M4): the calendar is the shift table as it stands (not the built-in default, not an older copy kept
    /// after a failed read) and, for a booking dated on or after the S1/S2 cutover, it was read after the cutover started (a read
    /// begun before it may hold the shifts as they were before db/21 ran).</summary>
    public bool IsCurrentFor(DateOnly date) =>
        !IsFallback && !IsStale && !(HistoricalUntil is DateOnly until && date >= until && CutoverUtc is DateTime cut && (ReadStartedUtc is not DateTime read || read < cut));

    public ShiftCalendar(IEnumerable<ShiftDefinition> shifts, TimeZoneInfo zone, IEnumerable<string>? historicalCodes = null, DateOnly? historicalUntil = null)
    {
        var all = shifts.ToList();
        AllCodes = all.Select(s => s.ShiftCode).ToHashSet(StringComparer.Ordinal);
        Shifts = all.Where(s => s.IsActive).OrderBy(s => s.SortOrder).ToList();
        if (Shifts.Count == 0) throw new InvalidOperationException("No active shifts are defined (qa.ShiftDefinitions).");
        if (Shifts.Select(s => s.StartTime).Distinct().Count() != Shifts.Count) throw new InvalidOperationException("Two shifts start at the same time.");
        _zone = zone;
        DayStart = Shifts[0].StartTime;
        _byStart = Shifts.Select(s => (s.StartTime, s.ShiftCode)).OrderBy(x => x.StartTime).ToArray();
        var retired = all.Where(s => !s.IsActive && !Shifts.Any(a => a.ShiftCode == s.ShiftCode)).GroupBy(s => s.ShiftCode).Select(g => g.First()).OrderBy(s => s.SortOrder).ToList();
        _retiredCodes = retired.Select(s => s.ShiftCode).ToHashSet(StringComparer.Ordinal);
        HistoricalCodes = (historicalCodes ?? DefaultHistoricalCodes).Select(c => c.Trim()).Where(c => c.Length > 0).ToHashSet(StringComparer.Ordinal);
        HistoricalUntil = historicalUntil;
        var legacy = all.Where(s => HistoricalCodes.Contains(s.ShiftCode)).GroupBy(s => s.ShiftCode).Select(g => g.OrderByDescending(x => x.IsActive).First())
            .OrderBy(s => s.SortOrder).ThenBy(s => s.StartTime).ToList();
        if (retired.Count > 0 && legacy.Count > 1 && legacy.Count == HistoricalCodes.Count && legacy.Select(s => s.StartTime).Distinct().Count() == legacy.Count)
        {
            _retiredDayStart = legacy[0].StartTime;
            _retiredByStart = legacy.Select(s => (s.StartTime, s.ShiftCode)).OrderBy(x => x.StartTime).ToArray();
        }
        else _retiredByStart = [];
    }

    /// <summary>The default calendar: A 06:00, B 14:00, C 22:00 (db/11 seed).</summary>
    public static ShiftCalendar Default(TimeZoneInfo zone) => new(new[]
    {
        new ShiftDefinition { ShiftCode = "A", ShiftName = "Shift A", StartTime = new(6, 0), SortOrder = 1 },
        new ShiftDefinition { ShiftCode = "B", ShiftName = "Shift B", StartTime = new(14, 0), SortOrder = 2 },
        new ShiftDefinition { ShiftCode = "C", ShiftName = "Shift C", StartTime = new(22, 0), SortOrder = 3 },
    }, zone);

    public (DateOnly ProductionDate, string ShiftCode) Resolve(DateTime utc)
    {
        if (utc.Kind == DateTimeKind.Local) utc = utc.ToUniversalTime();
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);
        var timeOfDay = TimeOnly.FromDateTime(local);
        var date = DateOnly.FromDateTime(local);
        var productionDate = timeOfDay < DayStart ? date.AddDays(-1) : date;

        // The shift with the latest start <= time of day; before the earliest start it is the last shift of the previous evening.
        var code = _byStart[^1].Code;
        foreach (var (start, c) in _byStart) { if (start <= timeOfDay) code = c; else break; }
        return (productionDate, code);
    }

    public bool IsKnownShift(string? code) => code is not null && AllCodes.Contains(code);

    /// <summary>The UTC instant at which plant-local <paramref name="local"/> falls (B3, Astra M1).</summary>
    public DateTime ToUtc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), _zone);

    /// <summary>The production day <paramref name="d"/> in UTC: from the first shift's start that day to its start the next day.</summary>
    public (DateTime FromUtc, DateTime ToUtc) DayWindow(DateOnly d) => (ToUtc(d.ToDateTime(DayStart)), ToUtc(d.AddDays(1).ToDateTime(DayStart)));

    /// <summary>One shift of production day <paramref name="d"/> in UTC: from its start to the next shift's start. A shift that
    /// starts before the day's first shift by the clock (none with the default calendar) runs on the next calendar date.</summary>
    public (DateTime FromUtc, DateTime ToUtc) ShiftWindow(DateOnly d, string code)
    {
        var i = Array.FindIndex(_byStart, x => x.Code == code);
        if (i >= 0) return Window(_byStart, DayStart, i, d);
        // R61 (Astra R60 M7): a retired shift runs within the calendar it belonged to
        var r = Array.FindIndex(_retiredByStart, x => x.Code == code);
        return r >= 0 && InHistory(d) ? Window(_retiredByStart, _retiredDayStart, r, d) : DayWindow(d);
    }

    /// <summary>R63 (Astra R62 M5): the historical schedule is in force on <paramref name="d"/> (before the S1/S2 cutover, or always
    /// when no cutover is set); with no date, as before (hours without regard to the date).</summary>
    private bool InHistory(DateOnly? d) => d is not DateOnly day || HistoricalUntil is not DateOnly until || day < until;

    /// <summary>R61 (Astra R60 M7): true when <paramref name="code"/> has hours of its own (an active shift, or a retired one whose
    /// calendar is known); otherwise <see cref="ShiftWindow"/> gives the whole production day. R63 (Astra R62 M5): a retired shift
    /// has its historical hours only on a production day <paramref name="on"/> before the S1/S2 cutover.</summary>
    public bool HasWindow(string? code, DateOnly? on = null) => code is not null && (_byStart.Any(x => x.Code == code) || (_retiredByStart.Any(x => x.Code == code) && InHistory(on)));

    /// <summary>R128 D11: <paramref name="code"/> is a shift of production day <paramref name="on"/>: a retired one only before the S1/S2
    /// cutover, and one that came with the cutover only from it. With no cutover set, every active or historical shift.</summary>
    public bool InForce(string? code, DateOnly on) => HasWindow(code, on) && (HistoricalUntil is not DateOnly until || on >= until || HistoricalCodes.Contains(code!));

    /// <summary>R62 (Astra R61 M6): a retired shift whose historical hours cannot be established. R63 (Astra R62 M5): it is not a shift
    /// of the named historical schedule (or that schedule is incomplete in the table), or the booking is dated on or after the S1/S2
    /// cutover. Its machines are never checked against the whole day: the check says so.</summary>
    public bool HoursUnknown(string? code, DateOnly? on = null) => code is not null && _retiredCodes.Contains(code) && !HasWindow(code, on);

    private (DateTime FromUtc, DateTime ToUtc) Window((TimeOnly Start, string Code)[] byStart, TimeOnly dayStart, int i, DateOnly d)
    {
        static DateTime At(DateOnly day, TimeOnly t, TimeOnly dayStart) => (t < dayStart ? day.AddDays(1) : day).ToDateTime(t);
        var start = At(d, byStart[i].Start, dayStart);
        var next = byStart[(i + 1) % byStart.Length].Start;
        var end = next == dayStart ? d.AddDays(1).ToDateTime(dayStart) : At(d, next, dayStart);
        return (ToUtc(start), ToUtc(end));
    }
}

/// <summary>Supplies the current calendar (shift definitions are read from the master database and cached).</summary>
public interface IShiftCalendarProvider
{
    Task<ShiftCalendar> GetAsync();
    /// <summary>The last attempt to read the shift table failed (the calendar in use may be an older copy or the default).</summary>
    bool LastLoadFailed => false;
}
