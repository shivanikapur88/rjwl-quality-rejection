using System.Net;
using System.Net.Http.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R83 (the plant reviewer's review of 14 Dec and the plant's written answers): the Machine Shop's MR and CRAM rejects carry the wheel's casting date,
/// a cavity that cannot be read is kept on HOLD (never booked), and the HOD corrects a closed month until the 2nd of the next month
/// at most. Through the API, on SYNTHETIC data only.
/// </summary>
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R83_Machine_Shop_MR_and_CRAM_carry_the_casting_date_and_no_casting_shift()
    {
        var D = new DateOnly(2034, 8, 9);
        await using var fl = await FloorAsync(D, "R83A", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:CastingDateAtMachining"] = "true" });
        var ctx = (await Get(fl.OpM, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context");
        Assert.True(ctx.GetProperty("castingDateAtMachining").GetBoolean());
        // the plant workflow asks for no machine list at Start (Quality makers cannot tell which machines run)
        Assert.False(ctx.GetProperty("machinesAtStart").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload Mr(string cat, string made, DateOnly? cast, string? castShift = null) =>
            Rej(fl.M1, cat, "MC", made, 1, cat == RejectCategory.MR ? "CHATTERING" : "AIR LEAKAGE", model: fl.Model, die: fl.Die1) with { CastingDate = cast, CastingShift = castShift };

        // without the casting date: refused, for MR and for CRAM
        var noDate = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr(RejectCategory.MR, "MC", null));
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_entry"), (noDate.Status, noDate.Code));
        Assert.Contains(PunchRules.CastingDateNeeded, Title(noDate));
        Assert.Contains(PunchRules.CastingDateNeeded, Title(await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr(RejectCategory.CRAM, "GDC", null))));
        // a casting date after the day the reject was found, or a casting shift at the Machine Shop: refused
        var after = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr(RejectCategory.MR, "MC", D.AddDays(1)));
        Assert.Equal("casting_after_detection", after.Code);
        var withShift = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr(RejectCategory.MR, "MC", D.AddDays(-2), "A"));
        Assert.Equal(HttpStatusCode.BadRequest, withShift.Status);
        // with the casting date: booked, and the booking keeps it
        var mr = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr(RejectCategory.MR, "MC", D.AddDays(-2)));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr(RejectCategory.CRAM, "GDC", D.AddDays(-3)));
        var s = (await Get(fl.OpM, $"/api/register/submissions/{mr}")).Body.GetProperty("submission");
        Assert.Equal($"{D.AddDays(-2):yyyy-MM-dd}", s.GetProperty("versions")[0].GetProperty("payload").GetProperty("castingDate").GetString());
        // a correction cannot drop it
        var drop = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{mr}/versions", new CorrectRequest(1, Mr(RejectCategory.MR, "MC", null), "date")));
        Assert.Contains(PunchRules.CastingDateNeeded, Title(drop));
        // machine setting usage has no wheel to trace: no casting date asked
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.Setting, "MC", "MC", 2, model: fl.Model));
        // an unreadable cavity is never booked: the wheel is kept on HOLD for the Section Incharge
        var unread = Mr(RejectCategory.MR, "MC", D.AddDays(-2)) with { DieId = null, CavityUnreadable = true };
        var held = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, unread);
        Assert.Equal(HttpStatusCode.BadRequest, held.Status);
        Assert.Contains("Keep it on HOLD; the Section Incharge must confirm the cavity before it is booked.", Title(held));
    }

    [Fact]
    public async Task R83_the_HOD_corrects_a_closed_month_until_the_2nd_and_nobody_after()
    {
        var D = new DateOnly(2034, 8, 30);
        await using var fl = await FloorAsync(D, "R83B", levels: 2, plantPunch: true,
            extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "0", ["Register:MonthEndHodDays"] = "2" });
        var ctx = (await Get(fl.Pqm, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context");
        Assert.Equal((0, 2), (ctx.GetProperty("monthEndLockDays").GetInt32(), ctx.GetProperty("monthEndHodDays").GetInt32()));
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var posted = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, posted, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, posted, 1, Decisions.Approve)).Status);
        var pending = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("OVALITY"));   // left awaiting verification

        // 2 September (the 2nd): closed for the maker, still open to the HOD's amendment with a reason
        fl.Clock.Now = new DateTimeOffset(2034, 9, 2, 9, 0, 0, TimeSpan.Zero);
        Assert.Equal("month_closed", (await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"))).Code);
        var adj = await Submit(fl.Pqm, "MC-LINE", D, "A", RegisterKinds.Rejection, P("DIMENSION NG"), amends: posted, reason: "month-end recount");
        Assert.True(adj.Status == HttpStatusCode.Created, adj.ToString());

        // 3 September: final. The HOD's amendment is refused too, with its own code and sentence
        fl.Clock.Now = new DateTimeOffset(2034, 9, 3, 9, 0, 0, TimeSpan.Zero);
        var late = await Submit(fl.Pqm, "MC-LINE", D, "A", RegisterKinds.Rejection, P("OVALITY"), amends: posted, reason: "too late");
        Assert.Equal((HttpStatusCode.Forbidden, "month_final"), (late.Status, late.Code));
        Assert.StartsWith("August 2034 is final", Title(late));
        Assert.Equal("month_final", (await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"))).Code);
        // ...and no decision changes the final month: the booking left pending stays pending (single and group decisions)
        var verify = await Decide(fl.SupA, pending, 1, Decisions.Verify);
        Assert.Equal((HttpStatusCode.Forbidden, "month_final"), (verify.Status, verify.Code));
        var grp = await Read(await fl.SupA.PostAsJsonAsync("/api/register/decisions/group", new GroupDecideRequest(Guid.NewGuid(), Decisions.Verify, [new GroupItem(pending, 1)], null)));
        Assert.Equal("month_final", grp.Code);
        Assert.Equal(SubmissionStatus.Submitted, (await Get(fl.SupA, $"/api/register/submissions/{pending}")).Body.GetProperty("submission").GetProperty("status").GetString());
    }
}
