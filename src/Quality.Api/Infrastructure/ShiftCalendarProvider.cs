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
    /// <summary>R60 (Astra M5): the S1 start (06:00 plant time) of Register:ShiftCutover in UTC. A calendar read before it is not
    /// kept past it, so the first save after the cutover reads the shift table again instead of using A/B/C for up to 5 minutes.</summary>
    private readonly DateTime? _cutoverUtc;

    public ShiftCalendarProvider(IServiceScopeFactory scopes, IConfiguration cfg, TimeProvider time, ILogger<ShiftCalendarProvider> log)
    {
        (_scopes, _time, _log) = (scopes, time, log);
        _zone = TimeZoneInfo.FindSystemTimeZoneById(cfg["Plant:TimeZoneId"] is { Length: > 0 } z ? z : "Asia/Kolkata");
        if (DateOnly.TryParse(cfg["Register:ShiftCutover"], System.Globalization.CultureInfo.InvariantCulture, out var cut))
            _cutoverUtc = TimeZoneInfo.ConvertTimeToUtc(cut.ToDateTime(Quality.Core.Register.PlantShifts.S1Start), _zone);
    }

    public async Task<ShiftCalendar> GetAsync()
    {
        var now = _time.GetUtcNow().UtcDateTime;
        if (Fresh(now)) return _cached!;
        await _gate.WaitAsync();
        try
        {
            if (Fresh(now)) return _cached!;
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
                _cached = shifts.Count == 0 ? Fallback() : new ShiftCalendar(shifts, _zone);
                LastLoadFailed = false;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || cts.IsCancellationRequested)
            {
                if (db.Database.GetDbConnection() is Microsoft.Data.SqlClient.SqlConnection conn) Microsoft.Data.SqlClient.SqlConnection.ClearPool(conn);
                _log.LogWarning(ex, "Could not read qa.ShiftDefinitions; using the {Which} shift calendar.", _cached is null ? "default" : "last loaded");
                _cached ??= Fallback();   // reported by /api/health/ready
                LastLoadFailed = true;    // also when an older good calendar is kept: readiness says so (Fable review)
            }
            _loadedAt = _time.GetUtcNow().UtcDateTime;
            return _cached;
        }
        finally { _gate.Release(); }
    }

    /// <summary>The last read of qa.ShiftDefinitions failed (or the table is unusable); retried after 15 seconds.</summary>
    public bool LastLoadFailed { get; private set; }

    private bool Fresh(DateTime now) => _cached is not null && now - _loadedAt < (_cached.IsFallback || LastLoadFailed ? FallbackFor : CacheFor)
        && !(_cutoverUtc is DateTime cut && _loadedAt < cut && now >= cut);

    private ShiftCalendar Fallback() => new(ShiftCalendar.Default(_zone).Shifts, _zone) { IsFallback = true };
}
