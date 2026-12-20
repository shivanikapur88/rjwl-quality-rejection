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
    private ShiftCalendar? _cached; private DateTime _loadedAt;
    /// <summary>R61 (Astra R60 M4): when the read behind <see cref="_cached"/> STARTED. The cutover rule below is decided by the start
    /// of the read (what the table held), not by when it finished.</summary>
    private DateTime _readStartedAt;
    /// <summary>R65 (Astra R64 M4): when the last SUCCESSFUL read started (the copy kept after a failed read is that read's).</summary>
    private DateTime? _goodReadStartedAt; private DateTime _loadStarted;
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
        if (Fresh(Now())) return _cached!;
        await _gate.WaitAsync();
        try
        {
            // R61 (Astra R60 M4): the clock is read AGAIN after the gate. A caller that waited across the cutover must not be
            // handed a calendar read before it because the time it took before waiting still looked fresh.
            if (Fresh(Now())) return _cached!;
            for (var attempt = 0; ; attempt++)
            {
                var started = Now();
                await LoadAsync();
                var finished = Now();
                (_readStartedAt, _loadedAt) = (started, finished);
                // R61 (Astra R60 M4): a read that started before the cutover instant and finished at or after it may hold the shifts
                // as they were before db/21 ran; it is not kept, the table is read again. Once: the second read starts after it.
                if (attempt == 0 && _cutoverUtc is DateTime cut && started < cut && finished >= cut) continue;
                // R65 (Astra R64 M4): the snapshot carries its own freshness: an older copy kept after a failed read is marked stale,
                // with when its read started and the cutover instant, so a machine check can require the table as it stands
                _cached = _cached!.WithFreshness(LastLoadFailed, LastLoadFailed ? _goodReadStartedAt : started, _cutoverUtc);
                return _cached;
            }
        }
        finally { _gate.Release(); }
    }

    private DateTime Now() => _time.GetUtcNow().UtcDateTime;

    private async Task LoadAsync()
    {
        // Sixth Sonnet review: bounded (every save, report and the readiness probe waits on this gate), stamped when it
        // FINISHES (a slow failed read no longer uses up the 15-second retry window), and a failed read clears the
        // connection pool so dead connections from a database restart are not handed out again one by one.
        _loadStarted = Now();
        using var cts = new CancellationTokenSource(LoadTimeout);
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        try
        {
            var shifts = await db.ShiftDefinitions.AsNoTracking().ToListAsync(cts.Token);
            // An empty or unusable table (e.g. every shift inactive) throws or falls back; both are flagged for readiness.
            _cached = shifts.Count == 0 ? Fallback() : new ShiftCalendar(shifts, _zone, _historical, _cutoverDate);
            LastLoadFailed = false;
            _goodReadStartedAt = _loadStarted;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || cts.IsCancellationRequested)
        {
            if (db.Database.GetDbConnection() is Microsoft.Data.SqlClient.SqlConnection conn) Microsoft.Data.SqlClient.SqlConnection.ClearPool(conn);
            _log.LogWarning(ex, "Could not read qa.ShiftDefinitions; using the {Which} shift calendar.", _cached is null ? "default" : "last loaded");
            _cached ??= Fallback();   // reported by /api/health/ready
            LastLoadFailed = true;    // also when an older good calendar is kept: readiness says so (Fable review)
        }
    }

    /// <summary>The last read of qa.ShiftDefinitions failed (or the table is unusable); retried after 15 seconds.</summary>
    public bool LastLoadFailed { get; private set; }

    private bool Fresh(DateTime now) => _cached is not null && now - _loadedAt < (_cached.IsFallback || LastLoadFailed ? FallbackFor : CacheFor)
        && !(_cutoverUtc is DateTime cut && _readStartedAt < cut && now >= cut);

    private ShiftCalendar Fallback() => new(ShiftCalendar.Default(_zone).Shifts, _zone) { IsFallback = true };
}
