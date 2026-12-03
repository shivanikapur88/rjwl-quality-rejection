// Recovered by decompiling the supplied Quality.Mobile.Core.dll (Debug build, 23 Oct 2026); the original source was not in the package.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;

namespace Quality.Mobile.Core.ViewModels;

public sealed class EntryFormViewModel : BaseViewModel
{
	public const int MaxRemarks = 500;

	private readonly IApiClient _api;

	private readonly INavigator _nav;

	private readonly ISession _session;

	private readonly EntryDraftStore _drafts;

	private readonly IDialogs _dialogs;

	private EntryDraft? _resume;

	private PendingSubmission? _resumePending;
	/// <summary>The last id this form saw stored, and the details it was stored with.</summary>
	private Guid? _settledId;
	private string? _settledHash;

	private bool _visible = true;   // Fable review: an answer arriving after the inspector left the form must not navigate   // fifth review: an unknown-outcome save of this selection, shown again

	/// <summary>The draft already put back: Shell can apply the same query again (e.g. coming back to this page), and it must not be restored twice.</summary>
	private EntryDraft? _restored;

	private ShopDto? _shop;

	private StageDto? _stage;

	private MachineDto? _machine;

	private List<PhenomenonDto> _all = new List<PhenomenonDto>();

	private PhenomenonDto? _selected;

	private string _remarks = "";

	private string _search = "";

	private string _qty = "1";

	private bool _submitting;

	private bool _submittedOk;

	/// <summary>Review fix: the last save may have reached the server (timeout, lost response). Until an outcome is
	/// confirmed, Clear keeps the submission id, so re-entering and saving cannot create a duplicate.</summary>
	private bool _outcomeUnknown;

	private bool _loadFailed;

	/// <summary>App design round: the remarks box is shown (tapped "Add remarks", or remarks were already entered).</summary>
	private bool _remarksOpen;

	// ---------- Redesign (Track 1) ----------
	/// <summary>The inspector and server this form was opened for. Shown again under another inspector or server, the form
	/// clears itself and looks for that inspector's own saves (nothing of the first inspector is shown or sent).</summary>
	private int? _openedUser;
	private string? _openedServer;
	/// <summary>The sign-in (object) the form is bound to now.</summary>
	private object? _openedSignIn;
	/// <summary>Astra tenth recheck: the form was rebound to a new inspector while the previous inspector's save is still on its way.
	/// Read-only (and showing nothing of that save) until it ends.</summary>
	private bool _foreignSave;
	/// <summary>An earlier save of this machine is being checked: the fields are read-only so typing cannot race recovery.</summary>
	private int _recovering;   // Astra tenth recheck: a count, so only the check that locked the form can unlock it
	/// <summary>Changes made by the form itself (showing a save, clearing) pass the read-only gate.</summary>
	private int _internal;
	/// <summary>Simulator: the form still belongs to the sign-in (or server) it was opened for, but another one is current now
	/// (a save of the previous inspector is still on its way). Read-only until that save ends and the form is rebound.</summary>
	private bool OwnerChanged => _openedUser is not null && _session.User is not null && (_session.User.UserId != _openedUser || _drafts.CurrentServer() != _openedServer);
	public bool IsRecovering => _recovering > 0 || OwnerChanged || _foreignSave;
	public bool CanEdit => _recovering == 0 && !OwnerChanged && !_foreignSave;
	public string? RecoveryText => _recovering > 0 ? "Checking an earlier save on this machine…"
		: OwnerChanged || _foreignSave ? "Finishing the previous inspector's save. You can enter rejections when it ends." : null;
	private void SetRecovering(bool on)
	{
		_recovering = Math.Max(0, _recovering + (on ? 1 : -1)); RaiseGate();
	}
	private void RaiseGate() { OnPropertyChanged(nameof(IsRecovering)); OnPropertyChanged(nameof(CanEdit)); OnPropertyChanged(nameof(RecoveryText)); }
	private bool Gated => (_recovering > 0 || OwnerChanged || _foreignSave) && _internal == 0;
	private void Internally(Action change) { _internal++; try { change(); } finally { _internal--; } }

	public static int MaxQuantity => 9999;

	public Guid SubmissionId { get; private set; } = Guid.NewGuid();

	public ObservableCollection<PhenomenonDto> Phenomena { get; } = new ObservableCollection<PhenomenonDto>();

	public AsyncCommand SubmitCommand { get; }

	public AsyncCommand ResetCommand { get; }

	public AsyncCommand DiscardRestoredCommand { get; }

	public AsyncCommand IncreaseCommand { get; }

	public AsyncCommand DecreaseCommand { get; }

	/// <summary>Review fix: loads the phenomena list again after it failed to load (a kept draft is restored then).</summary>
	public AsyncCommand RetryCommand { get; }

	public AsyncCommand StartNewCommand { get; }

	/// <summary>The phenomena list failed to load: the "Try again" button is shown.</summary>
	public bool CanRetryLoad
	{
		get
		{
			return _loadFailed;
		}
		private set
		{
			Set(ref _loadFailed, value, "CanRetryLoad");
		}
	}

	public string QuantityText
	{
		get
		{
			return _qty;
		}
		set
		{
			if (Gated) { OnPropertyChanged("QuantityText"); return; }   // redesign: read-only while an earlier save is checked
			if (Set(ref _qty, value ?? "", "QuantityText"))
			{
				UserEdited();
				OnPropertyChanged("HasQuantityError");
				OnPropertyChanged("SummaryText");
				OnPropertyChanged(nameof(CanDiscardRestored));
				OnPropertyChanged("CanSubmit");
				SubmitCommand.RaiseCanExecuteChanged();
			}
		}
	}

	public int? ParsedQuantity
	{
		get
		{
			int result;
			return (int.TryParse(_qty.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out result) && result >= 1 && result <= MaxQuantity) ? new int?(result) : ((int?)null);
		}
	}

	public bool HasQuantityError => !ParsedQuantity.HasValue;

	public string QuantityHint => $"Enter a whole number from 1 to {MaxQuantity}";

	public string ShopText => _shop?.ShopName ?? "";

	public string StageText => _stage?.StageName ?? "";

	public string MachineText => ((object)_machine == null) ? "" : (_machine.MachineCode + " – " + _machine.MachineName);

	/// <summary>App design round (A1): the one-line context header, e.g. "GDC Shop › GDC-02 – Die casting press 2".
	/// The stage is left out when it is named like the shop (every shop has one stage today).</summary>
	public string ContextText
	{
		get
		{
			var parts = new List<string>();
			if (_shop is not null) parts.Add(_shop.ShopName);
			if (_stage is not null && !string.Equals(_stage.StageName, _shop?.ShopName, StringComparison.OrdinalIgnoreCase)) parts.Add(_stage.StageName);
			if (_machine is not null) parts.Add(MachineText);
			return string.Join(" › ", parts);
		}
	}

	/// <summary>App design round (A1): goes back to the phenomenon list (quantity and remarks are kept).</summary>
	public AsyncCommand ChangePhenomenonCommand { get; }

	/// <summary>App design round (A1): opens the remarks box.</summary>
	public AsyncCommand AddRemarksCommand { get; }

	/// <summary>The remarks box is visible: opened with "Add remarks", or there are remarks (e.g. a restored entry).</summary>
	public bool IsRemarksOpen => _remarksOpen || Remarks.Length > 0;

	public bool CanAddRemarks => !IsRemarksOpen;

	/// <summary>Something was entered that "Clear" would throw away (it asks first).</summary>
	public bool HasFormData => _selected is not null || Remarks.Length > 0 || _qty.Trim() != "1";

	/// <summary>The form shows exactly <paramref name="p"/>'s details (compared as the server compares them).</summary>
	/// <summary>Astra eleventh recheck (simulator): once the inspector edits the form away from an unsettled save that CERTAINLY never
	/// reached the server (refused, not lost), the form is no longer that save: it takes a fresh id at once, the earlier save stays
	/// pending under its own id, and the same details typed again later are asked about instead of being merged into it. A save that
	/// MAY have reached the server (lost answer, still on its way) keeps the id on the form, so retyping it after Clear replays it
	/// (the common path after a timeout); a genuinely new wheel there is entered with "Start a new rejection".</summary>
	private void UserEdited()
	{
		if (_internal > 0) return;
		RotateIfEditedAway();
	}

