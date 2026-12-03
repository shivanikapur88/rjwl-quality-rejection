using System.Net;
using Quality.Core.Dtos;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Sixth full Sonnet review: a form that adopted a save still on its way keeps that id once the first form's answer
/// arrives (the repeat is replayed, never stored twice); a late "unknown" does not bring back an answered id.
/// The first test is the reviewer's probe, which failed on the code before the fix.</summary>
public sealed partial class MobileViewModelTests
{
    [Fact]
    public async Task A_reopened_form_keeps_the_adopted_id_after_the_first_save_was_answered()
    {
        var a = await FormAsync();
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => gate.Task);
        var saving = a.SubmitAsync();
        var idA = a.SubmissionId;                          // A's form gives up this id once it is stored (Astra tenth recheck)
        a.OnDisappearing();
        var b = new EntryFormViewModel(_api, _nav, _session, _drafts, _dialogs);
        await b.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.Equal(idA, b.SubmissionId);
        Assert.Contains("may still be on its way", b.Notice);
        gate.SetResult(Json(HttpStatusCode.Created, new CreateEntryResult(Saved(a.SubmissionId), false)));
        await saving;                                      // A's entry is saved on the server

        _http.Calls.Clear();
        _http.Respond = PhenomenaThen(_ => Task.FromResult(Json(HttpStatusCode.OK, new CreateEntryResult(Saved(b.SubmissionId), true))));
        await b.SubmitAsync();
        Assert.Equal(idA, PostedSubmissionId(_http.Calls.Single(c => c.Method == HttpMethod.Post).Body!));   // replayed, not a 2nd entry
        Assert.True((bool)_nav.Calls.Last().Args!["already"]);
    }

    [Fact]
    public async Task A_late_unknown_outcome_does_not_bring_back_an_answered_id()
    {
        var a = await FormAsync();
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => gate.Task);
        var saving = a.SubmitAsync();                      // A is slow
        var b = new EntryFormViewModel(_api, _nav, _session, _drafts, _dialogs);
        await b.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        _http.Respond = PhenomenaThen(_ => Task.FromResult(Json(HttpStatusCode.Created, new CreateEntryResult(Saved(b.SubmissionId), false))));
        await b.SubmitAsync();                             // B gets the answer first: saved
        gate.SetException(new TaskCanceledException("timeout"));
        await saving;                                      // A's answer is lost afterwards
        Assert.Null(_drafts.PendingFor(42, Shop.Id, Stage.Id, Machine.Id));   // not re-created as pending
    }
}
