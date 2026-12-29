using Microsoft.EntityFrameworkCore;
using Quality.Core.Register;

namespace Quality.Data;

// db/19 rows
public sealed class RegisterStationRow { public string StationCode { get; set; } = ""; public int ShopId { get; set; } public string StationName { get; set; } = ""; public string Kinds { get; set; } = ""; public string Stage { get; set; } = ""; public bool IsActive { get; set; } }
public sealed class RegisterModelRow { public int Id { get; set; } public string ModelName { get; set; } = ""; public bool IsActive { get; set; } = true; }
public sealed class RegisterDieRow { public int Id { get; set; } public int ModelId { get; set; } public string CavityNo { get; set; } = ""; public bool IsActive { get; set; } = true; }
public sealed class RegisterDefectRow { public int Id { get; set; } public string Stage { get; set; } = ""; public string Category { get; set; } = ""; public string? Operation { get; set; } public string Name { get; set; } = ""; public int SortOrder { get; set; } public string SourceSheet { get; set; } = ""; public string SourceColumn { get; set; } = ""; public bool RequiresRemark { get; set; } public int? PhenomenonId { get; set; } public bool IsActive { get; set; }
    // R59 (db/22)
    public string? StableKey { get; set; } public int? OptionNo { get; set; } public string? ExportAlias { get; set; } public int? CatalogueVersion { get; set; } }
public sealed class StationMachineRow { public int MachineId { get; set; } public string StationCode { get; set; } = ""; }
public sealed class UserStationRow { public int UserId { get; set; } public string StationCode { get; set; } = ""; }
public sealed class RegisterSubmissionRow
{
    public Guid SubmissionId { get; set; } public string Kind { get; set; } = ""; public string StationCode { get; set; } = ""; public int ShopId { get; set; }
    public DateOnly ProductionDate { get; set; } public string ShiftCode { get; set; } = ""; public int CreatedBy { get; set; } public DateTime CreatedAt { get; set; }
    public string Status { get; set; } = ""; public int CurrentVersion { get; set; } public int? ApprovedVersion { get; set; } public int? ApprovedBy { get; set; } public DateTime? ApprovedAt { get; set; }
    public string? Signature { get; set; } public Guid? AmendsSubmissionId { get; set; } public bool IsReversal { get; set; } public string? Reason { get; set; }
    /// <summary>R59 (db/22): the row's rowversion as a number, computed by SQL Server; it rises with every committed change of the row.</summary>
    public long RowVerNum { get; set; }
}
public sealed class RegisterVersionRow { public Guid SubmissionId { get; set; } public int VersionNo { get; set; } public string Payload { get; set; } = "{}"; public int SubmittedBy { get; set; } public DateTime SubmittedAt { get; set; } public string? Note { get; set; }
    /// <summary>R61 (db/24): the route recorded when the version was created (<see cref="VersionRoutes"/>).</summary>
    public string? Route { get; set; } }
/// <summary>R61 (db/24, Astra R60 M8): group numbers seen on decisions recorded before db/23.</summary>
public sealed class RegisterReservedGroupIdRow { public Guid GroupId { get; set; } public DateTime ReservedAt { get; set; } }
public sealed class RegisterDecisionRow { public long Id { get; set; } public Guid SubmissionId { get; set; } public int VersionNo { get; set; } public string Decision { get; set; } = ""; public int DecidedBy { get; set; } public DateTime DecidedAt { get; set; } public string? Note { get; set; } public string? Signature { get; set; } public Guid? DuplicateOf { get; set; } public string? ReasonCode { get; set; } public Guid? EffectiveSubmissionId { get; set; } public int? EffectiveVersion { get; set; } }
public sealed class ShiftCloseRow { public int ShopId { get; set; } public DateOnly ProductionDate { get; set; } public string ShiftCode { get; set; } = ""; public string Status { get; set; } = ""; public int? ClosedBy { get; set; } public DateTime? ClosedAt { get; set; } public int? ReopenedBy { get; set; } public DateTime? ReopenedAt { get; set; } public string? ReopenReason { get; set; } public int Version { get; set; } public string? Note { get; set; } }
public sealed class ShiftAttendanceRow { public Guid Id { get; set; } public int UserId { get; set; } public int ShopId { get; set; } public string? StationCode { get; set; } public DateOnly ProductionDate { get; set; } public string ShiftCode { get; set; } = ""; public string MachineIds { get; set; } = ""; public DateTime StartedAt { get; set; } public DateTime? EndedAt { get; set; }
    public DateTime? HandoverAt { get; set; } public int? HandoverBy { get; set; } public string? HandoverNote { get; set; } }
public sealed class StationMachineHistoryRow { public long Id { get; set; } public int MachineId { get; set; } public string? StationCode { get; set; } public string? PreviousStation { get; set; } public DateTime EffectiveFrom { get; set; } public int ChangedBy { get; set; } public DateTime ChangedAt { get; set; } }
public sealed class ReconciliationRow { public long Id { get; set; } public string Month { get; set; } = ""; public int RunBy { get; set; } public DateTime RunAt { get; set; } public string FileName { get; set; } = ""; public string FileSha256 { get; set; } = ""; public string Source { get; set; } = ""; public int Agree { get; set; } public int Differs { get; set; } public int RegisterOnly { get; set; } public int SheetOnly { get; set; } public string Verdict { get; set; } = ""; public string Lines { get; set; } = "";
    public string Scope { get; set; } = "Plant"; public bool MonthComplete { get; set; } public int Controls { get; set; } }
public sealed class RegisterDecisionGroupRow { public Guid GroupId { get; set; } public string Decision { get; set; } = ""; public int DecidedBy { get; set; } public DateTime DecidedAt { get; set; } public string? Note { get; set; } public int MemberCount { get; set; } public string Members { get; set; } = ""; }
public sealed class ShiftCoverRow { public int ShopId { get; set; } public DateOnly ProductionDate { get; set; } public string ShiftCode { get; set; } = ""; public int UserId { get; set; } public int AssignedBy { get; set; } public DateTime AssignedAt { get; set; } }

public static class RegisterModelConfig
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<RegisterStationRow>(e => { e.ToTable("RegisterStations"); e.HasKey(x => x.StationCode); });
        b.Entity<RegisterDefectRow>(e => { e.ToTable("RegisterDefects"); e.HasKey(x => x.Id); });
        b.Entity<RegisterModelRow>(e => { e.ToTable("RegisterModels"); e.HasKey(x => x.Id); });
        b.Entity<RegisterDieRow>(e => { e.ToTable("RegisterDies"); e.HasKey(x => x.Id); });
        b.Entity<StationMachineRow>(e => { e.ToTable("RegisterStationMachines"); e.HasKey(x => x.MachineId); });
        b.Entity<UserStationRow>(e => { e.ToTable("UserStations"); e.HasKey(x => new { x.UserId, x.StationCode }); });
        b.Entity<RegisterSubmissionRow>(e => { e.ToTable("RegisterSubmissions", t => t.HasTrigger("TR_RegisterSubmissions_Final")); e.HasKey(x => x.SubmissionId); e.Property(x => x.ProductionDate).HasColumnType("date"); e.Property(x => x.Signature).HasColumnType("char(64)");
            e.Property(x => x.RowVerNum).ValueGeneratedOnAddOrUpdate().Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore); });
        b.Entity<RegisterVersionRow>(e => { e.ToTable("RegisterVersions", t => t.HasTrigger("TR_RegisterVersions_AppendOnly")); e.HasKey(x => new { x.SubmissionId, x.VersionNo }); });
        b.Entity<RegisterDecisionRow>(e => { e.ToTable("RegisterDecisions", t => { t.HasTrigger("TR_RegisterDecisions_AppendOnly"); t.HasTrigger("TR_RegisterDecisions_EffectiveBinding"); }); e.HasKey(x => x.Id); e.Property(x => x.Signature).HasColumnType("char(64)"); });
        b.Entity<ShiftCloseRow>(e => { e.ToTable("ShiftCloses"); e.HasKey(x => new { x.ShopId, x.ProductionDate, x.ShiftCode }); e.Property(x => x.ProductionDate).HasColumnType("date"); });
        b.Entity<ShiftAttendanceRow>(e => { e.ToTable("ShiftAttendance"); e.HasKey(x => x.Id); e.Property(x => x.ProductionDate).HasColumnType("date"); });
        b.Entity<StationMachineHistoryRow>(e => { e.ToTable("RegisterStationMachineHistory"); e.HasKey(x => x.Id); });
        b.Entity<ReconciliationRow>(e => { e.ToTable("RegisterReconciliations"); e.HasKey(x => x.Id); e.Property(x => x.Month).IsFixedLength().HasMaxLength(7).IsUnicode(false); e.Property(x => x.FileSha256).IsFixedLength().HasMaxLength(64).IsUnicode(false); });
        b.Entity<RegisterDecisionGroupRow>(e => { e.ToTable("RegisterDecisionGroups", t => t.HasTrigger("TR_RegisterDecisionGroups_AppendOnly")); e.HasKey(x => x.GroupId); e.Property(x => x.GroupId).ValueGeneratedNever(); });
        b.Entity<RegisterReservedGroupIdRow>(e => { e.ToTable("RegisterReservedGroupIds"); e.HasKey(x => x.GroupId); e.Property(x => x.GroupId).ValueGeneratedNever(); });
        b.Entity<ShiftCoverRow>(e => { e.ToTable("ShiftCovers"); e.HasKey(x => new { x.ShopId, x.ProductionDate, x.ShiftCode, x.UserId }); e.Property(x => x.ProductionDate).HasColumnType("date"); });
    }
}

