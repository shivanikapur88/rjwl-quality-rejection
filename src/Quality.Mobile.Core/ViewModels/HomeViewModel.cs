// Recovered by decompiling the supplied Quality.Mobile.Core.dll (Debug build, 23 Oct 2026); the original source was not in the package.
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;

namespace Quality.Mobile.Core.ViewModels;

public sealed class HomeViewModel : BaseViewModel
{
	private readonly IApiClient _api;

	private readonly INavigator _nav;

	private readonly ISession _session;

	private readonly EntryDraftStore? _drafts;

	/// <summary>Fable review: unsettled saves and kept entries of the signed-in inspector on this server. Without this, a save
	/// that never reached the server is only offered again on its own machine, and nobody is told.</summary>
	public string? UnsettledNotice
	{
		get
		{
			if (_drafts is null || _session.User?.UserId is not int me || !_session.IsInspector) return null;
			var (saves, kept) = _drafts.UnsettledFor(me);
			if (saves == 0 && kept == 0) return null;
			var parts = new List<string>();
			if (saves > 0) parts.Add(saves == 1 ? "1 save on this phone has had no answer from the server" : $"{saves} saves on this phone have had no answer from the server");
			if (kept > 0) parts.Add(kept == 1 ? "1 entry was kept unsent" : $"{kept} entries were kept unsent");
			return string.Join("; ", parts) + ". Open the machine it was for to finish it (no duplicate is created).";
		}
	}

	public bool HasUnsettled => UnsettledNotice is not null;

	/// <summary>Redesign: the saved entries on this phone could not be read, so Home cannot say whether any are waiting. Never
	/// shown as an empty queue.</summary>
	public bool CheckFailed => _drafts is not null && _session.IsInspector && !_drafts.TryRead();
	public string CheckFailedText => "Could not check the saves kept on this phone. Nothing is sent until they can be read; restart the app, and if this stays, contact the administrator.";

	private string? _ownerNotice;
	/// <summary>Redesign: outcomes kept for this inspector only (e.g. a save confirmed after a hand-over).</summary>
	public string? OwnerNotice { get => _ownerNotice; private set { if (Set(ref _ownerNotice, value, nameof(OwnerNotice))) OnPropertyChanged(nameof(HasOwnerNotice)); } }
	public bool HasOwnerNotice => !string.IsNullOrEmpty(_ownerNotice);

	public ObservableCollection<ShopDto> Shops { get; } = new ObservableCollection<ShopDto>();

	public string Welcome => ((object)_session.User == null) ? "" : (_session.User.DisplayName + " (" + _session.User.EmployeeCode + ")");

	public string RoleText
	{
		get
		{
			string text = _session.User?.Role;
			if (1 == 0)
			{
			}
			string result = text switch
			{
				"QualityInspector" => "Quality Inspector", 
				"Administrator" => "Administrator", 
				"Supervisor" => "Supervisor", 
				null => "", 
				_ => UserRoles.Label(text), 
			};
			if (1 == 0)
			{
			}
			return result;
		}
	}

	public bool CanRecord => _session.IsInspector;

	public bool IsAdmin => _session.IsAdministrator;

	/// <summary>Round 2: supervisors and administrators see the shift summary and decide correction requests.</summary>
	public bool CanReview => _session.IsSupervisor || _session.IsAdministrator;

	public string CorrectionsButtonText => _session.IsInspector ? "My correction requests" : "Correction requests";

	public AsyncCommand ScanCommand { get; private set; } = null!;

	public AsyncCommand SummaryCommand { get; private set; } = null!;

	public AsyncCommand CorrectionsCommand { get; private set; } = null!;

	public string EntriesButtonText => _session.IsInspector ? "My entries" : "View entries";

	public AsyncCommand<ShopDto> SelectShopCommand { get; }

	public AsyncCommand MyEntriesCommand { get; }

	public AsyncCommand AdminCommand { get; }

	public AsyncCommand AdminMachinesCommand { get; }

	public AsyncCommand AdminUsersCommand { get; }

	public AsyncCommand SettingsCommand { get; }

	public AsyncCommand RefreshCommand { get; }

	private readonly IDialogs? _dialogs;

	/// <summary>Astra fourteenth recheck: the owner can resolve each save kept on this phone from Home, also when its machine was
	/// deactivated or its defect retired (the form for that machine can then no longer be opened or finished).</summary>
	public AsyncCommand ResolveCommand { get; }

