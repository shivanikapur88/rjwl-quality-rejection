// Round 2 (new, not recovered): entry detail + correction request (#1), correction requests list (#1),
// shift summary (#4) and machine QR scan (#8).
using System.Collections.ObjectModel;
using System.Globalization;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;

namespace Quality.Mobile.Core.ViewModels;

public static class EntryText
{
    public static string When(EntryDto e) =>
        $"{e.ServerCreatedAtUtc.ToLocalTime():dd MMM yyyy HH:mm}" + (e.ProductionDate is DateOnly d && e.ShiftCode is { } s ? $" · Shift {s}, {d:dd MMM}" : "");

    public static string? Badge(EntryDto e) => e.IsReversed ? "Reversed (corrected)"
        : e.CorrectionStatus == "Pending" ? "Correction requested"
        : e.CorrectsEntryId is long id ? $"Correction of entry #{id}"
        : null;
}

/// <summary>Detail of one entry. The inspector who recorded it can ask for a correction here.</summary>
public sealed class EntryDetailViewModel : BaseViewModel
{
    private readonly IApiClient _api; private readonly INavigator _nav; private readonly ISession _session; private readonly IDialogs _dialogs;
    private EntryDto? _entry;
    private EntryDto? _original; private EntryChanges? _changes;   // review fix: tells the list when this entry changed
    private string _reason = "", _qty = "", _remarks = "";
    private bool _remove = true, _formOpen, _changeRemarks;
    private PhenomenonDto? _phen; private MachineDto? _machine;

    public EntryDetailViewModel(IApiClient api, INavigator nav, ISession session, IDialogs dialogs)
    {
        (_api, _nav, _session, _dialogs) = (api, nav, session, dialogs);
        Title = "Entry";
        OpenFormCommand = new AsyncCommand(OpenFormAsync, () => CanRequest);
        SubmitCommand = new AsyncCommand(SubmitAsync, () => !IsBusy);
        CancelCommand = new AsyncCommand(() => { FormOpen = false; return Task.CompletedTask; });
    }

    public AsyncCommand OpenFormCommand { get; }
    public AsyncCommand SubmitCommand { get; }
    public AsyncCommand CancelCommand { get; }
    public ObservableCollection<PhenomenonDto> Phenomena { get; } = new();
    public ObservableCollection<MachineDto> Machines { get; } = new();

    /// <summary>Fifth review: Send's CanExecute reads IsBusy, so it is re-evaluated when IsBusy changes.</summary>
    protected override void OnBusyChanged() => SubmitCommand?.RaiseCanExecuteChanged();

    public string Headline => _entry is null ? "" : $"{_entry.PhenomenonName} × {_entry.Quantity}";
    public string ShopLine => _entry is null ? "" : $"{_entry.ShopCode} › {_entry.StageName} › {_entry.MachineCode} – {_entry.MachineName}";
    public string WhenLine => _entry is null ? "" : EntryText.When(_entry) + $" · {_entry.InspectorEmployeeCode}";
    public string RemarksLine => string.IsNullOrWhiteSpace(_entry?.Remarks) ? "No remarks" : _entry!.Remarks!;
    public string EntryNumber => _entry is null ? "" : $"Entry #{_entry.Id}";
    public string? Badge => _entry is null ? null : EntryText.Badge(_entry);
    public bool HasBadge => !string.IsNullOrEmpty(Badge);

    /// <summary>Only the inspector who recorded it, and only while it is not reversed and has no open request.</summary>
    public bool CanRequest => _entry is not null && _session.IsInspector && _session.User?.UserId == _entry.InspectorId
                              && !_entry.IsReversed && _entry.CorrectionStatus != "Pending" && !_formOpen;

