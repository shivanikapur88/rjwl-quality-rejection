using System.Net;
using Quality.Core.Analysis;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>Analysis release: the day summary compares the same production day and shift with the plant register, and opens the
/// dashboard's Daily Reconciliation for that day and shift.</summary>
public sealed partial class MobileViewModelTests
{
    private sealed class Links : IExternalLinks { public List<Uri> Opened { get; } = new(); public Task OpenAsync(Uri uri) { Opened.Add(uri); return Task.CompletedTask; } }
    private sealed class AnaSettings : IAppSettings { public string BaseUrl { get; set; } = "https://qr.plant.example/"; }

    private static ReconciliationDto Recon(DateOnly day) => new(
        new AnalysisHeaderDto("SYNTHETIC workbook", Guid.NewGuid(), new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 27), DateTime.UtcNow, day, day, null, [], []),
        day, "B", "The register is daily: shift B applies only to the live app records below.", "Normal", "Production day",
        [new ReconRowDto("mr", "MR (machining rejection)", 26, 28, 2, "Differs", "Calculated exceeds the register by 2.", "Register: MR", "Machining stage sheet", [], false),
         new ReconRowDto("gdc", "GDC production", 4540, 4540, 0, "Matched", "Both sources agree.", "Register", "Model-wise", [], false)],
        new ReconPeriodDto(day, day, 0, 0, 0, 0, null, 0, 0, 0, [], [], 0, 0, [], [], 0));

    [Fact]
    public async Task Summary_compares_the_same_day_and_shift_with_the_plant_register_and_opens_the_reconciliation()
    {
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 3, "S1", "Sup", "Supervisor"));
        var day = new DateOnly(2026, 11, 27);
        _http.Respond = r => Task.FromResult(r.RequestUri!.AbsolutePath.EndsWith("/calendar")
            ? Json(HttpStatusCode.OK, new CalendarDto(day, "B", "Asia/Kolkata", new[] { new ShiftDto("A", "Shift A", "06:00"), new ShiftDto("B", "Shift B", "14:00") }))
            : r.RequestUri.AbsolutePath.EndsWith("/analysis/reconciliation") ? Json(HttpStatusCode.OK, Recon(day))
            : Json(HttpStatusCode.OK, new ReportDto(day, day, "B", new ReportTotal(0, 0), Array.Empty<ShopTotalDto>(), Array.Empty<DayShiftTotalDto>(), Array.Empty<PhenomenonTotalDto>(), Array.Empty<MachineTotalDto>(), Array.Empty<string>())));
        var links = new Links();
        var vm = new SummaryViewModel(_api, new AnaSettings(), links);
        await vm.OnAppearingAsync();
        Assert.False(vm.HasRegister);                                                    // read only when asked: the summary stays as fast as before
        await vm.CompareRegisterCommand.ExecuteAsync();
        Assert.Contains("/api/analysis/reconciliation?date=2026-11-27&shiftCode=B", _http.Calls.Last().Path);
        Assert.Equal("Production day", vm.RegisterStatus);
        var mr = vm.RegisterLines.Single(l => l.Name.StartsWith("MR"));
        Assert.Equal(("Differs (+2)", "26 / 28"), (mr.Detail, mr.Value));
        Assert.Contains("1 match · 1 differ · 0 not compared", vm.RegisterNote); Assert.Contains("daily (no shift detail)", vm.RegisterNote);
        await vm.OpenReconciliationCommand.ExecuteAsync();
        Assert.Equal("https://qr.plant.example/dashboard/#view=recon&date=2026-11-27&shift=B", Assert.Single(links.Opened).ToString());
        await vm.PreviousDayCommand.ExecuteAsync();                                       // another day: the old comparison is not kept under it
        Assert.False(vm.HasRegister); Assert.Empty(vm.RegisterLines);
        Assert.StartsWith("Compare with the plant register", vm.RegisterNote);                           // nor its note
        await vm.NextDayCommand.ExecuteAsync(); await vm.CompareRegisterCommand.ExecuteAsync();
        vm.SelectedShift = vm.ShiftOptions[1];                                            // another shift: reset too
        Assert.False(vm.HasRegister); Assert.StartsWith("Compare with the plant register", vm.RegisterNote);
    }

    [Fact]
    public async Task Summary_never_says_no_differences_when_nothing_could_be_compared()
    {
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 3, "S1", "Sup", "Supervisor"));
        var day = new DateOnly(2026, 11, 27);
        var rec = Recon(day) with { Rows = [new ReconRowDto("mr", "MR", null, null, null, "Not recorded", "", "Register: MR", "Machining stage sheet", [], false),
            new ReconRowDto("overall", "Overall", null, null, null, "Rejection data missing", "", "Register", "Stage", [], true)] };
        _http.Respond = r => Task.FromResult(r.RequestUri!.AbsolutePath.EndsWith("/calendar")
            ? Json(HttpStatusCode.OK, new CalendarDto(day, "A", "Asia/Kolkata", new[] { new ShiftDto("A", "Shift A", "06:00") }))
            : r.RequestUri.AbsolutePath.EndsWith("/analysis/reconciliation") ? Json(HttpStatusCode.OK, rec)
            : Json(HttpStatusCode.OK, new ReportDto(day, day, "A", new ReportTotal(0, 0), Array.Empty<ShopTotalDto>(), Array.Empty<DayShiftTotalDto>(), Array.Empty<PhenomenonTotalDto>(), Array.Empty<MachineTotalDto>(), Array.Empty<string>())));
        var vm = new SummaryViewModel(_api);
        await vm.OnAppearingAsync(); await vm.CompareRegisterCommand.ExecuteAsync();
        Assert.DoesNotContain("All measures match", vm.RegisterNote);
        Assert.Contains("0 match · 0 differ · 2 not compared", vm.RegisterNote);
    }

    [Fact]
    public async Task Summary_register_comparison_shows_why_it_is_unavailable()
    {
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 3, "S1", "Sup", "Supervisor"));
        var day = new DateOnly(2026, 11, 27);
        _http.Respond = r => Task.FromResult(r.RequestUri!.AbsolutePath.EndsWith("/calendar")
            ? Json(HttpStatusCode.OK, new CalendarDto(day, "A", "Asia/Kolkata", new[] { new ShiftDto("A", "Shift A", "06:00") }))
            : r.RequestUri.AbsolutePath.EndsWith("/analysis/reconciliation") ? Problem(HttpStatusCode.NotFound, "no_analysis_dataset", "No analysis dataset has been published yet.")
            : Json(HttpStatusCode.OK, new ReportDto(day, day, "A", new ReportTotal(0, 0), Array.Empty<ShopTotalDto>(), Array.Empty<DayShiftTotalDto>(), Array.Empty<PhenomenonTotalDto>(), Array.Empty<MachineTotalDto>(), Array.Empty<string>())));
        var vm = new SummaryViewModel(_api);
        await vm.OnAppearingAsync();
        await vm.CompareRegisterCommand.ExecuteAsync();
        Assert.False(vm.HasRegister); Assert.Contains("No analysis dataset", vm.RegisterNote);
        Assert.False(vm.OpenReconciliationCommand.CanExecute(null));                     // no browser link without settings and a link opener
    }

    private sealed class FailingLinks : IExternalLinks { public Task OpenAsync(Uri uri) => throw new InvalidOperationException("no browser"); }

    [Fact]
    public async Task Summary_says_so_when_the_browser_cannot_be_opened()
    {
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 3, "S1", "Sup", "Supervisor"));
        var day = new DateOnly(2026, 11, 27);
        _http.Respond = r => Task.FromResult(r.RequestUri!.AbsolutePath.EndsWith("/calendar")
            ? Json(HttpStatusCode.OK, new CalendarDto(day, "A", "Asia/Kolkata", new[] { new ShiftDto("A", "Shift A", "06:00") }))
            : Json(HttpStatusCode.OK, new ReportDto(day, day, "A", new ReportTotal(0, 0), Array.Empty<ShopTotalDto>(), Array.Empty<DayShiftTotalDto>(), Array.Empty<PhenomenonTotalDto>(), Array.Empty<MachineTotalDto>(), Array.Empty<string>())));
        var vm = new SummaryViewModel(_api, new AnaSettings(), new FailingLinks());
        await vm.OnAppearingAsync();
        await vm.OpenReconciliationCommand.ExecuteAsync();
        Assert.Contains("browser could not be opened", vm.ErrorMessage);
    }

    [Fact]
    public async Task Summary_clears_the_register_comparison_when_the_production_day_rolls_over()
    {
        // Fable check (r4): compare on 26 Nov; the calendar moves on to 27 Nov; a refresh shows 27 Nov without 26 Nov's comparison.
        await _session.StartAsync(new LoginResponse("tok", DateTime.UtcNow.AddHours(8), 3, "S1", "Sup", "Supervisor"));
        var today = new DateOnly(2026, 11, 26);
        _http.Respond = r => Task.FromResult(r.RequestUri!.AbsolutePath.EndsWith("/calendar")
            ? Json(HttpStatusCode.OK, new CalendarDto(today, "A", "Asia/Kolkata", new[] { new ShiftDto("A", "Shift A", "06:00") }))
            : r.RequestUri.AbsolutePath.EndsWith("/analysis/reconciliation") ? Json(HttpStatusCode.OK, Recon(today))
            : Json(HttpStatusCode.OK, new ReportDto(today, today, "A", new ReportTotal(0, 0), Array.Empty<ShopTotalDto>(), Array.Empty<DayShiftTotalDto>(), Array.Empty<PhenomenonTotalDto>(), Array.Empty<MachineTotalDto>(), Array.Empty<string>())));
        var vm = new SummaryViewModel(_api, new AnaSettings(), new Links());
        await vm.OnAppearingAsync(); await vm.CompareRegisterCommand.ExecuteAsync();
        Assert.True(vm.HasRegister);
        today = new DateOnly(2026, 11, 27);
        await vm.RefreshAllAsync();
        Assert.False(vm.HasRegister); Assert.Empty(vm.RegisterLines); Assert.Equal("", vm.RegisterStatus);
        Assert.StartsWith("Compare with the plant register", vm.RegisterNote);
    }
}
