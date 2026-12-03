using System.Net;
using System.Security.Authentication;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra (Codex) second recheck at c97df79: a send is always recorded before it goes out (an earlier "answered" mark
/// of a failed attempt no longer blocks it); old-format saves of unknown origin are confirmed before use; server paths keep
/// their case.</summary>
public sealed partial class MobileViewModelTests
{
    private sealed class ScriptedDialogs(bool confirm) : IDialogs
    {
        public readonly List<string> Confirms = new();
        public Task AlertAsync(string t, string m) => Task.CompletedTask;
        public Task<bool> ConfirmAsync(string t, string m, string a, string c) { Confirms.Add(t); return Task.FromResult(confirm); }
        public Task<string?> PromptAsync(string t, string m, string a, string c, string? p = null, int max = 500) => Task.FromResult<string?>(null);
    }

    [Fact]
    public async Task Certificate_failure_then_a_retry_with_a_lost_answer_and_a_restart_leaves_one_stored_entry()
    {
        var storage = new MemoryStorage(); var server = new FakeServer();
        var drafts = new EntryDraftStore(storage);
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = r => r.Method == HttpMethod.Post
            ? throw new HttpRequestException("The SSL connection could not be established.", new AuthenticationException("The remote certificate is invalid."))
            : server.Handle(r);
        var vm = await OpenFormAsync(drafts);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3";
        await vm.SubmitAsync();                                     // never delivered (certificate)
        Assert.Empty(server.Stored);

        _http.Respond = server.Handle; server.LoseNextAnswer = true;
        await vm.SubmitAsync();                                     // connectivity back: stored, answer lost
        Assert.Single(server.Stored);
        Assert.True(drafts.IsPending(vm.SubmissionId));             // recorded before sending, although the first attempt "failed"

        var reopened = await OpenFormAsync(new EntryDraftStore(storage));   // restart, same machine again
        Assert.Contains("was recorded as entry #1", reopened.Notice);
        Assert.Null(reopened.SelectedPhenomenon);
        Assert.Single(server.Stored);
    }

    private static string LegacyJson(Guid id) =>
        $"{{\"Pending\":[{{\"UserId\":42,\"ShopId\":{Shop.Id},\"StageId\":{Stage.Id},\"MachineId\":{Machine.Id},\"SubmissionId\":\"{id}\",\"PhenomenonId\":9,\"QuantityText\":\"3\",\"Remarks\":\"made on A\",\"SentAt\":\"2026-11-29T10:00:00+00:00\"}}],\"Answered\":[]}}";

    [Fact]
    public async Task An_old_format_save_is_not_used_on_a_server_the_inspector_does_not_confirm()
    {
        var id = Guid.NewGuid(); var server = new FakeServer();
        var drafts = new EntryDraftStore(new MemoryStorage { Json = LegacyJson(id) }) { CurrentServer = () => "https://plant-b.example" };
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = server.Handle;                              // server B: not recorded here
        var dialogs = new ScriptedDialogs(confirm: false);
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.Equal(2, dialogs.Confirms.Count);                    // "this server?" then "another server?" (Astra seventh recheck)
        Assert.NotEqual(id, vm.SubmissionId);                        // not offered for sending on B
        Assert.Equal("", vm.Remarks);
        Assert.Equal(EntryDraftStore.UnknownOrigin, drafts.AllPending.Single().Server);   // kept for its own server
    }

    [Fact]
    public async Task An_old_format_save_confirmed_for_this_server_is_shown_with_its_id()
    {
        var id = Guid.NewGuid(); var server = new FakeServer(); var storage = new MemoryStorage { Json = LegacyJson(id) };
        var drafts = new EntryDraftStore(storage) { CurrentServer = () => "https://plant-a.example" };
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = server.Handle;
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, new ScriptedDialogs(confirm: true));
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.Equal(id, vm.SubmissionId);
        Assert.Equal("made on A", vm.Remarks);
        Assert.Equal("https://plant-a.example", new EntryDraftStore(storage).AllPending.Single().Server);   // the confirmation is stored
    }

    [Fact]
    public async Task An_old_format_save_recorded_on_this_server_is_settled_without_asking()
    {
        var id = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[id] = Saved(id) with { Remarks = "made on A" };   // the server holds what was saved
        var drafts = new EntryDraftStore(new MemoryStorage { Json = LegacyJson(id) }) { CurrentServer = () => "https://plant-a.example" };
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = server.Handle;
        var dialogs = new ScriptedDialogs(confirm: false);
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.Empty(dialogs.Confirms);
        Assert.Contains("was recorded as entry", vm.Notice);
        Assert.Empty(drafts.AllPending);
    }

    [Fact]
    public void Server_paths_that_differ_only_in_case_are_different_deployments()
    {
        Assert.NotEqual(EntryDraftStore.NormalizeServer("https://h.example/Line"), EntryDraftStore.NormalizeServer("https://h.example/line"));
        Assert.Equal(EntryDraftStore.NormalizeServer("https://H.Example/Line/"), EntryDraftStore.NormalizeServer("https://h.example/Line"));
    }
}
