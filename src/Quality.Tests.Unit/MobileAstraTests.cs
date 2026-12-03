using System.Net;
using System.Text.Json;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra (Codex) review: one stored entry after a lost acknowledgement, a shift break and an app restart; unanswered
/// saves persisted on the device and settled by asking the server; an explicit way to start a genuinely new rejection.</summary>
public sealed partial class MobileViewModelTests
{
    private sealed class MemoryStorage : IPendingSaveStorage
    {
        public string? Json;
        public string? Load() => Json;
        public void Save(string json) => Json = json;
    }

    /// <summary>A small fake server that STORES entries by submission id (a replay returns the stored one, like the real API).</summary>
    private sealed class FakeServer
    {
        public readonly Dictionary<Guid, EntryDto> Stored = new();
        public bool LoseNextAnswer;
        public async Task<HttpResponseMessage> Handle(HttpRequestMessage r)
        {
            var path = r.RequestUri!.AbsolutePath;
            if (path.EndsWith("/phenomena")) return Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen });
            if (path.Contains("/by-submission/"))
            {
                var id = Guid.Parse(path[(path.LastIndexOf('/') + 1)..]);
                return Stored.TryGetValue(id, out var e) ? Json(HttpStatusCode.OK, e) : Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry.");
            }
            if (r.Method == HttpMethod.Post && path == "/api/rejection-entries")
            {
                var body = JsonDocument.Parse(await r.Content!.ReadAsStringAsync()).RootElement;
                var id = body.GetProperty("submissionId").GetGuid();
                var replay = Stored.ContainsKey(id);
                // The server keeps what was POSTED (phenomenon, quantity, remarks), as the real one does.
                if (!replay) Stored[id] = Saved(id) with { Id = Stored.Count + 1, Quantity = body.GetProperty("quantity").GetInt32(),
                    PhenomenonId = body.GetProperty("phenomenonId").GetInt32(),
                    Remarks = body.TryGetProperty("remarks", out var rm) && rm.ValueKind == JsonValueKind.String ? rm.GetString() : null };
                if (LoseNextAnswer) { LoseNextAnswer = false; throw new TaskCanceledException("answer lost"); }
                return Json(replay ? HttpStatusCode.OK : HttpStatusCode.Created, new CreateEntryResult(Stored[id], replay));
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private async Task<EntryFormViewModel> OpenFormAsync(EntryDraftStore drafts)
    {
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, _dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        return vm;
    }

    [Fact]
    public async Task Lost_answer_then_shift_break_and_app_restart_leaves_exactly_one_stored_entry()
    {
        var storage = new MemoryStorage(); var server = new FakeServer();
        var now = DateTimeOffset.UtcNow;
        var drafts = new EntryDraftStore(storage) { Now = () => now };
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = server.Handle;
        var vm = await OpenFormAsync(drafts);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3";
        server.LoseNextAnswer = true;
        await vm.SubmitAsync();                                   // stored on the server, answer lost
        Assert.Single(server.Stored);

        now += TimeSpan.FromMinutes(45);                          // shift break
        var afterRestart = new EntryDraftStore(storage) { Now = () => now };   // app closed and reopened: memory gone, storage kept
        var reopened = await OpenFormAsync(afterRestart);
        Assert.Contains("was recorded as entry #1", reopened.Notice);
        Assert.Null(reopened.SelectedPhenomenon);                 // nothing to re-send: the form is empty for a NEW rejection
        Assert.Single(server.Stored);

        // Even an inspector who saves the untouched (empty) form cannot: no phenomenon is selected.
        await reopened.SubmitAsync();
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task A_save_that_never_arrived_is_sent_once_after_an_app_restart()
    {
        var storage = new MemoryStorage(); var server = new FakeServer();
        var drafts = new EntryDraftStore(storage);
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = r => r.Method == HttpMethod.Post ? throw new HttpRequestException("no network") : server.Handle(r);
        var vm = await OpenFormAsync(drafts);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3";
        await vm.SubmitAsync();                                   // never reached the server
        var id = vm.SubmissionId;

        _http.Respond = server.Handle;
        var reopened = await OpenFormAsync(new EntryDraftStore(storage));   // after a restart
        Assert.Equal(id, reopened.SubmissionId);
        Assert.Equal("3", reopened.QuantityText);
        Assert.Contains("is not recorded", reopened.Notice);
        await reopened.SubmitAsync();
        await reopened.SubmitAsync();                             // a nervous double save
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task Start_a_new_rejection_gives_a_new_id_and_keeps_the_earlier_unknown_save()
    {
        var vm = await FormAsync();
        _http.Respond = PhenomenaThen(_ => throw new TaskCanceledException("timeout"), _ => throw new HttpRequestException("offline"));
        await vm.SubmitAsync();
        var id = vm.SubmissionId;
        Assert.True(vm.CanStartNew);
        await vm.StartNewAsync();                                 // confirmed in the dialog
        Assert.NotEqual(id, vm.SubmissionId);
        Assert.Null(vm.SelectedPhenomenon);
        Assert.False(vm.CanStartNew);
        Assert.Equal(id, _drafts.PendingFor(42, Shop.Id, Stage.Id, Machine.Id));   // Astra tenth recheck: never dropped by Start new
    }
}
