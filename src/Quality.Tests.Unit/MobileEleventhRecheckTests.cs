using System.Net;
using System.Text.Json;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra's eleventh recheck at bd09dd3: one test per reproduced defect (H1–H8 high, M1–M3 and #10 medium).</summary>
public sealed partial class MobileViewModelTests
{
    /// <summary>Keeps every version of the saved state that was written, in order (to look between two writes).</summary>
    private sealed class VersionStorage : IPendingSaveStorage
    {
        public readonly List<string> Saves = new();
        public string? Load() => Saves.LastOrDefault();
        public void Save(string json) => Saves.Add(json);
    }

    private sealed class HoldAlertDialogs : IDialogs
    {
        public readonly TaskCompletionSource<bool> Hold = new(); public int Alerts;
        public async Task AlertAsync(string t, string m) { Alerts++; await Hold.Task; }
        public Task<bool> ConfirmAsync(string t, string m, string a, string c) => Task.FromResult(true);
        public Task<string?> PromptAsync(string t, string m, string a, string c, string? p = null, int n = 500) => Task.FromResult<string?>(null);
    }

    // A property, not a static field: Shop, Stage and Machine are initialised in another file of this partial class.
    private static Dictionary<string, object> MachineArgs => new() { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine };

    [Fact]
    public async Task H1_a_form_reused_through_a_new_query_never_posts_the_previous_inspectors_rejection()
    {
        var server = new FakeServer { LoseNextAnswer = true }; var drafts = new EntryDraftStore();
        await SignInAs(42);
        _http.Respond = server.Handle;
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "from 42";
        await vm.SubmitAsync();                                            // stored, its answer lost
        var a = vm.SubmissionId;
        vm.OnDisappearing(); await SignInAs(4);
        await vm.OnNavigatedToAsync(MachineArgs); await vm.OnAppearingAsync();   // Shell applies the query to the reused form
        Assert.Equal(("1", ""), (vm.QuantityText, vm.Remarks));            // 42's details are gone from 4's form
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Single(server.Stored);
        Assert.True(drafts.IsPending(a));                                  // 42's save is still 42's
    }

