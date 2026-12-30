using Quality.Core.Abstractions;
using Quality.Core.Common;
using Quality.Core.Entities;
using Quality.Core.Services;

using static Quality.Core.Register.RcmRule;
namespace Quality.Core.Register;

/// <summary>Limit 0: every matching entry (server-side aggregation: handover, period, morning, DPR export). Filters apply before
/// the limit (B3, Astra H9). OldestFirst: the review queue works from the oldest waiting entry.</summary>
/// <param name="Amendments">R56 (Astra R55 H4): true = amendments and reversals only, false = ordinary entries only, null = both;
/// applied in SQL BEFORE the limit, so a queue of one kind is never pushed out by the other.</param>
/// <param name="Skip">R56: the entries skipped before the page (the next page of a long queue).</param>
/// <param name="CoverUserId">R58 (Astra R57 H5): with <paramref name="CoverShopIds"/>, an entry of one of those shops is also listed when this
/// person was named to cover its own day and shift; applied in SQL BEFORE the order, count and limit.</param>
/// <param name="EnteredSince">R58 (Astra R57 M5): only entries with a version or decision at or after this time (entered or changed since).</param>
/// <param name="UpToAt">R58: with <paramref name="UpToId"/>, only entries at or before this one in the list's order (the pages already read).</param>
public sealed record RegisterQuery(IReadOnlyCollection<int>? ShopIds, DateOnly? From, DateOnly? To, string? ShiftCode, string? Status, int? CreatedBy, int Limit = 200, bool OldestFirst = false,
    bool? Amendments = null, int Skip = 0, DateTime? AfterAt = null, Guid? AfterId = null, int? CoverUserId = null, IReadOnlyCollection<int>? CoverShopIds = null,
    DateTime? EnteredSince = null, DateTime? UpToAt = null, Guid? UpToId = null, long? ChangedFromRv = null,
    IReadOnlyCollection<string>? StationCodes = null, IReadOnlyList<DatedShop>? DatedShops = null, bool AwaitingOutcome = false, bool? HodRoute = null,
    bool ExcludeVoided = false, IReadOnlyCollection<Guid>? Ids = null, string? Kind = null);
// R79 (Astra R78 M2): Kind narrows the query to one kind of booking, in SQL (a review row's own kind).
// R78 (Astra R77 M3): Ids narrows the query to those bookings (the chosen bookings a screen looks up), in SQL.
// R75 (Astra R74 H2): ExcludeVoided leaves voided duplicates out in SQL, BEFORE the limit (they are no bookings of a review row).
// R61 (Astra R60 H3): HodRoute true = only the HOD's month-end resolutions awaiting ANOTHER HOD; false = every entry but those (the
// verification queue and its group actions); chosen in SQL before the limit.
/// <summary>R75 (Astra R74 H2): the selected-review rows read every booking of the range in SQL pages of <paramref name="ReadPage"/>,
/// show <paramref name="RowPage"/> bookings per row and page, and refuse a range of more than <paramref name="Max"/> bookings.</summary>
public sealed record ReviewPaging(int ReadPage, int RowPage, int Max)
{
    public static readonly ReviewPaging Default = new(2000, 100, 20000);
}
/// <summary>R59 revised: a shop read for a dated window only (reciprocal verifier cover): its entries of production days From..To.</summary>
public sealed record DatedShop(int ShopId, DateOnly From, DateOnly? To);
/// <summary>R59 revised (plant rule, 7 Dec): the Section Incharges of two shops (GDC and Machine Shop) verify for each other from
/// <see cref="From"/> to <see cref="To"/> (production days; open-ended when To is empty). Configuration <c>Register:ReciprocalCover</c>.</summary>
public sealed record ReciprocalCover(string ShopA, string ShopB, DateOnly From, DateOnly? To)
{
    public bool Covers(DateOnly d) => d >= From && (To is not DateOnly t || d <= t);
}
/// <summary>How many entries a shop-shift holds in one status (complete: counted in SQL, never from a page of rows).</summary>
public sealed record RegisterCount(int ShopId, DateOnly ProductionDate, string ShiftCode, string Status, int Count);

public sealed record RegisterHold(Guid Id, string Tag, string Station, DateOnly Day, string Shift, string? Machine,
    int? ModelId, string? Cavity, DateTime Created, DateTime? Resolved, Guid? BookingId);

/// <summary>Storage of the register. Every state change is a compare-and-set on (status, current version): the first valid
/// decision wins; a later one sees a conflict and the state that won.</summary>
public interface IRegisterStore
{
    Task<RegisterHold?> FindHoldAsync(int shop, string tag, Guid? root);
    /// <summary>R124: <see cref="FindHoldAsync"/> of many tags and bookings of one shop at once, each answered as that one answers it.</summary>
    async Task<IReadOnlyDictionary<(string Tag, Guid Root), RegisterHold?>> FindHoldsAsync(int shop, IReadOnlyCollection<(string Tag, Guid Root)> asked)
    {
        var all = new Dictionary<(string, Guid), RegisterHold?>();
        foreach (var a in asked.Distinct()) all[a] = await FindHoldAsync(shop, a.Tag, a.Root);
        return all;
    }
    Task<IReadOnlyList<Station>> GetStationsAsync();
    Task<IReadOnlyList<string>> GetUserStationsAsync(int userId);
    /// <summary>The defect options of every stage (db/19 qa.RegisterDefects), in sheet order.</summary>
    Task<IReadOnlyList<DefectOption>> GetDefectsAsync();
    Task<IReadOnlyList<ModelInfo>> GetModelsAsync();
    /// <summary>Adds the models and dies that are not there yet (never renames, retires or deletes). Returns (models, dies) added.</summary>
    Task<(int Models, int Dies)> AddDiesAsync(IReadOnlyList<DieMasterRow> rows, int actor, DateTime at);
    Task<bool> SetDieActiveAsync(int dieId, bool active, int actor, DateTime at);
    Task<Submission?> GetAsync(Guid id);
    Task<bool> TryInsertAsync(Submission s);
    /// <summary>B7 (Astra H1): retire an entry id under the id's lock: the stored submission when the id is already held, else
    /// a durable record that the id is retired (Retired true; also when it was retired before).</summary>
    Task<(Submission? Held, int? RetiredBy)> RetireIdAsync(Guid id, int userId, DateTime at);
    /// <summary>B9 (Astra H1): inside the insert's transaction, under the retired id's lock: records <paramref name="replacementId"/>
    /// as the one correction of <paramref name="retiredId"/> (retired by <paramref name="userId"/>), or says why it cannot.</summary>
    /// B11 (Astra L1): <paramref name="role"/> is <see cref="ReplacedRoles.Original"/> or <see cref="ReplacedRoles.Attempt"/>.
    Task<ReplacementLink> LinkReplacementAsync(Guid retiredId, Guid replacementId, int userId, string role);
    /// <summary>B10 (Astra M4): the retired ids whose correction is this submission (empty for an ordinary entry), each with the role
    /// it was named in (B11, Astra L1).</summary>
    Task<IReadOnlyList<ReplacedLink>> ReplacedForAsync(Guid replacementId);
    /// <summary>B11 (Astra H3): inside the Close's transaction: takes the close number's lock (held to commit) and reads its record.</summary>
    Task<CloseOp?> HoldCloseOpAsync(Guid closeId);
    /// <summary>B11 (Astra H3): inside the Close's transaction, after <see cref="HoldCloseOpAsync"/>: records the Close as done.</summary>
    Task AddCloseOpAsync(CloseOp op);
    /// <summary>B11 (Astra H3): in its own transaction, under the close number's lock: the record of that Close; when there is none
    /// and <paramref name="cancel"/> is true, records it as Cancelled (by <paramref name="userId"/>) so that it is refused if it
    /// arrives later. Null: not seen, nothing recorded.</summary>
    Task<CloseOp?> SettleCloseOpAsync(Guid closeId, int userId, bool cancel, DateTime at);
    /// <summary>B11 (Astra H4): ends exactly these attendance records (those still open) at <paramref name="at"/>.</summary>
    Task<int> EndAttendanceByIdsAsync(IReadOnlyCollection<Guid> ids, DateTime at);
    /// <summary>B7 (Astra H1): inside the caller's transaction, take the id's lock (held to commit); true when the id is retired.</summary>
    Task<bool> HoldIdAsync(Guid id);
    Task<bool> TryAddVersionAsync(Guid id, string expectedStatus, int expectedVersion, SubmissionVersion next);
    Task<bool> TryDecideAsync(Guid id, string expectedStatus, int expectedVersion, SubmissionDecision decision, string newStatus);
    /// <summary>R60 (Astra R59 H1/H2): appends a rework result (PASS or FAIL) to the version <paramref name="expectedVersion"/> of a
    /// booking that is submitted, verified or approved, without updating the booking row (an approved booking never changes). The row
    /// is locked for the check and the insert; the database keeps one result per version whichever kind (db/23), so of two results
    /// pressed at once one is stored and the other answers <see cref="OutcomeWrite.Taken"/>.</summary>
    Task<OutcomeWrite> TryAddOutcomeAsync(Guid id, int expectedVersion, SubmissionDecision decision) => throw new NotSupportedException();
    /// <summary>R60 (Astra R59 H6): inside the caller's transaction, takes an exclusive lock named <paramref name="resource"/>, held to
    /// commit (sp_getapplock). Throws <see cref="RegisterShiftBusyException"/> when it is not granted in time.</summary>
    Task HoldKeyAsync(string resource) => Task.CompletedTask;
    /// <summary>R60 (Astra R59 H4): the stored record of a group decision (db/23), or null.</summary>
    Task<DecisionGroup?> GetDecisionGroupAsync(Guid groupId) => Task.FromResult<DecisionGroup?>(null);
    /// <summary>R60 (Astra R59 H4): inside the group's transaction, records the group; false when the number is already recorded.</summary>
    Task<bool> TryAddDecisionGroupAsync(DecisionGroup g) => Task.FromResult(true);
    /// <summary>R61 (Astra R60 M8): a group number used on decisions recorded before db/23 (reserved by db/24 from those decisions'
    /// notes), found by the number alone, whatever entries a request names.</summary>
    Task<bool> IsGroupIdReservedAsync(Guid groupId) => Task.FromResult(false);
    /// <summary>R62 (Astra R61 H1): under the group number's lock, answers the group recorded under it, or (none recorded) reserves the
    /// number so that it can never be recorded later and answers null. A refusal or a "not recorded" answer is then final for that number.</summary>
    Task<DecisionGroup?> CloseGroupIdAsync(Guid groupId) => GetDecisionGroupAsync(groupId);
    /// <summary>R63 (Astra R62 H1): the Verify and Approve decisions recorded before db/23 under a group number (their note starts
    /// "Group &lt;32 hex&gt; ("), from which a historical group is reconstructed. Empty when there are none.</summary>
    Task<IReadOnlyList<TaggedDecision>> GroupTaggedDecisionsAsync(Guid groupId) => Task.FromResult<IReadOnlyList<TaggedDecision>>([]);
    /// <summary>R63 (Astra R62 H4, M3): a booking and every amendment or reversal below it, at any depth (each row once, so a loop ends).</summary>
    async Task<IReadOnlyList<Submission>> ChainAsync(Guid rootId) => await GetAsync(rootId) is { } s ? [s] : [];
    /// <summary>R78 (Astra R77 M3): <see cref="ChainAsync"/> of many bookings at once (each root with exactly what ChainAsync gives it),
    /// read in a few batched queries; a review range of 10,000 recorded rework results made 40,000 queries one booking at a time.</summary>
    async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Submission>>> ChainsAsync(IReadOnlyCollection<Guid> roots)
    {
        var all = new Dictionary<Guid, IReadOnlyList<Submission>>();
        foreach (var r in roots.Distinct()) all[r] = await ChainAsync(r);
        return all;
    }
    Task<List<ReportHold>> ReportHoldsAsync(List<int> shops, DateOnly first, DateOnly end, string shift)
        => Task.FromResult(new List<ReportHold>());
    Task<(int Open, int Confirmed)> HoldCountsAsync(List<int> shops, DateOnly first, DateOnly end, string shift)
        => Task.FromResult((0,0));
    Task<IReadOnlyList<Submission>> ListAsync(RegisterQuery q);
    Task<IReadOnlyList<Submission>> HoldFamiliesAsync(int shop, DateOnly from, IEnumerable<string> tags);
    Task<ShiftClose?> GetShiftCloseAsync(int shopId, DateOnly date, string shift);
    /// <summary>B8: the shift codes with a shift record (close, not worked, reopen) for the shop and day.</summary>
    Task<IReadOnlyList<string>> ShiftCloseCodesAsync(int shopId, DateOnly date);
    Task<bool> TrySaveShiftCloseAsync(ShiftClose next, int expectedVersion);
    Task<IReadOnlyList<ShiftCover>> GetCoversAsync(int shopId, DateOnly date, string shift);
    Task AddCoverAsync(ShiftCover c);
    Task<DateTime?> LastReceiptAsync(int shopId, DateOnly date, string shift);
    /// <summary>Ends the user's open attendance records (at <paramref name="at"/>) and adds the new one, in one transaction.</summary>
    Task LockAttendanceAsync(int userId);
    Task<ShiftAttendance?> StartAttendanceAsync(ShiftAttendance a, Guid? expected, DateOnly today, bool renew = false);
    Task<int> EndAttendanceAsync(int userId, DateTime at);
    Task<IReadOnlyList<ShiftAttendance>> ListAttendanceAsync(int? userId, int? shopId, DateOnly date, string? shift);
    /// <summary>B3 (Astra H4/H8): runs <paramref name="work"/> in one transaction holding the shop-shift's exclusive lock, so a
    /// close and an entry for the same shop-shift never interleave, and two entries for one machine-shift cannot both pass the
    /// duplicate check. Store calls made inside join that transaction.</summary>
    Task<T> InShiftLockAsync<T>(int shopId, DateOnly date, string shift, Func<Task<T>> work);
    /// <summary>The number of entries that match (all filters applied in SQL).</summary>
    Task<int> CountAsync(RegisterQuery q);
    /// <summary>R59: the commit watermark (the database's lowest active rowversion). Stores without one answer null.</summary>
    Task<long> WatermarkAsync() => Task.FromResult(0L);
    /// <summary>R59 revised (plant rule, 7 Dec: a leak-test reject is never retested): the entries (not voided) whose current version
    /// records a leak-test FAIL of this wheel (number compared trimmed, case ignored), with their production day.</summary>
    Task<IReadOnlyList<(Guid Id, DateOnly Date)>> LeakFailuresAsync(string wheelId) => Task.FromResult<IReadOnlyList<(Guid Id, DateOnly Date)>>([]);
    /// <summary>R59: the numbers and current versions of the entries a query matches (at most max).</summary>
    Task<IReadOnlyList<(Guid Id, int Version)>> KeysAsync(RegisterQuery q, int max) => Task.FromResult<IReadOnlyList<(Guid Id, int Version)>>([]);
    /// <summary>Entries by shop, day, shift and status (all filters except Status applied in SQL; complete).</summary>
    Task<IReadOnlyList<RegisterCount>> CountByShiftAsync(RegisterQuery q);
    /// <summary>Records the handover acknowledgement on these attendance records (only those not yet acknowledged). Returns how many.</summary>
    Task<int> MarkHandoverAsync(IReadOnlyCollection<Guid> attendanceIds, int by, DateTime at, string? note);
    /// <summary>Every recorded change of the station-machine map (B3, Astra M1).</summary>
    Task<IReadOnlyList<StationMapChange>> GetStationMapChangesAsync();
    /// <summary>The stations an operator may punch at (replaces the list).</summary>
    Task SetUserStationsAsync(int userId, IReadOnlyCollection<string> codes, int actor, DateTime at);
    /// <summary>Replaces the machines of one station and records each change (see EfRegisterStore).</summary>
    Task<IReadOnlyList<StationMapChange>> SetStationMachinesAsync(string stationCode, IReadOnlyCollection<int> machineIds, int changedBy, DateTime at, DateTime? effectiveFrom = null, bool dryRun = false);
    /// <summary>Runs <paramref name="work"/> in one transaction: every store call inside joins it; nothing is kept if it throws.</summary>
    Task<T> InTransactionAsync<T>(Func<Task<T>> work);
    /// <summary>R126 (Astra R125 M1): one decision on a booking and its changes: a transaction that takes the chain's lock first. Unlike
    /// <see cref="InTransactionAsync"/> it does not keep the rows it reads locked, so a maker's save of another booking never waits for it.
    /// What the decision relies on is protected by name: the chain's lock (what is in force, HOLD closing, results), the wheel's lock (no
    /// retest) and the write itself, which changes the entry only at the status and version that were checked.</summary>
    Task<T> InChainAsync<T>(string chain, Func<Task<T>> work) => InTransactionAsync(async () => { await HoldKeyAsync(chain); return await work(); });
    /// <summary>R128: keeps these entries for the caller's transaction, always in the same order, so that two selections that share entries
    /// wait for each other instead of each holding what the other needs. Reading them stays possible.</summary>
    Task HoldEntriesAsync(IReadOnlyCollection<Guid> ids) => Task.CompletedTask;
    /// <summary>B3: a reconciliation of the register with the plant's DPR workbook, kept for the month (append only).</summary>
    Task<long> AddReconciliationAsync(ReconciliationRun run);
    Task<IReadOnlyList<ReconciliationRun>> ListReconciliationsAsync(string? month, int limit);
    Task<ReconciliationRun?> GetReconciliationAsync(long id);
    /// <summary>B4 (Astra H9): a fingerprint of everything a period's figures and day eligibility are read from (entries, versions,
    /// decisions, shift closes, attendance, the station-machine map). Equal before and after a set of reads: nothing changed between them.</summary>
    Task<string> RegisterStampAsync(DateOnly from, DateOnly to);
    /// <summary>R77 (Astra R76 M3): the change stamp of what one scoped review query sees (its bookings, their versions, decisions and
    /// amendments, and the reader's shift covers).</summary>
    Task<string> ScopeStampAsync(RegisterQuery q);
}

/// <summary>
/// Register settings. B7 (Astra H7): the register is OFF unless <c>Register:Enabled</c> is true, so installing the API does not open
/// register operations. <c>Register:Participants</c> (employee codes) limits it to the people of a supervised trial; on an instance
/// that holds real data (synthetic mode off) before a cutover is set, the list is required: an empty list refuses everyone.
/// Cutover stays a reporting rule (which period the register's figures speak for); it does not decide who may record.
/// </summary>
public sealed record RegisterOptions(DateOnly? Cutover, bool Synthetic, bool Enabled = false, IReadOnlyCollection<string>? Participants = null, int ApprovalLevels = 1,
    IReadOnlyList<BookingPoint>? BookingPointTable = null, IReadOnlyList<ReviewTeam>? ReviewTeamTable = null,
    bool? OneWheelPerPunchSetting = null, bool? CavityRequiredSetting = null, bool UnreadableCavityAllowed = false, bool? LeakNoRetestSetting = null,
    int? MonthEndLockDays = null, IReadOnlyList<ReciprocalCover>? ReciprocalCovers = null, ShiftMapOptions? ShiftMapSetting = null,
    bool? OneWeldPerBookingSetting = null, IReadOnlyCollection<string>? WeldingOperationCodes = null, ReviewPaging? PagingSetting = null,
    bool? MachinesAtStartSetting = null, bool? CastingDateAtMachiningSetting = null, int? MonthEndHodDays = null, int? CastingDateMaxAgeSetting = null,
    IReadOnlyList<string>? CastingShiftsBeforeCutover = null,
    bool? StageTraceabilitySetting = null, bool HistoricalFixture = false, int? HoldBookingDays = null, bool ConfirmedRules = false, string[]? CastingCells = null, MakerFlow? Maker = null, MakerFlow? ApprovedMaker = null, bool RequireDailyAssignments = false, bool SupervisedTrial = false, Func<int,string?>? TrialCustomer = null,
    TimeOnly? DailyAssignmentBy = null, bool AllowPreviousAllocation = false, bool CarryMissingCells = false,
    DateOnly[]? AllocationHolidays = null, AllocationJournal? Allocations = null, TimeOnly? AllocationStart = null,
    int[]? AllocationPublishers = null, int? AllocationShopId = null, bool EnableAllocationPublishing = false, int[]? ShopReportManagers = null, Func<int,SubmitRequest,DateTime,bool>? CheckSignal = null)
{
    /// <summary>R112 (plant reply A3): the Section Incharge updates the day's cell, machine, model and cavity allocation between
    /// 09:00 and 10:00. Until this plant time on a production day, the previous day's allocation is accepted as well.</summary>
    public TimeOnly DailyAssignmentDeadline => DailyAssignmentBy ?? new TimeOnly(10, 0);
    /// <summary>Whether an entry written at <paramref name="utc"/> may use the previous day's allocation for <paramref name="day"/>.
    /// The plant clock is India Standard Time (UTC+05:30, no daylight saving).</summary>
    public bool CanPublish(int actor,int shop) => Allocations!=null &&
        (Synthetic || EnableAllocationPublishing && AllocationShopId==shop) &&
        (Synthetic && AllocationPublishers is not {Length:>0} || AllocationPublishers?.Contains(actor)==true);

    public bool PublishedCarry => !Synthetic && ConfirmedRules && EnableAllocationPublishing && RequireDailyAssignments
        && Allocations != null && AllocationShopId is > 0 && AllocationPublishers is { Length: > 0 };
    public bool CarriesAllocation(DateOnly day, DateTime utc) => (Synthetic || PublishedCarry) && ConfirmedRules && AllowPreviousAllocation && day > DateOnly.MinValue &&
        AllocationHolidays?.Contains(day) != true &&
        utc >= day.ToDateTime(AllocationStart ?? ShiftCalendar.Default(TimeZoneInfo.Utc).DayStart,DateTimeKind.Utc).AddMinutes(-330) &&
        utc < day.ToDateTime(DailyAssignmentDeadline, DateTimeKind.Utc).AddMinutes(-330);
    public bool AutomaticDetection => !(Synthetic && HistoricalFixture);
    public bool StageTraceability => ConfirmedRules || StageTraceabilitySetting == true;
    /// <summary>R83 (plant, the plant reviewer's review 14 Dec): Quality makers cannot tell which machines are running, so under the plant workflow
    /// (two levels) the Start screen asks for no machines: the shift starts with every machine of the station in service, and each
    /// booking names its machine. On with the one-level workflow (shop operators keep the tick list) unless
    /// <c>Register:MachinesAtStart</c> says otherwise.</summary>
    public bool MachinesAtStart => MachinesAtStartSetting ?? !TwoLevel;
    /// <summary>R83 (plant, the plant reviewer's review 14 Dec): an MR or CRAM reject booked at the Machine Shop carries the wheel's casting date (as PT
    /// and FI do), besides its cavity. On with the plant workflow unless <c>Register:CastingDateAtMachining</c> says otherwise. Confirmed rules also require casting shift for new entries.</summary>
    public bool CastingDateAtMachining => CastingDateAtMachiningSetting ?? TwoLevel;
    /// <summary>R83 follow-up (Fable L10): how many days before the day a reject was found its casting date may be (a typing slip of a
    /// year is refused). 366 with the plant workflow unless <c>Register:CastingDateMaxAgeDays</c> says otherwise (0 or less: no limit);
    /// no limit with one level. A record keeps the casting date it already had.</summary>
    public int? CastingDateMaxAgeDays => CastingDateMaxAgeSetting is int d ? (d > 0 ? d : null) : TwoLevel ? 366 : null;
    /// <summary>R83 (plant reply, 14 Dec: "max 2nd Jan"): the HOD may correct a closed month on the first <c>MonthEndHodDays</c>
    /// production days of the next month (2 = until the 2nd). From the day after, the month is FINAL: nobody, the HOD included,
    /// amends, reverses or corrects it. Off (no end) when not set (<c>Register:MonthEndHodDays</c>).</summary>
    /// <summary>R83 follow-up (Astra R83 M4, Fable L6): why the month-end settings may not start the server, or null. Lock days are 0 or
    /// more (a negative value no longer means "off": leave it unset); HOD days need lock days and are at least as many.</summary>
    public string? MonthEndProblem() =>
        (CarryMissingCells || AllocationHolidays?.Length > 0) && !AllowPreviousAllocation ? "Allocation options require synthetic carry." :
        AllowPreviousAllocation && !Synthetic && (!ConfirmedRules || !RequireDailyAssignments || !EnableAllocationPublishing || AllocationShopId is not > 0 || AllocationPublishers is not {Length: >0} || CarryMissingCells) ? "AllowPreviousAllocation requires synthetic data or authorised complete daily publication." :
        SupervisedTrial && (!Enabled || !Synthetic || !ConfirmedRules || !RequireDailyAssignments ||
            Maker == null || ApprovedMaker == null || Maker.SameSource(ApprovedMaker) || TrialCustomer == null || HistoricalFixture) ?
            "SupervisedTrial requires the isolated synthetic confirmed profile, daily assignments and an independent approved reference." :
        ConfirmedRules && (!TwoLevel || !AutomaticDetection || !OneWheelPerPunch || CastingDateMaxAgeDays != 366 ||
            MonthEndLockDays != 0 || MonthEndHodDays != 2 || MachinesAtStart || UnreadableCavityAllowed ||
            CastingCells is not { Length: > 0 } || CastingCells.Any(x => x.Length > 40 || x.Any(char.IsControl))) ?
            "ConfirmedRules requires two levels, automatic detection, one wheel, 366 days, month locks 0/2, station roster, readable cavities and configured casting cells." :
        ConfirmedRules && WeakenedRule() is { } weak ? $"ConfirmedRules cannot run with Register:{weak} switched off. Remove the setting or set it to true." :
        RequireDailyAssignments && Maker == null ? "Check the maker matrix and daily casting assignments." :
        Maker != null && !Maker.Valid(this) ? "Check the maker matrix and daily casting assignments." :
        HoldBookingDays < 0 ? "HoldBookingDays cannot be negative." :
        MonthEndLockDays is < 0 ? "Register:MonthEndLockDays is 0 or more (leave it unset for no month-end lock)."
        : MonthEndHodDays is int h && (h < 0 || MonthEndLockDays is not int l || h < l)
            ? "Register:MonthEndHodDays needs Register:MonthEndLockDays, and may not be before it (0 or more, at least the lock days)." : null;
    /// <summary>R125: the plant's confirmed rules that an older switch could still turn off. A failed leak test is never tested again, MR and
    /// CRAM name the cavity and the casting date, one weld is one booking, and every entry keeps its casting trace.</summary>
    private string? WeakenedRule() => !LeakNoRetest ? "LeakNoRetest" : !CavityRequired ? "CavityRequired" : !OneWeldPerBooking ? "OneWeldPerBooking" :
        !CastingDateAtMachining ? "CastingDateAtMachining" : StageTraceabilitySetting == false ? "StageTraceability" : null;
    public DateOnly? FinalFrom(DateOnly productionDate) => MonthEndHodDays is int n && n >= 0
        ? new DateOnly(productionDate.Year, productionDate.Month, 1).AddMonths(1).AddDays(n) : null;
    /// <summary>R75 (Astra R74 H2): the selected-review rows' paging (<c>Register:ReviewRows</c>).</summary>
    public ReviewPaging Paging => PagingSetting ?? ReviewPaging.Default;
    /// <summary>R74 (plant rule): each welding operation is its own booking (WeldRules). On with the plant workflow (two levels) unless
    /// <c>Register:OneWeldPerBooking</c> says otherwise.</summary>
    public bool OneWeldPerBooking => OneWeldPerBookingSetting ?? TwoLevel;
    /// <summary>R74: the rework-matrix operation codes that are welding (<c>Register:WeldingOperations</c>; <c>WELD</c> when not set).</summary>
    public IReadOnlyCollection<string> WeldingOps => WeldingOperationCodes is { Count: > 0 } c ? c : ["WELD"];
    /// <summary>R59 revised: how booked A/B/C shifts are reported as S1/S2 (none mapped until the plant agrees: decision 1).</summary>
    public ShiftMapOptions ShiftMap => ShiftMapSetting ?? ShiftMapOptions.None;
    /// <summary>R59 revised (plant rule, 7 Dec; lock point = plant decision 7): from the production day <c>MonthEndLockDays</c> days
    /// after the 1st of the next month (0 = the 1st itself), a month is CLOSED: only the HOD changes its figures, by an amendment or
    /// reversal with a reason (never approved by the HOD who made it). Bookings, corrections and rebooks into it are refused.
    /// Off when not set (<c>Register:MonthEndLockDays</c>).</summary>
    public DateOnly? LockedFrom(DateOnly productionDate) => MonthEndLockDays is int n && n >= 0
        ? new DateOnly(productionDate.Year, productionDate.Month, 1).AddMonths(1).AddDays(n) : null;
    public IReadOnlyList<ReciprocalCover> Reciprocal => ReciprocalCovers ?? [];
    /// <summary>R59 revised (plant rule, 7 Dec): a leak-test reject is never retested. On with the plant workflow unless
    /// <c>Register:LeakNoRetest</c> says otherwise: a leak test of a wheel that already has a FAIL is refused. Older retest records stay
    /// and count once (one failed wheel).</summary>
    public bool LeakNoRetest => LeakNoRetestSetting ?? TwoLevel;
    /// <summary>R59 revised (plant rule, 7 Dec): an ordinary rejection punch is one wheel (10 wheels = 10 punches). On with the plant
    /// workflow (two levels) unless <c>Register:OneWheelPerPunch</c> says otherwise; the one-level workflow keeps quantities.</summary>
    public bool OneWheelPerPunch => OneWheelPerPunchSetting ?? TwoLevel;
    /// <summary>R59 revised: MR and CRAM rejects need the die (cavity). On with the plant workflow unless <c>Register:CavityRequired</c>
    /// says otherwise. An unreadable cavity is refused (the draft stays with the maker for Quality) until the plant's exception rule
    /// is set: <c>Register:UnreadableCavityAllowed</c> (plant decision 3).</summary>
    public bool CavityRequired => CavityRequiredSetting ?? TwoLevel;
    /// <summary>R59: the booking points and review groups (configuration <c>Register:BookingPoints</c>, <c>Register:ReviewGroups</c>;
    /// the plant's 8 Dec layout when not set).</summary>
    public IReadOnlyList<BookingPoint> Points => BookingPointTable is { Count: > 0 } t ? t : BookingPoints.Default;
    public IReadOnlyList<ReviewTeam> ReviewTeams => ReviewTeamTable is { Count: > 0 } t ? t : BookingPoints.DefaultReview;
    /// <summary>R55: 2 = the plant's maker -> verifier (Section Incharge) -> approver (HOD) workflow; 1 = a Quality Manager
    /// approves directly (the earlier workflow). Set with Register:ApprovalLevels.</summary>
    public bool TwoLevel => ApprovalLevels >= 2;

    /// <summary>Why this person may not use the register on this server, or null when they may.</summary>
    public (string Code, string Message)? Refusal(CurrentUser u)
    {
        if (!Enabled) return ("register_off", "The shop-floor register is switched off on this server.");
        var list = Participants ?? [];
        if (list.Count == 0 && !Synthetic && Cutover is null)
            return ("register_trial_unlisted", "The shop-floor register is limited to a supervised trial on this server, and no trial participant is listed.");
        if (list.Count > 0 && !list.Contains(u.EmployeeCode, StringComparer.OrdinalIgnoreCase))
            return ("not_participant", "The shop-floor register on this server is limited to the people of a supervised trial, and you are not one of them.");
        return null;
    }

    public static IReadOnlyCollection<string> ParseParticipants(string? csv) =>
        (csv ?? "").Split([',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}

/// <param name="ReplacesSubmissionId">B9 (Astra H1): a correction of a tablet entry whose id was retired names that id; the server
/// keeps at most one correction of it.</param>
/// <param name="App">B9 (Astra H1): the register app's version (<see cref="RegisterApp.Current"/>); an operator's entry from an
/// older version is refused (<c>app_out_of_date</c>) so that a tab left open on an old version cannot add a correction.</param>
public sealed record SubmitRequest(Guid SubmissionId, string Kind, string StationCode, DateOnly ProductionDate, string ShiftCode, RegisterPayload Payload, Guid? AmendsSubmissionId = null, bool IsReversal = false, string? Reason = null,
    Guid? ReplacesSubmissionId = null, int? App = null, Guid? ReplacesAttemptId = null, Guid? AttendanceId = null, bool Queued = false, DateTimeOffset? SavedAtUtc = null);

/// <summary>B9 (Astra H1): the oldest register app whose operator entries are accepted.</summary>
public static class RegisterApp
{
    public const int Current = 14;
    /// <summary>B14 (Astra M1): the code and text for an operator's state change (entry, shift start, Close) from a screen that is not
    /// the current register app: older is <c>app_out_of_date</c>, any other version (or none) <c>app_not_supported</c>. A screen that
    /// sends no version is an older one. Settling an earlier Close or entry by its number stays open to every version.</summary>
    public static (string Code, bool Older)? Check(int? app) =>
        (app ?? 0) < Current ? ("app_out_of_date", true) : app != Current ? ("app_not_supported", false) : null;
}

/// <summary>B9 (Astra H1): the outcome of linking a correction to the retired id it replaces.</summary>
public enum ReplacementLink { Linked, NotRetired, OtherOwner, AlreadyReplaced }
/// <summary>B11 (Astra L1): a retired id a correction replaces, and the role it was named in.</summary>
public sealed record ReplacedLink(Guid Id, string Role);
/// <summary>B12 (Astra M1): Legacy is a link stored before B11 recorded roles (B9/B10): its role is unknown.</summary>
public static class ReplacedRoles { public const string Original = "Original", Attempt = "Attempt", Legacy = "Legacy"; }
/// <summary>B11 (Astra H3/H4): one "Close my shift" by its own number: the stint it closed (Closed), or Cancelled by a settle.</summary>
public sealed record CloseOp(Guid CloseId, int UserId, Guid? AttendanceId, int? ShopId, DateOnly? ProductionDate, string? ShiftCode, string Outcome, DateTime At);
public static class CloseOutcomes { public const string Closed = "Closed", Cancelled = "Cancelled", Unknown = "Unknown"; }
/// <summary>B11 (Astra H3): the answer to a settle of a Close: Closed (with the stint it closed), Cancelled, or Unknown.</summary>
/// <summary>B12 (Astra H3): what a Close did, by its own number: the stint it closed and the shop-shift. The tablet removes its
/// Close mark only on a receipt naming its own number and stint.</summary>
public sealed record CloseReceipt(Guid CloseId, Guid AttendanceId, string Outcome, int ShopId, DateOnly ProductionDate, string ShiftCode);
public sealed record CloseSettlement(Guid CloseId, string Outcome, Guid? AttendanceId, int? ShopId, DateOnly? ProductionDate, string? ShiftCode);
public sealed record SubmitResult(Submission Submission, bool AlreadySubmitted);
public sealed record CorrectRequest(int ExpectedVersion, RegisterPayload Payload, string? Note);
/// <param name="EffectiveId">R64 (Astra R63 M4): for a rework PASS/FAIL, the in-force amendment the Section Incharge was shown (null:
/// the booking as first approved or punched). The result is refused (outcome_booking_changed) when another one is in force now.</param>
/// <param name="EffectiveVersion">R65 (Astra R64 H4): with <paramref name="EffectiveId"/>, the version of that amendment shown (required
/// with it). The result is stored with the booking it was recorded against (db/25), and a request is answered as a replay only when it
/// names that same booking.</param>
public sealed record DecideRequest(int Version, string Decision, string? Note, Guid? DuplicateOf, string? ReasonCode = null, Guid? EffectiveId = null, int? EffectiveVersion = null);
/// <summary>R59 revised (plant rule, 7 Dec): one decision on a group of entries the reviewer saw together. <paramref name="Items"/>
/// are the entries and the exact versions shown (frozen when the screen drew them); <paramref name="GroupId"/> is proposed by the
/// screen, so a retry after a lost answer is recognised.</summary>
public sealed record GroupDecideRequest(Guid GroupId, string Decision, IReadOnlyList<GroupItem> Items, string? Note);
public sealed record GroupItem(Guid SubmissionId, int Version);
/// <summary>R60 (Astra R59 H4): one group decision as recorded (db/23): its exact members, "entry id:version" sorted by entry id.</summary>
public sealed record DecisionGroup(Guid GroupId, string Decision, int DecidedBy, DateTime DecidedAt, string? Note, int MemberCount, string Members)
{
    public static string MembersOf(IEnumerable<GroupItem> items) =>
        string.Join(",", items.OrderBy(i => i.SubmissionId.ToString("D"), StringComparer.Ordinal).Select(i => $"{i.SubmissionId:D}:{i.Version.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
    public static string? NoteOf(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    /// <summary>R67 (Astra R66 M1): the digest of a frozen group request, carried on every group receipt with its signer, so a tablet can
    /// confirm a receipt that must leave out the entries (out of scope) against the exact request it saved: SHA-256 (lower-case hex) of
    /// the UTF-8 text "number (32 hex) LF decision LF members LF the note written on every member LF signer id".</summary>
    public static string Digest(Guid groupId, string decision, string members, string writtenNote, int signer) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            $"{groupId:N}\n{decision}\n{members}\n{writtenNote}\n{signer.ToString(System.Globalization.CultureInfo.InvariantCulture)}"))).ToLowerInvariant();
}
/// <summary>R60: the result of <see cref="IRegisterStore.TryAddOutcomeAsync"/>.</summary>
public enum OutcomeWrite { Added, Changed, Taken }
/// <summary>The entries as they stand after a group decision; <paramref name="Replayed"/> when this group had already been decided.
/// R61 (Astra R60 H1): the receipt names the group, decision and frozen membership (<paramref name="Members"/>, "entry id:version" sorted
/// by entry id, as recorded), so the tablet clears its pending group only on a receipt for exactly that group. <paramref name="OutOfScope"/>:
/// the group IS recorded, but the signer can no longer see all of its entries, so none are returned (<paramref name="Entries"/> is empty).</summary>
/// <summary>R62 (Astra R61 H1, H3): the answer for a group number a tablet settles: "recorded" (with the receipt's fields) or "not_recorded"
/// (the number is now closed and can never be recorded).</summary>
/// <summary>R63 (Astra R62 H1, H3): <paramref name="Historical"/>: the group was reconstructed from decisions recorded before db/23 kept
/// group records. "reconcile": decisions were recorded under the number before db/23, but they do not establish one group of this
/// signer (nothing is to be decided again; the HOD reconciles them). "open" (read-only lookup only): nothing is recorded under the
/// number and it is not closed, so a request still on its way may yet be recorded.</summary>
/// <summary>R64 (Astra R63 H1): <paramref name="Basis"/>: what a historical answer rests on: "decision_notes" (the notes and times of the
/// decisions; no group record exists, and an ordinary note written before R64 in the same form would read the same, so the HOD
/// confirms the group against the review list). Null for an answer from a group record.</summary>
/// <summary>R67 (Astra R66 M1): every "recorded" answer carries the signer (<paramref name="DecidedBy"/>) and the digest of the frozen
/// request (<see cref="DecisionGroup.Digest"/>), so an answer without entries is still checked against the request the tablet saved.</summary>
public sealed record GroupSettleResult(Guid GroupId, string Settled, string? Decision = null, bool Replayed = false, IReadOnlyList<SubmissionView>? Entries = null, string? Members = null, bool OutOfScope = false, bool Historical = false, string? Basis = null,
    int? DecidedBy = null, string? Digest = null)
{
    public const string Recorded = "recorded", NotRecorded = "not_recorded", Reconcile = "reconcile", Open = "open";
    public const string FromDecisionNotes = "decision_notes";
}
/// <summary>R63 (Astra R62 H1): one decision recorded before db/23 under a group number (found by its note).
/// R64 (Astra R63 H1): with the time it was recorded (every decision of one group request carries the same time and the same note).</summary>
public sealed record TaggedDecision(Guid SubmissionId, int VersionNo, string Decision, int DecidedBy, string? Note, DateTime DecidedAt = default);
public sealed record GroupDecideResult(Guid GroupId, string Decision, bool Replayed, IReadOnlyList<SubmissionView> Entries, string Members = "", bool OutOfScope = false, bool Historical = false, string? Basis = null,
    int? DecidedBy = null, string? Digest = null);
/// <summary>R56 (Astra R55 H2): move a returned entry to the right station, day or shift. <paramref name="SubmissionId"/> is the
/// replacement's new number (proposed by the tablet, so a lost answer is retried safely).</summary>
public sealed record RebookRequest(Guid SubmissionId, int ExpectedVersion, string StationCode, DateOnly ProductionDate, string ShiftCode, RegisterPayload Payload, string? Note);
/// <param name="Awaiting">R61 (Astra R60 H3): who acts next (<see cref="Register.Awaiting"/>): verification, approval, or another HOD
/// (a month-end HOD resolution); null when nobody does (returned, approved, voided).</param>
/// <param name="Effective">R64 (Astra R63 M4): on the rework awaiting PASS/FAIL list, the approved amendment now in force for this booking
/// (its number, version and payload: operations and quantity as they stand), or null when the booking stands as booked.</param>
/// <param name="Outcome">R66 (Astra R65 H1, H2): on a rework booking read on its own (and on a rework result's answer), the result
/// recorded for its current version and what it is established to have been recorded against; null when none is recorded.</param>
/// <param name="Outcomes">R67 (Astra R66 H2, H3): on a rework booking read on its own (and on a rework result's answer), EVERY rework
/// result recorded on it, one per version, oldest first, each with the binding the server established for it: the History, the
/// review row and "Check the stored decision" show these, never a raw stored number.</param>
public sealed record SubmissionView(Submission Submission, IReadOnlyList<FieldChange> ChangesFromPrevious, string StatusText, string? Awaiting = null, EffectiveBooking? Effective = null,
    ReworkResultView? Outcome = null, IReadOnlyList<ReworkResultView>? Outcomes = null);
/// <summary>R66 (Astra R65 H1, H2): a recorded rework result: its version, PASS/FAIL, signer and time, and its binding: "booking" (the
/// rework booking itself, <paramref name="BoundId"/> its number), "amendment" (an approved amendment of it) or "unknown" (it cannot be
/// established: the HOD reconciles it against the review list; no number is given).
/// R67 (Astra R66 L1): <paramref name="Reason"/>: for "unknown", why (<see cref="BindingReasons"/>); null otherwise.</summary>
/// <remarks>R70 (Astra R69 M1): <c>Note</c> is the note recorded with the result (trimmed; null when none), so a tablet can tell its
/// own press from a result recorded with another note.</remarks>
public sealed record ReworkResultView(int VersionNo, string Decision, int DecidedBy, DateTime DecidedAt, string Binding, Guid? BoundId, int? BoundVersion, string? Reason = null, string? Note = null);
/// <summary>R67 (Astra R66 L1): why the booking a stored rework result was recorded against cannot be established. Only what the server
/// knows is said: "outside_history" (the stored number and version are not this booking at the result's version, nor a version of an
/// amendment in its own history), "not_in_force" (they name work that was not in force when the result was recorded: an amendment
/// approved after it, one replaced by a later approval before it, or a booking reversed before it), "before_binding" (recorded before
/// the register kept the binding, after an amendment or reversal of the booking had been approved), "order_unclear" (the recorded
/// order of the approvals and the result disagrees with their recorded times, or is missing).</summary>
public static class BindingReasons
{
    public const string OutsideHistory = "outside_history", NotInForce = "not_in_force", BeforeBinding = "before_binding", OrderUnclear = "order_unclear";
    public static string Sentence(string? reason) => reason switch
    {
        OutsideHistory => " The stored booking and version are not this booking at that version, nor a version of one of its own amendments.",
        NotInForce => " The stored booking and version were not the work in force when the result was recorded.",
        BeforeBinding => " It was recorded before the register kept that, after an amendment of the booking had been approved.",
        OrderUnclear => " The recorded order of its approvals and this result disagrees with their recorded times.",
        _ => "",
    };
}
/// <summary>R64 (Astra R63 M4): the approved amendment in force for an original booking.</summary>
/// <param name="Authors">R65 (Astra R64 M5): who made that amendment (its maker and everyone who submitted a version of it): none of
/// them records the rework result against it.</param>
public sealed record EffectiveBooking(Guid SubmissionId, int Version, RegisterPayload Payload, IReadOnlyList<int>? Authors = null);
public sealed record HandoverView(int ShopId, DateOnly ProductionDate, string ShiftCode, string Status, int Pending, int Returned, int MissingCounts, int UnconfirmedZero,
    int Unsynced, DateTime? LastSync, IReadOnlyList<MachineShiftRow> Machines, IReadOnlyList<string> Exceptions, IReadOnlyList<int> Supervisors, IReadOnlyList<ShiftAttendance> Attendance,
    IReadOnlyList<PendingHandover>? Handovers = null, string? Note = null, CloseReceipt? Close = null, int AwaitingApproval = 0, int AdjustmentsAwaitingApproval = 0, int AwaitingVerification = 0, int AwaitingAnotherHod = 0, int CountsAwaitingApproval = 0);
/// <summary>B3 (Astra H4): an operator stint of this shop-shift whose tablet has not reported that nothing is left on it.</summary>
public sealed record PendingHandover(Guid AttendanceId, int UserId, string Name, string? StationCode, DateTime StartedAt, DateTime? EndedAt);
public sealed record DefectCount(string Defect, int Qty);
public sealed record PeriodReport(DateOnly From, DateOnly To, string Source, string View, IReadOnlyList<PeriodRate> Rates, IReadOnlyList<string> Excluded, IReadOnlyList<DieRules.DieRow> Dies, IReadOnlyList<WipRules.PeriodStock> Wip)
{
    /// <summary>R128 (D2): the reader sees every shop, so "Overall" is the plant's figure. Otherwise it is their shops' part: no plant target applies.</summary>
    public bool WholePlant { get; init; } = true;
    /// <summary>The shops the figures cover, when they are not the whole plant.</summary>
    public IReadOnlyList<string> Shops { get; init; } = [];
    /// <summary>R129: a casting shop is among them. Without one the casting production is not missing; it is not theirs to see.</summary>
    public bool CastingInScope { get; init; } = true;
    /// <summary>R129: a machine shop is among them, in the same way.</summary>
    public bool MachiningInScope { get; init; } = true;
    /// <summary>R128 (D8): the rejects named under <see cref="Excluded"/> are counted in the rates (the confirmed rules).</summary>
    public bool RejectsCounted { get; init; }
}
public sealed record MorningReport(DateOnly Date, string Source, bool Provisional, string ProvisionalNote, IReadOnlyList<PeriodRate> Rates, IReadOnlyList<string> OpenShifts,
    IReadOnlyList<DefectCount> TopDefects, int AwaitingApproval, int Returned, IReadOnlyList<LeakageRules.ByCastingDate> Leakage, IReadOnlyDictionary<string, int> ReworkOperations,
    HeadlineFigures? Figures = null)
{
    /// <summary>R57 (Astra R56 M3): how many reads it took to get one consistent snapshot of the day (1 when nothing changed meanwhile).</summary>
    public int Reads { get; init; } = 1;
    /// <summary>R128 (D2, D8), R129: as in <see cref="PeriodReport"/>.</summary>
    public bool CastingInScope { get; init; } = true;
    public bool MachiningInScope { get; init; } = true;
    public bool WholePlant { get; init; } = true;
    public IReadOnlyList<string> Shops { get; init; } = [];
    public bool RejectsCounted { get; init; }
}

/// <summary>R55: the three figures the plant asked for (reply of 7 Dec 2026), each with its unit and its approval status.
/// Rejected WHEELS are booked to the day and shift of first detection: approved figures are DPR figures; the awaiting ones are
/// punched but not yet approved. Warm-up and machine setting are shown apart (placeholder until the plant confirms whether
/// they belong in the total). Rework is counted in OPERATIONS (two welds on one wheel are two), never in distinct wheels;
/// RCM (rework at the casting stage) is shown apart (placeholder). Pending entries are split by who must act.</summary>
/// <summary>R55: one booking inside a review summary row.</summary>
public sealed record ReviewEntry(Guid SubmissionId, int Version, string Status, string StatusText, DateTime CreatedAt, int CreatedBy, string MakerName, string StationCode, int? MachineId,
    int Quantity, DateOnly? CastingDate, int? VerifiedBy, string? VerifierName, string? ReturnReason, string? ReturnNote, int Versions, RegisterPayload Payload,
    string? ReworkOutcome = null, string? OutcomeByName = null, DateTime? OutcomeAt = null, string? Awaiting = null,
    string? OutcomeBinding = null, Guid? OutcomeBoundId = null, int? OutcomeBoundVersion = null, string? OutcomeBindingReason = null,
    string? ApprovalRoute = null);
/// R75 (Astra R74 M2): <c>ApprovalRoute</c> of an approved booking, from its recorded route: "verified" (a Section Incharge verified that
/// version, then an HOD approved it), "hod_direct" (the HOD's month-end resolution, approved directly by another HOD; two levels) or
/// "one_level" (approved without a verification in the one-level workflow).
/// <summary>R55: one review summary row: date, model and defect, kept apart by booking point, shift, action and status.</summary>
public sealed record ReviewGroup(string Key, int ShopId, string StationCode, DateOnly ProductionDate, string ShiftCode, string Kind, int? ModelId, string Defect, string? Category,
    string Status, int Quantity, string Unit, IReadOnlyList<ReviewEntry> Entries, string? BookingPoint = null);
/// <summary>R56: <paramref name="Total"/> is every entry matching the filter (counted in SQL); <paramref name="Entries"/> the ones shown.</summary>
/// R57 (Astra R56 M2): when more match than one page holds, <paramref name="NextAt"/> and <paramref name="NextId"/> are the last
/// entry of this page: the next page starts after it (<c>afterAt</c>, <c>afterId</c>), and <paramref name="Before"/> counts the
/// entries on earlier pages.
/// R58 (Astra R57 M5): <paramref name="ReadAt"/> is when this page was read; a later page sent with <c>since</c> (the first page's
/// ReadAt) counts in <paramref name="ArrivedBehind"/> the bookings that entered or changed since then at or before the cursor:
/// work that a forward page can no longer show (the screen says "New work arrived — refresh from the first page").
public sealed record ReviewSummary(string Status, bool TwoLevel, IReadOnlyList<ReviewGroup> Groups, int Entries, bool Truncated, int Total,
    DateTime? NextAt = null, Guid? NextId = null, int Before = 0, DateTime? ReadAt = null, int ArrivedBehind = 0,
    string? Watermark = null, IReadOnlyList<BehindEntry>? Behind = null);
/// <summary>R74 (selected verification and approval): one summary row (date, shift, booking point, station, kind, model and defect)
/// with its bookings of EVERY review status, counted in bookings (never wheels or operations):
/// <paramref name="Total"/> = <paramref name="PendingVerification"/> + <paramref name="Verified"/> + <paramref name="Returned"/>
/// + <paramref name="OtherRoute"/> (an HOD-resolution booking, which no Section Incharge verifies) + <paramref name="ApprovedUnverified"/>
/// (approved without a verification, from the one-level workflow). <paramref name="Verified"/> counts every booking a Section Incharge
/// confirmed: <paramref name="Approved"/> and <paramref name="AwaitingApproval"/> are its two parts (18 verified = 15 approved + 3 awaiting).
/// <paramref name="Quantity"/> is the row's wheels (rejections) or operations (rework) over all its bookings, for context only.
/// R75 (Astra R74 M2): <paramref name="Approved"/> counts only bookings approved AFTER a verification, so Verified = Approved +
/// AwaitingApproval always holds; an HOD's month-end resolution approved directly by another HOD is <paramref name="ApprovedDirectHod"/>
/// and a one-level approval <paramref name="ApprovedUnverified"/>, both outside the columns.
/// R75 (Astra R74 H2): every count is over ALL the row's bookings in the range; <paramref name="Entries"/> is one page of them (oldest
/// first, at most <c>Register:ReviewRows:RowPage</c>); <paramref name="More"/> says more follow and <paramref name="NextAfter"/> is
/// the cursor of the next page (<c>rowKey</c> + <c>after</c>).</summary>
public sealed record ReviewRow(string Key, int ShopId, string StationCode, DateOnly ProductionDate, string ShiftCode, string Kind, int? ModelId, string Defect, string? Category,
    string? BookingPoint, string Unit, int Quantity, int Total, int PendingVerification, int Verified, int Approved, int AwaitingApproval, int Returned, int OtherRoute,
    int ApprovedUnverified, IReadOnlyList<ReviewEntry> Entries, int ApprovedDirectHod = 0, bool More = false, string? NextAfter = null)
{
    /// <summary>R76 (Astra R75 H2): the row's content as one value (every booking's number, version and status); the same on every
    /// page of the row while it does not change.</summary>
    public string? Digest { get; init; }
}
/// <summary>R76 (Astra R75 M3): chosen bookings to find in a range (at most <see cref="RegisterService.ResolveMax"/>).</summary>
public sealed record ReviewResolveRequest(int? ShopId, DateOnly From, DateOnly To, string? Shift, string? ReviewGroup, IReadOnlyList<Guid>? Selected);
/// <summary>R76 (Astra R75 M3): a chosen booking as the range holds it now, and the row it is in.</summary>
public sealed record ResolvedEntry(string RowKey, ReviewEntry Entry);
public sealed record ReviewResolved(IReadOnlyList<ResolvedEntry> Entries, DateTime ReadAt);
/// <summary>R74: the rows of a date range. <paramref name="Partial"/>: the range holds more than <paramref name="Bookings"/> bookings
/// (<paramref name="InRange"/>); the rows count only the oldest <paramref name="Bookings"/>, and the screen says so instead of
/// presenting them as row totals.
/// R75 (Astra R74 H2): <paramref name="Partial"/> is always false now: every booking of the range is counted (InRange = Bookings), or
/// the request is refused (<c>range_too_large</c>) above <c>Register:ReviewRows:Max</c>; it stays in the answer for tablets of R74.</summary>
public sealed record ReviewRows(bool TwoLevel, IReadOnlyList<ReviewRow> Rows, int Bookings, bool Partial, int InRange, DateTime ReadAt, string? Watermark);
/// <summary>R59: an entry at or before a later page's cursor that changed after the first page was read (its watermark): the screen
/// leaves out any it already showed at this same version.</summary>
public sealed record BehindEntry(Guid SubmissionId, int Version);
/// <summary>R56 (Astra R55 H3): <paramref name="RejectedAwaitingSignOff"/>, <paramref name="AwaitingVerification"/> and
/// <paramref name="AwaitingApproval"/> count NEW bookings only. A pending amendment or reversal changes an entry that is already
/// counted as approved: it adds no wheels, the approved figure keeps the posted entry until the adjustment is approved, and it
/// waits for the HOD (plant Quality Manager), who alone decides it: <paramref name="AdjustmentsAwaitingApproval"/>.</summary>
public static class RcmRule
{
    /// <summary>R59: rework at the casting shop (RCM): the earlier GDC rework stage and the matrix's rework group 1–2.</summary>
    public static bool IsRcm(RegisterPayload p) => p.ReworkStage is Stages.Gdc or BookingPoints.G12;
}
public sealed record HeadlineFigures(int RejectedApproved, int RejectedAwaitingSignOff, int WarmUpApproved, int SettingApproved,
    int ReworkOperationsApproved, int RcmOperationsApproved, int AwaitingVerification, int AwaitingApproval, int Returned, bool TwoLevel, int AdjustmentsAwaitingApproval,
    int AwaitingAnotherHod = 0);

/// <summary>What a register screen needs after sign-in: the person's register role, their stations with the machines in
/// service on the day (operators), their open shift (to resume after a reload), the shops they review and the alternates
/// they may hand a shift to (Quality Managers). Nothing here is a figure.</summary>
public sealed record RegisterContext(string RegisterRole, int UserId, string DisplayName, string Source, bool Synthetic, DateOnly Date,
    IReadOnlyList<StationContext> Stations, ShiftAttendance? OpenShift, IReadOnlyList<ShopRef> Shops, IReadOnlyList<PersonRef> Alternates,
    IReadOnlyList<ShopMachineRef> ShopMachines, IReadOnlyList<PersonRef> People, ShiftAttendance? HandedOverShift = null, int ApprovalLevels = 1, RegisterLayout? Layout = null,
    bool OneWheelPerPunch = false, bool CavityRequired = false, bool UnreadableCavityAllowed = false, bool LeakNoRetest = false,
    bool OneWeldPerBooking = false, IReadOnlyCollection<string>? WeldingOperations = null, bool SelectedReview = false,
    bool MachinesAtStart = true, bool CastingDateAtMachining = false, int? MonthEndLockDays = null, int? MonthEndHodDays = null,
    CastingSchedule? CastingShifts = null, bool StageTraceability = false, bool AutomaticDetection = true, int? HoldBookingDays = null, DateTimeOffset? ServerUtc = null, bool ConfirmedRules = false, string[]? CastingCells = null, bool MakerWorkflow = false, DailyCell[]? DailyCells = null, bool DailyRequired = false, DateTime? PreviousAllocationUntilUtc = null, DateOnly? PreviousAllocationDay = null,
    string[]? CarriedCells = null, int? AllocationVersion = null, bool AllocationPublishing = false, DateOnly[]? AllocationDays = null, bool ShopManagementReport = false);
/// <summary>R84 (Astra R83 follow-up M3): the casting-shift choices by casting date. A casting date before <see cref="Cutover"/> takes
/// <see cref="Before"/> (the schedule in force before the S1/S2 cutover); one on or after it, the shifts in force. No cutover: the
/// shifts in force on every date.</summary>
public sealed record CastingSchedule(DateOnly? Cutover, IReadOnlyList<string> Before);
/// <summary>R59: the booking points, review groups and rework groups the screens use (configuration, not figures).</summary>
public sealed record RegisterLayout(IReadOnlyList<BookingPoint> BookingPoints, IReadOnlyList<ReviewTeam> ReviewGroups, IReadOnlyList<ReworkGroup> ReworkGroups);
/// <summary>A machine of a shop the reader reviews or reads, with the station it works at (null: not mapped).</summary>
public sealed record ShopMachineRef(int Id, int ShopId, string Code, string Name, string? StationCode, bool IsActive);
public sealed record StationContext(string Code, int ShopId, string Name, string Stage, IReadOnlyList<string> Kinds, IReadOnlyList<MachineRef> Machines);
public sealed record MachineRef(int Id, string Code, string Name);
public sealed record ShopRef(int Id, string Code, string Name);
public sealed record PersonRef(int Id, string DisplayName);

public sealed class RegisterService
{
    private readonly IRegisterStore _store;
    private readonly IMasterData _master;
    private readonly TimeProvider _time;
    private RegisterOptions _options;
    // RegisterService is scoped. Never share a calendar or a trial result between requests.
    private async Task BindAllocationClockAsync()
    {
        if (!_options.AllowPreviousAllocation || _calendar == null) return;
        var cal = await _calendar.GetAsync();
        _options = _options with { AllocationStart = cal.DayStart,
            AllowPreviousAllocation = !cal.IsStale && !cal.IsFallback };
    }
    private readonly IShiftCalendarProvider? _calendar;
    private readonly RegisterReadHook? _hook;
    public RegisterService(IRegisterStore store, IMasterData master, TimeProvider time, RegisterOptions options, IShiftCalendarProvider? calendar = null, RegisterReadHook? hook = null)
    { _store = store; _master = master; _time = time; _options = options; _calendar = calendar; _hook = hook; }

    /// <summary>B3 (Astra M1): a production day, or one shift of it, in UTC, from the plant's shift calendar (the day starts at the
    /// first shift). Without a calendar (unit use), the day is midnight to midnight UTC.</summary>
    public async Task<(DateTime FromUtc, DateTime ToUtc)> WindowAsync(DateOnly date, string? shift = null)
    {
        return WindowIn(_calendar is null ? null : await _calendar.GetAsync(), date, shift);
    }

    /// <summary>R64 (Astra R63 M6): the window from a calendar already read (one read for a check and its window).</summary>
    private static (DateTime FromUtc, DateTime ToUtc) WindowIn(Quality.Core.Services.ShiftCalendar? cal, DateOnly date, string? shift)
    {
        if (cal is null) { var f = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); return (f, f.AddDays(1)); }
        // R61 (Astra R60 M7): a retired A/B/C shift (an amendment keeps it) has its own historical hours, not the whole day
        return shift is null || !cal.HasWindow(shift, date) ? cal.DayWindow(date) : cal.ShiftWindow(date, shift);
    }

    /// <summary>The stations with the machines each one had at any time in the window (see <see cref="StationMachines.During"/>).</summary>
    private async Task<IReadOnlyList<Station>> StationsDuringAsync(DateTime fromUtc, DateTime toUtc) =>
        StationMachines.During(await _store.GetStationsAsync(), await _store.GetStationMapChangesAsync(), fromUtc, toUtc);

    private DateTime Now => _time.GetUtcNow().UtcDateTime;
    /// <summary>R83 follow-up: the plant's HOLD rule for an unreadable cavity is in force (see PunchRules.CavityUnreadable).</summary>
    private bool Hold => _options.CavityRequired && !_options.UnreadableCavityAllowed;
    /// <summary>R52: the plant's production day now (its shift calendar: the day starts at the first shift); the UTC date without one.</summary>
    private async Task<DateOnly> ProductionDayAsync() => await ProductionDayAsync(Now);
    internal async Task<DateOnly> ProductionDayAsync(DateTime at) => _calendar is null ? DateOnly.FromDateTime(at) : (await _calendar.GetAsync()).Resolve(at).ProductionDate;
    private static ServiceResult<T> Fail<T>(ErrorKind k, string code, string msg) => ServiceResult<T>.Fail(k, code, msg);
    private static ServiceResult<T> Fail<T>(ErrorKind k, string code, string msg, params string[] args) => ServiceResult<T>.Fail(k, code, msg, args);
    public static string RoleOf(CurrentUser u) => RegisterRoleMap.For(u.Role);

    /// <summary>The shops whose submissions this user may READ. Operators: none by shop (only their own submissions).</summary>
    internal async Task<IReadOnlyCollection<int>?> ReadableShopsAsync(CurrentUser u) => RoleOf(u) switch
    {
        RegisterRoles.PlantQualityManager or RegisterRoles.Management => null,   // all
        RegisterRoles.QualityManager => await _master.GetUserShopIdsAsync(u.Id),
        _ => Array.Empty<int>(),
    };

    /// <summary>R128 (D2): the names of a reader's shops when they are not every shop of the plant; empty for the whole plant.</summary>
    private async Task<IReadOnlyList<string>> PartScopeAsync(IReadOnlyCollection<int>? shops)
    {
        if (shops is null) return [];
        var all = await _master.GetAllShopsAsync();
        return all.All(s => shops.Contains(s.Id)) ? [] : shops.Count == 0 ? ["-"] : [.. all.Where(s => shops.Contains(s.Id)).Select(s => string.IsNullOrWhiteSpace(s.ShopName) ? s.ShopCode : s.ShopName)];
    }

    private async Task<(bool Casting, bool Machining)> InScopeAsync(IReadOnlyCollection<int>? shops)
    {
        if (shops is null) return (true, true);
        var own = (await _master.GetAllShopsAsync()).Where(s => shops.Contains(s.Id)).Select(s => s.ShopCode).ToHashSet();
        return (own.Contains(ShopCodes.Gdc), own.Contains(ShopCodes.Cnc));
    }

    /// <summary>R59 revised: is the month of this production day closed (month-end lock passed, by the plant's production day)?</summary>
    private async Task<bool> MonthClosedAsync(DateOnly productionDate) => await MonthClosedAtAsync(productionDate, Now);
    /// <summary>Compare with the production-day lock, capped at the latest production-day start.</summary>
    internal async Task<DateTime> ReportBaselineAsync(DateOnly first, DateTime now)
    {
        var calendar = _calendar is null ? null : await _calendar.GetAsync();
        var today = calendar?.Resolve(now).ProductionDate ?? DateOnly.FromDateTime(now);
        var boundary = _options.LockedFrom(first) ?? first.AddMonths(1);
        return WindowIn(calendar, today < boundary ? today : boundary, null).FromUtc;
    }

    /// <summary>Check the month at the write timestamp, after acquiring all required locks.</summary>
    private async Task<bool> MonthClosedAtAsync(DateOnly productionDate, DateTime now) => _options.LockedFrom(productionDate) is DateOnly at && await ProductionDayAsync(now) >= at;
    /// <summary>R83 (plant reply, 14 Dec: the HOD corrects December until 2 January at most): is the month FINAL at <paramref name="now"/>
    /// (the HOD's correction days passed)? Nobody changes a final month, the HOD included.</summary>
    private async Task<bool> MonthFinalAtAsync(DateOnly productionDate, DateTime now) => _options.FinalFrom(productionDate) is DateOnly at && await ProductionDayAsync(now) >= at;
    private static string MonthFinal(DateOnly d) =>
        $"{d.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)} is final: the HOD's correction days after month-end have passed. Nothing in it can be changed now.";
    private static string MonthClosed(DateOnly d) =>
        $"{d.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)} is closed (month-end). Only the HOD changes its figures now, by an amendment with a reason.";

    /// <summary>R59 revised: the shops this Section Incharge verifies for under a dated reciprocal cover (never one of their own).</summary>
    private async Task<IReadOnlyList<DatedShop>> ReciprocalShopsAsync(CurrentUser u)
    {
        if (_options.Reciprocal.Count == 0 || RoleOf(u) != RegisterRoles.QualityManager) return [];
        var own = await _master.GetUserShopIdsAsync(u.Id);
        var byCode = (await _master.GetAllShopsAsync()).ToDictionary(x => x.ShopCode, x => x.Id, StringComparer.OrdinalIgnoreCase);
        var list = new List<DatedShop>();
        foreach (var c in _options.Reciprocal)
            if (byCode.TryGetValue(c.ShopA, out var a) && byCode.TryGetValue(c.ShopB, out var b))
            {
                if (own.Contains(a) && !own.Contains(b)) list.Add(new DatedShop(b, c.From, c.To));
                if (own.Contains(b) && !own.Contains(a)) list.Add(new DatedShop(a, c.From, c.To));
            }
        return list;
    }

    /// <summary>May this user ratify in this shop-shift? Plant QM: always; a supervisor: their shops, or a shift they cover.</summary>
    private async Task<bool> MayReviewAsync(CurrentUser u, int shopId, DateOnly date, string shift)
    {
        var role = RoleOf(u);
        if (role == RegisterRoles.PlantQualityManager) return true;
        if (role != RegisterRoles.QualityManager) return false;
        if ((await _master.GetUserShopIdsAsync(u.Id)).Contains(shopId)) return true;
        // R59 revised: the dated reciprocal cover (GDC <-> Machine Shop), for the entry's own production day
        if ((await ReciprocalShopsAsync(u)).Any(d => d.ShopId == shopId && date >= d.From && (d.To is not DateOnly t || date <= t))) return true;
        return (await _store.GetCoversAsync(shopId, date, shift)).Any(c => c.UserId == u.Id);
    }

    private async Task<bool> MayReadAsync(CurrentUser u, Submission s)
    {
        if (s.CreatedBy == u.Id && RoleOf(u) == RegisterRoles.Operator) return true;
        var shops = await ReadableShopsAsync(u);
        if (shops is null) return RoleOf(u) != RegisterRoles.Management || s.Status == SubmissionStatus.Approved;   // management: posted facts only
        return shops.Contains(s.ShopId) || await MayReviewAsync(u, s.ShopId, s.ProductionDate, s.ShiftCode);
    }

    /// <summary>Historical roster: the shop's machines in service at any time in the production day (or the one shift), with the
    /// day and shifts taken from the plant's shift calendar (B3, Astra M1). A machine added or brought back during the window
    /// counts for it; a machine retired before the window starts does not.</summary>
    public async Task<IReadOnlyList<int>> RosterAsync(int shopId, DateOnly date, string? shift = null)
    {
        var (from, to) = await WindowAsync(date, shift);
        return await RosterDuringAsync(shopId, from, to);
    }

    private async Task<IReadOnlyList<int>> RosterDuringAsync(int shopId, DateTime from, DateTime to)
    {
        var machines = await _master.GetMachinesAsync(shopId, null, null);
        var history = MachineHistory.Build(await _master.GetMachineStatusEventsAsync());
        return machines.Where(m => history.TryGetValue(m.Id, out var h) ? h.ActiveDuring(from, to) : m.IsActive).Select(m => m.Id).ToList();
    }

    /// <summary>The machine named on an entry must be one of the station's machines in service in that shift; a station with
    /// machines mapped needs one on production, rejects and leak tests. Null when the machine is acceptable.</summary>
    private async Task<(string Code, string Message, string[] Args)?> CheckMachineAsync(Station station, DateOnly date, string shift, string kind, int? machineId)
    {
        // R63 (Astra R62 M6): the station's own rule first: a PO, PT or FI rejection names no machine, so with none named there is nothing
        // to check against the shift's hours (a historical FI rejection on a retired shift is not refused for hours it does not need)
        var mayGoWithout = kind == RegisterKinds.Rejection && station.Stage is Stages.PostOps or Stages.PreTreatment or Stages.Final;
        if (machineId is null && (mayGoWithout || !StationMachines.NeedsMachine(kind))) return null;
        // R62 (Astra R61 M6): a retired shift whose hours the shift table cannot establish is flagged, not checked against the whole day.
        // R63 (Astra R62 M5): the hours are those of the schedule in force on the booking's date (see ShiftCalendar.HoursUnknown)
        // R64 (Astra R63 M6): ONE read of the calendar for every check below and the window (R63 read it twice). A fallback calendar
        // (the shift table could not be read: the built-in A/B/C, all active) is not the plant's schedule: a machine is never checked
        // against its hours (a historical A/B/C day would take the default hours, an S1/S2 code the whole day); nothing is recorded
        var cal = _calendar is null ? null : await _calendar.GetAsync();
        // R65 (Astra R64 M4): nor against an older copy kept after a failed read (IsStale), nor, for a booking on or after the S1/S2
        // cutover, against a read begun before it: the calendar snapshot carries its freshness and the cutover
        if (cal is not null && !cal.IsCurrentFor(date))
            return ("shift_calendar_unavailable", $"The shift table could not be read just now, so the machine cannot be checked against the hours of shift {shift} on {date:yyyy-MM-dd}. Nothing was recorded; try again in a minute. If it keeps happening, tell the administrator.", [shift, date.ToString("yyyy-MM-dd")]);
        // R65 (Astra R64 M4): the named shift needs hours of its own in the calendar (never the whole production day)
        if (cal is not null && !cal.HasWindow(shift, date))
            return ("shift_hours_unknown", $"The hours of shift {shift} on {date:yyyy-MM-dd} cannot be established (it is not a shift of the schedule in force on that day), so the machine cannot be checked against that shift. Ask the administrator to check the historical shifts (Register:HistoricalShifts) and the shift table; nothing was recorded.", [shift, date.ToString("yyyy-MM-dd")]);
        var (from, to) = WindowIn(cal, date, shift);
        var all = await StationsDuringAsync(from, to);
        var then = all.FirstOrDefault(x => x.Code == station.Code) ?? station;
        if (_options.StageTraceability && IsDownstream(then) && !then.Machines.Contains(machineId ?? -1))
            return ("machine_not_at_station", "This machine does not work at this station.", []);
        if (machineId is not int mid)
            return ("machine_required", "Choose the machine.", []);
        var m = await _master.GetMachineAsync(mid);
        if (m is null || m.ShopId != station.ShopId) return ("machine_not_in_shop", "This machine is not in the station's shop.", []);
        var shopRoster = await RosterDuringAsync(station.ShopId, from, to);
        if (!shopRoster.Contains(mid)) return ("machine_retired", "This machine was not in service on that day.", []);
        if (!StationMachines.AtStation(then, all, shopRoster).Contains(mid)) return ("machine_not_at_station", "This machine does not work at this station.", []);
        return null;
    }

    /// <summary>R56 (Astra R55 M1): a reject found at PT or FI names when the wheel was CAST. With two levels (the plant's request)
    /// the casting date and shift are required, on a new entry and on a correction; at any level the casting shift must be one of
    /// the plant's shifts and the wheel cannot be cast after the day it was found. Null when the entry is acceptable.
    /// R83 follow-up (Astra R83 L1): the casting shift is one IN FORCE on the casting date: an active shift, or a retired one (A/B/C)
    /// only for a casting date before the S1/S2 cutover. (Fable L10): the casting date is at most
    /// <see cref="RegisterOptions.CastingDateMaxAgeDays"/> days before the day the reject was found. A record keeps the casting date
    /// and shift it already had (<paramref name="before"/>, unchanged), so older bookings can still be corrected.</summary>
    private IReadOnlyList<string> ActionsAt(Station station) =>
        _options.Maker != null && !Stages.Detection.Contains(station.Stage) ? station.Kinds.Where(k => k != RegisterKinds.Rework).ToList() :
        _options.ConfirmedRules && IsDownstream(station) ? station.Kinds.Where(k => k != RegisterKinds.Production).ToList() :
        _options.StageTraceability && IsDownstream(station) && station.Machines.Count > 0 && !station.Kinds.Contains(RegisterKinds.Production)
            ? [.. station.Kinds, RegisterKinds.Production] : station.Kinds;

    private static bool IsDownstream(Station station) =>
        station.Stage is Stages.PostOps or Stages.PreTreatment or Stages.Final;

    private static DateTime? Earliest(DateTime? a, DateTime? b) => a is DateTime x && b is DateTime y ? (x < y ? x : y) : a ?? b;

    private async Task<(string Code, string Message, string[] Args)?> CheckCastingAsync(Station station, string kind, RegisterPayload p, DateOnly productionDate, string shiftCode, RegisterPayload? before = null, bool queued = false, bool rebook = false, DateTime? writtenAt = null)
    {
        bool makerRework = kind == RegisterKinds.Rework && _options.Maker != null;
        if (makerRework && !rebook && MakerFlow.LegacyNote(kind, p, before)) return null;
        if (_options.Maker?.Check(_options, station.Stage, kind, p, productionDate, rebook ? null : before, writtenAt ?? Now) is string issue)
            return ("maker_workflow", issue, []);
        if (kind != RegisterKinds.Production && (p.GrossMachining != null || _options.Maker == null && p.CastingCell != null))
            return ("production_stage", "Check the production station and cavity.", []);
        if (kind == RegisterKinds.Production)
        {
            if (ProductionRules.Check(_options, station.Stage, p, before) is { } problem)
                return ("production_stage", problem, []);
            // A profile change must never turn PO/PT/FI output into casting production.
            var downstream = IsDownstream(station) && (_options.StageTraceability || before?.ProductionStage != null);
            if (p.ProductionStage != (downstream ? station.Stage : null) ||
                (_options.StageTraceability && station.Stage != Stages.Gdc && (p.DieId != null || p.CavityUnreadable == true)))
                return ("production_stage", "Check the production station and cavity.", []);
        }
        if (kind != RegisterKinds.Rejection && (p.DetectionShift != null || p.DeviceCapturedAt != null || p.DetectionSource != null))
            return ("detection_time", "Only a rejection carries a detection time.", []);
        if (kind == RegisterKinds.Rejection)
        {
            if (before != null && (p.DetectedLocal != before.DetectedLocal || p.DeviceCapturedAt != before.DeviceCapturedAt ||
                p.DetectionSource != before.DetectionSource || p.DetectionShift != before.DetectionShift))
                return ("detection_locked", "Keep the original detection time when correcting a booking.", []);
            if (before == null && _options.AutomaticDetection && string.IsNullOrWhiteSpace(p.DetectedLocal))
                return ("detection_time", "Choose a detection time in this shift, no later than now.", []);
        }
        if (_options.StageTraceability && kind == RegisterKinds.Rejection)
        {
            if (RegisterValidation.TraceError(p, before) is { } problem) return ("trace_required", problem, []);
        }
        if (p.DetectedLocal is { } detected)
        {
            var schedule = _calendar is null ? null : await _calendar.GetAsync();
            var valid = false;
            if (kind == RegisterKinds.Rejection && schedule != null && (!_options.StageTraceability || schedule.IsCurrentFor(productionDate)) && schedule.HasWindow(shiftCode, productionDate)
                && DateTime.TryParseExact(detected, "yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var local) && local.Year is >= 1900 and <= 9998)
            {
                var window = schedule.ShiftWindow(productionDate, shiftCode);
                var instant = schedule.ToUtc(local);
                // Booking attribution can change on rebook. Detection stays on the original
                // wheel and cannot move with that attribution, even on subsequent corrections.
                var found = schedule.Resolve(instant);
                if (p.CastingDate > found.ProductionDate)
                    return ("casting_after_detection", "The casting date is after the day the reject was found.", []);
                if (p.CastingDate == found.ProductionDate && p.CastingShift is { } casting &&
                    (!schedule.HasWindow(casting, found.ProductionDate) || schedule.ShiftWindow(found.ProductionDate, casting).FromUtc > instant))
                    return ("casting_window", "Choose a casting shift that had started by the detection time.", []);
                valid = before != null || instant >= window.FromUtc && instant < window.ToUtc && instant <= Now;
                if (before == null && _options.AutomaticDetection && valid &&
                    (p.DetectionShift != found.ShiftCode || productionDate != found.ProductionDate || shiftCode != found.ShiftCode))
                    return ("detection_capture", "Check the tablet clock and start the current shift before saving.", []);
                // Absolute capture and the plant-local minute must agree, including overnight.
                // An offline receipt can arrive much later. It cannot attest to device authenticity.
                var confirmedHold = _options.ConfirmedRules && Tag(p) != "";
                if (valid && before==null && queued && !confirmedHold && DateTimeOffset.TryParseExact(p.DeviceCapturedAt,
                    "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal,out var originalStamp) && originalStamp.UtcDateTime<Now.AddDays(-2))
                    return ("offline_expired",OfflineExpired,[]);
                if (valid && before == null && (_options.AutomaticDetection || p.DeviceCapturedAt != null || p.DetectionSource != null) &&
                    (p.DetectionSource != (confirmedHold ? "hold" : "tablet") || !DateTimeOffset.TryParseExact(p.DeviceCapturedAt, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
                         System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var stamp) ||
                     stamp.UtcDateTime < instant || stamp.UtcDateTime >= instant.AddMinutes(1) || stamp.UtcDateTime > Now.AddMinutes(2) ||
                     !confirmedHold && stamp.UtcDateTime < (queued ? Now.AddDays(-2) : Now.AddMinutes(-5))))
                    return ("detection_capture", "Check the tablet clock and start the current shift before saving.", []);
            }
            if (!valid) return ("detection_time", "Choose a detection time in this shift, no later than now.", []);
        }

        if (kind != RegisterKinds.Rejection && !makerRework) return null;
        if (makerRework && p.CastingDate == productionDate && p.CastingShift is { } castShift && _calendar != null)
        {
            var calendar = await _calendar.GetAsync();
            if (calendar.HasWindow(castShift, productionDate) && calendar.HasWindow(shiftCode, productionDate) &&
                calendar.ShiftWindow(productionDate, castShift).Item1 > calendar.ShiftWindow(productionDate, shiftCode).Item1)
                return ("casting_after_detection", "The casting date is after the day the reject was found.", []);
        }
        // A rebook changes the destination. Check its schedule and age even for an unchanged cast.
        var kept = !rebook && before is not null && before.CastingDate == p.CastingDate && before.CastingShift == p.CastingShift;
        // R83: an MR or CRAM reject at the Machine Shop may carry the casting date (required there by PunchRules under the plant
        // workflow); it can never be after the day the reject was found. No casting shift is booked at the Machine Shop.
        if (!_options.StageTraceability && station.Stage == Stages.Machining)
        {
            if (p.CastingDate is DateOnly mcd && mcd > productionDate) return ("casting_after_detection", "The casting date is after the day the reject was found.", []);
            return kept ? null : CastingTooOld(p.CastingDate, productionDate);
        }
        if (!_options.StageTraceability && station.Stage is not (Stages.PreTreatment or Stages.Final)) return null;
        if (_options.TwoLevel && !(_options.StageTraceability && kept) && (p.CastingDate is null || string.IsNullOrWhiteSpace(p.CastingShift)))
            return ("casting_required", "Give the casting date and shift of the wheel.", []);
        if (p.CastingShift is { } cs)
        {
            var def = (await _master.GetShiftDefinitionsAsync()).FirstOrDefault(x => x.ShiftCode == cs);
            if (def is null) return ("casting_shift_unknown", "Choose the casting shift from the plant's shifts.", []);
            // R84 (Astra R83 follow-up M3): the casting date decides the schedule, in both directions. Before the cutover only the shifts
            // of the schedule in force then (A/B/C, or Register:CastingShiftsBeforeCutover); on or after it only the shifts in force
            // now. R83 refused a retired shift after the cutover but accepted S1 on a casting date before it. An older record keeps its
            // recorded date and shift when they are unchanged.
            if (!kept)
            {
                var sched = await CastingScheduleAsync();
                var inForce = sched.Cutover is DateOnly until && p.CastingDate is DateOnly castOn && castOn < until ? sched.Before.Contains(cs) : def.IsActive;
                if (!inForce) return ("casting_shift_not_in_force", $"Shift {cs} was not worked on the casting date. Choose the casting shift from the shifts in force that day.", [cs]);
            }
        }
        if (p.CastingDate is DateOnly cd && cd > productionDate) return ("casting_after_detection", "The casting date is after the day the reject was found.", []);
        return kept ? null : CastingTooOld(p.CastingDate, productionDate);
    }

    private (string Code, string Message, string[] Args)? CastingTooOld(DateOnly? castingDate, DateOnly productionDate) =>
        _options.CastingDateMaxAgeDays is int days && castingDate is DateOnly cd && cd < productionDate.AddDays(-days)
            ? ("casting_too_old", $"The casting date is more than {days} days before the day the reject was found. Check the date.", [days.ToString(System.Globalization.CultureInfo.InvariantCulture)])
            : null;

    /// <summary>The machines in service at this station during the day, or the one shift (see <see cref="StationMachines"/>).</summary>
    public async Task<IReadOnlyList<int>> StationRosterAsync(Station station, DateOnly date, string? shift = null)
    {
        var (from, to) = await WindowAsync(date, shift);
        var all = await StationsDuringAsync(from, to);
        var effective = all.FirstOrDefault(x => x.Code == station.Code) ?? station;
        if (_options.StageTraceability && IsDownstream(effective) && effective.Machines.Count == 0) return [];
        return StationMachines.AtStation(effective, all, await RosterAsync(station.ShopId, date, shift));
    }

    /// <summary>The shop's machines in service in the day (or shift) that are expected to have a production count each shift.</summary>
    public async Task<IReadOnlyList<int>> ProducingRosterAsync(int shopId, DateOnly date, string? shift = null)
    {
        var (from, to) = await WindowAsync(date, shift);
        return StationMachines.Producing(shopId, (await StationsDuringAsync(from, to)).Select(st=>st with { Kinds=ActionsAt(st) }).ToList(), await RosterAsync(shopId, date, shift));
    }

    /// <summary>B3 (Astra H8): one production count per machine, shift and die. True when another live production entry of this
    /// shop-shift already counts the machine (for the same model and die, or either count is a zero). The entry itself and the
    /// entry an amendment replaces are left out. Called inside the shift lock, so two entries cannot both pass.
    /// R64 (Astra R63 H4): the figure that stands for each original count is resolved through its WHOLE chain, as the posted
    /// figures resolve it (PostedView, InForceAsync): of every amendment and reversal approved below it, at any depth, the one
    /// approved last is in force. R63 looked at the original's direct amendments only, so 42 → approved reversal → approved
    /// amendment of that reversal (restoring 42) read as reversed, and the machine-shift could be booked a second time. A count
    /// still pending (never approved) keeps standing for its machine as punched. The chain the entry itself belongs to (an
    /// amendment of any row of it) is left out: it is the figure being changed, not another count.</summary>
    // Advisory only. Submit and approval still check again under their existing locks.
    public Task<bool> CountRecordedAsync(int shopId, ProductionSignal reading) =>
        ProductionClashAsync(shopId, reading.Day, reading.Shift, new RegisterPayload {
            MachineId = reading.MachineId, ModelId = reading.ModelId, DieId = reading.DieId,
            CastingCell = reading.Cell, Produced = reading.Actual
        }, Guid.Empty, null);

    private async Task<bool> ProductionClashAsync(int shopId, DateOnly date, string shift, RegisterPayload p, Guid self, Guid? replaces)
    {
        if (p.MachineId is not int pm) return false;
        var all = await _store.ListAsync(new RegisterQuery([shopId], date, date, shift, null, null, 0));
        foreach (var x in all)
        {
            if (x.Kind != RegisterKinds.Production || x.AmendsSubmissionId is not null || x.SubmissionId == self || x.SubmissionId == replaces || x.Status == SubmissionStatus.Voided) continue;
            var (inForce, own) = await InForceAsync(x, self);
            if (own.Contains(self) || (replaces is Guid rp && own.Contains(rp))) continue;
            if (inForce is not { } cur) continue;   // removed by the reversal approved last
            if (cur.MachineId == pm && (cur.Produced == 0 || p.Produced == 0 || (cur.ModelId == p.ModelId && cur.DieId == p.DieId &&
                (cur.CastingCell == null || p.CastingCell == null || cur.CastingCell == p.CastingCell)))) return true;
        }
        return false;
    }
    private const string ApprovalClashMessage = "This machine's production for this shift (and die) was recorded again after this amendment was made. Approving it would count the production twice. Nothing was approved: return the amendment, or amend the entry recorded since.";
    private const string ClashMessage = "This machine's production for this shift (and die) is already recorded. Correct that entry (or ask the Quality Manager to amend it) instead of punching it again.";

    public async Task<ServiceResult<IReadOnlyList<Station>>> MyStationsAsync(CurrentUser u)
    {
        var all = (await _store.GetStationsAsync()).Where(s => s.IsActive).ToList();
        if (RoleOf(u) != RegisterRoles.Operator) return Fail<IReadOnlyList<Station>>(ErrorKind.Forbidden, "not_operator", "Only operators punch at a station.");
        var mine = await _store.GetUserStationsAsync(u.Id); var shops = await _master.GetUserShopIdsAsync(u.Id);
        return ServiceResult<IReadOnlyList<Station>>.Ok(all.Where(s => mine.Contains(s.Code) && shops.Contains(s.ShopId)).ToList());
    }

    /// <summary>R58 (Astra R57 M3): the machines a booking at this station on that day and shift may name, by the same historical rule the
    /// server checks a booking with (the shop's roster in that shift and the station's machine map then). A rebook or a backdated
    /// booking chooses from these, not from today's roster. Operators: their assigned stations; reviewers: the shops they read.</summary>
    public async Task<ServiceResult<IReadOnlyList<MachineRef>>> StationMachinesAsync(CurrentUser u, string code, DateOnly date, string shift)
    {
        var role = RoleOf(u);
        if (role == RegisterRoles.None) return Fail<IReadOnlyList<MachineRef>>(ErrorKind.Forbidden, "no_register_role", "Your account has no register role.");
        var station = (await _store.GetStationsAsync()).FirstOrDefault(x => x.Code == code && x.IsActive);
        if (station is null) return Fail<IReadOnlyList<MachineRef>>(ErrorKind.NotFound, "station_not_found", "Station not found.");
        if (role == RegisterRoles.Operator ? !(await MyStationsAsync(u)).Value!.Any(x => x.Code == code) : await ReadableShopsAsync(u) is { } shops && !shops.Contains(station.ShopId))
            return Fail<IReadOnlyList<MachineRef>>(ErrorKind.Forbidden, "station_not_assigned", "You are not assigned to this station.");
        if (!(await _master.GetShiftDefinitionsAsync()).Any(x => x.ShiftCode == shift)) return Fail<IReadOnlyList<MachineRef>>(ErrorKind.Validation, "shift_unknown", "Unknown shift.");
        var roster = (await StationRosterAsync(station, date, shift)).ToHashSet();
        var machines = await _master.GetMachinesAsync(station.ShopId, null, null);
        return ServiceResult<IReadOnlyList<MachineRef>>.Ok(machines.Where(m => roster.Contains(m.Id)).OrderBy(m => m.MachineCode, StringComparer.Ordinal)
            .Select(m => new MachineRef(m.Id, m.MachineCode, m.MachineName)).ToList());
    }

    /// <summary>The punch lists: for an operator, each assigned station's own options (its DPR sheet's defect columns); for
    /// reviewers and management, every stage's (to read entries). The administrator has no register role.</summary>
    private IReadOnlyList<DefectOption> OptionsFor(Station station, IReadOnlyList<DefectOption> all)
    {
        if (_options.Maker == null || !station.Kinds.Contains(RegisterKinds.Rework)) return all;
        return all.Where(d => d.Category is not ("ReworkOperation" or "ReworkCause"))
            .Concat(_options.Maker.Options(_options, station.Stage)).ToList();
    }

    public async Task<ServiceResult<IReadOnlyDictionary<string, IReadOnlyList<DefectOption>>>> CatalogueAsync(CurrentUser u)
    {
        var role = RoleOf(u);
        if (role == RegisterRoles.None) return Fail<IReadOnlyDictionary<string, IReadOnlyList<DefectOption>>>(ErrorKind.Forbidden, "no_register_role", "Your account has no register role.");
        var all = await _store.GetDefectsAsync();
        var stations = role == RegisterRoles.Operator ? (await MyStationsAsync(u)).Value! : (await _store.GetStationsAsync()).Where(s => s.IsActive).ToList();
        return ServiceResult<IReadOnlyDictionary<string, IReadOnlyList<DefectOption>>>.Ok(stations.ToDictionary(s => s.Code, s => RegisterCatalogue.ForStation(OptionsFor(s, all), s, _options.Points)));
    }

    /// <summary>The model and die master, for every register role (the operator chooses from it).</summary>
    public async Task<ServiceResult<IReadOnlyList<ModelInfo>>> ModelsAsync(CurrentUser u) =>
        RoleOf(u) == RegisterRoles.None && u.Role != RoleNames.Administrator
            ? Fail<IReadOnlyList<ModelInfo>>(ErrorKind.Forbidden, "no_register_role", "Your account has no register role.")
            : ServiceResult<IReadOnlyList<ModelInfo>>.Ok(await _store.GetModelsAsync());

    /// <summary>Administrator: load models and dies (e.g. from the die-wise workbook). Adds only what is missing.</summary>
    public async Task<ServiceResult<(int Models, int Dies)>> AddDiesAsync(CurrentUser u, IReadOnlyList<DieMasterRow> rows)
    {
        if (u.Role != RoleNames.Administrator) return Fail<(int, int)>(ErrorKind.Forbidden, "admin_only", "Only the administrator maintains the model master.");
        if (rows.Count is 0 or > 5000) return Fail<(int, int)>(ErrorKind.Validation, "rows_invalid", "Send between 1 and 5000 model/cavity rows.");
        var clean = new List<DieMasterRow>();
        if (rows.Any(row => row is null)) return Fail<(int, int)>(ErrorKind.Validation, "rows_invalid", "A row of the list is empty.");
        foreach (var row in rows)
        {
            var model = System.Text.RegularExpressions.Regex.Replace(row.Model ?? "", @"\s+", " ").Trim();
            var cavity = (row.Cavity ?? "").Trim().ToUpperInvariant();
            if (model.Length is 0 or > 100) return Fail<(int, int)>(ErrorKind.Validation, "model_invalid", "A model name is blank or longer than 100 characters.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(cavity, "^[A-Z0-9-]{1,10}$")) return Fail<(int, int)>(ErrorKind.Validation, "cavity_invalid", $"Cavity \"{cavity}\" of {model} is not a cavity number (e.g. S1).");
            clean.Add(new DieMasterRow(model, cavity));
        }
        var dup = clean.GroupBy(x => (x.Model.ToUpperInvariant(), x.Cavity)).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null) return Fail<(int, int)>(ErrorKind.Validation, "duplicate_die", $"{dup.First().Model} {dup.First().Cavity} is listed twice.");
        return ServiceResult<(int, int)>.Ok(await _store.AddDiesAsync(clean, u.Id, Now));
    }

    public const string LeakRetest = "This wheel already failed the leak test. A leak-test reject is never tested again: keep it aside as a reject.";
    /// <summary>R59 revised (plant rule, 7 Dec): a leak test of a wheel that already failed is refused under the plant workflow. The
    /// entry being corrected (and the attempts a correction replaces) are not "earlier"; a correction that keeps the wheel number of
    /// an older record (<paramref name="before"/>) is kept, so records made before the rule stay correctable.</summary>
    private async Task<string?> LeakRetestAsync(string kind, RegisterPayload p, Guid? self, RegisterPayload? before = null, Guid? attempt = null, IReadOnlySet<Guid>? own = null)
    {
        if (!_options.LeakNoRetest || kind != RegisterKinds.LeakTest || string.IsNullOrWhiteSpace(p.WheelId)) return null;
        if (before is not null && string.Equals(before.WheelId?.Trim(), p.WheelId.Trim(), StringComparison.OrdinalIgnoreCase)) return null;
        return (await _store.LeakFailuresAsync(p.WheelId)).Any(f => f.Id != self && f.Id != attempt && !(own?.Contains(f.Id) ?? false)) ? LeakRetest : null;
    }

    /// <summary>R63 (Astra R62 H4): the booking an amendment is made to, AS IT STANDS: up the amendment chain to the original, then its
    /// approved amendments in the order they were approved (the last one in force; an approved reversal removes the booking: null),
    /// leaving out <paramref name="exclude"/> (the amendment being checked). <c>Own</c>: every row of that booking's chain (its own
    /// history, which is never an "earlier test" of the amendment). R62 compared the amendment with the payload first submitted on the
    /// row it named, so A, amended to B, then failed independently on A, could be "amended back" to a PASS on A as an unchanged wheel.</summary>
    /// <summary>R64 (Astra R63 M4): the approved amendment in force for the original booking <paramref name="root"/> (the posted figures'
    /// rule: of everything approved below it, the one approved last), or null when the booking stands as booked (or the last one
    /// approved is a reversal: then no result is taken at all).</summary>
    private async Task<EffectiveBooking?> EffectiveOfAsync(Submission root)
    {
        Submission? last = null;
        foreach (var a in (await _store.ChainAsync(root.SubmissionId)).Where(c => c.SubmissionId != root.SubmissionId && c.AmendsSubmissionId is not null
                     && c.Status == SubmissionStatus.Approved && c.ApprovedAt is not null).OrderBy(c => c.ApprovedAt).ThenBy(c => c.ApprovalSeq))
            last = a;
        return last is null || last.IsReversal ? null : new EffectiveBooking(last.SubmissionId, last.ApprovedVersion ?? last.CurrentVersion, last.ApprovedPayload ?? last.Current, AuthorsOf(last));
    }

    private static IReadOnlyList<int> AuthorsOf(Submission x) => x.Versions.Select(v => v.SubmittedBy).Append(x.CreatedBy).Distinct().Order().ToList();

    /// <summary>R66 (Astra R65 H1, M6): what a stored rework result is established to have been recorded against. <c>Known</c> false:
    /// it cannot be established (Binding unknown: the HOD reconciles it against the review list), and it is never presented as a
    /// result for any booking. <c>Amendment</c>: the approved amendment it was recorded against (null: the rework booking itself).
    /// R67 (Astra R66 L1): <c>Reason</c>: why it cannot be established (<see cref="BindingReasons"/>), so the HOD is told only what the
    /// server knows.</summary>
    internal sealed record ResultBinding(bool Known, Guid? Id, int? Version, EffectiveBooking? Amendment, bool Stored, string? Reason = null)
    {
        public static ResultBinding Unknown(string reason) => new(false, null, null, null, false, reason);
        public string Kind => !Known ? "unknown" : Amendment is null ? "booking" : "amendment";
    }

    /// <summary>R65 (Astra R64 H4): the booking a stored rework result was recorded against, as the receipt shows it.
    /// R66 (Astra R65 M6): a stored binding must be the rework booking itself at the result's own version, or an amendment (not a
    /// reversal) in THIS booking's own amendment history at a version it recorded; anything else is Binding unknown.
    /// R67 (Astra R66 H4): and it must be the work IN FORCE WHEN THE RESULT WAS RECORDED, established from the recorded order (each
    /// decision's identity, <see cref="SubmissionDecision.Seq"/>, which a clock cannot reorder): of the approvals of this booking's
    /// amendments and reversals recorded before the result, the last one (none: the booking as booked). An amendment approved after
    /// the result was never what the inspector saw, whatever it is now. The recorded order must agree with the recorded times (an
    /// approval recorded before the result is not stamped after it, nor one recorded after it stamped before it) and must pick the
    /// same last approval as the posted figures' rule (time, then order); when it does not, or an order is missing, the binding is
    /// unknown ("order_unclear"). A result recorded before db/25 kept the binding (no stored binding) is the booking as booked only
    /// when no amendment or reversal of it was approved before it in that order.</summary>
    private async Task<ResultBinding> BindingOfAsync(Submission root, SubmissionDecision done, IReadOnlyList<Submission>? known = null)
    {
        var chain = known ?? await _store.ChainAsync(root.SubmissionId);   // R78: a review read passes the chain it read in one batch
        return BindResult(root, done, chain);
    }

    internal static ResultBinding BindResult(Submission root, SubmissionDecision done, IReadOnlyList<Submission> chain)
    {
        Submission? stored = null;
        if (done.EffectiveId is Guid eid)
        {
            if (done.EffectiveVersion is not int ev) return ResultBinding.Unknown(BindingReasons.OutsideHistory);
            if (eid == root.SubmissionId) { if (ev != done.VersionNo) return ResultBinding.Unknown(BindingReasons.OutsideHistory); }
            else
            {
                stored = chain.FirstOrDefault(c => c.SubmissionId == eid);
                if (stored is null || stored.AmendsSubmissionId is null || stored.IsReversal || stored.Versions.All(x => x.VersionNo != ev))
                    return ResultBinding.Unknown(BindingReasons.OutsideHistory);
            }
        }
        else if (done.EffectiveVersion is not null) return ResultBinding.Unknown(BindingReasons.OutsideHistory);

        var approvals = chain.Where(c => c.SubmissionId != root.SubmissionId && c.AmendsSubmissionId is not null && c.Status == SubmissionStatus.Approved && c.ApprovedAt is not null).ToList();
        if (done.Seq <= 0 || approvals.Any(a => a.ApprovalSeq <= 0)
            || approvals.Any(a => (a.ApprovalSeq < done.Seq && a.ApprovedAt > done.DecidedAt) || (a.ApprovalSeq > done.Seq && a.ApprovedAt < done.DecidedAt)))
            return ResultBinding.Unknown(BindingReasons.OrderUnclear);
        var before = approvals.Where(a => a.ApprovalSeq < done.Seq).ToList();
        var inForce = before.MaxBy(a => a.ApprovalSeq);
        if (inForce?.SubmissionId != before.OrderBy(a => a.ApprovedAt).ThenBy(a => a.ApprovalSeq).LastOrDefault()?.SubmissionId)
            return ResultBinding.Unknown(BindingReasons.OrderUnclear);

        if (done.EffectiveId is null)
            return before.Count > 0 ? ResultBinding.Unknown(BindingReasons.BeforeBinding) : new(true, root.SubmissionId, done.VersionNo, null, false);
        if (inForce is { IsReversal: true }) return ResultBinding.Unknown(BindingReasons.NotInForce);
        if (inForce is null)
            return done.EffectiveId == root.SubmissionId ? new(true, root.SubmissionId, done.VersionNo, null, true) : ResultBinding.Unknown(BindingReasons.NotInForce);
        var inForceVersion = inForce.ApprovedVersion ?? inForce.CurrentVersion;
        if (done.EffectiveId != inForce.SubmissionId || done.EffectiveVersion != inForceVersion) return ResultBinding.Unknown(BindingReasons.NotInForce);
        var payload = stored!.Versions.First(x => x.VersionNo == inForceVersion).Payload;
        return new(true, inForce.SubmissionId, inForceVersion, new EffectiveBooking(inForce.SubmissionId, inForceVersion, payload, AuthorsOf(inForce)), true);
    }

    /// <summary>R64 (Astra R63 M4): the original booking at the top of an amendment chain.</summary>
    public async Task<string?> MachineCodeForHoldAsync(int? id) =>
        id is int n ? (await _master.GetMachineAsync(n))?.MachineCode : null;

    /// <summary>R124: <see cref="MachineCodeForHoldAsync"/> of many machines, each read once.</summary>
    public async Task<IReadOnlyDictionary<int, string?>> MachineCodesForHoldAsync(IEnumerable<int> ids)
    {
        var codes = new Dictionary<int, string?>();
        foreach (var id in ids.Distinct()) codes[id] = await MachineCodeForHoldAsync(id);
        return codes;
    }

    public async Task<bool> IssuePlaceValidAsync(StationContext st, DateOnly date, string shift, string? machine)
    {
        var cal = _calendar is null ? null : await _calendar.GetAsync();
        if (cal is null || !cal.IsCurrentFor(date) || !cal.HasWindow(shift, date)) return false;
        if (machine is null) return true;
        var (from, to) = WindowIn(cal, date, shift);
        var stations = await StationsDuringAsync(from, to);
        var station = stations.FirstOrDefault(x => x.Code == st.Code && x.ShopId == st.ShopId);
        if (station is null || (_options.StageTraceability && IsDownstream(station) && station.Machines.Count == 0)) return false;
        var roster = StationMachines.AtStation(station, stations, await RosterDuringAsync(st.ShopId, from, to));
        return (await _master.GetMachinesAsync(st.ShopId, null, null)).Any(m => m.MachineCode == machine && roster.Contains(m.Id));
    }

    private async Task<Submission> RootOfAsync(Submission s)
    {
        var root = s;
        var seen = new HashSet<Guid> { root.SubmissionId };
        while (root.AmendsSubmissionId is Guid up && seen.Add(up) && await _store.GetAsync(up) is { } parent) root = parent;
        return root;
    }
    public static string HoldKey(Guid id) => "qr-register-hold:" + id.ToString("N");
    private const string HoldMismatch = "Check the HOLD tag and confirmed cavity with the Section Incharge. Only one matching booking is allowed.";
    private static string Tag(RegisterPayload payload) => payload.HoldTag?.Trim().ToUpperInvariant() ?? "";

    // Keep the root as the reservation, including when a correction is outstanding.
    // The HOLD lock serializes new owners with closure, including synthetic release.
    public async Task<bool> UniqueHoldOwnerAsync(int shop, DateOnly day, string shift, string tag, Guid? owner, bool closing)
    {
        var rows = await _store.HoldFamiliesAsync(shop, day, [tag]);
        var key = tag.Trim().ToUpperInvariant();
        bool Tagged(Submission booking) => booking.Versions.Any(v => Tag(v.Payload) == key);
        foreach (var row in rows.Where(x => x.Kind == RegisterKinds.Rejection && x.Status != SubmissionStatus.Voided))
        {
            if (!Tagged(row) && row.AmendsSubmissionId == null) continue;
            var root = await RootOfAsync(row);
            if (!Tagged(root) && !Tagged(row)) continue;
            // An earlier closed use of this tag is permanently bound to its own root.
            if (root.SubmissionId != owner && (await _store.FindHoldAsync(shop, key, root.SubmissionId))?.BookingId == root.SubmissionId)
                continue;
            if (root.SubmissionId != owner || closing && row.Status != SubmissionStatus.Approved) return false;
        }
        return true;
    }

    private async Task<bool> HoldAllowedAsync(int shop, string station, DateOnly day, string shift,
        RegisterPayload payload, Submission? existing, bool reserve, bool reversal)
    {
        if (!_options.StageTraceability) return true;
        var tag = Tag(payload);
        var root = existing == null ? null : await RootOfAsync(existing);
        var original = root == null ? tag : Tag(root.Versions.Single(v => v.VersionNo == 1).Payload);
        if (reversal) tag = original;
        if (tag != original) return false;
        if (tag.Length == 0) return true;
        var h = await _store.FindHoldAsync(shop, tag, root?.SubmissionId);
        if (h == null) return false;
        if (reserve)
        {
            await _store.HoldKeyAsync(HoldKey(h.Id));
            var fresh = await _store.FindHoldAsync(shop, tag, root?.SubmissionId);
            if (fresh == null || fresh.Id != h.Id) return false;
            h = fresh;
        }
        if (_options.ConfirmedRules && root == null)
        {
            if (h.Resolved is not DateTime confirmed || payload.DetectionSource != "hold" ||
                payload.DeviceCapturedAt != ProductionRules.UtcStamp(confirmed) ||
                !ProductionRules.HoldWindow(h.Created, Now, h.Day, day)) return false;
        }
        if (root == null && _options.HoldBookingDays is int limit && day.DayNumber - h.Day.DayNumber > limit) return false;
        if (h.Resolved == null || h.Cavity == null || h.Tag.ToUpperInvariant() != tag ||
            h.Station != station || day < h.Day || (!_options.ConfirmedRules && day == h.Day && h.Shift != shift) || root?.CreatedAt < h.Resolved) return false;
        if (!reversal && (payload.Quantity != 1 || payload.ModelId != h.ModelId ||
            h.Machine != null && await MachineCodeForHoldAsync(payload.MachineId) != h.Machine ||
            !(await _store.GetModelsAsync()).Any(m => m.Id == h.ModelId &&
                m.Dies.Any(d => d.Id == payload.DieId && d.CavityNo == h.Cavity)))) return false;
        // A closed issue belongs permanently to its root, even after tag reuse.
        if (h.BookingId.HasValue) return h.BookingId == root?.SubmissionId;
        return await UniqueHoldOwnerAsync(shop, h.Day, h.Shift, tag, root?.SubmissionId, false);
    }

    public static string GroupKey(Guid groupId) => "qr-register-group:" + groupId.ToString("D");
    public static string ChainKey(Guid rootId) => "qr-register-chain:" + rootId.ToString("N");

    private async Task<(RegisterPayload? InForce, IReadOnlySet<Guid> Own)> InForceAsync(Submission target, Guid? exclude)
    {
        var root = target;
        var seen = new HashSet<Guid> { root.SubmissionId };
        while (root.AmendsSubmissionId is Guid up && seen.Add(up) && await _store.GetAsync(up) is { } parent) root = parent;
        var chain = await _store.ChainAsync(root.SubmissionId);
        var own = chain.Select(c => c.SubmissionId).Append(root.SubmissionId).Append(target.SubmissionId).ToHashSet();
        var inForce = root.ApprovedPayload ?? root.Current;
        foreach (var a in chain.Where(c => c.SubmissionId != root.SubmissionId && c.SubmissionId != exclude && c.AmendsSubmissionId is not null
                     && c.Status == SubmissionStatus.Approved && c.ApprovedAt is not null).OrderBy(c => c.ApprovedAt).ThenBy(c => c.ApprovalSeq))
            inForce = a.IsReversal ? null : a.ApprovedPayload ?? a.Current;
        return (inForce, own);
    }

    /// <summary>R75 (Astra R74 H1): the booking a welding amendment (or a correction of one) is judged against: the booking in force
    /// for <paramref name="target"/>'s chain, leaving out <paramref name="exclude"/> (the amendment itself).</summary>
    /// <remarks>R129: a change that restores a CANCELLED rejection is judged against what the booking last said, as every other change of it is.
    /// Judged as a new detection it was refused five minutes after the wheel was found, so a mistaken cancellation could never be put right.</remarks>
    private async Task<RegisterPayload?> WeldBaseAsync(Submission target, Guid? exclude)
    {
        var now = (await InForceAsync(target, exclude)).InForce;
        if (now is not null || target.Kind != RegisterKinds.Rejection) return now;
        var root = await RootOfAsync(target);
        var last = (await _store.ChainAsync(root.SubmissionId)).Where(c => c.SubmissionId != root.SubmissionId && c.SubmissionId != exclude && !c.IsReversal && c.Status == SubmissionStatus.Approved && c.ApprovedAt is not null)
            .OrderBy(c => c.ApprovedAt).ThenBy(c => c.ApprovalSeq).LastOrDefault() ?? root;
        return last.ApprovedPayload ?? last.Current;
    }

    /// <summary>R60 (Astra R59 H6): the no-retest check again INSIDE the write's transaction, after the wheel's own lock
    /// ('qr-register-wheel:&lt;number&gt;', trimmed, upper case): two leak tests of one wheel from any shift or station are written one
    /// after the other, so a FAIL being stored is always seen by the test that follows it.</summary>
    private async Task<string?> LeakRetestLockedAsync(string kind, RegisterPayload p, Guid? self, RegisterPayload? before = null, Guid? attempt = null, IReadOnlySet<Guid>? own = null)
    {
        if (!_options.LeakNoRetest || kind != RegisterKinds.LeakTest || string.IsNullOrWhiteSpace(p.WheelId)) return null;
        var wheel = p.WheelId.Trim().ToUpperInvariant();
        if (wheel.Length > 180) wheel = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(wheel)));
        if (_hook?.BeforeWheelLock is { } waiting) await waiting();
        await _store.HoldKeyAsync("qr-register-wheel:" + wheel);
        return await LeakRetestAsync(kind, p, self, before, attempt, own);
    }

    public async Task<ServiceResult<SubmitResult>> SubmitAsync(CurrentUser u, SubmitRequest r)
    {
        await BindAllocationClockAsync();
        // B7 (Astra H7): the register switch and the trial list are enforced here as well as on every register endpoint
        if (_options.Refusal(u) is { } off) return Fail<SubmitResult>(ErrorKind.Forbidden, off.Code, off.Message);
        if (r.SubmissionId == Guid.Empty) return Fail<SubmitResult>(ErrorKind.Validation, "submission_id_required", "The submission id is missing.");
        // B10 (Astra M4): an amendment is never also a tablet correction; refused before anything is answered or written
        if (r.AmendsSubmissionId is not null && (r.ReplacesSubmissionId is not null || r.ReplacesAttemptId is not null))
            return Fail<SubmitResult>(ErrorKind.Validation, "replaces_invalid", AmendIsNotCorrection);
        if (r.IsReversal && r.AmendsSubmissionId is null)
            return Fail<SubmitResult>(ErrorKind.Validation, "reversal_target_required", "Choose the approved entry to cancel.");
        // B10 (Astra M1): the earlier attempt of a correction is named only with the original entry it corrects, and differs from both
        if (r.ReplacesAttemptId is { } att && (r.ReplacesSubmissionId is null || att == Guid.Empty || att == r.SubmissionId || att == r.ReplacesSubmissionId))
            return Fail<SubmitResult>(ErrorKind.Validation, "replaces_invalid", "A correction cannot replace itself.");
        var existing = await _store.GetAsync(r.SubmissionId);
        if (existing is not null) return await ReplayAsync(u, r, existing);
        if (_hook?.SubmitNotStored is { } overtaken) await overtaken();
        var answer = await SubmitNewAsync(u, r);
        // R127: the same entry can arrive twice at one moment (an answer that was slow, then a second try). The copy that comes second
        // met the rules against the first one, so a failed leak test was refused as a retest of its own wheel although it was stored.
        return answer.Error is not null && await _store.GetAsync(r.SubmissionId) is { } stored ? await ReplayAsync(u, r, stored) : answer;
    }

    /// <summary>R128: true while the shift's own start is still ahead by the server's clock. Nothing can have been made or found in it.
    /// Signing in for it early stays possible. A shift whose hours are not known is not judged.</summary>
    private async Task<bool> NotBegunAsync(DateOnly day, string shift)
    {
        if (_calendar is null || await _calendar.GetAsync() is not { } calendar || !calendar.HasWindow(shift, day)) return false;
        return calendar.ShiftWindow(day, shift).FromUtc > Now;
    }
    private const string ShiftNotBegun = "This shift has not started yet. Check the date and the shift.";

    /// <summary>Every rule for an entry this register does not hold yet.</summary>
    private async Task<ServiceResult<SubmitResult>> SubmitNewAsync(CurrentUser u, SubmitRequest r)
    {
        // The cancellation stores the effective approved facts. A retry must instead
        // match the maker's original envelope, even after approval or a lost insert race.
        var requested = r;
        var station = (await _store.GetStationsAsync()).FirstOrDefault(s => s.Code == r.StationCode && s.IsActive);
        if (station is null) return Fail<SubmitResult>(ErrorKind.NotFound, "station_not_found", "Station not found.");
        var role = RoleOf(u);
        // R112 (Sonnet review M-B): the save time of a rejection held on the tablet is trusted only when it falls in the entry's own
        // production day and shift and inside the stint it names, the same bounds D11 applies to a late entry.
        async Task<DateTime?> HeldAtAsync()
        {
            if (!_options.ConfirmedRules || r.AmendsSubmissionId != null || !ProductionRules.QueuedRejection(r) || _calendar is null) return null;
            var saved = r.SavedAtUtc!.Value.UtcDateTime;
            if (saved > Now) return null;
            var local = (await _calendar.GetAsync()).Resolve(saved);
            if (local.ProductionDate != r.ProductionDate || local.ShiftCode != r.ShiftCode) return null;
            var stint = (await _store.ListAttendanceAsync(u.Id, station.ShopId, r.ProductionDate, r.ShiftCode))
                .FirstOrDefault(a => a.Id == r.AttendanceId && a.StationCode == station.Code);
            return stint != null && saved >= stint.StartedAt && !(Earliest(stint.HandoverAt, stint.EndedAt) is DateTime stop && saved >= stop) ? saved : null;
        }
        var heldAt = await HeldAtAsync();
        // R112 (Sonnet review M-A): a held rejection meets the trial readiness check as it stood when it was saved.
        if (_options.SupervisedTrial && role == RegisterRoles.Operator && !await ReadyForTrialAsync(r.ProductionDate, heldAt))
            return Fail<SubmitResult>(ErrorKind.Unavailable, "trial_not_ready", TrialNotReady);
        var amendment = r.AmendsSubmissionId is not null;
        Submission? amendTarget = null;
        if (amendment)
        {
            if (role is not (RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Fail<SubmitResult>(ErrorKind.Forbidden, "amend_not_allowed", "Only a Quality Manager records an amendment.");
            var target = amendTarget = await _store.GetAsync(r.AmendsSubmissionId!.Value);
            if (target is null || target.Status != SubmissionStatus.Approved) return Fail<SubmitResult>(ErrorKind.Conflict, "amend_target_not_posted", "Only a posted (approved) entry can be amended or reversed.");
            if (!await MayReviewAsync(u, target.ShopId, target.ProductionDate, target.ShiftCode)) return Fail<SubmitResult>(ErrorKind.Forbidden, "shop_not_assigned", "This entry is outside your shops.");
            if (string.IsNullOrWhiteSpace(r.Reason)) return Fail<SubmitResult>(ErrorKind.Validation, "reason_required", "Give the reason for the amendment.");
            if (target.Kind != r.Kind || target.StationCode != r.StationCode || target.ProductionDate != r.ProductionDate || target.ShiftCode != r.ShiftCode)
                return Fail<SubmitResult>(ErrorKind.Validation, "amend_mismatch", "An amendment keeps the entry's action, station, day and shift.");
        }
        else
        {
            if (role != RegisterRoles.Operator) return Fail<SubmitResult>(ErrorKind.Forbidden, "not_operator", "Only operators punch entries.");
            // B9 (Astra H1): a tab still running an older register app is refused before anything is stored; its entry stays on the
            // tablet and is sent by the current app after a reload
            // B13 (Astra L1): exactly the current app: an older screen is out of date, and a version this server does not know (newer,
            // or not a register version at all) is refused too, so the server guarantees one protocol per release
            if (RegisterApp.Check(r.App) is { } bad) return Fail<SubmitResult>(ErrorKind.Conflict, bad.Code, bad.Older ? AppOutOfDate : AppNotSupported);
            if (r.ReplacesSubmissionId is { } rep && (rep == Guid.Empty || rep == r.SubmissionId)) return Fail<SubmitResult>(ErrorKind.Validation, "replaces_invalid", "A correction cannot replace itself.");
            var stations = await _store.GetUserStationsAsync(u.Id); var shops = await _master.GetUserShopIdsAsync(u.Id);
            if (!stations.Contains(station.Code) || !shops.Contains(station.ShopId)) return Fail<SubmitResult>(ErrorKind.Forbidden, "station_not_assigned", "You are not assigned to this station.");
            if (!ActionsAt(station).Contains(r.Kind)) return Fail<SubmitResult>(ErrorKind.Validation, "action_not_at_station", "This action is not done at this station.");
            var stints = (await _store.ListAttendanceAsync(u.Id, station.ShopId, r.ProductionDate, r.ShiftCode)).Where(a => a.StationCode == station.Code).ToList();
            if (stints.Count == 0)
                return Fail<SubmitResult>(ErrorKind.Conflict, "shift_not_started", "Start your shift at this station first (sign in, choose the station and your machines).");
            // B11 (Astra M2): the entry names the stint it was punched in; it must be one of this operator's stints at this station
            if (r.AttendanceId is { } stint && !stints.Any(a => a.Id == stint))
                return Fail<SubmitResult>(ErrorKind.Validation, "attendance_mismatch", AttendanceMismatch);
        }
        if (r.ProductionDate > DateOnly.FromDateTime(Now).AddDays(1)) return Fail<SubmitResult>(ErrorKind.Validation, "future_date", "The production day is in the future.");
        if (r.Reason?.Trim().Length > NoteMax) return Fail<SubmitResult>(ErrorKind.Validation, "note_too_long", $"Keep the note to {NoteMax} characters.", NoteMax.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (!amendment && await NotBegunAsync(r.ProductionDate, r.ShiftCode)) return Fail<SubmitResult>(ErrorKind.Validation, "shift_not_begun", ShiftNotBegun);
        // R59 revised (plant rule, 7 Dec): after month-end only the HOD changes a closed month (an amendment or reversal), by every route
        if (await MonthFinalAtAsync(r.ProductionDate, Now)) return Fail<SubmitResult>(ErrorKind.Forbidden, "month_final", MonthFinal(r.ProductionDate));
        async Task<bool> LateOffline(DateTime at)
        {
            if (!_options.ConfirmedRules || !ProductionRules.LateCandidate(r, await ProductionDayAsync(at)) || _calendar is null) return false;
            var cal = await _calendar.GetAsync();
            var saved = r.SavedAtUtc!.Value.UtcDateTime;
            var local = cal.Resolve(saved);
            return saved <= at && local.ProductionDate == r.ProductionDate && local.ShiftCode == r.ShiftCode &&
                cal.Resolve(cal.ShiftWindow(r.ProductionDate, r.ShiftCode).ToUtc).ProductionDate > r.ProductionDate;
        }
        if (await MonthClosedAsync(r.ProductionDate) && !await LateOffline(Now) && !(amendment && role == RegisterRoles.PlantQualityManager))
            return Fail<SubmitResult>(ErrorKind.Forbidden, "month_closed", MonthClosed(r.ProductionDate));
        // R112 (plant reply D11): a rejection saved on the tablet during its shift, before the shift was closed, and delivered
        // afterwards is booked against its detection day and shift. It is reviewed like any other entry and listed for management.
        async Task<bool> LateAfterClose(ShiftClose close)
        {
            if (!_options.ConfirmedRules || amendment || close.Status != ShiftCloseStatus.Closed || close.ClosedAt is not DateTime closedAt ||
                !ProductionRules.QueuedRejection(r) || _calendar is null) return false;
            var saved = r.SavedAtUtc!.Value.UtcDateTime;
            var local = (await _calendar.GetAsync()).Resolve(saved);
            return saved < closedAt && saved <= Now && local.ProductionDate == r.ProductionDate && local.ShiftCode == r.ShiftCode;
        }
        var lateClose = false;
        // R60 (Astra R59 H3): an amendment keeps its original's shift, also an A/B/C shift retired at the S1/S2 cutover
        if (!(await _master.GetShiftDefinitionsAsync()).Any(s => s.ShiftCode == r.ShiftCode && (s.IsActive || amendment))) return Fail<SubmitResult>(ErrorKind.Validation, "shift_unknown", "Unknown shift.");
        if (!r.IsReversal)
        {
            var original = amendment ? await WeldBaseAsync(amendTarget!, null) : null;
            var errors = RegisterValidation.Validate(r.Kind, r.Payload, _options.StageTraceability, original);
            if (errors.Count == 0 && !(_options.Maker != null && MakerFlow.LegacyNote(r.Kind, r.Payload, original)))
                errors = RegisterCatalogue.Check(OptionsFor(station, await _store.GetDefectsAsync()), station, r.Kind, r.Payload, _options.Points);
            if (errors.Count == 0) errors = RegisterMasterRules.Check(await _store.GetModelsAsync(), station, r.Kind, r.Payload, Hold);
            // R83 follow-up (Fable L5): an amendment is judged against the booking IN FORCE, as a correction is against its record: an
            // older MC MR/CRAM booking without a casting date (or die) keeps that when the HOD amends another field
            if (errors.Count == 0) errors = PunchRules.Check(_options, r.Kind, r.Payload, original);
            if (errors.Count > 0) return Fail<SubmitResult>(ErrorKind.Validation, "invalid_entry", string.Join(" ", errors));
            // R74: one welding operation per booking (an amendment of an earlier several-weld booking may keep its count)
            // R75 (Astra R74 H1): an amendment is judged against the booking IN FORCE (its latest approved amendment), not the row it names:
            // three welds corrected to one and approved cannot be put back to three by a second amendment of the original row
            if (WeldRules.Check(_options, r.Kind, r.Payload, amendment ? await WeldBaseAsync(amendTarget!, null) : null) is { } weld) return Fail<SubmitResult>(ErrorKind.Validation, weld.Code, weld.Message, weld.Arg);
            if (!amendment && await LeakRetestAsync(r.Kind, r.Payload, r.ReplacesSubmissionId, null, r.ReplacesAttemptId) is { } leak) return Fail<SubmitResult>(ErrorKind.Validation, "leak_retest", leak);
            // R61 (Astra R60 H5): an amendment that moves a leak test to ANOTHER wheel meets the no-retest rule for that wheel (the
            // original entry itself is not "earlier"); one that keeps the wheel is a correction of that record and stays allowed
            // R63 (Astra R62 H4): "keeps the wheel" is judged against the booking IN FORCE (its latest approved amendment), not the row named
            if (amendment && !r.IsReversal && r.Kind == RegisterKinds.LeakTest && await InForceAsync(amendTarget!, null) is var (inForceA, ownA)
                && await LeakRetestAsync(r.Kind, r.Payload, amendTarget!.SubmissionId, inForceA, null, ownA) is { } leakA) return Fail<SubmitResult>(ErrorKind.Validation, "leak_retest", leakA);
            bool preserve = amendment && r.Kind == RegisterKinds.Rejection && RegisterValidation.HistoricalNote(r.Payload,original);
            // R112 (review M1): a rejection held on the tablet is judged against the allocation in force when it was saved (heldAt,
            // bounded above); a 09:40 save delivered at 10:05 keeps the previous day's carried allocation.
            var written = heldAt;
            var check = (preserve ? null : await CheckMachineAsync(station, r.ProductionDate, r.ShiftCode, r.Kind, r.Payload.MachineId)) ?? await CheckCastingAsync(station, r.Kind, r.Payload, r.ProductionDate, r.ShiftCode, original, r.Queued, writtenAt: written);
            if (check is { } bad) return Fail<SubmitResult>(KindOf(bad.Code), bad.Code, bad.Message, bad.Args);
        }
        // B3 (Astra H4/H8): the close check, the duplicate-production check and the insert run under the shop-shift's lock, so a
        // close cannot slip between the check and the insert and two entries for one machine-shift cannot both pass.
        async Task<ServiceResult<SubmitResult>?> work()
        {
            if (!amendment)
            {
                var close = await _store.GetShiftCloseAsync(station.ShopId, r.ProductionDate, r.ShiftCode);
                lateClose = ShiftCloseStatus.IsFinal(close?.Status) && await LateAfterClose(close!);
                if (ShiftCloseStatus.IsFinal(close?.Status) && !lateClose) return Fail<SubmitResult>(ErrorKind.Conflict, "shift_closed", "This shift is closed. A late entry needs the Quality Manager: the plant QM reopens the shift, or it is recorded as an amendment.");
            }
            if (!amendment)
            {
                // R99: Start can target a different shift. Share its operator lock
                // until this insert commits, then read the attendance again.
                await _store.LockAttendanceAsync(u.Id);
                var mine = await _store.ListAttendanceAsync(u.Id, station.ShopId, r.ProductionDate, r.ShiftCode);
                var origin = mine.Where(a => a.StationCode == station.Code &&
                        (r.AttendanceId == null || a.Id == r.AttendanceId))
                    .OrderByDescending(OpenStint).ThenByDescending(a => a.StartedAt).FirstOrDefault();
                // R112: the late entry was saved within the stint it names, before that stint was handed over or ended, whichever
                // came first (review L1: a stint ended at a move and marked handed over later stops at the move).
                if (lateClose && (origin == null || origin.Id != r.AttendanceId || r.SavedAtUtc!.Value.UtcDateTime < origin.StartedAt ||
                        Earliest(origin.HandoverAt, origin.EndedAt) is DateTime stop && r.SavedAtUtc.Value.UtcDateTime >= stop))
                    return Fail<SubmitResult>(ErrorKind.Conflict, "shift_closed", "This shift is closed. A late entry needs the Quality Manager: the plant QM reopens the shift, or it is recorded as an amendment.");
                if (!lateClose && StintEndedFor(mine, station.Code, r.AttendanceId,
                        await _store.GetShiftCloseAsync(station.ShopId, r.ProductionDate, r.ShiftCode)))
                    return Fail<SubmitResult>(ErrorKind.Conflict, "stint_ended", StintEnded);
                if (await MonthClosedAtAsync(r.ProductionDate, Now) && await LateOffline(Now) &&
                    (origin == null || r.SavedAtUtc!.Value.UtcDateTime < origin.StartedAt ||
                     origin.EndedAt is DateTime ended && r.SavedAtUtc.Value.UtcDateTime >= ended))
                    return Fail<SubmitResult>(ErrorKind.Conflict, "stint_changed", "The active shift changed. Refresh and check your shift before starting again.");
                // Preserve B11 late deliveries. A retry flag alone cannot turn
                // a new post-move punch into a pre-move entry.
                if (!lateClose && (origin is null || (!origin.HandedOver && origin.EndedAt is DateTime end &&
                    !(r.Queued && r.SavedAtUtc is { } saved && saved.UtcDateTime >= origin.StartedAt && saved.UtcDateTime < end))))
                    return Fail<SubmitResult>(ErrorKind.Conflict, "stint_changed",
                        "The active shift changed. Refresh and check your shift before starting again.");
            }
            // B7 (Astra H1): the id's lock, shared with retiring it; a retired id never becomes an entry
            if (await _store.HoldIdAsync(r.SubmissionId)) return Fail<SubmitResult>(ErrorKind.Conflict, "id_retired", IdRetired);
            // B10 (Astra M3): the proposed id is read again under its lock, before anything is linked: an entry stored meanwhile under
            // it (another request) is answered as a retry, never linked to this correction's predecessor
            if (await _store.GetAsync(r.SubmissionId) is not null) return null;
            if (r.Kind == RegisterKinds.Rejection && !await HoldAllowedAsync(station.ShopId, station.Code, r.ProductionDate,
                r.ShiftCode, r.Payload, amendTarget, true, r.IsReversal))
                return Fail<SubmitResult>(ErrorKind.Conflict, "hold_mismatch", HoldMismatch);
            if (!amendment && !r.IsReversal && await LeakRetestLockedAsync(r.Kind, r.Payload, r.ReplacesSubmissionId, null, r.ReplacesAttemptId) is { } leakNow)
                return Fail<SubmitResult>(ErrorKind.Validation, "leak_retest", leakNow);
            long order = 0, through = 0;
            if (amendment)
            {
                // All writers take the same root lock as approval, before any amended wheel lock.
                var origin = await RootOfAsync(amendTarget!);
                await _store.HoldKeyAsync(ChainKey(origin.SubmissionId));
                var chain = await _store.ChainAsync(origin.SubmissionId);
                order = checked(1 + chain.Select(RequestOrder).DefaultIfEmpty(0L).Max());
                through = chain.Select(x => x.ApprovalSeq).DefaultIfEmpty(0L).Max();
            }
            // R61 (Astra R60 H5): the same for an amendment, under the new wheel's lock
            // R65 (Astra R64 leak race): the booking in force is read under the chain's lock (approvals of the chain's amendments take it
            // first too), then the wheel's lock: one order, chain before wheel, everywhere
            if (amendment && !r.IsReversal && r.Kind == RegisterKinds.LeakTest && await InForceAsync(amendTarget!, null) is var (inForceB, ownB)
                && await LeakRetestLockedAsync(r.Kind, r.Payload, amendTarget!.SubmissionId, inForceB, null, ownB) is { } leakAmend)
                return Fail<SubmitResult>(ErrorKind.Validation, "leak_retest", leakAmend);
            if (!r.IsReversal && r.Kind == RegisterKinds.Production && await ProductionClashAsync(station.ShopId, r.ProductionDate, r.ShiftCode, r.Payload, r.SubmissionId, r.AmendsSubmissionId))
                return Fail<SubmitResult>(ErrorKind.Conflict, "production_already_recorded", ClashMessage);
            // B9 (Astra H1): a correction of a retired id is linked to it in this transaction, under that id's lock: one correction per
            // retired id, whichever tab, screen or version of the app sends a second one
            // B10 (Astra M1): the ORIGINAL retired id is linked (one correction per original entry, whichever attempt sends it), then
            // the earlier attempt this correction replaces (kept for the audit). B10 (Astra M3): once anything is linked, every refusal
            // and a lost insert roll the whole transaction back (Abort), so a refused correction never consumes a link.
            if (!amendment && r.ReplacesSubmissionId is { } replaced)
            {
                var first = await _store.LinkReplacementAsync(replaced, r.SubmissionId, u.Id, ReplacedRoles.Original);
                if (LinkRefusal(first) is { } bad1) return bad1;
                if (r.ReplacesAttemptId is { } attempt && LinkRefusal(await _store.LinkReplacementAsync(attempt, r.SubmissionId, u.Id, ReplacedRoles.Attempt)) is { } bad2) throw new Abort(bad2);
            }
            // R61 (Astra R60 H6) / R62 (Astra R61 H5): the month-end lock again inside the transaction, after the replay rule above and
            // after EVERY lock this write needs (shift, id, wheel, replaced ids), at the one instant the entry is stamped with: a punch
            // that waited across the lock point is refused (and the links written above are rolled back)
            var now = Now;
            if (!amendment && r.Queued && r.SavedAtUtc is { } captured && captured.UtcDateTime < now.AddDays(-2))
                throw new Abort(Fail<SubmitResult>(ErrorKind.Validation, "offline_expired", OfflineExpired));
            if (await MonthFinalAtAsync(r.ProductionDate, now)) throw new Abort(Fail<SubmitResult>(ErrorKind.Forbidden, "month_final", MonthFinal(r.ProductionDate)));
            if (await MonthClosedAtAsync(r.ProductionDate, now) && !await LateOffline(now) && !(amendment && role == RegisterRoles.PlantQualityManager))
                throw new Abort(Fail<SubmitResult>(ErrorKind.Forbidden, "month_closed", MonthClosed(r.ProductionDate)));
            if (_options.SupervisedTrial && role == RegisterRoles.Operator && !await ReadyForTrialAsync(r.ProductionDate, heldAt ?? now))
                throw new Abort(Fail<SubmitResult>(ErrorKind.Unavailable, "trial_not_ready", TrialNotReady));
            if (!r.IsReversal && (_options.AllowPreviousAllocation || _options.Allocations != null) && _options.Maker?.Check(_options, station.Stage, r.Kind,
                r.Payload, r.ProductionDate, amendment ? (await InForceAsync(amendTarget!, null)).InForce : null, heldAt ?? now) is string issue)
                throw new Abort(Fail<SubmitResult>(ErrorKind.Validation, "maker_workflow", issue));
            if (r.IsReversal)
            {
                // Older tablets echo the original note. Never let it supply reversal content.
                var current = (await InForceAsync(amendTarget!, null)).InForce;
                if (current is null || r.Payload.SelectionTrace != null && !ReversalMatches(current, r.Payload))
                    throw new Abort(Fail<SubmitResult>(ErrorKind.Validation,"machine_observation","Check the machine selection again."));
                r = r with { Payload = current with { SelectionTrace = null } };
            }
            else if (r.Payload.SelectionTrace is { } trace)
            {
                try
                {
                    if (amendment || trace.Source != null && (!_options.Synthetic || _options.CheckSignal?.Invoke(u.Id,r,now)!=true))
                        throw new Abort(Fail<SubmitResult>(ErrorKind.Validation,"machine_observation","Check the machine selection again."));
                }
                catch (SnapshotUnavailableException)
                {
                    throw new Abort(Fail<SubmitResult>(ErrorKind.Unavailable,"snapshot_unavailable","The machine reading is temporarily unavailable."));
                }
            }
            var s = new Submission
            {
                SubmissionId = r.SubmissionId, Kind = r.Kind, StationCode = station.Code, ShopId = station.ShopId, ProductionDate = r.ProductionDate, ShiftCode = r.ShiftCode,
                CreatedBy = u.Id, CreatedAt = now, Status = SubmissionStatus.Submitted, CurrentVersion = 1, AmendsSubmissionId = r.AmendsSubmissionId, IsReversal = r.IsReversal, Reason = r.Reason?.Trim(),
                Versions = [new SubmissionVersion(1, WithoutProof(r.Payload), u.Id, now, null) { RequestOrder = order, ApprovedThrough = amendment ? through : null,
                    ReversalRequestHash = r.IsReversal ? ApprovalSignature.PayloadHash(WithoutProof(requested.Payload)) : null }],
            };
            if (await _store.TryInsertAsync(s)) return ServiceResult<SubmitResult>.Ok(new SubmitResult(s, false));
            throw new Abort(null);   // B10 (Astra M3): another request inserted this id first: nothing of this one is kept
        };
        ServiceResult<SubmitResult>? outcome;
        try { outcome = await _store.InShiftLockAsync(station.ShopId, r.ProductionDate, r.ShiftCode, work); }
        catch (Abort a) { outcome = a.Result; }
        if (outcome is not null) return outcome;
        // a concurrent request with the same id won the insert: answer as a retry (or refuse a different entry)
        var winner = await _store.GetAsync(r.SubmissionId);
        return winner is not null ? await ReplayAsync(u, requested, winner) : await SubmitAsync(u, requested);
    }

    /// <summary>B10 (Astra M3): thrown inside the shift's transaction to roll it back (a link written before a refusal or a lost
    /// insert); Result is the answer (null: answer as a retry of the entry that won).</summary>
    private sealed class Abort(ServiceResult<SubmitResult>? result) : Exception("aborted") { public ServiceResult<SubmitResult>? Result { get; } = result; }

    private static ServiceResult<SubmitResult>? LinkRefusal(ReplacementLink link) => link switch
    {
        ReplacementLink.AlreadyReplaced => Fail<SubmitResult>(ErrorKind.Conflict, "already_corrected", AlreadyCorrected),
        ReplacementLink.OtherOwner => Fail<SubmitResult>(ErrorKind.Conflict, "submission_id_reused", "This submission id was already used for a different entry. The phone must make a new one."),
        ReplacementLink.NotRetired => Fail<SubmitResult>(ErrorKind.Conflict, "replaces_not_retired", "The entry this corrects was not withdrawn on the server, so the correction was not stored. Show both entries to the Quality Manager."),
        _ => null,
    };

    /// <summary>R128 (Astra R127 H1): the ONE rule for "the same action". One submission number stands for one action: who sent it, what
    /// kind of booking, the station, day and shift, the booking it changes, whether it corrects or cancels that booking, the reason
    /// given, and the values first sent. A second request is compared with what was first ACCEPTED (version 1), never with a later
    /// correction. The replaced entries are compared by the caller (they are stored as links).
    /// Not compared, because they describe the delivery and not the action: the app version, the queue flag and the time the tablet kept
    /// the entry; and everything the server adds (times, status, decisions, later versions). The detection time, its source and the
    /// device time are part of the values. A reason is stored trimmed, and an empty one is no reason.</summary>
    // Proof is transport-only. The observation remains part of the signed action.
    private static RegisterPayload WithoutProof(RegisterPayload payload) =>
        payload.SelectionTrace is { Proof: not null } t ? payload with { SelectionTrace=t with { Proof=null } } : payload;
    private const string OfflineExpired = "Not accepted. The two-day offline limit has passed. The original entry remains on this tablet.";
    private static bool ReversalMatches(RegisterPayload current, RegisterPayload sent) =>
        (sent.SelectionTrace == null || WithoutProof(sent).SelectionTrace == WithoutProof(current).SelectionTrace) &&
        ApprovalSignature.PayloadHash(sent with { SelectionTrace = null }) == ApprovalSignature.PayloadHash(current with { SelectionTrace = null });

    private static bool SameAction(Submission stored, CurrentUser u, SubmitRequest r)
    {
        static string Said(string? reason) => reason?.Trim() ?? "";
        var first = stored.Versions.OrderBy(v => v.VersionNo).First();
        return stored.CreatedBy == u.Id && stored.Kind == r.Kind && stored.StationCode == r.StationCode && stored.ProductionDate == r.ProductionDate && stored.ShiftCode == r.ShiftCode
            && stored.AmendsSubmissionId == r.AmendsSubmissionId && stored.IsReversal == r.IsReversal
            && string.Equals(Said(stored.Reason), Said(r.Reason), StringComparison.Ordinal)
            && (first.ReversalRequestHash ?? ApprovalSignature.PayloadHash(WithoutProof(first.Payload))) == ApprovalSignature.PayloadHash(WithoutProof(r.Payload));
    }

    /// <summary>A retry of the same punch (same id, same person, same content) gets the same answer; anything else is refused.
    /// B10 (Astra M4): the entries a correction replaces are part of "the same": a retry must name exactly the retired ids the stored
    /// entry was linked to (none for an ordinary entry), so a success is never answered for a link that was not recorded.</summary>
    private async Task<ServiceResult<SubmitResult>> ReplayAsync(CurrentUser u, SubmitRequest r, Submission existing)
    {
        bool legacy = existing.IsReversal && r.IsReversal && FirstRequest(existing).ReversalRequestHash == null;
        if (legacy && r.Payload.SelectionTrace != null &&
            existing.AmendsSubmissionId is Guid root && await _store.GetAsync(root) is { } reversalRoot &&
            (await InForceAsync(reversalRoot, existing.SubmissionId)).InForce is { } previous &&
            ReversalMatches(previous, r.Payload))
            r = r with { Payload = r.Payload with { SelectionTrace = existing.Versions.First().Payload.SelectionTrace } };
        // A legacy empty reversal carries no replacement fields. Its original
        // target, user, shift and reason must still match in SameAction.
        if (legacy && r.Payload == new RegisterPayload())
            r = r with { Payload = existing.Versions.OrderBy(v => v.VersionNo).First().Payload };
        var same = SameAction(existing, u, r);
        // The shift an entry was punched in (its stint) is not stored with it, so two stints of one person at one station in one shift
        // cannot be told apart here (they book the same day and shift). A stint this person never had there is another entry.
        if (same && r.AttendanceId is { } stint && !(await _store.ListAttendanceAsync(u.Id, existing.ShopId, existing.ProductionDate, existing.ShiftCode)).Any(a => a.Id == stint && a.StationCode == existing.StationCode))
            same = false;
        if (same)
        {
            // B11 (Astra L1): each id in the role it was linked in: the original as the original, the attempt as the attempt
            var linked = await _store.ReplacedForAsync(existing.SubmissionId);
            var named = new[] { r.ReplacesSubmissionId, r.ReplacesAttemptId }.Where(x => x is not null).Select(x => x!.Value).ToList();
            // B12 (Astra M1): links stored by B9/B10 have no role. B10 compared the set of linked ids, so such a correction is
            // answered when the retry names exactly those ids (in either field), and refused otherwise; never an exception.
            if (linked.Any(x => x.Role == ReplacedRoles.Legacy))
                same = named.Count == named.Distinct().Count() && linked.Select(x => x.Id).ToHashSet().SetEquals(named) && linked.Count == named.Count;
            else
            {
            var originals = linked.Where(x => x.Role == ReplacedRoles.Original).ToList();
            var attempts = linked.Where(x => x.Role == ReplacedRoles.Attempt).ToList();
            Guid? original = originals.Count == 1 ? originals[0].Id : null;
            Guid? attempt = attempts.Count == 1 ? attempts[0].Id : null;
            if (originals.Count > 1 || attempts.Count > 1) original = attempt = Guid.Empty;   // never a match
            same = linked.Count == (original is null ? 0 : 1) + (attempt is null ? 0 : 1) && original == r.ReplacesSubmissionId && attempt == r.ReplacesAttemptId;
            }
        }
        return same ? ServiceResult<SubmitResult>.Ok(new SubmitResult(existing, true))
            : Fail<SubmitResult>(ErrorKind.Conflict, "submission_id_reused", "This submission id was already used for a different entry. The phone must make a new one.");
    }

    /// <summary>B10 (Astra H3): a stint still open: started and neither ended nor handed over. B11 (Astra M3): the ONE open-stint
    /// rule, used by the context (the operator's open shift), a punch and a Close alike.</summary>
    public static bool OpenStint(ShiftAttendance a) => a.EndedAt is null && !a.HandedOver;
    /// <summary>B11 (Astra M2): check handover separately from moves, which are checked in SubmitAsync. The stint is the one the entry
    /// names (<paramref name="origin"/>), else the operator's latest stint at the station. Accepted when the operator works at this
    /// station again now (a restart), or when the plant QM reopened the shift after that handover. Refused otherwise.</summary>
    private static bool StintEndedFor(IReadOnlyList<ShiftAttendance> mine, string stationCode, Guid? origin, ShiftClose? close)
    {
        var here = mine.Where(a => a.StationCode == stationCode).OrderBy(a => a.StartedAt).ToList();
        if (here.Count == 0 || here.Any(OpenStint)) return false;
        var s = (origin is Guid id ? here.FirstOrDefault(a => a.Id == id) : null) ?? here[^1];
        if (!s.HandedOver) return false;
        return !(close?.ReopenedAt is DateTime re && re >= s.HandoverAt);
    }
    private const string AttendanceMismatch = "This entry names a shift you did not start at this station. It stays on this tablet: show it to the Quality Manager.";

    private const string StintEnded = "You handed over your shift at this station, so this entry was not stored. It stays on this tablet: if it belongs to this shift, start your shift here again and press Send again, or show it to the Quality Manager.";
    private const string AmendIsNotCorrection = "An amendment cannot also be a correction of a tablet entry.";

    private const string IdRetired = "This entry was withdrawn on the tablet after its send could not be confirmed, so its id was retired and it was not stored. If it is still needed, enter it again.";

    private const string AppNotSupported = "This screen is a register version this server does not run, so the entry was not stored. It stays on this tablet: tell IT, and keep the tablet until it is checked.";
    private const string AppOutOfDateAction = "This screen is an older version of the register, so nothing was changed. Reload the register (close it and open it again) and try again there. If this stays, do not use the tablet: tell IT.";
    private const string AppNotSupportedAction = "This screen is a register version this server does not run, so nothing was changed. Tell IT, and keep the tablet until it is checked.";
    private const string AppOutOfDate = "This screen is an older version of the register, so the entry was not stored. It stays on this tablet: reload the register (close it and open it again), and a person checks it there before it is sent.";
    private const string AlreadyCorrected = "This entry was already corrected under another number, so this copy was not stored. Check your entries and discard this copy.";

    private const string RetireNotAllowed = "Only the operator who punched an entry can settle its number.";

    public sealed record RetireResult(bool Retired, SubmissionView? Held);

    /// <summary>B7 (Astra H1): the tablet asks the server to settle an entry whose send it could not confirm. Under the id's lock
    /// (the same one the insert takes): when the entry is stored, it is returned (it arrived); otherwise the id is retired for good,
    /// so a send of it still on its way is refused when it arrives. Only after this may the tablet treat the entry as not stored.</summary>
    public async Task<ServiceResult<RetireResult>> RetireAsync(CurrentUser u, Guid id)
    {
        if (_options.Refusal(u) is { } off) return Fail<RetireResult>(ErrorKind.Forbidden, off.Code, off.Message);
        if (id == Guid.Empty) return Fail<RetireResult>(ErrorKind.Validation, "submission_id_required", "The submission id is missing.");
        // B8 (Astra M3): only the role whose entries wait in a tablet outbox (an operator's punches) settles an id; a Quality Manager's
        // amendment and every other request are sent directly and never retired
        if (RoleOf(u) != RegisterRoles.Operator) return Fail<RetireResult>(ErrorKind.Forbidden, "retire_not_allowed", RetireNotAllowed);
        var (held, by) = await _store.RetireIdAsync(id, u.Id, Now);
        if (held is not null)
            return held.CreatedBy == u.Id ? ServiceResult<RetireResult>.Ok(new RetireResult(false, V(held)))
                : Fail<RetireResult>(ErrorKind.Conflict, "submission_id_reused", "This submission id was already used for a different entry. The phone must make a new one.");
        // B8 (Astra M3): a retirement belongs to the person who made it; another person's request for the same id is refused
        if (by != u.Id) return Fail<RetireResult>(ErrorKind.Conflict, "submission_id_reused", "This submission id was already used for a different entry. The phone must make a new one.");
        return ServiceResult<RetireResult>.Ok(new RetireResult(true, null));
    }

    // Read only. A reversal may store a newer effective payload than the maker echoed.
    public async Task<ServiceResult<bool>> ReceiptMatchesAsync(CurrentUser u, SubmitRequest r)
    {
        if (_options.Refusal(u) is { } off) return Fail<bool>(ErrorKind.Forbidden, off.Code, off.Message);
        var stored = await _store.GetAsync(r.SubmissionId);
        if (stored is null || !await MayReadAsync(u, stored))
            return Fail<bool>(ErrorKind.NotFound, "not_found", "Entry not found.");
        return ServiceResult<bool>.Ok(r.IsReversal && r.Payload is not null &&
            r.ReplacesSubmissionId is null && r.ReplacesAttemptId is null && SameAction(stored, u, r));
    }

    public async Task<ServiceResult<SubmissionView>> GetAsync(CurrentUser u, Guid id)
    {
        var s = await _store.GetAsync(id);
        if (s is null || !await MayReadAsync(u, s)) return Fail<SubmissionView>(ErrorKind.NotFound, "not_found", "Entry not found.");
        return ServiceResult<SubmissionView>.Ok(await WithOutcomesAsync(V(s), s));
    }

    /// <summary>R66 (Astra R65 H1, H2): the rework result of the booking's current version with its established binding.
    /// R67 (Astra R66 H2, H3): and every result recorded on it (<see cref="SubmissionView.Outcomes"/>), each with its own binding.</summary>
    private async Task<SubmissionView> WithOutcomesAsync(SubmissionView v, Submission s)
    {
        if (s.Kind != RegisterKinds.Rework || s.AmendsSubmissionId is not null) return v;
        var all = new List<ReworkResultView>();
        foreach (var done in s.Decisions.Where(d => Decisions.IsOutcome(d.Decision)).OrderBy(d => d.Seq))
        {
            var b = await BindingOfAsync(s, done);
            all.Add(new ReworkResultView(done.VersionNo, done.Decision, done.DecidedBy, done.DecidedAt, b.Kind, b.Known ? b.Id : null, b.Known ? b.Version : null, b.Reason, NoteOf(done.Note)));
        }
        return v with { Outcome = all.LastOrDefault(o => o.VersionNo == s.CurrentVersion), Outcomes = all };
    }

    public static SubmissionView View(Submission s) => View(s, false);

    /// <summary>R55: with two levels a submitted entry is awaiting VERIFICATION and a verified one awaiting APPROVAL.</summary>
    public static SubmissionView View(Submission s, bool twoLevel)
    {
        var prev = s.Versions.FirstOrDefault(v => v.VersionNo == s.CurrentVersion - 1);
        var changes = prev is null ? (IReadOnlyList<FieldChange>)[] : RegisterPayload.Diff(prev.Payload, s.Current);
        var text = s.Status switch
        {
            SubmissionStatus.Submitted when IsHodResolution(s) => "Corrected by the HOD after month-end, awaiting another HOD",
            SubmissionStatus.Submitted => twoLevel && s.AmendsSubmissionId is null ? "Pending For Verification" : "Submitted for approval",
            SubmissionStatus.Verified => "Verified (correct entry), awaiting approval",
            SubmissionStatus.Returned when ReturnedToHods(s) => "Returned to the HODs for correction (month closed)",
            SubmissionStatus.Returned => "Returned for correction",
            SubmissionStatus.Approved => s.AmendsSubmissionId is null ? "Approved and posted" : s.IsReversal ? "Reversal approved" : "Amendment approved",
            SubmissionStatus.Voided => IsRebooked(s) ? "Rebooked as a new entry" : "Voided as a duplicate",
            _ => s.Status,
        };
        return new SubmissionView(s, changes, text, AwaitingOf(s, twoLevel));
    }

    /// <summary>R61 (Astra R60 H3): the one rule for who acts next, used by every queue, count and message.</summary>
    public static string? AwaitingOf(Submission s, bool twoLevel) => s.Status switch
    {
        SubmissionStatus.Submitted when IsHodResolution(s) => Awaiting.AnotherHod,
        SubmissionStatus.Submitted => twoLevel && s.AmendsSubmissionId is null ? Awaiting.Verification : Awaiting.Approval,
        SubmissionStatus.Verified => Awaiting.Approval,
        SubmissionStatus.Returned when ReturnedToHods(s) => Awaiting.HodCorrection,
        _ => null,
    };

    private SubmissionView V(Submission s) => View(s, _options.TwoLevel);

    /// <summary>R60 (Astra R59 H3): the current version is the HOD's month-end resolution of a returned booking, awaiting ANOTHER HOD.
    /// R61 (Astra R60 H4): read from the route recorded on the version when it was created (db/24), never from anyone's current role:
    /// a HOD who later changes role does not move the booking to another route. A version written before db/24 has no route; for it the
    /// fact recorded then is used: a version of an ordinary booking made by someone other than its maker (CorrectAsync wrote such a
    /// version only on the HOD's month-end route, after checking the role at that moment).</summary>
    public static bool IsHodResolution(Submission s) => s.AmendsSubmissionId is null && s.Status == SubmissionStatus.Submitted
        && s.Versions.FirstOrDefault(v => v.VersionNo == s.CurrentVersion) is { } cur
        && (cur.Route == VersionRoutes.HodResolution || (cur.Route is null && cur.SubmittedBy != s.CreatedBy));

    /// <summary>R75 (Astra R74 M2): how an approved booking was approved, from what was recorded: a verification of the approved version
    /// (verified), a version made on the HOD's month-end route (hod_direct: approved directly by another HOD), or neither (one_level).</summary>
    public static string? ApprovalRouteOf(Submission s)
    {
        if (s.Status != SubmissionStatus.Approved) return null;
        if (s.Decisions.Any(d => d.Decision == Decisions.Verify && d.VersionNo == s.CurrentVersion)) return ApprovalRoutes.Verified;
        return s.AmendsSubmissionId is null && s.Versions.FirstOrDefault(v => v.VersionNo == s.CurrentVersion) is { } cur
            && (cur.Route == VersionRoutes.HodResolution || (cur.Route is null && cur.SubmittedBy != s.CreatedBy)) ? ApprovalRoutes.HodDirect : ApprovalRoutes.OneLevel;
    }

    /// <summary>R62 (Astra R61 M7): a returned booking whose returned version was a HOD's month-end resolution: the HODs correct it.</summary>
    public static bool ReturnedToHods(Submission s) => s.AmendsSubmissionId is null && s.Status == SubmissionStatus.Returned
        && s.Versions.FirstOrDefault(v => v.VersionNo == s.CurrentVersion) is { } cur
        && (cur.Route == VersionRoutes.HodResolution || (cur.Route is null && cur.SubmittedBy != s.CreatedBy));

    public async Task<ServiceResult<SubmissionView>> CorrectAsync(CurrentUser u, Guid id, CorrectRequest r)
    {
        await BindAllocationClockAsync();
        var s = await _store.GetAsync(id);
        if (s is null || !await MayReadAsync(u, s)) return Fail<SubmissionView>(ErrorKind.NotFound, "not_found", "Entry not found.");
        // R60 (Astra R59 H3): after month-end the maker can no longer correct a returned booking, and only a posted booking can be
        // amended; the HOD resolves it: corrects the returned booking with a reason, and ANOTHER HOD signs the corrected version
        var closed = await MonthClosedAsync(s.ProductionDate);
        var hodFix = s.CreatedBy != u.Id && closed && RoleOf(u) == RegisterRoles.PlantQualityManager && s.Status == SubmissionStatus.Returned && s.AmendsSubmissionId is null && !s.IsReversal;
        if (s.CreatedBy != u.Id && !hodFix) return Fail<SubmissionView>(ErrorKind.Forbidden, "not_owner", "Only the person who punched this entry corrects it.");
        if (s.Status is not (SubmissionStatus.Submitted or SubmissionStatus.Returned)) return Fail<SubmissionView>(ErrorKind.Conflict, "not_correctable", "This entry is already decided; a change now needs an amendment.");
        if (hodFix && string.IsNullOrWhiteSpace(r.Note)) return Fail<SubmissionView>(ErrorKind.Validation, "reason_required", "Give the reason for correcting this returned booking after month-end.");
        if (r.Note is { Length: > NoteMax }) return Fail<SubmissionView>(ErrorKind.Validation, "note_too_long", $"Keep the note to {NoteMax} characters.", NoteMax.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // R58 (Astra R57 M7): one rule on the screen and here: an operator corrects an entry only at a station still assigned to them
        // (the screen hides Correct there); a booking at a former station is booked again at their own station, or the Quality Manager handles it
        // R59: the screen's rule exactly (MyStationsAsync): an active station, assigned to the operator, in a shop assigned to them
        if (RoleOf(u) == RegisterRoles.Operator && !(await MyStationsAsync(u)).Value!.Any(x => x.Code == s.StationCode))
            return Fail<SubmissionView>(ErrorKind.Forbidden, "station_not_assigned", "This station is no longer assigned to you, so this entry cannot be corrected by you. Book it again at your station if that is where it belongs, or ask the Quality Manager.");
        if (s.CurrentVersion != r.ExpectedVersion) return Fail<SubmissionView>(ErrorKind.Conflict, "stale_version", "This entry changed since you opened it. Refresh and try again.");
        if (await MonthFinalAtAsync(s.ProductionDate, Now)) return Fail<SubmissionView>(ErrorKind.Forbidden, "month_final", MonthFinal(s.ProductionDate));
        if (closed && !hodFix) return Fail<SubmissionView>(ErrorKind.Forbidden, "month_closed", MonthClosed(s.ProductionDate));
        // R129: said when the maker presses Save, not only when the HOD tries to approve it, and before the values are checked
        if (s.AmendsSubmissionId is not null && await OvertakenAsync(s, await RootOfAsync(s)) is { } overtaken)
            return overtaken.Code == "approval_reversed_since" ? Fail<SubmissionView>(ErrorKind.Conflict, "correction_reversed_since", CorrectionReversedSince) : Fail<SubmissionView>(ErrorKind.Conflict, "correction_overtaken", CorrectionOvertaken);
        if (r.Payload.SelectionTrace != null && r.Payload.SelectionTrace != s.Current.SelectionTrace)
            return Fail<SubmissionView>(ErrorKind.Validation,"machine_observation","Check the machine selection again.");
        // Only the server may carry the original observation forward. A changed
        // machine leaves the reading in version history, never on the new machine.
        var kept = WithoutProof(s.Current).SelectionTrace;
        if (kept != null && (kept.Machine!=r.Payload.MachineId || s.IsReversal)) kept=null;
        if (kept?.Source != null && (s.Current.ModelId!=r.Payload.ModelId || s.Current.DieId!=r.Payload.DieId ||
            s.Current.CastingCell!=r.Payload.CastingCell || s.Current.Produced!=r.Payload.Produced))
            kept=kept with {Changed=true, UsedCount=false};
        r=r with {Payload=r.Payload with {SelectionTrace=kept}};
        string? correctionStage = null;
        if (!s.IsReversal)
        {
            var basis = s.AmendsSubmissionId is null ? s.Current : await WeldBaseAsync(s, s.SubmissionId);
            var errors = RegisterValidation.Validate(s.Kind, r.Payload, _options.StageTraceability, basis);
            var station = (await _store.GetStationsAsync()).First(x => x.Code == s.StationCode);
            correctionStage = station.Stage;
            if (errors.Count == 0 && !(_options.Maker != null && MakerFlow.LegacyNote(s.Kind, r.Payload, basis)))
                errors = RegisterCatalogue.Check(OptionsFor(station, await _store.GetDefectsAsync()), station, s.Kind, r.Payload, _options.Points);
            if (errors.Count == 0) errors = RegisterMasterRules.Check(await _store.GetModelsAsync(), station, s.Kind, r.Payload, Hold);
            // R84 (Astra R83 follow-up M1): a correction of a pending amendment is judged against the booking in force, as the amendment is
            if (errors.Count == 0) errors = PunchRules.Check(_options, s.Kind, r.Payload, basis);
            if (errors.Count > 0) return Fail<SubmissionView>(ErrorKind.Validation, "invalid_entry", string.Join(" ", errors));
            if (WeldRules.Check(_options, s.Kind, r.Payload, s.AmendsSubmissionId is null ? s.Current : await WeldBaseAsync(s, s.SubmissionId)) is { } weld) return Fail<SubmissionView>(ErrorKind.Validation, weld.Code, weld.Message, weld.Arg);   // R74; R75 H1: an amendment's correction against the booking in force
            if (await CorrectionLeakAsync(s, r.Payload, false) is { } leak) return Fail<SubmissionView>(ErrorKind.Validation, "leak_retest", leak);
            if (r.Payload.MachineId != s.Current.MachineId && await CheckMachineAsync(station, s.ProductionDate, s.ShiftCode, s.Kind, r.Payload.MachineId) is { } bad)
                return Fail<SubmissionView>(KindOf(bad.Code), bad.Code, bad.Message, bad.Args);
            if (await CheckCastingAsync(station, s.Kind, r.Payload, s.ProductionDate, s.ShiftCode, basis) is { } badCast)
                return Fail<SubmissionView>(ErrorKind.Validation, badCast.Code, badCast.Message, badCast.Args);
        }
        if (ApprovalSignature.PayloadHash(r.Payload) == ApprovalSignature.PayloadHash(s.Current)) return Fail<SubmissionView>(ErrorKind.Validation, "no_change", "Nothing was changed.");
        if (_hook?.CorrectBeforeLock is { } beforeLock) await beforeLock();
        // B3 (Astra H8): a correction meets the same one-count-per-machine-shift rule as a new entry, under the shift lock.
        return await _store.InShiftLockAsync(s.ShopId, s.ProductionDate, s.ShiftCode, async () =>
        {
            if (s.Kind == RegisterKinds.Rejection && !await HoldAllowedAsync(s.ShopId, s.StationCode, s.ProductionDate,
                s.ShiftCode, r.Payload, s, true, s.IsReversal))
                return Fail<SubmissionView>(ErrorKind.Conflict, "hold_mismatch", HoldMismatch);
            if (!s.IsReversal && s.Kind == RegisterKinds.Production && await ProductionClashAsync(s.ShopId, s.ProductionDate, s.ShiftCode, r.Payload, s.SubmissionId, s.AmendsSubmissionId))
                return Fail<SubmissionView>(ErrorKind.Conflict, "production_already_recorded", ClashMessage);
            if (!s.IsReversal && await CorrectionLeakAsync(s, r.Payload, true) is { } leakNow)
                return Fail<SubmissionView>(ErrorKind.Validation, "leak_retest", leakNow);
            // R61 (Astra R60 H6) / R62 (Astra R61 H5): the month-end lock is read again inside the transaction, after every lock the
            // write needs (the shift and the wheel), at the instant the version is stamped with: a maker's correction that waited across
            // the lock point is refused (the HOD's own month-end route is what remains)
            var at = Now;
            if (await MonthFinalAtAsync(s.ProductionDate, at)) return Fail<SubmissionView>(ErrorKind.Forbidden, "month_final", MonthFinal(s.ProductionDate));
            if (!hodFix && await MonthClosedAtAsync(s.ProductionDate, at)) return Fail<SubmissionView>(ErrorKind.Forbidden, "month_closed", MonthClosed(s.ProductionDate));
            if (correctionStage != null && (_options.AllowPreviousAllocation || _options.Allocations != null) && _options.Maker?.Check(_options, correctionStage, s.Kind,
                r.Payload, s.ProductionDate, s.AmendsSubmissionId is null ? s.Current : await WeldBaseAsync(s,s.SubmissionId), at) is string issue)
                return Fail<SubmissionView>(ErrorKind.Validation, "maker_workflow", issue);
            var next = new SubmissionVersion(s.CurrentVersion + 1, r.Payload, u.Id, at, r.Note?.Trim(), hodFix ? VersionRoutes.HodResolution : null);
            if (!await _store.TryAddVersionAsync(id, s.Status, s.CurrentVersion, next)) return Fail<SubmissionView>(ErrorKind.Conflict, "decided_meanwhile", "A decision was recorded on this entry meanwhile. Refresh to see it.");
            return ServiceResult<SubmissionView>.Ok(V((await _store.GetAsync(id))!));
        });
    }

    /// <summary>R56: an entry its maker closed by booking it again elsewhere (a Void by the maker, linked to the new entry).</summary>
    public static bool IsRebooked(Submission s) => s.Status == SubmissionStatus.Voided
        && s.Decisions.LastOrDefault(d => d.Decision == Decisions.Void) is { } v && v.DecidedBy == s.CreatedBy && v.DuplicateOf is not null;

    /// <summary>R56 (Astra R55 H2): a returned entry booked at the wrong station, day or shift is booked again at the right one.
    /// The station, day and shift are part of an entry's identity and never change, so the maker's replacement is a NEW entry,
    /// linked both ways: the original is closed by the maker's own Void decision naming the replacement ("Rebooked at …"), and
    /// the replacement's reason names the original. Both are written in one transaction under the target shift's lock; the
    /// replacement then goes through verification and approval like any new entry. The original keeps every version and
    /// decision. Unlike a live punch it needs no stint in the target shift (the maker is correcting a booking, not punching),
    /// but it meets every other rule of a new entry, and a closed target shift is refused (the Quality Manager reopens it).</summary>
    public async Task<ServiceResult<SubmissionView>> RebookAsync(CurrentUser u, Guid id, RebookRequest r)
    {
        await BindAllocationClockAsync();
        if (_options.Refusal(u) is { } off) return Fail<SubmissionView>(ErrorKind.Forbidden, off.Code, off.Message);
        if (r.SubmissionId == Guid.Empty || r.SubmissionId == id) return Fail<SubmissionView>(ErrorKind.Validation, "submission_id_required", "The new entry needs its own number.");
        var s = await _store.GetAsync(id);
        if (s is null || !await MayReadAsync(u, s)) return Fail<SubmissionView>(ErrorKind.NotFound, "not_found", "Entry not found.");
        if (s.CreatedBy != u.Id || RoleOf(u) != RegisterRoles.Operator) return Fail<SubmissionView>(ErrorKind.Forbidden, "not_owner", "Only the person who punched this entry books it again.");
        if (r.Note is { Length: > NoteMax }) return Fail<SubmissionView>(ErrorKind.Validation, "note_too_long", $"Keep the note to {NoteMax} characters.", NoteMax.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var note = r.Note?.Trim() is { Length: > 0 } n ? n : null;
        if (_hook?.RebookBetweenReads is { } between) await between();
        if (await _store.GetAsync(r.SubmissionId) is { } already)   // a retry after a lost answer
        {
            // R59: the original is read again AFTER the new entry was found. The new entry and the original's Void are written in one
            // transaction, so a replacement that is visible means its link is visible too: the replay rule always sees a consistent
            // pair, also when a competing copy committed between this request's first read of the original and this read
            var pair = await _store.GetAsync(id) ?? s;
            return Replay(pair, already, r, note) ?? Fail<SubmissionView>(ErrorKind.Conflict, "submission_id_reused", "This entry number is already used by another entry.");
        }
        if (IsRebooked(s) && s.Decisions.Last(d => d.Decision == Decisions.Void).DuplicateOf is Guid other && await _store.GetAsync(other) is { } elsewhere)
            return RebookedElsewhere("already_rebooked", elsewhere, "This entry was already booked again at {0} · {1} · shift {2} (entry {3}).");
        if (s.AmendsSubmissionId is not null || s.IsReversal) return Fail<SubmissionView>(ErrorKind.Validation, "not_rebookable", "An amendment or reversal is not booked again; the plant Quality Manager handles it.");
        if (s.Status != SubmissionStatus.Returned) return Fail<SubmissionView>(ErrorKind.Conflict, "not_rebookable", "Only an entry returned for correction is booked again.");
        if (s.CurrentVersion != r.ExpectedVersion) return Fail<SubmissionView>(ErrorKind.Conflict, "stale_version", "This entry changed since you opened it. Refresh and try again.");
        var station = (await _store.GetStationsAsync()).FirstOrDefault(x => x.Code == r.StationCode && x.IsActive);
        if (station is null) return Fail<SubmissionView>(ErrorKind.NotFound, "station_not_found", "Station not found.");
        if (!(await _store.GetUserStationsAsync(u.Id)).Contains(station.Code) || !(await _master.GetUserShopIdsAsync(u.Id)).Contains(station.ShopId))
            return Fail<SubmissionView>(ErrorKind.Forbidden, "station_not_assigned", "You are not assigned to this station.");
        if (!ActionsAt(station).Contains(s.Kind)) return Fail<SubmissionView>(ErrorKind.Validation, "action_not_at_station", "This action is not done at this station.");
        if (station.Code == s.StationCode && r.ProductionDate == s.ProductionDate && r.ShiftCode == s.ShiftCode)
            return Fail<SubmissionView>(ErrorKind.Validation, "rebook_same_place", "The station, day and shift are unchanged. Use Correct to change the values.");
        if (r.ProductionDate > DateOnly.FromDateTime(Now).AddDays(1)) return Fail<SubmissionView>(ErrorKind.Validation, "future_date", "The production day is in the future.");
        if (await NotBegunAsync(r.ProductionDate, r.ShiftCode)) return Fail<SubmissionView>(ErrorKind.Validation, "shift_not_begun", ShiftNotBegun);
        // R83 follow-up (Astra R83 M4, Fable L2): a final month (after the HOD's correction days) is checked first, for the day the
        // entry leaves and the day it goes to: its answer is month_final, never month_closed (whose text offers an HOD amendment)
        // R84 (Astra R83 follow-up L1): BOTH days are checked for a final month before EITHER is checked for a closed one, so a final
        // destination month is never hidden behind the source month's closure
        if (r.Payload.SelectionTrace != null)
            return Fail<SubmissionView>(ErrorKind.Validation,"machine_observation","Check the machine selection again.");
        var rebookDays = new[] { s.ProductionDate, r.ProductionDate };
        var checkAt = Now;
        foreach (var day in rebookDays)
            if (await MonthFinalAtAsync(day, checkAt)) return Fail<SubmissionView>(ErrorKind.Forbidden, "month_final", MonthFinal(day));
        foreach (var day in rebookDays)
            if (await MonthClosedAtAsync(day, checkAt)) return Fail<SubmissionView>(ErrorKind.Forbidden, "month_closed", MonthClosed(day));
        if (!(await _master.GetShiftDefinitionsAsync()).Any(x => x.ShiftCode == r.ShiftCode && x.IsActive)) return Fail<SubmissionView>(ErrorKind.Validation, "shift_unknown", "Unknown shift.");
        if (s.Kind == RegisterKinds.Rejection && (s.Current.DetectedLocal != r.Payload.DetectedLocal ||
            s.Current.DeviceCapturedAt != r.Payload.DeviceCapturedAt || s.Current.DetectionSource != r.Payload.DetectionSource ||
            s.Current.DetectionShift != r.Payload.DetectionShift))
            return Fail<SubmissionView>(ErrorKind.Validation, "detection_locked", "A rebooked entry keeps the time the reject was found.");
        var errors = RegisterValidation.Validate(s.Kind, r.Payload, _options.StageTraceability, s.Current);
        if (errors.Count == 0) errors = RegisterCatalogue.Check(OptionsFor(station, await _store.GetDefectsAsync()), station, s.Kind, r.Payload, _options.Points);
        if (errors.Count == 0) errors = RegisterMasterRules.Check(await _store.GetModelsAsync(), station, s.Kind, r.Payload, Hold);
        if (errors.Count == 0) errors = PunchRules.Check(_options, s.Kind, r.Payload, s.Current);
        if (errors.Count > 0) return Fail<SubmissionView>(ErrorKind.Validation, "invalid_entry", string.Join(" ", errors));
        if (WeldRules.Check(_options, s.Kind, r.Payload, s.AmendsSubmissionId is null ? s.Current : await WeldBaseAsync(s, s.SubmissionId)) is { } weld) return Fail<SubmissionView>(ErrorKind.Validation, weld.Code, weld.Message, weld.Arg);   // R74; R75 H1: an amendment's correction against the booking in force
        if (await LeakRetestAsync(s.Kind, r.Payload, s.SubmissionId, s.Current) is { } leak) return Fail<SubmissionView>(ErrorKind.Validation, "leak_retest", leak);
        if ((await CheckMachineAsync(station, r.ProductionDate, r.ShiftCode, s.Kind, r.Payload.MachineId) ?? await CheckCastingAsync(station, s.Kind, r.Payload, r.ProductionDate, r.ShiftCode, s.Current, rebook: true)) is { } bad)
            return Fail<SubmissionView>(KindOf(bad.Code), bad.Code, bad.Message, bad.Args);
        // Existing replacement receipts were replayed above. Check only a new destination.
        if (_options.SupervisedTrial && !await ReadyForTrialAsync(r.ProductionDate))
        {
            // A matching concurrent replacement can have committed during the readiness reads.
            if (await _store.GetAsync(r.SubmissionId) is { } copy && await _store.GetAsync(id) is { } latest &&
                Replay(latest,copy,r,note) is { } receipt) return receipt;
            return Fail<SubmissionView>(ErrorKind.Conflict,"trial_not_ready",TrialNotReady);
        }
        var where = $"{station.Code} · {r.ProductionDate:yyyy-MM-dd} · shift {r.ShiftCode}";
        if (_hook?.RebookBeforeLock is { } overtake) await overtake();
        try
        {
            return await _store.InShiftLockAsync(station.ShopId, r.ProductionDate, r.ShiftCode, async () =>
            {
                // R59: one replay rule BEFORE any conflict: a copy of this request stored while this one waited for the lock is answered
                // by the replay rule (below, after the rollback), never by "shift closed", "changed meanwhile" or "number used"
                if (await _store.GetAsync(r.SubmissionId) is not null) throw new RebookAbort(Fail<SubmissionView>(ErrorKind.Conflict, "submission_id_reused", "This entry number is already used by another entry."));
                // R128: the entry that is left is held before anything is written, so a selection that still names it (an old list) is
                // waited for here, and never meets the new entry half-way
                await _store.HoldEntriesAsync([id]);
                if (_options.StageTraceability && s.Kind == RegisterKinds.Rejection && (Tag(s.Current) != "" || Tag(r.Payload) != ""))
                    return Fail<SubmissionView>(ErrorKind.Conflict, "hold_mismatch", HoldMismatch);
                if (ShiftCloseStatus.IsFinal((await _store.GetShiftCloseAsync(station.ShopId, r.ProductionDate, r.ShiftCode))?.Status))
                    return Fail<SubmissionView>(ErrorKind.Conflict, "shift_closed", "That shift is closed. Ask the Quality Manager to reopen it, then book the entry again.");
                if (await _store.HoldIdAsync(r.SubmissionId)) return Fail<SubmissionView>(ErrorKind.Conflict, "id_retired", IdRetired);
                if (s.Kind == RegisterKinds.Production && await ProductionClashAsync(station.ShopId, r.ProductionDate, r.ShiftCode, r.Payload, r.SubmissionId, null))
                    return Fail<SubmissionView>(ErrorKind.Conflict, "production_already_recorded", ClashMessage);
                if (await LeakRetestLockedAsync(s.Kind, r.Payload, s.SubmissionId, s.Current) is { } leakNow)
                    return Fail<SubmissionView>(ErrorKind.Validation, "leak_retest", leakNow);
                // R61 (Astra R60 H6) / R62 (Astra R61 H5): the month-end lock again, inside the transaction, AFTER the replay rule (a copy
                // of this request already committed is still answered as a replay) and after every lock the write needs (shift, id,
                // wheel), at the instant both records are stamped with: a rebook that waited across the lock point is refused
                var now = Now;
                foreach (var day in rebookDays)
                    if (await MonthFinalAtAsync(day, now)) return Fail<SubmissionView>(ErrorKind.Forbidden, "month_final", MonthFinal(day));
                foreach (var day in rebookDays)
                    if (await MonthClosedAtAsync(day, now)) return Fail<SubmissionView>(ErrorKind.Forbidden, "month_closed", MonthClosed(day));
                // R114: the lock can span the allocation deadline. Preserve the replay branch above.
                if (_options.SupervisedTrial && !await ReadyForTrialAsync(r.ProductionDate, now))
                    return Fail<SubmissionView>(ErrorKind.Conflict, "trial_not_ready", TrialNotReady);
                if (_options.Maker?.Check(_options, station.Stage, s.Kind, r.Payload, r.ProductionDate, null, now) is string issue)
                    return Fail<SubmissionView>(ErrorKind.Validation, "maker_workflow", issue);
                var fresh = new Submission
                {
                    SubmissionId = r.SubmissionId, Kind = s.Kind, StationCode = station.Code, ShopId = station.ShopId, ProductionDate = r.ProductionDate, ShiftCode = r.ShiftCode,
                    CreatedBy = u.Id, CreatedAt = now, Status = SubmissionStatus.Submitted, CurrentVersion = 1,
                    Reason = $"Rebooked from entry {id} ({s.StationCode} · {s.ProductionDate:yyyy-MM-dd} · shift {s.ShiftCode})",
                    Versions = [new SubmissionVersion(1, r.Payload, u.Id, now, note)],
                };
                if (!await _store.TryInsertAsync(fresh)) throw new RebookAbort(Fail<SubmissionView>(ErrorKind.Conflict, "submission_id_reused", "This entry number is already used by another entry."));
                // R57 (Astra R56 M6): the maker's note is stored once, on the new entry; the Void names only where it went
                var close = new SubmissionDecision(s.CurrentVersion, Decisions.Void, u.Id, now, $"Rebooked at {where}.", null, r.SubmissionId);
                if (!await _store.TryDecideAsync(id, SubmissionStatus.Returned, s.CurrentVersion, close, SubmissionStatus.Voided))
                    throw new RebookAbort(Fail<SubmissionView>(ErrorKind.Conflict, "decided_meanwhile", "This entry changed meanwhile. Refresh to see it."));
                return ServiceResult<SubmissionView>.Ok(V((await _store.GetAsync(r.SubmissionId))!));
            });
        }
        catch (RebookAbort a)   // the transaction is rolled back: neither the new entry nor the Void is kept
        {
            // R58 (Astra R57 M4): two copies of the same request racing (a retry while the first is still being written) are one
            // request: the one that lost reads again and gets the same answer a later retry would get, not "number already used"
            if (await _store.GetAsync(r.SubmissionId) is { } won && await _store.GetAsync(id) is { } latest && Replay(latest, won, r, note) is { } replay) return replay;
            return a.Result;
        }
    }

    /// <summary>R57/R58: the one replay rule of a rebook. A new number already linked from this original answers only the SAME request
    /// (same source version, station, day, shift, values and note, as first stored) with the stored entry; a changed request is refused
    /// with where the entry already is. Null when the number is not this original's replacement.</summary>
    private ServiceResult<SubmissionView>? Replay(Submission s, Submission already, RebookRequest r, string? note)
    {
        if (!(IsRebooked(s) && s.Decisions.Last(d => d.Decision == Decisions.Void) is { } link && link.DuplicateOf == already.SubmissionId)) return null;
        var first = already.Versions.OrderBy(v => v.VersionNo).First();
        var same = link.VersionNo == r.ExpectedVersion && already.StationCode == r.StationCode && already.ProductionDate == r.ProductionDate && already.ShiftCode == r.ShiftCode
                   && ApprovalSignature.PayloadHash(WithoutProof(first.Payload)) == ApprovalSignature.PayloadHash(WithoutProof(r.Payload))
                   && string.Equals(first.Note is { Length: > 0 } fn ? fn : null, note, StringComparison.Ordinal);
        return same ? ServiceResult<SubmissionView>.Ok(V(already)) : RebookedElsewhere("rebook_differs", already,
            "This entry was already booked again at {0} · {1} · shift {2} (entry {3}). Your change was not made. To change it, correct that entry.");
    }

    /// <summary>The most entries one page of the review summary holds (R57: further pages follow the last entry of the page).</summary>
    public const int SummaryCap = 2000;

    /// <summary>The longest note a version or decision keeps (db/19: nvarchar(500)).</summary>
    public const int NoteMax = 500;

    /// <summary>R57: a rebook refused because the entry already went elsewhere; the place and number are in the arguments.</summary>
    private static ServiceResult<SubmissionView> RebookedElsewhere(string code, Submission at, string message)
    {
        string[] args = [at.StationCode, at.ProductionDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), at.ShiftCode, at.SubmissionId.ToString()];
        return Fail<SubmissionView>(ErrorKind.Conflict, code, string.Format(System.Globalization.CultureInfo.InvariantCulture, message, args), args);
    }

    private sealed class RebookAbort(ServiceResult<SubmissionView> result) : Exception("rebook aborted") { public ServiceResult<SubmissionView> Result { get; } = result; }

    public async Task<ServiceResult<SubmissionView>> DecideAsync(CurrentUser u, Guid id, DecideRequest r)
    {
        await BindAllocationClockAsync();
        var s = await _store.GetAsync(id);
        if (s is null || !await MayReadAsync(u, s)) return Fail<SubmissionView>(ErrorKind.NotFound, "not_found", "Entry not found.");
        if (Decisions.IsOutcome(r.Decision)) return await ReworkOutcomeAsync(u, s, r);
        var note1 = r.Note?.Trim() is { Length: > 0 } n ? n : null;
        // R64 (Astra R63 H1): an ordinary decision's note never takes the form a group decision writes ("Group <32 hex> ("), so a note
        // typed from now on can never be read as group evidence (notes written before R64 can: the lookup says so, Basis)
        if (note1 is not null && GroupNoteForm.IsMatch(note1)) return Fail<SubmissionView>(ErrorKind.Validation, "note_group_form", "A note cannot start with the word Group followed by a group number: that form is kept for group decisions.");
        // R61 (Astra R60 H5): approving a leak-test amendment checks its wheel again under the wheel's lock, in the decision's transaction
        if (IsLeakAmendment(s) && r.Decision == Decisions.Approve)
        {
            var leakRoot = await RootOfAsync(s);
            // R65 (Astra R64 leak race): the chain's lock first (shared with corrections of its amendments), then the wheel's.
            return await _store.InChainAsync(ChainKey(leakRoot.SubmissionId), async () =>
            {
                var (e2, d2, st2) = await CheckDecisionAsync(u, s, r, Now, note1);
                if (e2 is not null) return ServiceResult<SubmissionView>.Fail(e2);
                if (await OvertakenAsync(s, leakRoot) is { } gone) return ServiceResult<SubmissionView>.Fail(gone);
                if (await AmendmentLeakAsync(s, locked: true) is { } leakNow) return Fail<SubmissionView>(ErrorKind.Validation, "leak_retest", leakNow);
                // R126: checked and stamped again after the wait for the wheel, as a save is (R62): the month can become final meanwhile
                (e2, d2, st2) = await CheckDecisionAsync(u, s, r, Now, note1);
                if (e2 is not null) return ServiceResult<SubmissionView>.Fail(e2);
                if (_hook?.BeforeDecisionWrite is { } waiting) await waiting();
                if (!await _store.TryDecideAsync(id, s.Status, s.CurrentVersion, d2!, st2!))
                {
                    var now2 = (await _store.GetAsync(id))!;
                    return Fail<SubmissionView>(ErrorKind.Conflict, "decided_meanwhile", $"Another decision was recorded first: {V(now2).StatusText.ToLowerInvariant()} (version {now2.CurrentVersion}).", V(now2).StatusText, now2.CurrentVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                return ServiceResult<SubmissionView>.Ok(V((await _store.GetAsync(id))!));
            });
        }
        // R64 (Astra R63 M4): approving an amendment or reversal of a rework booking changes the booking a PASS/FAIL is recorded
        // against: it takes the chain's lock, so a result is never recorded against an amendment that stopped being in force meanwhile
        // R65 (Astra R64 leak race): so does approving a reversal of a leak test (it also changes the wheel in force)
        if (s.Kind is RegisterKinds.Rework or RegisterKinds.LeakTest && s.AmendsSubmissionId is not null && r.Decision == Decisions.Approve)
        {
            var root = await RootOfAsync(s);
            // R75 (Astra R74 H1): a welding amendment is checked again under the chain's lock against the booking in force NOW, so two
            // pending amendments of a three-weld booking (to 1, then back to 3) cannot both be approved
            return await _store.InChainAsync(ChainKey(root.SubmissionId), () => DecideNowAsync(async () =>
            {
                var cur = await _store.GetAsync(id) ?? s;
                if (await OvertakenAsync(cur, root) is { } gone) return gone;
                if (cur.IsReversal) return null;
                var inForceNow = await WeldBaseAsync(cur, cur.SubmissionId);
                // This branch owns the chain lock for rework. Recheck maker rules here too,
                // before a pending historical note can displace a traced amendment.
                if (WeldRules.Check(_options, cur.Kind, cur.Current, inForceNow) is null)
                    return cur.Kind == RegisterKinds.Rework && _options.Maker != null
                        ? await AmendmentRulesNowAsync(cur) : null;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                string n = (cur.Current.Operations ?? 0).ToString(inv), m = (inForceNow?.Operations ?? 0).ToString(inv);
                return new ServiceError(ErrorKind.Conflict, "approval_weld_count", WeldRules.AtApproval(n, m), [n, m]);
            }));
        }
        // R84 (Astra R83 follow-up M1): approving a rejection amendment makes its booking the one in force. Its booking rules (one
        // wheel per punch, the cavity HOLD rule, the Machine Shop casting date, the casting checks) are checked again under the chain's
        // lock against the booking in force NOW, as at submission: an older pending amendment that kept an unreadable cavity cannot be
        // approved after another amendment established the die, so the corrected die and the approved figures stay in force.
        // A reversal also changes what is in force. Serialize it on the same chain before sampling the decision time.
        if (s.Kind == RegisterKinds.Rejection && s.AmendsSubmissionId is not null && r.Decision == Decisions.Approve)
        {
            var root = await RootOfAsync(s);
            return await _store.InChainAsync(ChainKey(root.SubmissionId), () => DecideNowAsync(async () =>
                await _store.GetAsync(id) is { } cur && await OvertakenAsync(cur, root) is { } gone ? gone : await AmendmentRulesNowAsync(await _store.GetAsync(id) ?? s)));
        }
        // R65 (Astra R64 H1): approving a production amendment makes its count the one in force. It is checked again, under the same
        // shop-shift lock new counts are booked under, against the production recorded for that machine and shift since the amendment
        // was made: 42 reversed, a reinstatement of 42 pending, and a new 42 booked and approved meanwhile, then the reinstatement
        // approved, gave 84. Now the approval is refused (approval_production_clash) and nothing is approved.
        // R128: under the chain's lock too (shop-shift first, then the chain, as a save takes them), and a reversal takes both, so a change
        // and a cancellation of one count are always decided one after the other.
        if (s.Kind == RegisterKinds.Production && s.AmendsSubmissionId is not null && r.Decision == Decisions.Approve)
        {
            var root = await RootOfAsync(s);
            return await _store.InShiftLockAsync(s.ShopId, s.ProductionDate, s.ShiftCode, () => _store.InChainAsync(ChainKey(root.SubmissionId), () => DecideNowAsync(async () =>
            {
                if (!s.IsReversal && _hook?.BeforeApprovalClash is { } waiting) await waiting();
                var cur = await _store.GetAsync(id) ?? s;
                if (await OvertakenAsync(cur, root) is { } gone) return gone;
                if (s.IsReversal) return null;
                return await ProductionClashAsync(s.ShopId, s.ProductionDate, s.ShiftCode, cur.Current, s.SubmissionId, s.AmendsSubmissionId)
                    ? new ServiceError(ErrorKind.Conflict, "approval_production_clash", ApprovalClashMessage) : null;
            })));
        }
        // R128: every other kind of booking (a transfer, a WIP count) follows the same order
        if (s.AmendsSubmissionId is not null && r.Decision == Decisions.Approve)
        {
            var root = await RootOfAsync(s);
            return await _store.InChainAsync(ChainKey(root.SubmissionId), () => DecideNowAsync(async () => await OvertakenAsync(await _store.GetAsync(id) ?? s, root)));
        }
        // R128: "this is a copy of that entry". Two people can each remove one of two copies at the same moment and lose the wheel, so
        // the removals of a shop go one after the other, and the entry that is kept is read again when it is this one's turn.
        if (r.Decision == Decisions.Void)
            // R129: under the chain's lock of the entry that is kept too, so it is not cancelled at the same moment
            return await _store.InChainAsync("qr-register-void:" + s.ShopId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                () => r.DuplicateOf is Guid kept ? _store.InChainAsync(ChainKey(kept), () => DecideNowAsync()) : DecideNowAsync());
        return await DecideNowAsync();
        async Task<ServiceResult<SubmissionView>> DecideNowAsync(Func<Task<ServiceError?>>? recheck = null)
        {
            var (err, d, newStatus) = await CheckDecisionAsync(u, s, r, Now, note1);
            if (err is not null) return ServiceResult<SubmissionView>.Fail(err);
            if (recheck is not null && await recheck() is { } refused) return ServiceResult<SubmissionView>.Fail(refused);
            if (_hook?.BeforeDecisionWrite is { } waiting) await waiting();
            if (!await _store.TryDecideAsync(id, s.Status, s.CurrentVersion, d!, newStatus!))
            {
                var now = (await _store.GetAsync(id))!;
                return Fail<SubmissionView>(ErrorKind.Conflict, "decided_meanwhile", $"Another decision was recorded first: {V(now).StatusText.ToLowerInvariant()} (version {now.CurrentVersion}).", V(now).StatusText, now.CurrentVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            return ServiceResult<SubmissionView>.Ok(V((await _store.GetAsync(id))!));
        }
    }

    /// <summary>R128: a change made BEFORE its booking was cancelled does not bring the booking back when it is approved afterwards: the
    /// person who made it did not know of the cancellation. A change made after the cancellation restores the booking on purpose and
    /// stays allowed (R63). Read under the chain's lock, which every approval of a change or cancellation takes.
    /// R129: the change is as old as its FIRST version. Correcting it after the cancellation gave it a new time and brought the booking back.</summary>
    /// <remarks>R129: the same holds the other way round. A cancellation requested before the booking was cancelled and restored does not cancel
    /// it again, a change does not replace the values of a change that was made after it, and a booking is not cancelled when its copy was
    /// removed in the meantime, trusting this one to stay.</remarks>
    private async Task<ServiceError?> OvertakenAsync(Submission change, Submission root)
    {
        if (change.AmendsSubmissionId is null) return null;
        var made = Made(change); var chain = await _store.ChainAsync(root.SubmissionId);
        if (OvertakenBy(change, chain) is { } gone) return gone;
        if (!change.IsReversal || !InForce(root, chain)) return null;   // cancelled already: a second approval changes no figure
        var removed = await _store.ListAsync(new RegisterQuery([root.ShopId], root.ProductionDate, root.ProductionDate, root.ShiftCode, SubmissionStatus.Voided, null, 0, Kind: root.Kind));
        return removed.Any(c => c.Decisions.LastOrDefault(d => d.Decision == Decisions.Void) is { } v && v.DuplicateOf == root.SubmissionId && v.DecidedAt > made)
            ? new ServiceError(ErrorKind.Conflict, "approval_copy_removed", CopyRemoved) : null;
    }
    private static SubmissionVersion FirstRequest(Submission s) => s.Versions.MinBy(v => v.VersionNo)!;
    private static DateTime Made(Submission s) => FirstRequest(s).SubmittedAt;
    private static long RequestOrder(Submission s) => FirstRequest(s).RequestOrder;
    private static bool LaterRequest(Submission other, Submission pending)
    {
        var a = RequestOrder(other); var b = RequestOrder(pending);
        if (a > 0 && b > 0) return a > b;
        // Ambiguous legacy ties must not silently replace a posted value.
        return Made(other) >= Made(pending);
    }
    private static bool ApprovedSince(Submission other, Submission pending) =>
        FirstRequest(pending).ApprovedThrough is long seq && other.ApprovalSeq > 0
            ? other.ApprovalSeq > seq : other.ApprovedAt > Made(pending);
    private static ServiceError? OvertakenBy(Submission change, IEnumerable<Submission> chain)
    {
        var approved = chain.Where(c => c.SubmissionId != change.SubmissionId && c.AmendsSubmissionId is not null && c.Status == SubmissionStatus.Approved && c.ApprovedAt is not null).ToList();
        if (!change.IsReversal)
            return approved.Any(c => c.IsReversal && ApprovedSince(c, change)) ? new ServiceError(ErrorKind.Conflict, "approval_reversed_since", ReversedSince)
                : approved.Any(c => !c.IsReversal && LaterRequest(c, change)) ? new ServiceError(ErrorKind.Conflict, "approval_newer_change", NewerChange) : null;
        return approved.Any(c => c.IsReversal && ApprovedSince(c, change)) && !approved.OrderBy(c => c.ApprovedAt).ThenBy(c => c.ApprovalSeq).Last().IsReversal
            ? new ServiceError(ErrorKind.Conflict, "approval_restored_since", RestoredSince) : null;
    }
    /// <summary>R129: the requests that were sent back and leave nobody anything to do: a cancellation (it was declined and the booking counts on;
    /// there is nothing in it to correct) and a change that was overtaken (it can be neither corrected nor approved). Counted as "returned for
    /// correction", they kept their shift from ever being closed. A change that can still be corrected stays open.</summary>
    public static IReadOnlySet<Guid> Settled(IReadOnlyCollection<Submission> records)
    {
        var back = records.Where(s => s.Status == SubmissionStatus.Returned && s.AmendsSubmissionId is not null).ToList();
        if (back.Count == 0) return new HashSet<Guid>();
        var parents = records.Where(s => s.AmendsSubmissionId is not null).GroupBy(s => s.SubmissionId).ToDictionary(g => g.Key, g => g.First().AmendsSubmissionId!.Value);
        Guid Root(Guid id) { var seen = new HashSet<Guid>(); while (seen.Add(id) && parents.TryGetValue(id, out var up)) id = up; return id; }
        var chains = records.Where(s => s.AmendsSubmissionId is not null).ToLookup(s => Root(s.SubmissionId));
        return back.Where(s => s.IsReversal || OvertakenBy(s, chains[Root(s.SubmissionId)]) is not null).Select(s => s.SubmissionId).ToHashSet();
    }
    private static bool InForce(Submission root, IEnumerable<Submission> chain) => PostedView.ResolveStages(chain.Append(root).DistinctBy(s => s.SubmissionId)).Any(f => f.SubmissionId == root.SubmissionId);
    public const string NewerChange = "A newer change of this booking is already approved, so this older change was not approved and the newer values stay. Return it. If the booking is still wrong, record a new change.";
    public const string RestoredSince = "This booking was cancelled and then restored after this cancellation was requested, so it was not cancelled again. Return the request. If the booking should still be cancelled, request it again.";
    public const string CopyRemoved = "Another entry was removed as a copy of this booking after this cancellation was requested, so the booking was not cancelled: the wheel would be counted nowhere. Return the request. If the booking should still be cancelled, request it again.";
    public const string ReversedSince = "This booking was cancelled after this change was made, so the change was not approved and the booking stays cancelled. Return the change. If the booking should count again, record a new change.";
    public const string CorrectionOvertaken = "This request is older than what was approved for this booking since, so it can no longer be corrected. If the booking is still wrong, record a new change or cancellation.";
    public const string CorrectionReversedSince = "This booking was cancelled after this change was made, so the change can no longer be corrected and the booking stays cancelled. If the booking should count again, record a new change.";

    /// <summary>R84 (Astra R83 follow-up M1): the booking rules of a rejection amendment, checked again when it is approved, against
    /// the booking in force at that moment (the chain's lock is held by the caller). Null when the amendment still keeps them.</summary>
    private async Task<ServiceError?> AmendmentRulesNowAsync(Submission cur)
    {
        if (cur.IsReversal || cur.AmendsSubmissionId is not Guid up || await _store.GetAsync(up) is not { } target) return null;
        var inForceNow = await WeldBaseAsync(target, cur.SubmissionId);
        if (_options.StageTraceability && cur.Kind == RegisterKinds.Rejection && cur.Current.MachineId == null && !Stages.NoMachine(cur.Current.DetectionStage) &&
            !RegisterValidation.HistoricalNote(cur.Current,inForceNow))
            return new ServiceError(ErrorKind.Conflict, "approval_rules", AmendmentLost);
        var errors = PunchRules.Check(_options, cur.Kind, cur.Current, inForceNow);
        if (errors.Count > 0) return new ServiceError(ErrorKind.Conflict, "approval_rules", AmendmentLost + " " + string.Join(" ", errors));
        if ((await _store.GetStationsAsync()).FirstOrDefault(x => x.Code == cur.StationCode) is { } station
            && await CheckCastingAsync(station, cur.Kind, cur.Current, cur.ProductionDate, cur.ShiftCode, inForceNow,
                // R112: judged at the time this version was written, so a morning entry made under the previous allocation stays valid
                writtenAt: cur.Versions.FirstOrDefault(v => v.VersionNo == cur.CurrentVersion)?.SubmittedAt) is { } bad)
            return bad.Code == "shift_calendar_unavailable" ? new ServiceError(ErrorKind.Unavailable, bad.Code, bad.Message, bad.Args)
                : new ServiceError(ErrorKind.Conflict, "approval_rules", AmendmentLost + " " + bad.Message, [bad.Code]);
        return null;
    }
    public const string AmendmentLost = "This amendment can no longer be approved: the booking in force changed after it was made, and against that booking it breaks a booking rule. Nothing was approved; the figures in force are unchanged.";

    /// <summary>R64 (Astra R63 M3): the no-retest rule for a correction. A correction of an ordinary entry is judged against the entry
    /// as it stands (a correction that keeps its wheel is allowed). A correction of a pending leak-test AMENDMENT is judged as the
    /// amendment is at submission and approval (R63): against the booking IN FORCE that it amends, with every row of that booking's
    /// chain (its own history) left out. R63 compared it with the amendment's own current wheel and left out only the amendment, so
    /// A amended to B, corrected back to A, met the original FAIL on A (its own booking) and was refused as a retest.</summary>
    private async Task<string?> CorrectionLeakAsync(Submission s, RegisterPayload p, bool locked)
    {
        if (s.AmendsSubmissionId is Guid up && !s.IsReversal && s.Kind == RegisterKinds.LeakTest && await _store.GetAsync(up) is { } target)
        {
            // R65 (Astra R64 leak race): when locked, the booking in force is read under the chain's lock, which an approval of another
            // amendment of this booking also takes before it changes what is in force; then the destination wheel's lock (chain first)
            if (locked)
            {
                await HoldChainOfAsync(target);
                if (_hook?.CorrectionAfterChainLock is { } waiting) await waiting();
            }
            var (inForce, own) = await InForceAsync(target, s.SubmissionId);
            return locked ? await LeakRetestLockedAsync(s.Kind, p, target.SubmissionId, inForce, s.SubmissionId, own)
                          : await LeakRetestAsync(s.Kind, p, target.SubmissionId, inForce, s.SubmissionId, own);
        }
        return locked ? await LeakRetestLockedAsync(s.Kind, p, s.SubmissionId, s.Current) : await LeakRetestAsync(s.Kind, p, s.SubmissionId, s.Current);
    }

    /// <summary>R65 (Astra R64 M3): a machine check that could not be made because the shift table could not be read is retryable
    /// (HTTP 503): the tablet keeps the request and its number and sends it again; every other refusal of the check is final (400).</summary>
    private static ErrorKind KindOf(string checkCode) => checkCode == "shift_calendar_unavailable" ? ErrorKind.Unavailable : ErrorKind.Validation;

    /// <summary>R65 (Astra R64 leak race): takes the lock of the amendment chain <paramref name="member"/> belongs to (its original
    /// booking's), inside the caller's transaction. Always true (so it can sit in a condition).</summary>
    private async Task<bool> HoldChainOfAsync(Submission member)
    {
        await _store.HoldKeyAsync(ChainKey((await RootOfAsync(member)).SubmissionId));
        return true;
    }

    private static bool IsLeakAmendment(Submission s) => s.AmendsSubmissionId is not null && !s.IsReversal && s.Kind == RegisterKinds.LeakTest;

    /// <summary>R61 (Astra R60 H5): the no-retest rule for a leak-test amendment that moves the result to another wheel, checked again
    /// when the amendment becomes effective (approval): a FAIL recorded on the new wheel since the amendment was made refuses it. The
    /// original entry and the amendment itself are not "earlier" tests.</summary>
    private async Task<string?> AmendmentLeakAsync(Submission amendment, bool locked)
    {
        if (!IsLeakAmendment(amendment) || await _store.GetAsync(amendment.AmendsSubmissionId!.Value) is not { } target) return null;
        // R63 (Astra R62 H4): against the booking in force at approval (under the destination wheel's lock when locked)
        var (inForce, own) = await InForceAsync(target, amendment.SubmissionId);
        return locked ? await LeakRetestLockedAsync(amendment.Kind, amendment.Current, target.SubmissionId, inForce, amendment.SubmissionId, own)
                      : await LeakRetestAsync(amendment.Kind, amendment.Current, target.SubmissionId, inForce, amendment.SubmissionId, own);
    }

    /// <summary>
    /// R59 revised (plant rule, 7 Dec): the Section Incharge (the verifier of the shop that booked the rework) records whether the
    /// rework PASSED or FAILED, with who and when. It is kept apart from Correct Entry / Wrong Entry (was it booked right?): the
    /// entry's status does not change and no figure changes. A wheel scrapped after a failed rework is booked as a rejection where it
    /// is found (for example at FI, on the FI date and shift); the operations stay counted. Final Inspection is not the default signer.
    /// One result per version: the same press again is answered with the result already recorded; a different result needs a
    /// correction of the booking first (a new version).
    /// </summary>
    /// <summary>R70: a decision note as stored and compared: trimmed, and null when empty.
    /// R71 (Astra R70 L1): trimmed of exactly <see cref="NoteSpace"/>, the same characters the tablet trims (register.js OC_SPACE), so
    /// an honest receipt never reads as another note (.NET's Trim() also trimmed U+0085, which JavaScript keeps, and kept U+FEFF).</summary>
    private static string? NoteOf(string? note) => note?.Trim(NoteSpace) is { Length: > 0 } n ? n : null;
    /// <summary>R71 (Astra R70 L1): the characters a rework note is trimmed of, on the server and on the tablet alike: U+0009–U+000D,
    /// U+0020, U+0085, U+00A0, U+1680, U+2000–U+200A, U+2028, U+2029, U+202F, U+205F, U+3000 and U+FEFF. Case and inner spaces are kept.</summary>
    public static readonly char[] NoteSpace =
    [
        '\u0009', '\u000A', '\u000B', '\u000C', '\u000D', '\u0020', '\u0085', '\u00A0', '\u1680',
        '\u2000', '\u2001', '\u2002', '\u2003', '\u2004', '\u2005', '\u2006', '\u2007', '\u2008', '\u2009', '\u200A',
        '\u2028', '\u2029', '\u202F', '\u205F', '\u3000', '\uFEFF',
    ];

    private async Task<ServiceResult<SubmissionView>> ReworkOutcomeAsync(CurrentUser u, Submission s, DecideRequest r)
    {
        if (s.Kind != RegisterKinds.Rework) return Fail<SubmissionView>(ErrorKind.Validation, "outcome_rework_only", "A rework result (PASS or FAIL) is recorded on a rework booking only.");
        // R61 (Astra R60 M1): never on an amendment or reversal row: the result belongs to the rework booking itself
        if (s.AmendsSubmissionId is not null || s.IsReversal) return Fail<SubmissionView>(ErrorKind.Validation, "outcome_rework_only", "A rework result is recorded on the rework booking itself, not on an amendment or reversal.");
        if (RoleOf(u) != RegisterRoles.QualityManager) return Fail<SubmissionView>(ErrorKind.Forbidden, "outcome_section_incharge", "The Section Incharge (verifier) of this shop records the rework result.");
        if (!await MayReviewAsync(u, s.ShopId, s.ProductionDate, s.ShiftCode)) return Fail<SubmissionView>(ErrorKind.Forbidden, "not_reviewer", "You do not review this shop and shift.");
        if (s.CreatedBy == u.Id || s.Versions.Any(v => v.SubmittedBy == u.Id)) return Fail<SubmissionView>(ErrorKind.Forbidden, "self_approval", "You cannot record the result of rework you booked or changed.");
        var note = NoteOf(r.Note);
        if (note is { Length: > NoteMax }) return Fail<SubmissionView>(ErrorKind.Validation, "note_too_long", $"Keep the note to {NoteMax} characters.", NoteMax.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // R65 (Astra R64 H4): the shown booking is named exactly: an amendment with its version (the booking itself: no amendment)
        // R66 (Astra R65 M5): both or neither: an amendment with its version, or neither for the rework booking as booked. A version
        // without an amendment (or an amendment without its version) is refused, never read as some other booking or version
        if ((r.EffectiveId is null) != (r.EffectiveVersion is null) || r.EffectiveId == Guid.Empty)
            return Fail<SubmissionView>(ErrorKind.Validation, "outcome_effective_version", "Refresh the list: the booking shown is named incompletely (an amendment and its version go together, and neither is sent for the booking as booked), so the result cannot be bound to it. Nothing was recorded.");
        string Pf(string decision) => decision == Decisions.ReworkPass ? "PASS" : "FAIL";
        static string Id(Guid? g) => g?.ToString("D") ?? "";
        static string Ver(int? v) => v?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
        // the shown booking as stored with a result: the amendment and its version, or the rework booking itself at the version pressed
        var shownId = r.EffectiveId ?? s.SubmissionId;
        var shownVersion = r.EffectiveId is null ? r.Version : r.EffectiveVersion!.Value;
        // R70 (Astra R69 H1): a result already recorded for the version PRESSED answers a request for an earlier version before the
        // status and version checks. A lost reply, a correction to a new version, then the same press sent again: the server stores
        // one result per version and never changes it, so the stored result is the answer (a replay when it is this signer's own press:
        // same result, booking shown and note), never "stale version", which would read as "not recorded". Results are only added,
        // never removed, so this read needs no lock; scope (not_reviewer) and role were checked above
        // R71 (Astra R70 M1): for the version PRESSED whatever the booking's version now: a PASS stored on v1, the booking returned
        // and still at v1, and the same press sent again was answered outcome_closed. A stored result is an immutable receipt: a
        // returned, rejected or closed booking (or a closed month) does not change it, so it answers first; a new write is still
        // checked for eligibility below and again under the chain's lock
        if (StoredFor(s) is { } earlier)
            return await RecordedAsync(s, earlier);
        if (s.Status is not (SubmissionStatus.Submitted or SubmissionStatus.Verified or SubmissionStatus.Approved))
            return Fail<SubmissionView>(ErrorKind.Conflict, "outcome_closed", $"This booking is {V(s).StatusText.ToLowerInvariant()}; no rework result is recorded on it.", V(s).StatusText);
        if (r.Version != s.CurrentVersion) return Fail<SubmissionView>(ErrorKind.Conflict, "stale_version", $"You reviewed version {r.Version}; the entry is now at version {s.CurrentVersion}. Review the new version.", r.Version.ToString(System.Globalization.CultureInfo.InvariantCulture), s.CurrentVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var d = new SubmissionDecision(s.CurrentVersion, r.Decision, u.Id, Now, note, null, null, EffectiveId: shownId, EffectiveVersion: shownVersion);
        // R64 (Astra R63 M4): the result is bound to the booking as the Section Incharge saw it, read again under the chain's lock
        // (amendment approvals of a rework take it too). R65 (Astra R64 H4, M5): under that same lock, and before anything else, a
        // result already recorded for this version answers the request: a replay only when it is the same signer, the same result
        // AND the same booking (the binding is stored with the result, db/25); then the amendment in force must be the one shown,
        // and its author never records its result
        var bound = await _store.InChainAsync(ChainKey(s.SubmissionId), async () =>
        {
            var now = await _store.GetAsync(s.SubmissionId) ?? s;
            var eff = await EffectiveOfAsync(now);
            // R71 (Astra R70 M1): the result of the version pressed, read again under the lock whatever the version now (a correction
            // between the first read and this one no longer hides a result stored on the version pressed)
            if (StoredFor(now) is { } done)
                return (Result: await RecordedAsync(now, done), Eff: eff);
            if (eff?.SubmissionId != r.EffectiveId || (eff is not null && eff.Version != r.EffectiveVersion))
                return (Result: BookingChanged(eff), Eff: eff);
            if (eff?.Authors is { } authors && authors.Contains(u.Id))
                return (Result: Fail<SubmissionView>(ErrorKind.Forbidden, "outcome_amender", "You made the amendment in force for this rework booking, so another eligible Section Incharge records its result. Nothing was recorded."), Eff: eff);
            if (_hook?.BeforeDecisionWrite is { } waiting) await waiting();
            var write = await _store.TryAddOutcomeAsync(s.SubmissionId, s.CurrentVersion, d);
            return (Result: write == OutcomeWrite.Added ? null : await NotAddedAsync(write), Eff: eff);
        });
        if (bound.Result is { } answered) return answered;
        var saved = (await _store.GetAsync(s.SubmissionId))!;
        return ServiceResult<SubmissionView>.Ok(await WithOutcomesAsync(V(saved) with { Effective = bound.Eff }, saved));

        // R71 (Astra R70 M1): the rework result stored for the version PRESSED (r.Version), whatever the booking's version and status now
        SubmissionDecision? StoredFor(Submission b) => b.Decisions.FirstOrDefault(x => Decisions.IsOutcome(x.Decision) && x.VersionNo == r.Version);

        // a stale tablet is told which booking it showed and which is in force now (empty: the rework booking as booked)
        ServiceResult<SubmissionView> BookingChanged(EffectiveBooking? eff) =>
            Fail<SubmissionView>(ErrorKind.Conflict, "outcome_booking_changed", "This rework booking was amended since the list was read: it now stands differently. Nothing was recorded. Refresh the list and record the result against the booking as it stands now.",
                Id(r.EffectiveId), r.EffectiveId is null ? "" : Ver(r.EffectiveVersion), Id(eff?.SubmissionId), Ver(eff?.Version));

        // one result per version (the plant's rule): the stored result is the answer. The same signer, result and booking is a replay
        // and is given the result's own binding; anything else is told what was recorded and against which booking.
        // R66 (Astra R65 H1, M6): the binding is established first (BindingOfAsync): one that cannot be is "Binding unknown" (never
        // the amendment in force now), and only a binding stored with the result (db/25) answers a replay as recorded
        async Task<ServiceResult<SubmissionView>> RecordedAsync(Submission now, SubmissionDecision done)
        {
            var b = await BindingOfAsync(now, done);
            if (!b.Known)
                // R67 (Astra R66 L1): the HOD is told that the booking and version could not be established, and why only when known
                return Fail<SubmissionView>(ErrorKind.Conflict, "outcome_binding_unknown", $"The rework result of version {done.VersionNo} is already recorded: {Pf(done.Decision)}, but the booking and version it was recorded against could not be established.{BindingReasons.Sentence(b.Reason)} Binding unknown: the HOD reconciles it against the review list. Nothing was recorded now.",
                    Pf(done.Decision), Ver(done.VersionNo), b.Reason ?? "");
            var boundId = b.Amendment?.SubmissionId;
            var same = b.Stored && b.Id == shownId && b.Version == shownVersion && done.Decision == r.Decision && done.DecidedBy == u.Id;
            // R70 (Astra R69 M1): a replay is the same press: the note too. The same signer, result and booking with another note is
            // told that the result is recorded with a different note (one result per version: the note is not changed afterwards)
            if (same && NoteOf(done.Note) == note)
                return ServiceResult<SubmissionView>.Ok(await WithOutcomesAsync(V(now) with { Effective = b.Amendment }, now));
            if (same)
                return Fail<SubmissionView>(ErrorKind.Conflict, "outcome_recorded", $"The rework result of version {done.VersionNo} is already recorded: {Pf(done.Decision)}, by you, against the same booking, but with a different note. One result is kept per version and its note is not changed. Nothing was recorded now.",
                    Pf(done.Decision), Id(boundId), boundId is null ? "" : Ver(b.Version), "note");   // R70: the 4th value says the note differs
            return Fail<SubmissionView>(ErrorKind.Conflict, "outcome_recorded", $"The rework result of version {done.VersionNo} is already recorded: {Pf(done.Decision)}{(boundId is null ? $", against the booking as booked (version {b.Version})" : $", against amendment {boundId:D} version {b.Version}")}. A different result needs a correction of the booking first.",
                Pf(done.Decision), Id(boundId), boundId is null ? "" : Ver(b.Version));
        }

        // R60 (Astra R59 H1/H2): the result is appended under the booking row's lock, without updating the booking (an approved
        // booking stays exactly as signed), and the database keeps one result per version whatever its kind (db/23): of PASS and
        // FAIL pressed at once by two Section Incharges, one is stored and the other is shown the stored one
        async Task<ServiceResult<SubmissionView>> NotAddedAsync(OutcomeWrite write)
        {
            var now = (await _store.GetAsync(s.SubmissionId))!;
            if (StoredFor(now) is { } done)   // R71 (Astra R70 M1): by the version pressed
                return await RecordedAsync(now, done);
            // R61 (Astra R60 M1): same version, still awaiting or approved, but not eligible: an approved reversal removed the booking
            if (write == OutcomeWrite.Changed && now.CurrentVersion == s.CurrentVersion && now.Status == s.Status)
                return Fail<SubmissionView>(ErrorKind.Conflict, "outcome_closed", "This rework booking was reversed; no rework result is recorded on it.", "Reversed");
            return Fail<SubmissionView>(ErrorKind.Conflict, "decided_meanwhile", $"The booking changed first: {V(now).StatusText.ToLowerInvariant()} (version {now.CurrentVersion}).", V(now).StatusText, now.CurrentVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    public const int GroupMax = 200;
    private sealed class GroupAbort(ServiceError error) : Exception("aborted") { public ServiceError Error { get; } = error; }
    private sealed class GroupRecorded() : Exception("group recorded first");
    /// <summary>The note every decision of one group carries (each entry keeps its own decision record, signed for its own version).</summary>
    /// <summary>R67 (Astra R66 M1): the digest of a group record's request (its note as written on every member).</summary>
    private static string DigestOf(DecisionGroup g) => DecisionGroup.Digest(g.GroupId, g.Decision, g.Members, GroupNote(g.GroupId, g.MemberCount, g.Note), g.DecidedBy);
    public static string GroupNote(Guid groupId, int count, string? note) =>
        $"Group {groupId:N} ({count} {(count == 1 ? "entry" : "entries")})" + (string.IsNullOrWhiteSpace(note) ? "" : ": " + note.Trim());

    /// <summary>
    /// R59 revised (plant rule, 7 Dec): the Section Incharge verifies, and the HOD approves, a group of entries in one action. The
    /// screen sends the entries and the versions it showed; the server checks every entry again exactly as a single decision (reviewer,
    /// maker, verifier, version, status) and records each entry's own decision, in one transaction: all or nothing. One entry that
    /// changed, was decided meanwhile or may not be decided by this person refuses the whole group and is named. Only "Correct Entry"
    /// (Verify) and approval are grouped; a return needs its own reason, entry by entry.
    /// </summary>
    public async Task<ServiceResult<GroupDecideResult>> GroupDecideAsync(CurrentUser u, GroupDecideRequest r)
    {
        await BindAllocationClockAsync();
        // R62 (Astra R61 H1): every refusal names the group number it answers (an answer the tablet can tell from a proxy's), and a
        // refusal is final: the number is closed under its lock, so a copy of the request still on its way can never be recorded
        // after the refusal. A copy that was recorded first is answered from its record instead.
        var res = await GroupDecideOnceAsync(u, r);
        if (res.IsSuccess || r.GroupId == Guid.Empty) return Marked(res, r.GroupId);
        if (await _store.CloseGroupIdAsync(r.GroupId) is not null && res.Error!.Code is not ("group_id_reused" or "group_reconcile")) res = await GroupDecideOnceAsync(u, r);
        return Marked(res, r.GroupId);
    }

    public const string GroupReconcile = "Earlier decisions of yours were found under this group number, but they do not match this group exactly. Nothing new was decided now. Keep the group on this tablet and reconcile it with the HOD against the review list.";

    /// <summary>R62 (Astra R61 H1): the argument a group refusal carries, so the tablet knows the register itself answered for this number.</summary>
    public static string GroupMarker(Guid groupId) => "group:" + groupId.ToString("D");
    private static ServiceResult<T> Marked<T>(ServiceResult<T> res, Guid groupId) => res.IsSuccess || groupId == Guid.Empty ? res
        : ServiceResult<T>.Fail(res.Error! with { Args = [.. res.Error!.Args ?? [], GroupMarker(groupId)] });

    /// <summary>R62 (Astra R61 H1, H3): settles a group number the tablet still holds, for its signer: the group recorded under it (its
    /// receipt, without entry details the signer may no longer read), or, when none was recorded, the number is closed so that it is
    /// never recorded later ("not_recorded": final).
    /// R63 (Astra R62 H1): a number used before db/23 kept group records is answered from its decisions: the reconstructed receipt
    /// ("recorded", Historical) when they establish one group of this signer, else "reconcile"; never "not_recorded".
    /// R63 (Astra R62 H3): <paramref name="close"/> false is the read-only lookup (for a damaged record the tablet cannot bind to
    /// its signer): nothing is closed, and a number with nothing recorded under it answers "open" unless it is already closed.</summary>
    public async Task<ServiceResult<GroupSettleResult>> SettleGroupAsync(CurrentUser u, Guid groupId, bool close = true)
    {
        if (groupId == Guid.Empty) return Fail<GroupSettleResult>(ErrorKind.Validation, "group_id_required", "The group number is missing.");
        if (RoleOf(u) == RegisterRoles.None) return Marked(Fail<GroupSettleResult>(ErrorKind.Forbidden, "not_register_user", "You have no register role."), groupId);
        var g = close ? await _store.CloseGroupIdAsync(groupId) : await _store.GetDecisionGroupAsync(groupId);
        if (g is null)
        {
            if (await HistoricalGroupAsync(u, groupId) is { } h) return h.IsSuccess ? h : Marked(h, groupId);
            if (close || await _store.IsGroupIdReservedAsync(groupId)) return ServiceResult<GroupSettleResult>.Ok(new GroupSettleResult(groupId, GroupSettleResult.NotRecorded));
            return ServiceResult<GroupSettleResult>.Ok(new GroupSettleResult(groupId, GroupSettleResult.Open));
        }
        if (g.DecidedBy != u.Id) return Marked(Fail<GroupSettleResult>(ErrorKind.Conflict, "group_id_reused", "This group number was used by another person. Nothing of yours is recorded under it."), groupId);
        var (views, outOfScope) = await GroupViewsAsync(u, g.Members);
        return ServiceResult<GroupSettleResult>.Ok(new GroupSettleResult(groupId, GroupSettleResult.Recorded, g.Decision, true, views, g.Members, outOfScope,
            DecidedBy: g.DecidedBy, Digest: DigestOf(g)));
    }

    /// <summary>The entries of a recorded membership ("id:version,..."), or none (OutOfScope) when the signer can no longer read all of them.</summary>
    private async Task<(IReadOnlyList<SubmissionView> Views, bool OutOfScope)> GroupViewsAsync(CurrentUser u, string members)
    {
        var views = new List<SubmissionView>();
        foreach (var m in members.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var x = Guid.TryParse(m.Split(':')[0], out var id) ? await _store.GetAsync(id) : null;
            if (x is null || !await MayReadAsync(u, x)) return ([], true);
            views.Add(V(x));
        }
        return (views, false);
    }

    /// <summary>R65 (Astra R64 M2): the note a group request wrote, in the writer's exact grammar (<see cref="GroupNote"/>): the number,
    /// the count without leading zeros, "entry" for one and "entries" otherwise, then nothing or ": " and the group's own note.</summary>
    private static readonly System.Text.RegularExpressions.Regex HistoricalCount = new(@"\AGroup ([0-9a-f]{32}) \(([1-9][0-9]{0,3}) (entry|entries)\)(?:: (.+))?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.Singleline);
    /// <summary>R64 (Astra R63 H1): the form of a group decision's note, in any letter case (the database compares notes without case).</summary>
    private static readonly System.Text.RegularExpressions.Regex GroupNoteForm = new(@"^\s*Group\s+[0-9a-f]{32}\s*\(", System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>R63 (Astra R62 H1): a group number used on decisions recorded before db/23 (no group record): null when there are none.
    /// All of another person's: refused (group_id_reused). Otherwise the decisions establish ONE group request of this signer only when
    /// R64 (Astra R63 H1) every one of them carries exactly the same complete note (the group's own note included: one request wrote one
    /// note on every member) and exactly the same decision time (one request stamped every member with one time), every one is this
    /// signer's and of one decision, one per entry, and the note names as many entries as were found, within the batch limit of the
    /// time (GroupMax, 200, unchanged since R59 revised). R63 checked only the count in the notes, so two separate approvals of two
    /// entries each under one number (notes differing after the count) read as one group of 2 and answered "recorded". Anything else:
    /// "reconcile" (decisions exist; the HOD reconciles them). Every historical answer carries Basis "decision_notes": no group record
    /// exists, and an ordinary decision note written before R64 in the same form would give the same evidence.</summary>
    private async Task<ServiceResult<GroupSettleResult>?> HistoricalGroupAsync(CurrentUser u, Guid groupId)
    {
        var rows = await _store.GroupTaggedDecisionsAsync(groupId);
        if (rows.Count == 0) return null;
        if (rows.All(d => d.DecidedBy != u.Id))
            return Fail<GroupSettleResult>(ErrorKind.Conflict, "group_id_reused", "This group number was used by another person. Nothing of yours is recorded under it.");
        if (!EstablishesOneGroup(rows, u.Id)) return ServiceResult<GroupSettleResult>.Ok(new GroupSettleResult(groupId, GroupSettleResult.Reconcile, Historical: true, Basis: GroupSettleResult.FromDecisionNotes));
        var members = DecisionGroup.MembersOf(rows.Select(d => new GroupItem(d.SubmissionId, d.VersionNo)));
        var (views, outOfScope) = await GroupViewsAsync(u, members);
        return ServiceResult<GroupSettleResult>.Ok(new GroupSettleResult(groupId, GroupSettleResult.Recorded, rows[0].Decision, true, views, members, outOfScope, Historical: true, Basis: GroupSettleResult.FromDecisionNotes,
            DecidedBy: u.Id, Digest: DecisionGroup.Digest(groupId, rows[0].Decision, members, rows[0].Note!, u.Id)));
    }

    /// <summary>R64 (Astra R63 H1): the decisions under one number establish one group request of <paramref name="signer"/>.</summary>
    public static bool EstablishesOneGroup(IReadOnlyList<TaggedDecision> rows, int signer)
    {
        if (rows.Count == 0 || rows.Count > GroupMax || rows.Any(d => d.DecidedBy != signer || d.Note is null)) return false;
        if (rows.Select(d => d.Decision).Distinct(StringComparer.Ordinal).Count() != 1 || rows.Select(d => d.SubmissionId).Distinct().Count() != rows.Count) return false;
        if (rows.Select(d => d.Note).Distinct(StringComparer.Ordinal).Count() != 1 || rows.Select(d => d.DecidedAt).Distinct().Count() != 1) return false;
        // R65 (Astra R64 M2): exactly as GroupNote writes it (no "(01 entries)", no "(2 entry)", no untrimmed note): the note written
        // again from its own number, count and note must be the stored note, character for character
        return HistoricalCount.Match(rows[0].Note!) is { Success: true } m && Guid.TryParseExact(m.Groups[1].Value, "N", out var gid)
            && int.TryParse(m.Groups[2].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n == rows.Count
            && string.Equals(GroupNote(gid, n, m.Groups[4].Success ? m.Groups[4].Value : null), rows[0].Note, StringComparison.Ordinal);
    }

    private async Task<ServiceResult<GroupDecideResult>> GroupDecideOnceAsync(CurrentUser u, GroupDecideRequest r)
    {
        if (r.Decision is not (Decisions.Verify or Decisions.Approve)) return Fail<GroupDecideResult>(ErrorKind.Validation, "group_decision_unknown", "Only Correct Entry (verify) and approval are given to a group; return each wrong entry on its own.");
        if (r.GroupId == Guid.Empty) return Fail<GroupDecideResult>(ErrorKind.Validation, "group_id_required", "The group number is missing.");
        var items = r.Items ?? [];
        if (items.Count == 0 || items.Count > GroupMax) return Fail<GroupDecideResult>(ErrorKind.Validation, "group_size", $"A group decision covers 1 to {GroupMax} entries.");
        if (items.Select(i => i.SubmissionId).Distinct().Count() != items.Count) return Fail<GroupDecideResult>(ErrorKind.Validation, "group_duplicate", "An entry is listed twice in the group.");
        if (r.Note is { Length: > 300 }) return Fail<GroupDecideResult>(ErrorKind.Validation, "note_too_long", "Keep the note under 300 characters.");
        var tag = $"Group {r.GroupId:N} (";
        var note = GroupNote(r.GroupId, items.Count, r.Note);
        // R60 (Astra R59 H4): a group is recorded (db/23) with its signer, decision, note and exact members (entry id and version);
        // a retry of exactly that group (a lost answer) is answered from the record, after the entries' current read scope is checked;
        // the number with anything else changed (versions, note, members, decision, signer) is refused
        var members = DecisionGroup.MembersOf(items);
        var groupNote = DecisionGroup.NoteOf(r.Note);
        async Task<bool> NamedOnEntriesAsync()
        {
            foreach (var i in items)
                if (await _store.GetAsync(i.SubmissionId) is { } x && x.Decisions.Any(d => d.Note is not null && d.Note.StartsWith(tag, StringComparison.Ordinal))) return true;
            return false;
        }
        async Task<ServiceResult<GroupDecideResult>> FromRecord(DecisionGroup g)
        {
            if (g.DecidedBy != u.Id || g.Decision != r.Decision || g.Members != members || !string.Equals(g.Note, groupNote, StringComparison.Ordinal))
                return Fail<GroupDecideResult>(ErrorKind.Conflict, "group_id_reused", "This group number was already used for another decision or another set of entries. Nothing was decided now.");
            var views = new List<SubmissionView>();
            foreach (var i in items)
            {
                var x = await _store.GetAsync(i.SubmissionId);
                // R61 (Astra R60 H1): recorded, but outside the signer's scope now: confirmed as recorded, without any entry's details
                if (x is null || !await MayReadAsync(u, x)) return ServiceResult<GroupDecideResult>.Ok(new GroupDecideResult(r.GroupId, r.Decision, true, [], g.Members, OutOfScope: true, DecidedBy: g.DecidedBy, Digest: DigestOf(g)));
                views.Add(V(x));
            }
            return ServiceResult<GroupDecideResult>.Ok(new GroupDecideResult(r.GroupId, r.Decision, true, views, g.Members, DecidedBy: g.DecidedBy, Digest: DigestOf(g)));
        }
        // R62 (Astra R61 H1): the record is looked up before the role: its signer is answered from it even after losing the reviewer role
        if (await _store.GetDecisionGroupAsync(r.GroupId) is { } stored) return await FromRecord(stored);
        // R63 (Astra R62 H1): a number used before db/23 (reserved by db/24, or named on an entry's decision): a retry of exactly the
        // group those decisions establish for this signer is answered as recorded, from them; anything else is refused below
        // R64 (Astra R63 H2): the retry gets the SAME outcome as the lookup (SettleGroupAsync): decisions of this signer under the number
        // that are not exactly this group are refused as "group_reconcile" (earlier decisions exist; nothing new was decided; the HOD
        // reconciles them), never as a reused number, which the tablet reads as "nothing of yours was recorded" and clears
        if ((await _store.IsGroupIdReservedAsync(r.GroupId) || await NamedOnEntriesAsync()) && await _store.GroupTaggedDecisionsAsync(r.GroupId) is { Count: > 0 } tagged && tagged.Any(d => d.DecidedBy == u.Id))
        {
            if (await HistoricalGroupAsync(u, r.GroupId) is { IsSuccess: true } hist && hist.Value!.Settled == GroupSettleResult.Recorded && hist.Value.Decision == r.Decision
                && hist.Value.Members == members && tagged.All(d => string.Equals(d.Note, note, StringComparison.Ordinal)))
                return ServiceResult<GroupDecideResult>.Ok(new GroupDecideResult(r.GroupId, r.Decision, true, hist.Value.Entries ?? [], members, hist.Value.OutOfScope, true, hist.Value.Basis, u.Id, hist.Value.Digest));
            return Fail<GroupDecideResult>(ErrorKind.Conflict, "group_reconcile", GroupReconcile);
        }
        if (RoleOf(u) is not (RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Fail<GroupDecideResult>(ErrorKind.Forbidden, "not_reviewer", "Group decisions are for verifiers and approvers.");
        // a number seen on decisions recorded before db/23 (no group record) is never reused
        // R61 (Astra R60 M8): found by the number alone (db/24 reserved every such number), not only through the entries now named
        if (await _store.IsGroupIdReservedAsync(r.GroupId))
            return Fail<GroupDecideResult>(ErrorKind.Conflict, "group_id_reused", "This group number was already used for another decision or another set of entries. Nothing was decided now.");
        foreach (var i in items)
            if (await _store.GetAsync(i.SubmissionId) is { } x && x.Decisions.Any(d => d.Note is not null && d.Note.StartsWith(tag, StringComparison.Ordinal)))
                return Fail<GroupDecideResult>(ErrorKind.Conflict, "group_id_reused", "This group number was already used for another decision or another set of entries. Nothing was decided now.");
        try
        {
            // R128: as a single decision (R126), a selection does not keep everything it reads locked. It used to, up to the end of the
            // decisions, so an approval of one of its entries on its own could meet it half-way and one of the two was refused with
            // "Please try again". What it relies on is held by name: the group's number, its entries, and each write at the version checked.
            await _store.InChainAsync(GroupKey(r.GroupId), async () =>
            {
                await _store.HoldEntriesAsync(items.Select(i => i.SubmissionId).ToList());
                var at = Now;   // after the waits, as a save does (R61): the month can become final meanwhile
                if (!await _store.TryAddDecisionGroupAsync(new DecisionGroup(r.GroupId, r.Decision, u.Id, at, groupNote, items.Count, members))) throw new GroupRecorded();
                // every entry is checked before the first one is written: a selection that reads after it has written can wait for another
                // selection that does the same, and one of the two would be ended
                var writes = new List<(Submission Entry, SubmissionDecision Decision, string Status, string Name)>();
                for (var k = 0; k < items.Count; k++)
                {
                    var i = items[k];
                    string Which(Submission? x) => x is null ? $"entry {k + 1} of {items.Count}" : $"entry {k + 1} of {items.Count} ({Describe(x)})";
                    var s = await _store.GetAsync(i.SubmissionId);
                    if (s is null || !await MayReadAsync(u, s)) throw new GroupAbort(new ServiceError(ErrorKind.NotFound, "not_found", $"Nothing was decided: {Which(null)} was not found.", [i.SubmissionId.ToString()]));
                    // R62 (Astra R61 H4): an amendment or reversal is decided on its own (its approval runs its own checks, such as the
                    // leak-test retest under the wheel's lock); it is never a member of a group
                    if (s.AmendsSubmissionId is not null)
                        throw new GroupAbort(new ServiceError(ErrorKind.Validation, "group_amendment", $"Nothing was decided: {Which(s)} is an amendment or reversal; approve it on its own.", [i.SubmissionId.ToString()]));
                    var (err, d, status) = await CheckDecisionAsync(u, s, new DecideRequest(i.Version, r.Decision, null, null), at, note);
                    if (err is not null) throw new GroupAbort(new ServiceError(err.Kind, err.Code, $"Nothing was decided: {Which(s)}: {err.Message}", [i.SubmissionId.ToString()]));
                    writes.Add((s, d!, status!, Which(s)));
                }
                foreach (var (s, d, status, name) in writes)
                    if (!await _store.TryDecideAsync(s.SubmissionId, s.Status, s.CurrentVersion, d, status))
                        throw new GroupAbort(new ServiceError(ErrorKind.Conflict, "decided_meanwhile", $"Nothing was decided: {name} was decided or changed meanwhile.", [s.SubmissionId.ToString()]));
                return true;
            });
        }
        catch (GroupAbort a) { return ServiceResult<GroupDecideResult>.Fail(a.Error); }
        catch (GroupRecorded)   // a copy of this request (or another use of the number) was recorded first
        {
            return await _store.GetDecisionGroupAsync(r.GroupId) is { } won ? await FromRecord(won)
                : Fail<GroupDecideResult>(ErrorKind.Conflict, "group_id_reused", "This group number was already used. Nothing was decided now.");
        }
        var after = new List<SubmissionView>();
        foreach (var i in items) after.Add(V((await _store.GetAsync(i.SubmissionId))!));
        return ServiceResult<GroupDecideResult>.Ok(new GroupDecideResult(r.GroupId, r.Decision, false, after, members, DecidedBy: u.Id, Digest: DecisionGroup.Digest(r.GroupId, r.Decision, members, note, u.Id)));
    }

    /// <summary>A short floor description of an entry, for a refusal that names it.</summary>
    private static string Describe(Submission s) => $"{s.Kind} at {s.StationCode}, {s.ProductionDate:yyyy-MM-dd} shift {s.ShiftCode}" +
        (s.Current.Defect is { Length: > 0 } df ? $", {df}" : "") + (s.Current.Quantity is int q ? $", {q}" : "");

    /// <summary>Every rule of one decision on one entry (the reviewer, maker, verifier and version checks), without writing anything:
    /// the single decision and each entry of a group decision run exactly these checks. Answers the refusal, or the decision record
    /// and the status it leads to.</summary>
    private async Task<(ServiceError? Error, SubmissionDecision? Decision, string? NewStatus)> CheckDecisionAsync(CurrentUser u, Submission s, DecideRequest r, DateTime at, string? note)
    {
        static (ServiceError?, SubmissionDecision?, string?) E(ServiceResult<SubmissionView> f) => (f.Error, null, null);
        if (!await MayReviewAsync(u, s.ShopId, s.ProductionDate, s.ShiftCode)) return E(Fail<SubmissionView>(ErrorKind.Forbidden, "not_reviewer", "You do not review this shop and shift."));
        // R83 (plant, 14 Dec): once the month is final (after the HOD's correction days) no decision changes it either: a booking
        // still awaiting verification or approval then stays as it is (single and group decisions both come through here)
        if (await MonthFinalAtAsync(s.ProductionDate, at)) return E(Fail<SubmissionView>(ErrorKind.Forbidden, "month_final", MonthFinal(s.ProductionDate)));
        if (s.Kind == RegisterKinds.Rejection && r.Decision is Decisions.Verify or Decisions.Approve &&
            !await HoldAllowedAsync(s.ShopId, s.StationCode, s.ProductionDate, s.ShiftCode, s.Current, s, false, s.IsReversal))
            return E(Fail<SubmissionView>(ErrorKind.Conflict, "hold_mismatch", HoldMismatch));
        if (s.AmendsSubmissionId is not null && RoleOf(u) != RegisterRoles.PlantQualityManager) return E(Fail<SubmissionView>(ErrorKind.Forbidden, "amendment_needs_plant_qm", "An amendment or reversal is approved by the plant Quality Manager."));
        // R60 (Astra R59 H3): a returned booking the HOD corrected after month-end is decided by ANOTHER HOD, directly (no verification)
        var hodFix = IsHodResolution(s);
        if (hodFix && RoleOf(u) != RegisterRoles.PlantQualityManager) return E(Fail<SubmissionView>(ErrorKind.Forbidden, "hod_resolution_needs_hod", "The HOD corrected this booking after month-end; another HOD signs it."));
        if (hodFix && r.Decision == Decisions.Verify) return E(Fail<SubmissionView>(ErrorKind.Validation, "hod_resolution_no_verify", "The HOD corrected this booking after month-end; another HOD approves or returns it. It is not verified."));
        if (s.CreatedBy == u.Id || s.Versions.Any(v => v.SubmittedBy == u.Id)) return E(Fail<SubmissionView>(ErrorKind.Forbidden, "self_approval", "You cannot decide on an entry you made or changed."));
        // R55: with two levels (the plant's maker -> verifier -> approver), a submitted entry is VERIFIED ("Correct Entry") or
        // RETURNED ("Wrong Entry", with a reason) by the verifier, and only a VERIFIED version is approved, by the approver (plant
        // Quality Manager / HOD), who is neither its maker nor its verifier. Amendments and reversals keep their own route: the
        // plant Quality Manager decides them directly. With one level a reviewer approves a submitted entry directly.
        var twoLevel = _options.TwoLevel && s.AmendsSubmissionId is null && !hodFix;
        var verifiedBy = s.Status == SubmissionStatus.Verified
            ? s.Decisions.LastOrDefault(x => x.Decision == Decisions.Verify && x.VersionNo == s.CurrentVersion)?.DecidedBy : null;
        var awaiting = twoLevel ? s.Status is SubmissionStatus.Submitted or SubmissionStatus.Verified : s.Status == SubmissionStatus.Submitted;
        if (!awaiting) return E(Fail<SubmissionView>(ErrorKind.Conflict, "already_decided", $"This entry is already {V(s).StatusText.ToLowerInvariant()}.", V(s).StatusText));
        if (r.Version != s.CurrentVersion) return E(Fail<SubmissionView>(ErrorKind.Conflict, "stale_version", $"You reviewed version {r.Version}; the entry is now at version {s.CurrentVersion}. Review the new version.", r.Version.ToString(System.Globalization.CultureInfo.InvariantCulture), s.CurrentVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var isApprover = RoleOf(u) == RegisterRoles.PlantQualityManager;
        string newStatus; string? signature = null; string? reason = null;
        switch (r.Decision)
        {
            case Decisions.Verify:
                if (!twoLevel) return E(Fail<SubmissionView>(ErrorKind.Validation, "decision_unknown", "This server approves entries in one step; there is no separate verification."));
                if (s.Status != SubmissionStatus.Submitted) return E(Fail<SubmissionView>(ErrorKind.Conflict, "already_verified", "This entry is already verified and is awaiting approval."));
                newStatus = SubmissionStatus.Verified; break;
            case Decisions.Approve:
                if (twoLevel)
                {
                    if (s.Status != SubmissionStatus.Verified) return E(Fail<SubmissionView>(ErrorKind.Conflict, "not_verified", "Only a verified entry can be approved. This entry has not been verified yet."));
                    if (!isApprover) return E(Fail<SubmissionView>(ErrorKind.Forbidden, "approver_only", "Final approval is given by the approver (HOD)."));
                    if (verifiedBy == u.Id) return E(Fail<SubmissionView>(ErrorKind.Forbidden, "verifier_cannot_approve", "You verified this entry, so another person must approve it."));
                }
                newStatus = SubmissionStatus.Approved; signature = ApprovalSignature.Compute(s.SubmissionId, s.CurrentVersion, s.Current, u.Id, at); break;
            case Decisions.Return:
                // R62 (Astra R61 M7): another HOD's return of a HOD's month-end resolution carries its reason, as a verifier's return does
                if (twoLevel || hodFix)
                {
                    if (s.Status == SubmissionStatus.Verified && !isApprover) return E(Fail<SubmissionView>(ErrorKind.Conflict, "already_verified", "This entry is already verified; the approver (HOD) may return it."));
                    if (r.ReasonCode is null || !ReturnReasons.All.Contains(r.ReasonCode)) return E(Fail<SubmissionView>(ErrorKind.Validation, "reason_required", "Choose why the entry is wrong."));
                    // R63 (Astra R62 L2): the HOD's return of a month-end correction needs the note for every reason, as its dialog asks
                    if ((r.ReasonCode == ReturnReasons.Other || hodFix) && string.IsNullOrWhiteSpace(r.Note)) return E(Fail<SubmissionView>(ErrorKind.Validation, "note_required", "Say what needs correcting."));
                    reason = r.ReasonCode;
                }
                else if (string.IsNullOrWhiteSpace(r.Note)) return E(Fail<SubmissionView>(ErrorKind.Validation, "note_required", "Say what needs correcting."));
                newStatus = SubmissionStatus.Returned; break;
            case Decisions.Void:
                if (s.Status != SubmissionStatus.Submitted) return E(Fail<SubmissionView>(ErrorKind.Conflict, "already_verified", "This entry is already verified; return it instead."));
                if (string.IsNullOrWhiteSpace(r.Note) || r.DuplicateOf is null) return E(Fail<SubmissionView>(ErrorKind.Validation, "duplicate_link_required", "Give the reason and the entry this one duplicates."));
                var dup = await _store.GetAsync(r.DuplicateOf.Value);
                // R129: a booking is removed only when the entry that is kept is a booking that counts or still waits. One that was cancelled, or a
                // request for a change, keeps no wheel in the figures. (A change that is removed takes no wheel away, so it may name either.) The day and shift are the screen's rule.
                if (dup is null || dup.SubmissionId == s.SubmissionId || dup.ShopId != s.ShopId || dup.Kind != s.Kind || dup.ProductionDate != s.ProductionDate || dup.ShiftCode != s.ShiftCode || dup.Status == SubmissionStatus.Voided
                    || s.AmendsSubmissionId is null && s.Kind == RegisterKinds.LeakTest && dup.Current.WheelId?.Trim().ToUpperInvariant() != s.Current.WheelId?.Trim().ToUpperInvariant()   // a FAIL removed as a copy of another wheel's test opened its retest
                    || s.AmendsSubmissionId is null && (dup.AmendsSubmissionId is not null || dup.Status == SubmissionStatus.Approved && !InForce(dup, await _store.ChainAsync(dup.SubmissionId))))
                    return E(Fail<SubmissionView>(ErrorKind.Validation, "duplicate_link_invalid", "The linked entry must be another booking of the same action in the same shop, day and shift that still counts or still waits: not voided, not cancelled, and not itself a change or cancellation."));
                newStatus = SubmissionStatus.Voided; break;
            default: return E(Fail<SubmissionView>(ErrorKind.Validation, "decision_unknown", "Unknown decision."));
        }
        return (null, new SubmissionDecision(s.CurrentVersion, r.Decision, u.Id, at, note, signature, r.DuplicateOf, reason), newStatus);
    }

    private async Task<RegisterQuery?> ScopeAsync(CurrentUser u, RegisterQuery q)
    {
        var role = RoleOf(u);
        if (role == RegisterRoles.None) return null;
        if (role == RegisterRoles.Operator) return q with { CreatedBy = u.Id };
        var shops = await ReadableShopsAsync(u);
        var scoped = shops is null ? q : q with { ShopIds = q.ShopIds is null ? shops : q.ShopIds.Intersect(shops).ToList() };
        // R58 (Astra R57 H5): shifts this supervisor covers in other shops are chosen in SQL, by the cover's own day and shift, before
        // the order and the limit; adding them after a limited page of the whole shop left a covering verifier with an empty summary
        if (role == RegisterRoles.QualityManager && q.ShopIds is not null && scoped.ShopIds is not null)
        {
            var others = q.ShopIds.Except(scoped.ShopIds).ToList();
            scoped = scoped with { CoverUserId = others.Count > 0 ? u.Id : null, CoverShopIds = others.Count > 0 ? others : null };
        }
        else scoped = scoped with { CoverUserId = null, CoverShopIds = null };
        // R59 revised: a dated reciprocal cover reads the other shop's entries of the cover's days, chosen in SQL before the limit
        // (rows, counts and group actions alike), for every shop asked for, or for all when none is named
        if (role == RegisterRoles.QualityManager)
        {
            var dated = (await ReciprocalShopsAsync(u)).Where(d => q.ShopIds is null || q.ShopIds.Contains(d.ShopId)).ToList();
            scoped = scoped with { DatedShops = dated.Count > 0 ? dated : null };
        }
        else scoped = scoped with { DatedShops = null };
        return role == RegisterRoles.Management ? scoped with { Status = SubmissionStatus.Approved } : scoped;
    }

    /// <summary>The entries the reader may see, filtered by shop, day, shift and status in SQL BEFORE the limit (B3, Astra H9), so an
    /// older waiting entry is never pushed out of the review queue by newer posted ones.</summary>
    public async Task<ServiceResult<IReadOnlyList<SubmissionView>>> ListAsync(CurrentUser u, RegisterQuery q)
    {
        if (await ScopeAsync(u, q) is not { } scoped) return Fail<IReadOnlyList<SubmissionView>>(ErrorKind.Forbidden, "no_register_role", "Your account has no register role.");
        var list = (await _store.ListAsync(scoped)).ToList();   // covered shifts included in SQL (R58)
        if (!q.AwaitingOutcome) return ServiceResult<IReadOnlyList<SubmissionView>>.Ok(list.Select(V).ToList());
        // R64 (Astra R63 M4): each rework booking awaiting its result with the amendment in force (the figures the result is for)
        var views = new List<SubmissionView>();
        foreach (var x in list) views.Add(V(x) with { Effective = await EffectiveOfAsync(x) });
        return ServiceResult<IReadOnlyList<SubmissionView>>.Ok(views);
    }

    /// <summary>R55: the verifier's and approver's summary (plant request of 7 Dec 2026): the entries awaiting a decision grouped by
    /// date, model and defect, with the booking point, shift and status kept in the key so that entries needing different owners or
    /// decisions are never merged. Each group lists its entries, so one wrong booking among ten is found and returned on its own.
    /// Quantities: rejections in wheels, rework in operations, anything else in entries.</summary>
    public async Task<ServiceResult<ReviewSummary>> ReviewSummaryAsync(CurrentUser u, int? shopId, DateOnly from, DateOnly to, string? status,
        string? shift = null, DateTime? afterAt = null, Guid? afterId = null, DateTime? since = null, long? fromWatermark = null, string? reviewGroup = null)
    {
        var readAt = Now;   // taken before the reads: anything written during them counts as arriving after
        // R59: the commit watermark, also taken BEFORE the reads. A later page sends back page one's watermark: an entry behind its
        // cursor whose row changed at or above it was changed by a transaction that had not committed when page one was read
        var watermark = await _store.WatermarkAsync();
        var role = RoleOf(u);
        if (role is not (RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Fail<ReviewSummary>(ErrorKind.Forbidden, "not_reviewer", "The review summary is for verifiers and approvers.");
        if (to < from || to.DayNumber - from.DayNumber > 30) return Fail<ReviewSummary>(ErrorKind.Validation, "range_invalid", "Choose a range of up to 31 days.");
        status ??= _options.TwoLevel && role == RegisterRoles.PlantQualityManager ? SubmissionStatus.Verified : SubmissionStatus.Submitted;
        if (status is not (SubmissionStatus.Submitted or SubmissionStatus.Verified or SubmissionStatus.Returned)) return Fail<ReviewSummary>(ErrorKind.Validation, "status_invalid", "Choose entries awaiting verification, awaiting approval or returned.");
        const int cap = SummaryCap;
        // R59: a review group (GDC+PO, MR+CRAM, PT+FI) narrows the summary IN SQL to the stations of its stages
        IReadOnlyCollection<string>? stationCodes = null;
        if (!string.IsNullOrWhiteSpace(reviewGroup))
        {
            var team = _options.ReviewTeams.FirstOrDefault(t => string.Equals(t.Code, reviewGroup, StringComparison.OrdinalIgnoreCase));
            if (team is null) return Fail<ReviewSummary>(ErrorKind.Validation, "review_group_invalid", "Choose a review group from the list.");
            stationCodes = (await _store.GetStationsAsync()).Where(s => team.Stages.Contains(s.Stage)).Select(s => s.Code).ToList();
        }
        // R56 (Astra R55 H4): amendments are left out IN SQL before the cap (two levels), never after it
        // R57 (Astra R56 M2): the shift is chosen in SQL too, and the bookings beyond one page are reached by paging (after the last
        // entry of the page before), so booking 2,001 of one day is found while the 2,000 older ones still wait
        var query = new RegisterQuery(shopId is int sid ? [sid] : null, from, to, string.IsNullOrWhiteSpace(shift) ? null : shift, status, null, cap + 1, true, _options.TwoLevel ? false : null,
            0, afterAt, afterId) { StationCodes = stationCodes, HodRoute = status == SubmissionStatus.Submitted && _options.TwoLevel ? false : null };
        var listed = await ListAsync(u, query);
        if (!listed.IsSuccess) return ServiceResult<ReviewSummary>.Fail(listed.Error!);
        // (R58: covered shops' entries come from the same SQL page, in the same order)
        var views = listed.Value!.OrderBy(v => v.Submission.CreatedAt).ThenBy(v => new System.Data.SqlTypes.SqlGuid(v.Submission.SubmissionId)).Take(cap).ToList();
        var members = await ReviewMembersAsync(views, withStatus: true);
        var groups = members.GroupBy(m => m.Key).Select(g =>
        {
            var x = g.First().S; var p = x.Current;
            return new ReviewGroup(g.Key, x.ShopId, x.StationCode, x.ProductionDate, x.ShiftCode, x.Kind, p.ModelId, g.First().Label, x.Kind == RegisterKinds.Rejection ? p.Category : null, x.Status,
                g.Sum(m => m.E.Quantity), x.Kind switch { RegisterKinds.Rejection => "wheels", RegisterKinds.Rework => "operations", _ => "entries" }, g.Select(m => m.E).OrderBy(e => e.CreatedAt).ToList(),
                BookingPoints.Of(_options.Points, x.Kind, p)?.Code);
        }).OrderBy(g => g.ProductionDate).ThenBy(g => g.ShiftCode).ThenBy(g => g.StationCode).ThenBy(g => g.Defect, StringComparer.Ordinal).ToList();
        var truncated = listed.Value!.Count > cap;
        var paged = afterAt is not null && afterId is not null;
        var all = truncated || paged ? (await CountsAsync(u, query with { Limit = 0, AfterAt = null, AfterId = null })) : null;
        var total = all is { IsSuccess: true } c ? c.Value!.Sum(x => x.Count) : members.Count;
        var last = truncated ? views[^1].Submission : null;
        var before = paged ? Math.Max(0, total - members.Count - (truncated ? (await CountsAsync(u, query with { Limit = 0, AfterAt = last!.CreatedAt, AfterId = last.SubmissionId })).Value?.Sum(x => x.Count) ?? 0 : 0)) : 0;
        // R58 (Astra R57 M5): a page after the first reports the bookings that entered (or changed) behind its cursor since the first
        // page was read: a returned booking corrected meanwhile goes back to its old place in the queue, which forward pages never revisit
        int behind = 0; IReadOnlyList<BehindEntry>? behindList = null;
        if (paged && fromWatermark is long wm)
        {
            var bq = query with { Limit = 0, AfterAt = null, AfterId = null, ChangedFromRv = wm, UpToAt = afterAt, UpToId = afterId };
            behind = (await CountsAsync(u, bq)).Value?.Sum(x => x.Count) ?? 0;
            behindList = (await BehindAsync(u, bq)).Value;
        }
        else if (paged && since is DateTime t)   // R58 screens still send a time
            behind = (await CountsAsync(u, query with { Limit = 0, AfterAt = null, AfterId = null, EnteredSince = t, UpToAt = afterAt, UpToId = afterId })).Value?.Sum(x => x.Count) ?? 0;
        return ServiceResult<ReviewSummary>.Ok(new ReviewSummary(status, _options.TwoLevel, groups, members.Count, truncated, total, last?.CreatedAt, last?.SubmissionId, before, readAt, behind,
            watermark.ToString(System.Globalization.CultureInfo.InvariantCulture), behindList));
    }

    /// <summary>R74 (selected verification and approval): the verifier's and HOD's summary rows with each row's bookings of every
    /// status, so that a row says how many were verified, approved, returned and are still pending, and its bookings are opened and
    /// chosen one by one. Amendments and reversals stay on the HOD's own list (two levels), as in <see cref="ReviewSummaryAsync"/>.</summary>
    public async Task<ServiceResult<ReviewRows>> ReviewRowsAsync(CurrentUser u, int? shopId, DateOnly from, DateOnly to, string? shift = null, string? reviewGroup = null,
        string? rowKey = null, string? after = null, string? through = null)
    {
        if (after is not null && ParseRowCursor(after) is null) return Fail<ReviewRows>(ErrorKind.Validation, "cursor_invalid", "The page cursor is not valid. Refresh the rows.");
        // R79 (Astra R78 M2): `through` (one row only) returns the row from its first booking up to and including that booking, in ONE
        // answer, at most ThroughPages pages of the row: a screen restoring a deep page reads once instead of once per page
        Guid? upTo = null;
        if (through is not null)
        {
            if (rowKey is null || after is not null || !Guid.TryParse(through, out var th) || th == Guid.Empty) return Fail<ReviewRows>(ErrorKind.Validation, "cursor_invalid", "The page cursor is not valid. Refresh the rows.");
            upTo = th;
        }
        var readAt = Now;
        var watermark = await _store.WatermarkAsync();
        if (RoleOf(u) is not (RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Fail<ReviewRows>(ErrorKind.Forbidden, "not_reviewer", "The review summary is for verifiers and approvers.");
        if (to < from || to.DayNumber - from.DayNumber > 30) return Fail<ReviewRows>(ErrorKind.Validation, "range_invalid", "Choose a range of up to 31 days.");
        IReadOnlyCollection<string>? stationCodes = null;
        if (!string.IsNullOrWhiteSpace(reviewGroup))
        {
            var team = _options.ReviewTeams.FirstOrDefault(t => string.Equals(t.Code, reviewGroup, StringComparison.OrdinalIgnoreCase));
            if (team is null) return Fail<ReviewRows>(ErrorKind.Validation, "review_group_invalid", "Choose a review group from the list.");
            stationCodes = (await _store.GetStationsAsync()).Where(s => team.Stages.Contains(s.Stage)).Select(s => s.Code).ToList();
        }
        // R75 (Astra R74 H2): every booking of the range is read (ReadReviewScopeAsync); only the bookings SHOWN are paged, per row,
        // with a stable cursor (time, then number). R74 read one page of 2,001 rows, removed the voided ones afterwards and could report
        // a complete range while leaving the newest pending booking out.
        var cursor = ParseRowCursor(after);
        // R79 (Astra R78 M2): one row's page (rowKey) reads that row's station, day, shift and kind only, in SQL: every booking of a row
        // shares them (the first five parts of its key), so the row's bookings, counts and digest are the same as in the whole range.
        // R78 read and projected every booking of the range (up to 20,000) for each page of one row. A key that cannot be read this way
        // is answered from the whole range, as before
        string? kind = null;
        if (rowKey is not null && RowKeyScope(rowKey) is var (kStation, kDay, kShift, kKind))
        {
            if (kDay < from || kDay > to || (!string.IsNullOrWhiteSpace(shift) && shift != kShift) || (stationCodes is not null && !stationCodes.Contains(kStation)))
                return ServiceResult<ReviewRows>.Ok(new ReviewRows(_options.TwoLevel, [], 0, false, 0, readAt, watermark.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            (from, to, shift, stationCodes, kind) = (kDay, kDay, kShift, [kStation], kKind);
        }
        var read = await ReadReviewScopeAsync(u, shopId, from, to, shift, stationCodes, kind: kind);
        if (!read.IsSuccess) return ServiceResult<ReviewRows>.Fail(read.Error!);
        var (members, views) = read.Value!;
        var RowPage = _options.Paging.RowPage;
        var rows = members.GroupBy(m => m.Key).Where(g => rowKey is null || g.Key == rowKey).Select(g =>
        {
            var x = g.First().S; var p = x.Current; var es = g.Select(m => m.E).ToList();   // oldest first, as read
            int C(Func<ReviewEntry, bool> f) => es.Count(f);
            var hod = C(e => e.Status == SubmissionStatus.Submitted && e.Awaiting == Awaiting.AnotherHod);
            var shown = es.Where(e => cursor is not var (ct, cid) || e.CreatedAt > ct || (e.CreatedAt == ct && new System.Data.SqlTypes.SqlGuid(e.SubmissionId).CompareTo(new System.Data.SqlTypes.SqlGuid(cid)) > 0)).ToList();
            // R79 (Astra R78 M2): through a booking: every page up to it (at most ThroughPages pages), else one page
            var take = RowPage;
            if (upTo is Guid ut) { var at = shown.FindIndex(e => e.SubmissionId == ut); take = Math.Min(at >= 0 ? at + 1 : int.MaxValue, RowPage * ThroughPages); }
            var more = shown.Count > take;
            shown = shown.Take(take).ToList();
            return new ReviewRow(g.Key, x.ShopId, x.StationCode, x.ProductionDate, x.ShiftCode, x.Kind, p.ModelId, g.First().Label, x.Kind == RegisterKinds.Rejection ? p.Category : null,
                BookingPoints.Of(_options.Points, x.Kind, p)?.Code, x.Kind switch { RegisterKinds.Rejection => "wheels", RegisterKinds.Rework => "operations", _ => "entries" }, es.Sum(e => e.Quantity),
                es.Count, C(e => e.Status == SubmissionStatus.Submitted) - hod,
                C(e => e.Status == SubmissionStatus.Verified || e.ApprovalRoute == ApprovalRoutes.Verified),
                C(e => e.ApprovalRoute == ApprovalRoutes.Verified), C(e => e.Status == SubmissionStatus.Verified), C(e => e.Status == SubmissionStatus.Returned), hod,
                C(e => e.ApprovalRoute == ApprovalRoutes.OneLevel), shown, C(e => e.ApprovalRoute == ApprovalRoutes.HodDirect),
                more, more ? RowCursor(shown[^1]) : null) { Digest = RowDigest(es) };
        }).OrderBy(r => r.ProductionDate).ThenBy(r => r.ShiftCode).ThenBy(r => r.StationCode).ThenBy(r => r.Defect, StringComparer.Ordinal).ToList();
        var partial = false; var inRange = views.Count;
        return ServiceResult<ReviewRows>.Ok(new ReviewRows(_options.TwoLevel, rows, views.Count, partial, inRange, readAt, watermark.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>R79 (Astra R78 M2): the most pages of one row a `through` read returns at once (the tablet read again at most 50 further
    /// pages after the first on a refresh: the same reach, in one answer).</summary>
    public const int ThroughPages = 51;

    /// <summary>R79 (Astra R78 M2): the station, production day, shift and kind of a review row's key
    /// (shop|station|yyyy-MM-dd|shift|kind|model|LABEL|*|point), or null when the key is not of that form.</summary>
    private static (string Station, DateOnly Day, string Shift, string Kind)? RowKeyScope(string key)
    {
        var p = key.Split('|');
        if (p.Length < 9 || !int.TryParse(p[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _)
            || !DateOnly.TryParseExact(p[2], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day)
            || string.IsNullOrEmpty(p[1]) || string.IsNullOrEmpty(p[3]) || !RegisterKinds.All.Contains(p[4])) return null;
        return (p[1], day, p[3], p[4]);
    }

    /// <summary>R76 (Astra R75 H2): the most bookings one look-up of chosen bookings names (two confirmations' worth).</summary>
    public const int ResolveMax = 400;

    /// <summary>R76 (Astra R75 M3): the chosen bookings as the range holds them NOW, each with the row it is in, whatever pages of that
    /// row a screen has loaded. A booking not returned is not in the range (voided, moved out of it, or not readable by this person).</summary>
    public async Task<ServiceResult<ReviewResolved>> ReviewResolveAsync(CurrentUser u, ReviewResolveRequest r)
    {
        var readAt = Now;
        if (RoleOf(u) is not (RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Fail<ReviewResolved>(ErrorKind.Forbidden, "not_reviewer", "The review summary is for verifiers and approvers.");
        if (r.To < r.From || r.To.DayNumber - r.From.DayNumber > 30) return Fail<ReviewResolved>(ErrorKind.Validation, "range_invalid", "Choose a range of up to 31 days.");
        var ids = (r.Selected ?? []).Distinct().ToList();
        if (ids.Count == 0 || ids.Count > ResolveMax || ids.Contains(Guid.Empty))
            return Fail<ReviewResolved>(ErrorKind.Validation, "selected_invalid", $"Name between 1 and {ResolveMax} bookings.", ResolveMax.ToString(System.Globalization.CultureInfo.InvariantCulture));
        IReadOnlyCollection<string>? stationCodes = null;
        if (!string.IsNullOrWhiteSpace(r.ReviewGroup))
        {
            var team = _options.ReviewTeams.FirstOrDefault(t => string.Equals(t.Code, r.ReviewGroup, StringComparison.OrdinalIgnoreCase));
            if (team is null) return Fail<ReviewResolved>(ErrorKind.Validation, "review_group_invalid", "Choose a review group from the list.");
            stationCodes = (await _store.GetStationsAsync()).Where(s => team.Stages.Contains(s.Stage)).Select(s => s.Code).ToList();
        }
        // R78 (Astra R77 M3): only the chosen bookings are read (Ids, in SQL, under the same scope, filters and checks as the rows);
        // R77 read and projected every booking of the range, up to 20,000, to answer one
        var read = await ReadReviewScopeAsync(u, r.ShopId, r.From, r.To, r.Shift, stationCodes, ids);
        if (!read.IsSuccess) return ServiceResult<ReviewResolved>.Fail(read.Error!);
        var want = ids.ToHashSet();
        var found = read.Value!.Members.Where(m => want.Contains(m.E.SubmissionId)).Select(m => new ResolvedEntry(m.Key, m.E)).ToList();
        return ServiceResult<ReviewResolved>.Ok(new ReviewResolved(found, readAt));
    }

    /// <summary>R76 (Astra R75 H2): what a row holds, as one value: every booking's number, version and status in the row's order. A
    /// screen compares it page by page: a row that changed between two of its pages is read again from its first booking.</summary>
    /// R77 (Astra R76 M2): and everything else a card of the row shows, as recorded: the result decision (PASS/FAIL, by whom, when),
    /// what it is bound to (binding, bound booking and version, reason), the verifier, the return reason and note, the approval route,
    /// who it awaits and the figures. R76 hashed number, version and status only, so a result recorded between two pages left a card
    /// merged from the earlier page offering PASS/FAIL again.
    private static string RowDigest(IEnumerable<ReviewEntry> es)
    {
        var text = string.Join(";", es.Select(e => System.Text.Json.JsonSerializer.Serialize(e)));
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..32].ToLowerInvariant();
    }

    /// <summary>R75 (Astra R74 H2): every booking of the range, read page after page in SQL (voided duplicates left out BEFORE each
    /// page's limit), so a row's counts are complete; refused (range_too_large) above <see cref="ReviewPaging.Max"/>.
    /// R76 (Astra R75 H2): as ONE snapshot. The SQL pages are separate statements, so a booking corrected between two of them could be
    /// read twice or not at all; a stamp of the register's range (any booking, version or decision of those days changes it) is taken
    /// before and after the reads, and the range is read again while it changed in between, at most three times; then the screen is
    /// told to try again (503 rows_changing) rather than shown a mixture.</summary>
    private async Task<ServiceResult<(List<(string Key, string Label, ReviewEntry E, Submission S)> Members, List<SubmissionView> Views)>> ReadReviewScopeAsync(
        CurrentUser u, int? shopId, DateOnly from, DateOnly to, string? shift, IReadOnlyCollection<string>? stationCodes, IReadOnlyCollection<Guid>? only = null, string? kind = null)
    {
        var page = _options.Paging.ReadPage; var ReviewRowsMax = _options.Paging.Max;
        var query = new RegisterQuery(shopId is int sid ? [sid] : null, from, to, string.IsNullOrWhiteSpace(shift) ? null : shift, null, null, page, true, _options.TwoLevel ? false : null)
            { StationCodes = stationCodes, ExcludeVoided = true, Ids = only, Kind = kind };
        for (var attempt = 1; ; attempt++)
        {
            // R77 (Astra R76 M3): the reader's scope (shops, covered shifts, dated covers) is decided ONCE per attempt and used for the
            // count, every page and the projection; the stamp is of that scope only (its bookings, their versions, decisions and
            // amendments, and the reader's covers), taken before the count and again after the projection. R76 stamped the whole
            // register of the days: a cover granted between two pages was missed, and a booking in an unrelated shop made the read
            // start again
            if (await ScopeAsync(u, query) is not { } scoped)
                return Fail<(List<(string, string, ReviewEntry, Submission)>, List<SubmissionView>)>(ErrorKind.Forbidden, "no_register_role", "Your account has no register role.");
            // R78 (Astra R77 M3): the size is checked FIRST (one grouped count in SQL), so a range over the limit is refused before
            // its stamp is taken; R77 took the stamp (every booking's number and row version) and only then counted
            var inScope = (await _store.CountByShiftAsync(scoped with { Limit = 0 })).Where(c => (scoped.Status is null || c.Status == scoped.Status) && c.Status != SubmissionStatus.Voided).Sum(c => c.Count);
            if (inScope > ReviewRowsMax)
                return Fail<(List<(string, string, ReviewEntry, Submission)>, List<SubmissionView>)>(ErrorKind.Validation, "range_too_large", $"This range holds {inScope} bookings, more than the {ReviewRowsMax} one screen counts. Choose fewer days, one shift or one review group.",
                    inScope.ToString(System.Globalization.CultureInfo.InvariantCulture), ReviewRowsMax.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (_hook?.ScopeStamped is { } stamped) await stamped(attempt);
            var before = await _store.ScopeStampAsync(scoped);
            var all = new List<SubmissionView>();
            var pageNo = 0;
            for (var q2 = scoped; ;)
            {
                var got = await _store.ListAsync(q2);
                all.AddRange(got.Where(x => x.Status != SubmissionStatus.Voided).Select(V));
                if (_hook?.RowsBetweenPages is { } between) await between(attempt, ++pageNo);
                if (got.Count < page || all.Count > ReviewRowsMax) break;
                var last = got[^1];
                q2 = scoped with { AfterAt = last.CreatedAt, AfterId = last.SubmissionId };
            }
            // bookings that entered between the count and the reads are counted too (the screen shows what was read)
            if (all.Count > ReviewRowsMax)
                return Fail<(List<(string, string, ReviewEntry, Submission)>, List<SubmissionView>)>(ErrorKind.Validation, "range_too_large", $"This range holds {all.Count} bookings, more than the {ReviewRowsMax} one screen counts. Choose fewer days, one shift or one review group.",
                    all.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), ReviewRowsMax.ToString(System.Globalization.CultureInfo.InvariantCulture));
            all = all.OrderBy(v => v.Submission.CreatedAt).ThenBy(v => new System.Data.SqlTypes.SqlGuid(v.Submission.SubmissionId)).ToList();
            var members = await ReviewMembersAsync(all, withStatus: false);
            // the scope (the reader's shops and covers) and everything it holds, unchanged from before the count to after the projection
            var again = await ScopeAsync(u, query);
            if (again is null || ScopeKey(again) != ScopeKey(scoped) || await _store.ScopeStampAsync(scoped) != before)
            {
                if (attempt < 3) continue;
                return Fail<(List<(string, string, ReviewEntry, Submission)>, List<SubmissionView>)>(ErrorKind.Unavailable, "rows_changing", "Bookings of this range were being changed while it was read. Try again in a moment.");
            }
            if (_hook?.FinalStamped is { } finalStamped) await finalStamped(attempt);
            // R79 (Astra R78 M4): the reader's EFFECTIVE access, decided again AFTER the final stamp (the slowest step) and checked last:
            // the shops they read and their dated covers (the same scope, ScopeKey), then the account (active, the same role). R78 decided
            // the scope before that stamp and read only the account after it, so a shop assignment taken away during the final stamp
            // was not seen: an active account with the same role was still shown the shop's bookings
            var final = await ScopeAsync(u, query);
            // R78 (Astra R77 M4): the reader's account as it is NOW (active, and the role the request was made with), read fresh from
            // the database after the read, as the token check reads it at the start of a request. R77 decided the scope again from the
            // request's own identity, so a role removed during the read was not seen until the next request
            if (final is null || ScopeKey(final) != ScopeKey(scoped) || await _master.ReadAccessAsync(u.Id) is not { Active: true } access || access.Role != u.Role)
                return Fail<(List<(string, string, ReviewEntry, Submission)>, List<SubmissionView>)>(ErrorKind.Forbidden, "access_changed", "Your access to the register changed while this range was read, so nothing is shown. Sign in again.");
            return ServiceResult<(List<(string, string, ReviewEntry, Submission)>, List<SubmissionView>)>.Ok((members, all));
        }
    }

    /// <summary>R77 (Astra R76 M3): what a scoped query reads, as one value (its shops, covered shops and dated covers).</summary>
    private static string ScopeKey(RegisterQuery q) => string.Join("|",
        q.ShopIds is null ? "*" : string.Join(",", q.ShopIds.Order()),
        q.CoverUserId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-",
        q.CoverShopIds is null ? "-" : string.Join(",", q.CoverShopIds.Order()),
        q.DatedShops is null ? "-" : string.Join(",", q.DatedShops.Select(d => $"{d.ShopId}:{d.From:yyyy-MM-dd}:{d.To:yyyy-MM-dd}").Order(StringComparer.Ordinal)),
        q.Status ?? "-", q.CreatedBy?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-");

    private static string RowCursor(ReviewEntry e) => e.CreatedAt.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + e.SubmissionId.ToString("N");
    private static (DateTime At, Guid Id)? ParseRowCursor(string? c)
    {
        if (c is null) return null;
        var parts = c.Split(':');
        return parts.Length == 2 && long.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var t)
            && t >= DateTime.MinValue.Ticks && t <= DateTime.MaxValue.Ticks && Guid.TryParseExact(parts[1], "N", out var id)
            ? (new DateTime(t, DateTimeKind.Utc), id) : null;
    }

    /// <summary>R55: the summary's entries, each with its row key (date, shift, station, kind, model, label, status, point).
    /// R74: shared by the selected-review rows (<see cref="ReviewRowsAsync"/>), whose key leaves the status out (one row per
    /// model and defect holds bookings of every status) and which leaves voided duplicates out.</summary>
    private async Task<List<(string Key, string Label, ReviewEntry E, Submission S)>> ReviewMembersAsync(IReadOnlyList<SubmissionView> views, bool withStatus)
    {
        var names = new Dictionary<int, string>();
        async Task<string> Name(int id) { if (!names.TryGetValue(id, out var n)) names[id] = n = (await _master.GetUserAsync(id))?.DisplayName ?? $"user {id}"; return n; }
        var members = new List<(string Key, string Label, ReviewEntry E, Submission S)>();
        IReadOnlyList<DefectOption>? catalogue = null;
        async Task<string> OpName(string group, string? op) =>
            _options.Maker?.Operations.FirstOrDefault(x => x.Code == op)?.Name ?? (catalogue ??= await _store.GetDefectsAsync()).FirstOrDefault(o => o.Category == "ReworkOperation" && o.Stage == group && o.Operation == op)?.Name ?? op ?? "";
        // R78 (Astra R77 M3): the amendment chains of every booking with a recorded result, read in batches before the loop (R77 read
        // each booking's chain with its own queries: four per booking, 40,000 for a range of 10,000 results)
        var chains = await _store.ChainsAsync(views.Select(v => v.Submission).Where(x => x.Decisions.Any(d => Decisions.IsOutcome(d.Decision) && d.VersionNo == x.CurrentVersion))
            .Select(x => x.SubmissionId).ToList());
        foreach (var v in views)
        {
            var x = v.Submission; var p = x.Current;
            // R55: amendments and reversals skip verification and go to the approver's own list, never into the summary
            // (R56: they are already left out by the query; kept as a guard)
            if (_options.TwoLevel && x.AmendsSubmissionId is not null) continue;
            if (x.Status == SubmissionStatus.Voided) continue;   // R74: a voided duplicate is no booking of the row
            var (label, qty) = x.Kind switch
            {
                RegisterKinds.Rejection => (p.Defect ?? p.Category ?? "", p.Quantity ?? 0),
                // R59: a matrix rework reads "operation · phenomenon" (its booking point is a column of its own)
                RegisterKinds.Rework when BookingPoints.IsReworkGroup(p.ReworkStage) => ($"{await OpName(p.ReworkStage!, p.ReworkOperation)} · {p.Defect}", p.Operations ?? 0),
                RegisterKinds.Rework => ($"{p.ReworkStage} {p.ReworkOperation}".Trim() + (string.IsNullOrWhiteSpace(p.Defect) ? "" : $" · {p.Defect}"), p.Operations ?? 0),
                RegisterKinds.LeakTest => ($"Leak test {p.LeakResult}", 1),
                RegisterKinds.Production => ("Production count", 1),
                RegisterKinds.Transfer => (p.Direction ?? "Transfer", 1),
                _ => ("WIP count", 1),
            };
            var verifiedBy = x.Decisions.LastOrDefault(d => d.Decision == Decisions.Verify && d.VersionNo == x.CurrentVersion)?.DecidedBy;
            var returned = x.Status == SubmissionStatus.Returned ? x.Decisions.LastOrDefault(d => d.Decision == Decisions.Return) : null;
            var outcome = x.Decisions.LastOrDefault(d => Decisions.IsOutcome(d.Decision) && d.VersionNo == x.CurrentVersion);
            // R66 (Astra R65 H1): what the result is established to have been recorded against ("unknown": the HOD reconciles it)
            // R78 (Astra R77 M3): from the chains read in one batch above
            var bound = outcome is null ? null : await BindingOfAsync(x, outcome, chains.TryGetValue(x.SubmissionId, out var ch) ? ch : null);
            var point = BookingPoints.Of(_options.Points, x.Kind, p)?.Code;
            var key = string.Join("|", x.ShopId, x.StationCode, x.ProductionDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), x.ShiftCode, x.Kind, p.ModelId, label.ToUpperInvariant(), withStatus ? x.Status : "*", point);
            members.Add((key, label, new ReviewEntry(x.SubmissionId, x.CurrentVersion, x.Status, v.StatusText, x.CreatedAt, x.CreatedBy, await Name(x.CreatedBy), x.StationCode, p.MachineId, qty, p.CastingDate,
                verifiedBy, verifiedBy is int vb ? await Name(vb) : null, returned?.ReasonCode, returned?.Note, x.Versions.Count, p,
                outcome?.Decision, outcome is null ? null : await Name(outcome.DecidedBy), outcome?.DecidedAt, v.Awaiting, bound?.Kind, bound?.Id, bound?.Version, bound?.Reason,
                ApprovalRouteOf(x)), x));
        }
        return members;
    }

    /// <summary>R59: the most entries a "behind the cursor" list names (the count beside it is complete).</summary>
    public const int BehindCap = 200;

    /// <summary>R59: the entries (number and current version) a query matches, scoped like the list, at most <see cref="BehindCap"/>.
    /// With changedFrom and upToAt/upToId: what changed behind a later page's cursor after page one was read.</summary>
    public async Task<ServiceResult<IReadOnlyList<BehindEntry>>> BehindAsync(CurrentUser u, RegisterQuery q)
    {
        if (await ScopeAsync(u, q) is not { } scoped) return Fail<IReadOnlyList<BehindEntry>>(ErrorKind.Forbidden, "no_register_role", "Your account has no register role.");
        return ServiceResult<IReadOnlyList<BehindEntry>>.Ok((await _store.KeysAsync(scoped, BehindCap)).Select(k => new BehindEntry(k.Id, k.Version)).ToList());
    }

    /// <summary>R59: the commit watermark a screen keeps with its first page of any list (see <see cref="ReviewSummaryAsync"/>).</summary>
    public async Task<ServiceResult<string>> WatermarkAsync(CurrentUser u) => RoleOf(u) == RegisterRoles.None
        ? Fail<string>(ErrorKind.Forbidden, "no_register_role", "Your account has no register role.")
        : ServiceResult<string>.Ok((await _store.WatermarkAsync()).ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>B3 (Astra H9): complete counts of the entries the reader may see, by shop, day, shift and status, counted in SQL.
    /// The screens show "showing N of M" from these when a list reaches its limit.</summary>
    public async Task<ServiceResult<IReadOnlyList<RegisterCount>>> CountsAsync(CurrentUser u, RegisterQuery q)
    {
        if (await ScopeAsync(u, q) is not { } scoped) return Fail<IReadOnlyList<RegisterCount>>(ErrorKind.Forbidden, "no_register_role", "Your account has no register role.");
        var counts = (await _store.CountByShiftAsync(scoped)).Where(c => scoped.Status is null || c.Status == scoped.Status).ToList();   // covered shifts in SQL (R58)
        return ServiceResult<IReadOnlyList<RegisterCount>>.Ok(counts.OrderBy(c => c.ProductionDate).ThenBy(c => c.ShopId).ThenBy(c => c.ShiftCode, StringComparer.Ordinal).ThenBy(c => c.Status, StringComparer.Ordinal).ToList());
    }

    /// <summary>Start shift: the signed-in person (never a name picked from a list) records the station and machines they run.</summary>
    public async Task<ServiceResult<ShiftAttendance>> StartShiftAsync(CurrentUser u, string? stationCode, int? shopId, DateOnly date, string shift, IReadOnlyList<int>? machineIds, int? app = null, Guid? expectedAttendanceId = null, bool renew = false)
    {
        await BindAllocationClockAsync();
        var role = RoleOf(u);
        // B14 (Astra M1): an operator's shift start comes from the current register app only (an older app kept whole by its worker
        // cannot start a stint either)
        if (role == RegisterRoles.Operator && RegisterApp.Check(app) is { } bad)
            return Fail<ShiftAttendance>(ErrorKind.Conflict, bad.Code, bad.Older ? AppOutOfDateAction : AppNotSupportedAction);
        if (!(await _master.GetShiftDefinitionsAsync()).Any(s => s.ShiftCode == shift && s.IsActive)) return Fail<ShiftAttendance>(ErrorKind.Validation, "shift_unknown", "Unknown shift.");
        // R52: the range is around the plant's CURRENT production day (the tablet offers it and the day before), not the UTC
        // calendar date: between midnight UTC and the first shift (05:30 to 06:00 in India) the UTC date is already a day ahead
        var today = await ProductionDayAsync();
        if (date > today.AddDays(1) || date < today.AddDays(-1)) return Fail<ShiftAttendance>(ErrorKind.Validation, "date_out_of_range", "A shift is started on its own production day.");
        int shop; string? code = null; var machines = (machineIds ?? []).Distinct().ToList();
        if (role == RegisterRoles.Operator)
        {
            var station = (await MyStationsAsync(u)).Value?.FirstOrDefault(s => s.Code == stationCode);
            if (station is null) return Fail<ShiftAttendance>(ErrorKind.Forbidden, "station_not_assigned", "You are not assigned to this station.");
            if (_options.SupervisedTrial && !await ReadyForTrialAsync(date))
                return Fail<ShiftAttendance>(ErrorKind.Conflict, "trial_not_ready", TrialNotReady);
            shop = station.ShopId; code = station.Code;
            var roster = await StationRosterAsync(station, date, shift);
            // R83 follow-up (Astra R83 M2, Fable M1): with no machine list at Start (plant profile) the server takes the station's
            // machines in service for that day AND shift itself; what the tablet sent is not used, so a machine retired between
            // shifts (or a day list wider than the shift's) cannot stop a Start the operator has no way to change. The tablet shows
            // the set the context returns. The stint stores no list (the roster is worked out when read, see ContextAsync): a
            // station's whole roster does not fit the stint's list column, and the server checks each booking against the roster.
            if (!_options.MachinesAtStart) machines = [];
            else if (machines.Any(m => !roster.Contains(m))) return Fail<ShiftAttendance>(ErrorKind.Validation, "machine_not_in_service", "A chosen machine does not work at this station or is not in service that day.");
        }
        else if (role is RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)
        {
            if (shopId is not int sid || !await MayReviewAsync(u, sid, date, shift)) return Fail<ShiftAttendance>(ErrorKind.Forbidden, "shop_not_assigned", "You do not review this shop.");
            shop = sid; machines = [];
        }
        else return Fail<ShiftAttendance>(ErrorKind.Forbidden, "no_shift_role", "Your account does not start floor shifts.");
        // B4 (Astra M4): a shift that is already final (closed, or confirmed as not worked) is not started again; the check and
        // the start run under the shop-shift's lock, so a close cannot slip in between.
        return await _store.InShiftLockAsync(shop, date, shift, async () =>
        {
            var close = await _store.GetShiftCloseAsync(shop, date, shift);
            if (ShiftCloseStatus.IsFinal(close?.Status))
                return Fail<ShiftAttendance>(ErrorKind.Conflict, "shift_final", close!.Status == ShiftCloseStatus.NotWorked ? "This shift was recorded as not worked. A late entry needs the plant Quality Manager to reopen it." : "This shift is already closed. A late entry needs the plant Quality Manager to reopen it.", close.Status);
            var stamp = Now;
            if (role == RegisterRoles.Operator && _options.SupervisedTrial && !await ReadyForTrialAsync(date, stamp))
                return Fail<ShiftAttendance>(ErrorKind.Conflict, "trial_not_ready", TrialNotReady);
            var a = new ShiftAttendance(Guid.NewGuid(), u.Id, shop, code, date, shift, machines, stamp, null);
            var active = await _store.StartAttendanceAsync(a, expectedAttendanceId, today, renew);
            return active is null
                ? Fail<ShiftAttendance>(ErrorKind.Conflict, "stint_changed", "The active shift changed. Refresh and check your shift before starting again.")
                : ServiceResult<ShiftAttendance>.Ok(active);
        });
    }

    public async Task<ServiceResult<TrialCheck>> TrialAsync(CurrentUser user, DateOnly day, IEnumerable<string> shifts, Func<int,string?> customer)
    {
        await BindAllocationClockAsync();
        if (RoleOf(user) is not (RegisterRoles.Management or RegisterRoles.PlantQualityManager))
            return Fail<TrialCheck>(ErrorKind.Forbidden,"not_plant_reader","You cannot read this report.");
        return ServiceResult<TrialCheck>.Ok(await InspectTrialAsync(day, shifts, customer));
    }

    private const string TrialNotReady = "Trial checks failed. Ask the Quality Manager to check daily GDC assignments and both shifts. Refresh after correction.";
    private async Task<bool> ReadyForTrialAsync(DateOnly day, DateTime? at = null)
    {
        var shifts = (await _master.GetShiftDefinitionsAsync()).Where(s => s.IsActive).Select(s => s.ShiftCode).ToArray();
        return (await InspectTrialAsync(day, shifts, _options.TrialCustomer!, at)).ChecksPassed;
    }

    public Task<TrialCheck> InspectCandidateAsync(DateOnly day, DailyCell[] rows) =>
        InspectTrialAsync(day, ["S1","S2"], _options.TrialCustomer ?? (_ => null), candidate: rows);

    private async Task<TrialCheck> InspectTrialAsync(DateOnly day, IEnumerable<string> shifts, Func<int,string?> customer, DateTime? at = null, DailyCell[]? candidate = null)
    {
        var allStations = await _store.GetStationsAsync();
        var stations = allStations.Where(s=>s.IsActive && s.Kinds.Contains(RegisterKinds.Rejection)).ToList();
        // Read each live input once per inspection, including inside the write lock.
        var changes = await _store.GetStationMapChangesAsync();
        var history = MachineHistory.Build(await _master.GetMachineStatusEventsAsync());
        var machines = await _master.GetMachinesAsync(null,null,null);
        HashSet<int> casting=[], machining=[];
        var rosters = new List<TrialRoster>();
        var castingRosters = new Dictionary<(string,string),IReadOnlyList<int>>();
        foreach (var shift in shifts)
        {
            var (from,to) = await WindowAsync(day,shift);
            var mapped = StationMachines.During(allStations,changes,from,to);
            var available = machines.Where(m=>history.TryGetValue(m.Id,out var h) ? h.ActiveDuring(from,to) : m.IsActive)
                .ToLookup(m=>m.ShopId,m=>m.Id);
            foreach (var s in stations.Where(x => Stages.Detection.Contains(x.Stage)))
            {
                var effective = mapped.FirstOrDefault(x=>x.Code==s.Code) ?? s;
                IReadOnlyList<int> ids = _options.StageTraceability && IsDownstream(effective) && effective.Machines.Count==0
                    ? [] : StationMachines.AtStation(effective,mapped,available[s.ShopId].ToList());
                rosters.Add(new(s.Code,s.Stage,shift,IsDownstream(s) || ids.Any()));
                if (s.Stage == Stages.Gdc) { casting.UnionWith(ids); castingRosters[(s.Code,shift)] = ids; }
                if (s.Stage == Stages.Machining) machining.UnionWith(ids);
            }
        }
        return TrialCheck.Inspect(_options,day,shifts,await _store.GetModelsAsync(),
            customer,casting,machining,stations.Select(s=>s.Stage),rosters,castingRosters,at ?? Now,candidate);
    }

    public async Task<ServiceResult<RegisterContext>> ContextAsync(CurrentUser u, DateOnly date)
    {
        await BindAllocationClockAsync();
        var role = RoleOf(u);
        if (role == RegisterRoles.None) return Fail<RegisterContext>(ErrorKind.Forbidden, "no_register_role", "Your account has no register role.");
        var stations = new List<StationContext>();
        var readable = await ReadableShopsAsync(u);
        if (role != RegisterRoles.Management)
        {
            // Operators: their own stations. Quality Managers: every station of the shops they review (to read and amend entries).
            var machines = await _master.GetMachinesAsync(null, null, null);
            var list = role == RegisterRoles.Operator ? (await MyStationsAsync(u)).Value!
                : (await _store.GetStationsAsync()).Where(s => s.IsActive && (readable is null || readable.Contains(s.ShopId))).ToList();
            foreach (var s in list)
            {
                var roster = (await StationRosterAsync(s, date)).ToHashSet();
                stations.Add(new StationContext(s.Code, s.ShopId, s.Name, s.Stage, ActionsAt(s),
                    machines.Where(m => m.ShopId == s.ShopId && roster.Contains(m.Id)).OrderBy(m => m.MachineCode, StringComparer.Ordinal).Select(m => new MachineRef(m.Id, m.MachineCode, m.MachineName)).ToList()));
            }
        }
        // The open stint (started, not ended) on the day before, the day or the day after: a night shift crosses midnight.
        ShiftAttendance? open = null, latest = null;
        if (role is RegisterRoles.Operator or RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)
            foreach (var d in new[] { date.AddDays(-1), date, date.AddDays(1) })
                foreach (var a in await _store.ListAttendanceAsync(u.Id, null, d, null))
                {
                    // B11 (Astra M3): the same open-stint rule as a punch: a stint whose handover the QM confirmed is not open
                    if (OpenStint(a) && (open is null || a.StartedAt > open.StartedAt)) open = a;
                    if (a.IsOperatorStint && (latest is null || a.StartedAt > latest.StartedAt)) latest = a;
                }
        // B11 (Astra M3): with no stint open, the operator's latest stint when a Quality Manager confirmed its handover: the start
        // screen says so and offers to start the shift again
        // R83 follow-up: a stint started with no machine list (Register:MachinesAtStart off) runs every machine of its station in
        // service that day and shift; the context names them, so the tablet's form and board show the shift's machines
        if (open is { StationCode: { } openCode, MachineIds.Count: 0 } && !_options.MachinesAtStart
            && (await _store.GetStationsAsync()).FirstOrDefault(s => s.Code == openCode) is { } openStation)
            open = open with { MachineIds = (await StationRosterAsync(openStation, open.ProductionDate, open.ShiftCode)).OrderBy(m => m).ToList() };
        var handedOver = open is null && latest is { HandedOver: true } && latest.HandoverBy != u.Id ? latest : null;
        // A Close can be settled after an operator moves station. Supply labels only for their assigned stations' shops.
        var contextShopIds = role == RegisterRoles.Operator ? stations.Select(s => s.ShopId).ToHashSet() : readable;
        // R59 revised: a shop verified under a dated reciprocal cover is offered in the shop list too. R60 (Astra R59 M3): only on the
        // cover's own days, From to To inclusive (the rule the entry list applies in SQL), so the picker and the list never disagree
        if (role == RegisterRoles.QualityManager && contextShopIds is not null && (await ReciprocalShopsAsync(u)).Where(d => d.From <= date && (d.To is not DateOnly to || date <= to)).Select(d => d.ShopId).ToList() is { Count: > 0 } partner)
            contextShopIds = contextShopIds.Union(partner).ToHashSet();
        var shops = (await _master.GetAllShopsAsync()).Where(s => s.IsActive && (contextShopIds is null || contextShopIds.Contains(s.Id)))
            .Select(s => new ShopRef(s.Id, s.ShopCode, s.ShopName)).ToList();
        var alternates = new List<PersonRef>();
        // Names are needed on the review and handover screens only. Keep the directory within
        // the reviewer's assigned shops. Entries from temporary cover retain their audit IDs.
        var shopMachines = new List<ShopMachineRef>(); var people = new List<PersonRef>();
        if (role != RegisterRoles.Operator)
        {
            var at = (await _store.GetStationsAsync()).SelectMany(s => s.Machines.Select(m => (m, s.Code))).ToDictionary(x => x.m, x => x.Code);
            shopMachines = (await _master.GetMachinesAsync(null, null, null)).Where(m => shops.Any(s => s.Id == m.ShopId))
                .Select(m => new ShopMachineRef(m.Id, m.ShopId, m.MachineCode, m.MachineName, at.GetValueOrDefault(m.Id), m.IsActive)).ToList();
            if (role is RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)
            {
                foreach (var person in (await _master.GetUsersAsync(search: null, isActive: null, shopIds: readable)).OrderBy(x => x.DisplayName, StringComparer.CurrentCulture))
                {
                    var staffRole = RegisterRoleMap.For(person.Role?.RoleName ?? "");
                    if (staffRole is not (RegisterRoles.Operator or RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) continue;
                    var label = new PersonRef(person.Id, person.DisplayName);
                    people.Add(label);
                    if (person.Id != u.Id && person.IsActive && staffRole != RegisterRoles.Operator) alternates.Add(label);
                }
            }
        }
        var displayName = (await _master.GetUserAsync(u.Id))?.DisplayName ?? "";
        var allocationAt = Now;
        // Limit tablet payloads without pruning the server history used for delayed submissions.
        DateOnly[] days = open != null && open.ProductionDate != date ? [date, open.ProductionDate] : [date];
        var history = _options.Maker?.Effective(_options, date, allocationAt);
        var allocated = history?.Where(a => days.Contains(a.Day)).ToArray();
        var carried = _options.Maker?.Carried(_options,date,allocationAt).Select(x=>x.Cell).Distinct().ToArray() ?? [];
        return ServiceResult<RegisterContext>.Ok(new RegisterContext(role, u.Id, displayName, SourceFor(date), _options.Synthetic, date, stations, open, shops, alternates, shopMachines, people, handedOver, _options.TwoLevel ? 2 : 1,
            new RegisterLayout(_options.Points, _options.ReviewTeams, BookingPoints.ReworkGroups), _options.OneWheelPerPunch, _options.CavityRequired, _options.UnreadableCavityAllowed, _options.LeakNoRetest,
            _options.OneWeldPerBooking, _options.WeldingOps, SelectedReview: _options.TwoLevel,
            MachinesAtStart: _options.MachinesAtStart, CastingDateAtMachining: _options.CastingDateAtMachining, MonthEndLockDays: _options.MonthEndLockDays, MonthEndHodDays: _options.MonthEndHodDays,
            CastingShifts: await CastingScheduleAsync(), StageTraceability: _options.StageTraceability, AutomaticDetection: _options.AutomaticDetection, HoldBookingDays: _options.HoldBookingDays, ServerUtc: _time.GetUtcNow(), ConfirmedRules: _options.ConfirmedRules, CastingCells: _options.CastingCells,
            ShopManagementReport: _options.ConfirmedRules && role == RegisterRoles.QualityManager && _options.ShopReportManagers?.Contains(u.Id) == true,
            MakerWorkflow: _options.Maker != null, DailyCells: allocated, AllocationDays: days, DailyRequired: _options.RequireDailyAssignments || _options.Allocations != null || !_options.Synthetic || history is {Length: >0},
            PreviousAllocationUntilUtc: carried.Length > 0
                ? date.ToDateTime(_options.DailyAssignmentDeadline,DateTimeKind.Utc).AddMinutes(-330) : null,
            PreviousAllocationDay: date, CarriedCells: carried, AllocationVersion: _options.Allocations?.At(allocationAt)?.Version,
            AllocationPublishing: role==RegisterRoles.QualityManager && _options.Allocations!=null && stations.Any(s=>s.Stage==Stages.Gdc && _options.CanPublish(u.Id,s.ShopId) && shops.Any(x=>x.Id==s.ShopId))));
    }

    /// <summary>R84 (Astra R83 follow-up M3): the schedule a casting shift is chosen from, by casting date (see <see cref="CastingSchedule"/>).
    /// Before the cutover: Register:CastingShiftsBeforeCutover when set (the plant states that its old stock was cast on S1/S2: to be
    /// confirmed before installation), else the historical schedule (Register:HistoricalShifts, A/B/C); only codes in the shift table.</summary>
    private async Task<CastingSchedule> CastingScheduleAsync()
    {
        var cal = _calendar is null ? null : await _calendar.GetAsync();
        if (cal?.HistoricalUntil is not DateOnly until) return new CastingSchedule(null, []);
        var defined = (await _master.GetShiftDefinitionsAsync()).OrderBy(x => x.SortOrder).ThenBy(x => x.StartTime).Select(x => x.ShiftCode).Distinct(StringComparer.Ordinal).ToList();
        var before = (IEnumerable<string>?)_options.CastingShiftsBeforeCutover ?? cal.HistoricalCodes;
        return new CastingSchedule(until, defined.Where(before.Contains).ToList());
    }

    public async Task<ServiceResult<int>> EndShiftAsync(CurrentUser u) => ServiceResult<int>.Ok(await _store.EndAttendanceAsync(u.Id, Now));

    public async Task<ServiceResult<ShiftCover>> AssignCoverAsync(CurrentUser u, int shopId, DateOnly date, string shift, int coverUserId, string? alternateLogin = null)
    {
        if (!await MayReviewAsync(u, shopId, date, shift) || (RoleOf(u) == RegisterRoles.QualityManager && !(await _master.GetUserShopIdsAsync(u.Id)).Contains(shopId)))
            return Fail<ShiftCover>(ErrorKind.Forbidden, "not_reviewer", "You do not review this shop.");
        var hasLogin = !string.IsNullOrWhiteSpace(alternateLogin);
        var cover = hasLogin && coverUserId == 0 ? await _master.FindUserByLoginAsync(alternateLogin!.Trim())
            : !hasLogin && coverUserId > 0 ? await _master.GetUserAsync(coverUserId) : null;
        if (cover is null || !cover.IsActive || RegisterRoleMap.For(cover.Role?.RoleName ?? "") is not (RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager))
            return Fail<ShiftCover>(ErrorKind.Validation, "cover_not_supervisor", "The alternate must be an active supervisor or Quality Manager.");
        var c = new ShiftCover(shopId, date, shift, cover.Id, u.Id, Now);
        await _store.AddCoverAsync(c);
        return ServiceResult<ShiftCover>.Ok(c);
    }

    /// <summary>The handover and close view of one shop-shift: what is pending, returned, missing or unsynced, machine by machine.</summary>
    public async Task<ServiceResult<HandoverView>> HandoverAsync(CurrentUser u, int shopId, DateOnly date, string shift, int unsyncedOnDevice = 0)
    {
        var role = RoleOf(u);
        var mayRead = role == RegisterRoles.Operator ? (await _master.GetUserShopIdsAsync(u.Id)).Contains(shopId) : role != RegisterRoles.None && (await ReadableShopsAsync(u) is null || await MayReviewAsync(u, shopId, date, shift));
        if (!mayRead) return Fail<HandoverView>(ErrorKind.Forbidden, "shop_not_assigned", "This shop is outside your scope.");
        return ServiceResult<HandoverView>.Ok(await BuildHandoverAsync(shopId, date, shift, Math.Max(0, unsyncedOnDevice)));
    }

    private async Task<HandoverView> BuildHandoverAsync(int shopId, DateOnly date, string shift, int unsynced)
    {
        var all = await _store.ListAsync(new RegisterQuery([shopId], date, date, shift, null, null, 0));   // every entry (Astra H9)
        var facts = PostedView.ResolveStages(all);
        var (from, to) = await WindowAsync(date, shift);
        var rosterStations = (await StationsDuringAsync(from, to))
            .Select(st => st with { Kinds = ActionsAt(st) }).ToList();
        var roster = StationMachines.Producing(shopId, rosterStations, await RosterAsync(shopId, date, shift));
        // R128 D15: a machine whose count was entered but is not approved yet is not one without a count
        string? Waits(int machineId)
        {
            var counts = all.Where(s => s.Kind == RegisterKinds.Production && s.AmendsSubmissionId is null && s.Current.MachineId == machineId).ToList();
            return counts.Any(s => SubmissionStatus.IsAwaitingReview(s.Status)) ? "awaiting" : counts.Any(s => s.Status == SubmissionStatus.Returned) ? "returned" : null;
        }
        var machines = MachineShiftRules.Classify(roster, facts).Select(m => m.State == MachineShiftState.CountMissing ? m with { CountWaits = Waits(m.MachineId) } : m).ToList();
        int pending = all.Count(s => s.Status == SubmissionStatus.Submitted), returned = all.Count(s => s.Status == SubmissionStatus.Returned) - Settled(all).Count;
        int verified = all.Count(s => s.Status == SubmissionStatus.Verified);   // R55: verified, awaiting the approver
        // R57 (Astra R56 M4): the same queues as the morning screen. With two levels a submitted amendment or reversal skips
        // verification: it waits for the HOD, so it is never "awaiting verification" (the verifier cannot clear it).
        int adjustments = _options.TwoLevel ? all.Count(s => s.Status == SubmissionStatus.Submitted && s.AmendsSubmissionId is not null) : 0;
        // R61 (Astra R60 H3): a HOD's month-end resolution waits for ANOTHER HOD (Awaiting.AnotherHod), never for verification
        int anotherHod = all.Count(s => AwaitingOf(s, _options.TwoLevel) == Awaiting.AnotherHod);
        int toVerify = pending - adjustments - (_options.TwoLevel ? anotherHod : 0);
        int counted = machines.Count(m => m.CountWaits == "awaiting"), missing = machines.Count(m => m.State == MachineShiftState.CountMissing) - counted, unconfirmed = machines.Count(m => m.State == MachineShiftState.ZeroRejectsUnconfirmed);
        var ex = new List<string>();
        if (machines.Any(m => m.State == MachineShiftState.Conflict)) ex.Add(MachineShiftState.Conflict);
        if (toVerify > 0) ex.Add(_options.TwoLevel ? $"{toVerify} pending for verification" : $"{toVerify} awaiting approval");
        if (anotherHod > 0) ex.Add($"{anotherHod} corrected by the HOD after month-end, awaiting another HOD");
        if (verified > 0) ex.Add($"{verified} verified and awaiting approval");
        if (adjustments > 0) ex.Add(adjustments == 1 ? "1 adjustment awaiting the HOD's approval" : $"{adjustments} adjustments awaiting the HOD's approval");
        if (returned > 0) ex.Add($"{returned} returned for correction");
        if (missing > 0) ex.Add($"{missing} machine{(missing > 1 ? "s" : "")} without a production count");
        if (counted > 0) ex.Add($"{counted} machine{(counted > 1 ? "s" : "")} with a production count awaiting approval");
        if (unconfirmed > 0) ex.Add($"{unconfirmed} machine{(unconfirmed > 1 ? "s" : "")} ran with no rejects punched and none confirmed");
        if (unsynced > 0) ex.Add($"{unsynced} saved on a tablet and not yet confirmed by the server");
        // B3 (Astra H4): every operator who worked this shop-shift hands over: their tablet reported nothing of the shift left on
        // it, or a Quality Manager confirmed the handover with a reason. Until then the shift cannot be closed.
        var attendance = await _store.ListAttendanceAsync(null, shopId, date, shift);
        var handovers = new List<PendingHandover>();
        foreach (var g in attendance.Where(a => a.IsOperatorStint && !a.HandedOver).GroupBy(a => (a.UserId, a.StationCode)))
        {
            var name = (await _master.GetUserAsync(g.Key.UserId))?.DisplayName ?? $"user {g.Key.UserId}";
            var last = g.OrderBy(a => a.StartedAt).Last();
            handovers.Add(new PendingHandover(last.Id, g.Key.UserId, name, g.Key.StationCode, g.Min(a => a.StartedAt), last.EndedAt));
            ex.Add($"Handover not confirmed: {name} at {g.Key.StationCode}");
        }
        var close = await _store.GetShiftCloseAsync(shopId, date, shift);
        var status = close?.Status ?? ShiftCloseStatus.Open;
        var sups = (await _master.GetAllUserShopsAsync()).Where(x => x.ShopId == shopId).Select(x => x.UserId).ToHashSet();
        var supervisors = new List<int>();
        foreach (var id in sups) { var user = await _master.GetUserAsync(id); if (user is { IsActive: true } && RegisterRoleMap.For(user.Role?.RoleName ?? "") == RegisterRoles.QualityManager) supervisors.Add(id); }
        supervisors.AddRange((await _store.GetCoversAsync(shopId, date, shift)).Select(c => c.UserId));
        return new HandoverView(shopId, date, shift, status, pending, returned, missing, unconfirmed, unsynced, await _store.LastReceiptAsync(shopId, date, shift), machines, ex, supervisors.Distinct().OrderBy(x => x).ToList(),
            attendance, handovers, close?.Note, AwaitingApproval: verified, AdjustmentsAwaitingApproval: adjustments, AwaitingVerification: _options.TwoLevel ? toVerify : 0, AwaitingAnotherHod: anotherHod, CountsAwaitingApproval: counted);
    }

    /// <summary>
    /// Close the shift. With anything open the shift is "Shift ended — exceptions open" (the exceptions are listed); with none it
    /// is "Closed" and the close time freezes the shift-close view. Operators record that their shift ended; a Quality Manager
    /// (or the cover) closes it.
    /// </summary>
    /// B11 (Astra H4): an operator's Close names the stint it is for (<paramref name="attendanceId"/>, taken when Close was pressed):
    /// only that stint is ended, and handed over with this person's earlier stints of the shop-shift that already ended; a stint in
    /// another shop, shift or station is never touched. B11 (Astra H3): <paramref name="closeId"/> is the Close's own number; a
    /// repeat is answered without doing it again, and a Close cancelled by a settle is refused.
    public async Task<ServiceResult<HandoverView>> CloseShiftAsync(CurrentUser u, int shopId, DateOnly date, string shift, int unsyncedOnDevice = 0, Guid? attendanceId = null, Guid? closeId = null, int? app = null)
    {
        var role = RoleOf(u);
        var reviewer = await MayReviewAsync(u, shopId, date, shift);
        if (!reviewer && !(role == RegisterRoles.Operator && (await _master.GetUserShopIdsAsync(u.Id)).Contains(shopId)))
            return Fail<HandoverView>(ErrorKind.Forbidden, "shop_not_assigned", "This shop is outside your scope.");
        // B3 (Astra H4): an operator hands over only from a tablet that holds nothing of the shift. The tablet reports its count;
        // the server refuses the handover while it is not zero, and the screen keeps the person on the shift.
        if (role == RegisterRoles.Operator && attendanceId is null)
            return Fail<HandoverView>(ErrorKind.Validation, "attendance_required", "This Close does not say which shift it closes. Reload the register and close your shift again.");
        if (role == RegisterRoles.Operator && unsyncedOnDevice > 0)
            return Fail<HandoverView>(ErrorKind.Conflict, "entries_on_tablet", $"{unsyncedOnDevice} entries are still on this tablet. Send them before you close your shift.", unsyncedOnDevice.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // R128: a reviewer closes a shift that exists and has started. (An operator who started the wrong shift can still close it.)
        if (role != RegisterRoles.Operator)
        {
            if (!(await _master.GetShiftDefinitionsAsync()).Any(s => s.ShiftCode == shift && s.IsActive) && await _store.GetShiftCloseAsync(shopId, date, shift) is null
                && await _store.CountAsync(new RegisterQuery([shopId], date, date, shift, null, null, 0)) == 0)
                return Fail<HandoverView>(ErrorKind.Validation, "shift_unknown", "Unknown shift.");
            if (await NotBegunAsync(date, shift)) return Fail<HandoverView>(ErrorKind.Validation, "shift_not_begun", ShiftNotBegun);
        }
        return await _store.InShiftLockAsync(shopId, date, shift, async () =>
        {
            CloseReceipt? receipt = null;
            if (role == RegisterRoles.Operator)
            {
                // B11 (Astra H3): a Close's number is answered once: a repeat of a Close that was done gets the shift as it is now, a
                // Close the tablet cancelled (its answer was lost) is refused, and a number of someone else's Close is refused
                if (closeId is Guid cid && await _store.HoldCloseOpAsync(cid) is { } op)
                {
                    // B12 (Astra L1): a repeat names the same stint AND the same shop, day and shift as the Close that was done
                    if (op.UserId != u.Id || (op.Outcome == CloseOutcomes.Closed && (op.AttendanceId != attendanceId || op.ShopId != shopId || op.ProductionDate != date || op.ShiftCode != shift)))
                        return Fail<HandoverView>(ErrorKind.Conflict, "close_id_reused", "This Close number was already used for another Close. Close your shift again.");
                    if (op.Outcome == CloseOutcomes.Cancelled)
                        return Fail<HandoverView>(ErrorKind.Conflict, "close_cancelled", CloseCancelled);
                    return ServiceResult<HandoverView>.Ok(await BuildHandoverAsync(shopId, date, shift, 0) with { Close = new CloseReceipt(op.CloseId, op.AttendanceId!.Value, op.Outcome, shopId, date, shift) });
                }
            }
            // A stored operator Close can be replayed after an upgrade. Every new
            // Close, including the reviewer's shop-shift decision, needs the current app.
            if (RegisterApp.Check(app) is { } bad)
                return Fail<HandoverView>(ErrorKind.Conflict, bad.Code, bad.Older ? AppOutOfDateAction : AppNotSupportedAction);
            if (role == RegisterRoles.Operator)
            {
                // B11 (Astra H4): "Close my shift" closes the stint it names, in this shop-shift, and nothing else
                var all = (await _store.ListAttendanceAsync(u.Id, shopId, date, shift)).Where(a => a.IsOperatorStint).ToList();
                var target = all.FirstOrDefault(a => a.Id == attendanceId);
                if (target is null) return Fail<HandoverView>(ErrorKind.Conflict, "attendance_mismatch", "This Close is for a shift you did not start in this shop and shift, so nothing was closed. Check your shift.");
                // a Close that names a stint already ended while a later stint of this person is open (the screen was opened before
                // the shift was started again, in another tab or at another station) closes nothing: the person checks and closes again
                if (target.EndedAt is not null && all.Any(a => a.EndedAt is null && a.Id != target.Id))
                    return Fail<HandoverView>(ErrorKind.Conflict, "stint_changed", StintChanged);
                var now = Now;
                // B12 (Astra H4): the handover covers the named stint and this person's EARLIER stints of the shop-shift that already
                // ended; a later stint (started after the named one, even one already ended) is never acknowledged by this Close.
                // B13 (Astra M5): "earlier" must be established: a stint that started at the same stored time as the named one cannot be
                // ordered, so it is left for review (its handover is confirmed by its own Close or by the QM), never acknowledged here
                var ack = all.Where(a => !a.HandedOver && (a.Id == target.Id || (a.EndedAt is not null && a.StartedAt < target.StartedAt))).Select(a => a.Id).ToList();
                await _store.MarkHandoverAsync(ack, u.Id, now, null);
                if (target.EndedAt is null) await _store.EndAttendanceByIdsAsync([target.Id], now);
                if (closeId is Guid id) { await _store.AddCloseOpAsync(new CloseOp(id, u.Id, target.Id, shopId, date, shift, CloseOutcomes.Closed, now)); receipt = new CloseReceipt(id, target.Id, CloseOutcomes.Closed, shopId, date, shift); }
            }
            var h = await BuildHandoverAsync(shopId, date, shift, Math.Max(0, unsyncedOnDevice));
            var cur = await _store.GetShiftCloseAsync(shopId, date, shift);
            h = h with { Close = receipt };
            if (ShiftCloseStatus.IsFinal(cur?.Status)) return ServiceResult<HandoverView>.Ok(h);
            var next = h.Exceptions.Count > 0 || !reviewer
                ? new ShiftClose(shopId, date, shift, ShiftCloseStatus.ExceptionsOpen, null, null, cur?.ReopenedBy, cur?.ReopenedAt, cur?.ReopenReason, (cur?.Version ?? 0) + 1)
                : new ShiftClose(shopId, date, shift, ShiftCloseStatus.Closed, u.Id, Now, cur?.ReopenedBy, cur?.ReopenedAt, cur?.ReopenReason, (cur?.Version ?? 0) + 1);
            if (!await _store.TrySaveShiftCloseAsync(next, cur?.Version ?? 0)) return Fail<HandoverView>(ErrorKind.Conflict, "concurrent_close", "Someone else changed this shift's state meanwhile. Refresh.");
            return ServiceResult<HandoverView>.Ok(h with { Status = next.Status });
        });
    }

    /// <summary>B3 (Astra H4): a Quality Manager confirms an operator's handover when the operator could not (left without closing,
    /// tablet out of service). The reason is recorded with the reviewer's name; the shift can then close.</summary>
    public async Task<ServiceResult<HandoverView>> ConfirmHandoverAsync(CurrentUser u, int shopId, DateOnly date, string shift, Guid attendanceId, string? reason)
    {
        if (!await MayReviewAsync(u, shopId, date, shift)) return Fail<HandoverView>(ErrorKind.Forbidden, "not_reviewer", "You do not review this shop and shift.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 400) return Fail<HandoverView>(ErrorKind.Validation, "reason_required", "Say how the handover was checked (for example: tablet checked, nothing waiting).");
        return await _store.InShiftLockAsync(shopId, date, shift, async () =>
        {
            var target = (await _store.ListAttendanceAsync(null, shopId, date, shift)).FirstOrDefault(a => a.Id == attendanceId && a.IsOperatorStint);
            if (target is null) return Fail<HandoverView>(ErrorKind.NotFound, "attendance_not_found", "That operator stint is not in this shift.");
            if (target.UserId == u.Id) return Fail<HandoverView>(ErrorKind.Forbidden, "self_handover", "Someone else confirms your handover.");
            var same = (await _store.ListAttendanceAsync(target.UserId, shopId, date, shift)).Where(a => a.IsOperatorStint && a.StationCode == target.StationCode && !a.HandedOver).ToList();
            var now = Now;
            await _store.MarkHandoverAsync(same.Select(a => a.Id).ToList(), u.Id, now, reason.Trim());
            // B11 (Astra M3): a stint whose handover the QM confirmed has ended: the operator's screen shows it ended (and offers to
            // start again) exactly when a punch of it is refused
            await _store.EndAttendanceByIdsAsync(same.Where(a => a.EndedAt is null).Select(a => a.Id).ToList(), now);
            return ServiceResult<HandoverView>.Ok(await BuildHandoverAsync(shopId, date, shift, 0));
        });
    }

    /// <summary>B11 (Astra H3): what became of the signed-in person's Close with this number. Closed: it was done (its stint is
    /// returned). Unknown: not seen (it may still arrive). With <paramref name="cancel"/>, a Close not seen is recorded as Cancelled
    /// under its lock, so it is refused if it arrives later: the tablet then knows for certain that the shift was not closed by it.</summary>
    public async Task<ServiceResult<CloseSettlement>> SettleCloseAsync(CurrentUser u, Guid closeId, bool cancel)
    {
        if (_options.Refusal(u) is { } off) return Fail<CloseSettlement>(ErrorKind.Forbidden, off.Code, off.Message);
        if (closeId == Guid.Empty) return Fail<CloseSettlement>(ErrorKind.Validation, "close_id_required", "The Close number is missing.");
        if (RoleOf(u) != RegisterRoles.Operator) return Fail<CloseSettlement>(ErrorKind.Forbidden, "not_operator", "Only the operator who pressed Close settles it.");
        var op = await _store.SettleCloseOpAsync(closeId, u.Id, cancel, Now);
        if (op is null) return ServiceResult<CloseSettlement>.Ok(new CloseSettlement(closeId, CloseOutcomes.Unknown, null, null, null, null));
        if (op.UserId != u.Id) return Fail<CloseSettlement>(ErrorKind.NotFound, "close_not_found", "No Close of yours has this number.");
        return ServiceResult<CloseSettlement>.Ok(new CloseSettlement(closeId, op.Outcome, op.AttendanceId, op.ShopId, op.ProductionDate, op.ShiftCode));
    }
    private const string StintChanged = "You started this shift again after this screen was opened, so nothing was closed. Check your shift and close it again.";
    private const string CloseCancelled = "This Close was cancelled on the tablet after its answer was lost, so it was not done. Check your shift, and close it again if it is still open.";

    /// <summary>B3 (Astra M2): a Quality Manager records that a shop-shift was not worked. Allowed only while it has no entry and
    /// nobody started a shift in it; the morning screen then no longer waits for it.</summary>
    public async Task<ServiceResult<ShiftClose>> MarkNotWorkedAsync(CurrentUser u, int shopId, DateOnly date, string shift, string? note)
    {
        if (!await MayReviewAsync(u, shopId, date, shift)) return Fail<ShiftClose>(ErrorKind.Forbidden, "not_reviewer", "You do not review this shop and shift.");
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 400) return Fail<ShiftClose>(ErrorKind.Validation, "note_required", "Say why the shift was not worked (for example: no production planned).");
        // B7 (Astra H6): a shift deactivated after it was reopened can still be settled: its own record names it
        if (!(await _master.GetShiftDefinitionsAsync()).Any(s => s.ShiftCode == shift && s.IsActive) && await _store.GetShiftCloseAsync(shopId, date, shift) is null)
            return Fail<ShiftClose>(ErrorKind.Validation, "shift_unknown", "Unknown shift.");
        // R83 follow-up (Fable M2): a shift of a FINAL month is not newly recorded as not worked (that states the month's production
        // after its figures are final); checked again under the shift lock, at the instant the record would be stamped
        if (await MonthFinalAtAsync(date, Now)) return Fail<ShiftClose>(ErrorKind.Forbidden, "month_final", MonthFinal(date));
        return await _store.InShiftLockAsync(shopId, date, shift, async () =>
        {
            if (await _store.CountAsync(new RegisterQuery([shopId], date, date, shift, null, null, 0)) > 0)
                return Fail<ShiftClose>(ErrorKind.Conflict, "shift_has_entries", "This shift has entries, so it was worked. Close it from the handover screen.");
            if ((await _store.ListAttendanceAsync(null, shopId, date, shift)).Any(a => a.IsOperatorStint))
                return Fail<ShiftClose>(ErrorKind.Conflict, "shift_has_attendance", "An operator started this shift, so it was worked. Close it from the handover screen.");
            var cur = await _store.GetShiftCloseAsync(shopId, date, shift);
            if (ShiftCloseStatus.IsFinal(cur?.Status)) return Fail<ShiftClose>(ErrorKind.Conflict, "already_final", "This shift is already closed.");
            // R84 (Astra R83 follow-up M4): the final-month check is made AFTER every read, at the one instant the record is stamped with,
            // so a request begun before the boundary and written after it is refused
            if (_hook?.BeforeShiftStamp is { } stamp) await stamp();
            var at = Now;
            if (await MonthFinalAtAsync(date, at)) return Fail<ShiftClose>(ErrorKind.Forbidden, "month_final", MonthFinal(date));
            var next = new ShiftClose(shopId, date, shift, ShiftCloseStatus.NotWorked, u.Id, at, cur?.ReopenedBy, cur?.ReopenedAt, cur?.ReopenReason, (cur?.Version ?? 0) + 1, note.Trim());
            if (!await _store.TrySaveShiftCloseAsync(next, cur?.Version ?? 0)) return Fail<ShiftClose>(ErrorKind.Conflict, "concurrent_close", "Someone else changed this shift's state meanwhile. Refresh.");
            return ServiceResult<ShiftClose>.Ok(next);
        });
    }

    public async Task<ServiceResult<ShiftClose>> ReopenShiftAsync(CurrentUser u, int shopId, DateOnly date, string shift, string reason)
    {
        if (RoleOf(u) != RegisterRoles.PlantQualityManager) return Fail<ShiftClose>(ErrorKind.Forbidden, "reopen_needs_plant_qm", "Only the plant Quality Manager reopens a closed shift.");
        if (string.IsNullOrWhiteSpace(reason)) return Fail<ShiftClose>(ErrorKind.Validation, "reason_required", "Give the reason for reopening.");
        if (reason.Trim().Length > NoteMax) return Fail<ShiftClose>(ErrorKind.Validation, "note_too_long", $"Keep the note to {NoteMax} characters.", NoteMax.ToString(System.Globalization.CultureInfo.InvariantCulture));
        // R83 follow-up (Fable M2): a shift of a FINAL month stays closed: nothing could be booked into it after a reopen anyway
        if (await MonthFinalAtAsync(date, Now)) return Fail<ShiftClose>(ErrorKind.Forbidden, "month_final", MonthFinal(date));
        // R84 (Astra R83 follow-up M4): under the shift's lock (as Close and Mark Not Worked), and checked again after the read at the
        // instant the reopen is stamped with
        return await _store.InShiftLockAsync(shopId, date, shift, async () =>
        {
            var cur = await _store.GetShiftCloseAsync(shopId, date, shift);
            if (!ShiftCloseStatus.IsFinal(cur?.Status)) return Fail<ShiftClose>(ErrorKind.Conflict, "not_closed", "This shift is not closed.");
            if (_hook?.BeforeShiftStamp is { } stamp) await stamp();
            var at = Now;
            if (await MonthFinalAtAsync(date, at)) return Fail<ShiftClose>(ErrorKind.Forbidden, "month_final", MonthFinal(date));
            var next = cur! with { Status = ShiftCloseStatus.ExceptionsOpen, ReopenedBy = u.Id, ReopenedAt = at, ReopenReason = reason.Trim(), Version = cur.Version + 1 };
            if (!await _store.TrySaveShiftCloseAsync(next, cur.Version)) return Fail<ShiftClose>(ErrorKind.Conflict, "concurrent_close", "Someone else changed this shift's state meanwhile. Refresh.");
            return ServiceResult<ShiftClose>.Ok(next);
        });
    }

    /// <summary>The figures of a period from the register (amended view, or the shift-close view when asOf is given).</summary>
    public async Task<(IReadOnlyList<PeriodRate> Rates, IReadOnlyList<PostedFact> Facts, IReadOnlyList<string> Missing)> PeriodAsync(IReadOnlyCollection<int>? shopIds, DateOnly from, DateOnly to, DateTime? asOf = null)
    {
        var p = await PeriodFactsAsync(shopIds, from, to, asOf);
        return (p.Rates, p.Booked, p.Missing);
    }

    /// <summary>B4 (Astra H4): a period's posted facts on both bases: Booked (every approved entry) and Kept (the rejection rate's
    /// basis: rejects of a machine-shift with no production count left out, as the morning screen), with the rates and the notes.</summary>
    public sealed record PeriodFacts(IReadOnlyList<PeriodRate> Rates, IReadOnlyList<PostedFact> Booked, IReadOnlyList<PostedFact> Kept, IReadOnlyList<string> Missing);

    public async Task<PeriodFacts> PeriodFactsAsync(IReadOnlyCollection<int>? shopIds, DateOnly from, DateOnly to, DateTime? asOf = null)
    {
        // B6 (Astra H8): a retired shop's approved history stays in its period: the shop's IsActive says whether it takes new
        // entries, not whether its past entries count
        var shops = (await _master.GetAllShopsAsync()).Where(s => shopIds is null || shopIds.Contains(s.Id)).ToList();
        var all = await _store.ListAsync(new RegisterQuery(shops.Select(s => s.Id).ToList(), from, to, null, null, null, 0));
        var facts = PostedView.Resolve(all, asOf);
        // B7 (Astra H6): every shift code that has approved facts, whether or not its definition is still active: a deactivated
        // shift's booked counts keep their shift identity, and a missing machine count there is still a missing count
        var shifts = (await _master.GetShiftDefinitionsAsync()).OrderBy(s => s.SortOrder).Select(s => s.ShiftCode)
            .Concat(facts.Select(f => f.ShiftCode)).Distinct(StringComparer.Ordinal).ToList();
        var missing = new List<string>();
        var missingKeys = new HashSet<(int, int, DateOnly, string)>();
        foreach (var shop in shops.Where(s => s.ShopCode is ShopCodes.Gdc or ShopCodes.Cnc))
            for (var d = from; d <= to; d = d.AddDays(1))
            {
                foreach (var sh in shifts)
                {
                    var shiftFacts = facts.Where(f => f.ShopId == shop.Id && f.ProductionDate == d && f.ShiftCode == sh).ToList();
                    if (shiftFacts.Count == 0) continue;
                    var roster = await ProducingRosterAsync(shop.Id, d, sh);
                    var gaps = MachineShiftRules.Classify(roster, shiftFacts).Where(m => m.State == MachineShiftState.CountMissing).ToList();
                    foreach (var g in gaps) missingKeys.Add((shop.Id, g.MachineId, d, sh));
                    if (gaps.Count > 0 && _options.ConfirmedRules)
                        missing.Add($"{d:d MMM} {sh} {shop.ShopCode}: {ProductionRules.MissingCounts(gaps.Count)}. Approved rejects retained on detection day.");
                    else if (gaps.Count > 0) missing.Add($"{d:d MMM} {sh} {shop.ShopCode}: {gaps.Count} machine count{(gaps.Count > 1 ? "s" : "")} missing, left out");
                }
            }
        // R129: a machine is named by its own code and shop, never by its number in the database (another machine may carry that number)
        var codes = missingKeys.Count == 0 || _options.ConfirmedRules ? [] : (await _master.GetMachinesAsync(null, null, null)).ToDictionary(m => m.Id, m => m.MachineCode);
        var (kept, excluded) = UncountedRejects.Exclude(facts, _options.ConfirmedRules ? [] : missingKeys, (shop, machine) => (shops.First(s => s.Id == shop).ShopCode, codes.GetValueOrDefault(machine)));
        missing.AddRange(excluded);
        var rates = RegisterRates.Period(kept, shops.Where(s => s.ShopCode == ShopCodes.Gdc).Select(s => s.Id).ToHashSet(), shops.Where(s => s.ShopCode == ShopCodes.Cnc).Select(s => s.Id).ToHashSet(), missing);
        return new PeriodFacts(rates, facts, kept, missing);
    }

    public string SourceFor(DateOnly from) => _options.Synthetic ? "Synthetic data (not plant figures)" : _options.Cutover is DateOnly c && from >= c ? $"Live approved register entries (cutover {c:d MMM yyyy})"
        : $"Historical workbook period: the register is not the source before cutover{(_options.Cutover is DateOnly c2 ? $" ({c2:d MMM yyyy})" : " (no cutover set)")}";

    /// <summary>A period's rates from approved entries: the amended view, or (asOf) the view as it stood at that time, e.g. the
    /// shift close. A period that starts before cutover gives no register figures (the workbook is the source there).</summary>
    public async Task<ServiceResult<PeriodReport>> PeriodReportAsync(CurrentUser u, DateOnly from, DateOnly to, DateTime? asOf)
    {
        var role = RoleOf(u);
        if (role is not (RegisterRoles.Management or RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Fail<PeriodReport>(ErrorKind.Forbidden, "not_reader", "Reports are for Quality Managers and Management.");
        if (to < from || to.DayNumber - from.DayNumber > 92) return Fail<PeriodReport>(ErrorKind.Validation, "period_invalid", "Choose a period of at most 93 days.");
        var view = asOf is DateTime a ? $"As it stood at {a:d MMM yyyy HH:mm} UTC (later amendments not applied)" : "Amended view (approved amendments and reversals applied)";
        if (!_options.Synthetic && !(_options.Cutover is DateOnly cut && from >= cut)) return ServiceResult<PeriodReport>.Ok(new PeriodReport(from, to, SourceFor(from), view, [], [], [], []));
        var shops = await ReadableShopsAsync(u); var part = await PartScopeAsync(shops); var inScope = await InScopeAsync(shops);
        var pf = await PeriodFactsAsync(shops, from, to, asOf);
        var (rates, facts, missing) = (pf.Rates, pf.Booked, pf.Missing);
        var names = (await _store.GetModelsAsync()).SelectMany(m => m.Dies.Select(d => (d.Id, Name: $"{m.ModelName} {d.CavityNo}"))).ToDictionary(x => x.Id, x => x.Name);
        var casting = (await _master.GetAllShopsAsync()).Where(s => s.ShopCode == ShopCodes.Gdc).Select(s => s.Id).ToHashSet();
        // R82 (Fable check H1): die rates on the rate basis (Kept), as the rate tiles beside them: a reject of a machine-shift with
        // no production count is left out of both (it is listed under "left out"), never kept in a die's numerator with no wheels
        var dies = DieRules.FromFacts(pf.Kept, casting, id => names.TryGetValue(id, out var n) ? n : $"die {id}");
        // A transfer into an area can be booked in a different shop. Only plant-wide readers can reconcile the whole balance.
        var wip = role is RegisterRoles.PlantQualityManager or RegisterRoles.Management
            ? WipRules.ForPeriod(facts, from, to) : [];
        return ServiceResult<PeriodReport>.Ok(new PeriodReport(from, to, SourceFor(from), view, rates, missing, dies, wip) { WholePlant = part.Count == 0, Shops = part, CastingInScope = inScope.Casting, MachiningInScope = inScope.Machining, RejectsCounted = _options.ConfirmedRules });
    }

    /// <summary>R59 revised: approved rejections and rework of a period by BOOKED shift and by REPORTED shift (S1/S2, or the
    /// Unresolved bucket), with the check that the mapping only relabels: the totals agree. Stored records are never changed.</summary>
    public async Task<ServiceResult<ShiftMapReport>> ShiftMapAsync(CurrentUser u, DateOnly from, DateOnly to)
    {
        var role = RoleOf(u);
        if (role is not (RegisterRoles.Management or RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Fail<ShiftMapReport>(ErrorKind.Forbidden, "not_reader", "Reports are for Quality Managers and Management.");
        if (to < from || to.DayNumber - from.DayNumber > 92) return Fail<ShiftMapReport>(ErrorKind.Validation, "period_invalid", "Choose a period of at most 93 days.");
        var shops = await ReadableShopsAsync(u);
        var all = await _store.ListAsync(new RegisterQuery(shops, from, to, null, null, null, 0));
        return ServiceResult<ShiftMapReport>.Ok(ShiftMapRules.Build(PostedView.Resolve(all, null), from, to, _options.ShiftMap));
    }

    /// <summary>B3 (Astra M2): the shifts of the day EXPECTED to report that are not yet final: a casting or machining shop with
    /// producing machines in service that shift, or any shop-shift with an entry or an operator who started it. Each is closed,
    /// confirmed as not worked, or listed here, including one that never sent anything ("awaiting first entry"). The morning
    /// screen and the DPR export (a day is exported only when this list is empty) use the same rule.</summary>
    public async Task<IReadOnlyList<string>> OpenShiftsAsync(IReadOnlyCollection<int>? shops, DateOnly date, IReadOnlyList<RegisterCount>? counts = null)
    {
        counts ??= await _store.CountByShiftAsync(new RegisterQuery(shops, date, date, null, null, null, 0));
        var open = new List<string>();
        // B6 (Astra H8): every shop, retired ones included: a retired shop's past shifts with entries, attendance or a shift record
        // still decide the day. The master keeps no date of retirement, so no NEW expected shift is inferred for a retired shop
        // from its machine roster; its explicit records and entries are honoured.
        var shopList = (await _master.GetAllShopsAsync()).Where(s => shops is null || shops.Contains(s.Id)).ToList();
        // B7 (Astra H6): the shift identity of the day's records is kept when a shift definition is deactivated later. Every
        // definition, active or not, and every shift code found on the day's entries or attendance is checked for an explicit
        // record; only an ACTIVE definition makes a shift expected from the machine roster.
        var defs = (await _master.GetShiftDefinitionsAsync()).OrderBy(s => s.SortOrder).ToList();
        foreach (var shop in shopList)
        {
            var attendance = await _store.ListAttendanceAsync(null, shop.Id, date, null);
            var codes = defs.Select(d => d.ShiftCode)
                .Concat(counts.Where(c => c.ShopId == shop.Id && c.ProductionDate == date).Select(c => c.ShiftCode))
                .Concat(attendance.Select(a => a.ShiftCode))
                // B8: a shift record of the day keeps its shift also when the definition was removed altogether
                .Concat(await _store.ShiftCloseCodesAsync(shop.Id, date)).Distinct(StringComparer.Ordinal).ToList();
            foreach (var code in codes)
            {
                var close = await _store.GetShiftCloseAsync(shop.Id, date, code);
                if (ShiftCloseStatus.IsFinal(close?.Status)) continue;
                var entries = counts.Any(c => c.ShopId == shop.Id && c.ProductionDate == date && c.ShiftCode == code && c.Count > 0);
                var worked = attendance.Any(a => a.ShiftCode == code && a.IsOperatorStint);
                var active = defs.Any(d => d.ShiftCode == code && d.IsActive);
                var expected = active && shop.IsActive && shop.ShopCode is ShopCodes.Gdc or ShopCodes.Cnc && (await ProducingRosterAsync(shop.Id, date, code)).Count > 0;
                // B6 (Astra H7): an explicit shift record that is not final (reopened, or closed with exceptions open) is honoured
                // first: the shift is open whatever the entries, attendance or roster say
                if (close is not null) open.Add($"{shop.ShopCode} {code}: {(close.ReopenedAt is not null ? "Reopened" : close.Status)}");
                else if (entries || worked) open.Add($"{shop.ShopCode} {code}: {ShiftCloseStatus.Open}");
                else if (expected) open.Add($"{shop.ShopCode} {code}: Awaiting first entry");
            }
        }
        return open;
    }

    /// <summary>The morning screen: five questions for the meeting, with the source of every figure.</summary>
    public async Task<ServiceResult<MorningReport>> MorningAsync(CurrentUser u, DateOnly date)
    {
        var role = RoleOf(u);
        if (role is not (RegisterRoles.Management or RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Fail<MorningReport>(ErrorKind.Forbidden, "not_reader", "The morning screen is for Quality Managers and Management.");
        var source = SourceFor(date);
        var shops = await ReadableShopsAsync(u);
        if (!_options.Synthetic && !(_options.Cutover is DateOnly cut && date >= cut))
            return ServiceResult<MorningReport>.Ok(new MorningReport(date, source, false, "", [], [], [], 0, 0, [], new Dictionary<string, int>()));
        var part = await PartScopeAsync(shops); var inScope = await InScopeAsync(shops);
        // R57 (Astra R56 M3): the posted, waiting and returned figures are one snapshot. A stamp of the register is taken before
        // and after the reads (any new entry, version or decision of the day changes it); when it changed in between, for example an
        // approval landing between the read of the posted facts and the read of the waiting entries, the day is read again (at most
        // three times), so a wheel is never missing from both "approved" and "awaiting sign-off".
        for (var attempt = 1; ; attempt++)
        {
            var before = await _store.RegisterStampAsync(date, date);
            var (rates, facts, _) = await PeriodAsync(shops, date, date);
            if (_hook?.MorningBetweenReads is { } between) await between(attempt);
            var counts = await _store.CountByShiftAsync(new RegisterQuery(shops, date, date, null, null, null, 0));
            var open = await OpenShiftsAsync(shops, date, counts);
            // R82 (Fable/Sonnet check): setting usage adds 0 to rejection (plant rule, 7 Dec): it is never one of the top defects
            var top = facts.Where(f => f.Kind == RegisterKinds.Rejection && RejectCategory.CountsAsRejection(f.Payload.Category)).GroupBy(f => f.Payload.Defect ?? f.Payload.Category!).Select(g => new DefectCount(g.Key, g.Sum(f => f.Payload.Quantity ?? 0)))
                .OrderByDescending(x => x.Qty).ThenBy(x => x.Defect).Take(3).ToList();
            var records = await _store.ListAsync(new RegisterQuery(shops, date, date, null, null, null, 0));
            var waiting = records.Where(x => SubmissionStatus.IsAwaitingReview(x.Status)).ToList(); var returned = records.Count(x => x.Status == SubmissionStatus.Returned) - Settled(records).Count;
            var steady = await _store.RegisterStampAsync(date, date) == before;
            if (!steady && attempt < 3) continue;
            var provisional = open.Count > 0 || !steady;
            int Count(string status) => counts.Where(c => c.Status == status).Sum(c => c.Count);
            var note = !steady ? "Provisional: entries were being decided while these figures were read. Refresh to read them again."
                : provisional ? "Provisional: some shifts are not closed; figures may still change." : "Every expected shift is closed or confirmed as not worked.";
            return ServiceResult<MorningReport>.Ok(new MorningReport(date, source, provisional, note,
                rates, open, top, Count(SubmissionStatus.Submitted) + Count(SubmissionStatus.Verified), returned, LeakageRules.Summarize(facts), ReworkRules.Operations(facts),
                Headline(facts, waiting, returned)) { Reads = attempt, WholePlant = part.Count == 0, Shops = part, CastingInScope = inScope.Casting, MachiningInScope = inScope.Machining, RejectsCounted = _options.ConfirmedRules });
        }
    }

    /// <summary>R55: the plant's three headline figures from the posted facts and the entries still awaiting review.
    /// R59 revised (plant rules, 7 Dec): total rejection counts wheels with Warm-Up included once and machine setting at 0 (setting
    /// usage is reported apart); total rework counts operations with RCM included once (<see cref="HeadlineFigures.RcmOperationsApproved"/>
    /// is "of which RCM"); pending is a count of bookings, split into to verify, to approve and adjustments.</summary>
    public HeadlineFigures Headline(IReadOnlyList<PostedFact> facts, IReadOnlyList<Submission> waiting, int returned)
    {
        static bool Wheel(RegisterPayload p) => RejectCategory.CountsAsRejection(p.Category);
        var rej = facts.Where(f => f.Kind == RegisterKinds.Rejection).Select(f => f.Payload).ToList();
        var rework = facts.Where(f => f.Kind == RegisterKinds.Rework).Select(f => f.Payload).ToList();
        var fresh = waiting.Where(x => x.AmendsSubmissionId is null && SubmissionStatus.IsAwaitingReview(x.Status)).ToList();
        var adjustments = waiting.Count(x => x.AmendsSubmissionId is not null && SubmissionStatus.IsAwaitingReview(x.Status));
        int awaitingWheels = fresh.Where(x => x.Kind == RegisterKinds.Rejection && Wheel(x.Current)).Sum(x => x.Current.Quantity ?? 0);
        // R61 (Astra R60 H3): one state (AwaitingOf) for every count: a HOD's month-end resolution awaits another HOD, not verification
        int anotherHod = fresh.Count(x => AwaitingOf(x, _options.TwoLevel) == Awaiting.AnotherHod);
        int submitted = fresh.Count(x => x.Status == SubmissionStatus.Submitted) - anotherHod, verified = fresh.Count(x => x.Status == SubmissionStatus.Verified);
        return new HeadlineFigures(rej.Where(Wheel).Sum(p => p.Quantity ?? 0), awaitingWheels,
            rej.Where(p => p.Category == RejectCategory.WarmUp).Sum(p => p.Quantity ?? 0), rej.Where(p => p.Category == RejectCategory.Setting).Sum(p => p.Quantity ?? 0),
            // R59: RCM is rework at the casting shop: the earlier GDC rework and the matrix's group 1–2 (GDC and Post Operations)
            rework.Sum(p => p.Operations ?? 0), rework.Where(IsRcm).Sum(p => p.Operations ?? 0),
            _options.TwoLevel ? submitted : 0, _options.TwoLevel ? verified : submitted, returned, _options.TwoLevel, adjustments, anotherHod);
    }
}
