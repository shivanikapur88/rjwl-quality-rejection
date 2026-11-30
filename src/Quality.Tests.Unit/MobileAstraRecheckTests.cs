using System.Net;
using System.Text.Json;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra (Codex) recheck at 918600a: pending saves keyed by their own id (a late answer cannot replace a newer save or
/// revive an abandoned one), namespaced by server, never purged by age, stored durably before sending; "Start a new rejection"
/// available right after a timeout.</summary>
public sealed partial class MobileViewModelTests
{
    private sealed class FailingStorage : IPendingSaveStorage
    {
        public string? Load() => null;
        public void Save(string json) => throw new IOException("disk full");
    }

    private static Guid PostedId(HttpRequestMessage r) => JsonDocument.Parse(r.Content!.ReadAsStringAsync().Result).RootElement.GetProperty("submissionId").GetGuid();

    [Fact]
    public async Task A_late_timeout_of_an_earlier_save_cannot_make_a_newer_save_be_stored_twice()
    {
        var a = await FormAsync();                                  // save A goes out on a slow network
        var gateA = new TaskCompletionSource<HttpResponseMessage>();
        var stored = new Dictionary<Guid, int>(); var answers = new Queue<bool>();   // true = answer lost
        var idA = a.SubmissionId;
        _http.Respond = PhenomenaThen(r =>
        {
            var id = PostedId(r);
            if (id == idA) return gateA.Task;                       // A: still on its way
            stored[id] = stored.GetValueOrDefault(id) + 1 == 1 ? 1 : stored[id];
            if (answers.Count > 0 && answers.Dequeue()) throw new TaskCanceledException("answer lost");
            return Task.FromResult(Json(HttpStatusCode.OK, new CreateEntryResult(Saved(id), true)));
        });
        var savingA = a.SubmitAsync();

        var form = new EntryFormViewModel(_api, _nav, _session, _drafts, _dialogs);    // reopened: shows A
        await form.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.Equal(idA, form.SubmissionId);
        await form.StartNewAsync();                                 // a DIFFERENT rejection: B
        var idB = form.SubmissionId;
        Assert.NotEqual(idA, idB);
        form.SelectedPhenomenon = form.Phenomena.Single(); form.QuantityText = "5";
        answers.Enqueue(true);
        await form.SubmitAsync();                                   // B stored, answer lost

        gateA.SetException(new TaskCanceledException("timeout"));  // A's late timeout arrives now
        await savingA;
        Assert.True(_drafts.IsPending(idA));                        // Astra tenth recheck: A is kept (it may never have been stored)
        Assert.True(_drafts.IsPending(idB));                        // and B is still the pending save

        _http.Calls.Clear();
        await form.SubmitAsync();                                   // retry B
        Assert.Equal(idB, PostedSubmissionId(_http.Calls.Single(c => c.Method == HttpMethod.Post).Body!));   // same id: replayed, not a 2nd entry
    }

    [Fact]
    public async Task Pending_saves_belong_to_their_server_and_are_kept_across_a_server_change()
    {
        var server = "https://plant-a.example";
        var drafts = new EntryDraftStore(new MemoryStorage()) { CurrentServer = () => server };
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = PhenomenaThen(_ => throw new TaskCanceledException("timeout"), _ => throw new HttpRequestException("offline"));
        var a = new EntryFormViewModel(_api, _nav, _session, drafts, _dialogs);
        await a.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        a.SelectedPhenomenon = a.Phenomena.Single(); a.QuantityText = "3"; a.Remarks = "on A";
        await a.SubmitAsync();                                      // unknown outcome on server A
        var idA = a.SubmissionId;

        server = "https://plant-b.example";                         // another deployment with the same numeric ids
        var onB = new EntryFormViewModel(_api, _nav, _session, drafts, _dialogs);
        await onB.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.NotEqual(idA, onB.SubmissionId);                     // A's save is never shown or sent on B
        Assert.Equal("", onB.Remarks);

        server = "https://plant-a.example";                         // back to A: still there, same id
        var backOnA = new EntryFormViewModel(_api, _nav, _session, drafts, _dialogs);
        await backOnA.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.Equal(idA, backOnA.SubmissionId);
        Assert.Equal("on A", backOnA.Remarks);
    }

    [Fact]
    public async Task An_unresolved_save_is_never_purged_by_age()
    {
        var now = DateTimeOffset.UtcNow;
        var storage = new MemoryStorage();
        var drafts = new EntryDraftStore(storage) { Now = () => now };
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = PhenomenaThen(_ => throw new TaskCanceledException("timeout"));
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, _dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3";
        await vm.SubmitAsync();
        now += TimeSpan.FromDays(8);
        var later = new EntryDraftStore(storage) { Now = () => now };   // and after a restart
        Assert.Equal(vm.SubmissionId, later.PendingFor(42, Shop.Id, Stage.Id, Machine.Id));
        _http.Calls.Clear();
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        await vm.SubmitAsync();                                     // the untouched form, 8 days later
        Assert.Equal(vm.SubmissionId, PostedSubmissionId(_http.Calls.Single(c => c.Method == HttpMethod.Post).Body!));
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_pending_save_cannot_be_stored_on_the_device()
    {
        var drafts = new EntryDraftStore(new FailingStorage());
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = PhenomenaThen(_ => Task.FromResult(Json(HttpStatusCode.Created, new CreateEntryResult(Saved(Guid.NewGuid()), false))));
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, _dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3";
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Contains("Not sent", vm.ErrorMessage);
        Assert.True(vm.SubmitCommand.CanExecute(null));             // the inspector can try again
    }

    [Fact]
    public async Task Start_a_new_rejection_is_available_right_after_a_timeout()
    {
        var vm = await FormAsync();
        _http.Respond = PhenomenaThen(_ => throw new TaskCanceledException("timeout"));
        await vm.SubmitAsync();
        Assert.True(vm.CanStartNew);
        Assert.False(vm.HasNotice);   // the button no longer depends on the notice banner (EntryFormPage.xaml)
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Quality.Mobile", "Pages", "EntryFormPage.xaml"));
        var button = xaml[xaml.LastIndexOf("<Button", xaml.IndexOf("StartNewCommand"))..xaml.IndexOf("/>", xaml.IndexOf("StartNewCommand"))];
        Assert.Contains("IsVisible=\"{Binding CanStartNew}\"", button);
        var before = xaml[..xaml.IndexOf("StartNewCommand")];
        Assert.True(before.LastIndexOf("</Border>") > before.LastIndexOf("HasNotice"), "the button must not be inside the notice banner");
    }

    [Fact]
    public void A_pending_save_stored_by_the_previous_version_is_kept_with_its_origin_unknown()
    {
        // Format written at 918600a: no "Server" and no "Abandoned".
        var id = Guid.NewGuid();
        var storage = new MemoryStorage { Json = $"{{\"Pending\":[{{\"UserId\":42,\"ShopId\":{Shop.Id},\"StageId\":{Stage.Id},\"MachineId\":{Machine.Id},\"SubmissionId\":\"{id}\",\"PhenomenonId\":9,\"QuantityText\":\"3\",\"Remarks\":\"\",\"SentAt\":\"2026-11-29T10:00:00+00:00\"}}],\"Answered\":[]}}" };
        var drafts = new EntryDraftStore(storage, new Settings { BaseUrl = "https://Plant-A.example/" });
        Assert.Equal(id, drafts.PendingFor(42, Shop.Id, Stage.Id, Machine.Id));   // still offered (for confirmation) ...
        Assert.Equal(EntryDraftStore.UnknownOrigin, drafts.AllPending.Single().Server);   // ... but its origin is NOT assumed (second recheck)
    }

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "src", "Quality.Mobile"))) d = d.Parent;
        return d!.FullName;
    }
}
