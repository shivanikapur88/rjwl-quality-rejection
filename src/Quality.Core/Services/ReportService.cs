using Quality.Core.Common;
using Quality.Core.Abstractions;
using Quality.Core.Dtos;
using Quality.Core.Entities;

namespace Quality.Core.Services;

/// <summary>
/// Features #4 (app shift summary) and #6 (web dashboard): rejected-part totals by production day and shift, shop, phenomenon
/// and machine. Supervisors see their assigned shops, administrators all shops; inspectors have no access.
/// Reversed entries (approved corrections) are excluded; replacement entries are included.
/// Totals are COUNTS of rejected parts. A rejection rate (rejected ÷ produced) is added only where production counts exist
/// (qa.ProductionCounts, round 3), always with its coverage; the counting rules still need RJWL's sign-off (decision #13).
/// </summary>
/// <summary>R60 (Astra R59 M1): report settings. <see cref="SettingNotRejectionFrom"/>: the first production day on which machine-setting
/// usage is not a rejection (plant rule, 7 Dec 2026; configuration <c>Reports:SettingNotRejectionFrom</c>).</summary>
public sealed record ReportOptions(DateOnly SettingNotRejectionFrom)
{
    public static readonly DateOnly PlantRuleDate = new(2026, 12, 7);
    public static readonly ReportOptions Default = new(PlantRuleDate);
}

public sealed class ReportService
{
    private readonly Microsoft.Extensions.Logging.ILogger? _log;
    public const int MaxDays = 92, DefaultTop = 10, MaxTop = 50, MaxEntries = 200;
    /// <summary>Earliest report date: keeps the previous-period arithmetic (from - days) far from DateOnly.MinValue.</summary>
    public static readonly DateOnly MinDate = new(2000, 1, 1);
    private readonly IEntryStoreRouter _router; private readonly ShopAccessGuard _guard; private readonly TimeProvider _time;
    private readonly IShiftCalendarProvider _calendar; private readonly IMasterData _master;

    private readonly ReportOptions _options;
    public ReportService(IEntryStoreRouter router, ShopAccessGuard guard, TimeProvider time, IShiftCalendarProvider calendar, IMasterData master,
        Microsoft.Extensions.Logging.ILogger<ReportService>? log = null, ReportOptions? options = null)
        => (_router, _guard, _time, _calendar, _master, _log, _options) = (router, guard, time, calendar, master, log, options ?? ReportOptions.Default);

