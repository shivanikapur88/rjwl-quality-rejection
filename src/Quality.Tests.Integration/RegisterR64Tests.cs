using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Quality.Core.Register;
using Quality.Core.Services;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R64: Astra's review of R63 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    /// <summary>R64 (Astra R63 M4): a rework PASS/FAIL naming the amendment in force that the Section Incharge was shown.
    /// R65 (Astra R64 H4): with the version of that amendment (1 unless given; none when no amendment is named).</summary>
    private static async Task<Res> Outcome(HttpClient c, Guid id, int version, string decision, Guid? effective, int? effectiveVersion = null) =>
        await Read(await c.PostAsJsonAsync($"/api/register/submissions/{id}/decision", new DecideRequest(version, decision, null, null, null, effective, effective is null ? null : effectiveVersion ?? 1)));

    /// <summary>
    /// Astra R63 H1: two separate approvals by one signer under one number, each note naming "2 entries", are not one group: their
    /// complete notes differ. Nor are two decisions with the same note but different times (two requests). Both answer "reconcile"
    /// (lookup and settle), and a retry of the two as a group is refused as "group_reconcile" (nothing decided). Decisions of ONE
    /// request (one note, one time) are still the reconstructed receipt, and every historical answer says what it rests on
    /// (basis "decision_notes"). A note typed on an ordinary decision can no longer take the group form.
    /// </summary>
    [Fact]
    public async Task R64_H1_separate_decisions_under_one_number_are_not_certified_as_one_group()
    {
        var D = new DateOnly(2034, 9, 1);
        await using var fl = await FloorAsync(D, "R64A", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var ids = new List<Guid>();
        for (var k = 0; k < 7; k++) ids.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P(k % 2 == 0 ? "CHATTERING" : "DIMENSION NG")));
        var t = new DateTime(2034, 9, 1, 3, 0, 0, DateTimeKind.Utc);
        Guid notes = Guid.NewGuid(), times = Guid.NewGuid(), one = Guid.NewGuid();
        // two approvals, each "2 entries", whose notes differ after the count (R63 answered "recorded" for these)
        await SeedHistoricalAsync(notes, 2, fl.SupAId, Decisions.Verify, "first batch", t, ids[0]);
        await SeedHistoricalAsync(notes, 2, fl.SupAId, Decisions.Verify, "second batch", t.AddMinutes(9), ids[1]);
        // the same note, written at two different times
        await SeedHistoricalAsync(times, 2, fl.SupAId, Decisions.Verify, null, t, ids[2]);
        await SeedHistoricalAsync(times, 2, fl.SupAId, Decisions.Verify, null, t.AddSeconds(1), ids[3]);
        // one request: one note, one time
        await SeedHistoricalAsync(one, 2, fl.SupAId, Decisions.Verify, "night check", t, ids[4], ids[5]);

        foreach (var g in new[] { notes, times })
        {
            foreach (var answer in new[] { await Lookup(fl.SupA, g), await Settle(fl.SupA, g) })
            {
                Assert.True(answer.Status == HttpStatusCode.OK, answer.ToString());
                Assert.Equal(GroupSettleResult.Reconcile, Settled(answer));
                Assert.Equal(GroupSettleResult.FromDecisionNotes, answer.Body.GetProperty("basis").GetString());
            }
            var a = ids[g == notes ? 0 : 2]; var b = ids[g == notes ? 1 : 3];
            var retry = await Group(fl.SupA, g, Decisions.Verify, (a, 1), (b, 1));
            Assert.Equal((HttpStatusCode.Conflict, "group_reconcile"), (retry.Status, retry.Code));
            Assert.Contains(RegisterService.GroupMarker(g), Args(retry));
            Assert.Equal(GroupSettleResult.Reconcile, Settled(await Lookup(fl.SupA, g)));   // the same answer after the retry
        }
        var receipt = await Lookup(fl.SupA, one);
        Assert.Equal(GroupSettleResult.Recorded, Settled(receipt));
        Assert.True(receipt.Body.GetProperty("historical").GetBoolean());
        Assert.Equal(GroupSettleResult.FromDecisionNotes, receipt.Body.GetProperty("basis").GetString());
        Assert.Equal(DecisionGroup.MembersOf([new GroupItem(ids[4], 1), new GroupItem(ids[5], 1)]), receipt.Body.GetProperty("members").GetString());
        var replay = await Read(await fl.SupA.PostAsJsonAsync("/api/register/decisions/group", new GroupDecideRequest(one, Decisions.Verify, [new GroupItem(ids[4], 1), new GroupItem(ids[5], 1)], "night check")));
        Assert.True(replay.Status == HttpStatusCode.OK, replay.ToString());
        Assert.True(replay.Body.GetProperty("replayed").GetBoolean() && replay.Body.GetProperty("historical").GetBoolean());
        Assert.Equal(GroupSettleResult.FromDecisionNotes, replay.Body.GetProperty("basis").GetString());

        // an ordinary decision's note in the group form is refused (any letter case), so no new note can pass for group evidence
        foreach (var form in new[] { $"Group {Guid.NewGuid():N} (1 entry)", $"group {Guid.NewGuid():N} (2 entries) checked", $" GROUP {Guid.NewGuid().ToString("N").ToUpperInvariant()}(1 entry)" })
        {
            var refusedNote = await Decide(fl.SupA, ids[6], 1, Decisions.Verify, form);
            Assert.True(refusedNote.Code == "note_group_form", form + " → " + refusedNote);
        }
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, ids[6], 1, Decisions.Verify, "Group leader asked for a recount")).Status);
    }

    /// <summary>
    /// Astra R63 H2: an intact two-member request with only one surviving decision under its number: the lookup answers "reconcile"
    /// and the retry now gives the same outcome, a marked "group_reconcile" saying that earlier decisions exist and nothing new was
    /// decided (R63 answered "group_id_reused", which the tablet read as "nothing of yours was recorded" and cleared). The member
    /// without a decision stays undecided; another reviewer's use of the number is still "group_id_reused".
    /// </summary>
    [Fact]
    public async Task R64_H2_the_retry_of_a_partly_recorded_group_gets_the_lookups_reconcile_outcome()
    {
        var D = new DateOnly(2034, 9, 2);
        await using var fl = await FloorAsync(D, "R64B", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var x = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        var y = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("DIMENSION NG"));
        var g = Guid.NewGuid();
        await SeedHistoricalAsync(g, 2, fl.SupAId, Decisions.Verify, x);   // the note names 2 entries; only x's decision survives

        Assert.Equal(GroupSettleResult.Reconcile, Settled(await Lookup(fl.SupA, g)));
        var retry = await Group(fl.SupA, g, Decisions.Verify, (x, 1), (y, 1));
        Assert.Equal((HttpStatusCode.Conflict, "group_reconcile"), (retry.Status, retry.Code));
        Assert.Contains(RegisterService.GroupMarker(g), Args(retry));
        Assert.Contains("Nothing new was decided", retry.Body.GetProperty("title").GetString(), StringComparison.Ordinal);
        Assert.Equal(SubmissionStatus.Submitted, (await Get(fl.SupA, $"/api/register/submissions/{y}")).Body.GetProperty("submission").GetProperty("status").GetString());
        Assert.Equal(GroupSettleResult.Reconcile, Settled(await Lookup(fl.SupA, g)));
        Assert.Equal(GroupSettleResult.Reconcile, Settled(await Settle(fl.SupA, g)));
        // the same members in another decision, or one member alone: the same reconcile outcome, never a new decision
        Assert.Equal("group_reconcile", (await Group(fl.SupA, g, Decisions.Verify, (y, 1))).Code);
        Assert.Equal(SubmissionStatus.Submitted, (await Get(fl.SupA, $"/api/register/submissions/{y}")).Body.GetProperty("submission").GetProperty("status").GetString());
        // another reviewer: nothing of theirs is under the number
        var theirs = await Group(fl.SupB, g, Decisions.Verify, (x, 1), (y, 1));
        Assert.Equal((HttpStatusCode.Conflict, "group_id_reused"), (theirs.Status, theirs.Code));
    }

    /// <summary>
    /// Astra R63 H4: a production count reversed and then restored by an approved amendment OF THE REVERSAL (42 → reversal → 42) is in
    /// force again, as the posted figures resolve it. A second count of that machine-shift-die is refused on a new entry, a
    /// correction and a rebook (R63 read only the original's direct amendments, saw the reversal last and let all three through).
    /// Once a reversal is approved last again, the machine-shift is free.
    /// </summary>
    [Fact]
    public async Task R64_H4_a_production_count_reinstated_below_its_reversal_is_never_booked_twice()
    {
        var D = new DateOnly(2034, 9, 3);
        await using var fl = await FloorAsync(D, "R64C", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var root = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 42, fl.Model, fl.Die1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, root, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, root, 1, Decisions.Approve)).Status);
        var rev = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, new RegisterPayload(), amends: root, reversal: true, reason: "counted on the wrong machine");
        Assert.True(rev.Status == HttpStatusCode.Created, rev.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, rev.Id, 1, Decisions.Approve)).Status);
        var restore = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 42, fl.Model, fl.Die1), amends: rev.Id, reason: "it was this machine after all");
        Assert.True(restore.Status == HttpStatusCode.Created, restore.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, restore.Id, 1, Decisions.Approve)).Status);

        // submit
        Assert.Equal("production_already_recorded", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 42, fl.Model, fl.Die1))).Code);
        Assert.Equal("production_already_recorded", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 0))).Code);
        // correct: a count of the other die is allowed, moving it onto Die1 is a second count
        var other = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 10, fl.Model, fl.Die2));
        Assert.Equal("production_already_recorded", (await Post(fl.OpG, $"/api/register/submissions/{other}/versions", new CorrectRequest(1, Prod(fl.G1, 10, fl.Model, fl.Die1), "die"))).Code);
        // rebook: a Die1 count punched on shift B, returned as the wrong shift, cannot be rebooked onto shift A
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: shift B has begun
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "B", fl.G1)).Status);
        var onB = await Punch(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Production, Prod(fl.G1, 42, fl.Model, fl.Die1));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, onB, 1, Decisions.Return, ReturnReasons.WrongDateShift, "this was shift A")).Status);
        Assert.Equal("production_already_recorded", (await Rebook(fl.OpG, onB, 1, "GDC-CAST", D, "A", Prod(fl.G1, 42, fl.Model, fl.Die1), note: "punched on the wrong shift")).Code);
        // an amendment of the chain itself is not a second count
        var recount = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 44, fl.Model, fl.Die1), amends: restore.Id, reason: "recount");
        Assert.True(recount.Status == HttpStatusCode.Created, recount.ToString());

        // reversed again, approved last: the count is out of force and the machine-shift takes a count
        var rev2 = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, new RegisterPayload(), amends: restore.Id, reversal: true, reason: "counted twice");
        Assert.True(rev2.Status == HttpStatusCode.Created, rev2.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, rev2.Id, 1, Decisions.Approve)).Status);
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 42, fl.Model, fl.Die1))).Status);
    }

    /// <summary>
    /// Astra R63 M3: a pending leak-test amendment that moved a FAIL from wheel A to wheel B is corrected back to A: that is the
    /// booking's own wheel (its original FAIL on A is its own history), so the correction is accepted. R63 compared the correction
    /// with the amendment's wheel (B), left out only the amendment, met the original's own FAIL on A and refused "leak_retest".
    /// A correction onto a wheel that failed independently is still refused.
    /// </summary>
    [Fact]
    public async Task R64_M3_a_pending_leak_amendment_is_corrected_back_to_its_bookings_own_wheel()
    {
        var D = new DateOnly(2034, 9, 4);
        await using var fl = await FloorAsync(D, "R64D", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D, "A")).Status);
        RegisterPayload Leak(string wheel, string result) => new() { MachineId = fl.M1, WheelId = wheel, CastingDate = D.AddDays(-1), LeakResult = result };
        var root = await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R64-WA", "Fail"));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, root, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, root, 1, Decisions.Approve)).Status);
        var other = await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R64-WC", "Fail"));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, other, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, other, 1, Decisions.Approve)).Status);
        var toB = await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R64-WB", "Fail"), amends: root, reason: "wheel number misread");
        Assert.True(toB.Status == HttpStatusCode.Created, toB.ToString());

        async Task<Res> Correct(int v, RegisterPayload p) => await Post(fl.SupA, $"/api/register/submissions/{toB.Id}/versions", new CorrectRequest(v, p, "wheel number"));
        Assert.Equal("leak_retest", (await Correct(1, Leak("SYN-R64-WC", "Fail"))).Code);     // another booking's failed wheel
        var back = await Correct(1, Leak("syn-r64-wa", "Fail"));                                 // its own wheel (any letter case)
        Assert.True(back.Status == HttpStatusCode.OK, back.ToString());
        Assert.Equal(2, back.Body.GetProperty("submission").GetProperty("currentVersion").GetInt32());
        var again = await Correct(2, Leak("SYN-R64-WA", "Fail") with { Remarks = "rechecked" });
        Assert.True(again.Status == HttpStatusCode.OK, again.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, toB.Id, 3, Decisions.Approve)).Status);
    }

    /// <summary>
    /// Astra R63 M4: after a reversal and a reinstating amendment that changed the operations (1 → 2), the PASS/FAIL list shows the
    /// booking as it stands (the amendment in force: its number, version and payload), not the original payload. The result is
    /// bound to the amendment shown: one sent without it (or naming another) is refused "outcome_booking_changed" and nothing is
    /// recorded; naming the amendment in force records it. A booking never amended shows none and takes its result as before.
    /// </summary>
    [Fact]
    public async Task R64_M4_the_rework_result_list_shows_and_binds_the_amendment_in_force()
    {
        var D = new DateOnly(2034, 9, 5);
        await using var fl = await FloorAsync(D, "R64E", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        async Task<List<JsonElement>> Awaiting() => (await Get(fl.SupA, $"/api/register/submissions?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&awaitingOutcome=true")).Body.EnumerateArray().ToList();
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", q, fl.Model, Stages.Machining);
        var r = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var plain = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        foreach (var id in new[] { r, plain })
        {
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupB, id, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status);
        }
        var rev = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, new RegisterPayload(), amends: r, reversal: true, reason: "never reworked");
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, rev.Id, 1, Decisions.Approve)).Status);
        var back = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(2), amends: rev.Id, reason: "reworked twice after all");
        Assert.True(back.Status == HttpStatusCode.Created, back.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, back.Id, 1, Decisions.Approve)).Status);

        var list = await Awaiting();
        var row = list.Single(v => v.GetProperty("submission").GetProperty("submissionId").GetGuid() == r);
        var eff = row.GetProperty("effective");
        Assert.Equal((back.Id, 1, 2), (eff.GetProperty("submissionId").GetGuid(), eff.GetProperty("version").GetInt32(), eff.GetProperty("payload").GetProperty("operations").GetInt32()));
        Assert.Equal(1, row.GetProperty("submission").GetProperty("versions")[0].GetProperty("payload").GetProperty("operations").GetInt32());   // the original booking is unchanged
        Assert.Equal(JsonValueKind.Null, list.Single(v => v.GetProperty("submission").GetProperty("submissionId").GetGuid() == plain).GetProperty("effective").ValueKind);

        foreach (var stale in new Guid?[] { null, rev.Id, Guid.NewGuid() })
        {
            var refused = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, stale);
            Assert.Equal((HttpStatusCode.Conflict, "outcome_booking_changed"), (refused.Status, refused.Code));
        }
        Assert.Contains(r, (await Awaiting()).Select(v => v.GetProperty("submission").GetProperty("submissionId").GetGuid()));   // nothing recorded
        var pass = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, back.Id);
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());
        Assert.Equal(back.Id, pass.Body.GetProperty("effective").GetProperty("submissionId").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await Outcome(fl.SupA, plain, 1, Decisions.ReworkFail, null)).Status);
        Assert.Empty(await Awaiting());
    }

    /// <summary>A shift calendar the test switches to the provider's fallback (the shift table could not be read).</summary>
    private sealed class R64Shifts(TimeZoneInfo zone) : IShiftCalendarProvider
    {
        public volatile bool Fallback;
        public Task<ShiftCalendar> GetAsync() => Task.FromResult(Fallback ? new ShiftCalendar(ShiftCalendar.Default(zone).Shifts, zone) { IsFallback = true } : ShiftCalendar.Default(zone));
    }

    /// <summary>
    /// Astra R63 M6: while the shift table cannot be read (the provider's fallback calendar: the built-in A/B/C, all active), a
    /// booking naming a machine is not checked against those hours: it is refused "shift_calendar_unavailable" with its shift and
    /// date, and nothing is recorded. A machine-free PT reject needs no hours and is accepted. Once the table is read again, the
    /// same booking is accepted.
    /// </summary>
    [Fact]
    public async Task R64_M6_a_machine_booking_is_never_checked_against_a_fallback_calendar()
    {
        var D = new DateOnly(2034, 9, 6);
        var shifts = new R64Shifts(TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
        await using var fl = await FloorAsync(D, "R64F", levels: 2, plantPunch: true,
            services: s => { s.RemoveAll<IShiftCalendarProvider>(); s.AddSingleton<IShiftCalendarProvider>(shifts); });
        var opP = await F.CreateUserAsync("QualityInspector", "PRE");
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{opP.Id}/stations", new[] { "PT-INSP" })).StatusCode);
        var op = ClientFor(fl.App, await F.LoginAsync(opP.Username, opP.Password));
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(op, "PT-INSP", D, "A")).Status);
        var mc = Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1);
        var pt = new RegisterPayload { Category = RejectCategory.CRAM, DetectionStage = Stages.PreTreatment, SourceStage = Stages.Gdc, Quantity = 1, Defect = "C.I. RING CRACK", ModelId = fl.Model, DieId = fl.Die1, CastingDate = D.AddDays(-2), CastingShift = "B" };

        shifts.Fallback = true;
        var refused = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, mc);
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "shift_calendar_unavailable"), (refused.Status, refused.Code));   // R65 (Astra R64 M3): retryable
        Assert.Equal(["A", D.ToString("yyyy-MM-dd")], refused.Body.GetProperty("args").EnumerateArray().Select(a => a.GetString()).ToArray());
        var free = await Submit(op, "PT-INSP", D, "A", RegisterKinds.Rejection, pt);
        Assert.True(free.Status == HttpStatusCode.Created, free.ToString());
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE StationCode = N'MC-LINE' AND ProductionDate = @d", ("@d", D.ToDateTime(TimeOnly.MinValue))));

        shifts.Fallback = false;
        var accepted = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, mc);
        Assert.True(accepted.Status == HttpStatusCode.Created, accepted.ToString());
    }
}