    [Fact]
    public void H2_two_identical_genuine_rejections_kept_on_the_phone_never_collapse_into_one()
    {
        var drafts = new EntryDraftStore(new MemoryStorage());
        var b1 = Guid.NewGuid(); var b2 = Guid.NewGuid();
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "2", "twin", b1, Interrupted: true, Pressed: true));
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "2", "twin", b2, Interrupted: true, Pressed: true));
        var send2 = new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, b2, Phen.Id, "2", "twin");
        // Simulator seed 1188 (fourteenth recheck): the other Save-pressed twin is asked about first ("a different rejection?") ...
        Assert.Equal(BeginSendResult.OtherPending, drafts.BeginSend(send2, out var asked, out _));
        Assert.Equal(b1, asked!.SubmissionId);
        // ... and, once the inspector said it is a different wheel, b2 is recorded without touching b1.
        Assert.Equal(BeginSendResult.Recorded, drafts.BeginSend(send2, new HashSet<Guid> { b1 }, out _));
        Assert.Contains(drafts.AllDrafts, d => d.SubmissionId == b1);       // the other wheel's entry is still kept
        drafts.DropKeptCopy(b2);
        Assert.Contains(drafts.AllDrafts, d => d.SubmissionId == b1);
    }

    [Fact]
    public async Task H3_sign_out_keeps_a_Save_pressed_entry_and_it_blocks_an_inspectors_server_change()
    {
        var settings = new Settings { BaseUrl = PlantA }; var drafts = new EntryDraftStore(new MemoryStorage(), settings);
        await SignInAsync();
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "17", "rejection B", Guid.NewGuid(), Interrupted: true, Pressed: true));
        drafts.Save(new EntryDraft(42, Shop, Stage, new MachineDto(6, "M-06", "Press 6"), null, "4", "typed only", Guid.NewGuid()));
        await new SettingsViewModel(_api, settings, _session, _nav, _dialogs, drafts).LogoutAsync();
        Assert.False(_session.IsAuthenticated);
        Assert.Contains(drafts.AllDrafts, d => d.Remarks == "rejection B");   // the confirmed rejection survives sign-out
        Assert.DoesNotContain(drafts.AllDrafts, d => d.Remarks == "typed only");   // a convenience copy does not
        await SignInAsync();
        var vm = new SettingsViewModel(_api, settings, _session, _nav, _dialogs, drafts) { ServerUrl = PlantB };
        await vm.SaveAsync();
        Assert.Equal(PlantA, settings.BaseUrl);
        Assert.Contains("Server not changed", vm.ErrorMessage);
    }

    [Fact]
    public async Task H4_a_lookup_finding_another_entry_under_the_id_never_settles_the_unsent_rejection()
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        var x = Guid.NewGuid();
        drafts.BeginSend(new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, x, Phen.Id, "17", "B", Server: ""), out _, out _);
        server.Stored[x] = Saved(x) with { Quantity = 2, Remarks = "another entry" };   // quantity 2 holds the id
        await SignInAs(42);
        _http.Respond = server.Handle;
        var vm = await OpenAs(drafts, new QueueDialogs());
        Assert.False(drafts.IsPending(x));
        var kept = Assert.Single(drafts.AllPending);
        Assert.Equal(("17", "B"), (kept.QuantityText, kept.Remarks));    // B is kept under a new id, not settled as stored
        Assert.DoesNotContain(drafts.AllReceipts, r => r.SubmissionId == x && r.PayloadHash == EntryDraftStore.Hash(kept with { SubmissionId = x }));
        Assert.Equal((kept.SubmissionId, "17"), (vm.SubmissionId, vm.QuantityText));
    }

    [Fact]
    public void H4_a_copy_under_an_id_settled_by_a_payload_mismatch_is_restored_as_its_own_entry()
    {
        var drafts = new EntryDraftStore(new MemoryStorage()); var x = Guid.NewGuid();
        var sent = new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, x, Phen.Id, "17", "B");
        drafts.BeginSend(sent, out _, out _);
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "5", "C typed over", x, Interrupted: true));
        Assert.True(drafts.SettleAndRekey(sent, Guid.NewGuid()));
        var c = drafts.AllDrafts.Single(d => d.Remarks == "C typed over");
        Assert.True(drafts.StoredWithOtherDetails(c));                     // not discarded as "already stored"
    }

    [Fact]
    public async Task H5_settlement_and_its_receipt_are_never_written_apart()
    {
        var storage = new VersionStorage(); var drafts = new EntryDraftStore(storage);
        await SignInAs(42);
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => post.Task);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "edge crack";
        var saving = vm.SubmitAsync(); var id = vm.SubmissionId;
        vm.OnDisappearing(); await SignInAs(4); await vm.OnAppearingAsync();
        var from = storage.Saves.Count;
        post.SetResult(Json(HttpStatusCode.Created, new CreateEntryResult(Saved(id), false)));
        await saving;
        foreach (var json in storage.Saves.Skip(from))
        {
            var doc = JsonDocument.Parse(json).RootElement;
            var pending = doc.GetProperty("Pending").EnumerateArray().Any(p => p.GetProperty("SubmissionId").GetGuid() == id);
            var receipt = doc.TryGetProperty("Receipts", out var rs) && rs.ValueKind == JsonValueKind.Array && rs.EnumerateArray().Any(r => r.GetProperty("SubmissionId").GetGuid() == id);
            Assert.True(pending || receipt, "a version of the file held neither the unsettled save nor its receipt");
        }
    }

    [Fact]
    public void H5_a_second_completion_for_the_same_id_changes_nothing_else()
    {
        var drafts = new EntryDraftStore(new MemoryStorage()); var x = Guid.NewGuid();
        var sent = new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, x, Phen.Id, "3", "edge crack");
        drafts.BeginSend(sent, out _, out _);
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "9", "other details", x, Interrupted: true));
        drafts.SettleStored(sent, Saved(x), receipt: false);
        drafts.SettleStored(sent, Saved(x), receipt: false);               // a second answer for the same id
        Assert.Contains(drafts.AllDrafts, d => d.Remarks == "other details");
    }

    [Fact]
    public async Task H6_a_receipt_written_by_PR_4_still_protects_its_copy_after_the_upgrade()
    {
        var a = Guid.NewGuid();
        var json = $"{{\"Pending\":[],\"Answered\":[],\"Abandoned\":[],\"Version\":4,\"Receipts\":[{{\"Deployment\":\"\",\"OwnerUserId\":42,\"ShopId\":{Shop.Id},\"StageId\":{Stage.Id},\"MachineId\":{Machine.Id},"
            + $"\"PayloadHash\":\"42|{Shop.Id}|{Stage.Id}|{Machine.Id}|{Phen.Id}|03|bore a\",\"SubmissionId\":\"{a}\",\"EntryId\":77,\"PhenomenonName\":\"Cold Shot\",\"Quantity\":3,\"At\":\"{DateTimeOffset.UtcNow:O}\"}}]}}";
        var drafts = new EntryDraftStore(new MemoryStorage { Json = json });
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var dialogs = new QueueDialogs(false, true);
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "Bore A";
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.Contains("Already recorded", dialogs.Confirms);
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task H8_a_confirmation_page_that_fails_to_open_cannot_swallow_a_genuine_repeat()
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore();
        await SignInAs(42);
        _http.Respond = server.Handle;
        var dialogs = new QueueDialogs(true);                              // the repeat is a DIFFERENT wheel: "Different: save it"
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "edge crack";
        var first = vm.SubmissionId;
        _nav.FailNext = true;
        await vm.SubmitAsync();
        Assert.NotEqual(first, vm.SubmissionId);                           // the stored id left the form
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "edge crack";
        await vm.SubmitAsync();
        Assert.Contains("Already recorded", dialogs.Confirms);             // asked: copy or a new rejection
        Assert.Equal(2, server.Stored.Count);                              // the genuine repeat is its own entry
    }

    [Fact]
    public async Task M1_a_phenomenon_refusal_answered_after_a_hand_over_shows_nothing_to_the_next_inspector()
    {
        await SignInAs(42);
        var post = new TaskCompletionSource<HttpResponseMessage>(); var list = new TaskCompletionSource<HttpResponseMessage>(); var calls = 0;
        _http.Respond = r => r.RequestUri!.AbsolutePath.EndsWith("/phenomena")
            ? (++calls == 1 ? Task.FromResult(Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen })) : list.Task)
            : post.Task;
        var vm = await OpenAs(new EntryDraftStore(), new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3";
        var saving = vm.SubmitAsync();
        post.SetResult(Problem(HttpStatusCode.BadRequest, "phenomenon_inactive", "This phenomenon is no longer active."));
        await Until(() => calls == 2);                                     // the refusal reloads the list (held)
        vm.OnDisappearing(); await SignInAs(4); await vm.OnAppearingAsync();
        list.SetResult(Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }));
        await saving;
        Assert.NotEqual("This phenomenon is no longer active.", vm.ErrorMessage);
    }

    [Fact]
    public async Task M1_an_older_shop_list_never_replaces_a_newer_one_on_Home()
    {
        await SignInAs(42);
        var older = new TaskCompletionSource<HttpResponseMessage>(); var n = 0;
        _http.Respond = _ => ++n == 1 ? older.Task : Task.FromResult(Json(HttpStatusCode.OK, new List<ShopDto> { new(2, "PRE", "Pre-treatment") }));
        var home = new HomeViewModel(_api, _nav, _session, new EntryDraftStore());
        var first = home.LoadAsync(); await Until(() => n == 1);
        await home.LoadAsync();
        older.SetResult(Json(HttpStatusCode.OK, new List<ShopDto> { Shop }));
        await first;
        Assert.Equal("PRE", Assert.Single(home.Shops).ShopCode);
    }

    [Fact]
    public async Task M1_a_signed_out_alert_answered_after_someone_signed_in_navigates_nobody()
    {
        var settings = new Settings { BaseUrl = PlantA }; await SignInAsync();
        var dialogs = new HoldAlertDialogs();
        var vm = new SettingsViewModel(_api, settings, _session, _nav, dialogs, new EntryDraftStore(null, settings)) { ServerUrl = PlantB };
        var saving = vm.SaveAsync();
        await Until(() => dialogs.Alerts == 1);
        await SignInAs(4);
        _nav.Calls.Clear();
        dialogs.Hold.TrySetResult(true);
        await saving;
        Assert.DoesNotContain(_nav.Calls, c => c.Route.Contains("login", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task M2_a_refusal_notice_says_kept_when_the_entry_was_kept_on_hand_over()
    {
        var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42);
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => post.Task);
        var vm = await OpenAs(drafts, _dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "on M-05";
        var saving = vm.SubmitAsync();
        vm.OnDisappearing(); await SignInAs(4); await vm.OnAppearingAsync();   // 42's typing is kept as 42's entry
        post.SetResult(Problem(HttpStatusCode.Conflict, "machine_inactive", "This machine is no longer active."));
        await saving;
        Assert.Contains(drafts.AllDrafts, d => d.Remarks == "on M-05");
        Assert.Contains(drafts.TakeNotices(42), n => n.Text.Contains("It is kept on this phone"));
    }

    [Fact]
    public async Task M3_test_connection_on_a_fresh_handset_shows_its_result()
    {
        var settings = new Settings { BaseUrl = "" };
        _http.Respond = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"status\":\"ok\"}") });
        var vm = new SettingsViewModel(_api, settings, _session, _nav, _dialogs, new EntryDraftStore(null, settings)) { ServerUrl = PlantA };
        await vm.TestAsync();
        Assert.True(vm.HasInfo || vm.ErrorMessage is not null, "no result was shown");
    }

    [Fact]
    public async Task S14_editing_away_from_a_save_never_stored_and_typing_it_again_asks_instead_of_merging()
    {
        // Simulator seed 34: a save the server certainly never stored ("busy") stays pending under its id; the inspector edits the form
        // away from it and later types the same details again. Equal details do not prove it is the same wheel: the app asks.
        var server = new FakeServer(); var fail = true; var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42);
        _http.Respond = r => fail && r.Method == HttpMethod.Post ? Task.FromResult(Problem(HttpStatusCode.Conflict, "busy", "The server is busy.")) : server.Handle(r);
        var dialogs = new QueueDialogs(true);                                     // "Different: save it"
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();
        var a = vm.SubmissionId;
        Assert.True(drafts.IsPending(a));
        vm.QuantityText = "4";                                                    // edited away from the unsent save
        Assert.NotEqual(a, vm.SubmissionId);
        vm.QuantityText = "3";                                                    // the same details again: another wheel?
        fail = false;
        await vm.SubmitAsync();
        Assert.Contains("Earlier save on this machine", dialogs.Confirms);
        Assert.False(server.Stored.ContainsKey(a));                               // the earlier save was not sent as this one
        Assert.True(drafts.IsPending(a));                                         // and it is still kept
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task S14_an_edit_made_while_the_save_was_on_its_way_takes_a_fresh_id_when_it_is_refused()
    {
        // Simulator seed 513: the inspector edited the form while the save was on its way; the server then answered "busy" (not
        // stored). The form no longer shows that save, so it must not keep its id: the same details typed again are asked about.
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42);
        var answer = new TaskCompletionSource<HttpResponseMessage>(); var fail = true;
        _http.Respond = r => fail && r.Method == HttpMethod.Post ? answer.Task : server.Handle(r);
        var dialogs = new QueueDialogs(true);                                     // "Different: save it"
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        var saving = vm.SubmitAsync();
        var a = vm.SubmissionId;
        vm.Remarks = "another";                                                   // edited while the save is on its way
        answer.SetResult(Problem(HttpStatusCode.Conflict, "busy", "The server is busy."));
        await saving;
        Assert.True(drafts.IsPending(a));
        Assert.NotEqual(a, vm.SubmissionId);
        vm.Remarks = "wheel"; fail = false;
        await vm.SubmitAsync();
        Assert.Contains("Earlier save on this machine", dialogs.Confirms);
        Assert.False(server.Stored.ContainsKey(a));
        Assert.True(drafts.IsPending(a));
    }

    [Fact]
    public async Task S15_a_kept_entry_is_never_restored_over_what_the_inspector_typed()
    {
        // Simulator seed 1676: the kept entry waited for the phenomenon list; the inspector typed a genuinely new rejection with the
        // same details; when the list arrived, the kept entry replaced the form (and its id), merging the two rejections.
        var drafts = new EntryDraftStore(new MemoryStorage()); var k = Guid.NewGuid();
        await SignInAs(42);
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "1", "T1", k, Interrupted: true, Pressed: true));
        var failList = true;
        _http.Respond = r => r.RequestUri!.AbsolutePath.EndsWith("/phenomena")
            ? Task.FromResult(failList ? Problem(HttpStatusCode.ServiceUnavailable, "unavailable", "Down.") : Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }))
            : Task.FromResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."));
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, new QueueDialogs());
        await vm.OnNavigatedToAsync(MachineArgs); await vm.OnAppearingAsync();
        Assert.True(vm.CanEdit);
        vm.SelectedPhenomenon = Phen; vm.QuantityText = "1"; vm.Remarks = "T1";   // the new wheel, typed while the list is down
        var mine = vm.SubmissionId;
        failList = false;
        await vm.LoadPhenomenaAsync();                                             // the list arrives (retry)
        Assert.Equal(mine, vm.SubmissionId);                                       // the typed entry keeps its own id
        Assert.Equal("T1", vm.Remarks);
        Assert.Contains(drafts.AllDrafts, d => d.SubmissionId == k);              // the kept entry is still on the phone
    }

    [Fact]
    public async Task R10_a_slow_phenomenon_list_keeps_the_form_read_only_when_an_earlier_save_is_known()
    {
        var drafts = new EntryDraftStore(new MemoryStorage { Json = PendingJson(Guid.NewGuid(), "", 4) });   // an earlier save, read from the phone
        await SignInAs(42);
        var list = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = r => r.RequestUri!.AbsolutePath.EndsWith("/phenomena") ? list.Task : Task.FromResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."));
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, new QueueDialogs());
        var opening = vm.OnNavigatedToAsync(MachineArgs);
        await Task.Yield();
        Assert.False(vm.CanEdit);
        vm.SearchText = "B typed early";
        Assert.Equal("", vm.SearchText ?? "");
        list.SetResult(Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }));
        await opening;
    }
}