    public async Task<CalendarDto> CalendarAsync()
    {
        var cal = await _calendar.GetAsync();
        var (day, shift) = cal.Resolve(_time.GetUtcNow().UtcDateTime);
        // Browsers only understand IANA ids ("Asia/Kolkata"); on Windows .NET reports "India Standard Time".
        var zoneId = cal.Zone.HasIanaId || !TimeZoneInfo.TryConvertWindowsIdToIanaId(cal.Zone.Id, out var iana) ? cal.Zone.Id : iana;
        return new CalendarDto(day, shift, zoneId, cal.Shifts.Select(s => new ShiftDto(s.ShiftCode, s.ShiftName, s.StartTime.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture))).ToList());
    }

    private sealed record Scope(IReadOnlyList<Shop> Shops, DateOnly From, DateOnly To, string? Shift, int Top, DateOnly Today, IReadOnlyList<string> ActiveShifts);

    /// <summary>Validates the common report parameters and resolves the shops in the caller's scope.</summary>
    private async Task<(Scope? Scope, ServiceError? Error)> ScopeAsync(CurrentUser user, ReportQuery q)
    {
        static ServiceError Bad(string code, string msg) => new(ErrorKind.Validation, code, msg);
        if (!user.IsSupervisor && !user.IsAdministrator)
            return (null, new ServiceError(ErrorKind.Forbidden, "forbidden", "Reports are available to supervisors and administrators."));
        var cal = await _calendar.GetAsync();
        var today = cal.Resolve(_time.GetUtcNow().UtcDateTime).ProductionDate;
        var to = q.ToDate ?? today; var from = q.FromDate ?? to;
        if (from > to) return (null, Bad("date_range_invalid", "The start date must not be after the end date."));
        if (from < MinDate) return (null, Bad("date_range_invalid", $"Choose dates from {MinDate:yyyy-MM-dd} onwards."));
        if (to.DayNumber - from.DayNumber + 1 > MaxDays) return (null, Bad("date_range_too_long", $"Choose at most {MaxDays} days."));
        var shift = string.IsNullOrWhiteSpace(q.ShiftCode) ? null : q.ShiftCode.Trim();
        if (shift is not null && !cal.IsKnownShift(shift)) return (null, Bad("shift_invalid", "Unknown shift."));
        IReadOnlyList<Shop> shops;
        if (q.ShopId is int sid)
        {
            var (s, err) = await _guard.AuthorizeAsync(user, sid);
            if (err is not null) return (null, err);
            shops = new[] { s! };
        }
        else shops = await _guard.AccessibleShopsAsync(user);
        // Drill-down to a machine outside the caller's scope reveals nothing: it simply matches no rows.
        return (new Scope(shops, from, to, shift, Math.Clamp(q.Top ?? DefaultTop, 1, MaxTop), today, cal.Shifts.Select(s => s.ShiftCode).ToList()), null);
    }

    private async Task<(List<(Shop Shop, EntryAggregateRow Row)> Rows, List<string> Unavailable)> LoadAsync(
        IReadOnlyList<Shop> shops, DateOnly from, DateOnly to, string? shift, int? machineId, int? phenomenonId)
    {
        var rows = new List<(Shop, EntryAggregateRow)>(); var unavailable = new List<string>();
        foreach (var s in shops)
        {
            try
            {
                rows.AddRange((await _router.For(s.EntryStoreKey).AggregateAsync(s.Id, from, to, shift))
                    .Where(r => (machineId is null || r.MachineId == machineId) && (phenomenonId is null || r.PhenomenonId == phenomenonId))
                    .Select(r => (s, r)));
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !DbErrors.IsDeadlock(ex))   /* a deadlock goes to the GET retry */ { DbErrors.LogShopUnavailable(_log, s.ShopCode, "report", ex); unavailable.Add(s.ShopCode); }
        }
        return (rows, unavailable);
    }

    public async Task<ServiceResult<ReportDto>> RangeAsync(CurrentUser user, ReportQuery q)
    {
        var (scope, err) = await ScopeAsync(user, q);
        if (err is not null) return ServiceResult<ReportDto>.Fail(err);
        var (shops, from, to, shift, top) = (scope!.Shops, scope.From, scope.To, scope.Shift, scope.Top);
        // Plant rule (30 Nov 2026): machine-setting wheels are casting rejections used in setting; their rejections (phenomena with the
        // stable reporting class MachineSetting, db/17) count in CR (the casting shop) ONLY. Astra seventeenth recheck: recognised by that
        // class, never by the display name (a rename must not rewrite history).
        var phenAll = await _master.GetPhenomenaAsync(null, null, null);
        var (settingIds, settingFilter, settingSources, settingSourcesHidden) = await SettingScopeAsync(user, shops, q, phenAll);
        var settingSourcesUnavailable = new List<string>();
        async Task<(List<(Shop Shop, EntryAggregateRow Row)> Rows, List<string> Unavailable)> LoadView(DateOnly f, DateOnly t)
        {
            var (r, u) = await LoadAsync(shops, f, t, shift, q.MachineId, q.PhenomenonId);
            // R62 (Astra R61 M2): the historical transfer (setting rejections of other shops counted in CR) applies to production days
            // BEFORE the usage rule only; from the rule date on, setting usage is selected by its booking shop, so a GDC-only view never
            // shows CNC-booked usage. A period entirely on or after the rule date reads no transfer at all.
            if (settingSources.Count > 0 && f < _options.SettingNotRejectionFrom)
            {
                var (x, ux) = await LoadAsync(settingSources, f, t, shift, null, q.PhenomenonId);
                r.AddRange(x.Where(z => settingIds.Contains(z.Row.PhenomenonId) && z.Row.ProductionDate < _options.SettingNotRejectionFrom));
                settingSourcesUnavailable.AddRange(ux.Where(c => !settingSourcesUnavailable.Contains(c)));
            }
            return (r, u);
        }
        var (rows, unavailable) = await LoadView(from, to);
        // R60 (Astra R59 M1): plant rule of 7 Dec 2026, as in the register: from Reports:SettingNotRejectionFrom, machine-setting usage
        // is not a rejection. It is taken out of every figure (shops, machines, days, phenomena, total, rate) and shown on its own;
        // earlier production days keep the 30 Nov treatment (counted once, in CR) so published history reads as it did
        bool Usage((Shop Shop, EntryAggregateRow Row) r) => settingIds.Contains(r.Row.PhenomenonId) && r.Row.ProductionDate >= _options.SettingNotRejectionFrom;
        var usage = rows.Where(Usage).ToList();
        rows = rows.Where(r => !Usage(r)).ToList();

        // ---- previous period of the same length (round 3) ----
        DateOnly? prevFrom = null, prevTo = null;
        Dictionary<int, int>? prevPhen = null, prevMachine = null; int? prevQty = null, prevEntries = null;
        if (q.Compare)
        {
            var days = to.DayNumber - from.DayNumber + 1;
            prevTo = from.AddDays(-1); prevFrom = from.AddDays(-days);
            var (prev, prevUnavailable) = await LoadView(prevFrom.Value, prevTo.Value);
            prev = prev.Where(r => !Usage(r)).ToList();
            // A shop that could not be read in EITHER period is left out of BOTH, so the comparison and every total cover
            // the same shops (otherwise one period would include it and the other not).
            unavailable = unavailable.Union(prevUnavailable).ToList();
            rows = rows.Where(r => !unavailable.Contains(r.Shop.ShopCode)).ToList();
            prev = prev.Where(r => !unavailable.Contains(r.Shop.ShopCode)).ToList();
            prevQty = prev.Sum(r => r.Row.Quantity); prevEntries = prev.Sum(r => r.Row.Entries);
            prevPhen = prev.GroupBy(r => r.Row.PhenomenonId).ToDictionary(g => g.Key, g => g.Sum(r => r.Row.Quantity));
            prevMachine = prev.GroupBy(r => r.Row.MachineId).ToDictionary(g => g.Key, g => g.Sum(r => r.Row.Quantity));
        }

        // ---- production counts for the rejection rate (round 3, #8) ----
        // With a phenomenon selected, only the shops where that phenomenon occurs (its stage's shop) put production into the
        // denominator: "Pin Deep" is a GDC phenomenon, so CNC/PRE/FINAL production must not dilute its rate (UI review F1).
        var rateShops = shops.Where(s => !unavailable.Contains(s.ShopCode)).Select(s => s.Id).ToList();
        if (settingFilter)
        {
            // Astra seventeenth recheck: machine setting counts in CR, so its rate is on CASTING production (the casting shop in view);
            // without the casting shop in view, the stage's own shops as for any phenomenon.
            var casting = rateShops.Where(id => shops.Any(s => s.Id == id && s.ShopCode == CastingShopCode)).ToList();
            if (casting.Count > 0) rateShops = casting;
            else
            {
                var selected0 = await _master.GetPhenomenonAsync(q.PhenomenonId!.Value);
                var mapped0 = new List<int>();
                if (selected0 is not null) foreach (var id in rateShops) if (await _master.IsStageMappedToShopAsync(id, selected0.InspectionStageId)) mapped0.Add(id);
                rateShops = mapped0;
            }
        }
        else if (q.PhenomenonId is int phenId)
        {
            // The shops whose stage the phenomenon belongs to (not "shops that happened to record it in this period":
            // a phenomenon with no rejections has a 0% rate, not "no production data").
            var selected = await _master.GetPhenomenonAsync(phenId);
            var mapped = new List<int>();
            if (selected is not null)
                foreach (var id in rateShops)
                    if (await _master.IsStageMappedToShopAsync(id, selected.InspectionStageId)) mapped.Add(id);
            rateShops = mapped;
        }
        var counts = await _master.GetProductionCountsAsync(rateShops, from, to, shift, q.MachineId);
        // Plant decision 30 Nov 2026 (decision #13): rejections booked on a machine-shift whose uploaded count is an explicit 0
        // (no production that shift: Sunday or holiday working, stock found later) COUNT in the period rate, as the plant's own
        // month totals do; that shift on its own has no rate ("No production"). Rejections on a machine-shift with NO count at
        // all stay outside the rate (a missing upload must not change it) and show up as lower coverage.
        // Astra seventeenth recheck: setting rejections counted in CR were booked on machining machine-shifts; whether each one is IN the
        // rate follows its OWN machine-shift's count (decision 13: produced, explicit zero, or missing). Those counts classify the
        // rejections only: they are never added to a denominator.
        var settingShopIds = rows.Where(r => settingIds.Contains(r.Row.PhenomenonId) && r.Shop.ShopCode != CastingShopCode).Select(r => r.Shop.Id).Distinct()
            .Where(id => !rateShops.Contains(id)).ToList();
        var classCounts = settingShopIds.Count == 0 ? (IReadOnlyList<ProductionCount>)Array.Empty<ProductionCount>() : await _master.GetProductionCountsAsync(settingShopIds, from, to, shift, null);
        var produced = counts.Concat(classCounts).GroupBy(c => (c.MachineId, c.ProductionDate, c.ShiftCode)).Select(g => (g.Key, Qty: g.Sum(c => (long)c.ProducedQuantity)))
            .Where(x => x.Qty > 0).ToDictionary(x => x.Key, x => x.Qty);
        // Astra review: completeness of the counts themselves. Expected = every active machine in scope × shift × completed
        // production day; a machine that did not run should be uploaded with an explicit 0 (then it counts as reported).
        var countKeys = counts.Concat(classCounts).Select(c => (c.MachineId, c.ProductionDate, c.ShiftCode)).ToHashSet();
        var lastCompleted = scope.Today.AddDays(-1) < to ? scope.Today.AddDays(-1) : to;
        var slotShifts = shift is null ? scope.ActiveShifts : new[] { shift };
        // Astra recheck + second recheck: the machines expected on a production day are those ACTIVE at the exact start of that
        // day (plant time), rebuilt from the audit log (app and bulk loader): exact timestamps (an event at the start instant
        // counts as before the day), the RESULTING status of each change (a machine created inactive is not expected), and
        // machines deleted later stay in history. A machine never changed keeps its current state.
        var cal = await _calendar.GetAsync();
        var current = (await _master.GetMachinesAsync(null, null, null)).ToDictionary(m => m.Id);
        var history = MachineHistory.Build(await _master.GetMachineStatusEventsAsync());
        var candidates = current.Values.Select(m => (m.Id, m.ShopId)).Concat(history.Where(h => !current.ContainsKey(h.Key) && h.Value.ShopId is int).Select(h => (h.Key, h.Value.ShopId!.Value)))
            .Where(m => rateShops.Contains(m.Item2) && (q.MachineId is null || m.Item1 == q.MachineId)).Distinct().ToList();
        var expected = new HashSet<(int ShopId, int MachineId, DateOnly Day)>();
        var uncertain = new HashSet<(int ShopId, int MachineId)>();   // machines whose state on some day of the range is a guess
        for (var d = from; d <= lastCompleted; d = d.AddDays(1))
        {
            var dayStartUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(d.ToDateTime(cal.DayStart), DateTimeKind.Unspecified), cal.Zone);
            foreach (var (id, shopId) in candidates)
            {
                var known = history.TryGetValue(id, out var h);
                if (known && h!.IsUncertainAt(dayStartUtc)) uncertain.Add((shopId, id));
                if (known ? h!.ActiveAt(dayStartUtc) : current[id].IsActive) expected.Add((shopId, id, d));
            }
        }
        RateDto? Rate(IEnumerable<(Shop Shop, EntryAggregateRow Row)> rejected, Func<int, int, bool> inScope)   // (shopId, machineId)
        {
            var list = rejected.ToList();
            var mine = counts.Where(c => inScope(c.ShopId, c.MachineId)).ToList();
            var prod = mine.Sum(c => (long)c.ProducedQuantity);   // long: many max-size rows would overflow int
            // No count at all: no rate. Astra second recheck: completeness is still returned when counts were due ("0 of 2").
            if (mine.Count == 0 && !expected.Any(x => inScope(x.ShopId, x.MachineId))) return null;
            var withProd = list.Where(r => produced.ContainsKey((r.Row.MachineId, r.Row.ProductionDate, r.Row.ShiftCode))).Sum(r => r.Row.Quantity);
            var onZero = list.Where(r => !produced.ContainsKey((r.Row.MachineId, r.Row.ProductionDate, r.Row.ShiftCode))
                                         && countKeys.Contains((r.Row.MachineId, r.Row.ProductionDate, r.Row.ShiftCode))).Sum(r => r.Row.Quantity);
            var qty = list.Sum(r => r.Row.Quantity); var inRate = withProd + onZero;
            var expectedHere = expected.Where(x => inScope(x.ShopId, x.MachineId)).ToList();
            var countSlots = mine.Where(c => slotShifts.Contains(c.ShiftCode) && expected.Contains((c.ShopId, c.MachineId, c.ProductionDate)))
                .Select(c => (c.MachineId, c.ProductionDate, c.ShiftCode)).Distinct().Count();
            // Nothing produced in the whole selection: the rate is undefined (null), even with rejections booked on confirmed zeros.
            return new RateDto(prod, withProd, prod > 0 ? Math.Round((decimal)inRate / prod, 6) : null, qty > 0 ? Math.Round((decimal)inRate / qty, 6) : null,
                qty - inRate, onZero, countSlots, expectedHere.Count * slotShifts.Count,
                mine.Count, uncertain.Any(x => inScope(x.ShopId, x.MachineId)), inRate, qty);   // count rows in the WHOLE range (today too)
        }

        // Plant rule (30 Nov 2026): machine-setting wheels are casting rejections used in setting and are booked in CR ONLY. Their
        // rejections (phenomenon "SETTING", recorded in a machining shop) leave that shop's row (MR) and count in the casting shop's row
        // (CR), once. The grand total is unchanged; machine rows keep every rejection booked on the machine.
        bool IsSetting((Shop Shop, EntryAggregateRow Row) r) => settingIds.Contains(r.Row.PhenomenonId) && r.Shop.ShopCode != CastingShopCode;
        var setting = rows.Where(IsSetting).ToList();
        var castingInView = shops.Any(s => s.ShopCode == CastingShopCode && !unavailable.Contains(s.ShopCode));
        var shopTotals = shops.Where(s => !unavailable.Contains(s.ShopCode))
            .Select(s =>
            {
                var own = rows.Where(r => r.Shop.Id == s.Id).ToList();
                var movedOut = own.Where(IsSetting).ToList();
                var mine = own.Where(r => !IsSetting(r)).Concat(s.ShopCode == CastingShopCode ? setting : []).ToList();
                return new ShopTotalDto(s.Id, s.ShopCode, s.ShopName, mine.Sum(r => r.Row.Quantity), mine.Sum(r => r.Row.Entries), Rate(mine, (shopId, _) => shopId == s.Id),
                    movedOut.Sum(r => r.Row.Quantity), s.ShopCode == CastingShopCode ? setting.Sum(r => r.Row.Quantity) : 0);
            }).ToList();
        var settingInRate = setting.Where(r => countKeys.Contains((r.Row.MachineId, r.Row.ProductionDate, r.Row.ShiftCode))).Sum(r => r.Row.Quantity);
        // R82 (Fable check M4): a period entirely on or after the usage rule date has no transfer, so no 30 Nov note either
        var settingTransfer = from >= _options.SettingNotRejectionFrom || (setting.Count == 0 && !settingSourcesHidden && settingSourcesUnavailable.Count == 0) ? null
            : new SettingTransferDto(setting.Sum(r => r.Row.Quantity), setting.Sum(r => r.Row.Entries),
                setting.Select(r => r.Shop.ShopCode).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList(), CastingShopCode, castingInView,
                settingInRate, setting.Sum(r => r.Row.Quantity) - settingInRate, settingSourcesHidden, settingSourcesUnavailable);
        // Astra review: built from the union of rejection AND production keys, so clean shifts (production, no rejects) are
        // listed and the produced figures add up to the headline; an explicit 0 count stays 0, a missing count stays null.
        var byDay = rows.Select(r => (r.Row.ProductionDate, r.Row.ShiftCode)).Concat(counts.Select(c => (c.ProductionDate, c.ShiftCode))).Distinct()
            .Select(k => (Key: k, Rej: rows.Where(r => r.Row.ProductionDate == k.ProductionDate && r.Row.ShiftCode == k.ShiftCode).ToList(),
                          Cnt: counts.Where(c => c.ProductionDate == k.ProductionDate && c.ShiftCode == k.ShiftCode).ToList()))
            .Select(x => new DayShiftTotalDto(x.Key.ProductionDate, x.Key.ShiftCode, x.Rej.Sum(r => r.Row.Quantity), x.Rej.Sum(r => r.Row.Entries),
                x.Cnt.Count > 0 ? x.Cnt.Sum(c => (long)c.ProducedQuantity) : null))
            .OrderBy(d => d.ProductionDate).ThenBy(d => d.ShiftCode, StringComparer.Ordinal).ToList();
        // Names: the CURRENT master names (deterministic; entry snapshots may differ after a rename), else the snapshot.
        var machineNames = (await _master.GetMachinesAsync(null, null, null)).ToDictionary(m => m.Id);
        var phenNames = phenAll.ToDictionary(p => p.Id, p => p.PhenomenonName);
        var allPhen = rows.GroupBy(r => r.Row.PhenomenonId).ToList();
        var phen = allPhen
            .Select(g => new PhenomenonTotalDto(g.Key, phenNames.GetValueOrDefault(g.Key) ?? g.First().Row.PhenomenonName, g.First().Shop.ShopCode, g.Sum(r => r.Row.Quantity), g.Sum(r => r.Row.Entries),
                prevPhen is null ? null : prevPhen.GetValueOrDefault(g.Key)))
            .OrderByDescending(p => p.Quantity).ThenBy(p => p.PhenomenonName, StringComparer.Ordinal).Take(top).ToList();
        var machines = rows.GroupBy(r => r.Row.MachineId)
            .Select(g => new MachineTotalDto(g.Key, machineNames.GetValueOrDefault(g.Key)?.MachineCode ?? g.First().Row.MachineCode,
                machineNames.GetValueOrDefault(g.Key)?.MachineName ?? g.First().Row.MachineName, g.First().Shop.ShopCode, g.Sum(r => r.Row.Quantity), g.Sum(r => r.Row.Entries),
                prevMachine is null ? null : prevMachine.GetValueOrDefault(g.Key), Rate(g, (_, machineId) => machineId == g.Key)))
            .OrderByDescending(m => m.Quantity).ThenBy(m => m.MachineCode, StringComparer.Ordinal).Take(top).ToList();
        var total = new ReportTotal(rows.Sum(r => r.Row.Quantity), rows.Sum(r => r.Row.Entries), prevQty, prevEntries, Rate(rows, (_, _) => true));
        usage = usage.Where(r => !unavailable.Contains(r.Shop.ShopCode)).ToList();
        var settingUsage = usage.Count == 0 ? null : new SettingUsageDto(usage.Sum(r => r.Row.Quantity), usage.Sum(r => r.Row.Entries),
            usage.Select(r => r.Shop.ShopCode).Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList(), _options.SettingNotRejectionFrom);
        return ServiceResult<ReportDto>.Ok(new ReportDto(from, to, shift, total, shopTotals, byDay, phen, machines, unavailable,
            prevFrom, prevTo, allPhen.Count, q.MachineId, q.PhenomenonId, settingTransfer, settingUsage));
    }

    /// <summary>
    /// Astra seventeenth recheck: a view that includes the casting shop but not the machining shops (its drill-down from the all-shop
    /// table) still counts their setting rejections in CR, from the shops this viewer may access, so the GDC row keeps the quantity and
    /// rate it has in the all-shop view. Shops the viewer cannot access are named as a coverage limit. Shared by the totals and the
    /// entries behind them (Astra, PR #13), so the list explains every reject of the headline.
    /// </summary>
    private async Task<(HashSet<int> SettingIds, bool SettingFilter, List<Shop> Sources, bool Hidden)> SettingScopeAsync(CurrentUser user, IReadOnlyList<Shop> shops, ReportQuery q,
        IReadOnlyList<RejectionPhenomenon>? phenAll = null)
    {
        phenAll ??= await _master.GetPhenomenaAsync(null, null, null);
        var settingIds = phenAll.Where(p => p.ReportClass == MachineSettingClass).Select(p => p.Id).ToHashSet();
        var settingFilter = q.PhenomenonId is int pf && settingIds.Contains(pf);
        var sources = new List<Shop>(); var hidden = false;
        if (shops.Any(s => s.ShopCode == CastingShopCode) && q.MachineId is null && settingIds.Count > 0 && (q.PhenomenonId is null || settingFilter))
        {
            var accessible = await _guard.AccessibleShopsAsync(user);
            sources = accessible.Where(s => s.ShopCode != CastingShopCode && shops.All(v => v.Id != s.Id)).ToList();
            hidden = (await _master.GetAllShopsAsync()).Any(s => s.IsActive && s.ShopCode != CastingShopCode && accessible.All(a => a.Id != s.Id));
        }
        return (settingIds, settingFilter, sources, hidden);
    }

    /// <summary>The shop whose rejections are CR (casting); machine-setting rejections count here (plant rule, 30 Nov 2026).</summary>
    public const string CastingShopCode = "GDC";
    /// <summary>The reporting class of machine-setting phenomena (db/17): counted in CR, the casting shop.</summary>
    public const string MachineSettingClass = "MachineSetting";

    /// <summary>Round 3 drill-down: the entries behind a report selection (same filters, reversed excluded), newest first.</summary>
    /// <param name="excludeShops">Astra recheck: shop codes the totals left out (unreadable in either period). They are left out
    /// HERE, before the newest-first limit, so the list shows the same population as the headline and is never filled up by
    /// rows of excluded shops. They are reported back in <c>UnavailableShops</c>.</param>
    /// <param name="settingUsage">R61 (Astra R60 M6): false (the default) lists the rejections behind the totals, with machine-setting
    /// usage (plant rule of 7 Dec 2026) left out IN THE QUERY, before the limit, exactly as the totals leave it out. True lists only that
    /// usage, from the same shops and filters as the dashboard's "Machine setting usage" figure.</param>
    public async Task<ServiceResult<ReportEntriesDto>> EntriesAsync(CurrentUser user, ReportQuery q, int? limit, IReadOnlyCollection<string>? excludeShops = null,
        bool settingUsage = false)
    {
        var (scope, err) = await ScopeAsync(user, q);
        if (err is not null) return ServiceResult<ReportEntriesDto>.Fail(err);
        var max = Math.Clamp(limit ?? 100, 1, MaxEntries);
        var all = new List<QualityRejectionEntry>(); var unavailable = new List<string>();
        var excluded = new HashSet<string>(excludeShops ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        var (settingIds, _, sources, _) = await SettingScopeAsync(user, scope!.Shops, q);
        var ruleFrom = _options.SettingNotRejectionFrom;
        // The same rule as RangeAsync's Usage(): a setting phenomenon on a production day on or after the rule date.
        UsageFilter? rule = settingIds.Count == 0 ? null : new UsageFilter(settingIds, ruleFrom, Only: settingUsage);
        if (settingUsage && (rule is null || scope.To < ruleFrom)) return ServiceResult<ReportEntriesDto>.Ok(new ReportEntriesDto(Array.Empty<EntryDto>(), false, unavailable));
        foreach (var s in scope.Shops)
        {
            if (excluded.Contains(s.ShopCode)) { unavailable.Add(s.ShopCode); continue; }
            try { all.AddRange(await _router.For(s.EntryStoreKey).ListForReportAsync(s.Id, scope.From, scope.To, scope.Shift, q.MachineId, q.PhenomenonId, max + 1, rule)); }
            catch (Exception ex) when (ex is not OperationCanceledException && !DbErrors.IsDeadlock(ex))   /* a deadlock goes to the GET retry */ { DbErrors.LogShopUnavailable(_log, s.ShopCode, "report entries", ex); unavailable.Add(s.ShopCode); }
        }
        // Astra, PR #13: the setting rejections counted in CR in this view (booked in machining shops the viewer may access) are listed
        // too, before the newest-first limit; each keeps its booking shop. R61: as rejections only for production days before the
        // usage rule; from it on they are usage, listed only in the usage view.
        // R62 (Astra R61 M2): the usage view lists usage by its booking shop only (never the other shops' rows transferred into CR)
        foreach (var s in settingUsage || scope.From >= ruleFrom ? [] : sources)
        {
            if (excluded.Contains(s.ShopCode)) continue;
            foreach (var pid in settingIds.Where(id => q.PhenomenonId is null || q.PhenomenonId == id))
            {
                try { all.AddRange(await _router.For(s.EntryStoreKey).ListForReportAsync(s.Id, scope.From, scope.To, scope.Shift, null, pid, max + 1, rule)); }
                catch (Exception ex) when (ex is not OperationCanceledException && !DbErrors.IsDeadlock(ex)) { DbErrors.LogShopUnavailable(_log, s.ShopCode, "report entries (setting)", ex); if (!unavailable.Contains(s.ShopCode)) unavailable.Add(s.ShopCode); }
            }
        }
        var ordered = all.OrderByDescending(e => e.ServerCreatedAt).ThenByDescending(e => e.ShopId).ThenByDescending(e => e.Id).ToList();
        return ServiceResult<ReportEntriesDto>.Ok(new ReportEntriesDto(ordered.Take(max).Select(Mapping.ToDto).ToList(), ordered.Count > max, unavailable));
    }

    /// <summary>Entries read per shop for the duplicate review (newest first); more than this is reported as truncated.</summary>
    public const int MaxDuplicateScan = 20_000;
    public static readonly TimeSpan DuplicateWindow = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Mobile redesign §4, observation mode: pairs of non-reversed entries with the same shop, inspector, machine, phenomenon and
    /// quantity, saved within <see cref="DuplicateWindow"/> of each other under different submission ids. Nothing is blocked or
    /// changed: supervisors review the list, and the rates of confirmed duplicates and legitimate repeats decide whether it ever
    /// becomes an alert. Computed when read, so the save path is unchanged (no extra write that could fail during a save).
    /// </summary>
    public async Task<ServiceResult<PossibleDuplicatesDto>> PossibleDuplicatesAsync(CurrentUser user, ReportQuery q)
    {
        var (scope, err) = await ScopeAsync(user, q);
        if (err is not null) return ServiceResult<PossibleDuplicatesDto>.Fail(err);
        var pairs = new List<PossibleDuplicateDto>(); var unavailable = new List<string>(); var truncated = new List<string>();
        foreach (var s in scope!.Shops)
        {
            IReadOnlyList<QualityRejectionEntry> rows;
            // Astra tenth recheck: each pair is anchored on its LATER entry. The earlier one may lie before the range or in another
            // shift (05:59 / 06:01 across the production-day change), so the day before and every shift are read, and only pairs
            // whose later entry is in the selection are listed.
            try { rows = await _router.For(s.EntryStoreKey).ListForReportAsync(s.Id, scope.From.AddDays(-1), scope.To, null, q.MachineId, q.PhenomenonId, MaxDuplicateScan + 1); }
            catch (Exception ex) when (ex is not OperationCanceledException && !DbErrors.IsDeadlock(ex)) { DbErrors.LogShopUnavailable(_log, s.ShopCode, "possible duplicates", ex); unavailable.Add(s.ShopCode); continue; }
            if (rows.Count > MaxDuplicateScan) { truncated.Add(s.ShopCode); rows = rows.Take(MaxDuplicateScan).ToList(); }
            pairs.AddRange(FindPossibleDuplicates(rows).Where(p => p.Second.ProductionDate is DateOnly d && d >= scope.From && d <= scope.To
                && (scope.Shift is null || p.Second.ShiftCode == scope.Shift)));
        }
        var ordered = pairs.OrderByDescending(p => p.Second.ServerCreatedAtUtc).ThenByDescending(p => p.Second.Id).ToList();
        return ServiceResult<PossibleDuplicatesDto>.Ok(new PossibleDuplicatesDto(ordered, (int)DuplicateWindow.TotalMinutes, unavailable, truncated));
    }

    /// <summary>Each entry is paired with the closest EARLIER matching entry inside the window (a run of three gives two pairs).</summary>
    public static IEnumerable<PossibleDuplicateDto> FindPossibleDuplicates(IEnumerable<QualityRejectionEntry> rows)
    {
        // Astra eleventh recheck: a correction's replacement entry is written by an approved correction (its creation time is the
        // approval, its production day the original's), never by a phone Save, so it can't be a double save and takes no part.
        foreach (var g in rows.Where(e => e.ReversedAt == null && e.CorrectsEntryId == null)
                     .GroupBy(e => (e.ShopId, e.InspectorId, e.MachineId, e.RejectionPhenomenonId, e.Quantity)))
        {
            var list = g.OrderBy(e => e.ServerCreatedAt).ThenBy(e => e.Id).ToList();
            for (var i = 1; i < list.Count; i++)
            {
                var (a, b) = (list[i - 1], list[i]);
                var gap = b.ServerCreatedAt - a.ServerCreatedAt;
                if (gap <= DuplicateWindow && a.SubmissionId != b.SubmissionId)
                    yield return new PossibleDuplicateDto(Mapping.ToDto(a), Mapping.ToDto(b), (int)Math.Round(gap.TotalSeconds));
            }
        }
    }
}

