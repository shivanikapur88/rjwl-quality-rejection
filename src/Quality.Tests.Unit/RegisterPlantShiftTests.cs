using Quality.Core.Services;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>
/// R59 revised (plant rule, 7 Dec): S1 06:00 to before 18:00 and S2 18:00 to before 06:00 on the plant clock (Asia/Kolkata), with
/// S2's production date the date it started; and the report mapping of old A/B/C shifts with its Unresolved bucket. Synthetic.
/// </summary>
public class RegisterPlantShiftTests
{
    private static readonly TimeZoneInfo Ist = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private static DateTime Utc(int y, int mo, int d, int h, int mi) => TimeZoneInfo.ConvertTimeToUtc(new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Unspecified), Ist);

    [Theory]
    [InlineData(2026, 12, 8, 5, 59, "2026-12-07", "S2")]    // the last minute of the night shift belongs to the day it started
    [InlineData(2026, 12, 8, 6, 0, "2026-12-08", "S1")]
    [InlineData(2026, 12, 8, 17, 59, "2026-12-08", "S1")]
    [InlineData(2026, 12, 8, 18, 0, "2026-12-08", "S2")]
    [InlineData(2026, 12, 9, 0, 0, "2026-12-08", "S2")]     // midnight
    [InlineData(2026, 12, 8, 2, 0, "2026-12-07", "S2")]     // the plant's own example: 02:00 on 8 Dec is S2 of 7 Dec
    [InlineData(2027, 1, 1, 2, 0, "2026-12-31", "S2")]      // month-end and year-end: the night of 31 Dec stays in December
    [InlineData(2027, 1, 1, 6, 0, "2027-01-01", "S1")]
    [InlineData(2027, 3, 1, 5, 59, "2027-02-28", "S2")]     // month-end of a short month
    public void S1_and_S2_boundaries_on_the_plant_clock(int y, int mo, int d, int h, int mi, string date, string shift)
    {
        var cal = PlantShifts.Calendar(Ist);
        Assert.Equal((DateOnly.Parse(date), shift), cal.Resolve(Utc(y, mo, d, h, mi)));
    }

    [Fact]
    public void An_S2_window_runs_from_18_00_to_06_00_the_next_morning()
    {
        var cal = PlantShifts.Calendar(Ist);
        Assert.Equal((Utc(2026, 12, 7, 18, 0), Utc(2026, 12, 8, 6, 0)), cal.ShiftWindow(new DateOnly(2026, 12, 7), PlantShifts.S2));
        Assert.Equal((Utc(2026, 12, 7, 6, 0), Utc(2026, 12, 7, 18, 0)), cal.ShiftWindow(new DateOnly(2026, 12, 7), PlantShifts.S1));
        Assert.Equal((Utc(2026, 12, 7, 6, 0), Utc(2026, 12, 8, 6, 0)), cal.DayWindow(new DateOnly(2026, 12, 7)));
    }

    /// <summary>R61 (Astra R60 M7): after the cutover A, B and C are switched off; an amendment keeps its A/B/C shift and is checked
    /// against that shift's own historical hours (the calendar A 06:00 / B 14:00 / C 22:00 they formed), not the whole day.</summary>
    [Fact]
    public void A_retired_A_B_C_shift_keeps_its_own_historical_window_after_the_cutover()
    {
        var old = ShiftCalendar.Default(Ist).Shifts.Select(s => new Quality.Core.Entities.ShiftDefinition { ShiftCode = s.ShiftCode, ShiftName = s.ShiftName, StartTime = s.StartTime, SortOrder = s.SortOrder, IsActive = false });
        var cal = new ShiftCalendar(PlantShifts.Definitions.Concat(old), Ist);
        var d = new DateOnly(2026, 12, 6);
        Assert.Equal(new[] { PlantShifts.S1, PlantShifts.S2 }, cal.Shifts.Select(s => s.ShiftCode));
        Assert.True(cal.HasWindow("C") && cal.HasWindow(PlantShifts.S2) && !cal.HasWindow("Z"));
        Assert.Equal((Utc(2026, 12, 6, 6, 0), Utc(2026, 12, 6, 14, 0)), cal.ShiftWindow(d, "A"));
        Assert.Equal((Utc(2026, 12, 6, 14, 0), Utc(2026, 12, 6, 22, 0)), cal.ShiftWindow(d, "B"));
        Assert.Equal((Utc(2026, 12, 6, 22, 0), Utc(2026, 12, 7, 6, 0)), cal.ShiftWindow(d, "C"));   // not the whole production day
        Assert.Equal(cal.DayWindow(d), cal.ShiftWindow(d, "Z"));                                     // an unknown code: the day
        // one retired shift alone has no end of its own: the whole day, as before
        var one = new ShiftCalendar(PlantShifts.Definitions.Append(new Quality.Core.Entities.ShiftDefinition { ShiftCode = "C", ShiftName = "C", StartTime = new(22, 0), SortOrder = 3, IsActive = false }), Ist);
        Assert.False(one.HasWindow("C"));
        Assert.Equal(one.DayWindow(d), one.ShiftWindow(d, "C"));
    }

    /// <summary>R62 (Astra R61 M6): a retired shift is checked against the schedule it belonged to (the one before S1/S2: every other
    /// shift of the table, active or retired). Retiring only C while A and B stay active keeps C 22:00 to 06:00. When that schedule
    /// cannot be established (two historical schedules share a start time, or a retired shift stands alone beside S1/S2) the hours are
    /// unknown and flagged, never the whole production day.</summary>
    [Fact]
    public void R62_M6_a_retired_shift_uses_the_schedule_it_belonged_to_or_is_flagged_when_that_cannot_be_established()
    {
        static Quality.Core.Entities.ShiftDefinition Def(string code, int h, byte order, bool active) =>
            new() { ShiftCode = code, ShiftName = code, StartTime = new(h, 0), SortOrder = order, IsActive = active };
        var d = new DateOnly(2026, 11, 20);
        // only C retired; A and B still active
        var onlyC = new ShiftCalendar([Def("A", 6, 1, true), Def("B", 14, 2, true), Def("C", 22, 3, false)], Ist);
        Assert.True(onlyC.HasWindow("C"));
        Assert.False(onlyC.HoursUnknown("C"));
        Assert.Equal((Utc(2026, 11, 20, 22, 0), Utc(2026, 11, 21, 6, 0)), onlyC.ShiftWindow(d, "C"));
        Assert.Equal((Utc(2026, 11, 20, 14, 0), Utc(2026, 11, 21, 6, 0)), onlyC.ShiftWindow(d, "B"));   // the active calendar: A and B
        // two historical schedules sharing a start time (A 06/B 14/C 22 and X 06/Y 18). R63 (Astra R62 M5): the schedule in force before
        // the cutover is named (A, B, C by default), so C keeps its hours and the other schedule's X and Y are flagged
        var two = new ShiftCalendar(PlantShifts.Definitions.Concat([Def("A", 6, 3, false), Def("B", 14, 4, false), Def("C", 22, 5, false), Def("X", 6, 6, false), Def("Y", 18, 7, false)]), Ist);
        Assert.True(two.HoursUnknown("X") && two.HoursUnknown("Y") && !two.HoursUnknown("C"));
        Assert.False(two.HoursUnknown(PlantShifts.S1) || two.HoursUnknown("Z"));      // an active or an unknown code is not "retired"
        // a retired shift alone beside S1/S2: its schedule is not in the table
        var alone = new ShiftCalendar(PlantShifts.Definitions.Append(Def("C", 22, 3, false)), Ist);
        Assert.True(alone.HoursUnknown("C"));
        // the A/B/C schedule after the cutover is unchanged (R61)
        var abc = new ShiftCalendar(PlantShifts.Definitions.Concat([Def("A", 6, 3, false), Def("B", 14, 4, false), Def("C", 22, 5, false)]), Ist);
        Assert.False(abc.HoursUnknown("C"));
        Assert.Equal((Utc(2026, 11, 20, 22, 0), Utc(2026, 11, 21, 6, 0)), abc.ShiftWindow(d, "C"));
    }

    /// <summary>R63 (Astra R62 M5): distinct start times do not make one schedule. A retired 02:00 shift of another timetable kept in
    /// the table no longer cuts the historical C short (R62 combined them: C 22:00 to 02:00, so a machine in service at 04:00 during C
    /// was refused); it has no established hours itself. The named schedule applies to bookings dated before the S1/S2 cutover only;
    /// on or after it, an A/B/C code has no hours (the schedule in force is S1/S2). A named schedule the table does not hold in full
    /// gives no hours to any retired shift.</summary>
    [Fact]
    public void R63_M5_the_historical_schedule_is_the_named_one_and_applies_before_the_cutover_only()
    {
        static Quality.Core.Entities.ShiftDefinition Def(string code, int h, byte order, bool active) =>
            new() { ShiftCode = code, ShiftName = code, StartTime = new(h, 0), SortOrder = order, IsActive = active };
        var d = new DateOnly(2026, 11, 20);
        var table = PlantShifts.Definitions.Concat([Def("A", 6, 3, false), Def("B", 14, 4, false), Def("C", 22, 5, false), Def("N", 2, 6, false)]).ToList();
        var cal = new ShiftCalendar(table, Ist, historicalUntil: new DateOnly(2026, 12, 8));
        Assert.Equal((Utc(2026, 11, 20, 22, 0), Utc(2026, 11, 21, 6, 0)), cal.ShiftWindow(d, "C"));   // 22:00 to 06:00, not to 02:00
        Assert.False(cal.HoursUnknown("C", d));
        Assert.True(cal.HoursUnknown("N", d));                                                       // another timetable's shift
        Assert.True(cal.HoursUnknown("C", new DateOnly(2026, 12, 8)) && !cal.HasWindow("C", new DateOnly(2026, 12, 8)));   // on the cutover day
        Assert.False(cal.HoursUnknown(PlantShifts.S2, new DateOnly(2026, 12, 8)));
        // the schedule named in configuration (Register:HistoricalShifts)
        var named = new ShiftCalendar(table, Ist, ["A", "B", "C", "N"]);
        Assert.Equal((Utc(2026, 11, 20, 22, 0), Utc(2026, 11, 21, 2, 0)), named.ShiftWindow(d, "C"));
        var incomplete = new ShiftCalendar(table, Ist, ["A", "B", "C", "Q"]);
        Assert.True(incomplete.HoursUnknown("C", d) && incomplete.HoursUnknown("A", d));
    }

    private static PostedFact F(string kind, DateOnly d, string shift, RegisterPayload p) => new(Guid.NewGuid(), kind, 1, d, shift, p, DateTime.UtcNow);

    [Fact]
    public void Old_shifts_are_reported_by_the_agreed_mapping_and_an_unmapped_shift_goes_to_Unresolved_with_totals_kept()
    {
        var d = new DateOnly(2034, 5, 3);
        var facts = new[]
        {
            F(RegisterKinds.Rejection, d, "A", new RegisterPayload { Category = RejectCategory.Casting, Quantity = 2 }),
            F(RegisterKinds.Rejection, d, "B", new RegisterPayload { Category = RejectCategory.MR, Quantity = 3 }),
            F(RegisterKinds.Rework, d, "B", new RegisterPayload { Operations = 4 }),
            F(RegisterKinds.Rejection, d, "C", new RegisterPayload { Category = RejectCategory.Setting, Quantity = 5 }),   // setting adds 0
            F(RegisterKinds.Rework, d.AddDays(1), PlantShifts.S1, new RegisterPayload { Operations = 1 }),
            F(RegisterKinds.Production, d, "A", new RegisterPayload()),                                                    // not a rejection or rework
        };
        var o = new ShiftMapOptions(d.AddDays(1), new Dictionary<string, string> { ["A"] = PlantShifts.S1, ["C"] = PlantShifts.S2 });
        var r = ShiftMapRules.Build(facts, d, d.AddDays(1), o);

        Assert.True(r.Balanced);
        var rep = r.ByReported.ToDictionary(t => t.Shift);
        Assert.Equal((2, 1, 2), (rep[PlantShifts.S1].Wheels, rep[PlantShifts.S1].Operations, rep[PlantShifts.S1].Bookings));
        Assert.Equal((0, 0, 1), (rep[PlantShifts.S2].Wheels, rep[PlantShifts.S2].Operations, rep[PlantShifts.S2].Bookings));
        Assert.Equal((3, 4, 2), (rep[PlantShifts.Unresolved].Wheels, rep[PlantShifts.Unresolved].Operations, rep[PlantShifts.Unresolved].Bookings));
        // booked A/B/C totals are preserved alongside, by their own codes and dates
        Assert.Equal(new[] { "A", "B", "C", "S1" }, r.ByBooked.Select(t => t.Shift));
        Assert.All(r.Rows.Where(x => x.Date == d), x => Assert.True(x.BeforeCutover));
        Assert.Contains(r.Notes, n => n.StartsWith("2 bookings (3 wheels, 4 operations)", StringComparison.Ordinal));

        // with nothing agreed, every old shift is Unresolved and nothing is split or moved
        var none = ShiftMapRules.Build(facts, d, d.AddDays(1), ShiftMapOptions.None);
        Assert.Equal(new[] { PlantShifts.S1, PlantShifts.Unresolved }, none.ByReported.Select(t => t.Shift));
        Assert.True(none.Balanced);
    }

    [Fact]
    public void A_mapping_to_anything_but_S1_or_S2_is_refused_at_start_up()
    {
        Assert.Empty(new ShiftMapOptions(null, new Dictionary<string, string> { ["A"] = "S1", ["C"] = "S2" }).Problems());
        Assert.Single(new ShiftMapOptions(null, new Dictionary<string, string> { ["B"] = "S3" }).Problems());
        Assert.Single(new ShiftMapOptions(null, new Dictionary<string, string> { ["S1"] = "S2" }).Problems());
    }
}
