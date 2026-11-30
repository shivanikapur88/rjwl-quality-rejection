using System.Net;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra's sixteenth recheck at 6dad19a: one test per reproduced app defect (X1–X2 high, X3–X4 medium).</summary>
public sealed partial class MobileViewModelTests
{
    /// <summary>A's answer is lost and it stays invisible to lookups until <c>commit</c>; the owner discards it from Home while the
    /// ORIGINAL form stays open (hidden while Home is shown, then shown again).</summary>
    private async Task<(FakeServer server, EntryDraftStore drafts, EntryFormViewModel form, Guid a, Func<Task> commit)> OriginalFormAfterHomeDiscard(QueueDialogs formDialogs)
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42); var (commit, _) = DelayedCommit(server);
        var vm = await OpenAs(drafts, formDialogs);
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();                                                           // answer lost
        var a = vm.SubmissionId;
        vm.OnDisappearing();
        await new HomeViewModel(_api, _nav, _session, drafts, new QueueDialogs(true)).ResolveCommand.ExecuteAsync();   // "Not found yet": discard
        Assert.True(drafts.IsWatched(a));
        await vm.OnAppearingAsync();
        return (server, drafts, vm, a, commit);
    }

    [Fact]
    public async Task X1_a_genuine_twin_typed_on_the_original_form_after_a_Home_discard_is_kept_apart()
    {
        var formDialogs = new QueueDialogs(true);                                         // "Different: save it"
        var (server, _, vm, a, commit) = await OriginalFormAfterHomeDiscard(formDialogs);
        vm.Remarks = "other"; vm.Remarks = "wheel";                                        // away and back: a second, identical wheel
        Assert.NotEqual(a, vm.SubmissionId);
        await commit();                                                                   // the first wheel's request commits now
        await vm.SubmitAsync();
        Assert.Equal("Earlier save was recorded", formDialogs.Confirms.Single());
        Assert.Equal(2, server.Stored.Count);
    }

    [Fact]
    public async Task X1_an_unchanged_retry_on_the_original_form_after_a_Home_discard_replays_the_same_id()
    {
        var (server, _, vm, a, commit) = await OriginalFormAfterHomeDiscard(new QueueDialogs());
        await commit();
        await vm.SubmitAsync();                                                           // nothing edited: the same wheel, the same id
        Assert.Equal(a, Assert.Single(server.Stored).Key);
    }

    [Fact]
    public async Task X2_a_refused_retry_under_the_discarded_id_keeps_its_earlier_delivery_uncertain()
    {
        var storage = new MemoryStorage();
        var (server, drafts, commit) = await SaveLostThenDiscardFromHome(storage);
        var a = drafts.AllWatched.Single().Save.SubmissionId;
        var vm = await OpenAs(drafts, new QueueDialogs(false, true));                   // the same wheel: use the earlier save
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        await vm.SubmitAsync();
        Assert.Equal(a, vm.SubmissionId);
        var respond = _http.Respond;
        _http.Respond = r => r.Method == HttpMethod.Post ? Task.FromResult(Problem(HttpStatusCode.BadRequest, "phenomenon_inactive", "This phenomenon is no longer active.")) : respond!(r);
        await vm.SubmitAsync();                                                           // this attempt is refused for good
        Assert.True(drafts.IsPending(a));                                                 // the original may still commit: kept
        Assert.True(drafts.WasUncertain(a));
        _http.Respond = respond;
        await commit();                                                                   // ... and it does
        var restarted = new EntryDraftStore(new MemoryStorage { Json = storage.Json });
        var again = await OpenAs(restarted, new QueueDialogs(false, true));               // re-entered: not different; discard the form
        again.SelectedPhenomenon = again.Phenomena.Single(); again.QuantityText = "3"; again.Remarks = "wheel";
        await again.SubmitAsync();
        Assert.Single(server.Stored);
    }

    [Fact]
    public void X2_a_failed_write_when_sending_a_watched_save_restores_the_watch()
    {
        var storage = new CountingStorage(); var drafts = new EntryDraftStore(storage);
        var a = new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, Guid.NewGuid(), Phen.Id, "3", "wheel");
        Assert.True(drafts.SetPending(a));
        drafts.EndAttempt(a, AttemptOutcome.Unknown);
        drafts.Abandon(a.SubmissionId);
        Assert.True(drafts.IsWatched(a.SubmissionId));
        storage.FailSaves = 1;
        Assert.False(drafts.SetPending(a));                                               // the pre-send write fails: nothing is sent
        Assert.True(drafts.IsWatched(a.SubmissionId));                                    // and nothing was removed
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "1", "unrelated", Guid.NewGuid()));   // an unrelated write succeeds
        Assert.True(new EntryDraftStore(new CountingStorage { Json = storage.Json }).IsWatched(a.SubmissionId));
    }

    [Fact]
    public async Task X3_a_discarded_older_version_save_is_not_offered_on_a_server_it_was_declined_for()
    {
        var id = Guid.NewGuid(); var settings = new Settings { BaseUrl = PlantA };
        var drafts = new EntryDraftStore(new MemoryStorage { Json = LegacyFile(id) }, settings);
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        await new HomeViewModel(_api, _nav, _session, drafts, new QueueDialogs(false, true)).ResolveCommand.ExecuteAsync();   // A: keep; another server
        settings.BaseUrl = PlantB;
        var onB = new QueueDialogs(true);                                                  // B: discard
        await new HomeViewModel(_api, _nav, _session, drafts, onB).ResolveCommand.ExecuteAsync();
        Assert.Equal(new[] { "Not found on this server" }, onB.Confirms);
        Assert.True(drafts.IsWatched(id));
        settings.BaseUrl = PlantA;
        var probe = new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, Guid.NewGuid(), Phen.Id, "3", "legacy", Server: PlantA);
        Assert.Equal(BeginSendResult.Recorded, drafts.BeginSend(probe, out _, out _));    // A was excluded: no question there
    }

    [Fact]
    public async Task X3_an_older_version_save_kept_as_not_sure_stays_counted_here()
    {
        var id = Guid.NewGuid(); var settings = new Settings { BaseUrl = PlantA };
        var drafts = new EntryDraftStore(new MemoryStorage { Json = LegacyFile(id) }, settings);
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        var dialogs = new QueueDialogs(false, false);                                     // keep; not sure
        var home = new HomeViewModel(_api, _nav, _session, drafts, dialogs);
        await home.ResolveCommand.ExecuteAsync();
        Assert.Equal(new[] { "Not found on this server", "Which server?" }, dialogs.Confirms);
        Assert.True(home.HasUnsettled);
    }
}

