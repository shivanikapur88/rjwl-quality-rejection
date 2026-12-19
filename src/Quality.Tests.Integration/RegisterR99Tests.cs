using System.Net;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Fact]
    public async Task R99_Move_rejects_stale_punch_and_accepts_pre_move_queue_once()
    {
        var day = new DateOnly(2034, 10, 11);
        await using var fl = await FloorAsync(day, "R99A");
        var first = await Start(fl.OpM, "MC-LINE", day, "A", fl.M1);
        var a = first.Body.GetProperty("id").GetGuid();
        var before = fl.Clock.Now.AddSeconds(10);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", day, "B", fl.M1)).Status);
        var id = Guid.NewGuid();
        Task<Res> Punch(Guid? attendance, DateTimeOffset? at = null) =>
            Submit(fl.OpM, "MC-LINE", day, "A", RegisterKinds.Production, Prod(fl.M1, 0), id,
                   stint: attendance, queuedAt: at);
        foreach (var refused in new[] { await Punch(a), await Punch(null), await Punch(a, fl.Clock.Now),
            await Punch(a, fl.Clock.Now.AddSeconds(1)), await Punch(a, before.AddMinutes(-1)) })
            Assert.Equal((HttpStatusCode.Conflict, "stint_changed"), (refused.Status, refused.Code));
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs,
            "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId=@id", ("@id", id)));
        Assert.Equal(HttpStatusCode.Created, (await Punch(a, before)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Punch(a, before)).Status);
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs,
            "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId=@id", ("@id", id)));
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        var next = await Start(fl.OpM, "MC-LINE", day, "A", fl.M1);
        Assert.NotEqual(a, next.Body.GetProperty("id").GetGuid());
        Assert.Equal("stint_changed", (await Submit(fl.OpM, "MC-LINE", day, "A",
            RegisterKinds.Production, Prod(fl.M1, 0), stint: a)).Code);
    }
}
