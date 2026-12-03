using System.Net;
using System.Text.Json;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra sixth recheck at 0ba2094: checking for another pending save and recording the outgoing one are one step; the
/// entry typed on the form is never replaced or cleared without the inspector's choice; a declined origin is not asked again.</summary>
public sealed partial class MobileViewModelTests
{
    /// <summary>Answers Confirm dialogs in order (then "No", like a dismissed dialog); records the titles.</summary>
    private sealed class QueueDialogs(params bool[] answers) : IDialogs
    {
        private readonly Queue<bool> _answers = new(answers);
        public readonly List<string> Confirms = new();
        public Task AlertAsync(string title, string message) => Task.CompletedTask;
        public Task<bool> ConfirmAsync(string t, string m, string a, string c) { Confirms.Add(t); return Task.FromResult(_answers.Count > 0 && _answers.Dequeue()); }
        public Task<string?> PromptAsync(string t, string m, string a, string c, string? p = null, int n = 500) => Task.FromResult<string?>(null);
    }

    /// <summary>Reads fail while <see cref="FailLoads"/> is above zero (one fewer each time).</summary>
    private sealed class CountingStorage : IPendingSaveStorage
    {
        public string? Json; public int FailLoads, FailSaves;
        /// <summary>Simulated process death: after this many more writes the file stops changing (the app thinks they succeeded);
        /// -1 = off. The next restart then loads the file as it was at that moment.</summary>
        public int FreezeAfter = -1;
        public bool Frozen => FreezeAfter == 0;
        public string? Load() { if (FailLoads > 0) { FailLoads--; throw new IOException("unreadable"); } return Json; }
        public void Save(string json) { if (FailSaves > 0) { FailSaves--; throw new IOException("disk full"); } if (FreezeAfter == 0) return; if (FreezeAfter > 0) FreezeAfter--; Json = json; }
    }

    private static int PostedQuantity(string body) => JsonDocument.Parse(body).RootElement.GetProperty("quantity").GetInt32();

    private async Task<EntryFormViewModel> FormWithB(EntryDraftStore drafts, IDialogs dialogs)
    {
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "17"; vm.Remarks = "rejection B";
        return vm;
    }

    [Fact]
    public async Task A_read_failure_during_Save_stops_that_press_and_cannot_admit_a_fresh_id()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[a] = Saved(a) with { Remarks = "from A" };                                // A committed, its answer lost
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = server.Handle;
        var vm = await FormWithB(drafts, new QueueDialogs(false, false));   // re-entered A while the file was unreadable
        storage.FailLoads = 1;                                      // the next read fails, the one after succeeds
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);   // this press stops; nothing is admitted
        Assert.Contains("could not be read", vm.ErrorMessage);
        await vm.SubmitAsync();                                     // now readable: A is found and settled first
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task A_different_rejection_typed_on_the_form_is_kept_when_a_recorded_save_turns_up()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[a] = Saved(a) with { Remarks = "from A" };
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = server.Handle;
        var vm = await FormWithB(drafts, new QueueDialogs(false, false, true));   // "No", "Keep editing"; next Save: "Different"
        storage.FailLoads = 0;
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Equal("17", vm.QuantityText);                        // B is still on the form, untouched
        Assert.Equal("rejection B", vm.Remarks);
        Assert.True(drafts.IsPending(a));                           // Astra eighth recheck: the receipt is settled only on a choice
        await vm.SubmitAsync();                                     // asked again; "Different": B is sent with its own id
        var post = _http.Calls.Single(c => c.Method == HttpMethod.Post);
        Assert.NotEqual(a, PostedSubmissionId(post.Body!));
        Assert.Equal(17, PostedQuantity(post.Body!));
    }

    [Fact]
    public async Task A_different_rejection_is_sent_and_the_unrecorded_save_stays_pending()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();      // A not on the server
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = server.Handle;
        var vm = await FormWithB(drafts, new QueueDialogs(true));   // "Different: save it"
        storage.FailLoads = 0;
        _http.Calls.Clear();
        await vm.SubmitAsync();
        var post = _http.Calls.Single(c => c.Method == HttpMethod.Post);
        Assert.NotEqual(a, PostedSubmissionId(post.Body!));
        Assert.Equal(17, PostedQuantity(post.Body!));               // B's details, not A's
        Assert.True(drafts.IsPending(a));                           // A is kept for its own reconciliation
    }

    [Fact]
    public async Task A_dismissed_choice_changes_nothing_and_sends_nothing()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = server.Handle;
        var vm = await FormWithB(drafts, new QueueDialogs());        // every dialog dismissed
        var formId = vm.SubmissionId;
        storage.FailLoads = 0;
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Equal("17", vm.QuantityText);
        Assert.Equal("rejection B", vm.Remarks);
        Assert.Equal(formId, vm.SubmissionId);
        Assert.True(drafts.IsPending(a));
    }

    [Fact]
    public async Task A_declined_origin_lets_the_second_servers_own_entry_through_and_is_not_asked_again()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();      // server B does not have A
        var storage = new MemoryStorage { Json = PendingJson(a, "", 1) };   // older format: origin unknown
        var drafts = new EntryDraftStore(storage) { CurrentServer = () => "https://plant-b.example" };
        _http.Respond = server.Handle;
        var dialogs = new QueueDialogs(false, true);                // "No or not sure", then "Yes, another server"
        var vm = await FormWithB(drafts, dialogs);
        Assert.Equal(2, dialogs.Confirms.Count);
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.Equal(2, dialogs.Confirms.Count);                    // not asked again
        Assert.Equal(17, PostedQuantity(_http.Calls.Single(c => c.Method == HttpMethod.Post).Body!));
        var again = new EntryFormViewModel(_api, _nav, _session, new EntryDraftStore(storage) { CurrentServer = () => "https://plant-b.example" }, dialogs);
        await again.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.Equal(2, dialogs.Confirms.Count);                    // also after a restart
        Assert.Contains(drafts.AllPending, p => p.SubmissionId == a && p.Server == EntryDraftStore.UnknownOrigin);   // kept for its own server
    }
}
