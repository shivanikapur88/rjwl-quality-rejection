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

	public static int MaxQuantity => 9999;

	public Guid SubmissionId { get; private set; } = Guid.NewGuid();

	public ObservableCollection<PhenomenonDto> Phenomena { get; } = new ObservableCollection<PhenomenonDto>();

	public AsyncCommand SubmitCommand { get; }

	public AsyncCommand ResetCommand { get; }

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
			if (Set(ref _qty, value ?? "", "QuantityText"))
			{
				OnPropertyChanged("HasQuantityError");
				OnPropertyChanged("SummaryText");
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

	public string SearchText
	{
		get
		{
			return _search;
		}
		set
		{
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
			if (Set(ref _remarks, value ?? "", "Remarks"))
			{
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
			if (Set(ref _selected, value, "SelectedPhenomenon"))
			{
				OnPropertyChanged("SummaryText");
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
		_shop = BaseViewModel.Arg<ShopDto>(args, "shop");
		_stage = BaseViewModel.Arg<StageDto>(args, "stage");
		_machine = BaseViewModel.Arg<MachineDto>(args, "machine");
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
			await LoadPhenomenaAsync();   // restores the draft once the phenomena are loaded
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
		var sentAt = pend.SentAt.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture);
		ApiResult<EntryDto> found = _shop is null
			? ApiResult<EntryDto>.Fail(new ApiError(ApiErrorKind.Network, "no_shop", ""))
			: await _api.FindEntryBySubmissionAsync(_shop.Id, pend.SubmissionId);
		// Astra fifth recheck: a receipt is handled FIRST (no origin claim is needed for a save the server already has).
		if (pend.Server == EntryDraftStore.UnknownOrigin && !found.IsSuccess)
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
		if (found.IsSuccess)
		{
			_drafts.SettlePending(pend.SubmissionId);
			_outcomeUnknown = false;
			SubmissionId = Guid.NewGuid();
			OnPropertyChanged("SubmissionId");
			var e = found.Value!;
			Notice = $"Your save at {sentAt} was recorded as entry #{e.Id} ({e.PhenomenonName} × {e.Quantity}). The form is ready for a new rejection.";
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

	private void ShowPending(PendingSubmission pend)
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

	/// <summary>Astra review: the explicit way to record a genuinely new rejection while an earlier save is unsettled.</summary>
	public async Task StartNewAsync()
	{
		if (!_outcomeUnknown || _submitting) return;
		var op = _opSeq; var signIn = _session.User; var server = _drafts.CurrentServer(); var asked = SubmissionId;
		if (!await _dialogs.ConfirmAsync("Start a new rejection?",
			"Your earlier save on this machine may already be recorded. Only continue if this is a DIFFERENT rejection; otherwise tap Save entry. Check My entries if unsure.",
			"New rejection", "Cancel"))
			return;
		// Fable review: acted on only for the same visit, sign-in, server and save that was asked about.
		if (op != _opSeq || !_visible || signIn is null || !ReferenceEquals(_session.User, signIn) || _drafts.CurrentServer() != server
			|| SubmissionId != asked || !_outcomeUnknown || _submitting)
			return;
		_drafts.Abandon(SubmissionId);
		_outcomeUnknown = false;
		Notice = null;
		Reset();   // new id, empty form
		OnPropertyChanged(nameof(CanStartNew));
	}

	/// <summary>Puts back an entry that was being saved when the session expired, keeping its submission id.</summary>
	private void Restore(EntryDraft d)
	{
		if (_drafts.WasAnswered(d.SubmissionId))
		{
			_resume = null; _drafts.Remove(d);   // Fable review: the server already answered this id; the copy is obsolete
			return;
		}
		_resume = null;
		_restored = d;
		_drafts.Remove(d);   // on screen now: no longer needed in the store
		SelectedPhenomenon = d.PhenomenonId is int pid ? _all.FirstOrDefault(p => p.Id == pid) : null;
		QuantityText = d.QuantityText;
		Remarks = d.Remarks;
		SubmissionId = d.SubmissionId;
		_outcomeUnknown = _drafts.IsPending(d.SubmissionId);   // Clear keeps a pending id
		OnPropertyChanged("SubmissionId");
		ErrorMessage = d.Interrupted
			? "This entry was not sent: the form was left, or the sign-in or server changed, while it was being checked. Check the details and tap Save entry."
			: "Your session expired while this entry was being saved. Check the details and tap Save again - it will not create a duplicate.";
	}

	public override Task OnAppearingAsync()
	{
		_visible = true;
		if (_submittedOk)
		{
			_submittedOk = false;
			Reset();
		}
		return Task.CompletedTask;
	}

	public Task LoadPhenomenaAsync()
	{
		if (_shop is null || _stage is null)
		{
			return Task.CompletedTask;
		}
		return RunBusyAsync(async () =>
		{
			CanRetryLoad = true;   // stays set if the call fails or throws
			ApiResult<List<PhenomenonDto>> r = await _api.GetPhenomenaAsync(_shop.Id, _stage.Id);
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
					Restore(_resume);
				}
				else if (_resumePending is { } pend)
				{
					_resumePending = null;
					await ReconcileAsync(pend);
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

	public void Reset()
	{
		ExpireOutcomeIfStale();
		_distinct.Clear();   // Astra seventh recheck: Clear starts another entry
		SelectedPhenomenon = null;
		Remarks = "";
		SearchText = "";
		QuantityText = "1";
		SetRemarksOpen(false);
		ErrorMessage = null;
		Notice = null;
		if (_outcomeUnknown || _submitting)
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
		if (!_drafts.IsPending(SubmissionId) && !_drafts.WasAnswered(SubmissionId))
		{
			_outcomeUnknown = false;
			SubmissionId = Guid.NewGuid();
			OnPropertyChanged("SubmissionId");
		}
	}

	public override void OnDisappearing() { _visible = false; _opSeq++; }

	public async Task SubmitAsync()
	{
		if (_submitting)
		{
			return;
		}
		ExpireOutcomeIfStale();
		if ((object)_selected == null)
		{
			ErrorMessage = "Select a rejection phenomenon.";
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
				var begun = _drafts.BeginSend(probe, DistinctNow(), out var other);
				if (begun == BeginSendResult.Recorded) { sent = probe; break; }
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
					SubmissionId = Guid.NewGuid(); _outcomeUnknown = false; OnPropertyChanged("SubmissionId");
					continue;
				}
				var go = await SettleOtherBeforeSendAsync(other, Valid);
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
			if (entryAnswered)
			{
				_outcomeUnknown = false;
			}
			else if (r.Error!.OutcomeUnknown)
			{
				_outcomeUnknown = true;
			}
			// Astra fourth recheck: only "stored" settles the id; a refusal (even a retryable 409) says only that THIS attempt
			// stored nothing. "submission_payload_mismatch" means an entry with this id exists: stored.
			RememberOutcome(sent, sentId, r.IsSuccess || r.Error!.Code == "submission_payload_mismatch" ? AttemptOutcome.Stored
				: r.Error!.OutcomeUnknown ? AttemptOutcome.Unknown : AttemptOutcome.NotStored);
			if (r.IsSuccess)
			{
				_submittedOk = true;
				savedOk = true;
				if (!_visible)
				{
					// Fable review: the inspector already left this form; do not push a page over whatever is on screen now.
					var saved = r.Value!;
					await _dialogs.AlertAsync(saved.AlreadySubmitted ? "Entry already saved" : "Entry saved",
						$"Entry #{saved.Entry.Id}: {saved.Entry.PhenomenonName} × {saved.Entry.Quantity} on {saved.Entry.MachineCode} is saved.");
					return;
				}
				await _nav.GoToAsync("confirmation", new Dictionary<string, object>
				{
					["entry"] = r.Value.Entry,
					["already"] = r.Value.AlreadySubmitted,
					["shopName"] = ShopText   // app design round: the confirmation shows the shop name, not its code
				});
				return;
			}
			ApiError e = r.Error;
			switch (e.Code)
			{
			case "phenomenon_inactive":
			case "phenomenon_not_found":
			case "phenomenon_not_in_stage":
				SelectedPhenomenon = null;
				ErrorMessage = e.Message;
				IsBusy = false;
				await LoadPhenomenaAsync();
				ErrorMessage = e.Message;
				break;
			case "machine_inactive":
				// The machine was deactivated after the list was loaded: go back to a refreshed machine list (the form is not saved).
				ErrorMessage = e.Message;
				await _dialogs.AlertAsync("Machine no longer active", e.Message);
				if (_visible)
				{
					await _nav.GoBackAsync();   // only from this form, never from a page the inspector has moved on to
				}
				break;
			case "submission_payload_mismatch":
				SubmissionId = Guid.NewGuid();
				OnPropertyChanged("SubmissionId");
				ErrorMessage = "An earlier attempt of this entry may already be saved with different details. Check My entries before saving again.";
				break;
			default:
				if (e.Kind == ApiErrorKind.SessionExpired && userId is int uid && _shop is not null && _stage is not null && _machine is not null)
				{
					// The app is about to return to sign-in; keep this entry so it can be resumed with the same submission id.
					// Astra fourth recheck: bound to the server the request was SENT to (the answer may arrive after a server switch).
					_drafts.Save(new EntryDraft(uid, _shop, _stage, _machine, _selected?.Id, QuantityText, Remarks ?? "", SubmissionId, sent?.Server ?? ""));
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
		}
	}

	/// <summary>Pending ids the inspector said are a DIFFERENT rejection from the one on this form (Astra sixth recheck): they
	/// stay pending for their own reconciliation (offered again when this machine's form is opened next) and no longer stop
	/// this form's Save.</summary>
	private readonly HashSet<Guid> _distinct = new();
	private string? _distinctFor;

	/// <summary>Astra seventh recheck: "different rejection" decisions belong to the entry they were made for (its submission id);
	/// a new entry on the form (another id, or Clear) starts without them.</summary>
	private HashSet<Guid> DistinctNow()
	{
		// Astra eighth recheck: bound to the id AND the details the inspector confirmed; editing them drops the decision.
		var key = $"{SubmissionId}|{_selected?.Id}|{QuantityText.Trim()}|{(Remarks ?? "").Trim()}";
		if (_distinctFor != key) { _distinct.Clear(); _distinctFor = key; }
		return _distinct;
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
		if (_shop is not null && _stage is not null && _machine is not null)
			_drafts.Save(new EntryDraft(userId, _shop, _stage, _machine, _selected?.Id, QuantityText, Remarks ?? "", SubmissionId, server, Interrupted: true));
		ErrorMessage = "Not sent: the form was left, or the sign-in or server changed, while this entry was being checked. It is kept: open this machine again as the same inspector and tap Save entry.";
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
	private async Task<bool> SettleOtherBeforeSendAsync(PendingSubmission other, Func<bool> valid)
	{
		// Astra eighth recheck: every dialog is asked, and every answer acted on, only while THIS Save is still valid (same open
		// form, never left since, same sign-in, same server). A receipt is settled only on the inspector's explicit choice, so an
		// interrupted question leaves it pending and the next Save asks again.
		var sentAt = other.SentAt.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture);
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
				DistinctNow().Add(other.SubmissionId);
				return true;
			}
			if (!_drafts.ClaimOrigin(other.SubmissionId, server))
			{
				Notice = "Your answer could not be stored on the phone yet. Nothing was sent and your entry is still on the form: tap Save entry to try again.";
				return false;
			}
		}
		if (found.IsSuccess)
		{
			var e = found.Value!;
			var different = await Ask("Earlier save was recorded",
				$"Your save at {sentAt} was recorded as entry #{e.Id} ({e.PhenomenonName} × {e.Quantity}).\n\nIs the entry on this form a DIFFERENT rejection?",
				"Different: save it", "No");
			if (different is null) return false;
			if (different == true)
			{
				_drafts.SettlePending(other.SubmissionId);   // the server has it; the form holds another rejection
				return true;
			}
			var discard = await Ask("Discard this form?",
				$"The rejection is already recorded as entry #{e.Id}. Discard the details on this form?", "Discard form", "Keep editing");
			if (discard is null) return false;
			if (discard == true)
			{
				_drafts.SettlePending(other.SubmissionId);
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
		var differentRejection = await Ask("Earlier save on this machine",
			$"Your save at {sentAt} ({details}) {state}.\n\nIs the entry on this form a DIFFERENT rejection? The earlier save is kept and can still be finished.",
			"Different: save it", "No");
		if (differentRejection is null) return false;
		if (differentRejection == true)
		{
			DistinctNow().Add(other.SubmissionId);   // for THESE details only; the earlier save stays pending and is offered again
			return true;
		}
		var useEarlier = await Ask("Use the earlier save?",
			$"Replace the details on this form with the earlier save ({details})? It keeps its own id, so saving it cannot create a duplicate.",
			"Use earlier save", "Keep editing");
		if (useEarlier is null) return false;
		if (useEarlier == true)
		{
			ShowPending(other);
			SubmissionId = other.SubmissionId; _outcomeUnknown = true; OnPropertyChanged("SubmissionId");
			Notice = $"The earlier save from {sentAt} is shown again: tap Save entry to send it (no duplicate).";
			return false;
		}
		Notice = "Nothing was sent. Your entry is still on the form; an earlier save on this machine is unsettled.";
		return false;
	}

	/// <summary>A 4xx produced by the entry endpoint itself (it carries the API's problem code), not by a proxy.</summary>
	private static bool IsEntryAnswer(ApiError e)
	{
		return e.Kind is ApiErrorKind.Validation or ApiErrorKind.Conflict && !e.Code.StartsWith("http_", StringComparison.Ordinal);
	}

	/// <summary>Keeps the id of a save with an unknown outcome in the app-wide store (it outlives this form); forgets it once settled.</summary>
	/// <param name="outcome">What THIS attempt did: stored (settles the id), unknown (may have reached the server), or not stored.</param>
	private void RememberOutcome(PendingSubmission? sent, Guid submissionId, AttemptOutcome outcome)
	{
		// The store counts this id's open attempts; a failed or refused attempt only lets the id go when no other attempt is
		// open and none may have been delivered (Astra third and fourth rechecks).
		if (sent is null)
		{
			if (outcome == AttemptOutcome.Stored) _drafts.SettlePending(submissionId);
			return;
		}
		_drafts.EndAttempt(sent, outcome);
		// Astra fourth recheck: while the id may have been delivered by any attempt, the form keeps it (a refusal of one attempt
		// does not prove another one stored nothing); only a receipt, a replay or the lookup resolves it.
		if (outcome != AttemptOutcome.Stored) _outcomeUnknown = _drafts.IsPending(submissionId);
	}
}
