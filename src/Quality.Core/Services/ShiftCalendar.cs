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
    /// cutover), so an amendment on a retired shift is checked against that shift's own hours. R62 (Astra R61 M6): the schedule a
    /// retired shift belonged to is the one in effect before the S1/S2 cutover: every shift of the table other than S1 and S2,
    /// active or retired (so C retired while A and B are still active keeps C 22:00 to A 06:00). Empty when that schedule cannot
    /// be established (one shift alone, or two of its shifts share a start time, as when two historical schedules are kept): those
    /// retired shifts have no known hours (<see cref="HoursUnknown"/>) and are flagged, never checked against the whole day.</summary>
    private readonly (TimeOnly Start, string Code)[] _retiredByStart;
    private readonly TimeOnly _retiredDayStart;
    private readonly HashSet<string> _retiredCodes;
    public TimeOnly DayStart { get; }
    public IReadOnlyList<ShiftDefinition> Shifts { get; }
    public TimeZoneInfo Zone => _zone;

    /// <summary>Every shift code ever defined (active or not): old entries keep the code they were saved with.</summary>
    public IReadOnlySet<string> AllCodes { get; }
    /// <summary>True when built from the default because qa.ShiftDefinitions could not be read or was unusable.</summary>
    public bool IsFallback { get; init; }

    public ShiftCalendar(IEnumerable<ShiftDefinition> shifts, TimeZoneInfo zone)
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
        var legacy = all.Where(s => s.ShiftCode is not ("S1" or "S2")).GroupBy(s => s.ShiftCode).Select(g => g.OrderByDescending(x => x.IsActive).First())
            .OrderBy(s => s.SortOrder).ThenBy(s => s.StartTime).ToList();
        if (retired.Count > 0 && legacy.Count > 1 && legacy.Select(s => s.StartTime).Distinct().Count() == legacy.Count)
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
        return r >= 0 ? Window(_retiredByStart, _retiredDayStart, r, d) : DayWindow(d);
    }

    /// <summary>R61 (Astra R60 M7): true when <paramref name="code"/> has hours of its own (an active shift, or a retired one whose
    /// calendar is known); otherwise <see cref="ShiftWindow"/> gives the whole production day.</summary>
    public bool HasWindow(string? code) => code is not null && (_byStart.Any(x => x.Code == code) || _retiredByStart.Any(x => x.Code == code));

    /// <summary>R62 (Astra R61 M6): a retired shift whose historical hours cannot be established from the shift table (it shares a
    /// start time with another shift of the table). Its machines are never checked against the whole day: the check says so.</summary>
    public bool HoursUnknown(string? code) => code is not null && _retiredCodes.Contains(code) && !HasWindow(code);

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
