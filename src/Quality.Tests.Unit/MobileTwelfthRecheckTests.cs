using System.Net;
using System.Text.Json;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra's twelfth recheck at b6b5e48: one test per reproduced defect (findings 1–5 high, 6–8 medium).</summary>
public sealed partial class MobileViewModelTests
{
    private void ServeAndStore(FakeServer server) => _http.Respond = r => r.RequestUri!.AbsolutePath.Contains("/by-submission/") || r.Method == HttpMethod.Post
        || r.RequestUri.AbsolutePath.EndsWith("/phenomena") ? server.Handle(r) : Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

    [Fact]
    public async Task T1_a_process_death_before_the_confirmation_appears_cannot_let_a_re_entry_duplicate()
    {
        // Save A normally; the server stores it; the app dies while the confirmation page is opening. The file must protect A.
        foreach (var genuineB in new[] { false, true })
        {
            var server = new FakeServer(); var storage = new VersionStorage(); var drafts = new EntryDraftStore(storage);
            await SignInAs(42); ServeAndStore(server);
            var vm = await OpenAs(drafts, new QueueDialogs());
            vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
            _nav.HoldNext = new TaskCompletionSource();
            var saving = vm.SubmitAsync();
            await Task.Yield();
            Assert.Single(server.Stored);
            var atDeath = storage.Saves.Last();                                           // the process dies here
            var restarted = new EntryDraftStore(new VersionStorage { Saves = { atDeath } });
            var dialogs = genuineB ? new QueueDialogs(true) : new QueueDialogs(false, true);   // B: "Different: save it"; A: "No", discard
            var again = await OpenAs(restarted, dialogs);
            again.SelectedPhenomenon = again.Phenomena.Single(); again.QuantityText = "3"; again.Remarks = "wheel";
            await again.SubmitAsync();
            Assert.NotEmpty(dialogs.Confirms);                                            // asked, never silently sent
            Assert.Equal(genuineB ? 2 : 1, server.Stored.Count);
            _nav.HoldNext = null;
        }
    }

