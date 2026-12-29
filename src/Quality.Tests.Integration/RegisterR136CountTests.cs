using System.Net;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Fact]
    public async Task R136_P1_preview_distinguishes_a_recorded_count_from_a_later_counter_value()
    {
        await using var own = new SqlFixture();
        await own.InitializeAsync();
        await using var a = await AssistAsync("P136", own);
        a.Rows(a.Mc(200));
        var first = await a.Preview(a.Op, a.F.M1);
        Assert.Equal("current", first.State);
        Assert.False(first.Body.TryGetProperty("countRecorded", out var saved) && saved.GetBoolean());
        var result = await Send(a, Prod(a.F.M1, 200, a.F.Model) with { GrossMachining = true }, kind: "Production");
        Assert.Equal(HttpStatusCode.Created, result.Status);
        a.F.Clock.Now = a.T0.AddSeconds(2);
        a.Rows(a.Mc(340,a.F.Clock.Now));
        var next = await a.Preview(a.Op, a.F.M1);
        Assert.Equal("current", next.State);
        Assert.True(next.Body.GetProperty("countRecorded").GetBoolean());
    }
}
