using System.Net;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra (Codex) fifth recheck at a771f9d: recovery that becomes readable while a form is open; format-3 records
/// (host possibly assigned by an older migration); a receipt handled before any origin claim; a failed claim keeps the id.</summary>
public sealed partial class MobileViewModelTests
{
    private static string PendingJson(Guid id, string server, int version) =>
        $"{{\"Pending\":[{{\"UserId\":42,\"ShopId\":{Shop.Id},\"StageId\":{Stage.Id},\"MachineId\":{Machine.Id},\"SubmissionId\":\"{id}\",\"PhenomenonId\":9,\"QuantityText\":\"3\",\"Remarks\":\"from A\",\"SentAt\":\"2026-11-29T10:00:00+00:00\",\"Server\":\"{server}\"}}],\"Answered\":[],\"Abandoned\":[],\"Version\":{version}}}";

    [Fact]
    public async Task Recovery_that_becomes_readable_while_the_form_is_open_is_settled_before_anything_is_sent()
    {
        var id = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[id] = Saved(id) with { Remarks = "from A" };                              // committed, answer lost, then the app restarted
        var storage = new FlakyStorage { FailLoads = true, Json = PendingJson(id, "", 4) };
        var drafts = new EntryDraftStore(storage);
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = server.Handle;
        var dialogs = new QueueDialogs(false, true);                 // "same rejection", then "discard form"
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });   // nothing restored
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3";
        await vm.SubmitAsync();                                     // blocked
        storage.FailLoads = false;                                  // readable again, same form still open
        _http.Calls.Clear();
        await vm.SubmitAsync();
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);   // nothing sent with the form's fresh id
        Assert.Contains("was recorded as entry", vm.Notice);
        Assert.Null(vm.SelectedPhenomenon);                         // the inspector chose to discard the typed copy
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task A_format_3_record_is_not_trusted_for_its_host()
    {
        var id = Guid.NewGuid(); var server = new FakeServer();
        var drafts = new EntryDraftStore(new MemoryStorage { Json = PendingJson(id, "https://plant-b.example", 3) }) { CurrentServer = () => "https://plant-b.example" };
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = server.Handle;                              // B does not have it
        var dialogs = new ScriptedDialogs(confirm: false);
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.Equal(2, dialogs.Confirms.Count);                    // asked (both questions), not trusted
        Assert.NotEqual(id, vm.SubmissionId);
        Assert.Equal("", vm.Remarks);
    }

    [Fact]
    public async Task A_receipt_is_handled_even_when_the_phone_cannot_store_anything()
    {
        var id = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[id] = Saved(id) with { Remarks = "from A" };
        var storage = new FlakyStorage { Json = PendingJson(id, "", 1) };
        var drafts = new EntryDraftStore(storage);
        storage.FailSaves = true;
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = server.Handle;
        var dialogs = new ScriptedDialogs(confirm: true);
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.Empty(dialogs.Confirms);                             // the receipt settles it: no origin question, no claim
        Assert.Contains("was recorded as entry", vm.Notice);
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task A_confirmation_that_cannot_be_stored_keeps_the_original_id()
    {
        var id = Guid.NewGuid(); var server = new FakeServer();
        var storage = new FlakyStorage { Json = PendingJson(id, "", 1) };
        var drafts = new EntryDraftStore(storage);
        storage.FailSaves = true;
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 42, "E42", "Inspector", "QualityInspector"));
        _http.Respond = server.Handle;                              // not recorded on this server
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, new ScriptedDialogs(confirm: true));
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.Equal(id, vm.SubmissionId);                          // never a fresh id for that rejection
        Assert.Equal("from A", vm.Remarks);
        Assert.Contains("could not be stored on the phone", vm.Notice);
    }
}
