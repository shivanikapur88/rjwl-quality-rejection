using System.Net;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra eighth recheck at 3126764: an interrupted question leaves a receipt pending; a Save ends when the form is
/// left or the sign-in changes, before any further dialog or change; drafts of several inspectors coexist; a "different
/// rejection" decision is bound to the details confirmed.</summary>
public sealed partial class MobileViewModelTests
{
    /// <summary>The next Confirm waits for <see cref="Hold"/>; later ones are answered from <see cref="Then"/> (else "No").</summary>
    private sealed class GateDialogs : IDialogs
    {
        public readonly List<string> Confirms = new();
        public readonly TaskCompletionSource<bool> Hold = new();
        private bool _held;
        public readonly Queue<bool> Then = new();
        public Task AlertAsync(string title, string message) => Task.CompletedTask;
        public Task<bool> ConfirmAsync(string t, string m, string a, string c)
        {
            Confirms.Add(t);
            if (!_held) { _held = true; return Hold.Task; }
            return Task.FromResult(Then.Count > 0 && Then.Dequeue());
        }
        public Task<string?> PromptAsync(string t, string m, string a, string c, string? p = null, int n = 500) => Task.FromResult<string?>(null);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    private Task SignInAs(int userId) =>
        _session.StartAsync(new LoginResponse("tok" + userId, DateTime.UtcNow.AddHours(8), userId, "E" + userId, "Inspector " + userId, "QualityInspector"));

    private async Task<EntryFormViewModel> OpenAs(EntryDraftStore drafts, IDialogs dialogs)
    {
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs);
        await vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        return vm;
    }

    [Fact]
    public async Task An_interrupted_question_about_a_receipt_cannot_lead_to_a_duplicate()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[a] = Saved(a) with { Remarks = "from A" };                                // A stored, its answer lost
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = server.Handle;
        var dialogs = new GateDialogs();
        var vm = await FormWithB(drafts, dialogs);                  // A typed again (as "B")
        storage.FailLoads = 0;
        _http.Calls.Clear();
        var saving = vm.SubmitAsync();
        await Until(() => dialogs.Confirms.Count == 1);             // "Earlier save was recorded ... different?" is open
        vm.OnDisappearing();                                        // the inspector leaves ...
        await SignInAs(4);                                          // ... and another inspector signs in
        dialogs.Hold.TrySetResult(false);
        await saving;
        await SignInAs(42);                                         // the original inspector returns
        var again = await OpenAs(drafts, new QueueDialogs());       // the kept copy is restored; every question dismissed
        Assert.Equal("17", again.QuantityText);
        await again.SubmitAsync();
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);   // asked again about A, nothing sent
        Assert.Single(server.Stored);
        Assert.True(drafts.IsPending(a));
    }

    [Fact]
    public async Task No_further_question_or_change_after_another_inspector_takes_over()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();      // A not recorded
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = server.Handle;
        var dialogs = new GateDialogs(); dialogs.Then.Enqueue(true);   // a follow-up "Use the earlier save?" would be accepted
        var vm = await FormWithB(drafts, dialogs);                  // inspector 42 typed B, 17
        var formId = vm.SubmissionId;
        storage.FailLoads = 0;
        _http.Calls.Clear();
        var saving = vm.SubmitAsync();
        await Until(() => dialogs.Confirms.Count == 1);
        await SignInAs(4);                                          // inspector 4 takes over while the question is open
        dialogs.Hold.TrySetResult(false);                         // and dismisses it
        await saving;
        Assert.Single(dialogs.Confirms);                            // no follow-up question shown to inspector 4
        Assert.Equal("17", vm.QuantityText);                        // B is not replaced by A
        Assert.Equal(formId, vm.SubmissionId);
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Equal(42, drafts.AllDrafts.Single().UserId);         // kept for inspector 42
    }

    [Fact]
    public async Task Leaving_and_returning_during_the_lookup_ends_that_Save()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = r => r.RequestUri!.AbsolutePath.Contains("/by-submission/") ? gate.Task : server.Handle(r);
        var vm = await FormWithB(drafts, new QueueDialogs(true));   // "Different" would be answered
        storage.FailLoads = 0;
        _http.Calls.Clear();
        var saving = vm.SubmitAsync();
        vm.OnDisappearing();
        await vm.OnAppearingAsync();                                // back on the same form: visible again
        gate.SetResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."));
        await saving;
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Contains("Not sent", vm.ErrorMessage);
    }

    [Fact]
    public async Task Another_inspector_opening_the_machine_does_not_erase_a_kept_draft()
    {
        var drafts = new EntryDraftStore();
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "17", "rejection B", Guid.NewGuid()));
        _http.Respond = r => Task.FromResult(r.RequestUri!.AbsolutePath.EndsWith("/phenomena")
            ? Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }) : new HttpResponseMessage(HttpStatusCode.NotFound));
        await SignInAs(4);
        var other = await OpenAs(drafts, new QueueDialogs());
        Assert.Equal("1", other.QuantityText);                      // inspector 4 does not see 42's entry
        await SignInAs(42);
        var mine = await OpenAs(drafts, new QueueDialogs());
        Assert.Equal("17", mine.QuantityText);                      // and 42 still gets it back
        Assert.Equal("rejection B", mine.Remarks);
    }

    [Fact]
    public async Task Editing_a_refused_entry_back_to_the_stored_one_asks_again()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();
        server.Stored[a] = Saved(a) with { Remarks = "from A" };
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = r => r.RequestUri!.AbsolutePath.Contains("/by-submission/") ? Task.FromResult(Unavailable())
            : r.Method == HttpMethod.Post ? Task.FromResult(new HttpResponseMessage((HttpStatusCode)429)) : server.Handle(r);
        var dialogs = new QueueDialogs(true);                       // B: "Different"; later questions dismissed
        var vm = await FormWithB(drafts, dialogs);
        storage.FailLoads = 0;
        _http.Calls.Clear();
        await vm.SubmitAsync();                                     // B sent and refused (429)
        Assert.Single(_http.Calls, c => c.Method == HttpMethod.Post);
        vm.QuantityText = "3"; vm.Remarks = "from A";               // edited back to A's details, without Clear
        var asked = dialogs.Confirms.Count;
        await vm.SubmitAsync();
        Assert.True(dialogs.Confirms.Count > asked);
        Assert.Single(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Single(server.Stored);
    }
}