    public bool FormOpen { get => _formOpen; private set { if (Set(ref _formOpen, value, nameof(FormOpen))) { OnPropertyChanged(nameof(CanRequest)); OpenFormCommand.RaiseCanExecuteChanged(); } } }
    public string Reason { get => _reason; set => Set(ref _reason, value ?? "", nameof(Reason)); }
    /// <summary>True: the entry should not count at all. False: it should be replaced by the corrected values.</summary>
    public bool RemoveEntry { get => _remove; set { if (Set(ref _remove, value, nameof(RemoveEntry))) OnPropertyChanged(nameof(CorrectValues)); } }
    public bool CorrectValues { get => !_remove; set => RemoveEntry = !value; }
    public PhenomenonDto? SelectedPhenomenon { get => _phen; set => Set(ref _phen, value, nameof(SelectedPhenomenon)); }
    public MachineDto? SelectedMachine { get => _machine; set => Set(ref _machine, value, nameof(SelectedMachine)); }
    public string QuantityText { get => _qty; set => Set(ref _qty, value ?? "", nameof(QuantityText)); }
    public bool ChangeRemarks { get => _changeRemarks; set => Set(ref _changeRemarks, value, nameof(ChangeRemarks)); }
    public string NewRemarks { get => _remarks; set => Set(ref _remarks, value ?? "", nameof(NewRemarks)); }

    public override async Task OnNavigatedToAsync(IDictionary<string, object> args)
    {
        _entry = _original = Arg<EntryDto>(args, "entry");
        _changes = Arg<EntryChanges>(args, EntryChanges.Key);
        if (_entry is null) { ErrorMessage = "Entry not found."; return; }
        Refresh();
        await RunBusyAsync(async () =>   // fresh copy: status may have changed since the list was loaded
        {
            var r = await _api.GetEntryAsync(_entry.ShopId, _entry.Id);
            if (r.IsSuccess) { _entry = r.Value; Refresh(); }
        });
    }

    private void Refresh()
    {
        if (_changes is not null && _entry is not null && _entry != _original) _changes.Updated = _entry;
        foreach (var p in new[] { nameof(Headline), nameof(ShopLine), nameof(WhenLine), nameof(RemarksLine), nameof(EntryNumber), nameof(Badge), nameof(HasBadge), nameof(CanRequest) })
            OnPropertyChanged(p);
        OpenFormCommand.RaiseCanExecuteChanged();
    }

    private Task OpenFormAsync() => RunBusyAsync(async () =>
    {
        var e = _entry!;
        var p = await _api.GetPhenomenaAsync(e.ShopId, e.StageId);
        var m = await _api.GetMachinesAsync(e.ShopId, e.StageId);
        if (!p.IsSuccess || !m.IsSuccess) { ErrorMessage = (p.Error ?? m.Error)!.Message; return; }
        Phenomena.Clear(); foreach (var x in p.Value!) Phenomena.Add(x);
        Machines.Clear(); foreach (var x in m.Value!) Machines.Add(x);
        SelectedPhenomenon = Phenomena.FirstOrDefault(x => x.Id == e.PhenomenonId);
        SelectedMachine = Machines.FirstOrDefault(x => x.Id == e.MachineId);
        QuantityText = e.Quantity.ToString(CultureInfo.InvariantCulture);
        NewRemarks = e.Remarks ?? ""; ChangeRemarks = false; Reason = ""; RemoveEntry = true;
        FormOpen = true;
    });

    /// <summary>Builds the request: only values that differ from the entry are proposed.</summary>
    public CorrectionRequest? BuildRequest(out string? problem)
    {
        problem = null;
        var e = _entry!;
        var reason = Reason.Trim();
        if (reason.Length == 0) { problem = "Give a reason for the correction."; return null; }
        if (RemoveEntry) return new CorrectionRequest(reason);
        int? qty = null;
        if (!int.TryParse(QuantityText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var q) || q < 1 || q > 9999) { problem = "Quantity must be a whole number from 1 to 9999."; return null; }
        if (q != e.Quantity) qty = q;
        int? phen = SelectedPhenomenon is { } sp && sp.Id != e.PhenomenonId ? sp.Id : null;
        int? machine = SelectedMachine is { } sm && sm.Id != e.MachineId ? sm.Id : null;
        string? remarks = ChangeRemarks && (NewRemarks.Trim() != (e.Remarks ?? "")) ? NewRemarks.Trim() : null;
        if (qty is null && phen is null && machine is null && remarks is null) { problem = "Nothing was changed. Change a value, or choose \"Remove this entry\"."; return null; }
        return new CorrectionRequest(reason, machine, phen, qty, remarks);
    }