/// <summary>
/// Round 3, #8: administrators upload production counts (parts produced per machine, production day and shift) so the
/// dashboard can show a rejection rate. All-or-nothing: every row is validated first; a dry run reports what would change.
/// </summary>
public sealed class ProductionCountService
{
    public const int MaxRows = 5000, MaxProduced = 1_000_000;
    private readonly IMasterData _master; private readonly TimeProvider _time; private readonly IShiftCalendarProvider _calendar;
    public ProductionCountService(IMasterData master, TimeProvider time, IShiftCalendarProvider calendar) => (_master, _time, _calendar) = (master, time, calendar);

    public async Task<ServiceResult<ProductionCountResult>> UploadAsync(CurrentUser user, ProductionCountUpload req)
    {
        if (!user.IsAdministrator) return ServiceResult<ProductionCountResult>.Fail(ErrorKind.Forbidden, "forbidden", "Administrator access is required.");
        if (req?.Rows is null || req.Rows.Count == 0) return ServiceResult<ProductionCountResult>.Fail(ErrorKind.Validation, "rows_required", "The file has no data rows.");
        if (req.Rows.Count > MaxRows) return ServiceResult<ProductionCountResult>.Fail(ErrorKind.Validation, "too_many_rows", $"Upload at most {MaxRows} rows at a time.");
        var cal = await _calendar.GetAsync();
        var today = cal.Resolve(_time.GetUtcNow().UtcDateTime).ProductionDate;
        int inserted = 0, updated = 0, unchanged = 0;
        var source = string.IsNullOrWhiteSpace(req.Source) ? "upload" : req.Source.Trim()[..Math.Min(50, req.Source.Trim().Length)];
        List<ProductionCountProblem>? refused = null;
        var parsed = new List<(int Row, Shop Shop, Machine Machine, DateOnly Day, string Shift, int Qty)>();
        await _master.InTransactionAsync(async () =>
        {
            // Uploads and machine deletions take turns. The machine list is read AFTER the lock (it deadlocked with a
            // concurrent deletion when read before it; seen with READ_COMMITTED_SNAPSHOT off).
            await _master.LockMachineAndCountWritesAsync();
            var shops = (await _master.GetAllShopsAsync()).ToDictionary(s => s.ShopCode, StringComparer.OrdinalIgnoreCase);
            var machines = (await _master.GetMachinesAsync(null, null, null)).ToLookup(m => m.ShopId);

            var problems = new List<ProductionCountProblem>();
            var seen = new HashSet<(int, DateOnly, string)>();
            for (var i = 0; i < req.Rows.Count; i++)
            {
                var r = req.Rows[i]; var n = i + 1;
                if (r is null) { problems.Add(new(n, "Empty row.")); continue; }
                if (!shops.TryGetValue((r.ShopCode ?? "").Trim(), out var shop)) { problems.Add(new(n, $"Unknown shop '{r.ShopCode}'.")); continue; }
                var m = machines[shop.Id].FirstOrDefault(x => string.Equals(x.MachineCode, (r.MachineCode ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
                if (m is null) { problems.Add(new(n, $"Machine '{r.MachineCode}' is not a machine of {shop.ShopCode}.")); continue; }
                var shift = (r.ShiftCode ?? "").Trim();
                if (!cal.IsKnownShift(shift)) { problems.Add(new(n, $"Unknown shift '{r.ShiftCode}'.")); continue; }
                if (!cal.InForce(shift, r.ProductionDate)) { problems.Add(new(n, $"Shift '{shift}' was not in use on {r.ProductionDate:yyyy-MM-dd}.")); continue; }   // R128 D11
                if (r.ProductionDate > today) { problems.Add(new(n, "Production date is in the future.")); continue; }
                if (r.ProductionDate < today.AddDays(-400)) { problems.Add(new(n, "Production date is more than 400 days ago.")); continue; }
                if (r.ProducedQuantity < 0 || r.ProducedQuantity > MaxProduced) { problems.Add(new(n, $"Produced quantity must be 0 to {MaxProduced}.")); continue; }
                if (!seen.Add((m.Id, r.ProductionDate, shift))) { problems.Add(new(n, "The same machine, day and shift appears more than once in the file.")); continue; }
                parsed.Add((n, shop, m, r.ProductionDate, shift, r.ProducedQuantity));
            }
            if (problems.Count > 0) { refused = problems; return; }

            var existing = (await _master.GetProductionCountsForUpdateAsync(parsed.Select(p => p.Machine.Id).Distinct().ToList(), parsed.Min(p => p.Day), parsed.Max(p => p.Day)))
                .ToDictionary(c => (c.MachineId, c.ProductionDate, c.ShiftCode));
            var now = _time.GetUtcNow().UtcDateTime;
            foreach (var p in parsed)
            {
                if (existing.TryGetValue((p.Machine.Id, p.Day, p.Shift), out var c))
                {
                    if (c.ProducedQuantity == p.Qty) { unchanged++; continue; }
                    updated++;
                    if (!req.DryRun) { c.ProducedQuantity = p.Qty; c.Source = source; c.UpdatedAt = now; c.UpdatedBy = user.Id; }
                }
                else
                {
                    inserted++;
                    if (!req.DryRun) _master.AddProductionCount(new ProductionCount { ShopId = p.Shop.Id, MachineId = p.Machine.Id, ProductionDate = p.Day, ShiftCode = p.Shift, ProducedQuantity = p.Qty, Source = source, UpdatedAt = now, UpdatedBy = user.Id });
                }
            }
            if (req.DryRun) return;
            _master.AddAudit(new AuditLogEntry
            {
                UserId = user.Id, Action = AuditActions.ProductionCountsImported, EntityType = "ProductionCounts", Timestamp = now,
                NewValue = System.Text.Json.JsonSerializer.Serialize(new { Rows = parsed.Count, Inserted = inserted, Updated = updated, Unchanged = unchanged, From = parsed.Min(p => p.Day), To = parsed.Max(p => p.Day), Source = source }),
            });
            await _master.SaveChangesAsync();
        });
        if (refused is not null) return ServiceResult<ProductionCountResult>.Ok(new ProductionCountResult(false, req.Rows.Count, 0, 0, 0, refused));
        return ServiceResult<ProductionCountResult>.Ok(new ProductionCountResult(!req.DryRun, parsed.Count, inserted, updated, unchanged, Array.Empty<ProductionCountProblem>()));
    }
}

/// <summary>Feature #8: machine QR labels carry "RJWLQR:M:&lt;machine id&gt;". Scanning resolves it to shop, stages and machine.</summary>
public sealed class MachineLookupService
{
    public const string Prefix = "RJWLQR:M:";
    private readonly IMasterData _master; private readonly ShopAccessGuard _guard;
    public MachineLookupService(IMasterData master, ShopAccessGuard guard) => (_master, _guard) = (master, guard);

    public static string LabelPayload(int machineId) => Prefix + machineId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static int? ParsePayload(string? payload)
    {
        if (payload is null) return null;
        payload = payload.Trim();
        if (!payload.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var rest = payload[Prefix.Length..];
        var colon = rest.IndexOf(':');   // tolerate a human-readable suffix, e.g. "RJWLQR:M:12:GDC-02"
        if (colon >= 0) rest = rest[..colon];
        return int.TryParse(rest, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
    }

    public async Task<ServiceResult<MachineLookupDto>> LookupAsync(CurrentUser user, string? payload)
    {
        if (!user.IsInspector) return ServiceResult<MachineLookupDto>.Fail(ErrorKind.Forbidden, "forbidden", "Only quality inspectors record entries.");
        if (ParsePayload(payload) is not int id)
            return ServiceResult<MachineLookupDto>.Fail(ErrorKind.Validation, "qr_invalid", "This is not a Quality Rejection machine label.");
        var m = await _master.GetMachineAsync(id);
        if (m is null) return ServiceResult<MachineLookupDto>.Fail(ErrorKind.NotFound, "machine_not_found", "This machine is not in the system. Use the machine list.");
        var (shop, err) = await _guard.AuthorizeAsync(user, m.ShopId);
        if (err is not null) return ServiceResult<MachineLookupDto>.Fail(err);
        if (!m.IsActive) return ServiceResult<MachineLookupDto>.Fail(ErrorKind.Conflict, "machine_inactive", "This machine is not active. Ask your administrator.");
        var stages = await _master.GetStagesForShopAsync(shop!.Id);
        return ServiceResult<MachineLookupDto>.Ok(new MachineLookupDto(new ShopDto(shop.Id, shop.ShopCode, shop.ShopName),
            stages.Select(s => new StageDto(s.Id, s.StageCode, s.StageName)).ToList(), new MachineDto(m.Id, m.MachineCode, m.MachineName)));
    }
}
