using System.Net;
using Quality.Core.Dtos;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Complete Fable review after the fifth Sonnet review: a save on its way keeps its id through Clear and Back;
/// the 30-minute limit applies to an open form; answers after leaving the form do not navigate; summary refresh state.
/// Several tests started as the reviewer's probe tests (which failed on the code before the fixes).</summary>
public sealed partial class MobileViewModelTests
{
    /// <summary>Phenomena list; a by-submission lookup (Astra review) answers "not recorded" unless <paramref name="lookup"/> says
    /// otherwise; everything else goes to <paramref name="other"/>.</summary>
    private Func<HttpRequestMessage, Task<HttpResponseMessage>> PhenomenaThen(Func<HttpRequestMessage, Task<HttpResponseMessage>> other,
        Func<HttpRequestMessage, Task<HttpResponseMessage>>? lookup = null) =>
        r => r.RequestUri!.AbsolutePath.EndsWith("/phenomena") ? Task.FromResult(Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }))
           : r.RequestUri!.AbsolutePath.Contains("/by-submission/") ? (lookup ?? (_ => Task.FromResult(Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry."))))(r)
           : other(r);

    [Fact]
    public async Task Clear_while_a_save_is_on_its_way_is_ignored_and_the_retry_keeps_the_id()
    {
        var vm = await FormAsync();
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => gate.Task);
        var sentId = vm.SubmissionId;
        var saving = vm.SubmitAsync();              // slow network: the request is on its way
        await vm.ClearAsync();                      // impatient Clear (confirmed)
        Assert.Equal(sentId, vm.SubmissionId);
        Assert.Equal("3", vm.QuantityText);         // nothing was cleared
        vm.Reset();                                 // any other reset path keeps the id too
        Assert.Equal(sentId, vm.SubmissionId);
        gate.SetException(new TaskCanceledException("timeout"));   // the server got it; the answer was lost
        await saving;

        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "edge crack";
        _http.Calls.Clear();
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        await vm.SubmitAsync();
        Assert.Equal(sentId, PostedSubmissionId(_http.Calls.Single(c => c.Method == HttpMethod.Post).Body!));
    }

    [Fact]
    public async Task Back_and_reopen_while_a_save_is_on_its_way_gives_the_same_id_and_the_details_sent()
    {
        var vm = await FormAsync();                  // Cold Shot × 3, "edge crack"
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => gate.Task);
        var saving = vm.SubmitAsync();
        vm.OnDisappearing();                         // Back

        var reopened = new EntryFormViewModel(_api, _nav, _session, _drafts, _dialogs);
        await reopened.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
        Assert.Equal(vm.SubmissionId, reopened.SubmissionId);
        Assert.Equal("3", reopened.QuantityText);
        Assert.Equal("edge crack", reopened.Remarks);

        gate.SetException(new TaskCanceledException("timeout"));
        await saving;
    }

    [Fact]
    public async Task An_open_form_keeps_an_unanswered_id_after_hours_so_a_late_retry_cannot_duplicate()
    {
        var now = DateTimeOffset.UtcNow; _drafts.Now = () => now;
        var vm = await FormAsync();
        _http.Respond = PhenomenaThen(_ => throw new TaskCanceledException("timeout"));
        await vm.SubmitAsync();
        var id = vm.SubmissionId;
        await vm.ClearAsync();
        Assert.Equal(id, vm.SubmissionId);           // Clear keeps it (no duplicate)

        now += TimeSpan.FromHours(2);                // two hours later on the same tablet (Astra review: no time limit any more)
        vm.SelectedPhenomenon = vm.Phenomena.Single(); vm.QuantityText = "3"; vm.Remarks = "edge crack";
        _http.Calls.Clear();
        _http.Respond = PhenomenaThen(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        await vm.SubmitAsync();
        Assert.Equal(id, PostedSubmissionId(_http.Calls.Single(c => c.Method == HttpMethod.Post).Body!));   // the server replays it if it was saved
    }

    [Fact]
    public async Task A_save_answered_after_leaving_the_form_goes_to_Home_instead_of_navigating_or_alerting()
    {
        var vm = await FormAsync();
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        _http.Respond = PhenomenaThen(_ => gate.Task);
        var saving = vm.SubmitAsync();
        vm.OnDisappearing();                         // Back to the machine list
        gate.SetResult(Json(HttpStatusCode.Created, new CreateEntryResult(Saved(vm.SubmissionId), false)));
        await saving;
        Assert.DoesNotContain(_nav.Calls, c => c.Route == "confirmation");
        Assert.Empty(_dialogs.Alerts);                                       // Astra tenth recheck: no alert over another page either
        Assert.Contains(_drafts.TakeNotices(42), n => n.Text.Contains("was saved"));   // the receipt waits on the owner's Home
    }

    private static Func<HttpRequestMessage, Task<HttpResponseMessage>> SummaryApi(Func<DateOnly> day, Func<string> current, Func<bool>? calendarUp = null) =>
        r => Task.FromResult(r.RequestUri!.AbsolutePath switch
        {
            "/api/reports/calendar" => calendarUp?.Invoke() == false
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : Json(HttpStatusCode.OK, new CalendarDto(day(), current(), "Asia/Kolkata", new[] { new ShiftDto("A", "Shift A", "06:00"), new ShiftDto("B", "Shift B", "14:00") })),
            _ => Json(HttpStatusCode.OK, new ReportDto(day(), day(), "A", new ReportTotal(4, 2), Array.Empty<ShopTotalDto>(), Array.Empty<DayShiftTotalDto>(),
                Array.Empty<PhenomenonTotalDto>(), Array.Empty<MachineTotalDto>(), Array.Empty<string>())),
        });

    [Fact]
    public async Task Summary_on_a_past_day_keeps_its_shift_when_the_current_shift_changes()
    {
        await SignInAsync("Supervisor", 3);
        var current = "A";
        _http.Respond = SummaryApi(() => new DateOnly(2026, 11, 26), () => current);
        var s = new SummaryViewModel(_api);
        await s.OnAppearingAsync();
        await s.PreviousDayCommand.ExecuteAsync();   // yesterday, shift A
        current = "B";
        await s.RefreshCommand.ExecuteAsync();
        Assert.DoesNotContain("today", s.DayText);
        Assert.Equal("Shift A (from 06:00)", s.SelectedShift!.Name);
    }

    [Fact]
    public async Task Summary_keeps_a_calendar_error_visible_when_the_numbers_still_load()
    {
        await SignInAsync("Supervisor", 3);
        var up = true;
        _http.Respond = SummaryApi(() => new DateOnly(2026, 11, 26), () => "A", () => up);
        var s = new SummaryViewModel(_api);
        await s.OnAppearingAsync();
        up = false;
        await s.RefreshCommand.ExecuteAsync();
        Assert.Contains("may be out of date", s.ErrorMessage);
    }
}