    public async Task SubmitAsync()
    {
        var req = BuildRequest(out var problem);
        if (req is null) { ErrorMessage = problem; return; }
        await RunBusyAsync(async () =>
        {
            var r = await _api.RequestCorrectionAsync(_entry!.ShopId, _entry.Id, req);
            if (!r.IsSuccess && r.Error!.Code == "correction_pending")
            {
                // A request is already waiting (e.g. an earlier attempt that timed out did reach the server):
                // close the form and show the entry as it is now, with its pending request.
                FormOpen = false;
                var fresh = await _api.GetEntryAsync(_entry.ShopId, _entry.Id);
                _entry = fresh.IsSuccess ? fresh.Value! : _entry with { CorrectionStatus = "Pending" };
                Refresh();
                ErrorMessage = r.Error.Message;
                return;
            }
            if (!r.IsSuccess) { ErrorMessage = r.Error!.Message; return; }
            FormOpen = false;
            _entry = _entry with { CorrectionStatus = "Pending" };
            Refresh();
            await _dialogs.AlertAsync("Request sent", "Your supervisor will review the correction. The entry stays as it is until then.");
        });
    }
}

public sealed record CorrectionItem(CorrectionDto Dto, bool CanDecide, bool CanWithdraw)
{
    public string Title => Dto.Entry is { } e ? $"{e.PhenomenonName} × {e.Quantity}  ({e.ShopCode}, entry #{Dto.EntryId})" : $"Entry #{Dto.EntryId} ({Dto.ShopCode})";
    public string Proposal => Dto.IsReverseOnly ? "Remove this entry" : "Change to: " + string.Join(", ", new[]
    {
        Dto.ProposedPhenomenonName is { } p ? $"phenomenon {p}" : null,
        Dto.ProposedQuantity is int q ? $"quantity {q}" : null,
        Dto.ProposedMachineCode is { } m ? $"machine {m}" : null,
        Dto.ProposedRemarks is { } r ? (r.Length == 0 ? "no remarks" : $"remarks \"{r}\"") : null,
    }.Where(x => x is not null));
    public string ReasonLine => $"Reason: {Dto.Reason}";
    public string Meta => $"{Dto.Status} · requested by {Dto.RequestedByCode} {Dto.RequestedAtUtc.ToLocalTime():dd MMM HH:mm}"
        + (Dto.DecidedByCode is { } d ? $" · {Dto.Status.ToLowerInvariant()} by {d}" : "") + (Dto.DecisionNote is { } n ? $": {n}" : "");
}

/// <summary>Supervisors/administrators: requests to decide. Inspectors: their own requests (withdraw while pending).</summary>
public sealed class CorrectionsViewModel : BaseViewModel
{
    /// <summary>How often Reject asks for a reason before it gives up and shows the error on the page.</summary>
    public const int MaxRejectPrompts = 3;
    private readonly IApiClient _api; private readonly ISession _session; private readonly IDialogs _dialogs;
    private bool _empty; private bool _showDecided;
    public CorrectionsViewModel(IApiClient api, ISession session, IDialogs dialogs)
    {
        (_api, _session, _dialogs) = (api, session, dialogs);
        Title = "Corrections";
        RefreshCommand = new AsyncCommand(() => PullToRefreshAsync(LoadAsync));   // review fix: only a pull sets IsRefreshing
        ApproveCommand = new AsyncCommand<CorrectionItem>(ApproveAsync);
        RejectCommand = new AsyncCommand<CorrectionItem>(RejectAsync);
        WithdrawCommand = new AsyncCommand<CorrectionItem>(WithdrawAsync);
    }
    public ObservableCollection<CorrectionItem> Items { get; } = new();
    public AsyncCommand RefreshCommand { get; }
    public AsyncCommand<CorrectionItem> ApproveCommand { get; }
    public AsyncCommand<CorrectionItem> RejectCommand { get; }
    public AsyncCommand<CorrectionItem> WithdrawCommand { get; }
    public bool IsEmpty { get => _empty; private set => Set(ref _empty, value, nameof(IsEmpty)); }
    public string Heading => _session.IsInspector ? "My correction requests" : "Correction requests";
    public string EmptyText => _showDecided ? "No correction requests." : "No requests are waiting.";
    /// <summary>False: waiting requests only. True: all requests, including decided ones.</summary>
    public bool ShowDecided { get => _showDecided; set { if (Set(ref _showDecided, value, nameof(ShowDecided))) { OnPropertyChanged(nameof(EmptyText)); _ = LoadAsync(); } } }

