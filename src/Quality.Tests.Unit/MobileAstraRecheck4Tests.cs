using System.Net;
using System.Security.Authentication;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra (Codex) fourth recheck at fc01691: refusals only end their own attempt; saves loaded after a restart may
/// have been delivered; a failed outcome write keeps the protection; the session-expiry draft follows the server of its
/// request; an unreadable recovery file blocks sending and is never overwritten.</summary>
public sealed partial class MobileViewModelTests
{
    /// <summary>Storage whose Save fails while <see cref="FailSaves"/> is set, and whose Load fails while <see cref="FailLoads"/> is set.</summary>
    private sealed class FlakyStorage : IPendingSaveStorage
    {
        public string? Json; public bool FailSaves, FailLoads; public int Saves;
        public string? Load() => FailLoads ? throw new IOException("unreadable") : Json;
        public void Save(string json) { if (FailSaves) throw new IOException("disk full"); Json = json; Saves++; }
    }

    [Fact]
    public async Task A_late_retryable_409_cannot_erase_a_newer_attempt_that_may_have_been_stored()
    {
        var storage = new MemoryStorage(); var server = new FakeServer();
        var drafts = new EntryDraftStore(storage);
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        var first = new TaskCompletionSource<HttpResponseMessage>(); var firstSent = false;
        _http.Respond = r =>
        {
            if (r.Method == HttpMethod.Post && !firstSent) { firstSent = true; return first.Task; }   // attempt 1: held open
            return server.Handle(r);
        };
        var a = await OpenFormAsync(drafts);
        a.SelectedPhenomenon = a.Phenomena.Single(); a.QuantityText = "3";
        var savingA = a.SubmitAsync();
        var b = await OpenFormAsync(drafts);
        server.LoseNextAnswer = true;
        await b.SubmitAsync();                                      // attempt 2 stored, answer lost
        first.SetResult(Problem(HttpStatusCode.Conflict, "concurrent_change", "Someone else was changing the same data. Please try again."));
        await savingA;                                              // attempt 1's late, retryable refusal
        Assert.True(drafts.IsPending(a.SubmissionId));
        var reopened = await OpenFormAsync(new EntryDraftStore(storage));
        Assert.Contains("was recorded as entry #1", reopened.Notice);
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task A_save_loaded_after_a_restart_may_have_been_delivered_and_a_refused_retry_keeps_it()
    {
        var storage = new MemoryStorage(); var server = new FakeServer();
        var drafts = new EntryDraftStore(storage);
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        var never = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = r => r.Method == HttpMethod.Post ? never.Task : server.Handle(r);
        var a = await OpenFormAsync(drafts);
        a.SelectedPhenomenon = a.Phenomena.Single(); a.QuantityText = "3";
        _ = a.SubmitAsync();                                        // the app is killed while this request is out
        var id = a.SubmissionId;

        var afterRestart = new EntryDraftStore(storage);
        Assert.True(afterRestart.AllPending.Single().MaybeDelivered);
        _http.Respond = r => r.Method == HttpMethod.Post
            ? Task.FromResult(Problem(HttpStatusCode.Conflict, "concurrent_change", "try again")) : server.Handle(r);
        var b = await OpenFormAsync(afterRestart);
        Assert.Equal(id, b.SubmissionId);
        await b.SubmitAsync();                                      // a retryable refusal of the retry ...
        Assert.True(afterRestart.IsPending(id));                    // ... keeps the id (the killed request may have been stored)
    }

    [Fact]
    public async Task A_failed_write_of_a_lost_answer_keeps_the_protection_in_memory()
    {
        var storage = new FlakyStorage(); var server = new FakeServer();
        var drafts = new EntryDraftStore(storage);
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        var first = new TaskCompletionSource<HttpResponseMessage>(); var posts = 0;
        _http.Respond = r =>
        {
            if (r.Method != HttpMethod.Post) return server.Handle(r);
            if (++posts == 1) return first.Task;
            storage.FailSaves = true;                               // the pre-send write succeeded; the outcome write will fail
            return server.Handle(r);
        };
        var a = await OpenFormAsync(drafts);
        a.SelectedPhenomenon = a.Phenomena.Single(); a.QuantityText = "3";
        var savingA = a.SubmitAsync();
        var b = await OpenFormAsync(drafts);
        server.LoseNextAnswer = true;
        await b.SubmitAsync();                                      // stored, answer lost, and "maybe delivered" not written
        storage.FailSaves = false;                                  // writing works again
        first.SetException(new HttpRequestException("ssl", new AuthenticationException("bad certificate")));
        await savingA;                                              // attempt 1's late certificate failure
        Assert.True(drafts.IsPending(a.SubmissionId));              // still protected (the unwritten mark was kept in memory)
    }

    [Fact]
    public async Task A_late_401_after_a_server_switch_keeps_the_draft_with_the_server_it_was_sent_to()
    {
        var server = "https://plant-a.example";
        var drafts = new EntryDraftStore(new MemoryStorage()) { CurrentServer = () => server };
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => gate.Task);
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, _dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "on A";
        var saving = vm.SubmitAsync();
        server = "https://plant-b.example";                         // switched while the request was out
        gate.SetResult(Problem(HttpStatusCode.Unauthorized, "token_expired", "expired"));
        await saving;
        Assert.Null(drafts.Peek(42));                               // not resumed on B
        server = "https://plant-a.example";
        Assert.Equal("on A", drafts.Peek(42)!.Remarks);             // kept for A
    }

    [Fact]
    public async Task An_unreadable_recovery_file_blocks_sending_and_is_never_overwritten()
    {
        var id = Guid.NewGuid();
        var storage = new FlakyStorage
        {
            FailLoads = true,
            Json = $"{{\"Pending\":[{{\"UserId\":42,\"ShopId\":{Shop.Id},\"StageId\":{Stage.Id},\"MachineId\":{Machine.Id},\"SubmissionId\":\"{id}\",\"PhenomenonId\":9,\"QuantityText\":\"3\",\"Remarks\":\"kept\",\"SentAt\":\"2026-11-29T10:00:00+00:00\",\"Server\":\"\"}}],\"Answered\":[],\"Abandoned\":[],\"Version\":4}}",
        };
        var drafts = new EntryDraftStore(storage);
        Assert.True(drafts.LoadFailed);
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = PhenomenaThen(_ => Task.FromResult(Json(HttpStatusCode.Created, new CreateEntryResult(Saved(Guid.NewGuid()), false))));
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, _dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3";
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);   // nothing sent
        Assert.Contains("could not be read", vm.ErrorMessage);
        Assert.Equal(0, storage.Saves);                             // the unreadable file was not overwritten

        storage.FailLoads = false;                                  // readable again (e.g. after a restart)
        Assert.Equal(id, drafts.PendingFor(42, Shop.Id, Stage.Id, Machine.Id));   // its save is back, still protected
    }
}
