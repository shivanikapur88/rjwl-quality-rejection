using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R125. The findings of the independent review of R124, through the API. Synthetic data only.</summary>
public sealed partial class RegisterTests
{
    // M1: a site setting cannot switch a confirmed safeguard off. The service does not start, so nobody books under the weaker rule.
    [Theory]
    [InlineData("LeakNoRetest")]
    [InlineData("CavityRequired")]
    [InlineData("OneWeldPerBooking")]
    [InlineData("CastingDateAtMachining")]
    [InlineData("StageTraceability")]
    public void R125_the_service_does_not_start_with_a_confirmed_safeguard_switched_off(string setting)
    {
        var cfg = Trial100(); cfg["Register:Enabled"] = "true"; cfg["Register:SyntheticData"] = "true"; cfg["Register:ApprovalLevels"] = "2"; cfg["Register:OneWheelPerPunch"] = "true"; cfg["Register:CavityRequired"] = "true";
        using (var good = F.CreateFactory(cfg)) good.CreateClient().Dispose();
        cfg["Register:" + setting] = "false";
        using var app = F.CreateFactory(cfg);
        var e = Assert.ThrowsAny<Exception>(() => app.CreateClient());
        Assert.Contains(setting, e.ToString()); Assert.Contains("ConfirmedRules", e.ToString());
    }

    // Workstream 9: who reads what, and every figure follows the approved bookings and nothing else.
    [Fact]
    public async Task R125_management_reads_approved_figures_only_and_every_adjustment_reconciles()
    {
        var D = new DateOnly(2036, 9, 8);
        await using var f = await FloorAsync(D, "R125M", 2, true, Trial100());
        string day = $"from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var (yes, no) = (HttpStatusCode.OK, HttpStatusCode.Forbidden);
        foreach (var (url, maker, incharge, hod, mgmt) in new[]
        {
            ($"/api/register/reports/morning?date={D:yyyy-MM-dd}", no, yes, yes, yes), ($"/api/register/reports/period?{day}", no, yes, yes, yes),
            ("/api/register/reports/management?month=2036-09&shift=S1%2BS2", no, no, yes, yes), ("/api/register/reports/management?month=2036-09&shift=S1&excel=true", no, no, yes, yes),
            ("/api/register/export/machining-review?month=2036-09&shift=S1", no, no, yes, yes),
        })
            Assert.Equal((url, maker, incharge, hod, mgmt), (url, (await f.OpM.GetAsync(url)).StatusCode, (await f.SupA.GetAsync(url)).StatusCode, (await f.Pqm.GetAsync(url)).StatusCode, (await f.Mgmt.GetAsync(url)).StatusCode));
        Assert.Equal(no, (await f.Mgmt.GetAsync($"/api/register/allocations?day={D:yyyy-MM-dd}")).StatusCode);

        Assert.Equal(yes, (await Start(f.OpM, "MC-LINE", D, "A", f.M1)).Status);
        async Task Sign(Guid id) { Assert.Equal(yes, (await Decide(f.SupA, id, 1, Decisions.Verify)).Status); Assert.Equal(yes, (await Decide(f.Pqm, id, 1, Decisions.Approve)).Status); }
        await Sign(await Punch(f.OpM, "MC-LINE", D, "A", RegisterKinds.Production, Prod(f.M1, 200, f.Model) with { GrossMachining = true }));
        var p = Rej(f.M1, "MR", "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with { CastingDate = D, CastingShift = "A" };
        var made = new List<Guid>();
        for (var i = 0; i < 4; i++) 
        {
            f.Clock.Now = f.Clock.Now.AddSeconds(1);
            made.Add(await Punch(f.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, p with { DetectedLocal = f.Clock.Now.ToOffset(TimeSpan.FromHours(5.5)).ToString("yyyy-MM-ddTHH:mm"),
                DetectionShift = "A", DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime) }));
        }

        async Task Is(int approved, string because)
        {
            foreach (var who in new[] { f.Mgmt, f.Pqm })
            {
                var morning = Figures(await Get(who, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).GetProperty("rejectedApproved").GetInt32();
                var facts = (await Get(who, $"/api/register/submissions?{day}")).Body.EnumerateArray().Select(x => x.GetProperty("submission"))
                    .Where(x => x.GetProperty("kind").GetString() == RegisterKinds.Rejection && x.GetProperty("status").GetString() == "Approved").ToArray();
                // an approved reversal takes one away; the entry it reverses stays in the list
                var net = facts.Count(x => !x.GetProperty("isReversal").GetBoolean() && x.GetProperty("amendsSubmissionId").ValueKind == JsonValueKind.Null) - facts.Count(x => x.GetProperty("isReversal").GetBoolean());
                Assert.Equal((because, approved, approved), (because, morning, net));
            }
            var mr = Rates((await Get(f.Mgmt, $"/api/register/reports/period?{day}")).Body)["MR"].GetProperty("text").GetString()!;
            Assert.StartsWith($"MR: {approved} / 200", mr);
        }
        await Is(0, "nothing is approved");
        foreach (var id in made.Take(3)) Assert.Equal(yes, (await Decide(f.SupA, id, 1, Decisions.Verify)).Status);
        await Is(0, "verified is not approved");
        Assert.Equal(no, (await Decide(f.SupB, made[0], 1, Decisions.Approve)).Status);
        Assert.NotEqual(yes, (await Decide(f.Mgmt, made[0], 1, Decisions.Approve)).Status);
        foreach (var id in made.Take(3)) Assert.Equal(yes, (await Decide(f.Pqm, id, 1, Decisions.Approve)).Status);
        await Is(3, "the HOD approved three, the fourth waits");
        var undo = await Submit(f.SupA, "MC-LINE", D, "A", RegisterKinds.Rejection, new RegisterPayload(), amends: made[0], reversal: true, reason: "SYN double count");
        Assert.Equal(HttpStatusCode.Created, undo.Status);
        await Is(3, "a reversal that waits changes nothing");
        Assert.Equal(yes, (await Decide(f.Pqm, undo.Id, 1, Decisions.Approve)).Status);
        await Is(2, "the approved reversal takes one away");

        // month-end: the HOD has until the 2nd, a second HOD signs, and then the month is final for everybody
        f.Clock.Now = DateTimeOffset.Parse("2036-10-01T06:00:00Z");
        Assert.Equal("month_closed", (await Submit(f.SupA, "MC-LINE", D, "A", RegisterKinds.Rejection, new RegisterPayload(), amends: made[1], reversal: true, reason: "SYN late")).Code);
        var late = await Submit(f.Pqm, "MC-LINE", D, "A", RegisterKinds.Rejection, new RegisterPayload(), amends: made[1], reversal: true, reason: "SYN late");
        Assert.True(late.Status == HttpStatusCode.Created, late.ToString());
        Assert.NotEqual(yes, (await Decide(f.Pqm, late.Id, 1, Decisions.Approve)).Status);
        await Is(2, "the HOD's own correction waits for another HOD");
        f.Clock.Now = DateTimeOffset.Parse("2036-10-03T06:00:00Z");
        Assert.NotEqual(yes, (await Decide(f.Pqm, late.Id, 1, Decisions.Approve)).Status);
        Assert.NotEqual(HttpStatusCode.Created, (await Submit(f.Pqm, "MC-LINE", D, "A", RegisterKinds.Rejection, new RegisterPayload(), amends: made[2], reversal: true, reason: "SYN too late")).Status);
        await Is(2, "the final month stays as it was approved");
    }
}