    public override Task OnAppearingAsync() { OnPropertyChanged(nameof(Heading)); return LoadAsync(); }

    private int _loadSeq;

    public Task LoadAsync() => RunBusyAsync(async () =>
    {
        var seq = Interlocked.Increment(ref _loadSeq);   // overlapping loads (checkbox, pull-to-refresh): only the latest may fill the list
        var r = await _api.GetCorrectionsAsync(_showDecided ? "all" : "Pending");
        if (seq != Volatile.Read(ref _loadSeq)) return;
        if (!r.IsSuccess) { ErrorMessage = r.Error!.Message; return; }
        Items.Clear();
        var decider = _session.IsSupervisor || _session.IsAdministrator;
        foreach (var c in r.Value!) Items.Add(new CorrectionItem(c, decider && c.Status == "Pending", _session.IsInspector && c.Status == "Pending"));
        IsEmpty = Items.Count == 0;
    });

    private async Task ApproveAsync(CorrectionItem item)
    {
        if (!await _dialogs.ConfirmAsync("Approve correction", $"{item.Title}\n{item.Proposal}\n\nThe entry will be reversed" + (item.Dto.IsReverseOnly ? "." : " and a corrected entry saved."), "Approve", "Cancel")) return;
        await Decide(() => _api.ApproveCorrectionAsync(item.Dto.Id, null));
    }

    private async Task RejectAsync(CorrectionItem item)
    {
        // App design round: an empty reason asks again (with an explanation) instead of closing; Cancel stops.
        string? note = null;
        for (var attempt = 0; attempt < MaxRejectPrompts; attempt++)
        {
            note = await _dialogs.PromptAsync("Reject correction",
                attempt == 0 ? "Why is the request rejected? The inspector will see this." : "A reason is required. Why is the request rejected? The inspector will see this.",
                "Reject", "Cancel", "Reason");
            if (note is null) return;
            if (!string.IsNullOrWhiteSpace(note)) break;
        }
        if (string.IsNullOrWhiteSpace(note)) { ErrorMessage = "Give a reason for rejecting the request."; return; }
        await Decide(() => _api.RejectCorrectionAsync(item.Dto.Id, note.Trim()));
    }

    private async Task WithdrawAsync(CorrectionItem item)
    {
        if (!await _dialogs.ConfirmAsync("Withdraw request", "Withdraw this correction request?", "Withdraw", "Keep")) return;
        await Decide(() => _api.WithdrawCorrectionAsync(item.Dto.Id));
    }

    private async Task Decide(Func<Task<ApiResult<CorrectionDto>>> call)
    {
        await RunBusyAsync(async () => { var r = await call(); if (!r.IsSuccess) ErrorMessage = r.Error!.Message; });
        var keep = ErrorMessage;
        await LoadAsync();   // always refresh: someone else may have decided it ("already decided")
        if (keep is not null) ErrorMessage = keep;
    }
}

public sealed record SummaryLine(string Name, string Detail, string Value);

/// <summary>Analysis release: opens a web page (the dashboard's Daily Reconciliation) in the device browser.</summary>
public interface IExternalLinks { Task OpenAsync(Uri uri); }

