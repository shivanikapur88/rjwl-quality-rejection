using Quality.Api.Infrastructure;
using Quality.Core.Entities;
using Quality.Core.Register;
using Quality.Core.Services;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R61 (Astra's review of R60): the cutover instant and the report settings at start-up. SYNTHETIC values only.</summary>
public sealed class RegisterR61ReadinessTests
{
    private static readonly TimeZoneInfo Ist = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private static readonly DateOnly Cut = new(2034, 7, 1);

    /// <summary>A legacy calendar whose production day starts at 08:00 (synthetic): A 08:00, B 16:00, C 00:00.</summary>
    private static readonly ShiftCalendar Legacy0800 = new(
    [
        new ShiftDefinition { ShiftCode = "A", ShiftName = "Shift A", StartTime = new(8, 0), SortOrder = 1 },
        new ShiftDefinition { ShiftCode = "B", ShiftName = "Shift B", StartTime = new(16, 0), SortOrder = 2 },
        new ShiftDefinition { ShiftCode = "C", ShiftName = "Shift C", StartTime = new(0, 0), SortOrder = 3 },
    ], Ist);

    private static DateTime At(DateOnly d, int h, int m, int s = 0) => TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(new TimeOnly(h, m, s)), Ist);

    /// <summary>M4: the cutover instant is the S1 start (06:00 plant time) of Register:ShiftCutover, whatever calendar is in use.</summary>
    [Fact]
    public void The_cutover_instant_is_06_00_plant_time_of_the_cutover_day()
    {
        Assert.Equal(new DateTime(2034, 7, 1, 0, 30, 0), PlantShifts.CutoverStartsUtc(Cut, Ist));   // 06:00 IST = 00:30 UTC
        Assert.False(PlantShifts.CutoverReached(null, At(Cut, 12, 0), Ist));
        Assert.False(PlantShifts.CutoverReached(Cut, At(Cut, 5, 59, 59), Ist));
        Assert.True(PlantShifts.CutoverReached(Cut, At(Cut, 6, 0), Ist));
    }

    /// <summary>M4: with a legacy calendar whose day starts at 08:00, its production date at 06:00-07:59 on the cutover day is the
    /// day before; the cutover is still reached at 06:00, so readiness refuses the legacy shifts from that instant.</summary>
    [Fact]
    public void A_legacy_calendar_starting_at_08_00_is_refused_from_06_00_of_the_cutover_day()
    {
        foreach (var before in new[] { At(Cut.AddDays(-1), 23, 0), At(Cut, 5, 59, 59) })
        {
            Assert.Null(PlantShifts.CutoverProblem(Legacy0800, Cut, before));
            Assert.False(PlantShifts.RanEarly(Legacy0800, Cut, before));
        }
        foreach (var after in new[] { At(Cut, 6, 0), At(Cut, 7, 0), At(Cut, 7, 59, 59), At(Cut, 8, 30), At(Cut.AddDays(1), 3, 0) })
        {
            Assert.Contains("run db/21", PlantShifts.CutoverProblem(Legacy0800, Cut, after)!);
            Assert.False(PlantShifts.RanEarly(Legacy0800, Cut, after));
        }
        // the R60 computation (the legacy calendar's own production date) missed 06:00-07:59 of the cutover day
        var legacyToday = Legacy0800.Resolve(At(Cut, 7, 0)).ProductionDate;
        Assert.Equal(Cut.AddDays(-1), legacyToday);
        Assert.Null(PlantShifts.CutoverProblem(Legacy0800, Cut, legacyToday));
    }

    /// <summary>M4: S1/S2 active just before the cutover instant is "ran early" (a warning); from 06:00 it is simply right.</summary>
    [Fact]
    public void S1_S2_before_the_cutover_instant_ran_early_and_from_it_is_right()
    {
        var s1s2 = PlantShifts.Calendar(Ist);
        Assert.True(PlantShifts.RanEarly(s1s2, Cut, At(Cut, 5, 59, 59)));
        Assert.Null(PlantShifts.CutoverProblem(s1s2, Cut, At(Cut, 5, 59, 59)));
        Assert.False(PlantShifts.RanEarly(s1s2, Cut, At(Cut, 6, 0)));
        Assert.Null(PlantShifts.CutoverProblem(s1s2, Cut, At(Cut, 6, 0)));
        Assert.False(PlantShifts.RanEarly(s1s2, null, At(Cut, 5, 0)));
    }

    /// <summary>Reviewer note: Reports:SettingNotRejectionFrom absent keeps the plant rule date; present and not yyyy-MM-dd stops
    /// start-up with a message naming the key.</summary>
    [Fact]
    public void A_malformed_SettingNotRejectionFrom_stops_start_up_and_an_absent_one_keeps_the_default()
    {
        Assert.Equal(ReportOptions.PlantRuleDate, ReportSettings.Options(null).SettingNotRejectionFrom);
        Assert.Equal(ReportOptions.PlantRuleDate, ReportSettings.Options("").SettingNotRejectionFrom);
        Assert.Equal(ReportOptions.PlantRuleDate, ReportSettings.Options("  ").SettingNotRejectionFrom);
        Assert.Equal(new DateOnly(2034, 7, 1), ReportSettings.Options("2034-07-01").SettingNotRejectionFrom);
        Assert.Equal(new DateOnly(2034, 7, 1), ReportSettings.Options(" 2034-07-01 ").SettingNotRejectionFrom);
        foreach (var bad in new[] { "07/12/2026", "12/07/2026", "2026-13-01", "2026-02-30", "2026-12-7", "soon", "2026-12-07T06:00" })
        {
            var ex = Assert.Throws<InvalidOperationException>(() => ReportSettings.Options(bad));
            Assert.Equal($"Reports:SettingNotRejectionFrom = '{bad}' is not a date in the form yyyy-MM-dd (for example 2026-12-07). Correct it, or remove it to use the plant rule date 2026-12-07.", ex.Message);
        }
    }
}
