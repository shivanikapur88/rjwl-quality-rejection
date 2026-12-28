using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;
namespace Quality.Tests.Integration;

/// <summary>R112: the plant's confirmed answers B6 (a HOLD closes when its rejection is approved) and D11 (an offline rejection
/// saved during its shift and delivered after the shift closed is booked against its detection day and shift).</summary>
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R130_ExpiredOffline()
    {
        var d = new DateOnly(2037, 9, 16);
        await using var f = await FloorAsync(d, "AS72", 2, true, Trial100());
        f.Clock.Now = DateTimeOffset.Parse("2037-09-16T03:40:00Z");
        var stint = (await Start(f.OpM, "MC-LINE", d, "A", f.M1)).Body.GetProperty("id").GetGuid();
        var prod = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Production, Prod(f.M1, 100, f.Model) with { GrossMachining = true });
        var first = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, Rej(f.M1, "MR", "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with {
            CastingDate = d, CastingShift = "A", DetectedLocal = "2037-09-16T09:10", DetectionShift = "A",
            DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime) });
        f.Clock.Now = f.Clock.Now.AddMinutes(30);
        var saved = f.Clock.Now;   // saved on the tablet, no network
        var p = Rej(f.M1, "MR", "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with {
            CastingDate = d, CastingShift = "A", DetectedLocal = "2037-09-16T09:40", DetectionShift = "A",
            DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(saved.UtcDateTime) };
        f.Clock.Now = f.Clock.Now.AddMinutes(10);
        await ReviewAndZeroAsync(f, f.OpM, "MC-LINE", f.Cnc, d, "A", true);
        Assert.Equal(HttpStatusCode.OK, (await Close(f.OpM, f.Cnc, d, "A", stint: stint)).Status);
        var close = await Close(f.Pqm, f.Cnc, d, "A");
        Assert.True(close.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, close.ToString());

        f.Clock.Now = f.Clock.Now.AddHours(2);   // the tablet reconnects
        var key = Guid.NewGuid();
        // Punched now, on a live tablet (not saved offline): the closed shift refuses it as before.
        var live = p with { DetectedLocal = f.Clock.Now.UtcDateTime.AddMinutes(330).ToString("yyyy-MM-dd'T'HH:mm"),
            DeviceCapturedAt = ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime) };
        Assert.Equal("shift_closed", (await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, live, key, stint: stint)).Code);
        // Saved after the close (the tablet's capture stamp no longer matches the save), or before this stint began: still refused.
        Assert.Equal("shift_closed", (await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p, stint: stint, queuedAt: f.Clock.Now)).Code);
        var early = DateTimeOffset.Parse("2037-09-16T03:30:00Z");
        Assert.Equal("shift_closed", (await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection,
            p with { DetectedLocal = "2037-09-16T09:00", DeviceCapturedAt = ProductionRules.UtcStamp(early.UtcDateTime) }, stint: stint, queuedAt: early)).Code);
        // Production after close stays refused: only rejections are carried.
        Assert.Equal("shift_closed", (await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Production, Prod(f.M1, 0, f.Model) with { GrossMachining = true },
            stint: stint, queuedAt: saved)).Code);

        f.Clock.Now = saved.AddDays(3);
        var late = await Submit(f.OpM,"MC-LINE",d,"A",RegisterKinds.Rejection,p,key,stint:stint,queuedAt:saved);
        Assert.Equal(HttpStatusCode.BadRequest, late.Status);
        Assert.Equal("offline_expired",late.Code);
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", key)));
    }
}