/// <summary>Feature #4: rejected parts for one production day and shift (supervisors and administrators).</summary>
public sealed class SummaryViewModel : BaseViewModel
{
    private readonly IApiClient _api; private readonly IAppSettings? _settings; private readonly IExternalLinks? _links;
    private DateOnly _day; private DateOnly _today; private Option? _shift; private string _total = "–", _entries = "", _incomplete = "";
    public SummaryViewModel(IApiClient api, IAppSettings? settings = null, IExternalLinks? links = null)
    {
        _api = api; _settings = settings; _links = links; Title = "Shift summary";
        // Analysis release: the plant register for the SAME production day (and shift where the source has it), on request.
        CompareRegisterCommand = new AsyncCommand(CompareRegisterAsync, () => _day != default);
        OpenReconciliationCommand = new AsyncCommand(OpenReconciliationAsync, () => _day != default && _links is not null && _settings is not null);
        // Fifth review: "‹" needs a day to step from (the calendar may not have loaded: offline on first open).
        PreviousDayCommand = new AsyncCommand(() => { if (_day == default) return RefreshAllAsync(); SetDay(_day.AddDays(-1)); return LoadAsync(); }, () => _day != default);
        // App design round (A7): "›" is disabled on today (it used to reload today).
        NextDayCommand = new AsyncCommand(() => { if (_day < _today) SetDay(_day.AddDays(1)); return LoadAsync(); }, () => CanGoNext);
        // Fifth review: a pull re-reads the calendar too, so it recovers from a failed first load and "today" and the
        // current shift move on while the screen stays open.
        RefreshCommand = new AsyncCommand(() => PullToRefreshAsync(RefreshAllAsync));   // review fix: only a pull sets IsRefreshing
    }
    public ObservableCollection<Option> ShiftOptions { get; } = new();
    public ObservableCollection<SummaryLine> Shops { get; } = new();
    public ObservableCollection<SummaryLine> TopPhenomena { get; } = new();
    public ObservableCollection<SummaryLine> TopMachines { get; } = new();
    public AsyncCommand PreviousDayCommand { get; }
    public AsyncCommand NextDayCommand { get; }
    public AsyncCommand RefreshCommand { get; }
    public AsyncCommand CompareRegisterCommand { get; }
    public AsyncCommand OpenReconciliationCommand { get; }

    // ---------------- Analysis release: plant register for this day ----------------
    public ObservableCollection<SummaryLine> RegisterLines { get; } = new();
    private string _registerNote = "Compare with the plant register.", _registerStatus = "";
    public string RegisterNote { get => _registerNote; private set => Set(ref _registerNote, value, nameof(RegisterNote)); }
    /// <summary>"Production day", "No casting", "Awaiting register", "Missing production count" (empty until compared).</summary>
    public string RegisterStatus { get => _registerStatus; private set { if (Set(ref _registerStatus, value, nameof(RegisterStatus))) OnPropertyChanged(nameof(HasRegister)); } }
    public bool HasRegister => _registerStatus.Length > 0;
    private int _registerSeq;

