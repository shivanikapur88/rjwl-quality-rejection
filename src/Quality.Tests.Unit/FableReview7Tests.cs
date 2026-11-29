using System.Net;
using System.Text.Json;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Complete Fable review at 1f6ddd6 (the reviewer's probe tests, which failed on that commit).</summary>
public sealed partial class MobileViewModelTests
{
    [Fact]
    public async Task One_inspectors_sign_out_keeps_another_inspectors_kept_entry()
    {
        var drafts = new EntryDraftStore();
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "17", "rejection B", Guid.NewGuid()));   // inspector 42's interrupted entry
        await SignInAs(4);                                                                                    // inspector 4 uses the handset
        await new SettingsViewModel(_api, new Settings(), _session, _nav, _dialogs, drafts).LogoutAsync();   // ... and signs out
        Assert.Single(drafts.AllDrafts);                                                                      // 42's entry must still be kept
    }

    [Fact]
    public async Task A_kept_copy_does_not_outlive_its_own_save()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();      // A not recorded, unsettled
        var storage = new CountingStorage { FailLoads = 100, Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = server.Handle;
        var dialogs = new GateDialogs();
        var vm = await FormWithB(drafts, dialogs);                  // inspector typed B (17)
        var formId = vm.SubmissionId;
        storage.FailLoads = 0;
        var saving = vm.SubmitAsync();
        await Until(() => dialogs.Confirms.Count == 1);             // "Earlier save on this machine" is open
        vm.OnDisappearing(); await vm.OnAppearingAsync();           // form left and shown again (same form)
        dialogs.Hold.TrySetResult(true);
        await saving;
        Assert.Contains("Not sent", vm.ErrorMessage);               // kept "for later" although the form is still open
        dialogs.Then.Enqueue(true);                                 // Save again on the same form: "Different: save it"
        await vm.SubmitAsync();
        Assert.True(server.Stored.ContainsKey(formId));             // B is stored
        var storedBefore = server.Stored.Count;
        // The kept copy of B is still in the store although B is saved:
        var stale = drafts.AllDrafts.ToList();
        // Later the inspector opens the machine again for a NEW rejection:
        var again = await OpenAs(drafts, new QueueDialogs(true, true, true));
        var msg = again.ErrorMessage; var qty = again.QuantityText; var id = again.SubmissionId;
        await again.SubmitAsync();                                  // identical details (a common case): tap Save
        Assert.Empty(stale);                                        // the kept copy went when B was recorded and stored
        Assert.NotEqual(formId, id);                                // B's stored id is not offered again
        Assert.Equal(a, id);                                        // the form shows the still-unsettled earlier save A
        Assert.DoesNotContain("session expired", msg ?? "");
        Assert.Equal(storedBefore + 1, server.Stored.Count);        // finishing A stores A once; B is not stored again
        Assert.True(server.Stored.ContainsKey(a));
    }

    [Fact]
    public async Task An_interrupted_origin_question_never_leaves_the_unconfirmed_id_on_the_form()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();      // A: saved by an older app version, origin unknown, not on this server
        var storage = new MemoryStorage { Json = PendingJson(a, "", 3) };
        var drafts = new EntryDraftStore(storage) { CurrentServer = () => "https://qr.test" };
        _http.Respond = server.Handle;
        await SignInAs(42);
        var dialogs = new GateDialogs();
        var vm = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs);
        var opening = vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        await Until(() => dialogs.Confirms.Count == 1);             // "Earlier save from before the app update ... this server?"
        vm.OnDisappearing(); await vm.OnAppearingAsync();           // form left and shown again
        dialogs.Hold.TrySetResult(false);
        await opening;
        Assert.Equal(EntryDraftStore.UnknownOrigin, drafts.AllPending.Single().Server);   // nothing was decided
        var idOnForm = vm.SubmissionId;
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "5"; vm.Remarks = "new rejection";
        _http.Calls.Clear();
        await vm.SubmitAsync();
        var posts = _http.Calls.Where(c => c.Method == HttpMethod.Post).ToList();
        var p = drafts.AllPending.ToList();
        Assert.True(idOnForm != a && !server.Stored.ContainsKey(a),
            $"form carries the unconfirmed id={idOnForm == a}; confirms asked={string.Join("|", dialogs.Confirms)}; posts={posts.Count}; new rejection stored under the old id={server.Stored.ContainsKey(a)}; pending left={p.Count}; notice={vm.Notice}");
    }

    [Fact]
    public async Task Start_new_answered_after_another_inspector_took_over_abandons_nothing()
    {
        var a = Guid.NewGuid(); var server = new FakeServer();      // A: unanswered save of inspector 42, NOT on the server
        var storage = new MemoryStorage { Json = PendingJson(a, "", 4) };
        var drafts = new EntryDraftStore(storage);
        _http.Respond = server.Handle;
        await SignInAs(42);
        var dialogs = new GateDialogs();
        var vm = await OpenAs(drafts, dialogs);                     // "not recorded (yet)": A is shown again, Start a new rejection offered
        Assert.True(vm.CanStartNew);
        var asking = vm.StartNewAsync();                            // "Start a new rejection?" is open
        await Until(() => dialogs.Confirms.Count == 1);
        vm.OnDisappearing();                                        // session ends, the app goes to sign-in ...
        await SignInAs(4);                                          // ... another inspector signs in
        dialogs.Hold.TrySetResult(true);                            // and taps "New rejection" on the dialog still on screen
        await asking;
        Assert.True(drafts.IsPending(a), "inspector 42's unanswered save was abandoned by a tap made under inspector 4's sign-in");
    }

    [Fact]
    public async Task Home_tells_the_inspector_about_unsettled_saves_and_kept_entries()
    {
        var a = Guid.NewGuid();
        var drafts = new EntryDraftStore(new MemoryStorage { Json = PendingJson(a, "", 4) });
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "17", "rejection B", Guid.NewGuid(), Interrupted: true));
        _http.Respond = _ => Task.FromResult(Json(HttpStatusCode.OK, new List<ShopDto> { Shop }));
        await SignInAs(42);
        var home = new HomeViewModel(_api, _nav, _session, drafts);
        await home.OnAppearingAsync();
        Assert.True(home.HasUnsettled);
        Assert.Contains("1 save on this phone has had no answer", home.UnsettledNotice);
        Assert.Contains("1 entry was kept unsent", home.UnsettledNotice);
        await SignInAs(4);
        Assert.False(new HomeViewModel(_api, _nav, _session, drafts).HasUnsettled);   // another inspector's are not shown
    }
}