/// <summary>SQL store of the register. Each state change is one transaction: a guarded UPDATE of the submission (expected status
/// and version), then the appended version or decision row. Zero rows updated means someone else decided first.</summary>
public sealed class EfRegisterStore : IRegisterStore
{
    // SQL text only. Approval signatures still use the canonical payload JSON.
    private static readonly System.Text.Json.JsonSerializerOptions StorageJson = new(RegisterPayload.Json)
    {
        Encoder=System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.BasicLatin,
            System.Text.Unicode.UnicodeRanges.Devanagari)
    };
    private readonly MasterDbContext _db;
    public Task<RegisterHold?> FindHoldAsync(int shop, string tag, Guid? root) =>
        _db.RegisterIssues.AsNoTracking().Where(i => i.ShopId == shop && i.Issue == 8 && i.Ref != null &&
            i.Ref.ToUpper() == tag && (i.FinishedAt == null || (root != null && i.BookingId == root)))
            .OrderByDescending(i => i.BookingId != null)
            .Select(i => new RegisterHold(i.Id, i.Ref!, i.Station, i.Date, i.Shift, i.Machine, i.ModelId,
                i.Cavity, i.Created, i.Resolved, i.BookingId)).FirstOrDefaultAsync();

    public async Task<IReadOnlyDictionary<(string Tag, Guid Root), RegisterHold?>> FindHoldsAsync(int shop, IReadOnlyCollection<(string Tag, Guid Root)> asked)
    {
        var all = new Dictionary<(string, Guid), RegisterHold?>();
        foreach (var part in asked.Distinct().Chunk(500))
        {
            var tags = part.Select(a => a.Tag).Distinct().ToList(); var roots = part.Select(a => a.Root).Distinct().ToList();
            var rows = await _db.RegisterIssues.AsNoTracking().Where(i => i.ShopId == shop && i.Issue == 8 && i.Ref != null && tags.Contains(i.Ref.ToUpper()) &&
                    (i.FinishedAt == null || (i.BookingId != null && roots.Contains(i.BookingId.Value))))
                .Select(i => new { Open = i.FinishedAt == null, Hold = new RegisterHold(i.Id, i.Ref!, i.Station, i.Date, i.Shift, i.Machine, i.ModelId,
                    i.Cavity, i.Created, i.Resolved, i.BookingId) }).ToListAsync();
            var byTag = rows.ToLookup(r => r.Hold.Tag.ToUpperInvariant().TrimEnd(), StringComparer.Ordinal);   // SQL ignores blanks at the end
            foreach (var a in part)
                all[a] = byTag[a.Tag.TrimEnd()].Where(r => r.Open || r.Hold.BookingId == a.Root).OrderByDescending(r => r.Hold.BookingId != null).FirstOrDefault()?.Hold;
        }
        return all;
    }

    public EfRegisterStore(MasterDbContext db) => _db = db;
    private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

    /// <summary>A transaction of its own, or none when the call runs inside <see cref="InShiftLockAsync"/> (it joins that one).</summary>
    private sealed class Tx(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? own) : IAsyncDisposable
    {
        public Task CommitAsync() => own?.CommitAsync() ?? Task.CompletedTask;
        public Task RollbackAsync() => own?.RollbackAsync() ?? Task.CompletedTask;
        public ValueTask DisposeAsync() => own?.DisposeAsync() ?? ValueTask.CompletedTask;
    }
    private async Task<Tx> BeginAsync(System.Data.IsolationLevel? level = null) =>
        _db.Database.CurrentTransaction is not null ? new Tx(null)
        : new Tx(level is { } l ? await _db.Database.BeginTransactionAsync(l) : await _db.Database.BeginTransactionAsync());

    public async Task<T> InShiftLockAsync<T>(int shopId, DateOnly date, string shift, Func<Task<T>> work)
    {
        if (_db.Database.CurrentTransaction is not null) return await work();   // already inside one (re-entrant)
        await using var tx = await _db.Database.BeginTransactionAsync();
        var resource = $"qr-register-shift:{shopId}:{date:yyyy-MM-dd}:{shift}";
        var rc = (await _db.Database.SqlQueryRaw<int>(
            "DECLARE @rc int; EXEC @rc = sys.sp_getapplock @Resource = {0}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000; SELECT @rc AS [Value];", resource).ToListAsync()).Single();
        if (rc < 0) throw new RegisterShiftBusyException();
        try
        {
            var result = await work();
            await tx.CommitAsync();
            return result;
        }
        catch { await tx.RollbackAsync(); throw; }
        finally { _db.ChangeTracker.Clear(); }
    }

    public async Task<T> InTransactionAsync<T>(Func<Task<T>> work)
    {
        if (_db.Database.CurrentTransaction is not null) return await work();
        await using var tx = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try { var r = await work(); await tx.CommitAsync(); return r; }
        catch { await tx.RollbackAsync(); throw; }
        finally { _db.ChangeTracker.Clear(); }
    }

    public async Task<T> InChainAsync<T>(string chain, Func<Task<T>> work)
    {
        if (_db.Database.CurrentTransaction is not null) { await HoldKeyAsync(chain); return await work(); }
        await using var tx = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        try { await HoldKeyAsync(chain); var r = await work(); await tx.CommitAsync(); return r; }
        catch { await tx.RollbackAsync(); throw; }
        finally { _db.ChangeTracker.Clear(); }
    }

    public async Task<long> AddReconciliationAsync(ReconciliationRun run)
    {
        var row = new ReconciliationRow { Month = run.Month, RunBy = run.RunBy, RunAt = run.RunAt, FileName = run.FileName, FileSha256 = run.FileSha256, Source = run.Source,
            Agree = run.Agree, Differs = run.Differs, RegisterOnly = run.RegisterOnly, SheetOnly = run.SheetOnly, Verdict = run.Verdict, Lines = run.Lines,
            Scope = run.Scope, MonthComplete = run.MonthComplete, Controls = run.Controls };
        _db.Add(row); await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        return row.Id;
    }

    private static ReconciliationRun Run(ReconciliationRow x, bool lines) => new(x.Id, x.Month, x.RunBy, Utc(x.RunAt), x.FileName, x.FileSha256, x.Source, x.Agree, x.Differs, x.RegisterOnly, x.SheetOnly, x.Verdict, lines ? x.Lines : "", x.Scope, x.MonthComplete, x.Controls);

    public async Task<IReadOnlyList<ReconciliationRun>> ListReconciliationsAsync(string? month, int limit)
    {
        var q = _db.Set<ReconciliationRow>().AsNoTracking();
        if (month is not null) q = q.Where(x => x.Month == month);
        // the lines are not loaded for a list
        return (await q.OrderByDescending(x => x.RunAt).ThenByDescending(x => x.Id).Take(limit)
            .Select(x => new ReconciliationRow { Id = x.Id, Month = x.Month, RunBy = x.RunBy, RunAt = x.RunAt, FileName = x.FileName, FileSha256 = x.FileSha256, Source = x.Source,
                Agree = x.Agree, Differs = x.Differs, RegisterOnly = x.RegisterOnly, SheetOnly = x.SheetOnly, Verdict = x.Verdict, Scope = x.Scope, MonthComplete = x.MonthComplete, Controls = x.Controls })
            .ToListAsync()).Select(x => Run(x, false)).ToList();
    }

    /// <summary>B4 (Astra H9): counts and checksums of every table a month's figures and day eligibility are read from. Any
    /// entry, version, decision, shift close, attendance change or station-map change in the period changes it.</summary>
    public async Task<string> RegisterStampAsync(DateOnly from, DateOnly to)
    {
        const string sql = """
            SELECT CONCAT(
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(SubmissionId, Status, CurrentVersion, ApprovedVersion, AmendsSubmissionId, IsReversal)), 0)) FROM qa.RegisterSubmissions WHERE ProductionDate BETWEEN {0} AND {1}), '|',
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(v.SubmissionId, v.VersionNo)), 0)) FROM qa.RegisterVersions v JOIN qa.RegisterSubmissions s ON s.SubmissionId = v.SubmissionId WHERE s.ProductionDate BETWEEN {0} AND {1}), '|',
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(MAX(d.Id), 0)) FROM qa.RegisterDecisions d JOIN qa.RegisterSubmissions s ON s.SubmissionId = d.SubmissionId WHERE s.ProductionDate BETWEEN {0} AND {1}), '|',
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(ShopId, ProductionDate, ShiftCode, Status, Version)), 0)) FROM qa.ShiftCloses WHERE ProductionDate BETWEEN {0} AND {1}), '|',
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(Id, EndedAt, HandoverAt)), 0)) FROM qa.ShiftAttendance WHERE ProductionDate BETWEEN {0} AND {1}), '|',
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(MAX(Id), 0)) FROM qa.RegisterStationMachineHistory), '|',
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(MachineId, StationCode)), 0)) FROM qa.RegisterStationMachines), '|',
              -- B5 (Astra H7): the master data the eligibility, the rosters and the figures depend on: the shift definitions (which
              -- shifts are expected), shops, machines and their in-service history (the roster), stations and the model names
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(*)), 0)) FROM qa.ShiftDefinitions), '|',
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(Id, ShopCode, IsActive)), 0)) FROM qa.Shops), '|',
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(Id, ShopId, MachineCode, IsActive)), 0)) FROM qa.Machines), '|',
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(MAX(Id), 0), '.', ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(Id, Action, Timestamp)), 0)) FROM qa.AuditLog WHERE EntityType = 'Machine'), '|',
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(*)), 0)) FROM qa.RegisterStations), '|',
              (SELECT CONCAT(COUNT_BIG(*), '.', ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(*)), 0)) FROM qa.RegisterModels)
            ) AS [Value]
            """;
        return (await _db.Database.SqlQueryRaw<string>(sql, from.ToDateTime(TimeOnly.MinValue), to.ToDateTime(TimeOnly.MinValue)).ToListAsync()).Single();
    }

    public async Task<ReconciliationRun?> GetReconciliationAsync(long id) =>
        await _db.Set<ReconciliationRow>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) is { } r ? Run(r, true) : null;

    public async Task<IReadOnlyList<Station>> GetStationsAsync()
    {
        var map = (await _db.Set<StationMachineRow>().AsNoTracking().ToListAsync()).ToLookup(x => x.StationCode, x => x.MachineId);
        return (await _db.Set<RegisterStationRow>().AsNoTracking().OrderBy(x => x.StationCode).ToListAsync())
            .Select(x => new Station(x.StationCode, x.ShopId, x.StationName, x.Kinds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), x.IsActive, x.Stage,
                map[x.StationCode].OrderBy(i => i).ToList())).ToList();
    }

    /// <summary>Replaces the machines of one station (a machine moved here leaves its earlier station), in one transaction. Each
    /// machine whose station changes gets a history row: the new and earlier station, from when, by whom (B3, Astra M1).
    /// Returns the changes recorded.</summary>
    public async Task<IReadOnlyList<StationMapChange>> SetStationMachinesAsync(string stationCode, IReadOnlyCollection<int> machineIds, int changedBy, DateTime at, DateTime? effectiveFrom = null, bool dryRun = false)
    {
        await using var tx = await BeginAsync(System.Data.IsolationLevel.Serializable);
        var ids = machineIds.Distinct().ToList();
        var before = await _db.Set<StationMachineRow>().AsNoTracking().Where(x => x.StationCode == stationCode || ids.Contains(x.MachineId)).ToDictionaryAsync(x => x.MachineId, x => x.StationCode);
        var from = effectiveFrom ?? at;
        var changes = new List<StationMapChange>();
        foreach (var (m, st) in before) if (!ids.Contains(m)) changes.Add(new StationMapChange(m, null, st, from, changedBy, at));
        foreach (var m in ids) if (before.GetValueOrDefault(m) != stationCode) changes.Add(new StationMapChange(m, stationCode, before.GetValueOrDefault(m), from, changedBy, at));
        // B5 (Astra M4): the ordering check runs here, in the serializable write transaction (the set-up's check runs earlier, for
        // its preview): no change may be dated before a machine's latest recorded change. The serializable read holds a range lock
        // on those machines' history, so a concurrent change of the same machines waits for this one.
        var moving = changes.Select(c => c.MachineId).Distinct().ToList();
        if (moving.Count > 0)
        {
            var latest = await _db.Set<StationMachineHistoryRow>().Where(h => moving.Contains(h.MachineId))
                .GroupBy(h => h.MachineId).Select(g => new { MachineId = g.Key, Last = g.Max(h => h.EffectiveFrom) }).ToListAsync();
            if (latest.OrderBy(x => x.MachineId).FirstOrDefault(x => x.Last > from) is { } bad)
            {
                await tx.RollbackAsync(); _db.ChangeTracker.Clear();
                throw new StationMapSequenceException(bad.MachineId, DateTime.SpecifyKind(bad.Last, DateTimeKind.Utc), from);
            }
        }
        if (dryRun) { await tx.RollbackAsync(); _db.ChangeTracker.Clear(); return changes; }
        await _db.Set<StationMachineRow>().Where(x => x.StationCode == stationCode || ids.Contains(x.MachineId)).ExecuteDeleteAsync();
        _db.Set<StationMachineRow>().AddRange(ids.Select(i => new StationMachineRow { MachineId = i, StationCode = stationCode }));
        _db.Set<StationMachineHistoryRow>().AddRange(changes.Select(c => new StationMachineHistoryRow { MachineId = c.MachineId, StationCode = c.StationCode, PreviousStation = c.PreviousStation, EffectiveFrom = c.EffectiveFrom, ChangedBy = c.ChangedBy, ChangedAt = c.ChangedAt }));
        await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        await tx.CommitAsync();
        return changes;
    }

    public async Task<IReadOnlyList<StationMapChange>> GetStationMapChangesAsync() =>
        (await _db.Set<StationMachineHistoryRow>().AsNoTracking().OrderBy(x => x.EffectiveFrom).ThenBy(x => x.Id).ToListAsync())
        .Select(x => new StationMapChange(x.MachineId, x.StationCode, x.PreviousStation, Utc(x.EffectiveFrom), x.ChangedBy, Utc(x.ChangedAt))).ToList();

    public async Task<IReadOnlyList<DefectOption>> GetDefectsAsync() =>
        (await _db.Set<RegisterDefectRow>().AsNoTracking().OrderBy(x => x.SortOrder).ToListAsync())
        .Select(x => new DefectOption(x.Id, x.Stage, x.Category, x.Operation, x.Name, x.SortOrder, x.SourceSheet, x.SourceColumn, x.RequiresRemark, x.PhenomenonId, x.IsActive, x.StableKey, x.OptionNo, x.ExportAlias, x.CatalogueVersion)).ToList();

    public async Task<IReadOnlyList<ModelInfo>> GetModelsAsync()
    {
        var models = await _db.Set<RegisterModelRow>().AsNoTracking().OrderBy(x => x.ModelName).ToListAsync();
        var dies = (await _db.Set<RegisterDieRow>().AsNoTracking().ToListAsync()).GroupBy(d => d.ModelId).ToDictionary(g => g.Key, g => g.ToList());
        static int Num(string c) => int.TryParse(new string(c.Where(char.IsDigit).ToArray()), out var n) ? n : int.MaxValue;
        return models.Select(m => new ModelInfo(m.Id, m.ModelName, m.IsActive,
            (dies.TryGetValue(m.Id, out var ds) ? ds : []).OrderBy(d => Num(d.CavityNo)).ThenBy(d => d.CavityNo).Select(d => new DieInfo(d.Id, d.ModelId, d.CavityNo, d.IsActive)).ToList())).ToList();
    }

    public async Task<(int Models, int Dies)> AddDiesAsync(IReadOnlyList<DieMasterRow> rows, int actor, DateTime at)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var models = await _db.Set<RegisterModelRow>().ToListAsync();
        var byName = models.ToDictionary(m => m.ModelName, StringComparer.OrdinalIgnoreCase);
        var addedModels = 0;
        foreach (var name in rows.Select(r => r.Model).Distinct(StringComparer.OrdinalIgnoreCase))
            if (!byName.ContainsKey(name)) { var m = new RegisterModelRow { ModelName = name }; _db.Add(m); byName[name] = m; addedModels++; }
        await _db.SaveChangesAsync();
        var existing = (await _db.Set<RegisterDieRow>().ToListAsync()).Select(d => (d.ModelId, d.CavityNo.ToUpperInvariant())).ToHashSet();
        var addedDies = 0;
        foreach (var r in rows)
        {
            var mid = byName[r.Model].Id;
            if (existing.Add((mid, r.Cavity))) { _db.Add(new RegisterDieRow { ModelId = mid, CavityNo = r.Cavity }); addedDies++; }
        }
        if (addedModels + addedDies > 0) Recorded(Quality.Core.Common.AuditActions.DiesAdded, "RegisterDie", null, actor, at, null, new { models = addedModels, dies = addedDies });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        _db.ChangeTracker.Clear();
        return (addedModels, addedDies);
    }

    /// <summary>R128: a change of who may book where, or of the model and die master, is kept with who made it and when, in the same
    /// transaction as the change.</summary>
    private void Recorded(string action, string type, string? id, int actor, DateTime at, object? before, object? after) =>
        _db.AuditLog.Add(new Quality.Core.Entities.AuditLogEntry { UserId = actor, Action = action, EntityType = type, EntityId = id, Timestamp = at,
            OldValue = before is null ? null : System.Text.Json.JsonSerializer.Serialize(before), NewValue = after is null ? null : System.Text.Json.JsonSerializer.Serialize(after) });

    public async Task<bool> SetDieActiveAsync(int dieId, bool active, int actor, DateTime at)
    {
        await using var tx = await BeginAsync();
        var changed = await _db.Set<RegisterDieRow>().Where(d => d.Id == dieId && d.IsActive != active).ExecuteUpdateAsync(u => u.SetProperty(d => d.IsActive, active)) == 1;
        if (!changed) return await _db.Set<RegisterDieRow>().AnyAsync(d => d.Id == dieId);
        Recorded(active ? Quality.Core.Common.AuditActions.DieActivated : Quality.Core.Common.AuditActions.DieDeactivated, "RegisterDie", dieId.ToString(System.Globalization.CultureInfo.InvariantCulture), actor, at, new { active = !active }, new { active });
        await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        await tx.CommitAsync();
        return true;
    }

    public async Task<IReadOnlyList<string>> GetUserStationsAsync(int userId) =>
        await _db.Set<UserStationRow>().AsNoTracking().Where(x => x.UserId == userId).Select(x => x.StationCode).ToListAsync();

    public async Task SetUserStationsAsync(int userId, IReadOnlyCollection<string> codes, int actor, DateTime at)
    {
        await using var tx = await BeginAsync();
        var before = await _db.Set<UserStationRow>().AsNoTracking().Where(x => x.UserId == userId).Select(x => x.StationCode).OrderBy(x => x).ToListAsync();
        var after = codes.Distinct().Order(StringComparer.Ordinal).ToList();
        if (!before.ToHashSet().SetEquals(after))
            Recorded(Quality.Core.Common.AuditActions.MakerStationsSet, "User", userId.ToString(System.Globalization.CultureInfo.InvariantCulture), actor, at, before, after);
        await _db.Set<UserStationRow>().Where(x => x.UserId == userId).ExecuteDeleteAsync();
        _db.Set<UserStationRow>().AddRange(codes.Distinct().Select(c => new UserStationRow { UserId = userId, StationCode = c }));
        await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        await tx.CommitAsync();
    }

    private async Task<IReadOnlyList<Submission>> Load(IQueryable<RegisterSubmissionRow> q)
    {
        var rows = await q.AsNoTracking().ToListAsync();
        if (rows.Count == 0) return [];
        var ids = rows.Select(r => r.SubmissionId).ToList();
        var versions = (await _db.Set<RegisterVersionRow>().AsNoTracking().Where(v => ids.Contains(v.SubmissionId)).ToListAsync()).ToLookup(v => v.SubmissionId);
        var decisions = (await _db.Set<RegisterDecisionRow>().AsNoTracking().Where(v => ids.Contains(v.SubmissionId)).OrderBy(d => d.Id).ToListAsync()).ToLookup(v => v.SubmissionId);
        return rows.Select(r => new Submission
        {
            SubmissionId = r.SubmissionId, Kind = r.Kind, StationCode = r.StationCode, ShopId = r.ShopId, ProductionDate = r.ProductionDate, ShiftCode = r.ShiftCode,
            CreatedBy = r.CreatedBy, CreatedAt = Utc(r.CreatedAt), Status = r.Status, CurrentVersion = r.CurrentVersion, ApprovedVersion = r.ApprovedVersion, ApprovedBy = r.ApprovedBy,
            ApprovedAt = r.ApprovedAt is DateTime a ? Utc(a) : null, Signature = r.Signature, AmendsSubmissionId = r.AmendsSubmissionId, IsReversal = r.IsReversal, Reason = r.Reason,
            Versions = versions[r.SubmissionId].OrderBy(v => v.VersionNo).Select(ReadVersion).ToList(),
            Decisions = decisions[r.SubmissionId].Select(d => new SubmissionDecision(d.VersionNo, d.Decision, d.DecidedBy, Utc(d.DecidedAt), d.Note, d.Signature, d.DuplicateOf, d.ReasonCode, d.Id, d.EffectiveSubmissionId, d.EffectiveVersion)).ToList(),
        }).ToList();
    }

    public async Task<Submission?> GetAsync(Guid id) => (await Load(_db.Set<RegisterSubmissionRow>().Where(x => x.SubmissionId == id))).FirstOrDefault();

    private async Task<bool> IdLockAsync(Guid id)
    {
        var rc = (await _db.Database.SqlQueryRaw<int>(
            "DECLARE @rc int; EXEC @rc = sys.sp_getapplock @Resource = {0}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000; SELECT @rc AS [Value];", $"qr-register-id:{id:D}").ToListAsync()).Single();
        if (rc < 0) throw new RegisterShiftBusyException();
        return (await _db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM qa.RegisterRetiredIds WHERE SubmissionId = {0}", id).ToListAsync()).Single() > 0;
    }

    public async Task<bool> HoldIdAsync(Guid id)
    {
        if (_db.Database.CurrentTransaction is null) throw new InvalidOperationException("HoldIdAsync runs inside the insert's transaction.");
        return await IdLockAsync(id);
    }

    /// <summary>B8 (Astra M3): settles an id under its lock. Held: the stored entry. RetiredBy: who retired the id (this call, or an
    /// earlier one), so that a retirement belongs to one person and another person's retirement of the same id is refused.</summary>
    public async Task<(Submission? Held, int? RetiredBy)> RetireIdAsync(Guid id, int userId, DateTime at)
    {
        int? by;
        await using (var tx = await _db.Database.BeginTransactionAsync())
        {
            await IdLockAsync(id);
            var held = await _db.Set<RegisterSubmissionRow>().AsNoTracking().AnyAsync(x => x.SubmissionId == id);
            if (held) { await tx.CommitAsync(); return (await GetAsync(id), null); }
            by = (await _db.Database.SqlQueryRaw<int>("SELECT RetiredBy AS [Value] FROM qa.RegisterRetiredIds WHERE SubmissionId = {0}", id).ToListAsync()).Cast<int?>().FirstOrDefault();
            if (by is null)
            {
                await _db.Database.ExecuteSqlRawAsync("INSERT INTO qa.RegisterRetiredIds (SubmissionId, RetiredBy, RetiredAt) VALUES ({0}, {1}, {2})", id, userId, at);
                by = userId;
            }
            await tx.CommitAsync();
        }
        return (null, by);
    }

    /// <summary>B9 (Astra H1): see <see cref="IRegisterStore.LinkReplacementAsync"/>. ReplacedBy is set once and never changed.</summary>
    public async Task<ReplacementLink> LinkReplacementAsync(Guid retiredId, Guid replacementId, int userId, string role)
    {
        if (_db.Database.CurrentTransaction is null) throw new InvalidOperationException("LinkReplacementAsync runs inside the insert's transaction.");
        if (!await IdLockAsync(retiredId)) return ReplacementLink.NotRetired;
        var row = (await _db.Database.SqlQueryRaw<RetiredRow>("SELECT RetiredBy, ReplacedBy FROM qa.RegisterRetiredIds WHERE SubmissionId = {0}", retiredId).ToListAsync()).Single();
        if (row.RetiredBy != userId) return ReplacementLink.OtherOwner;
        if (row.ReplacedBy is Guid other) return other == replacementId ? ReplacementLink.Linked : ReplacementLink.AlreadyReplaced;
        await _db.Database.ExecuteSqlRawAsync("UPDATE qa.RegisterRetiredIds SET ReplacedBy = {1}, ReplacedRole = {2} WHERE SubmissionId = {0} AND ReplacedBy IS NULL", retiredId, replacementId, role);
        return ReplacementLink.Linked;
    }
    private sealed class RetiredRow { public int RetiredBy { get; set; } public Guid? ReplacedBy { get; set; } }
    private sealed class LinkRow { public Guid SubmissionId { get; set; } public string? ReplacedRole { get; set; } }

    /// <summary>B10 (Astra M4) / B11 (Astra L1): see <see cref="IRegisterStore.ReplacedForAsync"/>. A link recorded before B11 has no
    /// role. B12 (Astra M1): it is returned as <see cref="ReplacedRoles.Legacy"/>, never guessed: B10 could link an original AND an
    /// attempt to one correction without roles, so "Original" for both made a replay of it throw.</summary>
    public async Task<IReadOnlyList<ReplacedLink>> ReplacedForAsync(Guid replacementId) =>
        (await _db.Database.SqlQueryRaw<LinkRow>("SELECT SubmissionId, ReplacedRole FROM qa.RegisterRetiredIds WHERE ReplacedBy = {0}", replacementId).ToListAsync())
        .Select(x => new ReplacedLink(x.SubmissionId, x.ReplacedRole ?? ReplacedRoles.Legacy)).ToList();

    private sealed class CloseOpRow { public Guid CloseId { get; set; } public int UserId { get; set; } public Guid? AttendanceId { get; set; } public int? ShopId { get; set; } public DateTime? ProductionDate { get; set; } public string? ShiftCode { get; set; } public string Outcome { get; set; } = ""; public DateTime At { get; set; } }
    private async Task<CloseOp?> CloseOpLockedAsync(Guid closeId)
    {
        var rc = (await _db.Database.SqlQueryRaw<int>(
            "DECLARE @rc int; EXEC @rc = sys.sp_getapplock @Resource = {0}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000; SELECT @rc AS [Value];", $"qr-register-close:{closeId:D}").ToListAsync()).Single();
        if (rc < 0) throw new RegisterShiftBusyException();
        var r = (await _db.Database.SqlQueryRaw<CloseOpRow>("SELECT CloseId, UserId, AttendanceId, ShopId, CAST(ProductionDate AS datetime2) AS ProductionDate, ShiftCode, Outcome, At FROM qa.RegisterCloseOps WHERE CloseId = {0}", closeId).ToListAsync()).FirstOrDefault();
        return r is null ? null : new CloseOp(r.CloseId, r.UserId, r.AttendanceId, r.ShopId, r.ProductionDate is DateTime d ? DateOnly.FromDateTime(d) : null, r.ShiftCode, r.Outcome, Utc(r.At));
    }
    private Task InsertCloseOpAsync(CloseOp op)
    {
        static Microsoft.Data.SqlClient.SqlParameter P(string n, System.Data.SqlDbType t, object? v) => new(n, t) { Value = v ?? DBNull.Value };
        return _db.Database.ExecuteSqlRawAsync("INSERT INTO qa.RegisterCloseOps (CloseId, UserId, AttendanceId, ShopId, ProductionDate, ShiftCode, Outcome, At) VALUES (@c, @u, @a, @s, @d, @sh, @o, @at)",
            P("@c", System.Data.SqlDbType.UniqueIdentifier, op.CloseId), P("@u", System.Data.SqlDbType.Int, op.UserId), P("@a", System.Data.SqlDbType.UniqueIdentifier, op.AttendanceId),
            P("@s", System.Data.SqlDbType.Int, op.ShopId), P("@d", System.Data.SqlDbType.Date, op.ProductionDate?.ToDateTime(TimeOnly.MinValue)), P("@sh", System.Data.SqlDbType.NVarChar, op.ShiftCode),
            P("@o", System.Data.SqlDbType.NVarChar, op.Outcome), P("@at", System.Data.SqlDbType.DateTime2, op.At));
    }

    /// <summary>B11 (Astra H3): see <see cref="IRegisterStore.HoldCloseOpAsync"/>.</summary>
    public async Task<CloseOp?> HoldCloseOpAsync(Guid closeId)
    {
        if (_db.Database.CurrentTransaction is null) throw new InvalidOperationException("HoldCloseOpAsync runs inside the Close's transaction.");
        return await CloseOpLockedAsync(closeId);
    }
    public async Task AddCloseOpAsync(CloseOp op)
    {
        if (_db.Database.CurrentTransaction is null) throw new InvalidOperationException("AddCloseOpAsync runs inside the Close's transaction.");
        await InsertCloseOpAsync(op);
    }
    /// <summary>B11 (Astra H3): see <see cref="IRegisterStore.SettleCloseOpAsync"/>.</summary>
    public async Task<CloseOp?> SettleCloseOpAsync(Guid closeId, int userId, bool cancel, DateTime at)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        var op = await CloseOpLockedAsync(closeId);
        if (op is null && cancel) { op = new CloseOp(closeId, userId, null, null, null, null, CloseOutcomes.Cancelled, at); await InsertCloseOpAsync(op); }
        await tx.CommitAsync();
        return op;
    }

    // The immutable first version owns the order. Old readers ignore the reserved JSON members.
    private static string StoredPayload(SubmissionVersion v)
    {
        if (v.RequestOrder == 0) return System.Text.Json.JsonSerializer.Serialize(v.Payload, StorageJson);
        var json = System.Text.Json.Nodes.JsonNode.Parse(v.Payload.ToJson())!.AsObject();
        if (v.ReversalRequestHash != null) json["_reversalRequestHash"] = v.ReversalRequestHash;
        json["_requestOrder"] = v.RequestOrder;
        json["_approvedThrough"] = v.ApprovedThrough;
        return json.ToJsonString(StorageJson);
    }

    private static SubmissionVersion ReadVersion(RegisterVersionRow v)
    {
        var version = new SubmissionVersion(v.VersionNo, RegisterPayload.FromJson(v.Payload), v.SubmittedBy, Utc(v.SubmittedAt), v.Note, v.Route);
        if (v.VersionNo != 1 || !v.Payload.Contains("\"_requestOrder\"")) return version;
        using var doc = System.Text.Json.JsonDocument.Parse(v.Payload);
        return version with { RequestOrder = doc.RootElement.GetProperty("_requestOrder").GetInt64(),
            ReversalRequestHash = doc.RootElement.TryGetProperty("_reversalRequestHash",out var hash) ? hash.GetString() : null,
            ApprovedThrough = doc.RootElement.GetProperty("_approvedThrough").GetInt64() };
    }

    public async Task<bool> TryInsertAsync(Submission s)
    {
        await using var tx = await BeginAsync();
        try
        {
            _db.Set<RegisterSubmissionRow>().Add(new RegisterSubmissionRow
            {
                SubmissionId = s.SubmissionId, Kind = s.Kind, StationCode = s.StationCode, ShopId = s.ShopId, ProductionDate = s.ProductionDate, ShiftCode = s.ShiftCode,
                CreatedBy = s.CreatedBy, CreatedAt = s.CreatedAt, Status = s.Status, CurrentVersion = s.CurrentVersion, AmendsSubmissionId = s.AmendsSubmissionId, IsReversal = s.IsReversal, Reason = s.Reason,
            });
            foreach (var v in s.Versions)
                _db.Set<RegisterVersionRow>().Add(new RegisterVersionRow { SubmissionId = s.SubmissionId, VersionNo = v.VersionNo, Payload = StoredPayload(v), SubmittedBy = v.SubmittedBy, SubmittedAt = v.SubmittedAt, Note = v.Note, Route = v.Route });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return true;
        }
        catch (DbUpdateException ex) when (Quality.Core.Abstractions.DbErrors.SqlNumber(ex) is 2627 or 2601)   // the same id was inserted first by a concurrent retry
        {
            await tx.RollbackAsync();
            return false;
        }
        finally { _db.ChangeTracker.Clear(); }
    }

    public async Task<bool> TryAddVersionAsync(Guid id, string expectedStatus, int expectedVersion, SubmissionVersion next)
    {
        await using var tx = await BeginAsync();
        var n = await _db.Set<RegisterSubmissionRow>().Where(x => x.SubmissionId == id && x.Status == expectedStatus && x.CurrentVersion == expectedVersion)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.CurrentVersion, next.VersionNo).SetProperty(x => x.Status, SubmissionStatus.Submitted));
        if (n != 1) { await tx.RollbackAsync(); return false; }
        _db.Set<RegisterVersionRow>().Add(new RegisterVersionRow { SubmissionId = id, VersionNo = next.VersionNo, Payload = System.Text.Json.JsonSerializer.Serialize(next.Payload, StorageJson), SubmittedBy = next.SubmittedBy, SubmittedAt = next.SubmittedAt, Note = next.Note, Route = next.Route });
        await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        await tx.CommitAsync();
        return true;
    }

    public async Task<bool> TryDecideAsync(Guid id, string expectedStatus, int expectedVersion, SubmissionDecision d, string newStatus)
    {
        await using var tx = await BeginAsync();
        var q = _db.Set<RegisterSubmissionRow>().Where(x => x.SubmissionId == id && x.Status == expectedStatus && x.CurrentVersion == expectedVersion);
        // R59 revised: a rework result keeps the status (newStatus == expectedStatus); it never re-signs an approved entry
        var n = newStatus == SubmissionStatus.Approved && expectedStatus != SubmissionStatus.Approved
            ? await q.ExecuteUpdateAsync(u => u.SetProperty(x => x.Status, newStatus).SetProperty(x => x.ApprovedVersion, d.VersionNo).SetProperty(x => x.ApprovedBy, d.DecidedBy)
                .SetProperty(x => x.ApprovedAt, d.DecidedAt).SetProperty(x => x.Signature, d.Signature))
            : await q.ExecuteUpdateAsync(u => u.SetProperty(x => x.Status, newStatus));
        if (n != 1) { await tx.RollbackAsync(); return false; }
        _db.Set<RegisterDecisionRow>().Add(new RegisterDecisionRow { SubmissionId = id, VersionNo = d.VersionNo, Decision = d.Decision, DecidedBy = d.DecidedBy, DecidedAt = d.DecidedAt, Note = d.Note, Signature = d.Signature, DuplicateOf = d.DuplicateOf, ReasonCode = d.ReasonCode });
        await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        await tx.CommitAsync();
        return true;
    }

    /// <summary>R61 (Astra R60 M1): the ONE rule for "this booking takes a rework result", used by the awaiting-result list and the write:
    /// an ordinary rework booking (not an amendment or reversal row) that is awaiting review or approved, and whose booking is in force:
    /// no approved reversal removed it. R62 (Astra R61 M3): <paramref name="reversed"/> holds every original booking an approved reversal
    /// removed through ANY number of amendments (R, A1 amends R, A2 amends A1, a reversal of A2 removes R), the same chain the posted
    /// figures follow (PostedView).</summary>
    private static System.Linq.Expressions.Expression<Func<RegisterSubmissionRow, bool>> OutcomeEligible(IReadOnlyCollection<Guid> reversed) =>
        x => x.Kind == RegisterKinds.Rework && x.AmendsSubmissionId == null && !x.IsReversal
            && (x.Status == SubmissionStatus.Submitted || x.Status == SubmissionStatus.Verified || x.Status == SubmissionStatus.Approved)
            && !reversed.Contains(x.SubmissionId);

    /// <summary>R62 (Astra R61 M3): the original bookings that an approved reversal removed, following each reversal's target up its chain
    /// of amendments to the original (as PostedView.Resolve finds the root). Reversals are signed one by one by the plant Quality
    /// Manager, so the set is small; the walk stops at the original or at a loop.
    /// R63 (Astra R62 M3): removed in the FINAL state, as the posted figures resolve it: of everything approved below the original
    /// (amendments and reversals, any depth), the one approved last is in force. A reversal approved last removes the booking; an
    /// amendment approved after the reversal restores it (the booking awaits its result again, and takes it).</summary>
    private async Task<IReadOnlyCollection<Guid>> ReversedRootsAsync()
    {
        var subs = _db.Set<RegisterSubmissionRow>().AsNoTracking();
        var frontier = (await subs.Where(r => r.IsReversal && r.Status == SubmissionStatus.Approved && r.AmendsSubmissionId != null)
            .Select(r => r.AmendsSubmissionId!.Value).ToListAsync()).ToHashSet();
        var roots = new HashSet<Guid>();
        var seen = new HashSet<Guid>();
        while (frontier.Count > 0)
        {
            var ids = frontier.Where(seen.Add).ToList();
            if (ids.Count == 0) break;
            var up = await subs.Where(m => ids.Contains(m.SubmissionId)).Select(m => new { m.SubmissionId, m.AmendsSubmissionId }).ToListAsync();
            frontier = [];
            foreach (var m in up)
                if (m.AmendsSubmissionId is Guid parent) frontier.Add(parent); else roots.Add(m.SubmissionId);
        }
        if (roots.Count == 0) return roots;
        return await RemovedAsync(roots);
    }

    /// <summary>R124: which of <paramref name="roots"/> an approved reversal removed, from their own chains only (see above).</summary>
    private async Task<IReadOnlyCollection<Guid>> RemovedAsync(IReadOnlyCollection<Guid> roots)
    {
        var chain = await ChainDownAsync(roots);
        var removed = new HashSet<Guid>();
        foreach (var root in roots)
        {
            var last = chain.Where(kv => kv.Key != root && kv.Value.Status == SubmissionStatus.Approved && kv.Value.ApprovedAt is not null && RootIn(chain, kv.Key) == root)
                .OrderBy(kv => kv.Value.ApprovedAt).ThenBy(kv => kv.Value.ApprovalSeq).Select(kv => (bool?)kv.Value.Reversal).LastOrDefault();
            if (last == true) removed.Add(root);
        }
        return removed;
    }

    /// <summary>R63: one row of a booking's chain (the booking or an amendment or reversal below it), with its current version's payload.</summary>
    private sealed record ChainRow(Guid? Amends, string Status, bool Reversal, DateTime? ApprovedAt, DateOnly Date, string Payload, long ApprovalSeq = 0);

    /// <summary>R63 (Astra R62 M7): every row of the chains below <paramref name="roots"/> (the roots included), at ANY depth: the walk goes on
    /// until no row it has not seen is found, so a loop ends and no chain is cut short (R62 stopped after 64 levels and judged the
    /// partial chain).</summary>
    private async Task<Dictionary<Guid, ChainRow>> ChainDownAsync(IEnumerable<Guid> roots)
    {
        var subs = _db.Set<RegisterSubmissionRow>().AsNoTracking();
        var versions = _db.Set<RegisterVersionRow>().AsNoTracking();
        var decisions = _db.Set<RegisterDecisionRow>().AsNoTracking();
        var chain = new Dictionary<Guid, ChainRow>();
        var frontier = roots.Distinct().ToList();
        var asked = new HashSet<Guid>();
        while (frontier.Count > 0)
        {
            var ids = frontier.Where(asked.Add).ToList();
            if (ids.Count == 0) break;
            // R124: two lookups by key joined, not one condition with OR: that read (and, in a decision's transaction, locked) the whole table
            var near = subs.Where(s => ids.Contains(s.SubmissionId)).Concat(subs.Where(s => s.AmendsSubmissionId != null && ids.Contains(s.AmendsSubmissionId.Value)));
            var rows = await (from s in near
                              join v in versions on new { s.SubmissionId, No = s.CurrentVersion } equals new { v.SubmissionId, No = v.VersionNo }
                              select new { s.SubmissionId, s.AmendsSubmissionId, s.Status, s.IsReversal, s.ApprovedAt, s.ProductionDate, v.Payload,
                                           Seq = decisions.Where(d => d.SubmissionId == s.SubmissionId && (d.Decision == Decisions.Verify || d.Decision == Decisions.Approve)).Max(d => (long?)d.Id) }).ToListAsync();
            frontier = [];
            foreach (var r in rows)
                if (chain.TryAdd(r.SubmissionId, new ChainRow(r.AmendsSubmissionId, r.Status, r.IsReversal, r.ApprovedAt, r.ProductionDate, r.Payload, r.Seq ?? 0)) && !asked.Contains(r.SubmissionId))
                    frontier.Add(r.SubmissionId);
        }
        return chain;
    }

    /// <summary>The original a row of <paramref name="chain"/> belongs to (up its amendment links; a loop stops).</summary>
    private static Guid RootIn(Dictionary<Guid, ChainRow> chain, Guid id)
    {
        var seen = new HashSet<Guid>();
        while (chain.TryGetValue(id, out var c) && c.Amends is Guid next && chain.ContainsKey(next) && seen.Add(id)) id = next;
        return id;
    }

    /// <summary>R78 (Astra R77 M3): the chains of many bookings, each exactly as <see cref="ChainAsync"/> gives it, read in batches of
    /// 500 roots (a few queries per batch, not per booking).</summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Submission>>> ChainsAsync(IReadOnlyCollection<Guid> roots)
    {
        var result = new Dictionary<Guid, IReadOnlyList<Submission>>();
        foreach (var part in roots.Distinct().Chunk(500))
        {
            var chain = await ChainDownAsync(part);
            var loaded = new Dictionary<Guid, Submission>();
            foreach (var ids in chain.Keys.Chunk(1000))
                foreach (var s in await Load(_db.Set<RegisterSubmissionRow>().Where(x => ids.Contains(x.SubmissionId)))) loaded[s.SubmissionId] = s;
            var below = chain.Where(kv => kv.Value.Amends is not null).ToLookup(kv => kv.Value.Amends!.Value, kv => kv.Key);
            foreach (var root in part)
            {
                var list = new List<Submission>(); var seen = new HashSet<Guid>(); var todo = new Stack<Guid>([root]);
                while (todo.Count > 0)
                {
                    var id = todo.Pop();
                    if (!seen.Add(id) || !loaded.TryGetValue(id, out var s)) continue;
                    list.Add(s);
                    foreach (var k in below[id]) todo.Push(k);
                }
                result[root] = list;
            }
        }
        return result;
    }

    public async Task<IReadOnlyList<Submission>> ChainAsync(Guid rootId)
    {
        var ids = (await ChainDownAsync([rootId])).Keys.ToList();
        return ids.Count == 0 ? [] : await Load(_db.Set<RegisterSubmissionRow>().Where(x => ids.Contains(x.SubmissionId)));
    }

    public async Task<IReadOnlyList<TaggedDecision>> GroupTaggedDecisionsAsync(Guid groupId)
    {
        var tag = $"Group {groupId:N} (";
        return (await _db.Set<RegisterDecisionRow>().AsNoTracking()
            .Where(d => (d.Decision == Decisions.Verify || d.Decision == Decisions.Approve) && d.Note != null && d.Note.StartsWith(tag))
            .OrderBy(d => d.Id).Select(d => new { d.SubmissionId, d.VersionNo, d.Decision, d.DecidedBy, d.Note, d.DecidedAt }).ToListAsync())
            .Select(d => new TaggedDecision(d.SubmissionId, d.VersionNo, d.Decision, d.DecidedBy, d.Note, Utc(d.DecidedAt))).ToList();
    }

    public async Task<OutcomeWrite> TryAddOutcomeAsync(Guid id, int expectedVersion, SubmissionDecision d)
    {
        await using var tx = await BeginAsync();
        try
        {
            // the booking row is locked (UPDLOCK, HOLDLOCK) and read, never updated: an approved booking stays exactly as signed
            await _db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM qa.RegisterSubmissions WITH (UPDLOCK, HOLDLOCK) WHERE SubmissionId = {0}", id).ToListAsync();
            // R61 (Astra R60 M1): then the same eligibility rule as the awaiting-result list, on the locked row
            var eligible = await _db.Set<RegisterSubmissionRow>().Where(x => x.SubmissionId == id && x.CurrentVersion == expectedVersion).Where(OutcomeEligible(await RemovedAsync([id]))).CountAsync();
            if (eligible != 1) { await tx.RollbackAsync(); return OutcomeWrite.Changed; }
            // R65 (Astra R64 H4, db/25): with the booking it was recorded against (the amendment in force, or the rework booking itself)
            _db.Set<RegisterDecisionRow>().Add(new RegisterDecisionRow { SubmissionId = id, VersionNo = d.VersionNo, Decision = d.Decision, DecidedBy = d.DecidedBy, DecidedAt = d.DecidedAt, Note = d.Note,
                EffectiveSubmissionId = d.EffectiveId, EffectiveVersion = d.EffectiveVersion });
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return OutcomeWrite.Added;
        }
        catch (DbUpdateException ex) when (Quality.Core.Abstractions.DbErrors.SqlNumber(ex) is 2627 or 2601)   // db/23: one result per version
        {
            await tx.RollbackAsync();
            return OutcomeWrite.Taken;
        }
        finally { _db.ChangeTracker.Clear(); }
    }

    public async Task HoldKeyAsync(string resource)
    {
        if (_db.Database.CurrentTransaction is null) throw new InvalidOperationException("HoldKeyAsync runs inside the caller's transaction.");
        var rc = (await _db.Database.SqlQueryRaw<int>(
            "DECLARE @rc int; EXEC @rc = sys.sp_getapplock @Resource = {0}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000; SELECT @rc AS [Value];", resource).ToListAsync()).Single();
        if (rc < 0) throw new RegisterShiftBusyException();
    }

    public async Task HoldEntriesAsync(IReadOnlyCollection<Guid> ids)
    {
        if (_db.Database.CurrentTransaction is null) throw new InvalidOperationException("HoldEntriesAsync runs inside the caller's transaction.");
        // one request, one entry after the other in one fixed order (a set in one statement would be locked in an order the server chooses)
        await _db.Database.ExecuteSqlRawAsync("""
            DECLARE @all nvarchar(max) = {0}, @k int = 0, @s nvarchar(20);
            WHILE @k * 36 < LEN(@all)
            BEGIN
                SELECT @s = Status FROM qa.RegisterSubmissions WITH (UPDLOCK, ROWLOCK) WHERE SubmissionId = CAST(SUBSTRING(@all, @k * 36 + 1, 36) AS uniqueidentifier);
                SET @k += 1;
            END
            """, string.Concat(ids.Distinct().Order().Select(i => i.ToString("D"))));
    }

    public async Task<DecisionGroup?> GetDecisionGroupAsync(Guid groupId) =>
        await _db.Set<RegisterDecisionGroupRow>().AsNoTracking().Where(x => x.GroupId == groupId)
            .Select(x => new DecisionGroup(x.GroupId, x.Decision, x.DecidedBy, DateTime.SpecifyKind(x.DecidedAt, DateTimeKind.Utc), x.Note, x.MemberCount, x.Members)).FirstOrDefaultAsync();

    public Task<bool> IsGroupIdReservedAsync(Guid groupId) => _db.Set<RegisterReservedGroupIdRow>().AsNoTracking().AnyAsync(x => x.GroupId == groupId);

    public async Task<bool> TryAddDecisionGroupAsync(DecisionGroup g)
    {
        if (_db.Database.CurrentTransaction is null) throw new InvalidOperationException("TryAddDecisionGroupAsync runs inside the group's transaction.");
        // the group number's lock first: a second copy of the same group waits here, then finds the row
        await HoldKeyAsync(RegisterService.GroupKey(g.GroupId));
        if (await _db.Set<RegisterDecisionGroupRow>().AsNoTracking().AnyAsync(x => x.GroupId == g.GroupId)) return false;
        // R62 (Astra R61 H1): a number closed by a refusal or a settle (or reserved by db/24) is never recorded
        if (await _db.Set<RegisterReservedGroupIdRow>().AsNoTracking().AnyAsync(x => x.GroupId == g.GroupId)) return false;
        _db.Set<RegisterDecisionGroupRow>().Add(new RegisterDecisionGroupRow { GroupId = g.GroupId, Decision = g.Decision, DecidedBy = g.DecidedBy, DecidedAt = g.DecidedAt, Note = g.Note, MemberCount = g.MemberCount, Members = g.Members });
        await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        return true;
    }

    // R128: the number's lock alone; two people closing two different numbers never wait for each other
    public Task<DecisionGroup?> CloseGroupIdAsync(Guid groupId) => InChainAsync(RegisterService.GroupKey(groupId), async () =>
    {
        if (await GetDecisionGroupAsync(groupId) is { } g) return g;
        if (!await _db.Set<RegisterReservedGroupIdRow>().AsNoTracking().AnyAsync(x => x.GroupId == groupId))
        {
            _db.Set<RegisterReservedGroupIdRow>().Add(new RegisterReservedGroupIdRow { GroupId = groupId, ReservedAt = DateTime.UtcNow });
            await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        }
        return (DecisionGroup?)null;
    });

    private static System.Linq.Expressions.Expression<Func<RegisterSubmissionRow, bool>> Not(System.Linq.Expressions.Expression<Func<RegisterSubmissionRow, bool>> a) =>
        System.Linq.Expressions.Expression.Lambda<Func<RegisterSubmissionRow, bool>>(System.Linq.Expressions.Expression.Not(a.Body), a.Parameters[0]);

    /// <summary>a OR b over one row parameter (EF translates the combined body as one WHERE).</summary>
    private static System.Linq.Expressions.Expression<Func<RegisterSubmissionRow, bool>> Or(System.Linq.Expressions.Expression<Func<RegisterSubmissionRow, bool>> a, System.Linq.Expressions.Expression<Func<RegisterSubmissionRow, bool>> b)
    {
        var body = new ParamSwap(b.Parameters[0], a.Parameters[0]).Visit(b.Body)!;
        return System.Linq.Expressions.Expression.Lambda<Func<RegisterSubmissionRow, bool>>(System.Linq.Expressions.Expression.OrElse(a.Body, body), a.Parameters[0]);
    }
    private sealed class ParamSwap(System.Linq.Expressions.ParameterExpression from, System.Linq.Expressions.ParameterExpression to) : System.Linq.Expressions.ExpressionVisitor
    {
        protected override System.Linq.Expressions.Expression VisitParameter(System.Linq.Expressions.ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }

    /// <summary>R62 (Astra R61 M3): <see cref="Filter"/> with the reversed originals read first when the query asks for the awaiting-result list.</summary>
    private async Task<IQueryable<RegisterSubmissionRow>> FilterAsync(RegisterQuery q, bool status = true) =>
        Filter(q, status, q.AwaitingOutcome ? await ReversedRootsAsync() : null);

    private IQueryable<RegisterSubmissionRow> Filter(RegisterQuery q, bool status = true, IReadOnlyCollection<Guid>? reversed = null)
    {
        var s = _db.Set<RegisterSubmissionRow>().AsQueryable();
        if (q.ShopIds is not null)
        {
            var ids = q.ShopIds.ToList();
            System.Linq.Expressions.Expression<Func<RegisterSubmissionRow, bool>> pred = x => ids.Contains(x.ShopId);
            // R58 (Astra R57 H5): a covered shop's entry counts only for the day and shift the cover names, decided here, before any limit
            if (q.CoverUserId is int cu && q.CoverShopIds is { Count: > 0 })
            {
                var cov = q.CoverShopIds.ToList();
                var covers = _db.Set<ShiftCoverRow>().Where(c => c.UserId == cu);
                pred = Or(pred, x => cov.Contains(x.ShopId) && covers.Any(c => c.ShopId == x.ShopId && c.ProductionDate == x.ProductionDate && c.ShiftCode == x.ShiftCode));
            }
            // R59 revised: a dated reciprocal cover adds the other shop's entries of the cover's production days only
            foreach (var d in q.DatedShops ?? [])
            {
                var (sid, from, to) = (d.ShopId, d.From, d.To ?? DateOnly.MaxValue);
                pred = Or(pred, x => x.ShopId == sid && x.ProductionDate >= from && x.ProductionDate <= to);
            }
            s = s.Where(pred);
        }
        if (q.Ids is not null) { var only = q.Ids.ToList(); s = s.Where(x => only.Contains(x.SubmissionId)); }   // R78 (Astra R77 M3)
        if (q.From is DateOnly f) s = s.Where(x => x.ProductionDate >= f);
        if (q.To is DateOnly t) s = s.Where(x => x.ProductionDate <= t);
        if (q.ShiftCode is not null) s = s.Where(x => x.ShiftCode == q.ShiftCode);
        // R60 (Astra R59 H2): rework bookings whose current version has no PASS/FAIL yet, also once approved (the Section Incharge's list)
        if (q.AwaitingOutcome)
        {
            var dec = _db.Set<RegisterDecisionRow>();
            // R61 (Astra R60 M1): the one eligibility rule of the write (OutcomeEligible), then "no result on this version yet"
            s = s.Where(OutcomeEligible(reversed ?? throw new InvalidOperationException("The awaiting-result list needs the reversed originals (FilterAsync)."))).Where(x => !dec.Any(d => d.SubmissionId == x.SubmissionId && d.VersionNo == x.CurrentVersion && (d.Decision == Decisions.ReworkPass || d.Decision == Decisions.ReworkFail)));
        }
        // R61 (Astra R60 H3): the HOD's month-end resolution, by the route recorded on the current version (db/24); a version written
        // before db/24 by the fact recorded then (made by someone other than the maker of an ordinary booking)
        if (q.HodRoute is bool hod)
        {
            var vs = _db.Set<RegisterVersionRow>();
            System.Linq.Expressions.Expression<Func<RegisterSubmissionRow, bool>> isHod = x => x.Status == SubmissionStatus.Submitted && x.AmendsSubmissionId == null
                && vs.Any(v => v.SubmissionId == x.SubmissionId && v.VersionNo == x.CurrentVersion && (v.Route == VersionRoutes.HodResolution || (v.Route == null && v.SubmittedBy != x.CreatedBy)));
            s = hod ? s.Where(isHod) : s.Where(Not(isHod));
        }
        if (q.StationCodes is { } st) { var codes = st.ToList(); s = s.Where(x => codes.Contains(x.StationCode)); }
        if (q.Kind is string kind) s = s.Where(x => x.Kind == kind);   // R79 (Astra R78 M2): one review row's kind
        if (q.ExcludeVoided) s = s.Where(x => x.Status != SubmissionStatus.Voided);   // R75 (Astra R74 H2): before the limit
        if (status && q.Status is not null) s = s.Where(x => x.Status == q.Status);
        if (q.CreatedBy is int c) s = s.Where(x => x.CreatedBy == c);
        if (q.Amendments is true) s = s.Where(x => x.AmendsSubmissionId != null);
        else if (q.Amendments is false) s = s.Where(x => x.AmendsSubmissionId == null);
        // R57 (Astra R56 M1): a page starts AFTER the last entry shown (its time and number, in the list's own order), not at a
        // count: an entry decided meanwhile on an earlier page no longer shifts the next page past one that is still waiting.
        // (Counts take it too: "how many are left after this page".)
        if (q.AfterAt is DateTime at && q.AfterId is Guid aid)
            s = q.OldestFirst ? s.Where(x => x.CreatedAt > at || (x.CreatedAt == at && x.SubmissionId.CompareTo(aid) > 0))
                              : s.Where(x => x.CreatedAt < at || (x.CreatedAt == at && x.SubmissionId.CompareTo(aid) > 0));
        // R58 (Astra R57 M5): the pages already read (at or before the cursor, in the list's order) and what entered or changed since a time
        if (q.UpToAt is DateTime ut && q.UpToId is Guid uid)
            s = q.OldestFirst ? s.Where(x => x.CreatedAt < ut || (x.CreatedAt == ut && x.SubmissionId.CompareTo(uid) <= 0))
                              : s.Where(x => x.CreatedAt > ut || (x.CreatedAt == ut && x.SubmissionId.CompareTo(uid) <= 0));
        // R59: changed by a transaction that had not committed when the first page was read (its watermark), whatever its clock time
        if (q.ChangedFromRv is long rv) s = s.Where(x => x.RowVerNum >= rv);
        if (q.EnteredSince is DateTime es)
        {
            var versions = _db.Set<RegisterVersionRow>(); var decisions = _db.Set<RegisterDecisionRow>();
            s = s.Where(x => versions.Any(v => v.SubmissionId == x.SubmissionId && v.SubmittedAt >= es) || decisions.Any(d => d.SubmissionId == x.SubmissionId && d.DecidedAt >= es));
        }
        return s;
    }

    public Task<List<ReportHold>> ReportHoldsAsync(List<int> shops, DateOnly first, DateOnly end, string shift) =>
        _db.RegisterIssues.AsNoTracking().Where(x => x.Issue == 8 && x.Date >= first && x.Date < end &&
            shops.Contains(x.ShopId) && (shift == "S1+S2" ? x.Shift == "S1" || x.Shift == "S2" : x.Shift == shift))
            .OrderBy(x => x.Created).ThenBy(x => x.Id)
            .Select(x => new ReportHold(x.Date, x.Shift, x.Station, x.Created, x.Resolved, x.FinishedAt,
                x.BookingId, x.EffectiveId, x.EffectiveVersion)).ToListAsync();

    public async Task<(int Open, int Confirmed)> HoldCountsAsync(List<int> shops, DateOnly first, DateOnly end, string shift)
    {
        var flags = await _db.RegisterIssues.AsNoTracking().Where(x => x.Issue == 8 && x.FinishedAt == null &&
            x.Date >= first && x.Date < end && shops.Contains(x.ShopId) &&
            (shift == "S1+S2" ? x.Shift == "S1" || x.Shift == "S2" : x.Shift == shift))
            .Select(x => x.Resolved.HasValue).ToListAsync();
        return (flags.Count(x => !x), flags.Count(x => x));
    }

    // R114: project only tag metadata. Keep ordinal comparison independent of SQL collation,
    // then hydrate just the matching families, including reversals and pending amendments.
    private sealed class HoldLink
    {
        public Guid Id { get; set; }
        public string Tag { get; set; } = "";
    }

    public async Task<IReadOnlyList<Submission>> HoldFamiliesAsync(int shop, DateOnly from, IEnumerable<string> tags)
    {
        var wanted = tags.Select(t => t.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (wanted.Count == 0) return [];
        var links = await _db.Database.SqlQuery<HoldLink>($"""
            SELECT s.SubmissionId AS Id, j.Tag
            FROM qa.RegisterSubmissions s
            JOIN qa.RegisterVersions v ON v.SubmissionId = s.SubmissionId
            CROSS APPLY (SELECT COALESCE(JSON_VALUE(v.Payload,'$.holdTag'), JSON_VALUE(v.Payload,'$.HoldTag')) AS Tag) j
            WHERE s.ShopId = {shop} AND s.ProductionDate >= {from} AND s.Kind = {RegisterKinds.Rejection}
              AND j.Tag IS NOT NULL
            """).ToListAsync();
        // R124: up the amendment links one level at a time for all of them, not one query for each booking
        var above = new Dictionary<Guid, Guid?>();
        var found = links.Where(x => wanted.Contains(x.Tag.Trim())).Select(x => x.Id).Distinct().ToList();
        for (var level = found; level.Count > 0;)
        {
            foreach (var part in level.Chunk(1000))
            {
                foreach (var id in part) above[id] = null;
                foreach (var r in await _db.Set<RegisterSubmissionRow>().Where(r => part.Contains(r.SubmissionId) && r.AmendsSubmissionId != null)
                    .Select(r => new { r.SubmissionId, r.AmendsSubmissionId }).ToListAsync()) above[r.SubmissionId] = r.AmendsSubmissionId;
            }
            level = above.Values.OfType<Guid>().Where(p => !above.ContainsKey(p)).Distinct().ToList();
        }
        var roots = new HashSet<Guid>();
        foreach (var id in found)
        {
            var cur = id;
            var seen = new HashSet<Guid>();
            while (seen.Add(cur) && above[cur] is Guid parent) cur = parent;
            roots.Add(cur);
        }
        return (await ChainsAsync(roots)).Values.SelectMany(x => x)
            .Where(x => x.ShopId == shop && x.ProductionDate >= from).ToArray();
    }

    public async Task<IReadOnlyList<Submission>> ListAsync(RegisterQuery q)
    {
        var s = await FilterAsync(q);
        s = q.OldestFirst ? s.OrderBy(x => x.CreatedAt).ThenBy(x => x.SubmissionId) : s.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.SubmissionId);
        if (q.Skip > 0) s = s.Skip(q.Skip);
        if (q.Limit > 0) s = s.Take(q.Limit);
        return await Load(s);
    }

    public async Task<int> CountAsync(RegisterQuery q) => await (await FilterAsync(q)).CountAsync();

    /// <summary>R77 (Astra R76 M3): a change stamp of exactly what a review read sees for one person: the bookings the SCOPED query
    /// matches (their rowversions: any status, version, date, shift or station change), the versions and decisions recorded on them
    /// (a PASS/FAIL result writes a decision only), the amendments of them, and the person's shift covers (a cover granted between two
    /// pages adds bookings to the later ones). Activity in a shop or day outside the scope leaves it unchanged.</summary>
    private IQueryable<ShiftCoverRow> CoversOf(int user, List<int> shops, DateOnly? from, DateOnly? to, string? shift)
    {
        var c = _db.Set<ShiftCoverRow>().AsNoTracking().Where(x => x.UserId == user && shops.Contains(x.ShopId));
        if (from is DateOnly f) c = c.Where(x => x.ProductionDate >= f);
        if (to is DateOnly t) c = c.Where(x => x.ProductionDate <= t);
        if (shift is not null) c = c.Where(x => x.ShiftCode == shift);
        return c;
    }

    public async Task<string> ScopeStampAsync(RegisterQuery q)
    {
        var s = (await FilterAsync(q with { Limit = 0, Skip = 0, AfterAt = null, AfterId = null })).AsNoTracking();
        var ids = s.Select(x => x.SubmissionId);
        var rows = await s.OrderBy(x => x.SubmissionId).Select(x => new { x.SubmissionId, x.RowVerNum }).ToListAsync();
        var dec = await _db.Set<RegisterDecisionRow>().AsNoTracking().Where(d => ids.Contains(d.SubmissionId)).GroupBy(_ => 1).Select(g => new { N = g.Count(), Max = g.Max(d => d.Id) }).FirstOrDefaultAsync();
        var ver = await _db.Set<RegisterVersionRow>().AsNoTracking().Where(v => ids.Contains(v.SubmissionId)).CountAsync();
        // R78 (Astra R77 M4): the WHOLE amendment chain below the scope's bookings (amendments of amendments too, as a result's binding
        // reads it), level by level; R77 stamped the direct amendments only
        var amd = new List<(Guid SubmissionId, long RowVerNum)>();
        var seen = new HashSet<Guid>();
        var level = (await _db.Set<RegisterSubmissionRow>().AsNoTracking().Where(a => a.AmendsSubmissionId != null && ids.Contains(a.AmendsSubmissionId.Value))
            .Select(a => new { a.SubmissionId, a.RowVerNum }).ToListAsync()).Select(a => (a.SubmissionId, a.RowVerNum)).ToList();
        while (level.Count > 0)
        {
            level = level.Where(a => seen.Add(a.SubmissionId)).ToList();
            amd.AddRange(level);
            if (level.Count == 0) break;
            var up = level.Select(a => a.SubmissionId).ToList();
            level = (await _db.Set<RegisterSubmissionRow>().AsNoTracking().Where(a => a.AmendsSubmissionId != null && up.Contains(a.AmendsSubmissionId.Value))
                .Select(a => new { a.SubmissionId, a.RowVerNum }).ToListAsync()).Select(a => (a.SubmissionId, a.RowVerNum)).ToList();
        }
        amd = amd.OrderBy(a => a.SubmissionId).ToList();
        // R78 (Astra R77 M4): only the covers that can add bookings to THIS read: of the covered shops it asks for, on its days and
        // shift. R77 stamped every cover of the person, so a cover granted for another day restarted an unrelated read
        var cov = q.CoverUserId is int cu && q.CoverShopIds is { Count: > 0 } cs
            ? await CoversOf(cu, cs.ToList(), q.From, q.To, q.ShiftCode).OrderBy(c => c.ShopId).ThenBy(c => c.ProductionDate).ThenBy(c => c.ShiftCode).Select(c => new { c.ShopId, c.ProductionDate, c.ShiftCode }).ToListAsync()
            : [];
        var text = new System.Text.StringBuilder();
        foreach (var r in rows) text.Append(r.SubmissionId.ToString("N")).Append(':').Append(r.RowVerNum).Append(';');
        text.Append('|').Append(dec?.N ?? 0).Append('.').Append(dec?.Max ?? 0).Append('|').Append(ver).Append('|');
        foreach (var a in amd) text.Append(a.SubmissionId.ToString("N")).Append(':').Append(a.RowVerNum).Append(';');
        text.Append('|');
        foreach (var c in cov) text.Append(c.ShopId).Append(':').Append(c.ProductionDate.DayNumber).Append(':').Append(c.ShiftCode).Append(';');
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>R59 revised: leak-test failures of one wheel. The SQL narrows to leak tests (not voided) whose current version holds a
    /// FAIL; the wheel number is compared on the parsed payload (JSON may escape characters of a number, so never matched in SQL).
    /// R62 (Astra R61 M4): which wheel owns a failure is read from the booking IN FORCE: an original leak test with approved amendments
    /// counts with the payload of its latest approved amendment (any depth), and an approved reversal removes it, as the posted figures
    /// resolve them (PostedView). A FAIL wrongly booked on wheel A and moved to wheel B by an approved amendment bars B, not A; the
    /// original record is kept unchanged for the audit. An amendment still awaiting approval is a failure of its own wheel (as before).</summary>
    public async Task<IReadOnlyList<(Guid Id, DateOnly Date)>> LeakFailuresAsync(string wheelId)
    {
        var w = wheelId.Trim();
        bool FailOn(string payload) { var p = RegisterPayload.FromJson(payload); return p.LeakResult == "Fail" && string.Equals(p.WheelId?.Trim(), w, StringComparison.OrdinalIgnoreCase); }
        var subs = _db.Set<RegisterSubmissionRow>().AsNoTracking();
        // R124: this one read looks at every leak test ever made. The caller holds the wheel's own lock, so a FAIL of this wheel cannot arrive
        // meanwhile; the hint keeps the transaction from holding (and soon locking) everybody else's bookings as well
        var tests = _db.Set<RegisterSubmissionRow>().FromSqlRaw("SELECT * FROM qa.RegisterSubmissions WITH (READCOMMITTED)").AsNoTracking();
        var texts = _db.Set<RegisterVersionRow>().FromSqlRaw("SELECT * FROM qa.RegisterVersions WITH (READCOMMITTED)").AsNoTracking();
        var candidates = await (from s in tests
                                join v in texts on new { s.SubmissionId, No = s.CurrentVersion } equals new { v.SubmissionId, No = v.VersionNo }
                                where s.Kind == RegisterKinds.LeakTest && s.Status != SubmissionStatus.Voided && !s.IsReversal && EF.Functions.Like(EF.Functions.Collate(v.Payload, "Latin1_General_100_BIN2"), "%\"leakResult\":\"Fail\"%")
                                select new { s.SubmissionId, s.AmendsSubmissionId, s.Status, v.Payload }).ToListAsync();
        candidates = candidates.Where(c => FailOn(c.Payload)).ToList();
        if (candidates.Count == 0) return [];
        // the originals these failures belong to: up each amendment's chain
        var parent = new Dictionary<Guid, Guid?>();
        foreach (var c in candidates) parent[c.SubmissionId] = c.AmendsSubmissionId;
        var up = candidates.Where(c => c.AmendsSubmissionId is not null).Select(c => c.AmendsSubmissionId!.Value).ToHashSet();
        while (up.Count > 0)
        {
            var ids = up.Where(x => !parent.ContainsKey(x)).ToList();
            if (ids.Count == 0) break;
            var got = await subs.Where(m => ids.Contains(m.SubmissionId)).Select(m => new { m.SubmissionId, m.AmendsSubmissionId }).ToListAsync();
            foreach (var g in got) parent[g.SubmissionId] = g.AmendsSubmissionId;
            foreach (var id in ids.Where(x => !parent.ContainsKey(x))) parent[id] = null;   // missing: treated as an original
            up = got.Where(g => g.AmendsSubmissionId is not null).Select(g => g.AmendsSubmissionId!.Value).ToHashSet();
        }
        Guid RootOf(Guid id) { var seen = new HashSet<Guid>(); while (parent.TryGetValue(id, out var p) && p is Guid next && seen.Add(id)) id = next; return id; }
        var roots = candidates.Select(c => RootOf(c.SubmissionId)).ToHashSet();
        // every member of those chains (down from each original), with the version in force. R63 (Astra R62 M7): at any depth
        var chain = await ChainDownAsync(roots);
        var result = new List<(Guid Id, DateOnly Date)>();
        foreach (var root in roots)
        {
            if (!chain.TryGetValue(root, out var o) || o.Status == SubmissionStatus.Voided || o.Reversal) continue;
            var payload = o.Payload; var removed = false;
            foreach (var a in chain.Where(kv => kv.Key != root && kv.Value.Status == SubmissionStatus.Approved && kv.Value.ApprovedAt is not null && RootIn(chain, kv.Key) == root).OrderBy(kv => kv.Value.ApprovedAt).ThenBy(kv => kv.Value.ApprovalSeq))
                if (a.Value.Reversal) removed = true; else { payload = a.Value.Payload; removed = false; }
            if (!removed && FailOn(payload)) result.Add((root, o.Date));
        }
        // amendments still awaiting approval: a failure of the wheel they name
        foreach (var c in candidates.Where(c => c.AmendsSubmissionId is not null && c.Status != SubmissionStatus.Approved))
            if (chain.TryGetValue(c.SubmissionId, out var a)) result.Add((c.SubmissionId, a.Date));
            else result.Add((c.SubmissionId, chain.TryGetValue(RootOf(c.SubmissionId), out var ro) ? ro.Date : default));
        return result.OrderBy(r => r.Date).ToList();
    }

    /// <summary>R59: the database's lowest active rowversion. Every change committed before this call has a lower RowVerNum; a change
    /// by a transaction still open now gets this number or a higher one when it commits.</summary>
    public async Task<long> WatermarkAsync() =>
        (await _db.Database.SqlQueryRaw<long>("SELECT CONVERT(bigint, MIN_ACTIVE_ROWVERSION()) AS [Value]").ToListAsync()).Single();

    /// <summary>R59: the entries (number and current version) matching a query, at most <paramref name="max"/>, in the list's order.</summary>
    public async Task<IReadOnlyList<(Guid Id, int Version)>> KeysAsync(RegisterQuery q, int max)
    {
        var f = await FilterAsync(q);
        return (await (q.OldestFirst ? f.OrderBy(x => x.CreatedAt).ThenBy(x => x.SubmissionId) : f.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.SubmissionId))
            .Take(max).Select(x => new { x.SubmissionId, x.CurrentVersion }).ToListAsync()).Select(x => (x.SubmissionId, x.CurrentVersion)).ToList();
    }

    public async Task<IReadOnlyList<RegisterCount>> CountByShiftAsync(RegisterQuery q) =>
        (await (await FilterAsync(q, status: false)).GroupBy(x => new { x.ShopId, x.ProductionDate, x.ShiftCode, x.Status })
            .Select(g => new { g.Key.ShopId, g.Key.ProductionDate, g.Key.ShiftCode, g.Key.Status, N = g.Count() }).ToListAsync())
        .Select(x => new RegisterCount(x.ShopId, x.ProductionDate, x.ShiftCode, x.Status, x.N)).ToList();

    public async Task<int> MarkHandoverAsync(IReadOnlyCollection<Guid> attendanceIds, int by, DateTime at, string? note)
    {
        if (attendanceIds.Count == 0) return 0;
        var ids = attendanceIds.ToList();
        return await _db.Set<ShiftAttendanceRow>().Where(x => ids.Contains(x.Id) && x.HandoverAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.HandoverAt, at).SetProperty(x => x.HandoverBy, by).SetProperty(x => x.HandoverNote, note));
    }

    public async Task<ShiftClose?> GetShiftCloseAsync(int shopId, DateOnly date, string shift)
    {
        var r = await _db.Set<ShiftCloseRow>().AsNoTracking().FirstOrDefaultAsync(x => x.ShopId == shopId && x.ProductionDate == date && x.ShiftCode == shift);
        return r is null ? null : new ShiftClose(r.ShopId, r.ProductionDate, r.ShiftCode, r.Status, r.ClosedBy, r.ClosedAt is DateTime a ? Utc(a) : null, r.ReopenedBy, r.ReopenedAt is DateTime b ? Utc(b) : null, r.ReopenReason, r.Version, r.Note);
    }

    public async Task<IReadOnlyList<string>> ShiftCloseCodesAsync(int shopId, DateOnly date) =>
        await _db.Set<ShiftCloseRow>().AsNoTracking().Where(x => x.ShopId == shopId && x.ProductionDate == date).Select(x => x.ShiftCode).ToListAsync();

    public async Task<bool> TrySaveShiftCloseAsync(ShiftClose next, int expectedVersion)
    {
        try
        {
            if (expectedVersion == 0)
            {
                _db.Set<ShiftCloseRow>().Add(new ShiftCloseRow { ShopId = next.ShopId, ProductionDate = next.ProductionDate, ShiftCode = next.ShiftCode, Status = next.Status, ClosedBy = next.ClosedBy, ClosedAt = next.ClosedAt, ReopenedBy = next.ReopenedBy, ReopenedAt = next.ReopenedAt, ReopenReason = next.ReopenReason, Version = next.Version, Note = next.Note });
                await _db.SaveChangesAsync();
                return true;
            }
            return await _db.Set<ShiftCloseRow>().Where(x => x.ShopId == next.ShopId && x.ProductionDate == next.ProductionDate && x.ShiftCode == next.ShiftCode && x.Version == expectedVersion)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.Status, next.Status).SetProperty(x => x.ClosedBy, next.ClosedBy).SetProperty(x => x.ClosedAt, next.ClosedAt)
                    .SetProperty(x => x.ReopenedBy, next.ReopenedBy).SetProperty(x => x.ReopenedAt, next.ReopenedAt).SetProperty(x => x.ReopenReason, next.ReopenReason).SetProperty(x => x.Version, next.Version).SetProperty(x => x.Note, next.Note)) == 1;
        }
        catch (DbUpdateException ex) when (Quality.Core.Abstractions.DbErrors.SqlNumber(ex) is 2627 or 2601) { return false; }
        finally { _db.ChangeTracker.Clear(); }
    }

    public async Task<IReadOnlyList<ShiftCover>> GetCoversAsync(int shopId, DateOnly date, string shift) =>
        (await _db.Set<ShiftCoverRow>().AsNoTracking().Where(x => x.ShopId == shopId && x.ProductionDate == date && x.ShiftCode == shift).ToListAsync())
        .Select(x => new ShiftCover(x.ShopId, x.ProductionDate, x.ShiftCode, x.UserId, x.AssignedBy, Utc(x.AssignedAt))).ToList();

    public async Task AddCoverAsync(ShiftCover c)
    {
        if (await _db.Set<ShiftCoverRow>().AnyAsync(x => x.ShopId == c.ShopId && x.ProductionDate == c.ProductionDate && x.ShiftCode == c.ShiftCode && x.UserId == c.UserId)) return;
        _db.Set<ShiftCoverRow>().Add(new ShiftCoverRow { ShopId = c.ShopId, ProductionDate = c.ProductionDate, ShiftCode = c.ShiftCode, UserId = c.UserId, AssignedBy = c.AssignedBy, AssignedAt = c.AssignedAt });
        try { await _db.SaveChangesAsync(); } catch (DbUpdateException ex) when (Quality.Core.Abstractions.DbErrors.SqlNumber(ex) is 2627 or 2601) { } finally { _db.ChangeTracker.Clear(); }
    }

    public async Task LockAttendanceAsync(int userId)
    {
        // Different targets take different shift locks. Serialise starts for this
        // operator too, and hold the current row until the transaction commits.
        var rc = (await _db.Database.SqlQueryRaw<int>(
            "DECLARE @rc int; EXEC @rc = sys.sp_getapplock @Resource = {0}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000; SELECT @rc AS [Value];", $"qr-register-start:{userId}").ToListAsync()).Single();
        if (rc < 0) throw new RegisterShiftBusyException();
    }

    public async Task<ShiftAttendance?> StartAttendanceAsync(ShiftAttendance a, Guid? expected, DateOnly today, bool renew = false)
    {
        await using var tx = await BeginAsync();
        await LockAttendanceAsync(a.UserId);
        // Older clients omit the precondition. Empty means no open attendance
        // in the calendar window shown to the operator.
        if (expected.HasValue)
        {
            var current = await _db.Set<ShiftAttendanceRow>()
                .FromSqlInterpolated($"SELECT * FROM qa.ShiftAttendance WITH (UPDLOCK) WHERE UserId = {a.UserId} AND EndedAt IS NULL")
                .AsNoTracking().Where(x => x.HandoverAt == null).OrderByDescending(x => x.StartedAt).FirstOrDefaultAsync();
            // R124: a person who stays on this shift after a change that got no answer takes a new attendance for the same place. The
            // unanswered request names the old one, so it is refused if it still arrives.
            if (!(renew && current?.Id == expected) && current != null && current.ShopId == a.ShopId && current.StationCode == a.StationCode &&
                current.ProductionDate == a.ProductionDate && current.ShiftCode == a.ShiftCode &&
                current.MachineIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).Order().SequenceEqual(a.MachineIds.Order()))
            {
                await tx.CommitAsync();
                return a with { Id = current.Id, StartedAt = Utc(current.StartedAt) };
            }
            if ((current?.Id ?? Guid.Empty) != expected &&
                !(expected == Guid.Empty && current != null && current.ProductionDate < today.AddDays(-1)))
                return null;
        }
        await _db.Set<ShiftAttendanceRow>().Where(x => x.UserId == a.UserId && x.EndedAt == null).ExecuteUpdateAsync(u => u.SetProperty(x => x.EndedAt, a.StartedAt));
        _db.Set<ShiftAttendanceRow>().Add(new ShiftAttendanceRow { Id = a.Id, UserId = a.UserId, ShopId = a.ShopId, StationCode = a.StationCode, ProductionDate = a.ProductionDate, ShiftCode = a.ShiftCode,
            MachineIds = string.Join(',', a.MachineIds), StartedAt = a.StartedAt });
        await _db.SaveChangesAsync(); _db.ChangeTracker.Clear();
        await tx.CommitAsync();
        return a;
    }

    public async Task<int> EndAttendanceByIdsAsync(IReadOnlyCollection<Guid> ids, DateTime at)
    {
        if (ids.Count == 0) return 0;
        var list = ids.ToList();
        return await _db.Set<ShiftAttendanceRow>().Where(x => list.Contains(x.Id) && x.EndedAt == null).ExecuteUpdateAsync(u => u.SetProperty(x => x.EndedAt, at));
    }

    public Task<int> EndAttendanceAsync(int userId, DateTime at) =>
        _db.Set<ShiftAttendanceRow>().Where(x => x.UserId == userId && x.EndedAt == null).ExecuteUpdateAsync(u => u.SetProperty(x => x.EndedAt, at));

    public async Task<IReadOnlyList<ShiftAttendance>> ListAttendanceAsync(int? userId, int? shopId, DateOnly date, string? shift)
    {
        var q = _db.Set<ShiftAttendanceRow>().AsNoTracking().Where(x => x.ProductionDate == date);
        if (userId is int u) q = q.Where(x => x.UserId == u);
        if (shopId is int s) q = q.Where(x => x.ShopId == s);
        if (shift is not null) q = q.Where(x => x.ShiftCode == shift);
        return (await q.OrderBy(x => x.StartedAt).ToListAsync()).Select(x => new ShiftAttendance(x.Id, x.UserId, x.ShopId, x.StationCode, x.ProductionDate, x.ShiftCode,
            x.MachineIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList(), Utc(x.StartedAt), x.EndedAt is DateTime e ? Utc(e) : null,
            x.HandoverAt is DateTime h ? Utc(h) : null, x.HandoverBy, x.HandoverNote)).ToList();
    }

    public async Task<DateTime?> LastReceiptAsync(int shopId, DateOnly date, string shift)
    {
        var at = await _db.Set<RegisterVersionRow>().Join(_db.Set<RegisterSubmissionRow>().Where(x => x.ShopId == shopId && x.ProductionDate == date && x.ShiftCode == shift), v => v.SubmissionId, s => s.SubmissionId, (v, s) => (DateTime?)v.SubmittedAt).MaxAsync();
        return at is DateTime a ? Utc(a) : null;
    }
}
