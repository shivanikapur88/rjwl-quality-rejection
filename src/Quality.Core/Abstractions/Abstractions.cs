using Quality.Core.Entities;

namespace Quality.Core.Abstractions;

/// <summary>Master-database access (users, shops, stages, machines, phenomena, audit). Implemented with EF Core in Quality.Data.</summary>
public interface IMasterData
{
    /// <summary>Resolves a username OR employee code through qa.LoginIdentifiers, so at most one user can match (review Q5). Includes Role.</summary>
    Task<User?> FindUserByLoginAsync(string login);
    Task<IReadOnlyList<Shop>> GetAllShopsAsync();
    Task<IReadOnlyList<int>> GetUserShopIdsAsync(int userId);
    Task<Shop?> GetShopAsync(int shopId);
    Task<IReadOnlyList<InspectionStage>> GetStagesForShopAsync(int shopId); // active stages with an active shop mapping, ordered by SortOrder
    Task<InspectionStage?> GetStageAsync(int stageId);
    Task<bool> IsStageMappedToShopAsync(int shopId, int stageId);           // active mapping
    Task<IReadOnlyList<Shop>> GetShopsForStageAsync(int stageId);
    Task<Machine?> GetMachineAsync(int machineId);
    Task<IReadOnlyList<Machine>> GetActiveMachinesForShopAsync(int shopId);
    Task<IReadOnlyList<RejectionPhenomenon>> GetPhenomenaAsync(int? stageId, bool? isActive, string? search); // ordered by Id (Excel order)
    Task<RejectionPhenomenon?> GetPhenomenonAsync(int id);
    Task<bool> NormalizedNameExistsAsync(int stageId, string normalizedName, int? excludePhenomenonId);
    Task<string> NextPhenomenonCodeAsync(InspectionStage stage);
    /// <summary>Call inside <see cref="InTransactionAsync"/>: serialises code allocation and name checks for one stage until commit (review Q8).</summary>
    Task LockStageForPhenomenonChangesAsync(int stageId);

    // ---- entry-save / delete coordination across databases (review Q9) ----
    /// <summary>
    /// Call inside <see cref="InTransactionAsync"/> while an entry is being saved. Reads the machine and phenomenon with shared
    /// locks held until commit, so neither can be deleted or deactivated until the entry insert has committed.
    /// </summary>
    Task<(Machine? Machine, RejectionPhenomenon? Phenomenon)> ReadMastersForEntryLockedAsync(int machineId, int phenomenonId);
    /// <summary>Call inside <see cref="InTransactionAsync"/> BEFORE the "never used" check: takes an exclusive lock on the machine row.</summary>
    Task LockMachineExclusiveAsync(int machineId);
    /// <summary>Call inside <see cref="InTransactionAsync"/> BEFORE the "never used" check: takes an exclusive lock on the phenomenon row.</summary>
    Task LockPhenomenonExclusiveAsync(int phenomenonId);
    /// <summary>Makes the next save of <paramref name="entity"/> fail with <see cref="ConcurrencyConflictException"/> unless its row version still equals <paramref name="rowVersion"/>.</summary>
    void ExpectRowVersion(object entity, byte[] rowVersion);
    /// <summary>Stops tracking an entity whose save failed, so a retry can add a fresh one.</summary>
    void Detach(object entity);

    // ---- shifts and corrections (features #1, #2) ----
    Task<IReadOnlyList<ShiftDefinition>> GetShiftDefinitionsAsync();
    void AddCorrection(EntryCorrection c);
    /// <summary>Call inside <see cref="InTransactionAsync"/>: reads the request with an update lock held to commit, so two decisions cannot both apply.</summary>
    Task<EntryCorrection?> GetCorrectionLockedAsync(long id);
    Task<EntryCorrection?> GetCorrectionAsync(long id);
    /// <summary>Requests filtered by shop set (null = all), requester (null = anyone) and status (null = any); newest first.</summary>
    Task<IReadOnlyList<EntryCorrection>> ListCorrectionsAsync(IReadOnlyCollection<int>? shopIds, int? requestedBy, string? status, int limit);
    Task<int> CountCorrectionsAsync(IReadOnlyCollection<int>? shopIds, int? requestedBy, string? status);
    /// <summary>Latest request per entry for the given entries of one shop (to show "correction pending/approved" in history).</summary>
    Task<IReadOnlyList<EntryCorrection>> GetCorrectionsForEntriesAsync(int shopId, IReadOnlyCollection<long> entryIds);
    Task<IReadOnlyDictionary<int, string>> GetUserCodesAsync(IReadOnlyCollection<int> userIds);

