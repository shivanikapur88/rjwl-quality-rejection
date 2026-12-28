using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Quality.Core.Abstractions;
using Quality.Core.Analysis;
using Quality.Core.Common;
using Quality.Core.Services;

namespace Quality.Core.Register;

/// <summary>A stored reconciliation run (db/19 qa.RegisterReconciliations). Lines is the JSON of the compared figures, the
/// coverage of every date, the workbook checks that failed and the notes (B4: a reopened run shows all of them).</summary>
public sealed record ReconciliationRun(long Id, string Month, int RunBy, DateTime RunAt, string FileName, string FileSha256, string Source,
    int Agree, int Differs, int RegisterOnly, int SheetOnly, string Verdict, string Lines, string Scope = RegisterSheetsService.PlantScope, bool MonthComplete = false, int Controls = 0);

public sealed record DprExport(string Month, string FileName, byte[] File, IReadOnlyList<DateOnly> Days, IReadOnlyList<string> Notes, int RcmWelding, int LeftOut, int Attempts = 1, string Layout = "", bool DashboardReads = true);
public sealed record ReconcileOutcome(long Id, string Month, string FileName, string FileSha256, DateTime RunAt, ReconSummary Summary, IReadOnlyList<DateOnly> RegisterDays, IReadOnlyList<string> RegisterNotes, string Scope);
public sealed record ReconciliationListItem(long Id, string Month, int RunBy, DateTime RunAt, string FileName, string FileSha256, int Agree, int Differs, int RegisterOnly, int SheetOnly, string Verdict,
    string Scope, bool MonthComplete, int Controls);

public sealed record SetupOperator(string Username, List<string> Stations);
public sealed record SetupStation(string Station, List<string> Machines);
/// <summary>Plant set-up in one request: which stations each operator punches at, and which machines work at each station
/// (machine codes as on the machine master). DryRun (the default) checks and lists the changes; nothing is written.</summary>
public sealed record SetupRequest(bool DryRun = true, DateOnly? EffectiveFrom = null, List<SetupOperator>? Operators = null, List<SetupStation>? Stations = null);
public sealed record SetupResult(bool DryRun, bool Applied, IReadOnlyList<string> Problems, IReadOnlyList<string> Changes);

/// <summary>B4 (Astra H9): the register month read as one consistent snapshot. Attempts: how many reads it took (the register
/// changed during an earlier read, which was discarded). ShopCodes: every shop whose entries are in the figures (H5).</summary>
public sealed record RegisterMonth(DprMonth Month, IReadOnlyList<DateOnly> Days, IReadOnlyList<string> ShopCodes, int Attempts);

/// <summary>B4 (Astra H9): the analysis publish's outcome with the fingerprint of the bundle it checked. A publish is accepted
/// only with the fingerprint of its dry run, so what is published is exactly what was checked.</summary>
public sealed record RegisterAnalysisOutcome(AnalysisPublishResult Result, string Fingerprint, int Attempts);

/// <summary>Test seam (B4, Astra H9): runs between the register's reads of one month build (attempt 1, 2, ...). Nothing is set in
/// production; the integration test changes the register here to prove a changed read is discarded and read again.</summary>
public sealed class RegisterReadHook
{
    /// <summary>R78 (Astra R77 M3): runs in a review read just before its first stamp is taken (attempt 1, 2, ...), after its size check.</summary>
    public Func<int, Task>? ScopeStamped { get; set; }
    /// <summary>R79 (Astra R78 M4): runs in a review read just after its final stamp is taken, before the reader's access is decided again.</summary>
    public Func<int, Task>? FinalStamped { get; set; }
    public Func<int, Task>? BetweenReads { get; set; }
    /// <summary>R57 (Astra R56 M3): runs in the morning report between the read of the posted facts and the read of the entries
    /// still waiting (attempt 1, 2, ...).</summary>
    public Func<int, Task>? MorningBetweenReads { get; set; }
    /// <summary>R58 (Astra R57 M4): runs in a rebook after its checks and before the shift lock, where a second copy of the same request
    /// can overtake it.</summary>
    public Func<Task>? RebookBeforeLock { get; set; }
    /// <summary>R59: runs in a rebook between its read of the original and its read of the new entry number, where a competing copy
    /// can commit.</summary>
    public Func<Task>? RebookBetweenReads { get; set; }
    /// <summary>R61 (Astra R60 H6): runs in a maker's correction after its checks and before the shift lock (a test moves the clock
    /// across the month-end lock here).</summary>
    public Func<Task>? CorrectBeforeLock { get; set; }
    /// <summary>R62 (Astra R61 H5): runs in a write just before it waits for a wheel's lock (a leak test, its correction, rebook or
    /// amendment): a test moves the clock across the month-end lock while the write is waiting there.</summary>
    public Func<Task>? BeforeWheelLock { get; set; }
    /// <summary>R65 (Astra R64 H1): runs in the approval of a production amendment, under the shop-shift lock, just before the
    /// production in force is read again (a test books a competing count here, which must wait for the lock).</summary>
    public Func<Task>? BeforeApprovalClash { get; set; }
    /// <summary>R65 (Astra R64 leak correction): runs in a correction of a leak-test amendment after the chain's lock is taken and
    /// before the booking in force is read (a test approves a competing amendment here, which must wait for the chain's lock).</summary>
    public Func<Task>? CorrectionAfterChainLock { get; set; }
    /// <summary>R126 (Astra R125 M1): runs in a decision (an approval of a change, a PASS or FAIL) after its checks, under its locks, just
    /// before it is written (a test lets another person act here).</summary>
    public Func<Task>? BeforeDecisionWrite { get; set; }
    /// <summary>R128 (Astra R127 H1): runs in a submission whose number was not stored when it was looked up, before its own rules and
    /// locks: a second request with the same number can be stored first here, so a test decides which of the two wins.</summary>
    public Func<Task>? SubmitNotStored { get; set; }
    /// <summary>R76 (Astra R75 H2): runs in the review rows' read after each SQL page (attempt, page number): a test corrects a booking
    /// here, between two pages of one read.</summary>
    public Func<int, int, Task>? RowsBetweenPages { get; set; }
    /// <summary>R84 (Astra R83 follow-up M4): runs in Reopen and Mark Not Worked after their reads, just before the instant the record
    /// is stamped with is taken (a test moves the clock across the final-month boundary here).</summary>
    public Func<Task>? BeforeShiftStamp { get; set; }
}

