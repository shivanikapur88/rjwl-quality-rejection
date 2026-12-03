using System.Net;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Astra's fourteenth recheck at e00d558: one test per reproduced app defect (V1–V2 high, V3–V5 medium).</summary>
public sealed partial class MobileViewModelTests
{
    [Fact]
    public async Task V1_acknowledging_a_receipt_never_releases_a_kept_copy_that_depends_on_it()
    {
        // Save A; while its confirmation is on screen, a re-entry of A on a second form is Save-pressed, asked about and kept. Tapping
        // Home on A's confirmation must not drop the receipt that copy depends on: after a restart the copy is asked about again.
        var server = new FakeServer(); var storage = new MemoryStorage(); var drafts = new EntryDraftStore(storage);
        await SignInAs(42); ServeAndStore(server);
        var first = await OpenAs(drafts, new QueueDialogs());
        first.SelectedPhenomenon = first.Phenomena.Single(); first.QuantityText = "3"; first.Remarks = "wheel";
        await first.SubmitAsync();
        var (_, args) = _nav.Calls.Last(c => c.Route == "confirmation");
        var keepEditing = new QueueDialogs(false, false);                                  // "No" (not different), then keep editing
        var second = await OpenAs(drafts, keepEditing);
        second.SelectedPhenomenon = second.Phenomena.Single(); second.QuantityText = "3"; second.Remarks = "wheel";
        await second.SubmitAsync();
        Assert.Contains(drafts.AllDrafts, d => d.Pressed && d.Remarks == "wheel");     // the Save-pressed copy is kept
        var page = new ConfirmationViewModel(_nav, _session, drafts); await page.OnNavigatedToAsync(args!);
        await page.HomeCommand.ExecuteAsync();
        Assert.NotEmpty(drafts.AllReceipts);                                              // still needed by the kept copy
        var restarted = new EntryDraftStore(new MemoryStorage { Json = storage.Json });
        var dialogs = new QueueDialogs(false, true);
        var again = await OpenAs(restarted, dialogs);
        Assert.Equal("wheel", again.Remarks);                                             // the kept copy is restored
        await again.SubmitAsync();
        Assert.NotEmpty(dialogs.Confirms);
        Assert.Single(server.Stored);
    }