    // ---- production counts (round 3, #8) ----
    Task<IReadOnlyList<ProductionCount>> GetProductionCountsAsync(IReadOnlyCollection<int> shopIds, DateOnly fromDate, DateOnly toDate, string? shiftCode, int? machineId);
    /// <summary>Tracked rows for the given machines and day range (for an upsert inside <see cref="InTransactionAsync"/>, with update locks).</summary>
    Task<IReadOnlyList<ProductionCount>> GetProductionCountsForUpdateAsync(IReadOnlyCollection<int> machineIds, DateOnly fromDate, DateOnly toDate);
    void AddProductionCount(ProductionCount c);

    // ---- machine administration ----
    Task<IReadOnlyList<Machine>> GetMachinesAsync(int? shopId, bool? isActive, string? search);   // ordered by shop, code
    /// <summary>Astra recheck: when machines were created, deactivated and reactivated (from the audit log), oldest first, so
    /// historical reports expect counts from the machines that were active on each production day.</summary>
    /// <summary>Every machine create / edit / activate / deactivate / delete of the audit log (app and bulk loader), oldest
    /// first, with the before/after snapshots (Astra second recheck: exact timestamps, resulting status, deleted machines).</summary>
    Task<IReadOnlyList<MachineStatusEvent>> GetMachineStatusEventsAsync();
    Task<Machine?> GetMachineForEditAsync(int machineId);                                        // tracked
    Task<bool> MachineCodeExistsAsync(int shopId, string machineCode, int? excludeMachineId);     // case-insensitive, per shop
    void AddMachine(Machine m);
    void RemoveMachine(Machine m);
    /// <summary>True if production counts or correction requests (proposed machine) refer to the machine (delete check).</summary>
    Task<bool> IsMachineReferencedInMasterAsync(int machineId);
    /// <summary>True if correction requests (proposed phenomenon) refer to the phenomenon (delete check).</summary>
    Task<bool> IsPhenomenonReferencedInMasterAsync(int phenomenonId);

    // ---- user administration ----
    Task<IReadOnlyList<User>> GetUsersAsync(string? search, bool? isActive, IReadOnlyCollection<int>? shopIds = null); // includes Role; null selects all shops
    Task<User?> GetUserAsync(int userId);                                                         // tracked, includes Role
    /// <summary>R78 (Astra R77 M4): whether the account is active and its role NOW, read fresh from the database (not from a tracked
    /// copy), as the token check reads them at the start of a request.</summary>
    async Task<(bool Active, string Role)?> ReadAccessAsync(int userId) => await GetUserAsync(userId) is { } u ? (u.IsActive, u.Role?.RoleName ?? "") : null;
    /// <summary>True if any other user already uses this value as Username OR EmployeeCode (login accepts either, so they share one namespace).</summary>
    Task<bool> LoginIdentifierTakenAsync(string identifier, int? excludeUserId);
    Task<Role?> GetRoleAsync(string roleName);
    Task<int> CountOtherActiveAdministratorsAsync(int excludeUserId);
    /// <summary>
    /// Call inside <see cref="InTransactionAsync"/>. Takes update locks on every active administrator row (held to commit),
    /// so two concurrent demotions/deactivations are serialised and cannot both pass the "another admin remains" check (review Q3).
    /// </summary>
    Task<int> LockAndCountOtherActiveAdministratorsAsync(int excludeUserId);
    /// <summary>Adds the qa.LoginIdentifiers rows for a saved user (same transaction). A clash raises <see cref="UniqueViolationException"/>.</summary>
    void AddLoginIdentifiers(User user);
    Task<IReadOnlyList<UserShop>> GetAllUserShopsAsync();
    Task ReplaceUserShopsAsync(int userId, IReadOnlyCollection<int> shopIds);
    void AddUser(User u);

