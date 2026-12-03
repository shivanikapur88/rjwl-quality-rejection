// Recovered by decompiling the supplied Quality.Mobile.Core.dll (Debug build, 23 Oct 2026); the original source was not in the package.
using System;
using System.Threading.Tasks;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;

namespace Quality.Mobile.Core.ViewModels;

public sealed class SettingsViewModel : BaseViewModel
{
	private readonly IApiClient _api;

	private readonly IAppSettings _settings;

	private readonly ISession _session;

	private readonly INavigator _nav;

	private readonly IDialogs _dialogs;

	private readonly EntryDraftStore? _drafts;

	private string _url;

	private string? _info;

	public string ServerUrl
	{
		get
		{
			return _url;
		}
		set
		{
			Set(ref _url, value, "ServerUrl");
		}
	}

	public string? InfoMessage
	{
		get
		{
			return _info;
		}
		private set
		{
			if (Set(ref _info, value, "InfoMessage"))
			{
				OnPropertyChanged("HasInfo");
			}
		}
	}

	public bool HasInfo => !string.IsNullOrEmpty(_info);

	public bool IsSignedIn => _session.IsAuthenticated;

	public string UserText => ((object)_session.User == null) ? "Not signed in" : $"{_session.User.DisplayName} ({_session.User.EmployeeCode}) – {_session.User.Role}";

	public string VersionText { get; set; } = "Version 1.0";

	public AsyncCommand SaveCommand { get; }

	public AsyncCommand TestCommand { get; }

	public AsyncCommand LogoutCommand { get; }

	public SettingsViewModel(IApiClient api, IAppSettings settings, ISession session, INavigator nav, IDialogs dialogs, EntryDraftStore? drafts = null)
	{
		_drafts = drafts;
		_api = api;
		_settings = settings;
		_session = session;
		_nav = nav;
		_dialogs = dialogs;
		Title = "Settings";
		_url = settings.BaseUrl ?? "";
		SaveCommand = new AsyncCommand(SaveAsync);
		TestCommand = new AsyncCommand(TestAsync);
		LogoutCommand = new AsyncCommand(LogoutAsync);
	}

	/// <summary>Astra tenth recheck: every prompt and result belongs to the Settings visit, sign-in and server that started it.
	/// Leaving Settings (even if it is shown again) ends it.</summary>
	private int _visit;
	private bool _shown = true;   // a new Settings page is on screen
	public override void OnDisappearing() { _shown = false; _visit++; }
	private Func<bool> Bind()
	{
		var visit = _visit; var signIn = _session.User; var server = _settings.BaseUrl;
		// Astra eleventh recheck: an unchanged address counts as the same, including the empty address of a fresh handset.
		return () => visit == _visit && _shown && ReferenceEquals(_session.User, signIn)
			&& (string.Equals((_settings.BaseUrl ?? "").Trim(), (server ?? "").Trim(), StringComparison.Ordinal) || SameServer(_settings.BaseUrl, server));
	}

	public override Task OnAppearingAsync()
	{
		_shown = true; _visit++;
		ServerUrl = _settings.BaseUrl ?? "";
		OnPropertyChanged("IsSignedIn");
		OnPropertyChanged("UserText");
		return Task.CompletedTask;
	}

	/// <summary>Saves the address. Returns null when it is not valid; otherwise whether the session was ended because the server changed.</summary>
	private async Task<bool?> TrySaveAsync()
	{
		ErrorMessage = null;
		InfoMessage = null;
		if (!BaseUrlValidator.TryNormalize(ServerUrl, out string normalized, out string error))
		{
			ErrorMessage = error;
			return null;
		}
		var previous = _settings.BaseUrl;
		// Redesign §3.6 (handset rule): the server is not changed while entries saved on this phone have not reached it. An
		// administrator may still change it; those entries stay kept for the old server and are sent when the phone is back on it.
		if (_drafts is not null && !string.IsNullOrEmpty(previous) && !SameServer(previous, normalized) && _drafts.UnresolvedOnCurrentServer() is var open && open != 0)
		{
			var what = open is int n ? $"{n} {(n == 1 ? "entry" : "entries")} saved on this phone {(n == 1 ? "has" : "have")} not reached the current server yet"
				: "The entries saved on this phone could not be checked";
			if (!_session.IsAdministrator)
			{
				ErrorMessage = $"Server not changed. {what}. Open {(open == 1 ? "its machine on Home to finish it" : "each machine on Home to finish them")}, or ask an administrator to change the server.";
				ServerUrl = previous;
				return null;
			}
			var still = Bind();
			var go = await _dialogs.ConfirmAsync("Change server anyway?", $"{what}. They stay on this phone for the current server and are sent only when it is selected again.", "Change server", "Cancel");
			if (!still()) return null;   // Settings was left, or the sign-in or server changed: nothing is changed
			if (!go) { ServerUrl = previous; return null; }
		}
		_settings.BaseUrl = normalized;
		ServerUrl = normalized;
		// Full review #10: a token is only for the server that issued it. A different server ends the session,
		// so the token is never sent to the new address.
		if (_session.IsAuthenticated && !SameServer(previous, normalized))
		{
			// Astra fourth recheck: drafts are kept per server (no longer cleared here); the old server's draft is resumed there.
			// Astra recheck: unsettled saves are NOT cleared: they belong to the old server and are kept for it (they are never
			// shown or sent on another server; returning to it lets the app settle them without a duplicate).
			await _session.EndAsync();
			OnPropertyChanged("IsSignedIn");
			OnPropertyChanged("UserText");
			return true;
		}
		return false;
	}

