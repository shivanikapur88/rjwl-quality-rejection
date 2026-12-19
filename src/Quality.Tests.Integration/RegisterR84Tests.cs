using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R84 (Astra's review of the R83 follow-up, 3264c81: M1, M3, M4 and L1): the independent reproductions, kept as permanent
/// regressions. Synthetic accounts and data only.
/// </summary>
public sealed partial class RegisterTests
{
    /// <summary>M1: an older pending amendment that kept an unreadable cavity cannot be approved after another amendment established
    /// the die (Astra's reproduction, AstraR83_stale_amendment); the same for a kept missing casting date at the Machine Shop.</summary>
    [Fact]
    public async Task R84_M1_a_stale_amendment_cannot_restore_an_unreadable_cavity_or_a_missing_casting_date()
    {
        var d = new DateOnly(2034, 10, 16);
        await using var fl = await FloorAsync(d, "R84A", levels: 2, plantPunch: false,
            extra: new Dictionary<string, string?> { ["Register:CastingDateAtMachining"] = "false", ["Register:MachinesAtStart"] = "true" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", d, "A", fl.M1)).Status);
        var p = Rej(fl.M1, RejectCategory.CRAM, "MC", "GDC", 1, "AIR LEAKAGE", model: fl.Model) with { CavityUnreadable = true, CastingDate = d };
        var root = await Punch(fl.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p);
        var mr = Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1);
        var root2 = await Punch(fl.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, mr);
        foreach (var id in new[] { root, root2 })
        {
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, id, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status);
        }

        var (app, As) = await SameFloorAsync(fl, new Dictionary<string, string?>
        {
            ["Register:CavityRequired"] = "true", ["Register:UnreadableCavityAllowed"] = "false", ["Register:CastingDateAtMachining"] = "true",
        });
        await using var api = app;
        var author = await As("Pqm");
        var u = await F.CreateUserAsync("PlantQualityManager", "GDC", "CNC");
        using var signer = ClientFor(app, await F.LoginAsync(u.Username, u.Password));
        Task<Res> Amend(Guid id, RegisterPayload q) => Submit(author, "MC-LINE", d, "A", RegisterKinds.Rejection, q, amends: id, reason: "review");

        // the unreadable cavity: A establishes the die, B (filed meanwhile) keeps the unreadable cavity
        var fixedDie = await Amend(root, p with { DieId = fl.Die1, CavityUnreadable = null });
        var pending = await Amend(root, p with { Remarks = "old detail" });
        Assert.Equal(HttpStatusCode.Created, fixedDie.Status);
        Assert.Equal(HttpStatusCode.Created, pending.Status);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.OK, (await Decide(signer, fixedDie.Id, 1, Decisions.Approve)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Amend(fixedDie.Id, p)).Status);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        // R83 follow-up approved B (OK), and a further amendment keeping the unreadable cavity was then accepted
        var late = await Decide(signer, pending.Id, 1, Decisions.Approve);
        Assert.Equal((HttpStatusCode.Conflict, "approval_rules"), (late.Status, late.Code));
        Assert.StartsWith(RegisterService.AmendmentLost, Title(late));
        Assert.Contains(PunchRules.CavityUnreadable, Title(late));
        Assert.Equal(SubmissionStatus.Submitted, (await Get(author, $"/api/register/submissions/{pending.Id}")).Body.GetProperty("submission").GetProperty("status").GetString());
        var again = await Amend(root, p with { Remarks = "now in force?" });
        Assert.Equal(HttpStatusCode.BadRequest, again.Status);
        // the die established by A is still what any new amendment is judged against
        var keepDie = await Amend(root, p with { DieId = fl.Die1, CavityUnreadable = null, Remarks = "die kept" });
        Assert.True(keepDie.Status == HttpStatusCode.Created, keepDie.ToString());

        // the missing casting date of an MR booked before the Machine Shop rule: A adds it, B (filed meanwhile) keeps it missing
        var withDate = await Amend(root2, mr with { CastingDate = d.AddDays(-3) });
        var noDate = await Amend(root2, mr with { Remarks = "recount" });
        Assert.Equal(HttpStatusCode.Created, withDate.Status);
        Assert.Equal(HttpStatusCode.Created, noDate.Status);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.OK, (await Decide(signer, withDate.Id, 1, Decisions.Approve)).Status);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        var late2 = await Decide(signer, noDate.Id, 1, Decisions.Approve);
        Assert.Equal((HttpStatusCode.Conflict, "approval_rules"), (late2.Status, late2.Code));
        Assert.Contains(PunchRules.CastingDateNeeded, Title(late2));
    }

    /// <summary>M3: the casting date decides the casting-shift schedule in both directions, on the server and in the context the
    /// tablet builds its choices from. The suite's shift table keeps A/B/C active, so the schedule before the cutover is set to B.</summary>
    [Fact]
    public async Task R84_M3_the_casting_shift_follows_the_schedule_of_the_casting_date()
    {
        var D = new DateOnly(2034, 10, 20);
        var cut = D.AddDays(-30);
        await using var fl = await FloorAsync(D, "R84B", levels: 2, plantPunch: true, extra: new Dictionary<string, string?>
        {
            ["Register:ShiftCutover"] = cut.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ["Register:CastingShiftsBeforeCutover"] = "B",
        });
        var opP = await F.CreateUserAsync("QualityInspector", "PRE");
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{opP.Id}/stations", new[] { "PT-INSP" })).StatusCode);
        var op = ClientFor(fl.App, await F.LoginAsync(opP.Username, opP.Password));
        Assert.Equal(HttpStatusCode.OK, (await Start(op, "PT-INSP", D, "A")).Status);
        RegisterPayload Pt(int age, string shift) => new() { Category = RejectCategory.CRAM, DetectionStage = Stages.PreTreatment, SourceStage = Stages.Gdc, Quantity = 1,
            Defect = "C.I. RING CRACK", ModelId = fl.Model, DieId = fl.Die1, CastingDate = D.AddDays(-age), CastingShift = shift };
        foreach (var (age, shift, expected) in new[] { (31, "A", HttpStatusCode.BadRequest), (31, "B", HttpStatusCode.Created), (30, "A", HttpStatusCode.Created), (30, "B", HttpStatusCode.Created) })
        {
            var r = await Submit(op, "PT-INSP", D, "A", RegisterKinds.Rejection, Pt(age, shift));
            Assert.True(r.Status == expected, $"Casting age {age}, shift {shift}: {r}");
            if (expected == HttpStatusCode.BadRequest) Assert.Equal("casting_shift_not_in_force", r.Code);
        }
        var cs = (await Get(op, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context").GetProperty("castingShifts");
        Assert.Equal(cut.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), cs.GetProperty("cutover").GetString());
        Assert.Equal(["B"], cs.GetProperty("before").EnumerateArray().Select(x => x.GetString()).ToArray());
    }

    /// <summary>M4: Reopen and Mark Not Worked begun before the final-month boundary and written after it are refused: the check is made
    /// after the reads, at the instant the record is stamped with (Astra's reproduction with the test clock moved during the reads).</summary>
    [Fact]
    public async Task R84_M4_reopen_and_not_worked_crossing_the_final_month_boundary_are_refused()
    {
        var D = new DateOnly(2034, 10, 30);
        await using var fl = await FloorAsync(D, "R84C", levels: 2, plantPunch: true,
            extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "0", ["Register:MonthEndHodDays"] = "2" });
        // 2 November: October is closed (the HOD's days); shift C of 30 October is recorded as not worked
        fl.Clock.Now = new DateTimeOffset(2034, 11, 2, 9, 0, 0, TimeSpan.Zero);
        var c = await Read(await fl.SupA.PostAsJsonAsync("/api/register/shifts/not-worked", new { shopId = fl.Cnc, productionDate = D, shiftCode = "C", note = "no work" }));
        Assert.True(c.Status == HttpStatusCode.OK, c.ToString());
        // 3 November 05:59:59 plant time (00:29:59 UTC): October is still in the HOD's days; the clock passes 06:00 during the reads
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var before = new DateTimeOffset(2034, 11, 3, 0, 29, 59, TimeSpan.Zero);
        hook.BeforeShiftStamp = () => { fl.Clock.Now = fl.Clock.Now.AddSeconds(2); return Task.CompletedTask; };
        try
        {
            fl.Clock.Now = before;
            var reopen = await Read(await fl.Pqm.PostAsJsonAsync("/api/register/shifts/reopen", new { shopId = fl.Cnc, productionDate = D, shiftCode = "C", reason = "recount" }));
            Assert.Equal((HttpStatusCode.Forbidden, "month_final"), (reopen.Status, reopen.Code));
            fl.Clock.Now = before;
            var idle = await Read(await fl.SupA.PostAsJsonAsync("/api/register/shifts/not-worked", new { shopId = fl.Cnc, productionDate = D, shiftCode = "B", note = "no work" }));
            Assert.Equal((HttpStatusCode.Forbidden, "month_final"), (idle.Status, idle.Code));
        }
        finally { hook.BeforeShiftStamp = null; }
        // without the clock moving, the same requests one second before the boundary are made
        fl.Clock.Now = before;
        var ok = await Read(await fl.Pqm.PostAsJsonAsync("/api/register/shifts/reopen", new { shopId = fl.Cnc, productionDate = D, shiftCode = "C", reason = "recount" }));
        Assert.True(ok.Status == HttpStatusCode.OK, ok.ToString());
        Assert.True(DateTimeOffset.Parse(ok.Body.GetProperty("reopenedAt").GetString()!, System.Globalization.CultureInfo.InvariantCulture) < before.AddSeconds(1));
    }

    /// <summary>L1: a rebook from a closed month into a final one is answered month_final (the destination), not month_closed.</summary>
    [Fact]
    public async Task R84_L1_a_final_destination_month_is_not_hidden_by_a_closed_source_month()
    {
        var D = new DateOnly(2034, 10, 30);
        await using var fl = await FloorAsync(D, "R84D", levels: 2, plantPunch: true,
            extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "0", ["Register:MonthEndHodDays"] = "2", ["Register:MachinesAtStart"] = "true" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload Mr(DateOnly found) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1) with { CastingDate = found.AddDays(-2) };
        var oct = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Mr(D));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, oct, 1, Decisions.Return, ReturnReasons.WrongDateShift, "September")).Status);
        fl.Clock.Now = new DateTimeOffset(2034, 11, 2, 9, 0, 0, TimeSpan.Zero);
        var sep = new DateOnly(2034, 9, 29);
        var r = await Rebook(fl.OpM, oct, 1, "MC-LINE", sep, "A", Mr(sep));
        Assert.Equal((HttpStatusCode.Forbidden, "month_final"), (r.Status, r.Code));
        Assert.StartsWith("September 2034 is final", Title(r));
    }
}