    void AddPhenomenon(RejectionPhenomenon p);
    void RemovePhenomenon(RejectionPhenomenon p);
    void AddAudit(AuditLogEntry entry);
    Task SaveChangesAsync();
    /// <summary>Runs <paramref name="work"/> in one database transaction (commit on success, roll back on exception).</summary>
    Task InTransactionAsync(Func<Task> work);
    /// <summary>Like <see cref="InTransactionAsync"/>, but commits only when <paramref name="work"/> returns true; false rolls
    /// back (Fable review: a refused delete must not keep the row-version change of its exclusive lock).</summary>
    Task<bool> InTransactionCommitIfAsync(Func<Task<bool>> work);
    /// <summary>Call first inside a transaction: production-count uploads and machine deletions take turns (an application
    /// lock held to commit). They lock the counts index and the machine rows in opposite orders, which deadlocked
    /// (seen with READ_COMMITTED_SNAPSHOT off); both are rare administrator actions. Waits up to 10 s, then 409 "try again".</summary>
    Task LockMachineAndCountWritesAsync();
}

/// <summary>A unique constraint or unique index was violated. <see cref="Name"/> is the constraint/index name when known.</summary>
/// <summary>Database error checks the services need without referencing a database driver.</summary>
/// <summary>A machine change at <paramref name="AtUtc"/> (audit log), with its JSON snapshots before and after.</summary>
public sealed record MachineStatusEvent(int MachineId, string Action, DateTime AtUtc, string? OldValue, string? NewValue);

public static class DbErrors
{
    /// <summary>True if the exception or an inner one is SQL Server error 1205 ("chosen as the deadlock victim"). Such an
    /// error is transient: it must reach the caller's retry logic, never be reported as "database unavailable".</summary>
    public static bool IsDeadlock(Exception? ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e.GetType().Name == "SqlException" && e.GetType().GetProperty("Number")?.GetValue(e) is int n && n == 1205) return true;
        return false;
    }

    /// <summary>The SQL Server error number of the exception or an inner one (null if it is not a SqlException).</summary>
    public static int? SqlNumber(Exception? ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e.GetType().Name == "SqlException" && e.GetType().GetProperty("Number")?.GetValue(e) is int n) return n;
        return null;
    }

    /// <summary>Fifth review: a shop whose entry database could not be read is reported as "unavailable" to the caller;
    /// the reason (unreachable, missing column, missing permission, ...) goes to the server log so it can be found.</summary>
    public static void LogShopUnavailable(Microsoft.Extensions.Logging.ILogger? log, string shopCode, string operation, Exception ex) =>
        Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(log ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, ex,
            "Entry database of shop {Shop} could not be read during {Operation} (SQL error {SqlError}); the shop is reported as unavailable.",
            shopCode, operation, SqlNumber(ex));
}

/// <summary>Another administrator's count upload or machine deletion held the shared lock for too long; try again.</summary>
public sealed class AdminWriteBusyException : Exception
{
    public AdminWriteBusyException() : base("Another production-count upload or machine deletion is running.") { }
}

public sealed class UniqueViolationException : Exception
{
    public UniqueViolationException(string? name, Exception? inner = null) : base("Unique constraint violated: " + name, inner) => Name = name;
    public string? Name { get; }
}

/// <summary>The record was changed by someone else after the caller read it (row version mismatch).</summary>
public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException(Exception? inner = null) : base("The record was changed by someone else.", inner) { }
}

public sealed class DuplicateSubmissionException : Exception
{
    public DuplicateSubmissionException() : base("A rejection entry with this SubmissionId already exists.") { }
}

/// <summary>ShopId is mandatory: two shops (e.g. PRE and FINAL) may store entries in the same table.</summary>
/// <summary>
/// ShopId is mandatory: two shops (e.g. PRE and FINAL) may store entries in the same table.
/// FromUtc is inclusive; ToUtc is inclusive when ToInclusive is true (legacy list), exclusive otherwise (paged list).
/// Cursor: only rows ordered strictly after (CursorTimeUtc, CursorIdBelow) in "ServerCreatedAt DESC, Id DESC" order,
/// i.e. ServerCreatedAt &lt; CursorTimeUtc, or ServerCreatedAt = CursorTimeUtc AND Id &lt; CursorIdBelow.
/// </summary>
public sealed record EntryFilter(int ShopId, int? InspectorId, int? StageId, DateTime? FromUtc, DateTime? ToUtc, int Limit,
    bool ToInclusive = true, DateTime? CursorTimeUtc = null, long CursorIdBelow = long.MinValue);