	/// <summary>The session was ended because the server changed: go to sign-in (otherwise every call fails as "session expired").</summary>
	private async Task SignedOutAsync(string outcome)
	{
		var still = Bind();
		await _dialogs.AlertAsync("Signed out", (outcome + " You were signed out because the server address changed. Sign in to the new server.").TrimStart());
		// Astra eleventh recheck: answered after someone signed in again (or Settings was left), the alert navigates nobody.
		if (!still() || _session.IsAuthenticated) return;
		await _nav.GoToAsync(Routes.Login);
	}

	/// <summary>Review fix: the same deployment means the same scheme, host (any case), port AND path
	/// (https://h/prod and https://h/test are different servers); only a trailing slash is ignored.</summary>
	private static bool SameServer(string? a, string? b) =>
		Uri.TryCreate(a?.Trim(), UriKind.Absolute, out var x) && Uri.TryCreate(b?.Trim(), UriKind.Absolute, out var y)
		&& string.Equals(x.Host, y.Host, StringComparison.OrdinalIgnoreCase) && x.Port == y.Port && x.Scheme == y.Scheme
		&& string.Equals(x.AbsolutePath.TrimEnd('/'), y.AbsolutePath.TrimEnd('/'), StringComparison.Ordinal);

	public async Task SaveAsync()
	{
		var saved = await TrySaveAsync();
		if (saved is null)
		{
			return;
		}
		InfoMessage = "Server address saved.";
		if (saved == true)
		{
			await SignedOutAsync("Server address saved.");
		}
	}

	/// <summary>Review fix: tests the address as typed WITHOUT saving it (and without signing out); only Save changes the server.</summary>
	public async Task TestAsync()
	{
		ErrorMessage = null;
		InfoMessage = null;
		if (!BaseUrlValidator.TryNormalize(ServerUrl, out string candidate, out string error))
		{
			ErrorMessage = error;
			return;
		}
		var unsaved = !SameServer(_settings.BaseUrl, candidate);
		var still = Bind();
		IsBusy = true;
		try
		{
			ApiResult<Unit> r = await _api.TestConnectionAsync(candidate);
			if (!still() || !SameServer(ServerUrl, candidate)) return;   // an old test result is not shown on a later visit or address
			if (r.IsSuccess)
			{
				InfoMessage = unsaved ? "Connected to the server. Tap Save to use this address." : "Connected to the server.";
			}
			else
			{
				ErrorMessage = r.Error.Message;
			}
		}
		catch (Exception)
		{
			ErrorMessage = "Something went wrong. Please try again.";
		}
		finally
		{
			IsBusy = false;
		}
	}

	public async Task LogoutAsync()
	{
		var signIn = _session.User;   // redesign: bound to the inspector who opened the prompt
		var still = Bind();           // Astra tenth recheck: and to this Settings visit and server
		if (await _dialogs.ConfirmAsync("Sign out", "Sign out of this device?", "Sign out", "Cancel"))
		{
			if (signIn is null || !still()) return;   // Settings was left, or another inspector or server is current: nothing is done
			// Review fix: an explicit sign-out discards the entry kept for an expired session. Fable review: only THIS inspector's.
			if (_session.User?.UserId is int me) _drafts?.Clear(me);
			await _session.EndAsync();
			await _nav.GoToAsync("//login");
		}
	}
}