    /// <summary>The dashboard link for this day and shift: #view=recon&amp;date=…&amp;shift=….</summary>
    public static Uri ReconciliationUrl(string baseUrl, DateOnly day, string? shift)
    {
        var b = baseUrl.TrimEnd('/');
        var frag = "view=recon&date=" + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(shift) ? "" : "&shift=" + Uri.EscapeDataString(shift));
        return new Uri(b + "/dashboard/#" + frag);
    }
    private string? ShiftCode => _shift?.Id is int i && i < _shiftCodes.Count ? _shiftCodes[i] : null;

    /// <summary>Another day or shift: the earlier comparison (and its note) is not kept under it.</summary>
    private void ResetRegister() { Interlocked.Increment(ref _registerSeq); RegisterLines.Clear(); RegisterStatus = ""; RegisterNote = "Compare with the plant register."; }

    private async Task OpenReconciliationAsync()
    {
        if (_links is null || _settings is null || _day == default) return;
        try { await _links.OpenAsync(ReconciliationUrl(_settings.BaseUrl, _day, ShiftCode)); }
        catch (Exception ex) when (ex is not OperationCanceledException) { ErrorMessage = "The browser could not be opened. Open Daily Reconciliation on the dashboard."; }
    }

    private async Task CompareRegisterAsync()
    {
        if (_day == default) return;
        var (day, code) = (_day, ShiftCode);
        var seq = Interlocked.Increment(ref _registerSeq);
        RegisterLines.Clear(); RegisterStatus = ""; RegisterNote = "Reading the plant register…";
        var r = await _api.GetReconciliationAsync(day, code);
        if (seq != Volatile.Read(ref _registerSeq) || day != _day || code != ShiftCode) return;   // the day or shift changed meanwhile
        if (!r.IsSuccess) { RegisterNote = r.Error!.Message; return; }
        var d = r.Value!;
        static string N(decimal? v, bool rate) => v is null ? "–" : rate ? (v.Value * 100).ToString("0.00", CultureInfo.CurrentCulture) + "%" : v.Value.ToString("N0", CultureInfo.CurrentCulture);
        foreach (var x in d.Rows)
            RegisterLines.Add(new SummaryLine(x.Measure, x.Status + (x.Difference is decimal diff && diff != 0 ? $" ({(x.IsRate ? (diff * 100).ToString("+0.00;-0.00", CultureInfo.CurrentCulture) + " pts" : diff.ToString("+#,0;-#,0", CultureInfo.CurrentCulture))})" : ""),
                $"{N(x.Register, x.IsRate)} / {N(x.Calculated, x.IsRate)}"));
        // Astra, PR #13: say how many measures matched, differed or could not be compared ("No differences" only when all matched).
        var differs = d.Rows.Count(x => x.Status == "Differs"); var matched = d.Rows.Count(x => x.Status == "Matched");
        var other = d.Rows.Count - differs - matched;
        RegisterStatus = d.DayLabel;
        // Minimal text: counts first; the register is daily, so a shift view says so in a few words.
        RegisterNote = (differs == 0 && other == 0 ? "All measures match." : $"{matched} match · {differs} differ · {other} not compared.")
            + $" Register / calculated, data to {d.Header.DataThrough.ToString("d MMM", CultureInfo.CurrentCulture)}." + (string.IsNullOrEmpty(code) ? "" : " The register is daily (no shift detail).");
    }

    /// <summary>The day shown is before today: "›" can move on.</summary>
    public bool CanGoNext => _day != default && _day < _today;

    private void SetDay(DateOnly day)
    {
        if (_day != day) ResetRegister();
        _day = day;
        CompareRegisterCommand?.RaiseCanExecuteChanged(); OpenReconciliationCommand?.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(DayText));
        OnPropertyChanged(nameof(CanGoNext));
        NextDayCommand.RaiseCanExecuteChanged();
        PreviousDayCommand.RaiseCanExecuteChanged();
    }

    /// <summary>Size of the top lists asked for; a list this long may be cut (its heading then says "Top 5").</summary>
    public const int TopCount = 5;
    public string TopPhenomenaHeading => TopPhenomena.Count >= TopCount ? $"Top {TopCount} phenomena" : "Phenomena";
    public string TopMachinesHeading => TopMachines.Count >= TopCount ? $"Top {TopCount} machines" : "Machines";
    public bool HasTopNote => TopPhenomena.Count >= TopCount || TopMachines.Count >= TopCount;
    public string TopNote => $"Top {TopCount} lists show only the {TopCount} largest; others are not listed.";
    public bool HasShops => Shops.Count > 0;
    public bool HasTopPhenomena => TopPhenomena.Count > 0;
    public bool HasTopMachines => TopMachines.Count > 0;

    /// <summary>"1 entry", "12 entries".</summary>
    public static string Entries(int n) => n == 1 ? "1 entry" : $"{n.ToString("N0", CultureInfo.CurrentCulture)} entries";

    public string DayText => _day == default ? "" : _day.ToString("ddd dd MMM yyyy", CultureInfo.CurrentCulture) + (_day == _today ? " (today)" : "");
    public string TotalText { get => _total; private set => Set(ref _total, value, nameof(TotalText)); }
    public string EntriesText { get => _entries; private set => Set(ref _entries, value, nameof(EntriesText)); }
    public string IncompleteNotice { get => _incomplete; private set { if (Set(ref _incomplete, value, nameof(IncompleteNotice))) OnPropertyChanged(nameof(IsIncomplete)); } }
    public bool IsIncomplete => _incomplete.Length > 0;
    public Option? SelectedShift { get => _shift; set { if (Set(ref _shift, value, nameof(SelectedShift))) { ResetRegister(); if (_day != default) _ = LoadAsync(); } } }

    public override Task OnAppearingAsync() => RefreshAllAsync();

    /// <summary>Calendar (today, shifts, current shift), then the numbers. Used on appearing and by pull-to-refresh.</summary>
    public async Task RefreshAllAsync()
    {
        // The calendar is re-read every time: "today" moves on at the start of the first shift.
        var wasToday = _day != default && _day == _today;
        var shiftWasCurrent = _shift is not null && _shift.Id is int si && si < _shiftCodes.Count && _shiftCodes[si] == _currentShift;
        string? calendarError = null;
        await RunBusyAsync(async () =>
        {
            var c = await _api.GetCalendarAsync();
            if (!c.IsSuccess) { ErrorMessage = calendarError = c.Error!.Message; return; }
            var firstTime = _day == default;
            _today = c.Value!.ProductionDate;
            if (firstTime || _day > _today || wasToday)
            {
                if (_day != _today) ResetRegister();   // Fable check (r4): a register comparison of the old day never stays under the new one
                _day = _today;                          // "today" stays today when the production day moves on
            }
            var previousCurrent = _currentShift;
            _currentShift = c.Value.CurrentShift;
            SetDay(_day);   // "today" may have moved on: "›" may be enabled again
            _shiftCodes = c.Value.Shifts.Select(s => s.ShiftCode).ToList();
            var labels = c.Value.Shifts.Select((s, i) => $"{s.ShiftName} (from {s.StartTime})").ToList();
            if (firstTime || !ShiftOptions.Skip(1).Select(o => o.Name).SequenceEqual(labels))   // full review #12: shifts were edited
            {
                ShiftOptions.Clear(); ShiftOptions.Add(new Option(null, "All shifts"));
                for (var i = 0; i < c.Value.Shifts.Count; i++) ShiftOptions.Add(new Option(i, $"{c.Value.Shifts[i].ShiftName} (from {c.Value.Shifts[i].StartTime})"));
                var current = _shiftCodes.IndexOf(c.Value.CurrentShift);   // by code, not by display name
                _shift = current >= 0 ? ShiftOptions[current + 1] : ShiftOptions[0];
                OnPropertyChanged(nameof(SelectedShift));
            }
            else if (wasToday && shiftWasCurrent && previousCurrent != _currentShift)   // "today" and its current shift: keep following (Fable: never on a past day)
            {
                var current = _shiftCodes.IndexOf(_currentShift);
                if (current >= 0) { _shift = ShiftOptions[current + 1]; OnPropertyChanged(nameof(SelectedShift)); }
            }
        });
        await LoadAsync();
        // Fable review: a failed calendar read must stay on screen even when the numbers load ("today" may be stale).
        if (calendarError is not null && ErrorMessage is null) ErrorMessage = calendarError + " The day and shift shown may be out of date; pull down to try again.";
    }

    private int _loadSeq;

    private List<string> _shiftCodes = new();
    private string? _currentShift;

    /// <summary>Day and shift the numbers on screen belong to (null: nothing shown).</summary>
    private (DateOnly Day, string? Shift)? _shown;

    public Task LoadAsync() => _day == default ? Task.CompletedTask : RunBusyAsync(async () =>   // no calendar yet: nothing to ask for
    {
        OnPropertyChanged(nameof(DayText));
        var day = _day;
        var code = _shift?.Id is int i && i < _shiftCodes.Count ? _shiftCodes[i] : null;
        // Another day or shift: the old numbers must not stay under the new heading while it loads, or if the load fails.
        if (_shown != (day, code)) ClearResults();
        var seq = Interlocked.Increment(ref _loadSeq);
        var r = await _api.GetTotalsAsync(day, day, code, top: 5);
        if (seq != Volatile.Read(ref _loadSeq)) return;   // a later tap (day or shift) started another load: its result wins
        if (!r.IsSuccess) { ErrorMessage = r.Error!.Message; return; }
        var d = r.Value!;
        _shown = (day, code);
        TotalText = d.Total.Quantity.ToString("N0", CultureInfo.CurrentCulture);
        EntriesText = $"{(d.Total.Quantity == 1 ? "rejected part" : "rejected parts")} in {Entries(d.Total.Entries)}";
        IncompleteNotice = d.UnavailableShops.Count == 0 ? "" : $"Incomplete: {string.Join(", ", d.UnavailableShops)} could not be read right now.";
        // Plant rule (30 Nov 2026): machine-setting rejections count in CR (the casting shop), not in machining; the line says so.
        Fill(Shops, d.Shops.Select(s => new SummaryLine(s.ShopName,
            Entries(s.Entries) + (s.SettingMovedIn > 0 ? $" · incl. {s.SettingMovedIn:N0} machine setting" : s.SettingMovedOut > 0 ? $" · {s.SettingMovedOut:N0} machine setting counted in CR" : ""),
            s.Quantity.ToString("N0", CultureInfo.CurrentCulture))));
        Fill(TopPhenomena, d.TopPhenomena.Select(p => new SummaryLine(p.PhenomenonName, p.ShopCode, p.Quantity.ToString("N0", CultureInfo.CurrentCulture))));
        Fill(TopMachines, d.TopMachines.Select(m => new SummaryLine(m.MachineCode, $"{m.MachineName} · {m.ShopCode}", m.Quantity.ToString("N0", CultureInfo.CurrentCulture))));
        ListsChanged();
    });

    private void ListsChanged()
    {
        foreach (var p in new[] { nameof(TopPhenomenaHeading), nameof(TopMachinesHeading), nameof(HasTopNote), nameof(HasShops), nameof(HasTopPhenomena), nameof(HasTopMachines) })
            OnPropertyChanged(p);
    }

    private void ClearResults()
    {
        _shown = null;
        TotalText = "–"; EntriesText = ""; IncompleteNotice = "";
        Shops.Clear(); TopPhenomena.Clear(); TopMachines.Clear();
        ListsChanged();
    }

    private static void Fill(ObservableCollection<SummaryLine> target, IEnumerable<SummaryLine> items) { target.Clear(); foreach (var x in items) target.Add(x); }
}