/// <summary>Entry storage for ONE shop database (GDC_AndonDB or MachineShopDB).</summary>
public interface IEntryStore
{
    Task<QualityRejectionEntry?> FindBySubmissionIdAsync(Guid submissionId);
    /// <exception cref="DuplicateSubmissionException">unique SubmissionId violated (concurrent retry)</exception>
    Task<QualityRejectionEntry> InsertAsync(QualityRejectionEntry entry);
    Task<QualityRejectionEntry?> GetByIdAsync(long id);
    /// <summary>Several entries in one query (correction lists).</summary>
    Task<IReadOnlyList<QualityRejectionEntry>> GetByIdsAsync(IReadOnlyCollection<long> ids);
    Task<IReadOnlyList<QualityRejectionEntry>> ListAsync(EntryFilter filter); // newest first
    Task<bool> IsPhenomenonUsedAsync(int phenomenonId);
    Task<bool> IsMachineUsedAsync(int machineId);

    /// <summary>Entries in this database without a production day (saved by an older API; reports leave them out until db/12 is re-run).</summary>
    Task<int> CountWithoutProductionDateAsync(CancellationToken ct);

    /// <summary>Totals of NON-reversed entries of one shop, grouped by production date, shift, machine and phenomenon (reports, #4/#6).</summary>
    Task<IReadOnlyList<EntryAggregateRow>> AggregateAsync(int shopId, DateOnly fromDate, DateOnly toDate, string? shiftCode);

    /// <summary>
    /// Applies an approved correction in ONE transaction of this entry database: marks entry <paramref name="entryId"/> of
    /// <paramref name="shopId"/> as reversed by <paramref name="correctionId"/> and, if given, inserts <paramref name="replacement"/>.
    /// Idempotent for the same correction (a retry returns the replacement already inserted).
    /// </summary>
    /// <exception cref="CorrectionConflictException">entry missing, or already reversed by another correction</exception>
    Task<QualityRejectionEntry?> ApplyCorrectionAsync(int shopId, long entryId, long correctionId, DateTime nowUtc, QualityRejectionEntry? replacement);

    /// <summary>NON-reversed entries of one shop for production days fromDate..toDate (drill-down list), newest first, at most <paramref name="limit"/>.</summary>
    /// <param name="usage">R61 (Astra R60 M6): the machine-setting usage rule, applied in the query BEFORE the limit. With
    /// <c>Only = false</c> usage rows (a setting phenomenon on or after <c>From</c>) are left out; with <c>Only = true</c> only they are listed.</param>
    Task<IReadOnlyList<QualityRejectionEntry>> ListForReportAsync(int shopId, DateOnly fromDate, DateOnly toDate, string? shiftCode, int? machineId, int? phenomenonId, int limit,
        UsageFilter? usage = null);
}

/// <summary>R61: machine-setting usage (plant rule of 7 Dec 2026) as a list filter: the setting phenomena and the first production day the rule applies.</summary>
public sealed record UsageFilter(IReadOnlyCollection<int> PhenomenonIds, DateOnly From, bool Only);

public sealed record EntryAggregateRow(DateOnly ProductionDate, string ShiftCode, int MachineId, string MachineCode, string MachineName,
    int PhenomenonId, string PhenomenonName, int Quantity, int Entries);

public sealed class CorrectionConflictException : Exception
{
    public CorrectionConflictException(string message) : base(message) { }
}

/// <summary>Maps Shop.EntryStoreKey to the right database. The Android app never chooses a database.</summary>
public interface IEntryStoreRouter
{
    IEntryStore For(string entryStoreKey);
    IReadOnlyList<IEntryStore> All();
    /// <summary>The configured store keys (GDC, CNC, PRE, FINAL).</summary>
    IReadOnlyCollection<string> Keys { get; }
    /// <summary>Readiness probe for one entry database.</summary>
    Task<bool> CanConnectAsync(string entryStoreKey, CancellationToken ct);
}

public interface IPasswordVerifier { bool Verify(User user, string password); }
public interface IPasswordHashService { string Hash(User user, string password); }
/// <summary>Issues a signed token carrying the user's id, employee code, role and TokenVersion.</summary>
public interface ITokenIssuer { (string Token, DateTime ExpiresAtUtc) Issue(User user); }