    [Fact]
    public async Task T1_after_the_confirmation_is_on_screen_an_identical_new_wheel_is_not_questioned()
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42); ServeAndStore(server);
        var dialogs = new QueueDialogs();
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();                                                           // the confirmation opened
        // Astra thirteenth recheck: navigation returning is not proof the inspector saw it; the page's own action acknowledges.
        Assert.Single(drafts.AllReceipts);
        var (route, args) = _nav.Calls.Last(); Assert.Equal("confirmation", route);
        var page = new ConfirmationViewModel(_nav, _session, drafts); await page.OnNavigatedToAsync(args!); await page.OnAppearingAsync();
        await page.RecordAnotherCommand.ExecuteAsync();
        Assert.Empty(drafts.AllReceipts);                                                 // seen and left: an ordinary receipt is dropped
        vm.Reset(); vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();
        Assert.Empty(dialogs.Confirms);
        Assert.Equal(2, server.Stored.Count);
    }

    [Fact]
    public void T2_a_kept_entry_from_before_the_Pressed_flag_survives_sign_out_and_counts_as_unresolved()
    {
        // A file written by PR #5: kept entries have no Pressed field (and the file no DraftFormat).
        var settings = new Settings { BaseUrl = PlantA };
        var writer = new MemoryStorage(); var old = new EntryDraftStore(writer, settings);
        old.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "17", "rejection B", Guid.NewGuid(), Interrupted: true, Pressed: true));
        var node = System.Text.Json.Nodes.JsonNode.Parse(writer.Json!)!.AsObject();
        node.Remove("DraftFormat");
        foreach (var d in node["Drafts"]!.AsArray()) d!.AsObject().Remove("Pressed");
        var legacy = node.ToJsonString();
        Assert.DoesNotContain("Pressed", legacy);
        var drafts = new EntryDraftStore(new MemoryStorage { Json = legacy }, settings);
        Assert.True(drafts.UnresolvedOnCurrentServer() >= 1);                            // blocks an inspector's server change
        drafts.Clear(42);                                                                 // what sign-out does
        Assert.Contains(drafts.AllDrafts, d => d.Remarks == "rejection B");
    }

    [Fact]
    public async Task T3_an_edit_away_and_back_while_the_save_is_on_its_way_never_merges_a_genuine_twin()
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42);
        var answer = new TaskCompletionSource<HttpResponseMessage>(); var hold = true;
        _http.Respond = r => hold && r.Method == HttpMethod.Post ? answer.Task : server.Handle(r);
        var dialogs = new QueueDialogs(true);                                             // "Different: save it"
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        var saving = vm.SubmitAsync(); var a = vm.SubmissionId;
        vm.Remarks = "something else"; vm.Remarks = "wheel";                              // away and back BEFORE the answer
        answer.SetResult(Problem(HttpStatusCode.TooManyRequests, "rate_limited", "Too many requests."));
        await saving;
        Assert.True(drafts.IsPending(a));
        Assert.NotEqual(a, vm.SubmissionId);
        hold = false;
        await vm.SubmitAsync();                                                           // the identical second wheel
        Assert.Contains("Earlier save on this machine", dialogs.Confirms);
        Assert.False(server.Stored.ContainsKey(a));
        Assert.True(drafts.IsPending(a));                                                 // A still to be finished: two wheels, two ids
    }

    [Fact]
    public async Task T4_a_failed_rekey_write_followed_by_an_unrelated_write_leaves_one_record_for_one_rejection()
    {
        var storage = new CountingStorage(); var drafts = new EntryDraftStore(storage);
        await SignInAs(42);
        _http.Respond = PhenomenaThen(r => { storage.FailSaves = 1; return Task.FromResult(Problem(HttpStatusCode.Conflict, "submission_payload_mismatch", "Other details.")); });
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "17"; vm.Remarks = "B";
        await vm.SubmitAsync(); var a = drafts.AllPending.Single().SubmissionId;
        Assert.Equal(a, vm.SubmissionId);                                                 // nothing changed: the form keeps the old id
        drafts.AddNotice(7, "an unrelated notice");                                       // an unrelated successful write
        var restarted = new EntryDraftStore(new MemoryStorage { Json = storage.Json });
        var p = Assert.Single(restarted.AllPending);
        Assert.Equal((a, "17", "B"), (p.SubmissionId, p.QuantityText, p.Remarks));
    }

    [Fact]
    public async Task T5_a_refusal_answered_while_nobody_is_signed_in_tells_its_owner()
    {
        var settings = new Settings(); var drafts = new EntryDraftStore(new MemoryStorage(), settings);
        await SignInAs(42);
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => post.Task);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        var saving = vm.SubmitAsync();
        vm.OnDisappearing();
        await new SettingsViewModel(_api, settings, _session, _nav, _dialogs, drafts).LogoutAsync();
        Assert.False(_session.IsAuthenticated);
        post.SetResult(Problem(HttpStatusCode.Conflict, "machine_inactive", "The machine is no longer active."));
        await saving;
        Assert.Contains(drafts.AllNotices, n => n.OwnerUserId == 42 && n.Text.Contains("NOT saved") && n.Text.Contains("no longer active"));
        Assert.Null(vm.ErrorMessage);                                                     // nothing on a form nobody is using
    }

    [Fact]
    public async Task T6_a_late_phenomenon_list_never_replaces_the_current_stages_list()
    {
        var stage2 = new StageDto(2, "MC", "Machining"); var phen2 = new PhenomenonDto(19, "MC-019", "Bore oversize");
        var first = new TaskCompletionSource<HttpResponseMessage>(); var calls = 0;
        await SignInAs(42);
        _http.Respond = r => r.RequestUri!.AbsolutePath.EndsWith("/phenomena")
            ? (Interlocked.Increment(ref calls) == 1 ? first.Task : Task.FromResult(Json(HttpStatusCode.OK, new List<PhenomenonDto> { phen2 })))
            : Task.FromResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."));
        var vm = new EntryFormViewModel(_api, _nav, _session, new EntryDraftStore(), new QueueDialogs());
        var opening = vm.OnNavigatedToAsync(MachineArgs);                                 // inspector 42, stage 1: list held
        vm.OnDisappearing(); await SignInAs(4);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = stage2, ["machine"] = Machine });
        Assert.Equal(new[] { phen2.Id }, vm.Phenomena.Select(x => x.Id));
        first.SetResult(Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }));        // the old answer arrives
        await opening;
        Assert.Equal(new[] { phen2.Id }, vm.Phenomena.Select(x => x.Id));
    }

    [Fact]
    public async Task T7_a_confirmation_that_fails_after_a_hand_over_tells_the_owner_not_the_next_inspector()
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42); ServeAndStore(server);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        var nav = new TaskCompletionSource(); _nav.HoldNext = nav;
        var saving = vm.SubmitAsync(); var a = vm.SubmissionId;
        vm.OnDisappearing(); await SignInAs(4); await vm.OnAppearingAsync();               // handed over while the page opens
        nav.SetException(new InvalidOperationException("navigation failed"));
        await saving;
        Assert.DoesNotContain("saved as #", vm.ErrorMessage ?? "");
        Assert.Contains(drafts.AllNotices, n => n.OwnerUserId == 42 && n.Text.Contains("was saved"));
        Assert.Contains(drafts.AllReceipts, x => x.SubmissionId == a);                    // the receipt still protects a re-entry
    }

    [Fact]
    public async Task T8_the_receipt_limit_never_drops_the_receipt_an_open_copy_relies_on()
    {
        // 2,000 receipts; the oldest protects A on this machine. One more receipt is added while the copy is open.
        var probe = new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, Guid.NewGuid(), Phen.Id, "3", "Bore A");
        var at = DateTimeOffset.UtcNow.AddDays(-1);
        string R(Guid id, int machine, string hash, int n) => $"{{\"Deployment\":\"\",\"OwnerUserId\":42,\"ShopId\":{Shop.Id},\"StageId\":{Stage.Id},\"MachineId\":{machine},\"PayloadHash\":\"{hash}\",\"SubmissionId\":\"{id}\",\"EntryId\":{n},\"PhenomenonName\":\"Cold Shot\",\"Quantity\":3,\"At\":\"{at.AddSeconds(n):O}\",\"V\":2}}";
        var receipts = new List<string> { R(probe.SubmissionId, Machine.Id, EntryDraftStore.Hash(probe), 1) };
        for (var i = 2; i <= EntryDraftStore.MaxRemembered; i++) receipts.Add(R(Guid.NewGuid(), 77, "other|" + i, i));
        var drafts = new EntryDraftStore(new MemoryStorage { Json = $"{{\"Pending\":[],\"Answered\":[],\"Abandoned\":[],\"Version\":4,\"Receipts\":[{string.Join(",", receipts)}]}}" });
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(Json(HttpStatusCode.Created, new CreateEntryResult(Saved(Guid.NewGuid()), false))));
        var dialogs = new QueueDialogs(false, true);
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "Bore A";     // the open copy
        drafts.RecordReceipt(new PendingSubmission(42, Shop.Id, Stage.Id, 77, Guid.NewGuid(), Phen.Id, "1", "x"), 99999, "Cold Shot", 1);
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.Contains("Already recorded", dialogs.Confirms);
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
    }
}