	/// <summary>Also when the attempt ENDS (certainly not stored) after the inspector edited the form while it was on its way
	/// (simulator seed 513): the form then no longer shows that save and must not carry its id.</summary>
	private void RotateIfEditedAway(bool attemptEnded = false)
	{
		var p = _drafts.AllPending.FirstOrDefault(x => x.SubmissionId == SubmissionId);
		if (p is null)
		{
			// Simulator seed 1188: the form shows a RESTORED Save-pressed entry (not yet recorded for sending). Edited away from it, the
			// form is no longer that entry: it takes a fresh id; the kept entry stays under its own id, and equal details typed again
			// are asked about at Save.
			// Simulator seed 36 (S20): the same for a Save-pressed entry kept under the form's id by the form ITSELF (its Save was
			// interrupted, e.g. by leaving for Home), not only for a restored one.
			if (_drafts.AllDrafts.LastOrDefault(d => d.Pressed && d.SubmissionId == SubmissionId) is { } rc
				&& !(_selected?.Id == rc.PhenomenonId && EntryDraftStore.PostedQuantity(QuantityText) == EntryDraftStore.PostedQuantity(rc.QuantityText) && EntryDraftStore.PostedRemarks(Remarks) == EntryDraftStore.PostedRemarks(rc.Remarks)))
			{
				LeaveRestored();
				SubmissionId = Guid.NewGuid(); _outcomeUnknown = false; OnPropertyChanged("SubmissionId"); OnPropertyChanged(nameof(CanStartNew));
				return;
			}
			// Astra sixteenth recheck: the form's id is a save its owner DISCARDED from Home (watched, possibly delivered). An unchanged
			// retry keeps the id (a delayed commit is replayed); edited away from it, the form is no longer that save: a fresh id, and
			// equal details typed again are asked about through the watch.
			if (_drafts.WatchedSave(SubmissionId) is { } watched && !SameDetails(watched))
			{
				LeaveRestored();
				SubmissionId = Guid.NewGuid(); _outcomeUnknown = false; OnPropertyChanged("SubmissionId"); OnPropertyChanged(nameof(CanStartNew));
				return;
			}
			// Simulator seed 2022 (S21): the form's id is STORED on the server (settled elsewhere, e.g. found recorded from Home). Edited away
			// from the stored details, the form is no longer that entry: it takes a fresh id, so equal details typed again later meet the
			// receipt and are asked about instead of being replayed into the stored row.
			if (!_drafts.IsInFlight(SubmissionId) && _drafts.StoredDetails(SubmissionId) is { } stored && _session.User?.UserId is int su
				&& _shop is not null && _stage is not null && _machine is not null
				&& stored != EntryDraftStore.Hash(new PendingSubmission(su, _shop.Id, _stage.Id, _machine.Id, SubmissionId, _selected?.Id, QuantityText, Remarks ?? "")))
			{
				LeaveRestored();
				SubmissionId = Guid.NewGuid(); _outcomeUnknown = false; OnPropertyChanged("SubmissionId"); OnPropertyChanged(nameof(CanStartNew));
			}
			return;
		}
		// Astra twelfth recheck: an edit made while the save is on its way is remembered, even if the inspector then types the same
		// details again before the answer arrives (equal details are not the same wheel). A definite "not stored" then gives the
		// form a fresh id; an uncertain outcome keeps the id (a retry must reuse it).
		if (_drafts.IsInFlight(p.SubmissionId)) { if (!SameDetails(p)) _divergedId = p.SubmissionId; return; }
		if (p.MaybeDelivered) return;
		if (SameDetails(p) && !(attemptEnded && _divergedId == p.SubmissionId)) return;
		_divergedId = null;
		SubmissionId = Guid.NewGuid(); _outcomeUnknown = false; OnPropertyChanged("SubmissionId"); OnPropertyChanged(nameof(CanStartNew));
	}
	private Guid? _divergedId;

	/// <summary>Simulator seed 483 (S22): the form was edited away from the entry it restored and took a fresh id; it is no longer that
	/// entry. Clearing it later (Clear, Start a new rejection) must not discard the restored entry because equal details were typed
	/// again: that kept entry is another confirmed rejection and stays under its own id.</summary>
	private void LeaveRestored() { if (_restored is { } r && r.SubmissionId == SubmissionId) { _restored = null; OnPropertyChanged(nameof(CanDiscardRestored)); } }

	/// <summary>Astra thirteenth recheck: when the form is handed over (or rebound) while it no longer represents the save on its way
	/// (the inspector edited away from it during the attempt, even if back to equal details), what it shows is kept as its OWN entry
	/// under a fresh id: the owner is asked about the earlier save when saving it, so two wheels never merge into one id.</summary>
	private Guid KeptIdOnHandOver()
	{
		if (_divergedId != SubmissionId) return SubmissionId;
		_divergedId = null;
		return Guid.NewGuid();
	}

	/// <summary>Astra eleventh recheck: the form takes a fresh id, and the Save-pressed copy of THESE details moves with it (an explicit
	/// link; a copy of other details under the old id is another entry and stays where it is).</summary>
	private void RotateId(PendingSubmission shown)
	{
		var old = SubmissionId; SubmissionId = Guid.NewGuid(); _outcomeUnknown = false; OnPropertyChanged("SubmissionId");
		_drafts.MoveKeptCopy(old, SubmissionId, EntryDraftStore.Hash(shown with { SubmissionId = old }));
	}

	private bool SameDetails(PendingSubmission p) => _selected?.Id == p.PhenomenonId
		&& EntryDraftStore.PostedQuantity(QuantityText) == EntryDraftStore.PostedQuantity(p.QuantityText)
		&& EntryDraftStore.PostedRemarks(Remarks) == EntryDraftStore.PostedRemarks(p.Remarks);

	public string SearchText
	{
		get
		{
			return _search;
		}
		set
		{
			if (Gated) { OnPropertyChanged("SearchText"); return; }   // Astra eleventh recheck: read-only while an earlier save is checked
			if (Set(ref _search, value, "SearchText"))
			{
				ApplyFilter();
			}
		}
	}

	public string Remarks
	{
		get
		{
			return _remarks;
		}
		set
		{
			if (Gated) { OnPropertyChanged("Remarks"); return; }
			if (Set(ref _remarks, value ?? "", "Remarks"))
			{
				UserEdited();
				OnPropertyChanged("RemarksCounter");
				OnPropertyChanged(nameof(IsRemarksOpen));
				OnPropertyChanged(nameof(CanAddRemarks));
				OnPropertyChanged("CanSubmit");
				SubmitCommand.RaiseCanExecuteChanged();
			}
		}
	}

	public string RemarksCounter => $"{Remarks.Length}/{500}";

	public PhenomenonDto? SelectedPhenomenon
	{
		get
		{
			return _selected;
		}
		set
		{
			if (Gated) { OnPropertyChanged("SelectedPhenomenon"); return; }
			if (Set(ref _selected, value, "SelectedPhenomenon"))
			{
				UserEdited();
				OnPropertyChanged("SummaryText");
				OnPropertyChanged(nameof(CanDiscardRestored));
				OnPropertyChanged("HasSelection");
				OnPropertyChanged(nameof(IsChoosingPhenomenon));
				OnPropertyChanged("CanSubmit");
				SubmitCommand.RaiseCanExecuteChanged();
			}
		}
	}

	public bool HasSelection => (object)_selected != null;

	/// <summary>App design round (A1): no phenomenon chosen yet, so the search and the list fill the screen.</summary>
	public bool IsChoosingPhenomenon => _selected is null;

	public string SummaryText => ((object)_selected == null) ? "Select a rejection phenomenon above" : (_selected.PhenomenonName + "  ×  " + (ParsedQuantity?.ToString() ?? "?"));

	protected override void OnBusyChanged()
	{
		OnPropertyChanged("CanSubmit");
		SubmitCommand?.RaiseCanExecuteChanged();
	}

	public bool CanSubmit => !_submitting && !IsBusy && (object)_selected != null && ParsedQuantity.HasValue && Remarks.Length <= 500;

	public EntryFormViewModel(IApiClient api, INavigator nav, ISession session, EntryDraftStore drafts, IDialogs dialogs)
	{
		_dialogs = dialogs;
		_api = api;
		_nav = nav;
		_session = session;
		_drafts = drafts;
		Title = "Rejection entry";
		SubmitCommand = new AsyncCommand(SubmitAsync, () => CanSubmit);
		ResetCommand = new AsyncCommand(ClearAsync);   // app design round: asks first when something was entered
		DiscardRestoredCommand = new AsyncCommand(DiscardRestoredAsync);
		ChangePhenomenonCommand = new AsyncCommand(() =>
		{
			SelectedPhenomenon = null;
			return Task.CompletedTask;
		});
		AddRemarksCommand = new AsyncCommand(() =>
		{
			SetRemarksOpen(true);
			return Task.CompletedTask;
		});
		IncreaseCommand = new AsyncCommand(() =>
		{
			Adjust(1);
			return Task.CompletedTask;
		});
		DecreaseCommand = new AsyncCommand(() =>
		{
			Adjust(-1);
			return Task.CompletedTask;
		});
		RetryCommand = new AsyncCommand(LoadPhenomenaAsync);
		StartNewCommand = new AsyncCommand(StartNewAsync);
	}

	private void SetRemarksOpen(bool open)
	{
		_remarksOpen = open;
		OnPropertyChanged(nameof(IsRemarksOpen));
		OnPropertyChanged(nameof(CanAddRemarks));
	}

	/// <summary>"Clear": empties the form, after a confirmation when it holds anything worth keeping.</summary>
	public async Task ClearAsync()
	{
		if (_submitting)
		{
			return;   // Fable review: not while a save is on its way (its id must survive for the retry)
		}
		var op = _opSeq; var signIn = _session.User;
		if (HasFormData && !await _dialogs.ConfirmAsync("Clear this entry?", "The selected phenomenon, quantity and remarks will be removed.", "Clear", "Keep"))
		{
			return;
		}
		if (op != _opSeq || !ReferenceEquals(_session.User, signIn) || _submitting) return;   // Fable review: not after a hand-over
		Reset();
	}

	private void Adjust(int delta)
	{
		QuantityText = Math.Clamp((ParsedQuantity ?? 1) + delta, 1, MaxQuantity).ToString(CultureInfo.InvariantCulture);
	}