	public HomeViewModel(IApiClient api, INavigator nav, ISession session, EntryDraftStore? drafts = null, IDialogs? dialogs = null)
	{
		_drafts = drafts; _dialogs = dialogs;
		ResolveCommand = new AsyncCommand(ResolveAsync);
		_api = api;
		_nav = nav;
		_session = session;
		Title = "Home";
		SelectShopCommand = new AsyncCommand<ShopDto>(SelectShopAsync);
		MyEntriesCommand = new AsyncCommand(() => _nav.GoToAsync("myentries"));
		AdminCommand = new AsyncCommand(() => _nav.GoToAsync("admin"));
		AdminMachinesCommand = new AsyncCommand(() => _nav.GoToAsync("adminmachines"));
		AdminUsersCommand = new AsyncCommand(() => _nav.GoToAsync("adminusers"));
		SettingsCommand = new AsyncCommand(() => _nav.GoToAsync("settings"));
		RefreshCommand = new AsyncCommand(LoadAsync);
		ScanCommand = new AsyncCommand(() => _nav.GoToAsync(Routes.Scan));
		SummaryCommand = new AsyncCommand(() => _nav.GoToAsync(Routes.Summary));
		CorrectionsCommand = new AsyncCommand(() => _nav.GoToAsync(Routes.Corrections));
	}