/// <summary>
/// Stage B3: the register beside the plant's sheets. The sheets stay in use; the register is compared with them month by month.
/// <list type="bullet">
/// <item>Export: the register month as a DPR workbook the morning dashboard's "Upload sheets" reads unchanged.</item>
/// <item>Reconcile: the plant's DPR workbook against the register, day by day and defect by defect; each run is kept.</item>
/// <item>Analysis: the register month published as the app's analysis dataset (administrator, dry run first).</item>
/// <item>Set-up: operators' stations and the station-machine map from one list, with a dry run.</item>
/// </list>
/// A day is used only when every expected shift of the day is closed or confirmed as not worked (the morning screen's rule).
/// </summary>
public sealed class RegisterSheetsService
{
    public const string PlantScope = "Plant";
    private readonly IRegisterStore _store; private readonly IMasterData _master; private readonly RegisterService _register;
    private readonly AnalysisService _analysis; private readonly TimeProvider _time; private readonly RegisterOptions _options; private readonly RegisterReadHook? _hook;
    public RegisterSheetsService(IRegisterStore store, IMasterData master, RegisterService register, AnalysisService analysis, TimeProvider time, RegisterOptions options, RegisterReadHook? hook = null)
        => (_store, _master, _register, _analysis, _time, _options, _hook) = (store, master, register, analysis, time, options, hook);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static ServiceResult<T> Fail<T>(ErrorKind k, string code, string msg, params string[] args) => ServiceResult<T>.Fail(k, code, msg, args);
    private const string Busy = "The register kept changing while the month was read (entries being approved or shifts closed). Try again in a minute.";

