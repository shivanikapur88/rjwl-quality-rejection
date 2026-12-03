using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Quality.Core.Abstractions;
using Quality.Core.Analysis;
using Quality.Core.Common;
using Quality.Core.Services;

namespace Quality.Core.Register;

/// <summary>A stored reconciliation run (db/19 qa.RegisterReconciliations). Lines is the JSON of the compared figures.</summary>
public sealed record ReconciliationRun(long Id, string Month, int RunBy, DateTime RunAt, string FileName, string FileSha256, string Source,
    int Agree, int Differs, int RegisterOnly, int SheetOnly, string Verdict, string Lines);

public sealed record DprExport(string Month, string FileName, byte[] File, IReadOnlyList<DateOnly> Days, IReadOnlyList<string> Notes);
public sealed record ReconcileOutcome(long Id, string Month, string FileName, string FileSha256, DateTime RunAt, ReconSummary Summary, IReadOnlyList<DateOnly> RegisterDays, IReadOnlyList<string> RegisterNotes);
public sealed record ReconciliationListItem(long Id, string Month, int RunBy, DateTime RunAt, string FileName, string FileSha256, int Agree, int Differs, int RegisterOnly, int SheetOnly, string Verdict);

public sealed record SetupOperator(string Username, List<string> Stations);
public sealed record SetupStation(string Station, List<string> Machines);
/// <summary>Plant set-up in one request: which stations each operator punches at, and which machines work at each station
/// (machine codes as on the machine master). DryRun (the default) checks and lists the changes; nothing is written.</summary>
public sealed record SetupRequest(bool DryRun = true, DateOnly? EffectiveFrom = null, List<SetupOperator>? Operators = null, List<SetupStation>? Stations = null);
public sealed record SetupResult(bool DryRun, bool Applied, IReadOnlyList<string> Problems, IReadOnlyList<string> Changes);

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
    private readonly IRegisterStore _store; private readonly IMasterData _master; private readonly RegisterService _register;
    private readonly AnalysisService _analysis; private readonly TimeProvider _time; private readonly RegisterOptions _options;
    public RegisterSheetsService(IRegisterStore store, IMasterData master, RegisterService register, AnalysisService analysis, TimeProvider time, RegisterOptions options)
        => (_store, _master, _register, _analysis, _time, _options) = (store, master, register, analysis, time, options);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static ServiceResult<T> Fail<T>(ErrorKind k, string code, string msg, params string[] args) => ServiceResult<T>.Fail(k, code, msg, args);

    private static bool TryMonth(string? month, out DateOnly first) =>
        DateOnly.TryParseExact((month ?? "") + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out first);

    /// <summary>The register month in DPR shape, with the days that are complete. Days before cutover are never the register's.</summary>
    public async Task<(DprMonth Month, IReadOnlyList<DateOnly> Days)> BuildMonthAsync(DateOnly first)
    {
        var month = first.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var last = first.AddMonths(1).AddDays(-1);
        var (_, facts, missing) = await _register.PeriodAsync(null, first, last);
        var shops = await _master.GetAllShopsAsync();
        var casting = shops.Where(s => s.ShopCode == ShopCodes.Gdc).Select(s => s.Id).ToHashSet();
        var machining = shops.Where(s => s.ShopCode == ShopCodes.Cnc).Select(s => s.Id).ToHashSet();
        var names = (await _store.GetModelsAsync()).ToDictionary(m => m.Id, m => m.ModelName);
        var included = new HashSet<DateOnly>(); var omitted = new Dictionary<DateOnly, string>();
        foreach (var d in facts.Select(f => f.ProductionDate).Distinct().OrderBy(d => d))
        {
            if (!_options.Synthetic && !(_options.Cutover is DateOnly cut && d >= cut)) { omitted[d] = "before the register's cutover (the workbook is the source)"; continue; }
            var open = await _register.OpenShiftsAsync(null, d);
            if (open.Count == 0) included.Add(d); else omitted[d] = "shifts not final: " + string.Join(", ", open);
        }
        var m = RegisterDpr.Build(month, facts, included, casting, machining, id => id is int i && names.TryGetValue(i, out var n) ? n : RegisterDpr.NoModel, omitted);
        // the period's own warnings (a machine count missing in a shift that was closed with exceptions) are kept with the month
        m = m with { Notes = [.. m.Notes, .. missing.Where(x => included.Any(d => x.StartsWith(d.ToString("d MMM", CultureInfo.InvariantCulture) + " ", StringComparison.Ordinal)))] };
        return (m, included.OrderBy(d => d).ToList());
    }

    private static bool MayReadAll(CurrentUser u) => u.IsAdministrator || RegisterService.RoleOf(u) is RegisterRoles.PlantQualityManager or RegisterRoles.Management;
    private static bool MayReconcile(CurrentUser u) => u.IsAdministrator || RegisterService.RoleOf(u) is RegisterRoles.PlantQualityManager or RegisterRoles.QualityManager;

    public async Task<ServiceResult<DprExport>> ExportDprAsync(CurrentUser u, string? month)
    {
        if (!MayReadAll(u)) return Fail<DprExport>(ErrorKind.Forbidden, "not_plant_reader", "The DPR export is for the plant Quality Manager, Management and the administrator.");
        if (!TryMonth(month, out var first)) return Fail<DprExport>(ErrorKind.Validation, "month_invalid", "Give the month as YYYY-MM.");
        var (m, days) = await BuildMonthAsync(first);
        var source = (_options.Synthetic ? "Synthetic data (not plant figures). " : "") + $"Shop-floor register, approved entries, {first:MMMM yyyy}; exported {_time.GetUtcNow().UtcDateTime:yyyy-MM-dd HH:mm} UTC.";
        var (file, notes) = DprWorkbook.Write(m, DprLayout.FromOptions(await _store.GetDefectsAsync()), source);
        return ServiceResult<DprExport>.Ok(new DprExport(m.Month, $"Register_DPR_{m.Month}{(_options.Synthetic ? "_SYNTHETIC" : "")}.xlsx", file, days, notes));
    }

    public async Task<ServiceResult<ReconcileOutcome>> ReconcileAsync(CurrentUser u, Stream workbook, string fileName)
    {
        if (!MayReconcile(u)) return Fail<ReconcileOutcome>(ErrorKind.Forbidden, "not_reconciler", "Reconciliation with the plant's sheets is for Quality Managers and the administrator.");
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
        var (register, days) = await BuildMonthAsync(sheet.First);
        var summary = DprReconcile.Compare(register, sheet);
        summary = summary with { Notes = [.. register.Notes.Select(n => "Register: " + n), .. summary.Notes] };
        var at = _time.GetUtcNow().UtcDateTime;
        var source = _options.Synthetic ? "Synthetic register (not plant figures)" : "Shop-floor register, approved entries";
        var id = await _store.AddReconciliationAsync(new ReconciliationRun(0, sheet.Month, u.Id, at, fileName, sha, source, summary.Agree, summary.Differ, summary.RegisterOnly, summary.SheetOnly,
            summary.Verdict.Length > 400 ? summary.Verdict[..400] : summary.Verdict, JsonSerializer.Serialize(new { summary.Lines, summary.Notes, summary.DaysCompared, summary.DaysWithDifferences }, Json)));
        return ServiceResult<ReconcileOutcome>.Ok(new ReconcileOutcome(id, sheet.Month, fileName, sha, at, summary, days, register.Notes));
    }

    public async Task<ServiceResult<IReadOnlyList<ReconciliationListItem>>> ListReconciliationsAsync(CurrentUser u, string? month)
    {
        if (!MayReconcile(u) && !MayReadAll(u)) return Fail<IReadOnlyList<ReconciliationListItem>>(ErrorKind.Forbidden, "not_reconciler", "Reconciliation with the plant's sheets is for Quality Managers and the administrator.");
        if (month is not null && !TryMonth(month, out _)) return Fail<IReadOnlyList<ReconciliationListItem>>(ErrorKind.Validation, "month_invalid", "Give the month as YYYY-MM.");
        var runs = await _store.ListReconciliationsAsync(month, 100);
        return ServiceResult<IReadOnlyList<ReconciliationListItem>>.Ok(runs.Select(r => new ReconciliationListItem(r.Id, r.Month, r.RunBy, r.RunAt, r.FileName, r.FileSha256, r.Agree, r.Differs, r.RegisterOnly, r.SheetOnly, r.Verdict)).ToList());
    }

    public async Task<ServiceResult<ReconciliationRun>> GetReconciliationAsync(CurrentUser u, long id)
    {
        if (!MayReconcile(u) && !MayReadAll(u)) return Fail<ReconciliationRun>(ErrorKind.Forbidden, "not_reconciler", "Reconciliation with the plant's sheets is for Quality Managers and the administrator.");
        return await _store.GetReconciliationAsync(id) is { } r ? ServiceResult<ReconciliationRun>.Ok(r) : Fail<ReconciliationRun>(ErrorKind.NotFound, "not_found", "No such reconciliation.");
    }

    /// <summary>The register month as the app's analysis dataset (Analysis screens, Overview card), through the administrator
    /// publish: a dry run checks it, a publish replaces the visible dataset only when the bundle is valid.</summary>
    public async Task<ServiceResult<AnalysisPublishResult>> PublishAnalysisAsync(CurrentUser u, string? month, bool dryRun, Guid? basedOnRevision, bool confirmPeriodChange)
    {
        if (!u.IsAdministrator) return Fail<AnalysisPublishResult>(ErrorKind.Forbidden, "forbidden", "Administrator access is required.");
        if (!TryMonth(month, out var first)) return Fail<AnalysisPublishResult>(ErrorKind.Validation, "month_invalid", "Give the month as YYYY-MM.");
        var (m, days) = await BuildMonthAsync(first);
        if (days.Count == 0) return Fail<AnalysisPublishResult>(ErrorKind.Validation, "no_complete_days", "No day of this month has every expected shift closed; nothing to publish.");
        var shops = (await _master.GetAllShopsAsync()).Where(s => s.IsActive && s.ShopCode is ShopCodes.Gdc or ShopCodes.Cnc).Select(s => s.ShopCode).OrderBy(c => c, StringComparer.Ordinal).ToList();
        var source = (_options.Synthetic ? "Synthetic register (not plant figures): " : "Shop-floor register: ") + $"approved entries, {first:MMMM yyyy}, {days.Count} complete day{(days.Count == 1 ? "" : "s")}";
        return await _analysis.PublishAsync(u, new AnalysisPublishRequest(RegisterAnalysis.Bundle(m, shops, source), dryRun, basedOnRevision, confirmPeriodChange));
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
            mapPlan.Add((st.Code, ids));
        }
        if (changes.Count == 0 && problems.Count == 0) changes.Add("No change: the set-up already matches.");
        if (problems.Count > 0 || req.DryRun) return ServiceResult<SetupResult>.Ok(new SetupResult(req.DryRun, false, problems, changes));

        var at = _time.GetUtcNow().UtcDateTime;
        DateTime? from = null;
        if (req.EffectiveFrom is DateOnly ef) from = (await _register.WindowAsync(ef)).FromUtc;
        await _store.InTransactionAsync(async () =>
        {
            foreach (var p in userPlan) await _store.SetUserStationsAsync(p.UserId, p.Codes);
            foreach (var p in mapPlan) await _store.SetStationMachinesAsync(p.Station, p.Ids, u.Id, at, from);
            return true;
        });
        return ServiceResult<SetupResult>.Ok(new SetupResult(false, true, problems, changes));
    }
}