	/// <summary>Each of the signed-in inspector's saves on this server, one at a time: a save the server has is settled (and kept
	/// as a receipt); a save the server does not have can be discarded by its owner; a kept entry can be discarded. Nothing is
	/// sent from here, and every answer is bound to the sign-in that asked.
	/// Astra fifteenth recheck: also bound to THIS Home visit (leaving Home ends it; a late answer changes nothing); a save recorded
	/// with other details and a save from an older version (server not recorded) each have an owner-controlled ending here, since
	/// their machine may no longer be opened; a discarded save that may still arrive stays watched (see EntryDraftStore.Abandon).</summary>
	public async Task ResolveAsync()
	{
		if (_drafts is null || _dialogs is null || _session.User is not { } signIn || !_session.IsInspector) return;
		var me = signIn.UserId; var server = _drafts.CurrentServer(); var visit = Bind(sameVisit: true);
		bool Still() => visit() && _drafts.CurrentServer() == server;
		Guid? asking = null;
		async Task<bool?> Ask(string title, string message, string accept, string cancel)
		{
			if (!Still()) return null;
			AskingAbout = asking;
			var answer = await _dialogs.ConfirmAsync(title, message, accept, cancel);
			return Still() ? answer : null;
		}
		foreach (var p in _drafts.AllPending.Where((p) => p.UserId == me && !_drafts.IsInFlight(p.SubmissionId)
			&& (p.Server == server || (p.Server == EntryDraftStore.UnknownOrigin && !(p.DeclinedServers?.Contains(server) ?? false)))).ToList())
		{
			var what = $"{EntryDraftStore.PostedQuantity(p.QuantityText)} × defect {p.PhenomenonId}{(string.IsNullOrWhiteSpace(p.Remarks) ? "" : ", \"" + p.Remarks.Trim() + "\"")}, saved {p.SentAt.ToLocalTime():dd MMM HH:mm}";
			var legacy = p.Server == EntryDraftStore.UnknownOrigin; asking = p.SubmissionId;
			var found = await _api.FindEntryBySubmissionAsync(p.ShopId, p.SubmissionId);
			if (!Still()) return;
			if (!_drafts.IsPending(p.SubmissionId) || _drafts.IsInFlight(p.SubmissionId)) continue;   // settled or resent meanwhile
			// A submission id is unique: an entry found under it on this server means the save was made here.
			if (legacy && found.IsSuccess && !_drafts.ClaimOrigin(p.SubmissionId, server)) { await _dialogs.AlertAsync("Cannot check now", "Your answer could not be stored on the phone yet. Try again."); return; }
			if (found.IsSuccess && EntryDraftStore.HashOf(found.Value!) == EntryDraftStore.Hash(p))
			{
				_drafts.SettleStored(p, found.Value!, receipt: true, server);
				if (!Still()) return;
				await _dialogs.AlertAsync("Already recorded", $"Your save ({what}) is recorded as entry #{found.Value!.Id}. Nothing else is needed.");
			}
			else if (found.IsSuccess)
			{
				// The server holds OTHER details under this save's id, so these details were never stored under it.
				var drop = await Ask("Recorded with other details",
					$"The server holds entry #{found.Value!.Id} under this save with other details, so your save ({what}) was not stored. If its machine is still in use, open it to send your details as a new entry. Discard your details here?",
					"Discard", "Keep");
				if (drop is null) return;
				if (drop == true) _drafts.SettleStored(p, found.Value!, receipt: false, server);
			}
			else if (found.Error!.Code == "entry_not_found")
			{
				var drop = legacy
					? await Ask("Not found on this server",
						$"This save ({what}) was kept by an earlier version of the app, which did not record its server. This server has no entry from it. Discard it, or keep it?",
						"Discard", "Keep")
					: await Ask("Not found yet",
						$"The server has no entry from this save ({what}) right now. Its answer was lost, so it may still arrive. If its machine is still in use, open it to send the save (no duplicate is created). If you discard it, an entry with the same details is checked against it for 14 days before it is sent.",
						"Discard", "Keep");
				if (drop is null) return;
				if (drop == true) _drafts.Abandon(p.SubmissionId);
				else if (legacy)
				{
					// Astra sixteenth recheck: "keep" is either "it belongs to another server" (no longer counted or asked about here) or
					// "not sure" (it stays counted here, undecided).
					var elsewhere = await Ask("Which server?", $"Was this save ({what}) made on another server?", "Another server", "Not sure");
					if (elsewhere is null) return;
					if (elsewhere == true) _drafts.DeclineOrigin(p.SubmissionId, server);
				}
			}
			else { await _dialogs.AlertAsync("Cannot check now", found.Error.Message); return; }
			if (!Still()) return;
		}
		foreach (var d in _drafts.AllDrafts.Where((d) => d.UserId == me && d.Server == server).ToList())
		{
			asking = d.SubmissionId;
			var drop = await Ask("Kept entry", $"An entry kept on this phone ({d.Machine.MachineCode}: {EntryDraftStore.PostedQuantity(d.QuantityText)}{(string.IsNullOrWhiteSpace(d.Remarks) ? "" : ", \"" + d.Remarks.Trim() + "\"")}) was never sent. Open its machine to send it, or discard it here.", "Discard", "Keep");
			if (drop is null) return;
			if (drop == true) _drafts.DiscardKept(d);
		}
		OnPropertyChanged(nameof(UnsettledNotice)); OnPropertyChanged(nameof(HasUnsettled));
	}

	/// <summary>The save or kept entry Home's current question is about (diagnostics and the simulator).</summary>
	public Guid? AskingAbout { get; private set; }

	/// <summary>Astra tenth recheck: late answers (stage list, shop list) act only for the Home visit and sign-in that asked.</summary>
	private int _visit;
	private bool _shown = true;
	private object? _noticeOwner;
	private int _shopLoads;
	public override void OnDisappearing() { _shown = false; _visit++; }
	private Func<bool> Bind(bool sameVisit)
	{
		var visit = _visit; var signIn = _session.User;
		return () => signIn is not null && ReferenceEquals(_session.User, signIn) && (!sameVisit || (visit == _visit && _shown));
	}

	public override async Task OnAppearingAsync()
	{
		_shown = true; _visit++;
		// A notice belongs to the inspector it was shown to: it is cleared whenever another sign-in is current.
		if (!ReferenceEquals(_noticeOwner, _session.User)) { OwnerNotice = null; _noticeOwner = _session.User; }
		if (_session.User is not null && !_session.IsAuthenticated)
		{
			// Review fix: the token ran out while the app was open (no request has failed yet). Without this, Home shows a
			// name but no role and no buttons; the expiry path returns to sign-in (and keeps nothing of the old session).
			_session.NotifyExpired();
			return;
		}
		OnPropertyChanged("Welcome");
		OnPropertyChanged("RoleText");
		OnPropertyChanged("CanRecord");
		OnPropertyChanged("IsAdmin");
		OnPropertyChanged("EntriesButtonText");
		OnPropertyChanged(nameof(CanReview));
		OnPropertyChanged(nameof(CorrectionsButtonText));
		OnPropertyChanged(nameof(UnsettledNotice));
		OnPropertyChanged(nameof(HasUnsettled));
		OnPropertyChanged(nameof(CheckFailed));
		if (_drafts is not null && _session.User?.UserId is int me && _session.IsInspector)
		{
			var mine = _drafts.TakeNotices(me);
			if (mine.Count > 0) OwnerNotice = string.Join("\n", mine.Select(n => n.Text));
		}
		if (CanRecord)
		{
			await LoadAsync();
		}
	}

	private Task SelectShopAsync(ShopDto shop)
	{
		return RunBusyAsync(async () =>
		{
			var still = Bind(sameVisit: true);
			ApiResult<List<StageDto>> r = await _api.GetStagesAsync(shop.Id);
			if (!still()) return;   // Home was left or another inspector signed in: no navigation for them
			if (!r.IsSuccess)
			{
				ErrorMessage = r.Error.Message;
			}
			else
			{
				List<StageDto> stages = r.Value;
				if (stages.Count == 0)
				{
					ErrorMessage = "No inspection stage is configured for this shop. Contact your administrator.";
				}
				else if (stages.Count == 1)
				{
					await _nav.GoToAsync("machines", new Dictionary<string, object>
					{
						["shop"] = shop,
						["stage"] = stages[0]
					});
				}
				else
				{
					await _nav.GoToAsync("stages", new Dictionary<string, object> { ["shop"] = shop });
				}
			}
		});
	}

	public Task LoadAsync()
	{
		return RunBusyAsync(async () =>
		{
			var still = Bind(sameVisit: false); var mine = ++_shopLoads;
			ApiResult<List<ShopDto>> r = await _api.GetShopsAsync();
			// Astra eleventh recheck: only the newest list is applied (an older answer never replaces a newer one), and never another
			// inspector's.
			if (!still() || mine != _shopLoads) return;
			if (!r.IsSuccess)
			{
				ErrorMessage = r.Error.Message;
			}
			else
			{
				Shops.Clear();
				foreach (ShopDto s in r.Value)
				{
					Shops.Add(s);
				}
				if (Shops.Count == 0)
				{
					ErrorMessage = "No shops are assigned to your account. Contact your administrator.";
				}
			}
		});
	}
}
