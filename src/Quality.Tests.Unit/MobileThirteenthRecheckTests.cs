using System.Net;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra's thirteenth recheck at bd0a15b: one test per reproduced mobile defect (U1–U3 high, U4–U8 medium).</summary>
public sealed partial class MobileViewModelTests
{
    [Fact]
    public async Task U1_a_hand_over_never_merges_a_genuine_twin_into_the_save_on_its_way()
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42);
        var answer = new TaskCompletionSource<HttpResponseMessage>(); var hold = true;
        _http.Respond = r => hold && r.Method == HttpMethod.Post ? answer.Task : server.Handle(r);
        var dialogs = new QueueDialogs(true);                                             // "Different: save it"
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        var saving = vm.SubmitAsync(); var a = vm.SubmissionId;
        vm.Remarks = "something else"; vm.Remarks = "wheel";                              // B, identical, typed during the attempt
        vm.OnDisappearing(); await SignInAs(4); await vm.OnAppearingAsync();             // handed over
        answer.SetResult(Problem(HttpStatusCode.TooManyRequests, "rate_limited", "Too many requests."));
        await saving;
        vm.OnDisappearing(); await SignInAs(42); await vm.OnAppearingAsync();            // back to its owner: B is restored
        Assert.Equal("wheel", vm.Remarks);
        Assert.NotEqual(a, vm.SubmissionId);
        hold = false;
        await vm.SubmitAsync();
        Assert.Contains("Earlier save on this machine", dialogs.Confirms);
        Assert.False(server.Stored.ContainsKey(a));
        Assert.True(drafts.IsPending(a));                                                 // A still to finish: two wheels, two ids
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task U2_a_navigation_that_returns_is_not_an_acknowledgement_only_the_pages_action_is()
    {
        // The confirmation navigation returned, but the page never received its entry or an action (the app died, or it was
        // backgrounded): the receipt stays, and a restart then protects a retyped A.
        var server = new FakeServer(); var storage = new MemoryStorage(); var drafts = new EntryDraftStore(storage);
        await SignInAs(42); ServeAndStore(server);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();
        vm.OnDisappearing();                                                              // the entry page's normal OnDisappearing
        Assert.Single(drafts.AllReceipts);
        var restarted = new EntryDraftStore(new MemoryStorage { Json = storage.Json });
        var dialogs = new QueueDialogs(false, true);
        var again = await OpenAs(restarted, dialogs);
        again.SelectedPhenomenon = again.Phenomena.Single(); again.QuantityText = "3"; again.Remarks = "wheel";
        await again.SubmitAsync();
        Assert.NotEmpty(dialogs.Confirms);
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task U3_a_confirmation_that_opens_after_a_hand_over_shows_nothing_of_the_entry()
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42); ServeAndStore(server);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "42's remarks";
        var nav = new TaskCompletionSource(); _nav.HoldNext = nav;
        var saving = vm.SubmitAsync();
        vm.OnDisappearing(); await SignInAs(4);                                           // inspector 4 takes the phone
        var (route, args) = _nav.Calls.Last(); Assert.Equal("confirmation", route);
        var page = new ConfirmationViewModel(_nav, _session, drafts);
        await page.OnNavigatedToAsync(args!); await page.OnAppearingAsync();
        nav.SetResult(); await saving;
        Assert.Null(page.Remarks); Assert.Equal("", page.EntryNumber);
        Assert.Contains("another sign-in", page.Headline);
        await page.RecordAnotherCommand.ExecuteAsync();
        Assert.Single(drafts.AllReceipts);                                                // inspector 4's tap acknowledges nothing
        Assert.Contains(drafts.AllNotices, n => n.OwnerUserId == 42 && n.Text.Contains("was saved"));
    }

    [Fact]
    public async Task U4_Clear_discards_a_kept_entry_whose_defect_was_retired()
    {
        var settings = new Settings { BaseUrl = PlantA }; var drafts = new EntryDraftStore(new MemoryStorage(), settings);
        await SignInAs(42);
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, 777, "4", "kept B", Guid.NewGuid(), Interrupted: true, Pressed: true));   // defect 777 retired
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var vm = await OpenAs(drafts, new QueueDialogs());
        Assert.Equal(("4", "kept B"), (vm.QuantityText, vm.Remarks));
        Assert.Null(vm.SelectedPhenomenon);
        Assert.Equal(1, drafts.UnresolvedOnCurrentServer());
        vm.Reset();                                                                       // the owner clears it
        Assert.Empty(drafts.AllDrafts);
        Assert.Equal(0, drafts.UnresolvedOnCurrentServer());                              // no longer blocks a server change
    }

    [Fact]
    public async Task U5_a_release_that_could_not_be_written_never_tells_the_owner_it_was_not_kept()
    {
        var settings = new Settings(); var storage = new CountingStorage(); var drafts = new EntryDraftStore(storage, settings);
        await SignInAs(42);
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => post.Task);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        var saving = vm.SubmitAsync(); var a = vm.SubmissionId;
        vm.OnDisappearing();
        await new SettingsViewModel(_api, settings, _session, _nav, _dialogs, drafts).LogoutAsync();
        storage.FailSaves = 1;                                                            // the release write fails
        post.SetResult(Problem(HttpStatusCode.Conflict, "machine_inactive", "The machine is no longer active."));
        await saving;
        var restarted = new EntryDraftStore(new MemoryStorage { Json = storage.Json }, settings);
        Assert.True(restarted.IsPending(a));
        var notice = Assert.Single(restarted.AllNotices, n => n.OwnerUserId == 42);
        Assert.Contains("is kept on this phone", notice.Text);
        Assert.DoesNotContain("was NOT saved", notice.Text);
    }

    [Fact]
    public async Task U6_a_401_for_the_previous_inspectors_token_goes_to_that_inspector_not_the_next_ones_form()
    {
        var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42);
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => post.Task);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        var saving = vm.SubmitAsync();
        vm.OnDisappearing(); await SignInAs(4); await vm.OnAppearingAsync();
        post.SetResult(Problem(HttpStatusCode.Unauthorized, "token_expired", "Your session has expired."));
        await saving;
        Assert.Equal(4, _session.User?.UserId);
        Assert.DoesNotContain("expired", vm.ErrorMessage ?? "");
        Assert.Contains(drafts.AllNotices, n => n.OwnerUserId == 42);
    }

    [Fact]
    public async Task U7_a_failed_catalogue_for_a_new_stage_leaves_nothing_of_the_old_stage_selectable()
    {
        await SignInAs(42);
        var stage2 = new StageDto(2, "MC", "Machining"); var failStage2 = true;
        _http.Respond = r => r.RequestUri!.AbsolutePath.EndsWith("/phenomena")
            ? Task.FromResult(r.RequestUri.AbsolutePath.Contains("/stages/2/") && failStage2 ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }))
            : Task.FromResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."));
        var vm = await OpenAs(new EntryDraftStore(), new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single();
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = stage2, ["machine"] = Machine });
        Assert.Empty(vm.Phenomena);
        Assert.Null(vm.SelectedPhenomenon);
        Assert.False(vm.CanSubmit && vm.SelectedPhenomenon is not null);
    }

    [Fact]
    public async Task U9_a_form_reset_while_its_confirmation_opens_gives_up_the_stored_id()
    {
        // Simulator seed 1686: the inspector left and came back while the confirmation page was still opening; the form was cleared
        // but kept the stored id. After "Record another", an identical genuine wheel was sent under that id and merged as a replay.
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42); ServeAndStore(server);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "2"; vm.Remarks = "wheel";
        var nav = new TaskCompletionSource(); _nav.HoldNext = nav;
        var saving = vm.SubmitAsync(); var a = vm.SubmissionId;
        vm.OnDisappearing(); await vm.OnAppearingAsync();                                 // leave and return while the page opens
        Assert.NotEqual(a, vm.SubmissionId);
        nav.SetResult(); await saving;
        var (_, args) = _nav.Calls.Last(c => c.Route == "confirmation");
        var page = new ConfirmationViewModel(_nav, _session, drafts); await page.OnNavigatedToAsync(args!); await page.RecordAnotherCommand.ExecuteAsync();
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "2"; vm.Remarks = "wheel";   // the identical genuine second wheel
        await vm.SubmitAsync();
        Assert.Equal(2, server.Stored.Count);
    }

    [Fact]
    public async Task U8_a_restart_at_receipt_capacity_keeps_a_receipt_whose_owner_has_not_seen_it()
    {
        var probe = new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, Guid.NewGuid(), Phen.Id, "3", "Bore A");
        var at = DateTimeOffset.UtcNow.AddDays(-2);
        string R(Guid id, int machine, string hash, int n) => $"{{\"Deployment\":\"\",\"OwnerUserId\":42,\"ShopId\":{Shop.Id},\"StageId\":{Stage.Id},\"MachineId\":{machine},\"PayloadHash\":\"{hash}\",\"SubmissionId\":\"{id}\",\"EntryId\":{n},\"PhenomenonName\":\"Cold Shot\",\"Quantity\":3,\"At\":\"{at.AddSeconds(n):O}\",\"V\":2}}";
        var receipts = new List<string> { R(probe.SubmissionId, Machine.Id, EntryDraftStore.Hash(probe), 1) };
        for (var i = 2; i <= EntryDraftStore.MaxRemembered + 1; i++) receipts.Add(R(Guid.NewGuid(), 77, "other|" + i, i));   // 2,001 in all
        var notice = $"{{\"Deployment\":\"\",\"OwnerUserId\":42,\"Text\":\"Entry #1: Cold Shot × 3 on M-05 was saved.\",\"At\":\"{at:O}\"}}";
        var json = $"{{\"Pending\":[],\"Answered\":[],\"Abandoned\":[],\"Version\":4,\"Receipts\":[{string.Join(",", receipts)}],\"Notices\":[{notice}]}}";
        var drafts = new EntryDraftStore(new MemoryStorage { Json = json });                     // the restart
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(Json(HttpStatusCode.Created, new CreateEntryResult(Saved(Guid.NewGuid()), false))));
        var dialogs = new QueueDialogs(false, true);
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "Bore A";
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.Contains("Already recorded", dialogs.Confirms);
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
    }
}
