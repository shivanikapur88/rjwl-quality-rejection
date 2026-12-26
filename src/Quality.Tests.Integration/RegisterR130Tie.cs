using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R129: corrections from the deep check of R128 that need the server.</summary>
public sealed partial class RegisterTests
{
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R130_TiedChanges(bool snapshot) => WithSnapshotAsync(snapshot, t => t.TieRequestAsync());

    private async Task TieRequestAsync()
    {
        var d = new DateOnly(2037, 4, 8); await using var f = await FloorAsync(d, "SYN-TIE", 2, false);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var tester = await MakerAsync(f, d, "LEAK"); var wheel = 0;
        var kinds = new (string Kind, string Station, HttpClient Maker, Func<int, RegisterPayload> P)[]
        {
            (RegisterKinds.Rejection, "MC-LINE", f.OpM, n => Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", "n" + n, f.Model, f.Die1)),
            (RegisterKinds.Production, "MC-LINE", f.OpM, n => Prod(f.M1, 40 + n, f.Model, f.Die1)),
            (RegisterKinds.Rework, "MC-LINE", f.OpM, n => R76Fault(f.Model, 1) with { Remarks = "n" + n }),
            (RegisterKinds.LeakTest, "LEAK", tester, n => new() { MachineId = f.M1, WheelId = $"SYN-R129-{++wheel}", CastingDate = d.AddDays(-1), LeakResult = "Pass" }),
        };
        void Tick() => f.Clock.Now = f.Clock.Now.AddMinutes(1);
        Task<Res> Approve(Guid id) => Decide(f.Pqm, id, 1, Decisions.Approve);
        foreach (var (kind, station, maker, p) in kinds)
        {
            async Task<Guid> Ask(HttpClient who, Guid root, int n, bool cancel = false) { var id = await Change(who, station, d, kind, p(n), root, cancel); return id; }
            Tick(); var root = await Posted(f, maker, station, d, kind, p(1));
            // of two changes, the one made last stays, whichever is approved first
            var older = await Ask(f.SupA, root, 2); var newer = await Ask(f.SupB, root, 3);
            var (first, second, _) = await AtTheWrite(f, () => Approve(newer), () => Approve(older));

            Assert.Equal(HttpStatusCode.OK,first.Status);
            Assert.Equal(HttpStatusCode.Conflict,second.Status);
            using var read = f.App.Services.CreateScope();
            var fact = (await read.ServiceProvider.GetRequiredService<RegisterService>()
                .PeriodFactsAsync(null, d, d)).Booked.Single(x => x.SubmissionId == root);
            if (kind == RegisterKinds.Production) Assert.Equal(43, fact.Payload.Produced);
            else if (kind == RegisterKinds.LeakTest) Assert.Equal($"SYN-R129-{wheel}", fact.Payload.WheelId);
            else Assert.Equal("n3", fact.Payload.Remarks);
        }
    }
}
