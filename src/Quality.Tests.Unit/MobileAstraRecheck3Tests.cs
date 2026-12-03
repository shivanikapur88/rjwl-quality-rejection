using System.Net;
using System.Security.Authentication;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra (Codex) third recheck at 2be0c24: overlapping attempts of one id; the session-expiry draft bound to its
/// server; records of the c97df79 format (path case lost) treated as origin unknown.</summary>
public sealed partial class MobileViewModelTests
{
    [Fact]
    public async Task A_late_certificate_failure_cannot_erase_a_newer_attempt_that_may_have_been_stored()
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

        var b = await OpenFormAsync(drafts);                        // reopened: same id (not recorded yet)
        Assert.Equal(a.SubmissionId, b.SubmissionId);
        server.LoseNextAnswer = true;
        await b.SubmitAsync();                                      // attempt 2: stored, answer lost
        Assert.Single(server.Stored);

        first.SetException(new HttpRequestException("The SSL connection could not be established.", new AuthenticationException("bad certificate")));
        await savingA;                                              // attempt 1 fails late: certainly not delivered BY IT
        Assert.True(drafts.IsPending(a.SubmissionId));              // ... but attempt 2 may have been: the id is kept

        var reopened = await OpenFormAsync(new EntryDraftStore(storage));   // restart, same machine
        Assert.Contains("was recorded as entry #1", reopened.Notice);
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task A_session_expiry_draft_is_only_resumed_on_its_own_server()
    {
        var server = "https://plant-a.example";
        var drafts = new EntryDraftStore(new MemoryStorage()) { CurrentServer = () => server };
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = PhenomenaThen(_ => Task.FromResult(Problem(HttpStatusCode.Unauthorized, "token_expired", "expired")));
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, _dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "on A";
        await vm.SubmitAsync();                                     // session expired: draft kept
        server = "https://plant-b.example";                         // signed out, switched to B, same numeric user id
        Assert.Null(drafts.Peek(42));
        Assert.Null(drafts.Take(42));
        server = "https://plant-a.example";                         // back on A: still there
        Assert.Equal("on A", drafts.Peek(42)!.Remarks);
    }

    [Theory]
    [InlineData("https://plant.example/line", true)]               // c97df79 stored the path lowercased: origin unknown
    [InlineData("https://plant.example", true)]                    // host only too (Astra fourth recheck: c97df79 could have assigned it)
    public void Records_of_the_c97df79_format_with_a_path_have_an_unknown_origin(string storedServer, bool unknown)
    {
        var id = Guid.NewGuid();
        var json = $"{{\"Pending\":[{{\"UserId\":42,\"ShopId\":1,\"StageId\":1,\"MachineId\":5,\"SubmissionId\":\"{id}\",\"QuantityText\":\"3\",\"Remarks\":\"\",\"SentAt\":\"2026-11-29T10:00:00+00:00\",\"Server\":\"{storedServer}\"}}],\"Answered\":[],\"Abandoned\":[]}}";
        var drafts = new EntryDraftStore(new MemoryStorage { Json = json });
        Assert.Equal(unknown ? EntryDraftStore.UnknownOrigin : storedServer, drafts.AllPending.Single().Server);
    }

    [Fact]
    public void The_current_format_is_versioned_and_keeps_path_case()
    {
        var storage = new MemoryStorage();
        var drafts = new EntryDraftStore(storage) { CurrentServer = () => "https://plant.example/Line" };
        drafts.SetPending(new PendingSubmission(42, 1, 1, 5, Guid.NewGuid()));
        Assert.Contains("\"Version\":4", storage.Json);
        Assert.Equal("https://plant.example/Line", new EntryDraftStore(storage).AllPending.Single().Server);
    }
}
