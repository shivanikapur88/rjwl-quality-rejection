using Microsoft.EntityFrameworkCore;
using Quality.Core.Services;
using Quality.Data;

namespace Quality.Api.Infrastructure;

/// <summary>
/// Reads qa.ShiftDefinitions (db/11) and the plant time zone (Plant:TimeZoneId, default Asia/Kolkata) and caches the calendar
/// for 5 minutes, so edited shift times take effect without a restart. If the table cannot be read, the last good calendar
/// (or the default A 06:00 / B 14:00 / C 22:00) is used and a warning is logged.
/// </summary>
public sealed class ShiftCalendarProvider : IShiftCalendarProvider
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);
    /// <summary>A FALLBACK calendar (the table could not be read) is retried after 15 seconds, not kept for 5 minutes:
    /// entries are stamped with it and their shift is never recomputed (third full review).</summary>
    private static readonly TimeSpan FallbackFor = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(5);
    private readonly IServiceScopeFactory _scopes; private readonly TimeProvider _time; private readonly ILogger<ShiftCalendarProvider> _log;
    private readonly TimeZoneInfo _zone;
    private readonly SemaphoreSlim _gate = new(1, 1);
    /// <summary>R66 (Astra R65 M8): the calendar and everything that says how fresh it is, published together in ONE assignment, so
    /// a caller on the fast path can never see a calendar without its freshness (R65 assigned the calendar, then its times, then
    /// marked it stale: a caller in between could be handed an older copy kept after a failed read, or a read that straddled the
    /// cutover, as current).</summary>
    private sealed record Snapshot(ShiftCalendar Calendar, DateTime LoadedAt, DateTime ReadStartedAt, bool Failed);
    private volatile Snapshot? _snapshot;
    /// <summary>R65 (Astra R64 M4): when the last SUCCESSFUL read started (the copy kept after a failed read is that read's). Written
    /// only under the gate.</summary>
    private DateTime? _goodReadStartedAt;
    /// <summary>R60 (Astra M5): the S1 start (06:00 plant time) of Register:ShiftCutover in UTC. A calendar read before it is not
    /// kept past it, so the first save after the cutover reads the shift table again instead of using A/B/C for up to 5 minutes.
    /// R61 (Astra R60 M4): computed by <see cref="Quality.Core.Register.PlantShifts.CutoverStartsUtc"/>, as readiness does.</summary>
    private readonly DateTime? _cutoverUtc;
    /// <summary>R63 (Astra R62 M5): the schedule in force before the S1/S2 cutover (Register:HistoricalShifts, comma-separated codes;
    /// default A,B,C) and the cutover date from which it no longer applies (Register:ShiftCutover).</summary>
    private readonly IReadOnlyList<string> _historical;
    private readonly DateOnly? _cutoverDate;

    public ShiftCalendarProvider(IServiceScopeFactory scopes, IConfiguration cfg, TimeProvider time, ILogger<ShiftCalendarProvider> log)
    {
        (_scopes, _time, _log) = (scopes, time, log);
        _zone = TimeZoneInfo.FindSystemTimeZoneById(cfg["Plant:TimeZoneId"] is { Length: > 0 } z ? z : "Asia/Kolkata");
        if (DateOnly.TryParse(cfg["Register:ShiftCutover"], System.Globalization.CultureInfo.InvariantCulture, out var cut))
            (_cutoverUtc, _cutoverDate) = (Quality.Core.Register.PlantShifts.CutoverStartsUtc(cut, _zone), cut);
        _historical = cfg["Register:HistoricalShifts"] is { Length: > 0 } h
            ? h.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : ShiftCalendar.DefaultHistoricalCodes;
    }

    public async Task<ShiftCalendar> GetAsync()
    {
        if (_snapshot is { } quick && Fresh(quick, Now())) return quick.Calendar;
        await _gate.WaitAsync();
        try
        {
            // R61 (Astra R60 M4): the clock is read AGAIN after the gate. A caller that waited across the cutover must not be
            // handed a calendar read before it because the time it took before waiting still looked fresh.
            if (_snapshot is { } held && Fresh(held, Now())) return held.Calendar;
            for (var attempt = 0; ; attempt++)
            {
                var started = Now();
                var (read, failed) = await LoadAsync(_snapshot?.Calendar);
                var finished = Now();
                // R61 (Astra R60 M4): a read that started before the cutover instant and finished at or after it may hold the shifts
                // as they were before db/21 ran; it is not kept, the table is read again. Once: the second read starts after it.
                // R66 (Astra R65 M8): nothing is published before this decision: the straddling read is never visible to anyone
                if (attempt == 0 && _cutoverUtc is DateTime cut && started < cut && finished >= cut) continue;
                if (!failed) _goodReadStartedAt = started;
                // R65 (Astra R64 M4): the snapshot carries its own freshness: an older copy kept after a failed read is marked stale,
                // with when its read started and the cutover instant, so a machine check can require the table as it stands.
                // R66 (Astra R65 M8): the calendar, its freshness and the times are published together, in one assignment
                var calendar = read.WithFreshness(failed, failed ? _goodReadStartedAt : started, _cutoverUtc);
                _snapshot = new Snapshot(calendar, finished, started, failed);
                return calendar;
            }
        }
        finally { _gate.Release(); }
    }

    private DateTime Now() => _time.GetUtcNow().UtcDateTime;

    /// <summary>Reads the table and publishes nothing (R66). On failure: the last calendar held (or the default), with failed = true.</summary>
    private async Task<(ShiftCalendar Calendar, bool Failed)> LoadAsync(ShiftCalendar? held)
    {
        // Sixth Sonnet review: bounded (every save, report and the readiness probe waits on this gate), stamped when it
        // FINISHES (a slow failed read no longer uses up the 15-second retry window), and a failed read clears the
        // connection pool so dead connections from a database restart are not handed out again one by one.
        using var cts = new CancellationTokenSource(LoadTimeout);
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        try
        {
            var shifts = await db.ShiftDefinitions.AsNoTracking().ToListAsync(cts.Token);
            // An empty or unusable table (e.g. every shift inactive) throws or falls back; both are flagged for readiness.
            return (shifts.Count == 0 ? Fallback() : new ShiftCalendar(shifts, _zone, _historical, _cutoverDate), false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || cts.IsCancellationRequested)
        {
            if (db.Database.GetDbConnection() is Microsoft.Data.SqlClient.SqlConnection conn) Microsoft.Data.SqlClient.SqlConnection.ClearPool(conn);
            _log.LogWarning(ex, "Could not read qa.ShiftDefinitions; using the {Which} shift calendar.", held is null ? "default" : "last loaded");
            // reported by /api/health/ready, also when an older good calendar is kept (Fable review)
            return (held ?? Fallback(), true);
        }
    }

    /// <summary>The last read of qa.ShiftDefinitions failed (or the table is unusable); retried after 15 seconds.</summary>
    public bool LastLoadFailed => _snapshot?.Failed ?? false;

    private bool Fresh(Snapshot st, DateTime now) => now - st.LoadedAt < (st.Calendar.IsFallback || st.Failed ? FallbackFor : CacheFor)
        && !(_cutoverUtc is DateTime cut && st.ReadStartedAt < cut && now >= cut);

    private ShiftCalendar Fallback() => new(ShiftCalendar.Default(_zone).Shifts, _zone) { IsFallback = true };
}