	public override async Task OnNavigatedToAsync(IDictionary<string, object> args)
	{
		// Astra eleventh recheck: a form that is reused (Shell applies a new query to it, in either order with its appearance) first
		// lets go of what it showed: typing is kept as its own inspector's entry for its own machine and server, the fields are
		// cleared, and a save still on its way keeps the form read-only. Only then is the new inspector or machine bound.
		var nextMachine = BaseViewModel.Arg<MachineDto>(args, "machine");
		if (_openedUser is not null && _shop is not null && _stage is not null && _machine is not null
			&& (_session.User?.UserId != _openedUser || _drafts.CurrentServer() != _openedServer || nextMachine?.Id != _machine.Id))
		{
			if (HasFormData && _openedUser is int prev && _openedServer is { } prevServer)
				_drafts.Save(new EntryDraft(prev, _shop, _stage, _machine, _selected?.Id, QuantityText, Remarks ?? "", KeptIdOnHandOver(), prevServer, Interrupted: true));
			if (_submitting) _foreignSave = true;
			_opSeq++; _resume = null; _resumePending = null; _restored = null; _outcomeUnknown = false;
			Internally(() => { SelectedPhenomenon = null; QuantityText = "1"; Remarks = ""; SetRemarksOpen(false); });
			SubmissionId = Guid.NewGuid(); OnPropertyChanged("SubmissionId"); ErrorMessage = null; Notice = null; RaiseGate();
		}
		var nextShop = BaseViewModel.Arg<ShopDto>(args, "shop"); var nextStage = BaseViewModel.Arg<StageDto>(args, "stage");
		if (nextShop?.Id != _shop?.Id || nextStage?.Id != _stage?.Id || _catalogServer != _drafts.CurrentServer())
		{
			// Astra thirteenth recheck: the previous stage's defects are never selectable under the new stage's heading, even if the
			// new list fails to load (Save stays disabled until it does).
			_all = new List<PhenomenonDto>(); Phenomena.Clear(); Internally(() => SelectedPhenomenon = null); _catalogServer = null;
		}
		_shop = nextShop;
		_stage = nextStage;
		_machine = BaseViewModel.Arg<MachineDto>(args, "machine");
		_openedUser = _session.User?.UserId; _openedServer = _drafts.CurrentServer(); _openedSignIn = _session.User;
		EntryDraft? draft = BaseViewModel.Arg<EntryDraft>(args, "draft");
		int? userId = _session.User?.UserId;
		if (draft is null && userId is int du && _shop is not null && _stage is not null && _machine is not null
			&& _drafts.Peek(du, _shop.Id, _stage.Id, _machine.Id) is { } kept)
		{
			draft = kept;   // review fix: a draft not yet restored (e.g. its first phenomena load failed and the form was left) is still resumed
		}
		_resume = (draft is not null && !Equals(draft, _restored)) ? draft : null;
		if (_resume is null && userId is int pu && _shop is not null && _stage is not null && _machine is not null
			&& _drafts.PendingEntry(pu, _shop.Id, _stage.Id, _machine.Id) is { } pending && pending.SubmissionId != SubmissionId)
		{
			// Review fix: an earlier save of this form (this user, shop, stage and machine) may have reached the server.
			// Fifth review: its details are put back on the form with a notice (once the phenomena are loaded).
			// Fable review: its id is NOT adopted here. Only ReconcileAsync puts it on the form, in the branches that show the
			// earlier save; until then (or if that is interrupted) the form keeps its own fresh id, and Save asks about the
			// earlier save before sending anything.
			_resumePending = pending;
			_drafts.Contest(pending.SubmissionId);
		}
		OnPropertyChanged("ShopText");
		OnPropertyChanged("StageText");
		OnPropertyChanged("MachineText");
		OnPropertyChanged(nameof(ContextText));
		if ((object)_shop == null || (object)_stage == null || (object)_machine == null)
		{
			ErrorMessage = "Selection incomplete. Go back and choose shop, stage and machine.";
		}
		else
		{
			// Astra eleventh recheck: when an earlier save or a kept entry is already known, the form is read-only from the start (a
			// slow phenomenon list must not let typing in before the check or restore puts the earlier details back).
			var known = _resumePending is not null || _resume is not null;
			if (known) SetRecovering(true);
			try { await LoadPhenomenaAsync(); }   // restores the draft once the phenomena are loaded
			finally { if (known) SetRecovering(false); }
		}
	}

	/// <summary>
	/// Astra review: settles a save whose answer was lost by ASKING the server whether its submission id was recorded, instead
	/// of guessing (a time limit could duplicate; an endless memory could swallow a new rejection).
	/// Recorded: the form starts empty for a new rejection and says which entry was saved. Not recorded: its details are shown
	/// again with the same id (sending it cannot duplicate). Server unreachable: details and id are kept, nothing is guessed.
	/// </summary>
	private async Task ReconcileAsync(PendingSubmission pend)
	{
		// Redesign: the whole opening check is bound to this visit, sign-in and server. A result that arrives after any of them
		// changed is not shown and changes nothing on the form; the check runs again when the right inspector is back.
		_drafts.Contest(pend.SubmissionId);
		var visitOp = _opSeq; var visitSignIn = _session.User; var visitServer = _drafts.CurrentServer();
		bool VisitValid() => visitOp == _opSeq && _visible && visitSignIn is not null && ReferenceEquals(_session.User, visitSignIn) && _drafts.CurrentServer() == visitServer;
		SetRecovering(true);
		try { await ReconcileCoreAsync(pend, VisitValid, visitServer); }
		finally { SetRecovering(false); }
	}

