using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Quality.Core.Register;
using Quality.Core.Services;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R65: Astra's review of R64 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{

    /// <summary>
    /// Astra R64 H1: 42 booked and approved, reversed (approved), a reinstatement of 42 left pending, a new 42 booked and approved
    /// meanwhile; approving the reinstatement afterwards counted 84. Now the approval rechecks the production in force under the
    /// shop-shift lock and is refused "approval_production_clash": nothing is approved and the reinstatement stays pending.
    /// </summary>
    [Fact]
    public async Task R65_H1_a_late_approval_of_a_pending_reinstatement_never_doubles_the_count()
    {
        var D = new DateOnly(2034, 10, 1);
        await using var fl = await FloorAsync(D, "R65A", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var root = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 42, fl.Model, fl.Die1) with { NoRejectsConfirmed = true });
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, root, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, root, 1, Decisions.Approve)).Status);
        var rev = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, new RegisterPayload(), amends: root, reversal: true, reason: "counted on the wrong machine");
        Assert.True(rev.Status == HttpStatusCode.Created, rev.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, rev.Id, 1, Decisions.Approve)).Status);
        var restore = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 42, fl.Model, fl.Die1) with { NoRejectsConfirmed = true }, amends: rev.Id, reason: "it was this machine after all");
        Assert.True(restore.Status == HttpStatusCode.Created, restore.ToString());

        // meanwhile the machine-shift takes a new count (the reversal removed the first) and it is approved
        var fresh = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 42, fl.Model, fl.Die1) with { NoRejectsConfirmed = true });
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, fresh, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, fresh, 1, Decisions.Approve)).Status);

        var late = await Decide(fl.Pqm, restore.Id, 1, Decisions.Approve);
        Assert.Equal((HttpStatusCode.Conflict, "approval_production_clash"), (late.Status, late.Code));
        Assert.Equal(SubmissionStatus.Submitted, (await Get(fl.Pqm, $"/api/register/submissions/{restore.Id}")).Body.GetProperty("submission").GetProperty("status").GetString());
        // the production in force for the machine-shift is the one count of 42
        var approved = await SqlFixture.Scalar<int>(F.MasterCs,
            "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE Kind = N'Production' AND Status = N'Approved' AND IsReversal = 0 AND ProductionDate = @d AND StationCode = N'GDC-CAST'", ("@d", D.ToDateTime(TimeOnly.MinValue)));
        Assert.Equal(2, approved);   // the original (reversed) and the new count; the reinstatement is not approved
        // the reinstatement is an ordinary pending amendment: R66 (Astra R65 L9) the HOD settles it as a duplicate of the count now in
        // force (a pending or returned entry keeps the shift from closing), and the production the plant sees for the day (the DPR
        // export's GDC production, the CR rate's denominator) is 42, not 84
        var settled = await Decide(fl.Pqm, restore.Id, 1, Decisions.Void, "duplicates the count now in force", fresh);
        Assert.True(settled.Status == HttpStatusCode.OK, settled.ToString());
        Assert.Equal(42d, await ExportedGdcProductionAsync(fl, D));
    }

    /// <summary>
    /// Astra R64 H1, the same ordering as a race: the approval of the reinstatement holds the shop-shift lock while a new count of 42
    /// is booked. The booking waits for the lock, then meets the approved reinstatement and is refused: one count, never two.
    /// </summary>
    [Fact]
    public async Task R65_H1_a_count_booked_while_the_reinstatement_is_approved_waits_and_is_refused()
    {
        var D = new DateOnly(2034, 10, 2);
        await using var fl = await FloorAsync(D, "R65B", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var root = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 42, fl.Model, fl.Die1) with { NoRejectsConfirmed = true });
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, root, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, root, 1, Decisions.Approve)).Status);
        var rev = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, new RegisterPayload(), amends: root, reversal: true, reason: "counted on the wrong machine");
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, rev.Id, 1, Decisions.Approve)).Status);
        var restore = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 42, fl.Model, fl.Die1) with { NoRejectsConfirmed = true }, amends: rev.Id, reason: "it was this machine after all");
        Assert.True(restore.Status == HttpStatusCode.Created, restore.ToString());

        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        Task<Res>? competing = null;
        try
        {
            hook.BeforeApprovalClash = async () =>
            {
                competing = Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 42, fl.Model, fl.Die1) with { NoRejectsConfirmed = true });
                await Task.WhenAny(competing, Task.Delay(1500));
                Assert.False(competing.IsCompleted, "the new count must wait for the shop-shift lock the approval holds");
            };
            var approve = await Decide(fl.Pqm, restore.Id, 1, Decisions.Approve);
            Assert.True(approve.Status == HttpStatusCode.OK, approve.ToString());
        }
        finally { hook.BeforeApprovalClash = null; }
        var booked = await competing!;
        Assert.Equal((HttpStatusCode.Conflict, "production_already_recorded"), (booked.Status, booked.Code));
        // R66 (Astra R65 L9): the production the plant sees for the day (the DPR export's GDC production) is the one count of 42
        Assert.Equal(42d, await ExportedGdcProductionAsync(fl, D));
    }

    /// <summary>
    /// Astra R64 H4: a rework result keeps the booking it was recorded against (db/25: the amendment and its version, or the booking
    /// itself). A request without the amendment's version is refused; one naming another version is told which booking it showed and
    /// which is in force. A replay of the same signer, result and booking answers with the result's own binding, even after a later
    /// amendment is approved (a stale tablet sees what its result was recorded against); the same result naming the newer amendment,
    /// or the other result, is told what was recorded and against which booking. One result per version stays the rule.
    /// </summary>
    [Fact]
    public async Task R65_H4_a_rework_result_keeps_and_replays_its_own_binding()
    {
        var D = new DateOnly(2034, 10, 3);
        await using var fl = await FloorAsync(D, "R65C", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", q, fl.Model, Stages.Machining);
        var r = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var plain = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        foreach (var id in new[] { r, plain })
        {
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupB, id, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status);
        }
        var a1 = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(2), amends: r, reason: "reworked twice");
        Assert.True(a1.Status == HttpStatusCode.Created, a1.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, a1.Id, 1, Decisions.Approve)).Status);

        var noVersion = await Read(await fl.SupA.PostAsJsonAsync($"/api/register/submissions/{r}/decision", new DecideRequest(1, Decisions.ReworkPass, null, null, null, a1.Id, null)));
        Assert.Equal((HttpStatusCode.BadRequest, "outcome_effective_version"), (noVersion.Status, noVersion.Code));
        var wrongVersion = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, a1.Id, 2);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_booking_changed"), (wrongVersion.Status, wrongVersion.Code));
        Assert.Equal([a1.Id.ToString("D"), "2", a1.Id.ToString("D"), "1"], Args(wrongVersion));
        var asBooked = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, null);
        Assert.Equal([ "", "", a1.Id.ToString("D"), "1"], Args(asBooked));

        var pass = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, a1.Id, 1);
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());
        Assert.Equal(a1.Id, pass.Body.GetProperty("effective").GetProperty("submissionId").GetGuid());
        Task<string> Stored(Guid id) => SqlFixture.Scalar<string>(F.MasterCs,
            "SELECT CONCAT(LOWER(CONVERT(nvarchar(36), EffectiveSubmissionId)), ':', EffectiveVersion) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision IN (N'ReworkPass', N'ReworkFail')", ("@id", id));
        Assert.Equal($"{a1.Id:D}:1", await Stored(r));

        // a later amendment is approved: the recorded result stays bound to a1
        var a2 = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(3), amends: a1.Id, reason: "three after all");
        Assert.True(a2.Status == HttpStatusCode.Created, a2.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, a2.Id, 1, Decisions.Approve)).Status);
        var replay = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, a1.Id, 1);
        Assert.True(replay.Status == HttpStatusCode.OK, replay.ToString());
        var bound = replay.Body.GetProperty("effective");
        Assert.Equal((a1.Id, 1, 2), (bound.GetProperty("submissionId").GetGuid(), bound.GetProperty("version").GetInt32(), bound.GetProperty("payload").GetProperty("operations").GetInt32()));
        var newer = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, a2.Id, 1);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_recorded"), (newer.Status, newer.Code));
        Assert.Equal(["PASS", a1.Id.ToString("D"), "1"], Args(newer));
        var other = await Outcome(fl.SupA, r, 1, Decisions.ReworkFail, a1.Id, 1);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_recorded"), (other.Status, other.Code));
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision IN (N'ReworkPass', N'ReworkFail')", ("@id", r)));

        // a booking never amended: bound to itself, replayed with no amendment
        var fail = await Outcome(fl.SupA, plain, 1, Decisions.ReworkFail, null);
        Assert.True(fail.Status == HttpStatusCode.OK, fail.ToString());
        Assert.Equal($"{plain:D}:1", await Stored(plain));
        var again = await Outcome(fl.SupA, plain, 1, Decisions.ReworkFail, null);
        Assert.True(again.Status == HttpStatusCode.OK, again.ToString());
        Assert.Equal(JsonValueKind.Null, again.Body.GetProperty("effective").ValueKind);
    }

    /// <summary>
    /// Astra R64 M5: the author of the amendment in force does not record the rework result against it (refused "outcome_amender",
    /// under the chain's lock; nothing recorded). The list names the amendment's authors so the tablet can say so first. Another
    /// Section Incharge records it.
    /// </summary>
    [Fact]
    public async Task R65_M5_the_amendments_author_never_records_its_rework_result()
    {
        var D = new DateOnly(2034, 10, 4);
        await using var fl = await FloorAsync(D, "R65D", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", q, fl.Model, Stages.Machining);
        var r = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, r, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, r, 1, Decisions.Approve)).Status);
        var a1 = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(2), amends: r, reason: "reworked twice");
        Assert.True(a1.Status == HttpStatusCode.Created, a1.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, a1.Id, 1, Decisions.Approve)).Status);

        var list = (await Get(fl.SupA, $"/api/register/submissions?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&awaitingOutcome=true")).Body.EnumerateArray().ToList();
        var authors = list.Single(v => v.GetProperty("submission").GetProperty("submissionId").GetGuid() == r).GetProperty("effective").GetProperty("authors").EnumerateArray().Select(a => a.GetInt32()).ToList();
        Assert.Equal([fl.SupBId], authors);

        var own = await Outcome(fl.SupB, r, 1, Decisions.ReworkPass, a1.Id, 1);
        Assert.Equal((HttpStatusCode.Forbidden, "outcome_amender"), (own.Status, own.Code));
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision IN (N'ReworkPass', N'ReworkFail')", ("@id", r)));
        var pass = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, a1.Id, 1);
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());
    }

    /// <summary>A shift calendar the test sets to a snapshot: the table as it stands, an older copy kept after a failed read, or a read
    /// begun before the S1/S2 cutover for a booking on or after it.</summary>
    private sealed class R65Shifts(TimeZoneInfo zone, DateOnly cutoverDay) : IShiftCalendarProvider
    {
        public volatile int Mode;
        private static readonly DateTime Cut = new(2034, 10, 5, 0, 30, 0, DateTimeKind.Utc);
        public Task<ShiftCalendar> GetAsync() => Task.FromResult(Mode switch
        {
            1 => ShiftCalendar.Default(zone).WithFreshness(stale: true, Cut.AddHours(-1), null),
            2 => new ShiftCalendar(ShiftCalendar.Default(zone).Shifts, zone, ShiftCalendar.DefaultHistoricalCodes, cutoverDay).WithFreshness(false, Cut.AddMinutes(-1), Cut),
            _ => ShiftCalendar.Default(zone).WithFreshness(false, Cut.AddMinutes(1), null),
        });
    }

    /// <summary>
    /// Astra R64 M3/M4: a booking naming a machine is refused "shift_calendar_unavailable" with HTTP 503 (retryable: the tablet keeps
    /// the request and its number) while the calendar is not the shift table as it stands: an older copy kept after a failed read
    /// (stale), or, for a booking on or after the S1/S2 cutover, a read begun before it. The machine-free PT reject needs no hours.
    /// When the table is read again, the same request (same number) is booked exactly once; sent again it is answered as a replay.
    /// </summary>
    [Fact]
    public async Task R65_M3_M4_a_stale_calendar_refuses_retryably_and_recovery_books_once()
    {
        var D = new DateOnly(2034, 10, 5);
        var shifts = new R65Shifts(TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"), D);
        await using var fl = await FloorAsync(D, "R65E", levels: 2, plantPunch: true,
            services: s => { s.RemoveAll<IShiftCalendarProvider>(); s.AddSingleton<IShiftCalendarProvider>(shifts); });
        var opP = await F.CreateUserAsync("QualityInspector", "PRE");
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{opP.Id}/stations", new[] { "PT-INSP" })).StatusCode);
        var op = ClientFor(fl.App, await F.LoginAsync(opP.Username, opP.Password));
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(op, "PT-INSP", D, "A")).Status);
        var mc = Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1);
        var pt = new RegisterPayload { Category = RejectCategory.CRAM, DetectionStage = Stages.PreTreatment, SourceStage = Stages.Gdc, Quantity = 1, Defect = "C.I. RING CRACK", ModelId = fl.Model, DieId = fl.Die1, CastingDate = D.AddDays(-2), CastingShift = "B" };
        var id = Guid.NewGuid();
        Task<int> Rows() => SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", id));

        foreach (var mode in new[] { 1, 2 })
        {
            shifts.Mode = mode;
            var refused = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, mc, id: id);
            Assert.Equal((HttpStatusCode.ServiceUnavailable, "shift_calendar_unavailable"), (refused.Status, refused.Code));
            Assert.Equal(["A", D.ToString("yyyy-MM-dd")], Args(refused));
            Assert.Equal(0, await Rows());
        }
        shifts.Mode = 1;
        var free = await Submit(op, "PT-INSP", D, "A", RegisterKinds.Rejection, pt);
        Assert.True(free.Status == HttpStatusCode.Created, free.ToString());

        shifts.Mode = 0;
        var booked = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, mc, id: id);
        Assert.True(booked.Status == HttpStatusCode.Created, booked.ToString());
        var replay = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, mc, id: id);
        Assert.True(replay.Status == HttpStatusCode.OK, replay.ToString());
        Assert.Equal(1, await Rows());
    }

    /// <summary>
    /// Astra R64 (leak correction race): a correction of a pending leak-test amendment reads the wheel in force under the chain's lock,
    /// which an approval of another amendment of the same booking also takes first. The approval started while the correction holds
    /// the chain's lock waits for it (it never changes the wheel in force between the correction's read and its decision).
    /// </summary>
    [Fact]
    public async Task R65_leak_correction_reads_the_wheel_in_force_under_the_chain_lock()
    {
        var D = new DateOnly(2034, 10, 6);
        await using var fl = await FloorAsync(D, "R65F", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D, "A")).Status);
        RegisterPayload Leak(string wheel, string result) => new() { MachineId = fl.M1, WheelId = wheel, CastingDate = D.AddDays(-1), LeakResult = result };
        // R125: the amendment's number comes just before the booking's. The approval read the booking before it waited for the chain's lock
        // and so kept the place locked where the correction writes its next version: each waited for the other, and SQL Server ended the
        // approval ("shift_busy"). With numbers drawn at random this happened now and then.
        string near = Guid.NewGuid().ToString("D")[..34]; Guid root = Guid.Parse(near + "11"), amend = Guid.Parse(near + "10");
        var booked = await Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R65-WA", "Fail"), id: root);
        Assert.True(booked.Status == HttpStatusCode.Created, booked.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, root, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, root, 1, Decisions.Approve)).Status);
        var toB = await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R65-WB", "Fail"), amends: root, reason: "wheel number misread", id: amend);
        Assert.True(toB.Status == HttpStatusCode.Created, toB.ToString());
        var toE = await Submit(fl.SupB, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R65-WE", "Fail"), amends: root, reason: "another reading");
        Assert.True(toE.Status == HttpStatusCode.Created, toE.ToString());

        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        Task<Res>? approval = null;
        try
        {
            hook.CorrectionAfterChainLock = async () =>
            {
                hook.CorrectionAfterChainLock = null;
                approval = Decide(fl.Pqm, toE.Id, 1, Decisions.Approve);
                await Task.WhenAny(approval, Task.Delay(1500));
                Assert.False(approval.IsCompleted, "the approval must wait for the chain's lock the correction holds");
            };
            var corr = await Post(fl.SupA, $"/api/register/submissions/{toB.Id}/versions", new CorrectRequest(1, Leak("SYN-R65-WC", "Fail"), "wheel number"));
            Assert.True(corr.Status == HttpStatusCode.OK, corr.ToString());
        }
        finally { hook.CorrectionAfterChainLock = null; }
        var approved = await approval!;
        Assert.True(approved.Status == HttpStatusCode.OK, approved.ToString());
    }
}
