using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R83 follow-up (Astra's R83 review M1, M2, M4, L1 and the Fable check): the independent reproductions, kept as permanent regressions.
/// Records booked under the earlier rules are made on one API and then corrected, rebooked or amended on a second API serving the same
/// synthetic floor under the plant rules. Synthetic accounts and data only.
/// </summary>
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R83F_M1_an_older_record_cannot_newly_declare_an_unreadable_cavity_but_keeps_what_it_was_booked_with()
    {
        var D = new DateOnly(2034, 10, 9);
        await using var fl = await FloorAsync(D, "R83F1", levels: 2, plantPunch: false,
            extra: new Dictionary<string, string?> { ["Register:CastingDateAtMachining"] = "false", ["Register:MachinesAtStart"] = "true" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload Mr(string defect, int? die = null) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: die);
        // booked before the plant rules: an MR without its die (twice: one is returned for rebooking), a CRAM booked as unreadable,
        // and a posted MR with its die
        var noDie = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr("CHATTERING"));
        var toRebook = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr("CHATTERING"));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, toRebook, 1, Decisions.Return, ReturnReasons.WrongDateShift, "shift B")).Status);
        var cram = Rej(fl.M1, RejectCategory.CRAM, "MC", "GDC", 1, "AIR LEAKAGE", model: fl.Model) with { CavityUnreadable = true };
        var unreadCram = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, cram);
        var posted = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr("CHATTERING", fl.Die1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, posted, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, posted, 1, Decisions.Approve)).Status);

        // the plant rules: cavity required with HOLD, one wheel per punch, the casting date at the Machine Shop, no machines at Start
        var (app, As) = await SameFloorAsync(fl, new Dictionary<string, string?> { ["Register:CavityRequired"] = "true", ["Register:OneWheelPerPunch"] = "true",
            ["Register:CastingDateAtMachining"] = "true", ["Register:MachinesAtStart"] = "false" });
        await using var _ = app;
        var opM = await As("OpM"); var pqm = await As("Pqm");
        async Task<Res> Correct(Guid id, int version, RegisterPayload p, string note) =>
            await Read(await opM.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(version, p, note)));
        var unread = Mr("CHATTERING") with { CavityUnreadable = true };

        // a correction may not newly declare the cavity unreadable (Astra M1: this booked the wheel instead of keeping it on HOLD)
        var c1 = await Correct(noDie, 1, unread, "cavity");
        Assert.Equal(HttpStatusCode.BadRequest, c1.Status);
        Assert.Contains(PunchRules.CavityUnreadable, Title(c1));
        // nor may a rebook
        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: 14:30 in the plant, B has begun
        var rb = await Rebook(opM, toRebook, 1, "MC-LINE", D, "B", unread);
        Assert.Equal(HttpStatusCode.BadRequest, rb.Status);
        Assert.Contains(PunchRules.CavityUnreadable, Title(rb));
        // nor an HOD amendment
        var am = await Submit(pqm, "MC-LINE", D, "A", RegisterKinds.Rejection, unread, amends: posted, reason: "cavity");
        Assert.Equal(HttpStatusCode.BadRequest, am.Status);
        Assert.Contains(PunchRules.CavityUnreadable, Title(am));

        // what the older records were booked with is kept: the missing die (correction and rebook) and the unreadable CRAM
        var c2 = await Correct(noDie, 1, Mr("OVALITY"), "defect");
        Assert.True(c2.Status == HttpStatusCode.OK, c2.ToString());
        var rb2 = await Rebook(opM, toRebook, 1, "MC-LINE", D, "B", Mr("CHATTERING"), note: "shift B");
        Assert.True(rb2.Status == HttpStatusCode.OK, rb2.ToString());
        var c3 = await Correct(unreadCram, 1, cram with { Remarks = "seen again" }, "remark");
        Assert.True(c3.Status == HttpStatusCode.OK, c3.ToString());
        // the unreadable CRAM cannot be turned into an unreadable MR
        Assert.Contains(PunchRules.CavityUnreadable, Title(await Correct(unreadCram, 2, cram with { Category = RejectCategory.MR, SourceStage = "MC", Defect = "CHATTERING" }, "category")));

        // Fable L5: the HOD's amendment of a posted MR booked without a casting date keeps that (it is not asked for afresh)
        var hod = await Submit(pqm, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr("OVALITY", fl.Die1), amends: posted, reason: "recount");
        Assert.True(hod.Status == HttpStatusCode.Created, hod.ToString());
    }

    [Fact]
    public async Task R83F_M4_a_final_month_refuses_rebook_both_ways_reopen_and_not_worked()
    {
        var D = new DateOnly(2034, 10, 30);
        await using var fl = await FloorAsync(D, "R83F2", levels: 2, plantPunch: true,
            extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "0", ["Register:MonthEndHodDays"] = "2", ["Register:MachinesAtStart"] = "true" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload Mr(DateOnly found) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1) with { CastingDate = found.AddDays(-2) };
        var oct = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr(D));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, oct, 1, Decisions.Return, ReturnReasons.WrongDateShift, "November")).Status);

        // 2 November: October is closed (the HOD's correction days); 4 November: October is final
        var N = new DateOnly(2034, 11, 4);
        fl.Clock.Now = new DateTimeOffset(2034, 11, 2, 9, 0, 0, TimeSpan.Zero);
        var closed = await Rebook(fl.OpM, oct, 1, "MC-LINE", N.AddDays(-2), "A", Mr(N));
        Assert.Equal((HttpStatusCode.Forbidden, "month_closed"), (closed.Status, closed.Code));
        fl.Clock.Now = new DateTimeOffset(N.ToDateTime(new TimeOnly(1, 0)), TimeSpan.Zero);
        // out of the final month (Astra M4: this was answered month_closed, as if the HOD could still act)
        var outOf = await Rebook(fl.OpM, oct, 1, "MC-LINE", N, "A", Mr(N));
        Assert.Equal((HttpStatusCode.Forbidden, "month_final"), (outOf.Status, outOf.Code));
        Assert.StartsWith("October 2034 is final", Title(outOf));
        // into the final month
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", N, "A", fl.M1)).Status);
        var nov = await Punch(fl.OpM, "MC-LINE", N, "A", RegisterKinds.Rejection, Mr(N));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, nov, 1, Decisions.Return, ReturnReasons.WrongDateShift, "October")).Status);
        var into = await Rebook(fl.OpM, nov, 1, "MC-LINE", D, "B", Mr(D));
        Assert.Equal((HttpStatusCode.Forbidden, "month_final"), (into.Status, into.Code));
        Assert.Equal(SubmissionStatus.Returned, (await Get(fl.OpM, $"/api/register/submissions/{nov}")).Body.GetProperty("submission").GetProperty("status").GetString());

        // Fable M2: a shift of the final month is not reopened nor marked not worked
        var reopen = await Read(await fl.Pqm.PostAsJsonAsync("/api/register/shifts/reopen", new { shopId = fl.Cnc, productionDate = D, shiftCode = "A", reason = "recount" }));
        Assert.Equal((HttpStatusCode.Forbidden, "month_final"), (reopen.Status, reopen.Code));
        var idle = await Read(await fl.SupA.PostAsJsonAsync("/api/register/shifts/not-worked", new { shopId = fl.Cnc, productionDate = D, shiftCode = "C", note = "no work" }));
        Assert.Equal((HttpStatusCode.Forbidden, "month_final"), (idle.Status, idle.Code));
    }

    [Fact]
    public async Task R83F_M2_Start_takes_the_shift_roster_from_the_server_and_old_casting_dates_are_refused()
    {
        var D = new DateOnly(2034, 10, 11);
        await using var fl = await FloorAsync(D, "R83F3", levels: 2, plantPunch: true);
        // Astra M2: a tablet holding an older machine list (here a machine that does not exist) was refused machine_not_in_service;
        // with no machines asked at Start the server takes the shift's roster, whatever the tablet sends
        var st = await Start(fl.OpM, "MC-LINE", D, "A", 987654321);
        Assert.True(st.Status == HttpStatusCode.OK, st.ToString());
        var os = (await Get(fl.OpM, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context").GetProperty("openShift");
        var ids = os.GetProperty("machineIds").EnumerateArray().Select(x => x.GetInt32()).ToList();
        Assert.Contains(fl.M1, ids);
        Assert.DoesNotContain(987654321, ids);

        // Fable L10: a casting date more than a year before the reject was found is a typing slip
        RegisterPayload Mr(DateOnly cast) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1) with { CastingDate = cast };
        var old = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr(D.AddDays(-400)));
        Assert.Equal((HttpStatusCode.BadRequest, "casting_too_old"), (old.Status, old.Code));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr(D.AddDays(-300)));
    }

    [Fact]
    public void R83F_M4_a_negative_month_end_lock_stops_the_API_at_start_up()
    {
        var cfg = new Dictionary<string, string?> { ["Register:SyntheticData"] = "true", ["Register:Enabled"] = "true", ["Register:ApprovalLevels"] = "2",
            ["Register:MonthEndLockDays"] = "-1", ["Register:MonthEndHodDays"] = "2" };
        using var app = F.CreateFactory(cfg);
        var e = Assert.ThrowsAny<Exception>(() => app.CreateClient());
        Assert.Contains("MonthEndLockDays", e.ToString());
    }
}
