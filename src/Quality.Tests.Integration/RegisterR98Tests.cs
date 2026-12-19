using System.Net;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Fact]
    public async Task R98_Start_reuses_the_same_attendance_and_refuses_a_stale_change()
    {
        var day = new DateOnly(2034, 10, 11);
        await using var fl = await FloorAsync(day, "R98A", levels: 2, plantPunch: true);
        Task<Res> StartFrom(Guid expected, string shift) => Post(fl.OpM, "/api/register/shift/start",
            new { stationCode = "MC-LINE", productionDate = day, shiftCode = shift,
                expectedAttendanceId = expected, app = RegisterApp.Current });
        var pair = await Task.WhenAll(StartFrom(Guid.Empty, "A"), StartFrom(Guid.Empty, "A"));
        Assert.All(pair, r => Assert.Equal(HttpStatusCode.OK, r.Status));
        var original = pair[0].Body.GetProperty("id").GetGuid();
        Assert.Equal(original, pair[1].Body.GetProperty("id").GetGuid());
        var moved = await StartFrom(original, "B");
        Assert.Equal(HttpStatusCode.OK, moved.Status);
        var active = moved.Body.GetProperty("id").GetGuid();
        Assert.NotEqual(original, active);
        var replay = await StartFrom(original, "B");
        Assert.Equal(active, replay.Body.GetProperty("id").GetGuid());
        var stale = await StartFrom(original, "A");
        Assert.Equal((HttpStatusCode.Conflict, "stint_changed"), (stale.Status, stale.Code));
        var context = await Get(fl.OpM, $"/api/register/context?date={day:yyyy-MM-dd}");
        Assert.Equal(active, context.Body.GetProperty("context").GetProperty("openShift").GetProperty("id").GetGuid());
    }
}