    [Fact]
    public async Task V2_a_defect_list_from_another_server_is_never_offered_or_sent()
    {
        var settings = new Settings { BaseUrl = PlantA }; var drafts = new EntryDraftStore(new MemoryStorage(), settings);
        await SignInAs(42);
        var failB = true;
        _http.Respond = r => r.RequestUri!.AbsolutePath.EndsWith("/phenomena")
            ? Task.FromResult(settings.BaseUrl == PlantB && failB ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }))
            : Task.FromResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."));
        var vm = await OpenAs(drafts, new QueueDialogs());
        Assert.Single(vm.Phenomena);                                                      // server A's list
        settings.BaseUrl = PlantB;                                                        // same shop, stage and machine numbers on B
        await vm.OnNavigatedToAsync(MachineArgs);                                         // B's list fails
        Assert.Empty(vm.Phenomena);
        _http.Calls.Clear();
        vm.SelectedPhenomenon = Phen; vm.QuantityText = "3";                              // a stale choice from A's list
        await vm.SubmitAsync();
        Assert.DoesNotContain(_http.Calls, c => c.Method == HttpMethod.Post);
        Assert.Contains("defect list for this server", vm.ErrorMessage ?? "");
    }

    [Fact]
    public async Task V3_a_confirmation_on_screen_hides_at_once_when_the_sign_in_changes()
    {
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42); ServeAndStore(server);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "42's remarks";
        await vm.SubmitAsync();
        var (_, args) = _nav.Calls.Last(c => c.Route == "confirmation");
        var page = new ConfirmationViewModel(_nav, _session, drafts); await page.OnNavigatedToAsync(args!); await page.OnAppearingAsync();
        Assert.Equal("42's remarks", page.Remarks);
        await SignInAs(4);                                                                // the page is still on screen
        Assert.Null(page.Remarks);
        await page.RecordAnotherCommand.ExecuteAsync();
        Assert.Equal("//home", _nav.Calls.Last().Route);                                  // not back to a form
        Assert.NotEmpty(drafts.AllReceipts);                                              // and nothing acknowledged
    }

    [Fact]
    public async Task V4_a_kept_entry_with_a_retired_defect_can_be_discarded_without_choosing_another()
    {
        var settings = new Settings { BaseUrl = PlantA }; var drafts = new EntryDraftStore(new MemoryStorage(), settings);
        await SignInAs(42);
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, 777, "4", "kept B", Guid.NewGuid(), Interrupted: true, Pressed: true));
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var vm = await OpenAs(drafts, new QueueDialogs(true));                            // "Discard"
        Assert.True(vm.CanDiscardRestored);
        await vm.DiscardRestoredCommand.ExecuteAsync();
        Assert.Empty(drafts.AllDrafts);
        Assert.Equal(0, drafts.UnresolvedOnCurrentServer());
    }

    [Fact]
    public async Task V4_Home_resolves_a_save_whose_machine_can_no_longer_be_opened()
    {
        var settings = new Settings { BaseUrl = PlantA }; var drafts = new EntryDraftStore(new MemoryStorage(), settings);
        await SignInAs(42);
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "lost machine";
        await vm.SubmitAsync();                                                            // kept pending (503)
        drafts.Save(new EntryDraft(42, Shop, Stage, new MachineDto(6, "M-06", "Press 6"), Phen.Id, "2", "kept only", Guid.NewGuid(), Interrupted: true, Pressed: true));
        Assert.Equal(2, drafts.UnresolvedOnCurrentServer());
        var dialogs = new QueueDialogs(true, true);                                        // discard both
        var home = new HomeViewModel(_api, _nav, _session, drafts, dialogs);
        await home.ResolveCommand.ExecuteAsync();                                          // the lookup says: not recorded
        Assert.Equal(new[] { "Not found yet", "Kept entry" }, dialogs.Confirms);
        Assert.Equal(0, drafts.UnresolvedOnCurrentServer());
    }

    [Fact]
    public async Task V5_a_401_answered_after_the_next_inspector_signed_out_still_goes_to_its_owner()
    {
        var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42);
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => post.Task);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "wheel";
        var saving = vm.SubmitAsync(); var a = vm.SubmissionId;
        vm.OnDisappearing(); await SignInAs(4); await vm.OnAppearingAsync();
        await _session.EndAsync();                                                          // inspector 4 signs out
        post.SetResult(Problem(HttpStatusCode.Unauthorized, "token_expired", "Your session has expired."));
        await saving;
        Assert.True(drafts.IsPending(a));
        Assert.Contains(drafts.AllNotices, n => n.OwnerUserId == 42);
        Assert.DoesNotContain("expired", vm.ErrorMessage ?? "");
    }

    [Fact]
    public async Task V6_a_session_expiry_keeps_only_what_was_sent_as_a_pressed_entry()
    {
        // Simulator seed 1030: R4 is on its way; the inspector types a new wheel (never pressed) on the form; the server answers 401
        // for this sign-in. R4 stays pending; the typed content is kept, but NOT as a Save-pressed entry.
        var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(4);
        var post = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => post.Task);
        var vm = await OpenAs(drafts, new QueueDialogs());
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "2"; vm.Remarks = "R4";
        var saving = vm.SubmitAsync(); var a = vm.SubmissionId;
        vm.QuantityText = "1"; vm.Remarks = "R5 typed";                                     // a new wheel, typed while R4 is on its way
        post.SetResult(Problem(HttpStatusCode.Unauthorized, "token_expired", "Your session has expired."));
        await saving;
        Assert.True(drafts.IsPending(a));                                                  // R4 itself is kept as its save
        var kept = Assert.Single(drafts.AllDrafts, d => d.Remarks == "R5 typed");
        Assert.False(kept.Pressed);                                                       // never pressed
        Assert.NotEqual(a, kept.SubmissionId);
    }

    [Fact]
    public async Task V7_a_genuine_twin_typed_over_a_restored_pressed_entry_is_asked_about_and_kept_apart()
    {
        // Simulator seed 1188: a Save-pressed entry kept on the phone is restored on a form; the inspector types other details and then
        // the same details again for a second wheel. The form takes a fresh id, and Save asks about the kept entry instead of merging.
        var server = new FakeServer(); var drafts = new EntryDraftStore(new MemoryStorage());
        await SignInAs(42); ServeAndStore(server);
        var keptId = Guid.NewGuid();
        drafts.Save(new EntryDraft(42, Shop, Stage, Machine, Phen.Id, "3", "wheel", keptId, Interrupted: true, Pressed: true));
        var dialogs = new QueueDialogs(true);                                              // "Different: save it"
        var vm = await OpenAs(drafts, dialogs);
        Assert.Equal(keptId, vm.SubmissionId);                                             // the kept entry is restored
        vm.Remarks = "other"; vm.Remarks = "wheel";                                        // away, then the second wheel's (equal) details
        Assert.NotEqual(keptId, vm.SubmissionId);
        await vm.SubmitAsync();
        Assert.NotEmpty(dialogs.Confirms);
        Assert.Single(server.Stored);
        Assert.False(server.Stored.ContainsKey(keptId));
        Assert.Contains(drafts.AllDrafts, d => d.SubmissionId == keptId && d.Pressed);    // the first wheel is still kept to be sent
    }
}
