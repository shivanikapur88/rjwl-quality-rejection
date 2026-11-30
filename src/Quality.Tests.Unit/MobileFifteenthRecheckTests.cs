using System.Net;
using System.Runtime.CompilerServices;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra's fifteenth recheck at eb39bc3: one test per reproduced app defect (W1 high, W2–W4 medium, W5–W6 low).</summary>
public sealed partial class MobileViewModelTests
{
    /// <summary>The first POST reaches the server and is stored, but its answer is lost and the row stays invisible to lookups until
    /// <c>commit()</c>: a request that commits AFTER Home's "not found" lookup.</summary>
    private (Func<Task> commit, Guid first) DelayedCommit(FakeServer server)
    {
        var hidden = new HashSet<Guid>(); var firstPost = true; Guid first = Guid.Empty;
        _http.Respond = async r =>
        {
            var path = r.RequestUri!.AbsolutePath;
            if (path.Contains("/by-submission/") && hidden.Contains(Guid.Parse(path[(path.LastIndexOf('/') + 1)..])))
                return Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry.");
            if (r.Method == HttpMethod.Post && firstPost)
            {
                firstPost = false; server.LoseNextAnswer = true;
                var before = server.Stored.Keys.ToHashSet();
                try { return await server.Handle(r); }
                finally { first = server.Stored.Keys.Single(k => !before.Contains(k)); hidden.Add(first); }
            }
            return await server.Handle(r);
        };
        return (() => { hidden.Clear(); return Task.CompletedTask; }, first);
    }