/// <summary>Astra's seventeenth recheck at d125b98: Y1 (a later server exclusion of a discarded save) and Y2 (no count limit inside the window).</summary>
public sealed partial class MobileViewModelTests
{
    [Fact]
    public async Task Y1_an_exclusion_made_after_a_legacy_save_was_discarded_is_kept_across_a_restart()
    {
        var id = Guid.NewGuid(); var storage = new MemoryStorage { Json = LegacyFile(id) }; var settings = new Settings { BaseUrl = PlantB };
        var drafts = new EntryDraftStore(storage, settings);
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        await new HomeViewModel(_api, _nav, _session, drafts, new QueueDialogs(true)).ResolveCommand.ExecuteAsync();   // B: discard
        Assert.True(drafts.IsWatched(id));
        Assert.True(drafts.DeclineOrigin(id, PlantC));                                    // later, on C: "another server"
        var restarted = new EntryDraftStore(new MemoryStorage { Json = storage.Json }, new Settings { BaseUrl = PlantC });
        var probe = new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, Guid.NewGuid(), Phen.Id, "3", "legacy", Server: PlantC);
        Assert.Equal(BeginSendResult.Recorded, restarted.BeginSend(probe, out _, out _));   // C was excluded: not asked again
    }

    [Fact]
    public void Y2_every_watch_inside_the_window_survives_a_restart_however_many_there_are()
    {
        var storage = new MemoryStorage(); var drafts = new EntryDraftStore(storage);
        var first = Guid.Empty;
        for (var i = 0; i < EntryDraftStore.MaxRemembered + 1; i++)
        {
            var p = new PendingSubmission(42, Shop.Id, Stage.Id, Machine.Id, Guid.NewGuid(), Phen.Id, "1", "w" + i);
            if (i == 0) first = p.SubmissionId;
            drafts.SetPending(p); drafts.EndAttempt(p, AttemptOutcome.Unknown); drafts.Abandon(p.SubmissionId);
        }
        var restarted = new EntryDraftStore(new MemoryStorage { Json = storage.Json });
        Assert.Equal(EntryDraftStore.MaxRemembered + 1, restarted.AllWatched.Count);
        Assert.True(restarted.IsWatched(first));                                          // the oldest, still inside 14 days
    }
}
