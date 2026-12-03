using System.Net;
using System.Text.Json;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra seventh recheck at 7eb28a5: a dismissed legacy-origin prompt sends nothing; Save stays bound to its inspector,
/// server and form; one payload is stored and posted; "different rejection" decisions belong to one entry.</summary>
public sealed partial class MobileViewModelTests
{
    private static HttpResponseMessage Unavailable() => new(HttpStatusCode.ServiceUnavailable);

    [Fact]
    public async Task Dismissing_the_legacy_origin_prompt_sends_nothing_and_keeps_the_earlier_save()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[a] = Saved(a) with { Remarks = "from A" };                                // already stored; its record is from before the update
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 1) };
        var drafts = new EntryDraftStore(storage) { CurrentServer = () => "https://plant-a.example" };
        _http.Respond = r => r.RequestUri!.AbsolutePath.Contains("/by-submission/") ? Task.FromResult(Unavailable()) : server.Handle(r);
        var dialogs = new QueueDialogs();                           // every dialog dismissed
        var vm = await FormWithB(drafts, dialogs);                  // re-entered while the record was unreadable
        storage.FailLoads = 0;
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Single(server.Stored);
        var kept = drafts.AllPending.Single(p => p.SubmissionId == a);
        Assert.Equal(EntryDraftStore.UnknownOrigin, kept.Server);   // not declined: still offered on this server
        Assert.Null(kept.DeclinedServers);
        Assert.Equal("17", vm.QuantityText);
        var asked = dialogs.Confirms.Count;
        await vm.SubmitAsync();                                     // asked again, never sent silently
        Assert.True(dialogs.Confirms.Count > asked);
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task A_sign_in_or_server_change_during_the_check_sends_nothing_and_keeps_the_entry()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[a] = Saved(a) with { Remarks = "from A" };
        var here = "https://plant-a.example";
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, here, 4) };
        var drafts = new EntryDraftStore(storage) { CurrentServer = () => here };
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = r => r.RequestUri!.AbsolutePath.Contains("/by-submission/") ? gate.Task : server.Handle(r);
        var vm = await FormWithB(drafts, new QueueDialogs(true));   // the inspector would answer "Different"
        storage.FailLoads = 0;
        _http.Calls.Clear();
        var saving = vm.SubmitAsync();                              // inspector 42 on A: the lookup is held
        here = "https://plant-b.example";                           // switched to server B ...
        await _session.StartAsync(new LoginResponse("tok4", DateTime.UtcNow.AddHours(8), 4, "E4", "Other", "QualityInspector"));   // ... as inspector 4
        gate.SetResult(Json(HttpStatusCode.OK, Saved(a)));
        await saving;
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Contains("Not sent", vm.ErrorMessage);
        here = "https://plant-a.example";                           // the entry is kept for inspector 42 on A
        var kept = drafts.Peek(42);
        Assert.NotNull(kept);
        Assert.Equal("17", kept!.QuantityText);
        Assert.Equal("https://plant-a.example", kept.Server);
    }

    [Fact]
    public async Task The_quantity_stored_on_the_phone_is_the_quantity_posted()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();      // A not recorded
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = r => r.RequestUri!.AbsolutePath.Contains("/by-submission/") ? gate.Task
            : r.Method == HttpMethod.Post ? Task.FromResult(Unavailable()) : server.Handle(r);   // the answer is lost: stays pending
        var vm = await FormWithB(drafts, new QueueDialogs(true));   // "Different: save it"
        storage.FailLoads = 0;
        _http.Calls.Clear();
        var saving = vm.SubmitAsync();                              // pressed with 17
        vm.QuantityText = "23";                                     // edited while the lookup is pending
        gate.SetResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."));
        await saving;
        var post = _http.Calls.Single(c => c.Method == HttpMethod.Post);
        var postedId = PostedSubmissionId(post.Body!);
        var stored = drafts.AllPending.Single(p => p.SubmissionId == postedId);
        Assert.Equal(stored.QuantityText, PostedQuantity(post.Body!).ToString());   // one payload: phone and server agree
    }

    [Fact]
    public async Task A_different_rejection_decision_does_not_survive_Clear()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[a] = Saved(a) with { Remarks = "from A" };                                // A already stored
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = r => r.RequestUri!.AbsolutePath.Contains("/by-submission/") ? Task.FromResult(Unavailable())
            : r.Method == HttpMethod.Post ? Task.FromResult(new HttpResponseMessage((HttpStatusCode)429)) : server.Handle(r);
        var dialogs = new QueueDialogs(true);                       // B: "Different: save it"; later dialogs dismissed
        var vm = await FormWithB(drafts, dialogs);
        storage.FailLoads = 0;
        _http.Calls.Clear();
        await vm.SubmitAsync();                                     // B sent, refused (429: certainly not stored)
        Assert.Single(_http.Calls, c => c.Method == HttpMethod.Post);
        vm.Reset();                                                 // Clear: another entry
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "from A";   // A typed again
        var asked = dialogs.Confirms.Count;
        await vm.SubmitAsync();
        Assert.True(dialogs.Confirms.Count > asked);                // asked again about A
        Assert.Single(_http.Calls, c => c.Method == HttpMethod.Post);   // nothing more sent
        Assert.Single(server.Stored);
    }
}