    private async Task<(FakeServer server, EntryDraftStore drafts, Func<Task> commit)> SaveLostThenDiscardFromHome(MemoryStorage? storage = null)
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore(storage ?? new MemoryStorage());
        await SignInAs(42); var (commit, _) = DelayedCommit(server);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();                                                          // answer lost: pending, may have been delivered
        vm.OnDisappearing();
        Assert.Equal(1, drafts.UnresolvedOnCurrentServer());
        var homeDialogs = new QueueDialogs(true);                                         // "Discard"
        await new HomeViewModel(_api, _nav, _session, drafts, homeDialogs).ResolveCommand.ExecuteAsync();
        Assert.Equal(new[] { "Not found yet" }, homeDialogs.Confirms);
        Assert.Equal(0, drafts.UnresolvedOnCurrentServer());                              // out of the work queue
        Assert.Single(drafts.AllWatched);                                                 // but still watched
        return (server, drafts, commit);
    }

    [Fact]
    public async Task W1_a_save_discarded_after_not_found_that_commits_later_is_never_recorded_twice()
    {
        var (server, drafts, commit) = await SaveLostThenDiscardFromHome();
        await commit();                                                                   // the delayed request commits now
        var dialogs = new QueueDialogs(false, true);                                      // not different; discard this form
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();
        Assert.Equal("Earlier save was recorded", dialogs.Confirms[0]);
        Assert.Single(server.Stored);
        Assert.Empty(drafts.AllWatched);
    }

    [Fact]
    public async Task W1_the_same_wheel_retyped_before_the_delayed_commit_is_sent_under_the_discarded_id()
    {
        var (server, drafts, _) = await SaveLostThenDiscardFromHome();
        var dialogs = new QueueDialogs(false, true);                                      // not different; use the earlier save
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();
        Assert.Equal(new[] { "Earlier save on this machine", "Use the earlier save?" }, dialogs.Confirms);
        var watchedId = drafts.AllWatched.Single().Save.SubmissionId;
        Assert.Equal(watchedId, vm.SubmissionId);
        _http.Calls.Clear();
        await vm.SubmitAsync();                                                           // sent under the discarded id: a replay
        Assert.Contains(_http.Calls, c => c.Method == HttpMethod.Post && c.Path == "/api/rejection-entries" && c.Body!.Contains(watchedId.ToString()));
        Assert.Single(server.Stored);
        Assert.Empty(drafts.AllWatched);
    }

    [Fact]
    public async Task W1_the_same_wheel_shown_under_the_discarded_id_stays_kept_until_it_is_sent()
    {
        // Simulator seed 30 (S19): after "Use the earlier save" the inspector leaves before pressing Save again; the confirmed rejection
        // must still be on the phone (kept under the discarded id), and sending it after a restart leaves one row.
        var storage = new MemoryStorage();
        var (server, drafts, commit) = await SaveLostThenDiscardFromHome(storage);
        var watchedId = drafts.AllWatched.Single().Save.SubmissionId;
        var vm = await OpenAs(drafts, new QueueDialogs(false, true));                   // not different; use the earlier save
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();
        vm.OnDisappearing();                                                              // left without pressing Save again
        var kept = Assert.Single(drafts.AllDrafts);
        Assert.Equal(watchedId, kept.SubmissionId);
        Assert.True(kept.Pressed);
        Assert.Equal(1, drafts.UnresolvedOnCurrentServer());
        await commit();
        var restarted = new EntryDraftStore(new MemoryStorage { Json = storage.Json });
        var again = await OpenAs(restarted, new QueueDialogs());
        Assert.Equal(watchedId, again.SubmissionId);                                     // restored under the discarded id
        await again.SubmitAsync();
        Assert.Single(server.Stored);
        Assert.Empty(restarted.AllDrafts);
    }

    [Fact]
    public async Task W1_a_genuine_second_wheel_after_the_delayed_commit_is_recorded_with_its_own_id()
    {
        var (server, drafts, commit) = await SaveLostThenDiscardFromHome();
        await commit();
        var dialogs = new QueueDialogs(true);                                             // "Different: save it"
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();
        Assert.Equal(2, server.Stored.Count);
        Assert.Equal(2, server.Stored.Keys.Distinct().Count());
    }

    [Fact]
    public async Task W1_the_watch_survives_a_restart_and_ends_after_its_window()
    {
        var storage = new MemoryStorage();
        var (_, drafts, _) = await SaveLostThenDiscardFromHome(storage);
        var w = Assert.Single(new EntryDraftStore(new MemoryStorage { Json = storage.Json }).AllWatched);
        Assert.Equal(w.Save.SubmissionId, drafts.AllWatched.Single().Save.SubmissionId);
        var aged = new EntryDraftStore(new FutureStorage(storage.Json!), null);
        Assert.Empty(aged.AllWatched);
    }

    /// <summary>A file read 15 days later (start-up trims by age with the store's clock: the record's own time is moved back).</summary>
    private sealed class FutureStorage(string json) : IPendingSaveStorage
    {
        public string? Load() => System.Text.RegularExpressions.Regex.Replace(json, "\"At\":\"[^\"]+\"", "\"At\":\"" + DateTimeOffset.UtcNow.AddDays(-15).ToString("o") + "\"");
        public void Save(string json) { }
    }

    /// <summary>Confirm dialogs wait for <see cref="Release"/>.</summary>
    private sealed class HeldDialogs : IDialogs
    {
        public readonly List<string> Confirms = new(); private TaskCompletionSource<bool>? _held;
        public void Release(bool answer) => _held!.SetResult(answer);
        public Task AlertAsync(string title, string message) => Task.CompletedTask;
        public Task<bool> ConfirmAsync(string t, string m, string a, string c) { Confirms.Add(t); _held = new(); return _held.Task; }
        public Task<string?> PromptAsync(string t, string m, string a, string c, string? p = null, int n = 500) => Task.FromResult<string?>(null);
    }

    [Fact]
    public async Task W2_leaving_Home_during_a_discard_question_ends_it()
    {
        var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42);
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "2", "kept", Guid.NewGuid(), Interrupted: true, Pressed: true));
        var dialogs = new HeldDialogs();
        var home = new HomeViewModel(_api, _nav, _session, drafts, dialogs); await home.OnAppearingAsync();
        var resolving = home.ResolveAsync();
        Assert.Equal(new[] { "Kept entry" }, dialogs.Confirms);
        home.OnDisappearing();                                                            // the inspector left Home
        dialogs.Release(true);                                                            // a late "Discard"
        await resolving;
        Assert.Single(drafts.AllDrafts);
    }

    [Fact]
    public async Task W3_a_save_recorded_with_other_details_can_be_ended_from_Home()
    {
        var settings = new Settings { BaseUrl = PlantA }; var drafts = new EntryDraftStore(new MemoryStorage(), settings);
        await SignInAs(42);
        var id = Guid.NewGuid();
        drafts.SetPending(new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, id, Phen.Id, "3", "mine", Server: PlantA));
        drafts.EndAttempt(new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, id, Phen.Id, "3", "mine", Server: PlantA), AttemptOutcome.Unknown);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)),
            _ => Task.FromResult(Json(HttpStatusCode.OK, Saved(id) with { Quantity = 9, Remarks = "other" })));
        var dialogs = new QueueDialogs(true);                                             // discard my details
        await new HomeViewModel(_api, _nav, _session, drafts, dialogs).ResolveCommand.ExecuteAsync();
        Assert.Equal(new[] { "Recorded with other details" }, dialogs.Confirms);
        Assert.Equal(0, drafts.UnresolvedOnCurrentServer());
        Assert.Empty(drafts.AllReceipts);                                                  // these details were never stored
    }

    private static string LegacyFile(Guid id) => System.Text.Json.JsonSerializer.Serialize(new
    {
        Pending = new[] { new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, id, Phen.Id, "3", "legacy") }, Version = 3
    });

    [Fact]
    public async Task W4_a_save_from_an_older_version_is_resolved_from_Home_kept_for_its_server()
    {
        var id = Guid.NewGuid(); var settings = new Settings { BaseUrl = PlantA };
        var drafts = new EntryDraftStore(new MemoryStorage { Json = LegacyFile(id) }, settings);
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        Assert.True(new HomeViewModel(_api, _nav, _session, drafts).HasUnsettled);
        var dialogs = new QueueDialogs(false, true);                                      // keep it; it was made on another server
        var home = new HomeViewModel(_api, _nav, _session, drafts, dialogs);
        await home.ResolveCommand.ExecuteAsync();
        Assert.Equal(new[] { "Not found on this server", "Which server?" }, dialogs.Confirms);
        Assert.False(home.HasUnsettled);                                                  // no longer counted on this server
        Assert.True(drafts.IsPending(id));                                                // but kept for its own
    }

    [Fact]
    public async Task W4_a_save_from_an_older_version_found_on_this_server_is_settled_there()
    {
        var id = Guid.NewGuid(); var settings = new Settings { BaseUrl = PlantA };
        var drafts = new EntryDraftStore(new MemoryStorage { Json = LegacyFile(id) }, settings);
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)),
            _ => Task.FromResult(Json(HttpStatusCode.OK, Saved(id) with { Quantity = 3, Remarks = "legacy" })));
        var dialogs = new QueueDialogs();
        await new HomeViewModel(_api, _nav, _session, drafts, dialogs).ResolveCommand.ExecuteAsync();
        Assert.False(drafts.IsPending(id));
        Assert.Contains(drafts.AllReceipts, r => r.SubmissionId == id && r.Deployment == PlantA);
    }

    [Fact]
    public void W5_a_kept_entry_on_another_server_does_not_keep_an_acknowledged_receipt()
    {
        var settings = new Settings { BaseUrl = PlantA }; var drafts = new EntryDraftStore(new MemoryStorage(), settings);
        var saved = new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, Guid.NewGuid(), Phen.Id, "3", "wheel", Server: PlantA);
        drafts.RecordReceipt(saved, 7, Phen.PhenomenonName, 3, PlantA);
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "3", "wheel", Guid.NewGuid(), PlantB, Interrupted: true, Pressed: true));
        drafts.AcknowledgeReceipt(saved.SubmissionId);
        Assert.Empty(drafts.AllReceipts);                                                  // B's copy never used A's receipt
        drafts.RecordReceipt(saved, 7, Phen.PhenomenonName, 3, PlantA);
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "3", "wheel", Guid.NewGuid(), PlantA, Interrupted: true, Pressed: true));
        drafts.AcknowledgeReceipt(saved.SubmissionId);
        Assert.NotEmpty(drafts.AllReceipts);                                               // A's copy still does
    }

    [Fact]
    public async Task W7_a_genuine_twin_typed_over_the_forms_own_kept_pressed_entry_is_asked_about_and_kept_apart()
    {
        // Simulator seed 36 (S20): the form's own Save was interrupted and its entry kept, Save-pressed, under the form's id; the
        // inspector types other details and then equal details for a second wheel. The form takes a fresh id, and Save asks.
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42); ServeAndStore(server);
        var dialogs = new QueueDialogs(true);                                              // "Different: save it"
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        var keptId = vm.SubmissionId;
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "3", "wheel", keptId, Interrupted: true, Pressed: true));
        vm.Remarks = "other"; vm.Remarks = "wheel";                                        // away, then the second wheel's equal details
        Assert.NotEqual(keptId, vm.SubmissionId);
        await vm.SubmitAsync();
        Assert.Equal("Earlier save on this machine", dialogs.Confirms.Single());
        Assert.Single(server.Stored);
        Assert.False(server.Stored.ContainsKey(keptId));
        Assert.Contains(drafts.AllDrafts, d => d.SubmissionId == keptId && d.Pressed);    // the first wheel is still kept to be sent
    }

    [Fact]
    public async Task W8_a_genuine_twin_on_a_form_whose_save_Home_found_recorded_is_asked_about_not_replayed()
    {
        // Simulator seed 2022 (S21): the form's save lost its answer; Home found it recorded and settled it. The inspector then types
        // other details on that form and equal details for a second wheel: the form must not replay the stored id.
        var server = new FakeServer { LoseNextAnswer = true }; var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42); ServeAndStore(server);
        var dialogs = new QueueDialogs(true);                                              // "Different: save it"
        var vm = await OpenAs(drafts, dialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();                                                           // stored, answer lost
        var first = vm.SubmissionId;
        await new HomeViewModel(_api, _nav, _session, drafts, new QueueDialogs()).ResolveCommand.ExecuteAsync();   // found recorded
        Assert.False(drafts.IsPending(first));
        vm.Remarks = "other"; vm.Remarks = "wheel";                                        // away, then the second wheel's equal details
        Assert.NotEqual(first, vm.SubmissionId);
        await vm.SubmitAsync();
        Assert.Equal("Already recorded", dialogs.Confirms.Single());
        Assert.Equal(2, server.Stored.Count);
    }

    [Fact]
    public async Task W9_clearing_a_form_moved_off_a_restored_pressed_entry_never_discards_that_entry()
    {
        // Simulator seed 483 (S22): a restored Save-pressed entry; the inspector edits away (fresh id), types equal details for another
        // rejection and starts a new one. The restored entry is another confirmed rejection: it must stay kept under its own id.
        var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42); ServeAndStore(new FakeServer());
        var keptId = Guid.NewGuid();
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "3", "wheel", keptId, Interrupted: true, Pressed: true));
        var vm = await OpenAs(drafts, new QueueDialogs());
        Assert.Equal(keptId, vm.SubmissionId);                                             // restored
        vm.Remarks = "other"; vm.Remarks = "wheel";                                        // away (fresh id), then equal details again
        Assert.NotEqual(keptId, vm.SubmissionId);
        vm.Reset();                                                                        // Clear / Start a new rejection
        Assert.Contains(drafts.AllDrafts, d => d.SubmissionId == keptId && d.Pressed);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> ShowAndDismissConfirmation(EntryDraftStore drafts, IDictionary<string, object> args)
    {
        var page = new ConfirmationViewModel(_nav, _session, drafts);
        await page.OnNavigatedToAsync(args); await page.OnAppearingAsync();
        await page.HomeCommand.ExecuteAsync(); page.OnDisappearing();
        return new WeakReference(page);
    }

    [Fact]
    public async Task W6_a_dismissed_confirmation_is_not_kept_alive_by_the_session_and_rechecks_when_shown_again()
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42); ServeAndStore(server);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();
        var (_, args) = _nav.Calls.Last(c => c.Route == "confirmation");
        var weak = await ShowAndDismissConfirmation(drafts, args!);
        for (var i = 0; i < 3 && weak.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        Assert.False(weak.IsAlive);
        // A page that left and is shown again checks its binding at once.
        var page = new ConfirmationViewModel(_nav, _session, drafts);
        await page.OnNavigatedToAsync(args!); await page.OnAppearingAsync(); page.OnDisappearing();
        await SignInAs(4);
        Assert.Equal("wheel", page.Remarks);                                              // not listening while away
        await page.OnAppearingAsync();
        Assert.Null(page.Remarks);
    }
}
