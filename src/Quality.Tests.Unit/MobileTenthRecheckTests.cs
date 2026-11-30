using System.Net;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra's tenth recheck at aeec89f: one test per reproduced defect (Z1–Z8 partly closed, blockers 1–6).</summary>
public sealed partial class MobileViewModelTests
{
    private const string PlantA = "https://plant-a.example", PlantB = "https://plant-b.example", PlantC = "https://plant-c.example";

    private static PendingSubmission PendA(Guid id, string server, string qty = "3", string remarks = "from A") =>
        new(42, Shop.Id, Stage.Id, Machine.Id, id, Phen.Id, qty, remarks, Server: server);

    private Func<HttpRequestMessage, Task<HttpResponseMessage>> Held(Queue<TaskCompletionSource<HttpResponseMessage>> lookups,
        Func<HttpRequestMessage, Task<HttpResponseMessage>>? post = null) =>
        r => r.RequestUri!.AbsolutePath.EndsWith("/phenomena") ? Task.FromResult(Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }))
           : r.RequestUri!.AbsolutePath.Contains("/by-submission/") ? Enqueue(lookups)
           : (post ?? (_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))))(r);
    private static Task<HttpResponseMessage> Enqueue(Queue<TaskCompletionSource<HttpResponseMessage>> q)
    { var t = new TaskCompletionSource<HttpResponseMessage>(); q.Enqueue(t); return t.Task; }

    [Fact]
    public async Task Z1_a_receipt_found_by_a_lookup_is_filed_under_the_server_the_lookup_was_sent_to()
    {
        var id = Guid.NewGuid(); var server = PlantA;
        var drafts = new EntryDraftStore(new MemoryStorage { Json = PendingJson(id, "", 3) }) { CurrentServer = () => server };   // origin unknown
        await SignInAs(42);
        var lookups = new Queue<TaskCompletionSource<HttpResponseMessage>>();
        _http.Respond = Held(lookups);
        var opening = OpenAs(drafts, new QueueDialogs());                 // its opening check waits for the lookup
        await Until(() => lookups.Count == 1);
        server = PlantB;                                                   // switched while A's lookup is out
        lookups.Dequeue().SetResult(Json(HttpStatusCode.OK, Saved(id) with { Id = 77, Remarks = "from A" }));   // the entry as saved
        await opening;
        Assert.Equal(PlantA, drafts.AllReceipts.Single().Deployment);
    }

    [Fact]
    public async Task Z2_an_answer_for_an_earlier_visit_does_not_unlock_the_form_and_typing_is_never_replaced()
    {
        var a = Guid.NewGuid();
        var drafts = new EntryDraftStore();
        drafts.BeginSend(PendA(a, ""), out _, out _);
        await SignInAs(42);
        var lookups = new Queue<TaskCompletionSource<HttpResponseMessage>>();
        _http.Respond = Held(lookups);
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, new QueueDialogs());
        var opening = vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        await Until(() => lookups.Count == 1);
        vm.OnDisappearing(); await vm.OnAppearingAsync();                  // left and shown again; the first lookup is still out
        lookups.Dequeue().SetResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."));
        await Until(() => lookups.Count == 1);                             // the check runs again for the visit on screen ...
        Assert.False(vm.CanEdit);                                          // ... and the form stays read-only
        vm.QuantityText = "17";                                            // typing B is refused while it is checked
        lookups.Dequeue().SetResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."));
        await Until(() => vm.CanEdit);
        await opening;
        Assert.Equal(("3", a), (vm.QuantityText, vm.SubmissionId));        // A is shown, not mixed with B
    }

    [Fact]
    public async Task Z3_a_copy_typed_as_03_is_asked_about_like_3()
    {
        var a = Guid.NewGuid(); var drafts = new EntryDraftStore();
        drafts.RecordReceipt(PendA(a, ""), 77, "Cold Shot", 3);
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var dialogs = new QueueDialogs(false, true);                       // "No" (it is a copy), then "Discard form"
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "03"; vm.Remarks = " from A ";
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.Contains("Already recorded", dialogs.Confirms);
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
    }

    [Fact]
    public void Z3_a_receipt_is_kept_past_its_window_while_a_copy_of_it_is_still_kept_on_the_phone()
    {
        var then = DateTimeOffset.UtcNow - EntryDraftStore.ReceiptWindow - TimeSpan.FromDays(2); var a = Guid.NewGuid(); var storage = new MemoryStorage();
        var drafts = new EntryDraftStore(storage) { Now = () => then };   // the receipt was recorded 16 days ago
        drafts.RecordReceipt(PendA(a, ""), 77, "Cold Shot", 3);
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "3", "from A", Guid.NewGuid(), Interrupted: true));
        drafts.AddNotice(42, "write");                                     // Astra eleventh recheck: no aging while the app runs
        Assert.Single(drafts.AllReceipts);
        Assert.Single(new EntryDraftStore(storage).AllReceipts);           // aged at start, but a kept copy still needs it
        drafts.Remove(drafts.AllDrafts.Single());
        Assert.Empty(new EntryDraftStore(storage).AllReceipts);            // no copy left: gone at the next start
    }

    [Fact]
    public async Task Z3_a_receipt_is_not_aged_out_while_the_app_runs_so_an_open_copy_stays_protected()
    {
        var now = DateTimeOffset.UtcNow; var a = Guid.NewGuid();
        var drafts = new EntryDraftStore(new MemoryStorage()) { Now = () => now };
        drafts.RecordReceipt(PendA(a, ""), 77, "Cold Shot", 3);
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var dialogs = new QueueDialogs(false, true);
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "from A";   // a copy typed, the form left open
        now += TimeSpan.FromDays(15);
        drafts.AddNotice(4, "an unrelated write");
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.Contains("Already recorded", dialogs.Confirms);
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task Z5_a_sign_out_or_server_override_answered_after_leaving_Settings_does_nothing()
    {
        var settings = new Settings { BaseUrl = PlantA };
        var drafts = new EntryDraftStore(null, settings);
        await SignInAsync();
        var d1 = new GateDialogs();
        var vm = new SettingsViewModel(_api, settings, _session, _nav, d1, drafts);
        var asking = vm.LogoutAsync();
        await Until(() => d1.Confirms.Count == 1);
        vm.OnDisappearing();                                               // Settings left, same sign-in
        d1.Hold.TrySetResult(true);
        await asking;
        Assert.True(_session.IsAuthenticated);

        drafts.BeginSend(PendA(Guid.NewGuid(), drafts.CurrentServer()), out _, out _);
        await SignInAsync("Administrator", 1);
        var d2 = new GateDialogs();
        var admin = new SettingsViewModel(_api, settings, _session, _nav, d2, drafts) { ServerUrl = PlantB };
        var saving = admin.SaveAsync();
        await Until(() => d2.Confirms.Count == 1);
        admin.OnDisappearing();
        d2.Hold.TrySetResult(true);                                        // "Change server" tapped late
        await saving;
        Assert.Equal(PlantA, settings.BaseUrl);
    }

    [Fact]
    public async Task Z6_Home_clears_a_notice_when_another_inspector_is_signed_in()
    {
        var drafts = new EntryDraftStore();
        drafts.AddNotice(42, "Entry #1288: Cold Shot × 3 on M-05 was saved.");
        await SignInAs(42);
        _http.Respond = _ => Task.FromResult(Json(HttpStatusCode.OK, new List<ShopDto> { Shop }));
        var home = new HomeViewModel(_api, _nav, _session, drafts);
        await home.OnAppearingAsync();
        Assert.True(home.HasOwnerNotice);
        home.OnDisappearing();
        await SignInAs(4);
        await home.OnAppearingAsync();
        Assert.False(home.HasOwnerNotice);
    }

    [Fact]
    public async Task Z6_B1_a_form_handed_over_during_a_save_hides_the_details_and_the_receipt_protects_a_later_copy()
    {
        var storage = new MemoryStorage(); var drafts = new EntryDraftStore(storage);
        await SignInAs(42);
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => post.Task);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "from A";
        var saving = vm.SubmitAsync();
        vm.OnDisappearing(); await SignInAs(4); await vm.OnAppearingAsync();   // handed over through the sign-in screen
        Assert.Equal(("1", ""), (vm.QuantityText, vm.Remarks));               // 42's details are not shown to 4
        Assert.Null(vm.SelectedPhenomenon);
        Assert.False(vm.CanEdit);
        post.SetResult(Json(HttpStatusCode.Created, new CreateEntryResult(Saved(Guid.NewGuid()) with { Id = 88, Quantity = 3, Remarks = "from A" }, false)));
        await saving;
        Assert.DoesNotContain(_nav.Calls, c => c.Route == "confirmation");
        Assert.True(vm.CanEdit);                                           // the form is now 4's

        var restarted = new EntryDraftStore(storage);                      // app restarted
        await SignInAs(42);
        _http.Calls.Clear();
        var dialogs = new QueueDialogs(false, true);
        var again = await OpenAs(restarted, dialogs);
        again.SelectedPhenomenon = again.Phenomena.Single(); again.QuantityText = "3"; again.Remarks = "from A";
        await again.SubmitAsync();                                         // 42 re-enters A
        Assert.Contains("Already recorded", dialogs.Confirms);
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task B2_a_Save_waiting_for_a_question_is_already_kept_on_the_phone()
    {
        var storage = new MemoryStorage(); var drafts = new EntryDraftStore(storage);
        drafts.BeginSend(PendA(Guid.NewGuid(), ""), out _, out _);        // A unsettled
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var dialogs = new GateDialogs();
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        await Until(() => vm.CanEdit);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "17"; vm.Remarks = "rejection B";
        _ = vm.SubmitAsync();
        await Until(() => dialogs.Confirms.Count == 1);                   // the question about A is open
        var restarted = new EntryDraftStore(storage);                      // the app is killed here
        Assert.Contains(restarted.AllDrafts, d => d.Remarks == "rejection B" && d.QuantityText == "17");
    }

    [Fact]
    public async Task B3_a_payload_mismatch_whose_write_fails_keeps_the_confirmed_details()
    {
        var storage = new FlakyStorage(); var drafts = new EntryDraftStore(storage);
        await SignInAs(42);
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => post.Task);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "7"; vm.Remarks = "B";
        var old = vm.SubmissionId;
        var saving = vm.SubmitAsync();
        storage.FailSaves = true;                                          // the phone cannot write now
        post.SetResult(Problem(HttpStatusCode.Conflict, "submission_payload_mismatch", "mismatch"));
        await saving;
        Assert.True(drafts.IsPending(old));                                // the old id stays protected
        Assert.Equal("7", drafts.AllPending.Single(p => p.SubmissionId == vm.SubmissionId).QuantityText);   // B kept under the new id
        Assert.Contains("could not be stored on the phone", vm.ErrorMessage);
    }

    [Fact]
    public async Task B3_a_change_of_case_in_the_remarks_never_overwrites_an_unsettled_save()
    {
        var drafts = new EntryDraftStore(); var a = Guid.NewGuid();
        drafts.BeginSend(PendA(a, "", remarks: "Rim"), out _, out _);
        var probe = PendA(a, "", remarks: "rim");
        Assert.Equal(BeginSendResult.OtherPending, drafts.BeginSend(probe, out var other, out _));
        Assert.Equal("Rim", other!.Remarks);
        Assert.Equal("Rim", drafts.AllPending.Single().Remarks);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task B4_a_permanent_refusal_after_a_hand_over_tells_the_owner_it_was_not_kept()
    {
        var drafts = new EntryDraftStore();
        await SignInAs(42);
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => post.Task);
        var vm = await OpenAs(drafts, _dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3";
        var saving = vm.SubmitAsync();
        await SignInAs(4);
        _nav.Calls.Clear();
        post.SetResult(Problem(HttpStatusCode.Conflict, "machine_inactive", "This machine is no longer active."));
        await saving;
        Assert.Empty(_dialogs.Alerts);                                     // no alert ...
        Assert.DoesNotContain(_nav.Calls, c => c.Route == "..");           // ... and no Back for inspector 4
        Assert.Contains(drafts.TakeNotices(42), n => n.Text.Contains("was NOT saved") && n.Text.Contains("not kept"));
    }

    [Fact]
    public async Task B5_a_save_answered_after_leaving_and_returning_does_not_navigate_the_new_visit()
    {
        var drafts = new EntryDraftStore();
        await SignInAs(42);
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => post.Task);
        var vm = await OpenAs(drafts, _dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "from A";
        var saving = vm.SubmitAsync();
        vm.OnDisappearing(); await vm.OnAppearingAsync();
        post.SetResult(Json(HttpStatusCode.Created, new CreateEntryResult(Saved(Guid.NewGuid()) with { Id = 91 }, false)));
        await saving;
        Assert.DoesNotContain(_nav.Calls, c => c.Route == "confirmation");
        Assert.Null(vm.Notice);                                            // Astra eleventh recheck: the new visit is not changed ...
        Assert.Equal(("3", "from A"), (vm.QuantityText, vm.Remarks));
        Assert.Contains(drafts.TakeNotices(42), n => n.Text.Contains("#91"));   // ... the receipt waits on the owner's Home
    }

    [Fact]
    public async Task B5_a_shop_chosen_on_Home_before_a_hand_over_does_not_navigate_the_next_inspector()
    {
        await SignInAs(42);
        var stages = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = r => r.RequestUri!.AbsolutePath.Contains("/stages") ? stages.Task : Task.FromResult(Json(HttpStatusCode.OK, new List<ShopDto> { Shop }));
        var home = new HomeViewModel(_api, _nav, _session, new EntryDraftStore());
        var choosing = home.SelectShopCommand.ExecuteAsync(Shop);
        home.OnDisappearing(); await SignInAs(4); await home.OnAppearingAsync();
        _nav.Calls.Clear();
        stages.SetResult(Json(HttpStatusCode.OK, new List<StageDto> { Stage }));
        await choosing;
        Assert.DoesNotContain(_nav.Calls, c => c.Route == "machines");
    }

    [Fact]
    public async Task B6_a_save_from_before_the_update_blocks_an_inspectors_server_change()
    {
        var settings = new Settings { BaseUrl = PlantA };
        var drafts = new EntryDraftStore(new MemoryStorage { Json = PendingJson(Guid.NewGuid(), "", 3) }, settings);   // origin unknown
        await SignInAsync();
        var vm = new SettingsViewModel(_api, settings, _session, _nav, _dialogs, drafts) { ServerUrl = PlantB };
        await vm.SaveAsync();
        Assert.Equal(PlantA, settings.BaseUrl);
        Assert.Contains("Server not changed", vm.ErrorMessage);
    }
}