/// <summary>Feature #8: scan a machine label and go straight to the entry form (or the stage list when a shop has several stages).</summary>
public sealed class ScanViewModel : BaseViewModel
{
    /// <summary>After coming back from the screen a scan opened, the same label is ignored this long (it is usually still in front of the camera).</summary>
    public static readonly TimeSpan RescanPause = TimeSpan.FromSeconds(3);
    private readonly IApiClient _api; private readonly INavigator _nav; private readonly TimeProvider _time;
    private int _handling;
    private string? _lastOpened;          // the scanned text that last opened a screen
    private DateTimeOffset _ignoreUntil;  // ... ignored until then, unless another code is seen first
    private string _hint = "Point the camera at the QR label on the machine.";
    public ScanViewModel(IApiClient api, INavigator nav, TimeProvider? time = null) { (_api, _nav) = (api, nav); _time = time ?? TimeProvider.System; Title = "Scan machine"; }
    public string Hint { get => _hint; private set => Set(ref _hint, value, nameof(Hint)); }
    public bool IsScanning => _handling == 0;

    public override Task OnAppearingAsync()
    {
        if (_lastOpened is not null) _ignoreUntil = _time.GetUtcNow() + RescanPause;   // review fix: Back must not reopen the same machine at once
        Interlocked.Exchange(ref _handling, 0); OnPropertyChanged(nameof(IsScanning)); ErrorMessage = null; return Task.CompletedTask;
    }

