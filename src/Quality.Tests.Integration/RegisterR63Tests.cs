using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R63: Astra's review of R62 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    private static async Task<Res> Lookup(HttpClient c, Guid id) => await Read(await c.GetAsync($"/api/register/decisions/group/{id}"));
    private static string? Settled(Res r) => r.Body.ValueKind == JsonValueKind.Object && r.Body.TryGetProperty("settled", out var s) ? s.GetString() : null;

    /// <summary>Decisions as they were stored before db/23: the group number only in each decision's note.
    /// R64 (Astra R63 H1): one request wrote ONE note and ONE time on every member: so does this seed (one call = one request), with
    /// the group's own note after the count when given.</summary>
    private Task SeedHistoricalAsync(Guid group, int declared, int by, string decision, params Guid[] entries) => SeedHistoricalAsync(group, declared, by, decision, null, null, entries);
    private async Task SeedHistoricalAsync(Guid group, int declared, int by, string decision, string? note, DateTime? at, params Guid[] entries)
    {
        var when = at ?? DateTime.UtcNow;
        foreach (var e in entries)
            await SqlFixture.Scalar<int>(F.MasterCs, """
                INSERT INTO qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt, Note)
                VALUES (@s, 1, @d, @by, @at, N'Group ' + @g + N' (' + @n + N')' + @note);
                UPDATE qa.RegisterSubmissions SET Status = N'Verified' WHERE SubmissionId = @s; SELECT 1
                """, ("@s", e), ("@d", decision), ("@by", by), ("@g", group.ToString("N")), ("@n", declared == 1 ? "1 entry" : $"{declared} entries"),
                ("@at", when), ("@note", note is null ? "" : ": " + note));
    }

    /// <summary>
    /// Astra R62 H1: a group recorded before db/23 kept group records is settled from its decisions: the reconstructed receipt (the
    /// signer, the decision and the exact members) when they establish one group of this signer, "reconcile" when they do not, and
    /// another person's number is refused. A retry of exactly that group is answered as recorded. Never "not_recorded": the
    /// signatures exist.
    /// </summary>
    [Fact]
    public async Task R63_H1_a_group_recorded_before_db23_settles_from_its_decisions_never_as_not_recorded()
    {
        var D = new DateOnly(2034, 8, 1);
        await using var fl = await FloorAsync(D, "R63A", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var x = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        var y = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("DIMENSION NG"));
        var z = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        var w = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("DIMENSION NG"));
        Guid g = Guid.NewGuid(), partial = Guid.NewGuid(), others = Guid.NewGuid();
        await SeedHistoricalAsync(g, 2, fl.SupAId, Decisions.Verify, x, y);
        await SeedHistoricalAsync(partial, 3, fl.SupAId, Decisions.Verify, z);       // the note names 3 entries; one is found
        await SeedHistoricalAsync(others, 1, fl.SupBId, Decisions.Verify, w);        // another reviewer's
        Assert.DoesNotContain((await SqlFixture.RunScriptMessages(F.MasterCs, "24_upgrade_master_register_r61")), m => m.Contains("did NOT complete", StringComparison.Ordinal));

        var members = DecisionGroup.MembersOf([new GroupItem(x, 1), new GroupItem(y, 1)]);
        foreach (var answer in new[] { await Settle(fl.SupA, g), await Lookup(fl.SupA, g) })
        {
            Assert.True(answer.Status == HttpStatusCode.OK, answer.ToString());
            Assert.Equal(GroupSettleResult.Recorded, Settled(answer));
            Assert.True(answer.Body.GetProperty("historical").GetBoolean());
            Assert.Equal(Decisions.Verify, answer.Body.GetProperty("decision").GetString());
            Assert.Equal(members, answer.Body.GetProperty("members").GetString());
            Assert.Equal(2, answer.Body.GetProperty("entries").GetArrayLength());
        }
        // the exact group sent again (an old tablet's retry) is answered as recorded; anything else under the number is refused
        var again = await Group(fl.SupA, g, Decisions.Verify, (x, 1), (y, 1));
        Assert.True(again.Status == HttpStatusCode.OK, again.ToString());
        Assert.True(again.Body.GetProperty("replayed").GetBoolean());
        Assert.Equal(members, again.Body.GetProperty("members").GetString());
        // R64 (Astra R63 H2): the signer's own decisions are under the number, so anything else is the lookup's reconcile outcome
        Assert.Equal("group_reconcile", (await Group(fl.SupA, g, Decisions.Verify, (x, 1))).Code);

        var unsure = await Settle(fl.SupA, partial);
        Assert.True(unsure.Status == HttpStatusCode.OK, unsure.ToString());
        Assert.Equal(GroupSettleResult.Reconcile, Settled(unsure));
        Assert.Equal(GroupSettleResult.Reconcile, Settled(await Lookup(fl.SupA, partial)));

        var notMine = await Settle(fl.SupA, others);
        Assert.Equal((HttpStatusCode.Conflict, "group_id_reused"), (notMine.Status, notMine.Code));
        Assert.Contains(RegisterService.GroupMarker(others), Args(notMine));
    }

    /// <summary>
    /// Astra R62 H3: the read-only lookup closes nothing. A number with nothing recorded answers "open" and can still be recorded by
    /// its signer's request; once recorded, the lookup returns the receipt to its signer and refuses anyone else. A number the settle
    /// closed answers "not_recorded" to the lookup too.
    /// </summary>
    [Fact]
    public async Task R63_H3_the_read_only_lookup_never_closes_a_number()
    {
        var D = new DateOnly(2034, 8, 2);
        await using var fl = await FloorAsync(D, "R63B", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var x = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1));
        var inFlight = Guid.NewGuid();
        var open = await Lookup(fl.SupA, inFlight);
        Assert.True(open.Status == HttpStatusCode.OK, open.ToString());
        Assert.Equal(GroupSettleResult.Open, Settled(open));
        Assert.Equal(GroupSettleResult.Open, Settled(await Lookup(fl.SupB, inFlight)));     // another reviewer looking closes nothing either
        var arrives = await Group(fl.SupA, inFlight, Decisions.Verify, (x, 1));
        Assert.True(arrives.Status == HttpStatusCode.OK, arrives.ToString());
        Assert.False(arrives.Body.GetProperty("replayed").GetBoolean());
        var mine = await Lookup(fl.SupA, inFlight);
        Assert.Equal(GroupSettleResult.Recorded, Settled(mine));
        Assert.Equal(DecisionGroup.MembersOf([new GroupItem(x, 1)]), mine.Body.GetProperty("members").GetString());
        var theirs = await Lookup(fl.SupB, inFlight);
        Assert.Equal((HttpStatusCode.Conflict, "group_id_reused"), (theirs.Status, theirs.Code));
        Assert.Contains(RegisterService.GroupMarker(inFlight), Args(theirs));

        var closed = Guid.NewGuid();
        Assert.Equal(GroupSettleResult.NotRecorded, Settled(await Settle(fl.SupA, closed)));
        Assert.Equal(GroupSettleResult.NotRecorded, Settled(await Lookup(fl.SupA, closed)));
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterReservedGroupIds WHERE GroupId = @g", ("@g", inFlight)));
    }

    /// <summary>
    /// Astra R62 H4: a leak result approved on wheel A and amended to wheel B is in force on B. After an independent FAIL on A, a
    /// further amendment of the original that puts a PASS back on A is a retest of A: refused when it is proposed, and refused at
    /// approval when it was proposed before the FAIL (checked under A's lock). R62 compared it with the original's first wheel (A)
    /// and let it through as "the same wheel".
    /// </summary>
    [Fact]
    public async Task R63_H4_an_amendment_back_to_a_wheel_that_has_since_failed_is_refused()
    {
        var D = new DateOnly(2034, 8, 3);
        await using var fl = await FloorAsync(D, "R63C", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D, "A")).Status);
        RegisterPayload Leak(string wheel, string result) => new() { MachineId = fl.M1, WheelId = wheel, CastingDate = D.AddDays(-1), LeakResult = result };
        var original = await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R63-WA", "Pass"));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, original, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, original, 1, Decisions.Approve)).Status);
        var toB = await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R63-WB", "Pass"), amends: original, reason: "wrong wheel number");
        Assert.True(toB.Status == HttpStatusCode.Created, toB.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, toB.Id, 1, Decisions.Approve)).Status);
        // proposed while A has no failure: accepted for approval
        var backEarly = await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R63-WA", "Pass"), amends: original, reason: "first wheel after all");
        Assert.True(backEarly.Status == HttpStatusCode.Created, backEarly.ToString());
        // an independent FAIL on A (A is free since the result moved to B)
        var fail = await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R63-WA", "Fail"));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, fail, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, fail, 1, Decisions.Approve)).Status);
        Assert.Equal("leak_retest", (await Decide(fl.Pqm, backEarly.Id, 1, Decisions.Approve)).Code);
        Assert.Equal("leak_retest", (await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("syn-r63-wa", "Pass"), amends: original, reason: "first wheel after all")).Code);
        Assert.Equal("leak_retest", (await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R63-WA", "Pass"), amends: toB.Id, reason: "first wheel after all")).Code);
        // a correction of the booking that keeps its wheel in force (B) is still a correction of that record
        var keepB = await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R63-WB", "Pass") with { Remarks = "recount" }, amends: original, reason: "remark");
        Assert.True(keepB.Status == HttpStatusCode.Created, keepB.ToString());
    }

    /// <summary>
    /// Astra R62 M3: a rework booking reversed and then restored by a later approved amendment awaits its result again and takes it,
    /// as the posted figures restore it. The final state decides; a reversal approved last still removes it.
    /// </summary>
    [Fact]
    public async Task R63_M3_rework_restored_after_its_reversal_awaits_and_takes_its_result_again()
    {
        var D = new DateOnly(2034, 8, 4);
        await using var fl = await FloorAsync(D, "R63D", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        async Task<List<Guid>> Awaiting() => (await Get(fl.SupA, $"/api/register/submissions?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&awaitingOutcome=true")).Body.EnumerateArray()
            .Select(v => v.GetProperty("submission").GetProperty("submissionId").GetGuid()).ToList();
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "WELD", "Weld fault 1", q, fl.Model, Stages.Machining);
        var r = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, r, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, r, 1, Decisions.Approve)).Status);
        var rev = await Submit(fl.SupA, "MC-LINE", D, "A", RegisterKinds.Rework, new RegisterPayload(), amends: r, reversal: true, reason: "never reworked");
        Assert.True(rev.Status == HttpStatusCode.Created, rev.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, rev.Id, 1, Decisions.Approve)).Status);
        Assert.DoesNotContain(r, await Awaiting());
        // R65 (Astra R64 M5): the amendment's author does not record its result, so another Section Incharge makes it here
        var back = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(1), amends: r, reason: "it was reworked after all");
        Assert.True(back.Status == HttpStatusCode.Created, back.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, back.Id, 1, Decisions.Approve)).Status);
        Assert.Contains(r, await Awaiting());
        // R64 (Astra R63 M4): the result names the amendment in force that the Section Incharge was shown
        var pass = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, back.Id);
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());
        // reversed again, last: removed again
        var rev2 = await Submit(fl.SupA, "MC-LINE", D, "A", RegisterKinds.Rework, new RegisterPayload(), amends: back.Id, reversal: true, reason: "booked twice");
        Assert.True(rev2.Status == HttpStatusCode.Created, rev2.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, rev2.Id, 1, Decisions.Approve)).Status);
        Assert.DoesNotContain(r, await Awaiting());
    }

    /// <summary>
    /// Astra R62 M7: a leak FAIL moved from wheel A to wheel B more than 64 amendments down is read in full: B is barred and A is free.
    /// R62 stopped the walk after 64 levels and judged the partial chain (A still barred, B free).
    /// </summary>
    [Fact]
    public async Task R63_M7_a_leak_failure_moved_beyond_the_64th_amendment_is_read_in_full()
    {
        var D = new DateOnly(2034, 8, 5);
        await using var fl = await FloorAsync(D, "R63E", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D, "A")).Status);
        RegisterPayload Leak(string wheel, string result, string? remark = null) => new() { MachineId = fl.M1, WheelId = wheel, CastingDate = D.AddDays(-1), LeakResult = result, Remarks = remark };
        var last = await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R63-LA", "Fail"));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, last, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, last, 1, Decisions.Approve)).Status);
        for (var level = 1; level <= 70; level++)
        {
            var a = await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, level < 70 ? Leak("SYN-R63-LA", "Fail", $"level {level}") : Leak("SYN-R63-LB", "Fail"), amends: last, reason: $"level {level}");
            Assert.True(a.Status == HttpStatusCode.Created, $"level {level}: {a}");
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, a.Id, 1, Decisions.Approve)).Status);
            last = a.Id;
        }
        Assert.Equal("leak_retest", (await Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R63-LB", "Pass"))).Code);
        var first = await Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R63-LA", "Pass"));
        Assert.True(first.Status == HttpStatusCode.Created, first.ToString());
    }

    /// <summary>
    /// Astra R62 M6 (and M5): a machine-free PT rejection on a retired shift whose hours cannot be established is amended (no machine
    /// to check); a machine booking on that shift is still refused with shift_hours_unknown. Here the named historical schedule is
    /// incomplete in the shift table (Register:HistoricalShifts names a shift the table does not have), so the retired C has no hours.
    /// </summary>
    [Fact]
    public async Task R63_M6_a_machine_free_PT_reject_on_a_retired_shift_of_unknown_hours_is_amended()
    {
        var D = new DateOnly(2034, 8, 6);
        await using var fl = await FloorAsync(D, "R63F", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:HistoricalShifts"] = "A,B,C,R63X" });
        var opP = await F.CreateUserAsync("QualityInspector", "PRE");
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{opP.Id}/stations", new[] { "PT-INSP" })).StatusCode);
        var op = ClientFor(fl.App, await F.LoginAsync(opP.Username, opP.Password));
        fl.Clock.Now = fl.Clock.Now.AddHours(16);   // R128: shift C has begun
        Assert.Equal(HttpStatusCode.OK, (await Start(op, "PT-INSP", D, "C")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "C", fl.M1)).Status);
        RegisterPayload Pt(string remark) => new() { Category = RejectCategory.CRAM, DetectionStage = Stages.PreTreatment, SourceStage = Stages.Gdc, Quantity = 1, Defect = "C.I. RING CRACK", Remarks = remark, ModelId = fl.Model, DieId = fl.Die1, CastingDate = D.AddDays(-2), CastingShift = "B" };
        RegisterPayload Mc(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var pt = await Punch(op, "PT-INSP", D, "C", RegisterKinds.Rejection, Pt("found at PT"));
        var mc = await Punch(fl.OpM, "MC-LINE", D, "C", RegisterKinds.Rejection, Mc("CHATTERING"));
        var hodPre = await F.CreateUserAsync("Supervisor", "PRE", "CNC");
        var supP = ClientFor(fl.App, await F.LoginAsync(hodPre.Username, hodPre.Password));
        foreach (var id in new[] { pt, mc })
        {
            var v = await Decide(supP, id, 1, Decisions.Verify);
            Assert.True(v.Status == HttpStatusCode.OK, v.ToString());
            var a = await Decide(fl.Pqm, id, 1, Decisions.Approve);
            Assert.True(a.Status == HttpStatusCode.OK, a.ToString());
        }
        await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.ShiftDefinitions SET IsActive = 0 WHERE ShiftCode = N'C'; SELECT 1");
        try
        {
            fl.Clock.Now = fl.Clock.Now.AddMinutes(6);   // the shift table is read again (the calendar is kept for 5 minutes)
            var ptAmend = await Submit(fl.Pqm, "PT-INSP", D, "C", RegisterKinds.Rejection, Pt("found at PT, crack at the ring"), amends: pt, reason: "remark");
            Assert.True(ptAmend.Status == HttpStatusCode.Created, ptAmend.ToString());
            var hours = await Submit(fl.Pqm, "MC-LINE", D, "C", RegisterKinds.Rejection, Mc("DIMENSION NG"), amends: mc, reason: "recount");
            Assert.Equal("shift_hours_unknown", hours.Code);
            // the refusal carries its values (shift, date), so the tablet shows it from its code, in Hindi too
            Assert.Equal(["C", D.ToString("yyyy-MM-dd")], hours.Body.GetProperty("args").EnumerateArray().Select(a => a.GetString()).ToArray());
        }
        finally { await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.ShiftDefinitions SET IsActive = 1 WHERE ShiftCode = N'C'; SELECT 1"); }
    }

    /// <summary>
    /// Astra R62 L2: another HOD who returns a HOD's month-end correction gives the reason AND says what needs correcting, for every
    /// reason (the dialog asks for both); a verifier's ordinary return still needs the note only for "Other".
    /// </summary>
    [Fact]
    public async Task R63_L2_a_HOD_return_of_a_month_end_correction_needs_its_note_for_every_reason()
    {
        var D = new DateOnly(2034, 6, 29);
        await using var fl = await FloorAsync(D, "R63G", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "2" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var wrong = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, wrong, 1, Decisions.Return, ReturnReasons.WrongDefect)).Status);   // a verifier: no note needed
        fl.Clock.Now = new DateTimeOffset(2034, 7, 5, 9, 0, 0, TimeSpan.Zero);
        var fix = await Read(await fl.Pqm.PostAsJsonAsync($"/api/register/submissions/{wrong}/versions", new CorrectRequest(1, P("DIMENSION NG"), "month-end: wrong defect")));
        Assert.True(fix.Status == HttpStatusCode.OK, fix.ToString());
        var hod2 = await F.CreateUserAsync("PlantQualityManager", "GDC", "CNC");
        var hod2c = ClientFor(fl.App, await F.LoginAsync(hod2.Username, hod2.Password));
        Assert.Equal("note_required", (await DecideWhy(hod2c, wrong, 2, Decisions.Return, ReturnReasons.WrongModel)).Code);
        Assert.Equal("note_required", (await DecideWhy(hod2c, wrong, 2, Decisions.Return, ReturnReasons.WrongDefect, "   ")).Code);
        var back = await DecideWhy(hod2c, wrong, 2, Decisions.Return, ReturnReasons.WrongModel, "model is the other one");
        Assert.True(back.Status == HttpStatusCode.OK, back.ToString());
        Assert.Equal(Awaiting.HodCorrection, back.Body.GetProperty("awaiting").GetString());
    }
}
