// Recovered by decompiling the supplied Quality.Mobile.Core.dll (Debug build, 23 Oct 2026); the original source was not in the package.
using System.Collections.Generic;
using System.Threading.Tasks;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;

namespace Quality.Mobile.Core.ViewModels;

public sealed class ConfirmationViewModel : BaseViewModel
{
	private readonly INavigator _nav;

	private EntryDto? _entry;

	public AsyncCommand RecordAnotherCommand { get; }

	public AsyncCommand HomeCommand { get; }

	public string Headline { get; private set; } = "";

	public string EntryNumber => ((object)_entry == null) ? "" : $"Entry #{_entry.Id}";

	private string? _shopName;

	/// <summary>App design round: the shop's name (passed by the entry form); its code when the name is not known.</summary>
	public string Shop => !string.IsNullOrWhiteSpace(_shopName) ? _shopName : (_entry?.ShopCode ?? "");

	public string Stage => _entry?.StageName ?? "";

	public string Machine => ((object)_entry == null) ? "" : (_entry.MachineCode + " – " + _entry.MachineName);

	public string Phenomenon => _entry?.PhenomenonName ?? "";

	public string Quantity => ((object)_entry == null) ? "" : _entry.Quantity.ToString();

	public string Inspector => _entry?.InspectorEmployeeCode ?? "";

	/// <summary>Round 2 (#2): production day and shift the entry was booked to.</summary>
	public string ShiftText => _entry?.ProductionDate is DateOnly d && _entry.ShiftCode is { } s ? $"Shift {s}, production day {d:dd MMM yyyy}" : "";

	public string SavedAt => ((object)_entry == null) ? "" : _entry.ServerCreatedAtUtc.ToLocalTime().ToString("dd MMM yyyy HH:mm:ss");

	public string? Remarks => _entry?.Remarks;

	public bool HasRemarks => !string.IsNullOrWhiteSpace(_entry?.Remarks);

	private readonly ISession? _session;
	private readonly EntryDraftStore? _drafts;
	private object? _signIn; private string? _server; private System.Guid? _submissionId; private bool _acknowledge;

	public ConfirmationViewModel(INavigator nav) : this(nav, null, null) { }

	public ConfirmationViewModel(INavigator nav, ISession? session, EntryDraftStore? drafts)
	{
		_nav = nav; _session = session; _drafts = drafts;
		Title = "Entry saved";
		// Astra fourteenth recheck: an obsolete page (the sign-in changed while it was on screen) acknowledges nothing and returns to
		// Home rather than to another inspector's form.
		RecordAnotherCommand = new AsyncCommand(() => { var bound = Bound; Acknowledge(); return bound ? _nav.GoBackAsync() : _nav.GoToAsync("//home"); });
		HomeCommand = new AsyncCommand(() => { Acknowledge(); return _nav.GoToAsync("//home"); });
		// Astra fifteenth recheck: subscribed only while the page is shown (OnNavigatedTo / OnAppearing to OnDisappearing), so a
		// dismissed page is not kept alive by the app-wide session; a page shown again checks its binding at once.
	}

	private bool _subscribed;
	private void Subscribe() { if (_session is null || _subscribed) return; _session.Changed += OnSessionChanged; _subscribed = true; }
	private void Unsubscribe() { if (_session is null || !_subscribed) return; _session.Changed -= OnSessionChanged; _subscribed = false; }

	public override void OnDisappearing() { Unsubscribe(); base.OnDisappearing(); }

	/// <summary>Astra fourteenth recheck: a confirmation already on screen hides the entry the moment another sign-in (or none) is
	/// current, not only at its next appearance.</summary>
	private void OnSessionChanged() { if (_entry is not null && !Bound) Hide(); }

	/// <summary>Astra thirteenth recheck: the page belongs to the sign-in and server that saved the entry. For anyone else (a hand-over
	/// while the page was opening) it shows nothing of the entry.</summary>
	private bool Bound => _signIn is null || (_session is not null && ReferenceEquals(_session.User, _signIn) && (_server is null || _drafts is null || _drafts.CurrentServer() == _server));

	/// <summary>The inspector who saved the entry has seen this page and moves on: an ordinary receipt is no longer needed (a later
	/// identical entry is a new wheel). Receipts that protect an uncertain or contested save stay.</summary>
	private void Acknowledge()
	{
		if (_acknowledge && Bound && _entry is not null && _submissionId is System.Guid id) _drafts?.AcknowledgeReceipt(id);
		_acknowledge = false;
	}

	public override Task OnAppearingAsync()
	{
		Subscribe();
		if (!Bound) Hide();
		return base.OnAppearingAsync();
	}

	private void Hide()
	{
		_entry = null; _shopName = null; _acknowledge = false;
		Headline = "This confirmation belongs to another sign-in. Your entries are listed under My entries.";
		foreach (var name in new[] { "Headline", "EntryNumber", "Shop", "Stage", "Machine", "Phenomenon", "Quantity", "Inspector", "SavedAt", "Remarks", "ShiftText", "HasRemarks" })
			OnPropertyChanged(name);
	}

	public override Task OnNavigatedToAsync(IDictionary<string, object> args)
	{
		_signIn = args.TryGetValue("signIn", out var si) ? si : null;
		_server = BaseViewModel.Arg<string>(args, "server");
		_submissionId = args.TryGetValue("submissionId", out var sid) && sid is System.Guid g ? g : null;
		_acknowledge = args.TryGetValue("acknowledge", out var ack) && ack is bool b && b;
		Subscribe();
		if (!Bound) { Hide(); return Task.CompletedTask; }
		_entry = BaseViewModel.Arg<EntryDto>(args, "entry");
		_shopName = BaseViewModel.Arg<string>(args, "shopName");
		bool flag = args.TryGetValue("already", out object value) && value is bool && (bool)value;
		Headline = (flag ? "Already saved earlier – no duplicate created. If you were recording a new rejection, tap Record another." : "Rejection entry saved");
		string[] array = new string[]
		{
			"Headline", "EntryNumber", "Shop", "Stage", "Machine", "Phenomenon", "Quantity", "Inspector", "SavedAt", "Remarks", "ShiftText",
			"HasRemarks"
		};
		foreach (string name in array)
		{
			OnPropertyChanged(name);
		}
		return Task.CompletedTask;
	}
}
