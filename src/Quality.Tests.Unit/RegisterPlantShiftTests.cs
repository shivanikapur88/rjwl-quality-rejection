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