	private async Task ReconcileCoreAsync(PendingSubmission pend, Func<bool> visitValid, string visitServer)
	{
		var sentAt = pend.SentAt.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture);
		ApiResult<EntryDto> found = _shop is null
			? ApiResult<EntryDto>.Fail(new ApiError(ApiErrorKind.Network, "no_shop", ""))
			: await _api.FindEntryBySubmissionAsync(_shop.Id, pend.SubmissionId);
		// Durable, whoever is signed in now; filed under the server the lookup was SENT to (Astra tenth recheck). Astra eleventh
		// recheck: the entry found settles this save only if it holds the details and owner the phone confirmed. Another entry under
		// that id (a payload mismatch earlier) means these details were never stored: they move to a new id, kept and sendable.
		var match = found.IsSuccess && EntryDraftStore.HashOf(found.Value!) == EntryDraftStore.Hash(pend);
		var rekeyed = false;
		if (found.IsSuccess && match) _drafts.SettleStored(pend, found.Value!, receipt: true, visitServer);
		else if (found.IsSuccess)
		{
			var nid = Guid.NewGuid();
			if (_drafts.SettleAndRekey(pend, nid)) { pend = pend with { SubmissionId = nid, MaybeDelivered = false }; rekeyed = true; }
		}
		if (!visitValid())
		{
			// Not shown. Astra tenth recheck: if the same inspector is looking at this form again (only the visit changed), the check
			// is started again for the visit on screen (it locks the form itself); otherwise it waits for the owner's next visit.
			if (OwnedNow(pend))
			{
				if (_visible && ReferenceEquals(_session.User, _openedSignIn) && !_submitting && _drafts.IsPending(pend.SubmissionId)) { _ = ReconcileAsync(pend); return; }
				_resumePending = pend;
			}
			return;
		}
		// Astra fifth recheck: a receipt is handled FIRST (no origin claim is needed for a save the server already has).
		if (pend.Server == EntryDraftStore.UnknownOrigin && !match)
		{
			// Astra second recheck: saved by an older version without its server. Recorded HERE: it is this server's. Otherwise the
			// inspector confirms the origin; only a stored confirmation lets it be sent here.
			var here = _drafts.CurrentServer();
			var op = _opSeq; var signIn = _session.User;
			var origin = await AskOriginAsync(sentAt, "", here,
				() => op == _opSeq && _visible && signIn is not null && ReferenceEquals(_session.User, signIn) && _drafts.CurrentServer() == here);
			if (origin is null) return;   // the form was left, or the sign-in or server changed: nothing is settled here
			if (origin == OriginAnswer.Cancel)
			{
				// Astra seventh recheck: nothing decided. The earlier save stays as it is; Save asks again before sending anything.
				_outcomeUnknown = false;
				SubmissionId = Guid.NewGuid();   // the form never carries the unconfirmed save's id
				OnPropertyChanged("SubmissionId");
				Notice = "An earlier save from before the app update is unsettled for this machine. You are asked about it again when you tap Save entry.";
				OnPropertyChanged(nameof(CanStartNew));
				return;
			}
			if (origin == OriginAnswer.OtherServer)
			{
				_drafts.DeclineOrigin(pend.SubmissionId, here);   // Astra sixth recheck: not asked again on this server
				_outcomeUnknown = false;
				SubmissionId = Guid.NewGuid();
				OnPropertyChanged("SubmissionId");
				Notice = "The earlier save from before the update is kept for its own server and was not used here.";
				OnPropertyChanged(nameof(CanStartNew));
				return;
			}
			if (!_drafts.ClaimOrigin(pend.SubmissionId, here))
			{
				// Astra fifth recheck: the confirmation could not be written. The ORIGINAL id and details stay on the form; Save
				// writes the save (with this server) before sending, or refuses again: never a fresh id for the same rejection.
				ShowPending(pend);
				SubmissionId = pend.SubmissionId; _outcomeUnknown = true;
				OnPropertyChanged("SubmissionId");
				Notice = "Your answer could not be stored on the phone yet. The earlier save is shown again with its own id: tap Save entry to try again (no duplicate).";
				OnPropertyChanged(nameof(CanStartNew));
				return;
			}
		}
		if (match)
		{
			_outcomeUnknown = false;
			SubmissionId = Guid.NewGuid();
			OnPropertyChanged("SubmissionId");
			var e = found.Value!;
			Notice = $"Your save at {sentAt} was recorded as entry #{e.Id} ({e.PhenomenonName} × {e.Quantity}). The form is ready for a new rejection.";
		}
		else if (found.IsSuccess && !rekeyed)
		{
			// The new id could not be written: nothing is settled and nothing is shown as stored.
			Notice = $"Your save at {sentAt} does not match the entry the server holds under its id, and the phone could not store it under a new id yet. It is kept; open this machine again to finish it.";
		}
		else if (rekeyed && !(HasFormData && !SameDetails(pend)))
		{
			ShowPending(pend);
			SubmissionId = pend.SubmissionId; _outcomeUnknown = false; OnPropertyChanged("SubmissionId");
			Notice = $"Your save at {sentAt} was not stored (the server holds a different entry under its id). Its details are kept under a new id: tap Save entry to send them.";
		}
		else if (HasFormData && !SameDetails(pend))
		{
			// Astra tenth recheck: never replace what the inspector typed with the earlier save. The form keeps its own id;
			// Save asks about the earlier save before anything is sent.
			Notice = $"Your save at {sentAt} is not settled yet. It is kept on this phone; you are asked about it when you tap Save entry.";
		}
		else if (found.Error!.Code == "entry_not_found")
		{
			ShowPending(pend);   // same id: it was not stored, so sending it now stores it exactly once
			SubmissionId = pend.SubmissionId; _outcomeUnknown = true; OnPropertyChanged("SubmissionId");
			Notice = $"Your save at {sentAt} is not recorded (yet: it may still be on its way). Its details are shown again: tap Save entry to send it; this cannot create a duplicate.";
		}
		else
		{
			ShowPending(pend);
			SubmissionId = pend.SubmissionId; _outcomeUnknown = true; OnPropertyChanged("SubmissionId");
			Notice = $"Your save at {sentAt} has had no answer (it may still be on its way), and the server cannot be asked right now. Its details are shown again: tap Save entry to finish it (no duplicate is created). For a different rejection, tap Start a new rejection.";
		}
		OnPropertyChanged(nameof(CanStartNew));
	}

	private void ShowPending(PendingSubmission pend) => Internally(() => ShowPendingCore(pend));
	private void ShowPendingCore(PendingSubmission pend)
	{
		SelectedPhenomenon = pend.PhenomenonId is int pid ? _all.FirstOrDefault(p => p.Id == pid) : null;
		QuantityText = pend.QuantityText;
		Remarks = pend.Remarks;
		SetRemarksOpen(!string.IsNullOrEmpty(pend.Remarks));
	}

	private string? _notice;
	/// <summary>Neutral information above the form (not an error), e.g. how an earlier save was settled.</summary>
	public string? Notice { get => _notice; private set { if (Set(ref _notice, value, nameof(Notice))) OnPropertyChanged(nameof(HasNotice)); } }
	public bool HasNotice => !string.IsNullOrEmpty(_notice);

	/// <summary>An earlier save on this machine is unsettled: the inspector can say this is a DIFFERENT rejection.</summary>
	public bool CanStartNew => _outcomeUnknown && !_submitting;

	/// <summary>Astra fourteenth recheck: a restored kept entry whose defect is no longer offered can be discarded without choosing a
	/// substitute defect (which would change its fingerprint). Shown outside the details panel, which needs a selection.</summary>
	public bool CanDiscardRestored => _restored is { } rc && rc.SubmissionId == SubmissionId && _selected is null && !_all.Any(p => p.Id == rc.PhenomenonId) && rc.PhenomenonId is not null;

	public async Task DiscardRestoredAsync()
	{
		if (_restored is not { } rc || !CanDiscardRestored) return;
		var signIn = _session.User; var op = _opSeq;
		if (!await _dialogs.ConfirmAsync("Discard this kept entry?", $"The kept entry ({rc.QuantityText} × defect no longer offered{(string.IsNullOrWhiteSpace(rc.Remarks) ? "" : ", \"" + rc.Remarks + "\"")}) was never sent. Discard it?", "Discard", "Keep")) return;
		if (op != _opSeq || !ReferenceEquals(_session.User, signIn) || !ReferenceEquals(_restored, rc)) return;
		_drafts.DiscardKept(rc);
		_restored = null; Reset(); OnPropertyChanged(nameof(CanDiscardRestored));
	}

	/// <summary>Astra review: the explicit way to record a genuinely new rejection while an earlier save is unsettled.</summary>
	public async Task StartNewAsync()
	{
		if (!_outcomeUnknown || _submitting) return;
		var op = _opSeq; var signIn = _session.User; var server = _drafts.CurrentServer(); var asked = SubmissionId;
		if (!await _dialogs.ConfirmAsync("Start a new rejection?",
			"Your earlier save on this machine stays on this phone and is finished later (it is never sent twice). Only continue if this is a DIFFERENT rejection; otherwise tap Save entry.",
			"New rejection", "Cancel"))
			return;
		// Fable review: acted on only for the same visit, sign-in, server and save that was asked about.
		if (op != _opSeq || !_visible || signIn is null || !ReferenceEquals(_session.User, signIn) || _drafts.CurrentServer() != server
			|| SubmissionId != asked || !_outcomeUnknown || _submitting)
			return;
		// Astra tenth recheck: the earlier confirmed save is NOT let go (it may never have reached the server). The new rejection
		// gets a fresh id; the earlier save stays pending, is listed on Home, and is asked about before this form sends anything.
		_outcomeUnknown = false;
		Reset();   // new id, empty form
		Notice = "The earlier save is kept on this phone and finished later. Enter the new rejection.";
		OnPropertyChanged(nameof(CanStartNew));
	}

	/// <summary>Puts back an entry that was being saved when the session expired, keeping its submission id.</summary>
	private void Restore(EntryDraft d)
	{
		// Astra eleventh recheck (simulator): a kept entry is never put back OVER what the inspector has typed in the meantime (for
		// example while the phenomenon list was failing). Equal details would silently merge a genuinely new rejection into the kept
		// one; other details would be lost. The kept entry stays on the phone and comes back once this form is saved or cleared.
		if (HasFormData && SubmissionId != d.SubmissionId)
		{
			Notice = "An entry kept for you on this machine is still on the phone. It is shown again after this entry is saved or cleared.";
			return;
		}
		Internally(() => RestoreCore(d));
	}
	private void RestoreCore(EntryDraft d)
	{
		var freshId = false;
		if (_drafts.WasAnswered(d.SubmissionId))
		{
			// Astra tenth recheck: the server stored this id WITH THESE DETAILS: the copy is obsolete (Fable review). Stored with
			// other details: this copy is a different entry and is shown under a fresh id.
			if (!_drafts.StoredWithOtherDetails(d)) { _resume = null; _drafts.Remove(d); return; }
			freshId = true;
		}
		_resume = null;
		_restored = d;
		// Astra tenth recheck (simulator): the kept copy STAYS on the phone while it is on screen (a restart must not lose it). It is
		// removed when it is recorded for sending, settled by the server, or cleared by the inspector.
		SelectedPhenomenon = d.PhenomenonId is int pid ? _all.FirstOrDefault(p => p.Id == pid) : null;
		QuantityText = d.QuantityText;
		Remarks = d.Remarks;
		SubmissionId = freshId ? Guid.NewGuid() : d.SubmissionId;
		// Astra eleventh recheck (simulator): restored under a fresh id, the kept record moves with it, so it is never restored again
		// (and sent a second time) under its old id.
		if (freshId)
		{
			_drafts.MoveKeptCopy(d.SubmissionId, SubmissionId, EntryDraftStore.Hash(new PendingSubmission(d.UserId, d.Shop.Id, d.Stage.Id, d.Machine.Id, d.SubmissionId, d.PhenomenonId, d.QuantityText, d.Remarks)));
			_restored = d with { SubmissionId = SubmissionId };
		}
		_outcomeUnknown = !freshId && _drafts.IsPending(d.SubmissionId);   // Clear keeps a pending id
		OnPropertyChanged("SubmissionId");
		ErrorMessage = d.Interrupted
			? "This entry was not sent: the form was left, or the sign-in or server changed, while it was being checked. Check the details and tap Save entry."
			: "Your session expired while this entry was being saved. Check the details and tap Save again - it will not create a duplicate.";
		if (d.PhenomenonId is int gone && !_all.Any(p => p.Id == gone))
			ErrorMessage += " Its defect is no longer offered: choose the defect again, or tap Discard this kept entry.";
		OnPropertyChanged(nameof(CanDiscardRestored));
	}

	public override async Task OnAppearingAsync()
	{
		_visible = true;
		if (_submittedOk)
		{
			_submittedOk = false;
			Reset();
		}
		if (_submitting && OwnerChanged && RebindIfOwnerChanged())
		{
			// Astra tenth recheck: the previous inspector's details are cleared from the screen at once; the form stays read-only
			// until that save ends (it is bound to its own payload and cannot change this form).
			_foreignSave = true;
		}
		if (_submitting) RaiseGate();
		if (_submitting || _shop is null || _stage is null || _machine is null) return;
		var user = _session.User?.UserId;
		RebindIfOwnerChanged(); RaiseGate();
		if (_all.Count == 0) return;   // the phenomena load restores or checks once it is done
		if (_resume is { } d) { if (d.UserId == user) Restore(d); }
		else if (_resumePending is { } pend) { _resumePending = null; if (OwnedNow(pend)) await ReconcileAsync(pend); }
	}

	private int _listSeq;
	/// <summary>Astra fourteenth recheck: the server the defect list on screen came from. Ids are per deployment: a list from server A
	/// is never offered (or sent) on server B, even when shop, stage and machine have the same numbers there.</summary>
	private string? _catalogServer;
	public Task LoadPhenomenaAsync()
	{
		if (_shop is null || _stage is null)
		{
			return Task.CompletedTask;
		}
		// Astra twelfth recheck: each list request is bound to its server, shop and stage, and only the LATEST request's answer (or
		// error) is applied: a slow answer for an earlier binding of this form (another inspector's query, another stage) never
		// replaces the current catalogue. A reused form starts a new request when it is bound again, which supersedes the old one.
		// (The catalogue does not depend on the inspector, so a hand-over on the same machine keeps using the list it has.)
		var mine = ++_listSeq; var shop = _shop; var stage = _stage; var server = _drafts.CurrentServer();
		bool Current() => mine == _listSeq && ReferenceEquals(_shop, shop) && ReferenceEquals(_stage, stage) && _drafts.CurrentServer() == server;
		return RunBusyAsync(async () =>
		{
			CanRetryLoad = true;   // stays set if the call fails or throws
			ApiResult<List<PhenomenonDto>> r = await _api.GetPhenomenaAsync(shop.Id, stage.Id);
			if (!Current()) return;
			if (r.IsSuccess) _catalogServer = server;
			if (!r.IsSuccess)
			{
				ErrorMessage = r.Error.Message;
			}
			else
			{
				CanRetryLoad = false;
				_all = r.Value;
				ApplyFilter();
				if (_all.Count == 0)
				{
					ErrorMessage = "No active rejection phenomena are configured for this stage. Contact your administrator.";
				}
				else if ((object)_resume != null)
				{
					// Only now: if loading failed, the error stays on screen and the draft is kept for the next attempt.
					// Redesign: and only for its owner on a visible form; a hidden form never consumes someone's kept entry.
					if (_visible && _resume.UserId == _session.User?.UserId) Restore(_resume);
				}
				else if (_resumePending is { } pend)
				{
					_resumePending = null;
					if (OwnedNow(pend)) await ReconcileAsync(pend);
				}
			}
		});
	}

	private void ApplyFilter()
	{
		string q = (_search ?? "").Trim();
		Phenomena.Clear();
		foreach (PhenomenonDto item in _all.Where((PhenomenonDto p) => q.Length == 0 || p.PhenomenonName.Contains(q, StringComparison.OrdinalIgnoreCase)))
		{
			Phenomena.Add(item);
		}
	}

	public void Reset() => Internally(ResetCore);
	private void ResetCore()
	{
		ExpireOutcomeIfStale();
		// Astra tenth + eleventh recheck: clearing the form (Clear, discard, saved, start new) drops the copy kept for exactly what it
		// shows: its id (or the restored copy's id) with these details. Another entry with equal details is another rejection.
		// Astra thirteenth recheck: the form still shows the restored record (same id; its defect may no longer be selectable, e.g.
		// retired): Clear discards THAT record by its own id and fingerprint, so a kept entry can always be discarded by its owner.
		if (_restored is { } shown0 && !_foreignSave && shown0.SubmissionId == SubmissionId && shown0.UserId == _openedUser
			&& EntryDraftStore.PostedQuantity(QuantityText) == EntryDraftStore.PostedQuantity(shown0.QuantityText) && (Remarks ?? "").Trim() == shown0.Remarks.Trim()
			&& (_selected?.Id == shown0.PhenomenonId || (_selected is null && !_all.Any(p => p.Id == shown0.PhenomenonId))))
			_drafts.DropKeptCopy(shown0.SubmissionId, EntryDraftStore.Hash(new PendingSubmission(shown0.UserId, shown0.Shop.Id, shown0.Stage.Id, shown0.Machine.Id, shown0.SubmissionId, shown0.PhenomenonId, shown0.QuantityText, shown0.Remarks)));
		if (HasFormData && !_foreignSave && _shop is not null && _stage is not null && _machine is not null && _openedUser is int owner)
		{
			var h = EntryDraftStore.Hash(new PendingSubmission(owner, _shop.Id, _stage.Id, _machine.Id, SubmissionId, _selected?.Id, QuantityText, Remarks ?? ""));
			_drafts.DropKeptCopy(SubmissionId, h);
			if (_restored is { } rc && rc.SubmissionId != SubmissionId) _drafts.DropKeptCopy(rc.SubmissionId, h);
		}
		SelectedPhenomenon = null;
		Remarks = "";
		SearchText = "";
		QuantityText = "1";
		SetRemarksOpen(false);
		ErrorMessage = null;
		Notice = null;
		// Astra thirteenth recheck (simulator seed 1686): a form reset while its save is still finishing (the confirmation page was
		// opening) gives up the id once the server has STORED it; otherwise, after "Record another" acknowledged the receipt, an
		// identical genuine wheel typed on this form was sent under the stored id and merged as a replay.
		if (_outcomeUnknown || (_submitting && !_drafts.WasAnswered(SubmissionId)))
		{
			return;   // same id: if the earlier attempt was saved, the server answers "already saved" or "payload mismatch"
		}
		SubmissionId = Guid.NewGuid();
		OnPropertyChanged("SubmissionId");
	}

	/// <summary>Fable review: the 30-minute limit of an unanswered save also applies to a form that stays open (the store
	/// forgets it; the form then stops reusing its id). Also when another form has settled it in the meantime.</summary>
	private void ExpireOutcomeIfStale()
	{
		if (!_outcomeUnknown || _submitting || _session.User?.UserId is not int uid || _shop is null || _stage is null || _machine is null)
		{
			return;
		}
		// Renewed only when the 30 minutes are over. An id answered meanwhile (by another form for this machine) is KEPT:
		// saving again is then replayed as "already saved", never stored a second time (sixth Sonnet review).
		// Astra recheck: decided by THIS id (not by the machine's newest pending save, which may be another one).
		// Astra fifteenth recheck: a discarded save that is still watched keeps its id here ("Use the earlier save" sends it under
		// that id, so a delayed commit is replayed rather than doubled).
		if (!_drafts.IsPending(SubmissionId) && !_drafts.WasAnswered(SubmissionId) && !_drafts.IsWatched(SubmissionId))
		{
			_outcomeUnknown = false;
			SubmissionId = Guid.NewGuid();
			OnPropertyChanged("SubmissionId");
		}
	}

	/// <summary>Redesign: the form belongs to the inspector and server it was opened for. Under another inspector or server it
	/// clears itself (what the first inspector typed is kept for them as an interrupted entry) and looks for the current
	/// inspector's own saves. True if it changed owner.</summary>
	/// <summary>Simulator: a deferred check is only ever run for the save's own inspector on its own server; another inspector's
	/// save is never shown on this form (it stays in the store for its owner).</summary>
	private bool OwnedNow(PendingSubmission p) => p.UserId == _session.User?.UserId
		&& (p.Server == _drafts.CurrentServer() || p.Server == EntryDraftStore.UnknownOrigin || p.Server.Length == 0);

	private bool RebindIfOwnerChanged()
	{
		if (_shop is null || _stage is null || _machine is null || _openedUser is null) return false;
		var user = _session.User?.UserId; var server = _drafts.CurrentServer();
		if (user is null) return false;   // signed out (e.g. session expired): the next sign-in rebinds; what was kept stays as kept
		if (user == _openedUser && server == _openedServer) return false;
		if (HasFormData && _openedUser is int prev && _openedServer is { } prevServer)
			_drafts.Save(new EntryDraft(prev, _shop, _stage, _machine, _selected?.Id, QuantityText, Remarks ?? "", KeptIdOnHandOver(), prevServer, Interrupted: true));
		_openedUser = user; _openedServer = server; _openedSignIn = _session.User; _resume = null; _outcomeUnknown = false;
		Internally(() => { SelectedPhenomenon = null; QuantityText = "1"; Remarks = ""; SetRemarksOpen(false); });
		SubmissionId = Guid.NewGuid(); OnPropertyChanged("SubmissionId");
		ErrorMessage = null; Notice = "The signed-in inspector or server changed, so this form was cleared. Anything typed is kept for the inspector who typed it.";
		if (_catalogServer != server) { _all = new List<PhenomenonDto>(); Phenomena.Clear(); _catalogServer = null; _ = LoadPhenomenaAsync(); }   // Astra fourteenth recheck
		_resumePending = user is int u ? _drafts.PendingEntry(u, _shop.Id, _stage.Id, _machine.Id) : null;
		if (user is int du && _drafts.Peek(du, _shop.Id, _stage.Id, _machine.Id) is { } kept) _resume = kept;
		OnPropertyChanged(nameof(CanStartNew));
		return true;
	}

	public override void OnDisappearing() { _visible = false; _opSeq++; }

	public async Task SubmitAsync()
	{
		if (_submitting)
		{
			return;
		}
		if (RebindIfOwnerChanged()) return;   // redesign: never sends one inspector's typed entry as another (or to another server)
		ExpireOutcomeIfStale();
		if ((object)_selected == null)
		{
			ErrorMessage = "Select a rejection phenomenon.";
			return;
		}
		if (_catalogServer != _drafts.CurrentServer())
		{
			ErrorMessage = "The defect list for this server has not loaded yet. Wait for it (or tap Retry), then choose the defect again.";
			return;
		}
		int? parsedQuantity = ParsedQuantity;
		int quantity = default;
		int num;
		if (parsedQuantity.HasValue)
		{
			quantity = parsedQuantity.GetValueOrDefault();
			num = 1;
		}
		else
		{
			num = 0;
		}
		if (num == 0)
		{
			ErrorMessage = QuantityHint + ".";
			return;
		}
		if (Remarks.Length > 500)
		{
			ErrorMessage = $"Remarks may not exceed {500} characters.";
			return;
		}
		_submitting = true;
		SubmitCommand.RaiseCanExecuteChanged();
		ErrorMessage = null;   // each press of Save shows its own outcome (a repeated failure is shown again, not left over)
		var userId = _session.User?.UserId;   // captured now: an expired session clears it
		// Astra fifth + sixth recheck: another unsettled save of this machine (e.g. the saved state became readable while this
		// form was open) is settled with the inspector BEFORE anything is sent. The check and the recording of the outgoing save
		// are ONE store step (BeginSend), so nothing can be loaded in between; a read failure stops this press of Save.
		// Astra seventh recheck: the whole Save stays bound to the inspector, server and open form it started with; if any of them
		// changes while the inspector is being asked, nothing is sent and the entry is kept for that inspector and server.
		// The payload is built ONCE, after the last choice, and the same payload is stored on the phone and posted.
		PendingSubmission? sent = null;
		var startServer = _drafts.CurrentServer();
		var op = ++_opSeq;                 // Astra eighth recheck: leaving the form (even if it is shown again) ends this Save
		var signIn = _session.User;        // the sign-in itself, not just its user id
		bool Valid() => op == _opSeq && _visible && signIn is not null && ReferenceEquals(_session.User, signIn) && _drafts.CurrentServer() == startServer;
		if (userId is int cu)
		{
			while (true)
			{
				if (!Valid()) { KeepForLater(cu, startServer, signIn); return; }
				if ((object)_selected == null || !ParsedQuantity.HasValue || Remarks.Length > 500) { EndSubmitting(); ErrorMessage = (object)_selected == null ? "Select a rejection phenomenon." : QuantityHint + "."; return; }
				var probe = new PendingSubmission(cu, _shop!.Id, _stage!.Id, _machine!.Id, SubmissionId, _selected!.Id, QuantityText.Trim(), Remarks ?? "", Server: startServer);
				if ((SubmissionId == _settledId && EntryDraftStore.Hash(probe with { Server = "" }) != _settledHash) || _drafts.KeptWithOtherDetails(probe))
				{
					RotateId(probe);
					continue;
				}
				var begun = _drafts.BeginSend(probe, out var other, out var receipt);
				if (begun == BeginSendResult.Recorded) { sent = probe; break; }
				// Astra tenth recheck: Save was pressed, and the app must ask about an earlier save first. The confirmed details are
				// written to the phone NOW, before any lookup or question, so a restart or interruption cannot lose them.
				if ((begun == BeginSendResult.OtherReceipt || (begun == BeginSendResult.OtherPending && other is not null && other.SubmissionId != SubmissionId))
					&& _shop is not null && _stage is not null && _machine is not null
					&& !_drafts.Save(new EntryDraft(cu, _shop, _stage, _machine, probe.PhenomenonId, probe.QuantityText, probe.Remarks, probe.SubmissionId, startServer, Interrupted: true, Pressed: true)))
				{
					// It could not be written: nothing is asked or sent, and the inspector is told (the details stay on the form).
					EndSubmitting();
					ErrorMessage = "Not sent: the app could not store this entry safely on the phone (storage full or unavailable). Free some space or restart the app, then tap Save entry again.";
					return;
				}
				if (begun == BeginSendResult.OtherReceipt && receipt is not null)
				{
					SetRecovering(true);
					bool goOn; try { goOn = await AskAboutReceiptAsync(receipt, probe, Valid); } finally { SetRecovering(false); }
					if (!Valid()) { KeepForLater(cu, startServer, signIn); return; }
					if (!goOn) { EndSubmitting(); return; }
					continue;
				}
				if (begun == BeginSendResult.Blocked || other is null)
				{
					EndSubmitting();
					ErrorMessage = _drafts.LoadFailed
						? "Not sent: the unanswered entries saved on this phone could not be read, and nothing is sent until they can (so no entry is stored twice). Restart the app; if this stays, contact the administrator."
						: "Not sent: the app could not store this entry safely on the phone (storage full or unavailable). Free some space or restart the app, then tap Save entry again.";
					return;
				}
				if (other.SubmissionId == SubmissionId)
				{
					// Fable review: the form's own id is an unsettled save of another (or an unconfirmed) server. This entry
					// gets a fresh id; the earlier save is then asked about like any other.
					RotateId(probe);
					continue;
				}
				SetRecovering(true);
				bool go; try { go = await SettleOtherBeforeSendAsync(other, Valid, probe); } finally { SetRecovering(false); }
				if (!Valid()) { KeepForLater(cu, startServer, signIn); return; }
				if (!go) { EndSubmitting(); return; }
			}
		}
		var sentId = SubmissionId;
		var answered = false;
		var savedOk = false;
		Notice = null;
		// Fable review: remembered BEFORE sending, with the details sent. Clear or Back while the request is on its way can
		// then no longer give the retry a new id, and a reopened form shows what was actually sent.
		// Astra recheck: bound to the server it is sent to (a late answer after a server change stays with that server), and
		// stored durably BEFORE sending: if the device cannot store it, nothing is sent (a retry after a restart could duplicate).
		try
		{
			IsBusy = true;
			ErrorMessage = null;
			// Astra seventh recheck: exactly the payload stored on the phone (fields edited while the inspector was asked are not mixed in).
			if (sent is not null) quantity = int.Parse(sent.QuantityText, NumberStyles.None, CultureInfo.InvariantCulture);
			var remarks = sent?.Remarks ?? Remarks;
			CreateEntryRequest req = new CreateEntryRequest(sentId, _shop!.Id, _stage!.Id, _machine!.Id, sent?.PhenomenonId ?? _selected!.Id, quantity, string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim());
			ApiResult<CreateEntryResult> r = await _api.SubmitEntryAsync(req);
			answered = true;
			// Review fix: only the entry endpoint's own answer settles this submission id (saved, or refused as invalid / in
			// conflict). A 401/403/429 or a certificate failure says nothing about an earlier attempt: the flag is kept.
			var entryAnswered = r.IsSuccess || IsEntryAnswer(r.Error!);
			// Astra tenth recheck: the form-level flags belong to the visit that sent this; a rebound form is not touched.
			var here = Valid() && !_foreignSave;
			if (here && entryAnswered)
			{
				_outcomeUnknown = false;
			}
			else if (here && r.Error!.OutcomeUnknown)
			{
				_outcomeUnknown = true;
			}
			// Astra fourth recheck: only "stored" settles the id; a refusal (even a retryable 409) says only that THIS attempt
			// stored nothing. "submission_payload_mismatch" means an entry with this id exists: stored.
			var wasUncertain = _drafts.WasUncertain(sentId);
			// Astra tenth recheck: a payload mismatch settles the old id AND keeps the confirmed details under a new id in one write.
			Guid? rekeyedTo = null; var rekeyStored = true; var receiptNeeded = true;
			if (!r.IsSuccess && r.Error!.Code == "submission_payload_mismatch" && sent is not null)
			{
				rekeyedTo = Guid.NewGuid();
				rekeyStored = _drafts.SettleAndRekey(sent, rekeyedTo.Value);
			}
			else if (r.IsSuccess && sent is not null)
			{
				// Astra eleventh recheck: settled with the STORED details' fingerprint, its receipt (when wanted) and the owner's notice
				// (when this visit cannot acknowledge it) in ONE write, so no restart can fall between them.
				var e1 = r.Value!.Entry;
				var lateText = $"Entry #{e1.Id}: {e1.PhenomenonName} × {e1.Quantity} on {e1.MachineCode} was saved.";
				// Astra twelfth recheck: ALWAYS with its receipt (a process death before the confirmation appears must not let a
				// re-entry duplicate it); an ordinary receipt is dropped again once the confirmation is on screen (below).
				receiptNeeded = wasUncertain || _drafts.WasContested(sentId) || !here;
				_drafts.SettleStored(sent, e1, receipt: true, startServer,
					!here && userId is int lateOwner ? new OwnerNotice(startServer, lateOwner, lateText, DateTimeOffset.UtcNow) : null);
			}
			else RememberOutcome(sent, sentId, r.IsSuccess || r.Error!.Code == "submission_payload_mismatch" ? AttemptOutcome.Stored
				: r.Error!.OutcomeUnknown ? AttemptOutcome.Unknown
				: entryAnswered && r.Error!.Code is not ("concurrent_edit" or "duplicate" or "busy") ? AttemptOutcome.Refused
				: AttemptOutcome.NotStored,
				// Astra twelfth recheck: no visit can show this outcome (left, handed over, or nobody signed in): its owner's Home
				// notice is written with the outcome, from what is actually kept afterwards.
				!here && !r.IsSuccess && !ExpiredHere(r.Error!, signIn) && userId is int noticeOwner ? kept => new OwnerNotice(startServer, noticeOwner, RefusalNotice(sent, r.Error!, kept), DateTimeOffset.UtcNow) : null);
			if (r.IsSuccess)
			{
				savedOk = true;
				var e0 = r.Value!.Entry;
				if (!here)
				{
					// Astra eleventh recheck: nothing on this form changes for a visit that cannot acknowledge the save; its receipt and
					// its owner's Home notice were written with the settlement. Only the stored id leaves the form (an id never invisibly
					// carries a stored rejection into the next one), so the same details typed again are asked about through the receipt.
					if (SubmissionId == sentId) { SubmissionId = Guid.NewGuid(); if (!_foreignSave) _outcomeUnknown = false; OnPropertyChanged("SubmissionId"); }
					if (sent is null && userId is int owner) _drafts.AddNotice(owner, $"Entry #{e0.Id}: {e0.PhenomenonName} × {e0.Quantity} on {e0.MachineCode} was saved.", startServer);
					return;
				}
				_submittedOk = true;
				// Redesign (simulator): the id is now bound to the details it was stored with. Different details typed on this
				// form (during or after the save) are another rejection and get a fresh id at Save; the same details keep it.
				if (sent is not null) { _settledId = sentId; _settledHash = EntryDraftStore.Hash(sent with { Server = "" }); }
				try
				{
					await _nav.GoToAsync("confirmation", new Dictionary<string, object>
					{
						["entry"] = r.Value.Entry,
						["already"] = r.Value.AlreadySubmitted,
						["shopName"] = ShopText,   // app design round: the confirmation shows the shop name, not its code
						// Astra thirteenth recheck: the page is bound to the sign-in and server that saved it (it shows nothing to anyone
						// else), and only ITS owner-bound action (Record another, Home) acknowledges the receipt: a navigation that
						// returns is not proof that the inspector saw "saved".
						["signIn"] = signIn!, ["server"] = startServer, ["submissionId"] = sentId, ["acknowledge"] = !receiptNeeded
					});
					if (!Valid() && userId is int seenBy) _drafts.AddNotice(seenBy, $"Entry #{e0.Id}: {e0.PhenomenonName} × {e0.Quantity} on {e0.MachineCode} was saved.", startServer);
				}
				catch (Exception)
				{
					// Astra eleventh recheck: the confirmation page could not open. The stored id leaves the form and the receipt is
					// kept, so the same details typed again are asked about (copy or a genuinely new rejection), never replayed.
					_submittedOk = false;
					if (sent is not null) _drafts.RecordReceipt(sent, e0, startServer);
					if (SubmissionId == sentId) { SubmissionId = Guid.NewGuid(); _outcomeUnknown = false; OnPropertyChanged("SubmissionId"); }
					// Astra twelfth recheck: after a hand-over (or leaving the form) the failure is told to the save's OWNER on Home,
					// never shown on the form another inspector now uses.
					if (Valid() && !_foreignSave) ErrorMessage = $"Your entry is saved as #{e0.Id}, but the confirmation could not be shown. Check My entries before entering it again.";
					else if (userId is int failOwner) _drafts.AddNotice(failOwner, $"Entry #{e0.Id}: {e0.PhenomenonName} × {e0.Quantity} on {e0.MachineCode} was saved, but its confirmation could not be shown.", startServer);
				}
				return;
			}
			// A session that expired on THIS request is not another visit: it keeps the entry for its sign-in again (switch below).
			if (!here && !ExpiredHere(r.Error!, signIn))
			{
				// Another visit or inspector is on screen now, or nobody is signed in (Astra twelfth recheck). The refusal goes to its
				// owner's Home, built from what is ACTUALLY kept on the phone (Astra tenth recheck); the form is not changed. For a
				// settled outcome the notice was written with it; a payload mismatch (re-keyed) or an unrecorded save writes it here.
				if (userId is int owner2 && (sent is null || r.Error!.Code == "submission_payload_mismatch"))
				{
					var kept = _drafts.IsPending(sentId) || _drafts.HasKept(sentId) || (rekeyedTo is Guid nk && (_drafts.IsPending(nk) || _drafts.HasKept(nk)));
					_drafts.AddNotice(owner2, RefusalNotice(sent, r.Error!, kept), startServer);
				}
				return;
			}
			ApiError e = r.Error;
			switch (e.Code)
			{
			case "phenomenon_inactive":
			case "phenomenon_not_found":
			case "phenomenon_not_in_stage":
				Internally(() => SelectedPhenomenon = null);
				ErrorMessage = e.Message;
				IsBusy = false;
				await LoadPhenomenaAsync();
				if (Valid()) ErrorMessage = e.Message;   // Astra eleventh recheck: not on a later visit or for another inspector
				break;
			case "machine_inactive":
				// The machine was deactivated after the list was loaded: go back to a refreshed machine list (the form is not saved).
				ErrorMessage = e.Message;
				if (!Valid()) break;   // Astra tenth recheck: no alert or navigation for another visit or inspector
				await _dialogs.AlertAsync("Machine no longer active", e.Message);
				if (Valid())
				{
					await _nav.GoBackAsync();   // only from this visit, never from a page the inspector has moved on to
				}
				break;
			case "submission_payload_mismatch":
				// The details just confirmed are kept under the new id (Astra tenth recheck). If that could not be written, nothing
				// changed: the form keeps the old id, so the next Save meets the mismatch again and retries (Astra twelfth recheck).
				SubmissionId = rekeyStored || rekeyedTo is null ? rekeyedTo ?? Guid.NewGuid() : (_drafts.IsPending(sentId) ? sentId : rekeyedTo.Value);
				OnPropertyChanged("SubmissionId");
				ErrorMessage = "An earlier attempt of this entry may already be saved with different details. Check My entries before saving again."
					+ (rekeyStored ? "" : " Your details could not be stored on the phone yet: keep this form open and tap Save entry (no duplicate is created).");
				break;
			default:
				if (e.Kind == ApiErrorKind.SessionExpired && userId is int uid && _shop is not null && _stage is not null && _machine is not null)
				{
					// The app is about to return to sign-in; keep this entry so it can be resumed with the same submission id.
					// Astra fourth recheck: bound to the server the request was SENT to (the answer may arrive after a server switch).
					// Astra fourteenth recheck (simulator seed 1030): only what was SENT is a pressed entry. If the inspector typed another
					// entry on the form while this save was on its way, that content is kept as an ordinary (unpressed) entry; the save that
					// was sent stays pending under its own id.
					_drafts.Save(new EntryDraft(uid, _shop, _stage, _machine, _selected?.Id, QuantityText, Remarks ?? "", SubmissionId, sent?.Server ?? "",
						Pressed: sent is null || SameDetails(sent)));
					ErrorMessage = e.Message;
					break;
				}
				ErrorMessage = (e.OutcomeUnknown ? (e.Message + " Your entry may not have been saved. Tap Save again – it will not create a duplicate.") : e.Message);
				break;
			}
		}
		catch (Exception)
		{
			if (!answered)
			{
				_outcomeUnknown = true;
				RememberOutcome(sent, sentId, AttemptOutcome.Unknown);
			}
			if (Valid() && !_foreignSave)
				ErrorMessage = savedOk
					? "Your entry is saved, but the confirmation could not be shown. Check My entries."   // the save itself succeeded
					: "Something went wrong. Please try again. Your entry may not have been saved. Tap Save again – it will not create a duplicate.";
		}
		finally
		{
			IsBusy = false;
			_submitting = false;
			OnPropertyChanged("CanSubmit");
			OnPropertyChanged(nameof(CanStartNew));
			SubmitCommand.RaiseCanExecuteChanged();
			var wasForeign = _foreignSave; _foreignSave = false;
			RaiseGate();
			// The previous inspector's save ended: the form (already rebound) now checks the current inspector's saves.
			if (_visible && (OwnerChanged || wasForeign)) _ = OnAppearingAsync();
		}
	}


	/// <summary>Astra thirteenth recheck: a 401 is the expiry of THIS sign-in only when nobody else is signed in now (the session ended
	/// with it, or it is still the current one). A 401 for an older token, answered after another inspector signed in, is an outcome
	/// for its owner (Home notice); the current inspector's form never says "your session has expired".</summary>
	private bool ExpiredHere(ApiError error, LoginResponse? signIn) =>
		error.Kind == ApiErrorKind.SessionExpired && (ReferenceEquals(_session.User, signIn) || (_session.User is null && ReferenceEquals(_session.EndedByExpiry, signIn)));

	private string RefusalNotice(PendingSubmission? sent, ApiError error, bool kept)
	{
		var what = sent is null ? $"An entry on {_machine?.MachineCode}"
			: $"An entry on {_machine?.MachineCode} ({_all.FirstOrDefault(x => x.Id == sent.PhenomenonId)?.PhenomenonName ?? "rejection"} × {EntryDraftStore.PostedQuantity(sent.QuantityText)})";
		return kept
			? $"{what} has not been saved yet: {error.Message} It is kept on this phone; open the machine to send it (no duplicate is created)."
			: $"{what} was NOT saved: {error.Message} It was not kept; enter it again if it is still needed.";
	}

	/// <summary>Counts operations on this form; leaving the form ends every operation that started before (Astra eighth recheck).</summary>
	private int _opSeq;

	/// <summary>Save was interrupted (the form was left, or the inspector or server changed): nothing is sent; the entry is kept
	/// for the inspector and server it was typed for, and offered again when that inspector opens this machine there.</summary>
	private void KeepForLater(int userId, string server, LoginResponse? signIn)
	{
		EndSubmitting();
		if (_visible && signIn is not null && ReferenceEquals(_session.User, signIn) && _drafts.CurrentServer() == server)
		{
			// Fable review: only the visit ended (the form was left and shown again); the entry is still on this form for the
			// same inspector, so no separate copy is kept (it could outlive this entry's own save).
			ErrorMessage = "Not sent: this screen was left while the entry was being checked. Your entry is still on the form: tap Save entry again.";
			return;
		}
		var kept = _shop is not null && _stage is not null && _machine is not null
			&& _drafts.Save(new EntryDraft(userId, _shop, _stage, _machine, _selected?.Id, QuantityText, Remarks ?? "", SubmissionId, server, Interrupted: true, Pressed: true));
		ErrorMessage = kept
			? "Not sent: the form was left, or the sign-in or server changed, while this entry was being checked. It is kept: open this machine again as the same inspector and tap Save entry."
			: "Not sent: the form was left while this entry was being checked, and the app could not store this entry safely on the phone. Enter it again.";   // Astra tenth recheck: never claim it is kept
	}

	private enum OriginAnswer { ThisServer, OtherServer, Cancel }

	/// <summary>Astra seventh recheck: three separate outcomes. A dismissed dialog never counts as "another server": the second
	/// question's dismissal is Cancel (nothing sent, the earlier save kept and asked about again).</summary>
	private async Task<OriginAnswer?> AskOriginAsync(string sentAt, string details, string here, Func<bool> valid)
	{
		if (!valid()) return null;
		if (await _dialogs.ConfirmAsync("Earlier save from before the app update",
			$"An unanswered save from {sentAt}{details}, made before the app was updated, was found for this machine. Was it made on this server ({here})?\n\nOnly answer Yes if you are sure.",
			"Yes, this server", "No or not sure"))
			return valid() ? OriginAnswer.ThisServer : null;
		if (!valid()) return null;
		if (await _dialogs.ConfirmAsync("Made on another server?",
			"Answer Yes only if you are sure it was made on another server: it is then kept for that server and not offered here again. Otherwise tap Cancel: nothing is sent and you are asked again next time.",
			"Yes, another server", "Cancel"))
			return valid() ? OriginAnswer.OtherServer : null;
		return valid() ? OriginAnswer.Cancel : null;
	}

	private void EndSubmitting()
	{
		_submitting = false;
		OnPropertyChanged("CanSubmit");
		OnPropertyChanged(nameof(CanStartNew));
		SubmitCommand.RaiseCanExecuteChanged();
	}

	/// <summary>
	/// Astra sixth recheck: another unsettled save of this machine turned up when Save was pressed. The entry typed on the form
	/// is NEVER replaced or cleared without the inspector's choice. The server is asked first; then "different rejection" sends
	/// the form (the other save stays pending, or is settled if recorded); "same rejection" settles it (recorded: the form may be
	/// discarded, nothing sent) or puts the earlier save back with its own id; "keep editing" (also a dismissed dialog) changes
	/// nothing and sends nothing. True: send the form now.
	/// </summary>
	/// <summary>Diagnostics: the save the question on screen is about (the simulator's inspector answers by it; nothing reads it).</summary>
	public Guid? AskingAbout { get; private set; }

	private async Task<bool> SettleOtherBeforeSendAsync(PendingSubmission other, Func<bool> valid, PendingSubmission probe)
	{
		AskingAbout = other.SubmissionId;
		_drafts.Contest(other.SubmissionId);   // simulator: seen by this form; its receipt is remembered however it is answered
		// Astra eighth recheck: every dialog is asked, and every answer acted on, only while THIS Save is still valid (same open
		// form, never left since, same sign-in, same server). A receipt is settled only on the inspector's explicit choice, so an
		// interrupted question leaves it pending and the next Save asks again.
		// Astra sixteenth recheck: a save from another day (a discarded save is watched for 14 days) is named with its date.
		var sentLocal = other.SentAt.ToLocalTime();
		var sentAt = sentLocal.Date == DateTimeOffset.Now.Date ? sentLocal.ToString("HH:mm", CultureInfo.CurrentCulture) : sentLocal.ToString("dd MMM HH:mm", CultureInfo.CurrentCulture);
		var details = $"{(other.PhenomenonId is int pid ? _all.FirstOrDefault(p => p.Id == pid)?.PhenomenonName : null) ?? "unknown phenomenon"} × {other.QuantityText}"
			+ (string.IsNullOrEmpty(other.Remarks) ? "" : $", \"{other.Remarks}\"");
		async Task<bool?> Ask(string title, string message, string accept, string cancel)
		{
			if (!valid()) return null;
			var answer = await _dialogs.ConfirmAsync(title, message, accept, cancel);
			return valid() ? answer : null;
		}
		ApiResult<EntryDto> found = await _api.FindEntryBySubmissionAsync(_shop!.Id, other.SubmissionId);
		if (!valid()) return false;   // the caller keeps the entry
		var server = _drafts.CurrentServer();
		if (other.Server == EntryDraftStore.UnknownOrigin && !found.IsSuccess)
		{
			var origin = await AskOriginAsync(sentAt, $" ({details})", server, valid);
			if (origin is null || !valid()) return false;
			if (origin == OriginAnswer.Cancel)
			{
				Notice = "Nothing was sent. Your entry is still on the form, and the earlier save from before the update is kept; you are asked again when you tap Save entry.";
				return false;
			}
			if (origin == OriginAnswer.OtherServer)
			{
				_drafts.DeclineOrigin(other.SubmissionId, server);   // not asked again on this server; kept for its own
				_drafts.AddDecision(probe.SubmissionId, probe, "p:" + other.SubmissionId);
				return true;
			}
			if (!_drafts.ClaimOrigin(other.SubmissionId, server))
			{
				Notice = "Your answer could not be stored on the phone yet. Nothing was sent and your entry is still on the form: tap Save entry to try again.";
				return false;
			}
		}
		var discarded = _drafts.IsWatched(other.SubmissionId);
		if (discarded && found.IsSuccess && EntryDraftStore.HashOf(found.Value!) != EntryDraftStore.Hash(other))
		{
			// Astra fifteenth recheck: the server holds other details under the discarded save's id, so those details were never
			// stored: nothing to ask about; the watch ends and this entry is sent as it is.
			_drafts.Unwatch(other.SubmissionId);
			return true;
		}
		if (found.IsSuccess && EntryDraftStore.HashOf(found.Value!) != EntryDraftStore.Hash(other))
		{
			// Astra eleventh recheck: the server holds a DIFFERENT entry under the earlier save's id, so the earlier save was never
			// stored. Its details move to a new id (kept, asked about at the next Save); nothing is settled as stored.
			if (!_drafts.SettleAndRekey(other, Guid.NewGuid())) { Notice = "An earlier save on this machine could not be checked safely yet. Nothing was sent; tap Save entry to try again."; return false; }
			Notice = $"Your save at {sentAt} was not stored (the server holds a different entry under its id); it is kept on this phone. Tap Save entry again to choose.";
			return false;
		}
		if (found.IsSuccess)
		{
			var e = found.Value!;
			_drafts.RecordReceipt(other, e, server);   // other copies of it are asked about too, on any form
			var different = await Ask("Earlier save was recorded",
				$"Your save at {sentAt} was recorded as entry #{e.Id} ({e.PhenomenonName} × {e.Quantity}).\n\nIs the entry on this form a DIFFERENT rejection?",
				"Different: save it", "No");
			if (different is null) return false;
			if (different == true)
			{
				_drafts.AddDecision(probe.SubmissionId, probe, "r:" + e.Id);   // for THIS entry and these details only
				_drafts.SettleStored(other, e, receipt: true, server);   // the server has it; the form holds another rejection
				return true;
			}
			var discard = await Ask("Discard this form?",
				$"The rejection is already recorded as entry #{e.Id}. Discard the details on this form?", "Discard form", "Keep editing");
			if (discard is null) return false;
			if (discard == true)
			{
				_drafts.SettleStored(other, e, receipt: true, server);
				_outcomeUnknown = false;
				_submitting = false;
				Reset();
				Notice = $"Your save at {sentAt} was recorded as entry #{e.Id} ({e.PhenomenonName} × {e.Quantity}). Nothing else was sent.";
				return false;
			}
			// Kept editing: the receipt stays pending, so the next Save asks again (the typed copy may be the same rejection).
			Notice = $"Your save at {sentAt} was recorded as entry #{e.Id}. Nothing was sent from this form; tap Save entry to choose again.";
			return false;
		}
		var state = found.Error!.Code == "entry_not_found" ? "is not recorded (yet: it may still be on its way)" : "has had no answer, and the server cannot be asked right now";
		// Astra fifteenth recheck: a save discarded from Home may still arrive; the same rejection is sent under ITS id (one row either way).
		var differentRejection = await Ask("Earlier save on this machine", discarded
			? $"Your save at {sentAt} ({details}) was discarded from Home when the server had no entry from it, but its answer had been lost and it {(found.Error!.Code == "entry_not_found" ? "may still arrive" : "cannot be checked right now")}.\n\nIs the entry on this form a DIFFERENT rejection?"
			: $"Your save at {sentAt} ({details}) {state}.\n\nIs the entry on this form a DIFFERENT rejection? The earlier save is kept and can still be finished.",
			"Different: save it", "No");
		if (differentRejection is null) return false;
		if (differentRejection == true)
		{
			_drafts.AddDecision(probe.SubmissionId, probe, "p:" + other.SubmissionId);   // durable, for THIS entry and these details only
			return true;
		}
		var useEarlier = await Ask("Use the earlier save?",
			$"Replace the details on this form with the earlier save ({details})? It keeps its own id, so saving it cannot create a duplicate.",
			"Use earlier save", "Keep editing");
		if (useEarlier is null) return false;
		if (useEarlier == true)
		{
			// The inspector said this form was a copy of the earlier save. A pending earlier save is itself kept, so the form's copy goes.
			// Simulator seed 30 (S19): a DISCARDED earlier save is only watched, not kept: the Save-pressed copy moves to its id instead,
			// so the rejection stays on the phone until it is sent under that id.
			if (discarded) _drafts.MoveKeptCopy(probe.SubmissionId, other.SubmissionId, EntryDraftStore.Hash(probe));
			else _drafts.DropKeptCopy(probe.SubmissionId, EntryDraftStore.Hash(probe));
			ShowPending(other);
			SubmissionId = other.SubmissionId; _outcomeUnknown = true; OnPropertyChanged("SubmissionId");
			Notice = $"The earlier save from {sentAt} is shown again: tap Save entry to send it (no duplicate).";
			return false;
		}
		Notice = "Nothing was sent. Your entry is still on the form; an earlier save on this machine is unsettled.";
		return false;
	}

	/// <summary>Redesign: the server already has a rejection with exactly these details (found by a lookup after a lost answer,
	/// maybe on another form). Asked before sending: a different rejection is sent (decision kept for these details); the same
	/// rejection is not sent again. Dismissed or interrupted: nothing changes and nothing is sent.</summary>
	private async Task<bool> AskAboutReceiptAsync(ReceiptRecord receipt, PendingSubmission probe, Func<bool> valid)
	{
		AskingAbout = receipt.SubmissionId;
		if (!valid()) return false;
		var different = await _dialogs.ConfirmAsync("Already recorded",
			$"A rejection with these details was recorded as entry #{receipt.EntryId} ({receipt.PhenomenonName} × {receipt.Quantity}) after an earlier save's answer was lost.\n\nIs the entry on this form a DIFFERENT rejection?",
			"Different: save it", "No");
		if (!valid()) return false;
		if (different)
		{
			_drafts.AddDecision(probe.SubmissionId, probe, "r:" + receipt.EntryId);
			return true;
		}
		var discard = await _dialogs.ConfirmAsync("Discard this form?", $"The rejection is already recorded as entry #{receipt.EntryId}. Discard the details on this form?", "Discard form", "Keep editing");
		if (!valid()) return false;
		if (discard)
		{
			_outcomeUnknown = false; _submitting = false; Reset();
			Notice = $"Already recorded as entry #{receipt.EntryId}. Nothing else was sent.";
			return false;
		}
		Notice = $"Already recorded as entry #{receipt.EntryId}. Nothing was sent from this form; tap Save entry to choose again.";
		return false;
	}

	/// <summary>A 4xx produced by the entry endpoint itself (it carries the API's problem code), not by a proxy.</summary>
	private static bool IsEntryAnswer(ApiError e)
	{
		return e.Kind is ApiErrorKind.Validation or ApiErrorKind.Conflict && !e.Code.StartsWith("http_", StringComparison.Ordinal);
	}

	/// <summary>Keeps the id of a save with an unknown outcome in the app-wide store (it outlives this form); forgets it once settled.</summary>
	/// <param name="outcome">What THIS attempt did: stored (settles the id), unknown (may have reached the server), or not stored.</param>
	private void RememberOutcome(PendingSubmission? sent, Guid submissionId, AttemptOutcome outcome, Func<bool, OwnerNotice>? notice = null)
	{
		// The store counts this id's open attempts; a failed or refused attempt only lets the id go when no other attempt is
		// open and none may have been delivered (Astra third and fourth rechecks).
		if (sent is null)
		{
			if (outcome == AttemptOutcome.Stored) _drafts.SettlePending(submissionId);
			return;
		}
		_drafts.EndAttempt(sent, outcome, notice);
		// Astra fourth recheck: while the id may have been delivered by any attempt, the form keeps it (a refusal of one attempt
		// does not prove another one stored nothing); only a receipt, a replay or the lookup resolves it.
		if (outcome != AttemptOutcome.Stored && !_foreignSave) _outcomeUnknown = _drafts.IsPending(submissionId);
		if (outcome != AttemptOutcome.Stored && !_foreignSave && SubmissionId == submissionId) RotateIfEditedAway(attemptEnded: true);
		if (_divergedId == submissionId && !_drafts.IsInFlight(submissionId)) _divergedId = null;
	}
}
