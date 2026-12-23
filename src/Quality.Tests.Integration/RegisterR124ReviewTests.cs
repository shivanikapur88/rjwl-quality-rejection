using System.Net;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R124, findings of the independent review of the round. Synthetic data only.</summary>
public sealed partial class RegisterTests
{
    /// <summary>A shift change got no answer and the person stays: the shift they are on is started again as a new attendance. The unanswered
    /// request names the old one, so it changes nothing if it still arrives.</summary>
    [Fact]
    public async Task R124_staying_on_the_shift_shuts_out_the_unanswered_change()
    {
        var day = new DateOnly(2036, 10, 14);
        await using var fl = await FloorAsync(day, "R124S", levels: 2, plantPunch: true);
        Task<Res> From(Guid expected, string shift, bool renew) => Post(fl.OpM, "/api/register/shift/start",
            new { stationCode = "MC-LINE", productionDate = day, shiftCode = shift, expectedAttendanceId = expected, renew, app = RegisterApp.Current });
        async Task<Guid> Open() => (await Get(fl.OpM, $"/api/register/context?date={day:yyyy-MM-dd}")).Body.GetProperty("context").GetProperty("openShift").GetProperty("id").GetGuid();
        var first = (await From(Guid.Empty, "A", false)).Body.GetProperty("id").GetGuid();
        var stay = await From(first, "A", true);
        Assert.Equal(HttpStatusCode.OK, stay.Status);
        var kept = stay.Body.GetProperty("id").GetGuid(); Assert.NotEqual(first, kept);
        var late = await From(first, "B", false);
        Assert.Equal((HttpStatusCode.Conflict, "stint_changed"), (late.Status, late.Code));
        Assert.Equal(kept, await Open());
        // the same request again, its answer lost, gives the same attendance; without renew nothing is started again
        Assert.Equal(kept, (await From(first, "A", true)).Body.GetProperty("id").GetGuid());
        Assert.Equal(kept, (await From(kept, "A", false)).Body.GetProperty("id").GetGuid());
        // the change won the race: staying is refused, nothing moves back
        Assert.Equal(HttpStatusCode.OK, (await From(kept, "B", false)).Status);
        Assert.Equal((HttpStatusCode.Conflict, "stint_changed"), ((await From(kept, "A", true)).Status, (await From(kept, "A", true)).Code));
        // one shift, one line in the handover: the same person is not shown as two
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, $"SELECT COUNT(*) FROM qa.ShiftAttendance WHERE UserId = (SELECT UserId FROM qa.ShiftAttendance WHERE Id = '{first}') AND EndedAt IS NULL"));
    }

    /// <summary>The answer to a HOLD was lost. The station, the model or the day may be closed to the person when the tablet asks again.</summary>
    [Theory]
    [InlineData("station")]
    [InlineData("model")]
    public async Task R124_a_stored_hold_is_confirmed_whatever_changed_since(string change)
    {
        var day = new DateOnly(2036, 10, change == "station" ? 16 : 18);
        await using var fl = await FloorAsync(day, change == "station" ? "R124T" : "R124M", levels: 2);
        const string path = "/api/register/issues";
        var hold = new { id = Guid.NewGuid(), station = "MC-LINE", date = day, shift = "A", issue = 8, modelId = fl.Model, @ref = "SYN-R124" + change };
        Assert.Equal(HttpStatusCode.OK, (await Post(fl.OpM, path, hold)).Status);
        var update = change == "station" ? "UPDATE qa.RegisterStations SET IsActive = 0 WHERE StationCode = 'MC-LINE'" : $"UPDATE qa.RegisterModels SET IsActive = 0 WHERE Id = {fl.Model}";
        await using (var c = new Microsoft.Data.SqlClient.SqlConnection(F.MasterCs)) { await c.OpenAsync(); await SqlFixture.Exec(c, update); }
        try
        {
            var again = await Post(fl.OpM, path, hold);
            Assert.Equal(HttpStatusCode.OK, again.Status); Assert.Equal(hold.id, again.Body.GetProperty("id").GetGuid());
            Assert.Equal(HttpStatusCode.Conflict, (await Post(fl.OpM, path, hold with { @ref = "SYN-OTHER" })).Status);   // the same number for something else
            var fresh = await Post(fl.OpM, path, hold with { id = Guid.NewGuid(), @ref = "SYN-NEW" });
            if (change == "station") Assert.Equal((HttpStatusCode.Forbidden, "issue_station"), (fresh.Status, fresh.Code)); else Assert.Equal(HttpStatusCode.BadRequest, fresh.Status);
            Assert.NotEqual(HttpStatusCode.OK, (await Post(fl.SupA, path, hold)).Status);   // another person is told nothing
        }
        finally { await using var c = new Microsoft.Data.SqlClient.SqlConnection(F.MasterCs); await c.OpenAsync(); await SqlFixture.Exec(c, update.Replace("= 0", "= 1")); }
    }
}