    private static bool TryMonth(string? month, out DateOnly first) =>
        DateOnly.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out first);

    /// <summary>
    /// The register month in DPR shape, with the state of every date (B4, Astra H2): complete (every expected shift closed or
    /// confirmed as not worked, with entries), no entries (final, nothing booked), open, before cutover, or not reached yet.
    /// basis: <see cref="RegisterDpr.RateBasis"/> (the morning screen's: rejects of a machine-shift with no production count left
    /// out and counted in <see cref="DprMonth.LeftOut"/>) for the export and the analysis, or <see cref="RegisterDpr.BookedBasis"/>
    /// (every approved entry, as the sheets book them) for the reconciliation (B4, Astra H4).
    /// B4 (Astra H9): the figures and the eligibility are one snapshot: a stamp of the register is taken before and after the
    /// reads, and the month is read again (at most three times) when it changed in between. Null: it kept changing.
    /// </summary>
    public async Task<RegisterMonth?> BuildMonthAsync(DateOnly first, string basis = RegisterDpr.RateBasis)
    {
        var month = first.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var last = first.AddMonths(1).AddDays(-1);
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var before = await _store.RegisterStampAsync(first, last);
            // B6 (Astra H6): every input of the output is read after the first stamp, on each attempt: shops (casting or machining)
            // and model names too, so a retry after a change never exports a name or a classification read before it
            var allShops = await _master.GetAllShopsAsync();
            var casting = allShops.Where(s => s.ShopCode == ShopCodes.Gdc).Select(s => s.Id).ToHashSet();
            var machining = allShops.Where(s => s.ShopCode == ShopCodes.Cnc).Select(s => s.Id).ToHashSet();
            var names = (await _store.GetModelsAsync()).ToDictionary(m => m.Id, m => m.ModelName);
            var p = await _register.PeriodFactsAsync(null, first, last);
            if (_hook?.BetweenReads is { } between) await between(attempt);
            var withFacts = p.Booked.Select(f => f.ProductionDate).ToHashSet();
            var included = new HashSet<DateOnly>(); var omitted = new Dictionary<DateOnly, string>(); var states = new Dictionary<DateOnly, string>();
            for (var d = first; d <= last; d = d.AddDays(1))
            {
                if (!_options.Synthetic && !(_options.Cutover is DateOnly cut && d >= cut))
                {
                    states[d] = DprDayState.BeforeCutover;
                    if (withFacts.Contains(d)) omitted[d] = "before the register's cutover (the workbook is the source)";
                    continue;
                }
                if (d > today) { states[d] = DprDayState.NotReached; continue; }
                var open = await _register.OpenShiftsAsync(null, d);
                if (open.Count > 0) { states[d] = DprDayState.Open; omitted[d] = "shifts not final: " + string.Join(", ", open); continue; }
                states[d] = withFacts.Contains(d) ? DprDayState.Complete : DprDayState.NoEntries;
                if (withFacts.Contains(d)) included.Add(d);
            }
            var facts = basis == RegisterDpr.BookedBasis ? p.Booked : p.Kept;
            var m = RegisterDpr.Build(month, facts, included, casting, machining, id => id is int i && names.TryGetValue(i, out var n) ? n : RegisterDpr.NoModel, omitted);
            int Rejects(IEnumerable<PostedFact> x, DateOnly d) => x.Where(f => f.ProductionDate == d && f.Kind == RegisterKinds.Rejection).Sum(f => f.Payload.Quantity ?? 0);
            var leftOut = included.ToDictionary(d => d, d => Rejects(p.Booked, d) - Rejects(p.Kept, d)).Where(x => x.Value > 0).ToDictionary(x => x.Key, x => x.Value);
            // the period's own warnings (a machine count missing in a shift that was closed with exceptions) are kept with the month
            var notes = new List<string>(m.Notes);
            notes.AddRange(p.Missing.Where(x => included.Any(d => x.StartsWith(d.ToString("d MMM", CultureInfo.InvariantCulture) + " ", StringComparison.Ordinal))));
            if (basis == RegisterDpr.BookedBasis && leftOut.Count > 0)
                notes.Add($"Compared as booked: {leftOut.Values.Sum()} rejects of machine-shifts with no production count are included here, as the sheets book them; the morning screen and the export leave them out of the rate.");
            m = m with { Notes = notes, DayStates = states, LeftOut = basis == RegisterDpr.RateBasis ? leftOut : new Dictionary<DateOnly, int>(), Basis = basis };
            var contributing = facts.Where(f => included.Contains(f.ProductionDate)).Select(f => f.ShopId).ToHashSet();
            var shopCodes = allShops.Where(s => contributing.Contains(s.Id)).Select(s => s.ShopCode).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
            if (await _store.RegisterStampAsync(first, last) == before)
                return new RegisterMonth(m, included.OrderBy(d => d).ToList(), shopCodes, attempt);
        }
        return null;
    }

    /// <summary>B4 (Astra H5): the plant's sheets cover every shop, so reconciliation runs are plant-wide: only the plant Quality
    /// Manager and the administrator run them; Management may also list and open them. A shop Quality Manager does neither.</summary>
    private static bool MayReadAll(CurrentUser u) => u.IsAdministrator || RegisterService.RoleOf(u) is RegisterRoles.PlantQualityManager or RegisterRoles.Management;
    private static bool MayReconcile(CurrentUser u) => RegisterService.RoleOf(u) is RegisterRoles.PlantQualityManager;   // B5 (Astra M1): the plant QM only
    public const string OwnShopsOnly = "These sheets cover only the shops you are assigned to, not the whole plant.";
    /// <summary>R128: whether this person may run a reconciliation, asked before a workbook of up to 42 MB is read.</summary>
    public static (string Code, string Message)? ReconcileRefusal(CurrentUser u) => MayReconcile(u) ? null : ("not_reconciler", NotReconciler);
    private const string NotReconciler = "Reconciliation with the plant's sheets covers every shop: it is run by the plant Quality Manager only (Management and the administrator may read the runs).";

    public async Task<ServiceResult<DprExport>> ExportDprAsync(CurrentUser u, string? month, string? layoutVersion = null)
    {
        if (!MayReadAll(u)) return Fail<DprExport>(ErrorKind.Forbidden, "not_plant_reader", "The DPR export is for the plant Quality Manager, Management and the administrator.");
        if (!TryMonth(month, out var first)) return Fail<DprExport>(ErrorKind.Validation, "month_invalid", "Give the month as YYYY-MM.");
        if (await BuildMonthAsync(first) is not { } rm) return Fail<DprExport>(ErrorKind.Conflict, "register_busy", Busy);
        // R127: the earlier layout stays the default (the morning dashboard reads it); the new one is asked for by its version
        var profile = layoutVersion is null or "" ? DprProfile.Earlier : new[] { DprProfile.Earlier, DprProfile.StageWise }.FirstOrDefault(p => p.Version == layoutVersion);
        if (profile is null) return Fail<DprExport>(ErrorKind.Validation, "layout_unknown", "This workbook layout is not supported.");
        var layout = DprLayout.FromOptions(await _store.GetDefectsAsync());
        var m = RegisterDpr.ForLayout(rm.Month, layout);
        var source = (_options.Synthetic ? "Synthetic data (not plant figures). " : "") + $"Shop-floor register, approved entries, {first:MMMM yyyy}, {RegisterDpr.RateBasis}; exported {_time.GetUtcNow().UtcDateTime:yyyy-MM-dd HH:mm} UTC.";
        var (file, notes, problems) = DprWorkbook.Write(m, layout, source, profile: profile);
        // B4 (Astra H8): a workbook that cannot represent every row is not handed out
        if (problems.Count > 0)
            return Fail<DprExport>(ErrorKind.Validation, "export_incomplete",
                $"The DPR workbook cannot hold everything in the register for {first:MMMM yyyy}, so it was not exported: {string.Join(" ", problems.Take(5))}{(problems.Count > 5 ? $" (and {problems.Count - 5} more)" : "")}",
                problems.Count.ToString(CultureInfo.InvariantCulture), string.Join("\n", problems.Take(50)));
        var rcm = m.Rework.Where(x => x.Stage == "GDC" && x.Operation == "Welding").Sum(x => x.Operations);
        return ServiceResult<DprExport>.Ok(new DprExport(m.Month, $"Register_DPR_{m.Month}{(profile.IsStageWise ? "_new_layout" : "")}{(_options.Synthetic ? "_SYNTHETIC" : "")}.xlsx", file, rm.Days, notes, rcm, m.LeftOut.Values.Sum(), rm.Attempts, profile.Version, profile.DashboardReads));
    }

    /// <param name="month">B4 (Astra M2): the month the person chose; a workbook for another month is refused.</param>
    public async Task<ServiceResult<ReconcileOutcome>> ReconcileAsync(CurrentUser u, Stream workbook, string fileName, string? month)
    {
        if (!MayReconcile(u)) return Fail<ReconcileOutcome>(ErrorKind.Forbidden, "not_reconciler", NotReconciler);
        if (!TryMonth(month, out var chosen)) return Fail<ReconcileOutcome>(ErrorKind.Validation, "month_invalid", "Choose the month to reconcile (YYYY-MM).");
        fileName = Path.GetFileName(fileName ?? "");
        if (fileName.Length is 0 or > 200 || !(fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".xlsm", StringComparison.OrdinalIgnoreCase)))
            return Fail<ReconcileOutcome>(ErrorKind.Validation, "file_type", "Choose the plant's DPR workbook (.xlsx or .xlsm).");
        using var buf = new MemoryStream();
        await workbook.CopyToAsync(buf);
        if (buf.Length > Xlsx.MaxFile) return Fail<ReconcileOutcome>(ErrorKind.Validation, "file_too_large", "The workbook is larger than 40 MB.");
        var sha = Convert.ToHexString(SHA256.HashData(buf.ToArray())).ToLowerInvariant();
        buf.Position = 0;
        var layout = DprLayout.FromOptions(await _store.GetDefectsAsync());
        DprMonth sheet;
        try { sheet = DprWorkbook.Read(Xlsx.Read(buf), layout); }
        catch (InvalidDataException e) { return Fail<ReconcileOutcome>(ErrorKind.Validation, "workbook_unreadable", $"The workbook cannot be read: {e.Message}", e.Message); }
        catch (System.Xml.XmlException) { return Fail<ReconcileOutcome>(ErrorKind.Validation, "workbook_unreadable", "The workbook cannot be read: a sheet is damaged.", "a sheet is damaged."); }
        if (sheet.First != chosen)
            return Fail<ReconcileOutcome>(ErrorKind.Validation, "month_mismatch", $"This workbook is for {sheet.First:MMMM yyyy}, not {chosen:MMMM yyyy}. Choose the workbook of {chosen:MMMM yyyy}, or change the month.",
                sheet.Month, chosen.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        if (await BuildMonthAsync(chosen, RegisterDpr.BookedBasis) is not { } rm) return Fail<ReconcileOutcome>(ErrorKind.Conflict, "register_busy", Busy);
        var register = RegisterDpr.ForLayout(rm.Month, layout);
        var summary = DprReconcile.Compare(register, sheet);
        summary = summary with { Notes = [.. register.Notes.Select(n => "Register: " + n), .. summary.Notes] };
        var at = _time.GetUtcNow().UtcDateTime;
        var source = (_options.Synthetic ? "Synthetic register (not plant figures)" : "Shop-floor register, approved entries") + ", every shop, " + RegisterDpr.BookedBasis;
        var verdict = summary.Status + ". " + summary.Verdict;
        var id = await _store.AddReconciliationAsync(new ReconciliationRun(0, sheet.Month, u.Id, at, fileName, sha, source.Length > 200 ? source[..200] : source, summary.Agree, summary.Differ, summary.RegisterOnly, summary.SheetOnly,
            verdict.Length > 400 ? verdict[..397] + "..." : verdict,
            JsonSerializer.Serialize(new { summary.Lines, summary.Notes, summary.DaysCompared, summary.DaysWithDifferences, summary.Coverage, summary.Controls, summary.MonthComplete, summary.PeriodComplete, summary.CoveredPeriod, summary.CoveredKind, summary.CoveredHeadline, summary.WorkbookOnlyDays, summary.NotSelectedDays, summary.Status, summary.Verdict, summary.AllAgree, summary.NothingToCompare, summary.Outcome, summary.OutcomeMeaning, summary.Clean, summary.Checks, summary.Layout, Basis = register.Basis }, Json),
            PlantScope, summary.MonthComplete, summary.Controls.Count));
        return ServiceResult<ReconcileOutcome>.Ok(new ReconcileOutcome(id, sheet.Month, fileName, sha, at, summary, rm.Days, register.Notes, PlantScope));
    }

    /// <summary>R112 (plant reply D11): the rejections of one closed shop-shift that reached the server after it was closed, oldest
    /// first, as rows of the "Received after shift close" detail (received time in plant time). Corrections and voided entries are left out.</summary>
    public static IEnumerable<string[]> ReceivedAfterClose(IEnumerable<Submission> entries, int shop, DateOnly day, string shift, DateTime closedAt, string shopName) =>
        entries.Where(s => s.ShopId == shop && s.ProductionDate == day && s.ShiftCode == shift && LateCandidate(s) && s.CreatedAt > closedAt)
            .OrderBy(s => s.CreatedAt)
            .Select(e => new[] { day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), shift, shopName, e.StationCode,
                e.CreatedAt.AddMinutes(330).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), e.Status, e.SubmissionId.ToString() });

    static bool LateCandidate(Submission s) => s.AmendsSubmissionId == null && s.Kind == RegisterKinds.Rejection && s.Status != SubmissionStatus.Voided;

    /// <summary>R112 second review M-C: the "Received after shift close" rows for every shop, not only the Machine Shop, so a late
    /// rejection at a GDC station that changes a closed shift's totals is listed for management too. Only shop-shifts whose close is
    /// final (Closed or Not worked) are listed, measured from the latest close. Ordered by day, shift, shop, then received time.</summary>
    public static async Task<List<string[]>> ReceivedAfterCloseAllShops(IEnumerable<Submission> entries,
        Func<int, DateOnly, string, Task<ShiftClose?>> closeOf, Func<int, string> shopName)
    {
        var late = entries.Where(LateCandidate).ToList();
        var rows = new List<string[]>();
        foreach (var k in late.Select(s => (s.ProductionDate, s.ShiftCode, s.ShopId)).Distinct().Order())
            if (await closeOf(k.ShopId, k.ProductionDate, k.ShiftCode) is { } close && ShiftCloseStatus.IsFinal(close.Status) && close.ClosedAt is DateTime closedAt)
                rows.AddRange(ReceivedAfterClose(late, k.ShopId, k.ProductionDate, k.ShiftCode, closedAt, shopName(k.ShopId)));
        return rows;
    }

    /// <param name="day">R127: one production day of the month (yyyy-MM-dd) for the daily report; empty for the whole month.</param>
    public async Task<ServiceResult<ManagementReport>> ManagementAsync(CurrentUser u, string? month, string? shift,
        Func<int, string?> customer, decimal? target = null, string? day = null, bool workbook = true)
    {
        var shopReader = !MayReadAll(u) && _options.ConfirmedRules && RegisterService.RoleOf(u)==RegisterRoles.QualityManager && _options.ShopReportManagers?.Contains(u.Id) == true;
        if (!MayReadAll(u) && !shopReader) return Fail<ManagementReport>(ErrorKind.Forbidden, "not_plant_reader", "This export is for Management, the plant Quality Manager and the administrator.");
        if (!TryMonth(month, out var first) || first.Year == 9999)
            return Fail<ManagementReport>(ErrorKind.Validation, "month_invalid", "Give the month as YYYY-MM.");
        if (shift is not ("S1" or "S2" or "S1+S2"))
            return Fail<ManagementReport>(ErrorKind.Validation, "shift_invalid", "Choose S1, S2 or S1+S2.");
        DateOnly? only = null;
        if (!string.IsNullOrEmpty(day))
        {
            if (!DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var one) || one.Year != first.Year || one.Month != first.Month)
                return Fail<ManagementReport>(ErrorKind.Validation, "day_invalid", "Choose a day of this month.");
            only = one;
        }
        // R128 (W10 C): the shops, models, machines, stations and shift records are read once for the whole report
        var allShops = await _master.GetAllShopsAsync();
        // No reciprocal cover or query parameter can widen a report.
        List<int>? authorised = shopReader ? (await _master.GetUserShopIdsAsync(u.Id)).Distinct().ToList() : null;
        if (authorised is { Count: 0 }) return Fail<ManagementReport>(ErrorKind.Forbidden, "not_plant_reader", "No assigned shop.");
        var shops = allShops.Where(s => s.ShopCode == ShopCodes.Cnc && (authorised == null || authorised.Contains(s.Id))).Select(s => s.Id).ToList();
        if (!shopReader && shops.Count == 0) return Fail<ManagementReport>(ErrorKind.Validation, "shop_unknown", "The Machine Shop is unavailable. Ask the administrator to check the shop list.");
        var end = first.AddMonths(1);
        var scope = authorised ?? (_options.StageTraceability || _options.ConfirmedRules ? null : shops);
        var wholeMonth = await _store.ListAsync(new RegisterQuery(scope, first, end.AddDays(-1), null, null, null, 0));
        var period = only is null ? wholeMonth : wholeMonth.Where(s => s.ProductionDate == only).ToList();
        bool Chosen(Submission s) => shift == "S1+S2" ? s.ShiftCode is "S1" or "S2" : s.ShiftCode == shift;
        var all = period.Where(s => shops.Contains(s.ShopId));
        var selected = all.Where(s => shift == "S1+S2" ? s.ShiftCode is "S1" or "S2" : s.ShiftCode == shift).ToList();
        var allMachines = (await _master.GetMachinesAsync(null, null, null)).Where(m=>authorised==null || authorised.Contains(m.ShopId)).ToArray(); var models = await _store.GetModelsAsync();
        var stageOf = _options.StageTraceability || _options.ConfirmedRules ? (await _store.GetStationsAsync()).ToDictionary(x => x.Code, x => x.Stage) : [];
        var closes = new Dictionary<(int, DateOnly, string), ShiftClose?>();
        async Task<ShiftClose?> CloseOf(int shop, DateOnly on, string code) => closes.TryGetValue((shop, on, code), out var known) ? known : closes[(shop, on, code)] = await _store.GetShiftCloseAsync(shop, on, code);
        var machines = allMachines.Where(m => shops.Contains(m.ShopId)).ToDictionary(m => m.Id, m => m.MachineCode);
        var now = _time.GetUtcNow().UtcDateTime;
        var baseline = await _register.ReportBaselineAsync(first, now);
        IReadOnlyList<Submission> prior = first.Year > 1 && shops.Count > 0
            ? await _store.ListAsync(new RegisterQuery(shops, first.AddMonths(-1), first.AddDays(-1), null, null, null, 0)) : [];
        var previous = prior.Where(s => shift == "S1+S2" ? s.ShiftCode is "S1" or "S2" : s.ShiftCode == shift).ToList();
        var today = await _register.ProductionDayAsync(now);
        var through = only ?? (today < end ? today : end.AddDays(-1));
        var history = new List<PostedFact>(PostedView.Resolve(previous));
        if (only is DateOnly d) history.AddRange(PostedView.Resolve(wholeMonth.Where(s => shops.Contains(s.ShopId) && Chosen(s)).ToList()).Where(f => f.ProductionDate < d && f.Kind is RegisterKinds.Production or RegisterKinds.Rejection));
        // Fetch one earlier month at a time. Keep only the facts needed for the April comparison.
        for (var start = ManagementReport.YearStart(first); shops.Count > 0 && start.AddMonths(1) < first; start = start.AddMonths(1))
        {
            var past = await _store.ListAsync(new RegisterQuery(shops, start, start.AddMonths(1).AddDays(-1), null, null, null, 0));
            history.AddRange(PostedView.Resolve(past.Where(s => shift == "S1+S2" ? s.ShiftCode is "S1" or "S2" : s.ShiftCode == shift))
                .Where(f => f.Kind is RegisterKinds.Production or RegisterKinds.Rejection));
        }
        var scopedPeriod = period.Where(Chosen).ToArray();
        // Rework belongs to every authorised station, including GDC. Do not add its
        // rows to the machining totals or mix shops in the legacy summary.
        var rework = scopedPeriod.Where(x=>x.Kind==RegisterKinds.Rework).ToArray();
        var previousFinal = _options.FinalFrom(first.AddDays(-1));
        DateTime? opening = previousFinal == null ? null : (await _register.WindowAsync(previousFinal.Value)).FromUtc;
        IReadOnlyList<Submission> carried = [];
        if (_options.ConfirmedRules && only == null && opening <= now && first.Year > 1)
            carried = (await _store.ListAsync(new RegisterQuery(scope, first.AddMonths(-1), first.AddDays(-1), null, null, null, 0, Kind: RegisterKinds.Rework))).Where(Chosen).ToList();
        var report = ManagementReport.Build(month!, shift, _options.Synthetic, baseline, now,
            PostedView.Resolve(selected), PostedView.Resolve(selected, baseline), models, machines, customer, selected, PostedView.Resolve(previous), target, history, through, _options.ConfirmedRules, only,
            _options.ConfirmedRules && _options.FinalFrom(first) is DateOnly finalDay
                ? (await _register.WindowAsync(finalDay)).FromUtc : null, carried, opening, _options.ConfirmedRules ? rework : null);
        if (_options.StageTraceability)
        {
            var slice = period.Where(s => shift == "S1+S2" ? s.ShiftCode is "S1" or "S2" : s.ShiftCode == shift).ToArray();
            report.AddStageRates(PostedView.ResolveStages(slice), slice.ToDictionary(x => x.SubmissionId,
                x => stageOf.GetValueOrDefault(x.StationCode, "")), models,
                allMachines.ToDictionary(m => m.Id, m => m.MachineCode), customer);
        }
        report.AssignedShops=shopReader;
        IReadOnlyList<Submission> exceptionRows = _options.ConfirmedRules ? scopedPeriod : selected;
        var shopLabels = allShops.ToDictionary(s => s.Id, s => string.IsNullOrWhiteSpace(s.ShopName) ? s.ShopCode : s.ShopName);
        var open = report.Tables.Single(t => t.Name == "Open review").Detail("Unclosed shifts with entries", "Shop", "Day", "Shift", "State");
        // R112 (plant reply D11): offline rejections delivered after their shift closed stay on their detection day and shift.
        foreach (var k in exceptionRows.Select(s => (s.ProductionDate,s.ShiftCode,s.ShopId)).Distinct().Order())
        {
            var status = (await CloseOf(k.ShopId,k.ProductionDate,k.ShiftCode))?.Status;
            if (!ShiftCloseStatus.IsFinal(status)) open.Rows.Add([shopLabels.GetValueOrDefault(k.ShopId, k.ShopId.ToString()),k.ProductionDate.ToString("yyyy-MM-dd"),k.ShiftCode,status ?? ShiftCloseStatus.Open]);
        }
        if (_options.ConfirmedRules)
        {
            var names = allShops.ToDictionary(s => s.Id, s => string.IsNullOrWhiteSpace(s.ShopName) ? s.ShopCode : s.ShopName);
            var wide = period;
            var late = report.Tables.Single(t => t.Name == "Open review")
                .Detail("Received after shift close", "Day", "Shift", "Shop", "Station", "Received IST", "Status", "Booking");
            late.Rows.AddRange(await ReceivedAfterCloseAllShops(wide.Where(s => shift == "S1+S2" ? s.ShiftCode is "S1" or "S2" : s.ShiftCode == shift),
                CloseOf, id => names.GetValueOrDefault(id) ?? $"Shop {id}"));
        }
        var holds = await _store.ReportHoldsAsync(authorised ?? (_options.ConfirmedRules ? allShops.Select(s=>s.Id).ToList() : shops), only ?? first, only?.AddDays(1) ?? end, shift);
        var links = holds.Select(h => h.Booking).OfType<Guid>().Distinct().ToArray();
        report.AddHolds(holds, now, await _store.ChainsAsync(links), _options.ConfirmedRules);
        report.AddExceptions(exceptionRows, (holds.Count(h => h.Closed == null && h.Resolved == null),
            holds.Count(h => h.Closed == null && h.Resolved != null)), open.Rows.Count);
        if (_options.ConfirmedRules)
        {
            var slice = period.Where(s => shift == "S1+S2" ? s.ShiftCode is "S1" or "S2" : s.ShiftCode == shift).ToArray();
            var pending=report.Tables.Single(t=>t.Name=="Open review")
                .Detail("All stages by station","Station","Submitted","Verified","Returned","Adjustments pending");
            var settled = RegisterService.Settled(slice);
            foreach (var group in slice.GroupBy(x=>x.StationCode).OrderBy(g=>g.Key))
            {
                var openItems=group.Where(s=>s.Status is SubmissionStatus.Submitted or SubmissionStatus.Verified or SubmissionStatus.Returned && !settled.Contains(s.SubmissionId)).ToList();
                if(openItems.Count>0) pending.Rows.Add([group.Key,openItems.Count(s=>s.Status==SubmissionStatus.Submitted),
                    openItems.Count(s=>s.Status==SubmissionStatus.Verified),openItems.Count(s=>s.Status==SubmissionStatus.Returned),
                    openItems.Count(s=>s.AmendsSubmissionId!=null)]);
            }
            report.ApplyConfirmed(PostedView.ResolveStages(slice), slice.ToDictionary(x => x.SubmissionId,
                x => stageOf.GetValueOrDefault(x.StationCode, "")), models,
                allMachines.ToDictionary(m => m.Id, m => m.MachineCode), customer,
                PostedView.ResolveStages(slice, baseline), slice, baseline, workbook ? await _store.GetDefectsAsync() : null);   // the defect list orders the columns of the workbook's cavity sheet only
        }
        if (report.People() is { Count: > 0 } ids)
            report.NamePeople((await _master.GetUsersAsync(null, null, null)).Where(x => ids.Contains(x.Id)).ToDictionary(x => x.Id, x => (x.DisplayName ?? "", (string?)x.EmployeeCode)));
        report.StampFrom(period.Where(Chosen));
        return ServiceResult<ManagementReport>.Ok(report);
    }

    public async Task<ServiceResult<byte[]>> MachiningReviewAsync(CurrentUser u, string? month, string? shift, Func<int, string?> customer)
    {
        if (!MayReadAll(u)) return Fail<byte[]>(ErrorKind.Forbidden, "not_plant_reader", "This export is for Management, the plant Quality Manager and the administrator.");
        if (!TryMonth(month, out var first) || first.Year == 9999)
            return Fail<byte[]>(ErrorKind.Validation, "month_invalid", "Give the month as YYYY-MM.");
        if (shift is not ("S1" or "S2" or "S1+S2"))
            return Fail<byte[]>(ErrorKind.Validation, "shift_invalid", "Choose S1, S2 or S1+S2.");
        var shops = (await _master.GetAllShopsAsync()).Where(s => s.ShopCode == ShopCodes.Cnc).Select(s => s.Id).ToHashSet();
        var facts = (await _register.PeriodFactsAsync(null, first, first.AddMonths(1).AddDays(-1))).Booked;
        return ServiceResult<byte[]>.Ok(MachiningReview.Write(month!, shift, facts, await _store.GetModelsAsync(), shops, customer, _options.Synthetic, _options.ConfirmedRules));
    }

    /// <summary>
    /// R59: the six revised rejection sheets and the rework report for a range (up to 31 days), built from APPROVED bookings, with the
    /// bridge to the register's headlines and the DPR measures. For the plant Quality Manager, Quality Managers, Management and the
    /// administrator. A dependency that cannot be read gives "unavailable" naming it (never empty sheets that look complete).
    /// </summary>
    public async Task<ServiceResult<SheetViews>> SheetViewsAsync(CurrentUser u, DateOnly from, DateOnly to)
    {
        if (!MayReadAll(u) && RegisterService.RoleOf(u) != RegisterRoles.QualityManager)
            return Fail<SheetViews>(ErrorKind.Forbidden, "not_sheet_reader", "The rejection sheets are for Quality Managers, Management and the administrator.");
        if (to < from || to.DayNumber - from.DayNumber > 30) return Fail<SheetViews>(ErrorKind.Validation, "range_invalid", "Choose a range of up to 31 days.");
        IReadOnlyList<DefectOption> catalogue; IReadOnlyList<ModelInfo> models; IReadOnlyList<PostedFact> facts;
        try { catalogue = await _store.GetDefectsAsync(); }
        catch (Exception e) when (e is not OperationCanceledException) { return ServiceResult<SheetViews>.Ok(SheetViews.NotAvailable(from, to, "The catalogue (booking points' defect lists) could not be read: unavailable.", _options.Synthetic)); }
        try { models = await _store.GetModelsAsync(); }
        catch (Exception e) when (e is not OperationCanceledException) { return ServiceResult<SheetViews>.Ok(SheetViews.NotAvailable(from, to, "The model and die master could not be read: unavailable.", _options.Synthetic)); }
        // R128: a Section Incharge reads the shops they are assigned to, here as in every other report; the HOD, Management and the
        // administrator read them all
        var shops = MayReadAll(u) ? null : await _register.ReadableShopsAsync(u) ?? [];
        try { facts = (await _register.PeriodFactsAsync(shops, from, to)).Booked; }
        catch (Exception e) when (e is not OperationCanceledException) { return ServiceResult<SheetViews>.Ok(SheetViews.NotAvailable(from, to, "The approved bookings could not be read: unavailable.", _options.Synthetic)); }
        // what is still waiting in the range: each kind named with its count (the sheets are not complete until it is decided)
        var waiting = new List<string>();
        // (the store's count groups by status and leaves the status filter to the caller)
        async Task Waiting(string status, bool? amendments, string one, string many, int less = 0)
        {
            var n = (await _store.CountByShiftAsync(new RegisterQuery(shops, from, to, null, status, null, 0, Amendments: amendments))).Where(c => c.Status == status).Sum(c => c.Count) - less;
            if (n > 0) waiting.Add($"{n} {(n == 1 ? one : many)}");
        }
        if (_options.TwoLevel)
        {
            await Waiting(SubmissionStatus.Submitted, false, "booking pending for verification", "bookings pending for verification");
            await Waiting(SubmissionStatus.Verified, null, "booking awaiting sign-off (verified)", "bookings awaiting sign-off (verified)");
            await Waiting(SubmissionStatus.Submitted, true, "adjustment awaiting approval", "adjustments awaiting approval");
        }
        else await Waiting(SubmissionStatus.Submitted, null, "booking awaiting approval", "bookings awaiting approval");
        // R129: a request that was sent back and leaves nothing to do is not waiting (RegisterService.Settled)
        var back = await _store.ListAsync(new RegisterQuery(shops, from, to, null, SubmissionStatus.Returned, null, 0, Amendments: true));
        var settled = back.Count == 0 ? 0 : RegisterService.Settled(await _store.ListAsync(new RegisterQuery(shops, from, to, null, null, null, 0, Amendments: true))).Count;
        await Waiting(SubmissionStatus.Returned, null, "booking returned to its maker", "bookings returned to their makers", settled);
        if (_options.Maker != null)
            catalogue = catalogue.Concat(Stages.Detection.SelectMany(stage => _options.Maker.Options(_options, stage))).ToList();
        var views = RegisterSheetViews.Build(from, to, facts, catalogue, models, _options.Points, waiting, _options.Synthetic);
        return ServiceResult<SheetViews>.Ok(shops is null ? views : views with { Notes = [OwnShopsOnly, .. views.Notes] });
    }

    public async Task<ServiceResult<IReadOnlyList<ReconciliationListItem>>> ListReconciliationsAsync(CurrentUser u, string? month)
    {
        if (!MayReadAll(u)) return Fail<IReadOnlyList<ReconciliationListItem>>(ErrorKind.Forbidden, "not_reconciler", NotReconciler);
        if (month is not null && !TryMonth(month, out _)) return Fail<IReadOnlyList<ReconciliationListItem>>(ErrorKind.Validation, "month_invalid", "Give the month as YYYY-MM.");
        var runs = await _store.ListReconciliationsAsync(month, 100);
        return ServiceResult<IReadOnlyList<ReconciliationListItem>>.Ok(runs.Select(r => new ReconciliationListItem(r.Id, r.Month, r.RunBy, r.RunAt, r.FileName, r.FileSha256, r.Agree, r.Differs, r.RegisterOnly, r.SheetOnly, r.Verdict,
            r.Scope, r.MonthComplete, r.Controls)).ToList());
    }

    public async Task<ServiceResult<ReconciliationRun>> GetReconciliationAsync(CurrentUser u, long id)
    {
        if (!MayReadAll(u)) return Fail<ReconciliationRun>(ErrorKind.Forbidden, "not_reconciler", NotReconciler);
        return await _store.GetReconciliationAsync(id) is { } r ? ServiceResult<ReconciliationRun>.Ok(r) : Fail<ReconciliationRun>(ErrorKind.NotFound, "not_found", "No such reconciliation.");
    }

    /// <summary>SHA-256 of the bundle as published (B4, Astra H9).</summary>
    public static string Fingerprint(AnalysisBundle b) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(b, Json))).ToLowerInvariant();

    /// <summary>The register month as the app's analysis dataset (Analysis screens, Overview card), through the administrator
    /// publish: a dry run checks it, a publish replaces the visible dataset only when the bundle is valid. B4 (Astra H9): the dry
    /// run returns the bundle's fingerprint, and a publish must carry it: if the register changed in between, the publish is
    /// refused (register_changed) and the administrator checks again. B4 (Astra H5): the bundle names every contributing shop.</summary>
    public async Task<ServiceResult<RegisterAnalysisOutcome>> PublishAnalysisAsync(CurrentUser u, string? month, bool dryRun, Guid? basedOnRevision, bool confirmPeriodChange, string? fingerprint = null)
    {
        if (!u.IsAdministrator) return Fail<RegisterAnalysisOutcome>(ErrorKind.Forbidden, "forbidden", "Administrator access is required.");
        if (!TryMonth(month, out var first)) return Fail<RegisterAnalysisOutcome>(ErrorKind.Validation, "month_invalid", "Give the month as YYYY-MM.");
        if (await BuildMonthAsync(first) is not { } rm) return Fail<RegisterAnalysisOutcome>(ErrorKind.Conflict, "register_busy", Busy);
        if (rm.Days.Count == 0) return Fail<RegisterAnalysisOutcome>(ErrorKind.Validation, "no_complete_days", "No day of this month has every expected shift closed; nothing to publish.");
        var m = rm.Month;
        var left = m.LeftOut.Values.Sum();
        var source = (_options.Synthetic ? "Synthetic register (not plant figures): " : "Shop-floor register: ") + $"approved entries, {first:MMMM yyyy}, {rm.Days.Count} complete day{(rm.Days.Count == 1 ? "" : "s")}"
            + (left > 0 ? $"; {left} rejects without a production count left out of the rate" : "");
        if (!RegisterAnalysis.FitsAnalysis(m))
            return Fail<RegisterAnalysisOutcome>(ErrorKind.Validation, "analysis_volume_limit", "Production exceeds the analysis limit. The register report remains available. Nothing was published.");
        var bundle = RegisterAnalysis.Bundle(m, rm.ShopCodes, source);
        var fp = Fingerprint(bundle);
        if (!dryRun && !string.Equals(fingerprint, fp, StringComparison.Ordinal))
            return Fail<RegisterAnalysisOutcome>(ErrorKind.Conflict, "register_changed", "The register month changed since it was checked (or it was not checked). Check it again, then publish.", fp);
        var r = await _analysis.PublishAsync(u, new AnalysisPublishRequest(bundle, dryRun, basedOnRevision, confirmPeriodChange));
        return r.IsSuccess ? ServiceResult<RegisterAnalysisOutcome>.Ok(new RegisterAnalysisOutcome(r.Value!, fp, rm.Attempts)) : ServiceResult<RegisterAnalysisOutcome>.Fail(r.Error!);
    }

    /// <summary>Plant set-up from one list (see <see cref="SetupRequest"/>). Every line is checked first; with any problem nothing
    /// is written. Applied in one transaction; each station-map change is recorded with who and when.</summary>
    public async Task<ServiceResult<SetupResult>> SetupAsync(CurrentUser u, SetupRequest req)
    {
        if (!u.IsAdministrator) return Fail<SetupResult>(ErrorKind.Forbidden, "forbidden", "Administrator access is required.");
        var problems = new List<string>(); var changes = new List<string>();
        var stations = (await _store.GetStationsAsync()).ToDictionary(s => s.Code, StringComparer.OrdinalIgnoreCase);
        var ops = req.Operators ?? []; var maps = req.Stations ?? [];
        if (ops.Count + maps.Count == 0) problems.Add("Nothing to set up: give operators, stations, or both.");
        if (ops.Count > 2000 || maps.Count > 200) problems.Add("Too many lines in one set-up (at most 2,000 operators and 200 stations).");

        var userPlan = new List<(int UserId, string Username, List<string> Codes)>();
        foreach (var (o, i) in ops.Select((o, i) => (o, i + 1)))
        {
            var user = string.IsNullOrWhiteSpace(o.Username) ? null : await _master.FindUserByLoginAsync(o.Username.Trim());
            if (user is null) { problems.Add($"Operator line {i}: no account \"{o.Username}\"."); continue; }
            if (!user.IsActive) problems.Add($"Operator line {i}: \"{user.Username}\" is not active.");
            if (RegisterRoleMap.For(user.Role?.RoleName ?? "") != RegisterRoles.Operator) problems.Add($"Operator line {i}: \"{user.Username}\" is not an operator account (Quality Inspector).");
            var codes = new List<string>();
            var userShops = (await _master.GetUserShopIdsAsync(user.Id)).ToHashSet();
            foreach (var c in (o.Stations ?? []).Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!stations.TryGetValue(c, out var st)) { problems.Add($"Operator line {i}: no station \"{c}\"."); continue; }
                if (!userShops.Contains(st.ShopId)) problems.Add($"Operator line {i}: \"{user.Username}\" is not assigned to the shop of {st.Code}; assign the shop first.");
                codes.Add(st.Code);
            }
            if (userPlan.Any(p => p.UserId == user.Id)) { problems.Add($"Operator line {i}: \"{user.Username}\" is listed twice."); continue; }
            var before = (await _store.GetUserStationsAsync(user.Id)).OrderBy(x => x, StringComparer.Ordinal).ToList();
            var after = codes.OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (!before.SequenceEqual(after)) changes.Add($"{user.Username}: stations {(before.Count == 0 ? "none" : string.Join(", ", before))} → {(after.Count == 0 ? "none" : string.Join(", ", after))}");
            userPlan.Add((user.Id, user.Username, codes));
        }

        var at = _time.GetUtcNow().UtcDateTime;
        DateTime? from = null;
        if (req.EffectiveFrom is DateOnly ef) from = (await _register.WindowAsync(ef)).FromUtc;
        // B4 (Astra M3): a move dated before a machine's latest recorded change would rewrite history out of order; refused
        var latest = (await _store.GetStationMapChangesAsync()).GroupBy(c => c.MachineId).ToDictionary(g => g.Key, g => g.Max(c => c.EffectiveFrom));
        var current = stations.Values.SelectMany(s => s.Machines.Select(m => (m, s.Code))).GroupBy(x => x.m).ToDictionary(g => g.Key, g => g.First().Code);
        var mapPlan = new List<(string Station, List<int> Ids)>(); var claimed = new Dictionary<int, string>();
        foreach (var (s, i) in maps.Select((s, i) => (s, i + 1)))
        {
            if (!stations.TryGetValue(s.Station?.Trim() ?? "", out var st)) { problems.Add($"Station line {i}: no station \"{s.Station}\"."); continue; }
            if (mapPlan.Any(p => p.Station == st.Code)) { problems.Add($"Station line {i}: {st.Code} is listed twice."); continue; }
            var shopMachines = await _master.GetActiveMachinesForShopAsync(st.ShopId);
            var ids = new List<int>();
            foreach (var code in (s.Machines ?? []).Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var m = shopMachines.FirstOrDefault(x => string.Equals(x.MachineCode, code, StringComparison.OrdinalIgnoreCase));
                if (m is null) { problems.Add($"Station line {i}: no active machine \"{code}\" in the shop of {st.Code}."); continue; }
                if (claimed.TryGetValue(m.Id, out var other)) { problems.Add($"Station line {i}: {m.MachineCode} is also listed at {other}; a machine works at one station."); continue; }
                claimed[m.Id] = st.Code; ids.Add(m.Id);
            }
            var codeOf = shopMachines.ToDictionary(x => x.Id, x => x.MachineCode);
            foreach (var id in ids.Where(id => current.GetValueOrDefault(id) != st.Code))
                changes.Add($"{st.Code}: + {codeOf[id]}{(current.TryGetValue(id, out var was) ? $" (moves from {was})" : "")}");
            foreach (var id in st.Machines.Where(id => !ids.Contains(id)))
                changes.Add($"{st.Code}: − {(codeOf.TryGetValue(id, out var c) ? c : $"machine {id}")}{(claimed.TryGetValue(id, out var to) ? $" (moves to {to})" : " (no station)")}");
            var moving = ids.Where(id => current.GetValueOrDefault(id) != st.Code).Concat(st.Machines.Where(id => !ids.Contains(id)));
            foreach (var id in moving.Distinct())
                if (latest.TryGetValue(id, out var last) && (from ?? at) < last)
                    problems.Add($"Station line {i}: {(codeOf.TryGetValue(id, out var mc) ? mc : $"machine {id}")} already has a change from {last:yyyy-MM-dd HH:mm} UTC; a change dated earlier ({(from ?? at):yyyy-MM-dd HH:mm} UTC) would be out of sequence. Give an effective date on or after it.");
            mapPlan.Add((st.Code, ids));
        }
        if (changes.Count == 0 && problems.Count == 0) changes.Add("No change: the set-up already matches.");
        if (problems.Count > 0 || req.DryRun) return ServiceResult<SetupResult>.Ok(new SetupResult(req.DryRun, false, problems, changes));

        try
        {
            await _store.InTransactionAsync(async () =>
            {
                foreach (var p in userPlan) await _store.SetUserStationsAsync(p.UserId, p.Codes, u.Id, at);
                foreach (var p in mapPlan) await _store.SetStationMachinesAsync(p.Station, p.Ids, u.Id, at, from);
                return true;
            });
        }
        catch (StationMapSequenceException e)
        {
            // B5 (Astra M4): a change recorded after the check above (another administrator's): nothing of this set-up is written
            var code = (await _master.GetMachineAsync(e.MachineId))?.MachineCode ?? $"machine {e.MachineId}";
            problems.Add($"{code} already has a change from {e.Latest:yyyy-MM-dd HH:mm} UTC; a change dated earlier ({e.From:yyyy-MM-dd HH:mm} UTC) would be out of sequence. Nothing was applied. Give an effective date on or after it.");
            return ServiceResult<SetupResult>.Ok(new SetupResult(false, false, problems, changes));
        }
        return ServiceResult<SetupResult>.Ok(new SetupResult(false, true, problems, changes));
    }
}
