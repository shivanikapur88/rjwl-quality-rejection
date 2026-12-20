using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Fact]
    public async Task R87_management_uses_the_production_lock_and_limits_both_exports()
    {
        await using var fl = await FloorAsync(new DateOnly(2036, 8, 5), "R87MG", levels: 2,
            extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "2" });
        const string path = "/api/register/reports/management?month=2036-07&shift=S1%2BS2";
        var report = await fl.Mgmt.GetFromJsonAsync<JsonElement>(path);
        // 06:00 IST on day three, including the two configured days.
        Assert.Equal("2036-08-03 00:30:00Z", report.GetProperty("baselineUtc").GetString());
        foreach (var q in new[] { path, path + "&excel=true" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await fl.OpM.GetAsync(q)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await fl.SupA.GetAsync(q)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await fl.Pqm.GetAsync(q)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await fl.Admin.GetAsync(q)).StatusCode);
        }
        var boundary = new DateTimeOffset(2036,8,3,0,30,0,TimeSpan.Zero);
        foreach (var delta in new[]{-1,0,1})
        {
            fl.Clock.Now = boundary.AddSeconds(delta);
            var snapshot = await fl.Mgmt.GetFromJsonAsync<JsonElement>(path);
            Assert.Equal(delta < 0 ? "2036-08-02 00:30:00Z" : "2036-08-03 00:30:00Z",
                snapshot.GetProperty("baselineUtc").GetString());
        }
        var excel = await fl.Mgmt.GetByteArrayAsync(path + "&excel=true");
        Assert.True(excel.AsSpan().StartsWith("PK"u8));
    }

    [Fact]
    public async Task R87_shared_hold_requires_a_valid_model_cavity_and_an_explicit_disposition()
    {
        var day = new DateOnly(2036, 8, 6);
        await using var fl = await FloorAsync(day, "R87HL", levels: 2);
        const string path = "/api/register/issues";
        var hold = new { id = Guid.NewGuid(), station = "MC-LINE", date = day, shift = "A", issue = 8,
            modelId = fl.Model, @ref = "SYN-R87HL" };
        Assert.Equal(HttpStatusCode.OK, (await fl.OpM.PostAsJsonAsync(path, hold)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await fl.OpM.PostAsJsonAsync(path, hold with { id = Guid.NewGuid() })).StatusCode);
        var url = path + "/" + hold.id;
        Assert.Equal(HttpStatusCode.BadRequest, (await fl.SupA.PostAsJsonAsync(url+"/resolve", new { cavity = "unknown" })).StatusCode);
        foreach (var _ in Enumerable.Range(0,2))
            Assert.Equal(HttpStatusCode.OK, (await fl.SupA.PostAsJsonAsync(url+"/resolve", new { cavity = "S1" })).StatusCode);
        // Confirming the cavity does not release the physical tag.
        Assert.Equal(HttpStatusCode.Conflict, (await fl.OpM.PostAsJsonAsync(path, hold with { id = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await fl.Pqm.PostAsJsonAsync(url+"/finish", new { bookingId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await fl.OpM.PostAsJsonAsync(url+"/finish", new { released = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await fl.SupA.PostAsJsonAsync(url+"/finish", new { released = true })).StatusCode);
        var events = await SqlFixture.Scalar<int>(F.MasterCs, $"SELECT COUNT(*) FROM qa.AuditLog WHERE EntityType='RegisterIssue' AND EntityId='{hold.id}'");
        Assert.Equal(3, events);

        var next = hold with { id = Guid.NewGuid(), @ref = "SYN-BOOKED" };
        Assert.Equal(HttpStatusCode.OK, (await fl.OpM.PostAsJsonAsync(path, next)).StatusCode);
        var second = path + "/" + next.id;
        Assert.Equal(HttpStatusCode.OK, (await fl.SupA.PostAsJsonAsync(second+"/resolve", new { cavity = "S1" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", day, "A", fl.M1)).Status);
        var reject = Rej(fl.M1, RejectCategory.CRAM, "MC", "GDC", 1, "AIR LEAKAGE", model: fl.Model, die: fl.Die1)
            with { CastingDate = day, HoldTag = next.@ref };
        var unrelated = await Punch(fl.OpM, "MC-LINE", day, "A", RegisterKinds.Rejection, reject with { HoldTag = "SYN-OTHER" });
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, unrelated, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, unrelated, 1, Decisions.Approve)).Status);
        var wrong = new { bookingId = unrelated, effectiveId = unrelated, effectiveVersion = 1 };
        Assert.Equal(HttpStatusCode.Conflict, (await fl.SupA.PostAsJsonAsync(second+"/finish", wrong)).StatusCode);
        var booking = await Punch(fl.OpM, "MC-LINE", day, "A", RegisterKinds.Rejection, reject);
        var link = new { bookingId = booking, effectiveId = booking, effectiveVersion = 1 };
        Assert.Equal(HttpStatusCode.Conflict, (await fl.SupA.PostAsJsonAsync(second+"/finish", link)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, booking, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, booking, 1, Decisions.Approve)).Status);
        var choices = await fl.SupA.GetFromJsonAsync<JsonElement[]>(second+"/candidates");
        Assert.Equal(booking, Assert.Single(choices!).GetProperty("bookingId").GetGuid());
        Assert.Equal(HttpStatusCode.Conflict, (await fl.SupA.PostAsJsonAsync(second+"/finish", link with { effectiveVersion=2 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await fl.SupA.PostAsJsonAsync(second+"/finish", link)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await fl.SupA.PostAsJsonAsync(second+"/finish", link)).StatusCode);
    }
}