    /// <summary>Called by the camera view for every detected code; only the first one is handled until the page reappears.</summary>
    public async Task OnScannedAsync(string text)
    {
        if (_lastOpened is not null)
        {
            if (text == _lastOpened && _time.GetUtcNow() < _ignoreUntil) return;
            _lastOpened = null;   // another code, or the pause is over
        }
        if (Interlocked.CompareExchange(ref _handling, 1, 0) != 0) return;
        OnPropertyChanged(nameof(IsScanning));
        var navigated = false;
        try
        {
        await RunBusyAsync(async () =>
        {
            var r = await _api.LookupMachineAsync(text);
            if (!r.IsSuccess) { ErrorMessage = r.Error!.Message; Hint = "Try again, or go back and choose the machine from the list."; return; }
            var x = r.Value!;
            if (x.Stages.Count == 1)
            { await _nav.GoToAsync(Routes.Entry, new Dictionary<string, object> { ["shop"] = x.Shop, ["stage"] = x.Stages[0], ["machine"] = x.Machine }); navigated = true; }
            else if (x.Stages.Count > 1)
            { await _nav.GoToAsync(Routes.Stages, new Dictionary<string, object> { ["shop"] = x.Shop, ["machine"] = x.Machine }); navigated = true; }   // the stage screen keeps the scanned machine
            else ErrorMessage = "No inspection stage is configured for this shop.";
        });
        }
        finally
        {
            if (navigated) _lastOpened = text;
            // Full review #11: whatever happened (error, exception swallowed by RunBusyAsync), scanning resumes unless we left the page.
            if (!navigated) { await Task.Delay(1500); Interlocked.Exchange(ref _handling, 0); OnPropertyChanged(nameof(IsScanning)); }
        }
    }
}
