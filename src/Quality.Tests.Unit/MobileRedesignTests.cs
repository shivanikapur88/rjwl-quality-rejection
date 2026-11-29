using System.Net;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Mobile save and recovery redesign (docs/design/MOBILE_RECOVERY_REDESIGN.md), covering Astra's ninth recheck at
/// fd0158e: results bound to the visit, sign-in and server that started them; a read-only form while an earlier save is
/// checked; receipts that protect every copy; owner-only outcomes; bound sign-out; an explicit "could not check" state.</summary>
public sealed partial class MobileViewModelTests
{
    private Func<HttpRequestMessage, Task<HttpResponseMessage>> Gate(FakeServer server, TaskCompletionSource<HttpResponseMessage> lookup, Func<bool>? hold = null) =>
        r => r.RequestUri!.AbsolutePath.Contains("/by-submission/") && (hold?.Invoke() ?? true) ? lookup.Task : server.Handle(r);

    [Fact]
    public async Task An_opening_lookup_that_returns_after_a_hand_over_shows_nothing_and_cannot_be_sent()
    {
        var a = Guid.NewGuid(); var server = new FakeServer(); var here = "https://plant-a.example";
        var drafts = new EntryDraftStore(new MemoryStorage { Json = PendingJson(a, here, 4) }) { CurrentServer = () => here };
        var lookup = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = Gate(server, lookup);
        await SignInAs(42);
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, new QueueDialogs());
        var opening = vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        await Until(() => vm.IsRecovering);
        vm.OnDisappearing();
        await SignInAs(4); here = "https://plant-b.example";              // inspector 4 on server B
        var appearing = vm.OnAppearingAsync();
        lookup.SetResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."));   // inspector 42's lookup on A returns
        await opening; await appearing;
        Assert.NotEqual(a, vm.SubmissionId);                             // A's id and details are not on 4's form
        Assert.Equal("1", vm.QuantityText);
        Assert.Equal("", vm.Remarks);
        _http.Calls.Clear(); _http.Respond = server.Handle;
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "5"; vm.Remarks = "inspector 4";
        await vm.SubmitAsync();
        Assert.DoesNotContain(server.Stored.Values, e => e.SubmissionId == a);   // A never sent to B
        Assert.Contains(drafts.AllPending, p => p.SubmissionId == a && p.UserId == 42);   // A kept for 42 on A
    }

    [Fact]
    public async Task The_form_is_read_only_while_an_earlier_save_is_checked()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        var drafts = new EntryDraftStore(new MemoryStorage { Json = PendingJson(a, "", 4) });
        var lookup = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = Gate(server, lookup);
        await SignInAs(42);
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, new QueueDialogs());
        var opening = vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        await Until(() => vm.IsRecovering);
        Assert.False(vm.CanEdit);
        vm.QuantityText = "17"; vm.Remarks = "rejection B";              // typing during the check is not taken
        Assert.Equal("1", vm.QuantityText);
        Assert.Equal("", vm.Remarks);
        lookup.SetResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."));
        await opening;
        Assert.True(vm.CanEdit);
        Assert.Equal(a, vm.SubmissionId);                                // A shown with its own id: nothing typed was lost
        Assert.Equal("3", vm.QuantityText);
    }

    [Fact]
    public async Task A_copy_on_another_form_is_asked_about_after_the_first_form_settles_the_receipt()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[a] = Saved(a) with { Quantity = 3, Remarks = "from A" };   // A stored, its answer lost
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = server.Handle;
        await SignInAs(42);
        var dialogs = new QueueDialogs(false, true);                     // "No" (same rejection), "Discard form"
        var first = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs);
        await first.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        first.SelectedPhenomenon = first.Phenomena.Single(); first.QuantityText = "3"; first.Remarks = "from A";   // A typed again
        storage.FailLoads = 0;
        var second = await OpenAs(drafts, new QueueDialogs());             // another form settles A by lookup
        Assert.False(drafts.IsPending(a));
        _http.Calls.Clear();
        await first.SubmitAsync();                                       // the copy is asked about, not sent
        Assert.Contains("Already recorded", dialogs.Confirms);
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task A_refused_different_entry_edited_back_to_a_recorded_one_is_asked_about()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[a] = Saved(a) with { Quantity = 3, Remarks = "from A" };
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        var refuse = true;
        _http.Respond = r => r.Method == HttpMethod.Post && refuse ? Task.FromResult(new HttpResponseMessage((HttpStatusCode)429)) : server.Handle(r);
        var dialogs = new QueueDialogs(true, true);                      // "Earlier save was recorded" -> "Different: save it";
        var vm = await FormWithB(drafts, dialogs);                       // then the kept B is a different rejection from A
        storage.FailLoads = 0;
        _http.Calls.Clear();
        await vm.SubmitAsync();                                          // B refused (429)
        vm.QuantityText = "3"; vm.Remarks = "from A";                    // edited back to A's details
        await vm.SubmitAsync();
        Assert.Contains("Already recorded", dialogs.Confirms);
        Assert.Single(_http.Calls, c => c.Method == HttpMethod.Post);    // only the refused B attempt
        Assert.Single(server.Stored);
        Assert.Contains(drafts.AllPending, p => p.Remarks == "rejection B");   // the refused B is still kept on the phone
    }

    [Fact]
    public async Task A_hidden_form_does_not_consume_another_inspectors_kept_entry()
    {
        var drafts = new EntryDraftStore();
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "17", "rejection B", Guid.NewGuid(), Interrupted: true));
        var list = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = r => r.RequestUri!.AbsolutePath.EndsWith("/phenomena") ? list.Task : Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        await SignInAs(42);
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, new QueueDialogs());
        var opening = vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        vm.OnDisappearing();
        await SignInAs(4);
        list.SetResult(Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }));
        await opening;
        Assert.Single(drafts.AllDrafts);                                 // still kept for 42
        await SignInAs(42);
        _http.Respond = r => Task.FromResult(r.RequestUri!.AbsolutePath.EndsWith("/phenomena") ? Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }) : new HttpResponseMessage(HttpStatusCode.NotFound));
        var again = await OpenAs(drafts, new QueueDialogs());
        Assert.Equal("17", again.QuantityText);
    }

    [Fact]
    public async Task A_sign_out_prompt_answered_after_a_hand_over_does_nothing()
    {
        var drafts = new EntryDraftStore();
        drafts.Save(new EntryDraft(4, Shop, Stage, Machine, Phen.Id, "2", "inspector 4", Guid.NewGuid(), Interrupted: true));
        await SignInAs(3);
        var dialogs = new GateDialogs();
        var asking = new SettingsViewModel(_api, new Settings(), _session, _nav, dialogs, drafts).LogoutAsync();
        await Until(() => dialogs.Confirms.Count == 1);
        await SignInAs(4);                                               // inspector 4 signs in while 3's prompt is open
        dialogs.Hold.TrySetResult(true);                                 // 3's "Sign out" tapped late
        await asking;
        Assert.Equal(4, _session.User?.UserId);                          // 4 is still signed in
        Assert.Single(drafts.AllDrafts);                                 // and 4's entry is kept
    }

    [Fact]
    public async Task A_late_receipt_goes_to_its_owner_and_is_not_shown_to_the_next_inspector()
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore();
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = r => r.Method == HttpMethod.Post ? post.Task : server.Handle(r);
        var vm = await FormWithB(drafts, _dialogs);                      // inspector 42
        _nav.Calls.Clear();
        var saving = vm.SubmitAsync();
        await SignInAs(4);                                               // hand-over while the save is on its way
        post.SetResult(Json(HttpStatusCode.Created, new CreateEntryResult(Saved(vm.SubmissionId) with { Id = 77 }, false)));
        await saving;
        Assert.Empty(_dialogs.Alerts);                                   // inspector 4 sees nothing of it
        Assert.DoesNotContain(_nav.Calls, c => c.Route == "confirmation");
        Assert.Empty(drafts.TakeNotices(4));
        Assert.Contains("#77", Assert.Single(drafts.TakeNotices(42)).Text);   // kept for 42's Home
    }

    [Fact]
    public async Task Home_says_when_the_saved_entries_cannot_be_checked()
    {
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(Guid.NewGuid(), "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = _ => Task.FromResult(Json(HttpStatusCode.OK, new List<ShopDto> { Shop }));
        await SignInAs(42);
        var home = new HomeViewModel(_api, _nav, _session, drafts);
        await home.OnAppearingAsync();
        Assert.True(home.CheckFailed);
        Assert.False(home.HasUnsettled);                                 // not shown as an empty queue: the failure is shown instead
        storage.FailLoads = 0;
        await home.OnAppearingAsync();
        Assert.False(home.CheckFailed);
        Assert.True(home.HasUnsettled);
    }

    [Fact]
    public async Task The_server_cannot_be_changed_by_an_inspector_while_saves_have_not_reached_it()
    {
        var settings = new Settings { BaseUrl = "https://plant-a.example" };
        var drafts = new EntryDraftStore(null, settings);
        await SignInAsync();
        drafts.BeginSend(new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, Guid.NewGuid(), Phen.Id, "2", "unanswered", Server: drafts.CurrentServer()), out _, out _);
        var vm = new SettingsViewModel(_api, settings, _session, _nav, _dialogs, drafts) { ServerUrl = "https://plant-b.example" };
        await vm.SaveAsync();
        Assert.Equal("https://plant-a.example", settings.BaseUrl);          // not changed
        Assert.Contains("1 entry saved on this phone has not reached", vm.ErrorMessage);
        Assert.True(_session.IsAuthenticated);
    }

    [Fact]
    public async Task An_administrator_can_change_the_server_and_the_unanswered_save_stays_for_the_old_one()
    {
        var settings = new Settings { BaseUrl = "https://plant-a.example" };
        var drafts = new EntryDraftStore(null, settings);
        drafts.BeginSend(new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, Guid.NewGuid(), Phen.Id, "2", "unanswered", Server: drafts.CurrentServer()), out _, out _);
        await SignInAsync("Administrator", 1);
        var dialogs = new QueueDialogs(true);                               // "Change server anyway?" -> Change server
        var vm = new SettingsViewModel(_api, settings, _session, _nav, dialogs, drafts) { ServerUrl = "https://plant-b.example" };
        await vm.SaveAsync();
        Assert.Contains("Change server anyway?", dialogs.Confirms);
        Assert.Equal("https://plant-b.example", settings.BaseUrl);
        Assert.Equal(0, drafts.UnresolvedOnCurrentServer());                // nothing of plant A is offered on plant B ...
        settings.BaseUrl = "https://plant-a.example";
        Assert.Equal(1, drafts.UnresolvedOnCurrentServer());                // ... and it is still kept for plant A
    }

    [Fact]
    public async Task With_no_unanswered_saves_the_server_is_changed_as_before()
    {
        var settings = new Settings { BaseUrl = "https://plant-a.example" };
        var drafts = new EntryDraftStore(null, settings);
        await SignInAsync();
        var vm = new SettingsViewModel(_api, settings, _session, _nav, _dialogs, drafts) { ServerUrl = "https://plant-b.example" };
        await vm.SaveAsync();
        Assert.Equal("https://plant-b.example", settings.BaseUrl);
        Assert.False(_session.IsAuthenticated);                             // signed out for the new server, as before
    }
}
