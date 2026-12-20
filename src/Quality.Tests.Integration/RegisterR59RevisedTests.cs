using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R59 revised (plant answers of 7 Dec, brief of 8 Dec): the counting and punching rules end to end through the API, with the
/// plant workflow (two levels) and its punch rules on. SYNTHETIC data only.
/// </summary>
public sealed partial class RegisterTests
{
    /// <summary>Every entry of the day in the shop: the Section Incharge verifies what is submitted, then the HOD approves.</summary>
    private static async Task VerifyThenApproveAll(HttpClient verifier, HttpClient hod, int shopId, DateOnly d, string shift)
    {
        foreach (var (who, status, decision) in new[] { (verifier, SubmissionStatus.Submitted, Decisions.Verify), (hod, SubmissionStatus.Verified, Decisions.Approve) })
        {
            var list = await Get(who, $"/api/register/submissions?shopId={shopId}&from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}&shift={shift}&status={status}");
            Assert.Equal(HttpStatusCode.OK, list.Status);
            foreach (var v in list.Body.EnumerateArray())
            {
                var s = v.GetProperty("submission");
                var r = await Decide(who, s.GetProperty("submissionId").GetGuid(), s.GetProperty("currentVersion").GetInt32(), decision);
                Assert.True(r.Status == HttpStatusCode.OK, r.ToString());
            }
        }
    }

    [Fact]
    public async Task R59rev_one_punch_is_one_wheel_and_MR_and_CRAM_need_the_cavity()
    {
        var D = new DateOnly(2034, 3, 2);
        await using var fl = await FloorAsync(D, "R59R1", levels: 2, plantPunch: true);
        var ctx = (await Get(fl.OpM, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context");
        Assert.Equal((true, true, false), (ctx.GetProperty("oneWheelPerPunch").GetBoolean(), ctx.GetProperty("cavityRequired").GetBoolean(), ctx.GetProperty("unreadableCavityAllowed").GetBoolean()));
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);

        // ten wheels are ten punches: a punch of 2 is refused; one of 1 is booked
        var two = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 2, "CHATTERING", model: fl.Model, die: fl.Die1));
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_entry"), (two.Status, two.Code));
        Assert.Contains(PunchRules.OneWheel, Title(two));
        // MR needs the cavity: none, or an unreadable one, is refused (the screen keeps the draft for Quality)
        var none = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model));
        Assert.Contains(PunchRules.CavityNeeded, Title(none));
        var unread = Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model) with { CavityUnreadable = true };
        Assert.Contains(PunchRules.CavityUnreadable, Title(await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, unread)));
        var cramNoDie = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.CRAM, "MC", "GDC", 1, "AIR LEAKAGE", model: fl.Model));
        Assert.Equal(HttpStatusCode.BadRequest, cramNoDie.Status);
        var mr = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.CRAM, "MC", "GDC", 1, "AIR LEAKAGE", model: fl.Model, die: fl.Die2));
        // machine-setting usage is an operational count: it keeps its quantity
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.Setting, "MC", "MC", 3, model: fl.Model));
        // a correction cannot turn one punch into several wheels, nor drop the cavity
        var toTwo = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{mr}/versions", new CorrectRequest(1, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 2, "CHATTERING", model: fl.Model, die: fl.Die1), "recount")));
        Assert.Contains(PunchRules.OneWheel, Title(toTwo));
        var noCav = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{mr}/versions", new CorrectRequest(1, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model), "die")));
        Assert.Contains(PunchRules.CavityNeeded, Title(noCav));
    }

    [Fact]
    public async Task R59rev_an_unreadable_cavity_is_booked_once_the_plant_sets_its_exception_rule()
    {
        var D = new DateOnly(2034, 3, 3);
        await using var fl = await FloorAsync(D, "R59R2", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:UnreadableCavityAllowed"] = "true" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var unread = Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model) with { CavityUnreadable = true };
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, unread);
        // never a cavity left blank without saying so
        Assert.Contains(PunchRules.CavityNeeded, Title(await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model))));
    }

    /// <summary>The morning headline under the plant's counting rules: total rejection in wheels with Warm-Up once and setting at 0;
    /// total rework in operations with RCM once ("of which RCM"); pending as bookings split by who must act.</summary>
    [Fact]
    public async Task R59rev_the_headline_counts_Warm_Up_once_setting_zero_and_RCM_inside_total_rework()
    {
        var D = new DateOnly(2034, 3, 4);
        await using var fl = await FloorAsync(D, "R59R3", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        foreach (var _ in Enumerable.Range(0, 3)) await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 1, model: fl.Model, die: fl.Die1));
        foreach (var _ in Enumerable.Range(0, 2)) await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
        foreach (var _ in Enumerable.Range(0, 2)) await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rework, Matrix("G12", "1", "WELD", "Weld fault 1", 1, fl.Model, Stages.Gdc));   // RCM: 2 operations, R74 one weld per punch
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.Setting, "MC", "MC", 4, model: fl.Model));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 1", 1, fl.Model, Stages.Machining));

        var before = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("figures");
        Assert.Equal((0, 5, 9, 0), (before.GetProperty("rejectedApproved").GetInt32(), before.GetProperty("rejectedAwaitingSignOff").GetInt32(),   // 3 Warm-Up + 2 casting; setting 0
            before.GetProperty("awaitingVerification").GetInt32(), before.GetProperty("awaitingApproval").GetInt32()));                         // nine bookings to verify (RCM is two one-weld punches)

        await VerifyThenApproveAll(fl.SupA, fl.Pqm, fl.Gdc, D, "A");
        await VerifyThenApproveAll(fl.SupA, fl.Pqm, fl.Cnc, D, "A");
        var f = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("figures");
        Assert.Equal((5, 3, 4), (f.GetProperty("rejectedApproved").GetInt32(), f.GetProperty("warmUpApproved").GetInt32(), f.GetProperty("settingApproved").GetInt32()));
        Assert.Equal((3, 2), (f.GetProperty("reworkOperationsApproved").GetInt32(), f.GetProperty("rcmOperationsApproved").GetInt32()));
        Assert.Equal((0, 0, 0), (f.GetProperty("awaitingVerification").GetInt32(), f.GetProperty("awaitingApproval").GetInt32(), f.GetProperty("adjustmentsAwaitingApproval").GetInt32()));
        // R82 (Fable/Sonnet check): the morning Top 3 lists defects only; setting usage (4, the largest quantity) adds 0 and is not one
        var top = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("topDefects").EnumerateArray()
            .Select(t => (Defect: t.GetProperty("defect").GetString(), Qty: t.GetProperty("qty").GetInt32())).ToList();
        Assert.DoesNotContain(top, t => t.Defect == RejectCategory.Setting);
        Assert.Equal(5, top.Sum(t => t.Qty));                                                    // 3 Warm-Up + 2 Cold Shot

        // the sheet bridge: GDC printed subtotal 2 beside the headline 5; setting usage 4 adds 0; RCM once inside total rework
        var views = (await Get(fl.Pqm, $"/api/register/sheets/views?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body;
        var bridge = views.GetProperty("bridge").EnumerateArray().ToDictionary(b => b.GetProperty("measure").GetString()!);
        Assert.Equal((2, 2), (bridge["GDC casting defects"].GetProperty("printedQty").GetInt32(), bridge["GDC casting defects"].GetProperty("headlineQty").GetInt32()));
        Assert.Equal((5, 5), (bridge["Total rejection"].GetProperty("printedQty").GetInt32(), bridge["Total rejection"].GetProperty("headlineQty").GetInt32()));
        Assert.Equal((4, 0), (bridge["Setting usage"].GetProperty("headlineQty").GetInt32(), bridge["Setting usage"].GetProperty("dprQty").GetInt32()));
        Assert.Equal(3, bridge["Rework operations"].GetProperty("headlineQty").GetInt32());
        Assert.Equal(2, bridge["RCM"].GetProperty("headlineQty").GetInt32());
        Assert.All(bridge.Values, b => Assert.True(b.GetProperty("agrees").GetBoolean(), b.GetProperty("measure").GetString()));
    }

    /// <summary>The CRAM lists the plant confirmed: Machining Air Leakage and Run Out; PT Porosity and Run Out; FI Porosity, Over Die
    /// Coat, Paint Peel Off and Over DFT (each stage's other post-casting options retired, never deleted).</summary>
    [Fact]
    public async Task R59rev_the_stage_specific_CRAM_options_are_the_confirmed_lists()
    {
        var D = new DateOnly(2034, 3, 5);
        await using var fl = await FloorAsync(D, "R59R4", levels: 2, plantPunch: true);
        var cat = (await Get(fl.Pqm, "/api/register/catalogue")).Body;   // a reviewer reads every stage's list
        string[] Specific = ["AIR LEAKAGE", "RUN OUT", "POROSITY", "OVER DIE COAT", "PAINT PEEL OFF", "OVER DFT"];
        string[] At(string station) => cat.GetProperty(station).EnumerateArray()
            .Where(o => o.GetProperty("category").GetString() == RejectCategory.CRAM && Specific.Contains(o.GetProperty("name").GetString()!.ToUpperInvariant()))
            .Select(o => o.GetProperty("name").GetString()!.ToUpperInvariant()).Order().ToArray();
        Assert.Equal(["AIR LEAKAGE", "RUN OUT"], At("MC-LINE"));
        Assert.Equal(["POROSITY", "RUN OUT"], At("PT-INSP"));
        Assert.Equal(["OVER DFT", "OVER DIE COAT", "PAINT PEEL OFF", "POROSITY"], At("FI-INSP"));
    }

    [Fact]
    public async Task R59rev_a_leak_test_reject_is_never_retested_and_reconciles_with_Air_Leakage()
    {
        var D = new DateOnly(2034, 3, 6);
        await using var fl = await FloorAsync(D, "R59R5", levels: 2, plantPunch: true);
        Assert.True((await Get(fl.OpM, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context").GetProperty("leakNoRetest").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D, "A")).Status);
        RegisterPayload Leak(string wheel, string result) => new() { MachineId = fl.M1, WheelId = wheel, CastingDate = D.AddDays(-1), LeakResult = result };
        var fail = await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-W-501", "Fail"));
        var pass = await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-W-502", "Pass"));
        // the failed wheel is never tested again, whatever the result or the way the number is typed
        foreach (var (wheel, result) in new[] { ("syn-w-501 ", "Pass"), ("SYN-W-501", "Fail") })
        {
            var again = await Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak(wheel, result));
            Assert.Equal((HttpStatusCode.BadRequest, "leak_retest"), (again.Status, again.Code));
            Assert.Contains(RegisterService.LeakRetest, Title(again));
        }
        // a correction of the failed record itself is kept; a correction that turns another test into a retest is refused
        var keep = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{fail}/versions", new CorrectRequest(1, Leak("SYN-W-501", "Fail") with { Remarks = "tester 2" }, "remark")));
        Assert.Equal(HttpStatusCode.OK, keep.Status);
        var into = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{pass}/versions", new CorrectRequest(1, Leak("SYN-W-501", "Pass"), "wheel")));
        Assert.Equal((HttpStatusCode.BadRequest, "leak_retest"), (into.Status, into.Code));

        // reconciliation: one failed wheel against the Air Leakage rejections approved at machining (flagged until it is booked)
        await VerifyThenApproveAll(fl.SupA, fl.Pqm, fl.Cnc, D, "A");
        async Task<(int Failed, int Booked, bool Agrees, string Notes)> Line()
        {
            var v = (await Get(fl.Pqm, $"/api/register/sheets/views?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body;
            var l = v.GetProperty("bridge").EnumerateArray().Single(b => b.GetProperty("measure").GetString() == LeakRule.Measure);
            return (l.GetProperty("printedQty").GetInt32(), l.GetProperty("headlineQty").GetInt32(), l.GetProperty("agrees").GetBoolean(),
                string.Join(" | ", v.GetProperty("notes").EnumerateArray().Select(n => n.GetString())));
        }
        var before = await Line();
        Assert.Equal((1, 0, false), (before.Failed, before.Booked, before.Agrees));
        Assert.Contains("1 failure(s) not yet booked as scrap", before.Notes);
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.CRAM, "MC", "GDC", 1, "AIR LEAKAGE", model: fl.Model, die: fl.Die1));
        await VerifyThenApproveAll(fl.SupA, fl.Pqm, fl.Cnc, D, "A");
        var after = await Line();
        Assert.Equal((1, 1, true), (after.Failed, after.Booked, after.Agrees));
        Assert.DoesNotContain("Flag:", after.Notes);
    }

    [Fact]
    public async Task R59rev_group_verify_and_group_approve_check_every_entry_again_all_or_nothing()
    {
        var D = new DateOnly(2034, 3, 9);
        await using var fl = await FloorAsync(D, "R59R6", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var ids = new List<Guid>();
        for (var k = 0; k < 3; k++) ids.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1)));
        async Task<Res> Group(HttpClient c, Guid g, string decision, IEnumerable<(Guid Id, int V)> items) =>
            await Read(await c.PostAsJsonAsync("/api/register/decisions/group", new GroupDecideRequest(g, decision, items.Select(x => new GroupItem(x.Id, x.V)).ToList(), null)));
        async Task<JsonElement> Sub(Guid id) => (await Get(fl.Pqm, $"/api/register/submissions/{id}")).Body.GetProperty("submission");

        // only verify and approve are grouped; a verifier cannot approve a group
        Assert.Equal("group_decision_unknown", (await Group(fl.SupA, Guid.NewGuid(), Decisions.Return, ids.Select(x => (x, 1)))).Code);
        Assert.Equal("not_verified", (await Group(fl.Pqm, Guid.NewGuid(), Decisions.Approve, ids.Select(x => (x, 1)))).Code);   // not verified yet

        // one entry corrected after the screen showed version 1: nothing is recorded, and that entry is named
        Assert.Equal(HttpStatusCode.OK, (await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{ids[2]}/versions",
            new CorrectRequest(1, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die2), "die")))).Status);
        var stale = await Group(fl.SupA, Guid.NewGuid(), Decisions.Verify, ids.Select(x => (x, 1)));
        Assert.Equal((HttpStatusCode.Conflict, "stale_version"), (stale.Status, stale.Code));
        Assert.StartsWith("Nothing was decided: entry 3 of 3", Title(stale));
        foreach (var id in ids) Assert.Equal(SubmissionStatus.Submitted, (await Sub(id)).GetProperty("status").GetString());

        // the versions now shown: every entry verified, each with its own decision record naming the group
        var g1 = Guid.NewGuid();
        var shown = new[] { (ids[0], 1), (ids[1], 1), (ids[2], 2) };
        var ok = await Group(fl.SupA, g1, Decisions.Verify, shown);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        Assert.False(ok.Body.GetProperty("replayed").GetBoolean());
        foreach (var id in ids)
        {
            var sub = await Sub(id);
            Assert.Equal(SubmissionStatus.Verified, sub.GetProperty("status").GetString());
            var dec = sub.GetProperty("decisions").EnumerateArray().Single();
            Assert.StartsWith($"Group {g1:N} (3 entries)", dec.GetProperty("note").GetString());
        }
        // a retry after a lost answer is recognised (nothing recorded twice); the same number for other entries is refused
        var again = await Group(fl.SupA, g1, Decisions.Verify, shown);
        Assert.True(again.Body.GetProperty("replayed").GetBoolean());
        Assert.Equal("group_id_reused", (await Group(fl.SupA, g1, Decisions.Verify, shown.Take(2))).Code);

        // the verifier may not approve; the HOD approves the group, each entry signed at its own version
        Assert.Equal(HttpStatusCode.Forbidden, (await Group(fl.SupA, Guid.NewGuid(), Decisions.Approve, shown)).Status);
        var appr = await Group(fl.Pqm, Guid.NewGuid(), Decisions.Approve, shown);
        Assert.Equal(HttpStatusCode.OK, appr.Status);
        foreach (var id in ids)
        {
            var sub = await Sub(id);
            Assert.Equal(SubmissionStatus.Approved, sub.GetProperty("status").GetString());
            Assert.Equal(2, sub.GetProperty("decisions").GetArrayLength());
        }
    }

    [Fact]
    public async Task R59rev_the_Section_Incharge_records_rework_PASS_or_FAIL_apart_from_Correct_Entry()
    {
        var D = new DateOnly(2034, 3, 10);
        await using var fl = await FloorAsync(D, "R59R7", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        // the worked example (R74: welding is one weld per booking, so this two-operation booking is machining; the per-weld example is R74_A): the result is recorded on the rework booking, the scrap (if any) where it is found
        var w = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "MACHINING", "Machining fault 2", 2, fl.Model, Stages.Machining) with { CatalogueVersion = 59 });
        Assert.Equal(HttpStatusCode.Created, w.Status);
        var rej = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1));
        async Task<JsonElement> Sub(Guid id) => (await Get(fl.Pqm, $"/api/register/submissions/{id}")).Body.GetProperty("submission");
        static IEnumerable<JsonElement> Outcomes(JsonElement s) => s.GetProperty("decisions").EnumerateArray().Where(d => d.GetProperty("decision").GetString() is Decisions.ReworkPass or Decisions.ReworkFail);

        Assert.Equal("outcome_rework_only", (await Decide(fl.SupA, rej, 1, Decisions.ReworkPass)).Code);
        Assert.Equal("outcome_section_incharge", (await Decide(fl.OpM, w.Id, 1, Decisions.ReworkPass)).Code);   // the maker
        Assert.Equal("outcome_section_incharge", (await Decide(fl.Pqm, w.Id, 1, Decisions.ReworkPass)).Code);   // the HOD approves; the SI records
        Assert.Equal("stale_version", (await Decide(fl.SupA, w.Id, 2, Decisions.ReworkFail)).Code);

        // FAIL recorded with who and when; the status (Correct / Wrong Entry) is untouched
        var fail = await Decide(fl.SupA, w.Id, 1, Decisions.ReworkFail, "scrapped at FI");
        Assert.True(fail.Status == HttpStatusCode.OK, fail.ToString());
        var s1 = await Sub(w.Id);
        Assert.Equal(SubmissionStatus.Submitted, s1.GetProperty("status").GetString());
        var o = Assert.Single(Outcomes(s1));
        Assert.Equal((fl.SupAId, 1, "scrapped at FI"), (o.GetProperty("decidedBy").GetInt32(), o.GetProperty("versionNo").GetInt32(), o.GetProperty("note").GetString()));
        // the same press again is answered with what is recorded; another result needs a correction first. R70 (Astra R69 M1): the same
        // press carries the same note; without it, it is not the same press (told a result is recorded, nothing changes)
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w.Id, 1, Decisions.ReworkFail, "scrapped at FI")).Status);
        Assert.Equal("outcome_recorded", (await Decide(fl.SupA, w.Id, 1, Decisions.ReworkFail)).Code);
        Assert.Single(Outcomes(await Sub(w.Id)));
        var other = await Decide(fl.SupA, w.Id, 1, Decisions.ReworkPass);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_recorded"), (other.Status, other.Code));

        // the reviewer's row shows the result and who recorded it
        var day = $"from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var row = (await Get(fl.SupA, $"/api/register/review/summary?{day}")).Body.GetProperty("groups").EnumerateArray()
            .SelectMany(g => g.GetProperty("entries").EnumerateArray()).Single(e => e.GetProperty("submissionId").GetGuid() == w.Id);
        Assert.Equal(Decisions.ReworkFail, row.GetProperty("reworkOutcome").GetString());
        Assert.False(string.IsNullOrEmpty(row.GetProperty("outcomeByName").GetString()));

        // Correct Entry and approval follow their own path; an approved booking keeps its signature and result
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w.Id, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, w.Id, 1, Decisions.Approve)).Status);
        var s2 = await Sub(w.Id);
        Assert.Equal(SubmissionStatus.Approved, s2.GetProperty("status").GetString());
        Assert.Equal(3, s2.GetProperty("decisions").GetArrayLength());
        Assert.Equal(Decisions.ReworkFail, Assert.Single(Outcomes(s2)).GetProperty("decision").GetString());
    }

    [Fact]
    public async Task R59rev_after_month_end_only_the_HOD_changes_a_closed_month_and_never_signs_it_alone()
    {
        var D = new DateOnly(2034, 3, 28);
        await using var fl = await FloorAsync(D, "R59R8", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "2" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var posted = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, posted, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, posted, 1, Decisions.Approve)).Status);
        var wrong = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, wrong, 1, Decisions.Return, ReturnReasons.WrongDefect)).Status);

        // the lock point is the 3rd of April (1st + 2 days, plant production day): on the 2nd the month is still open
        fl.Clock.Now = new DateTimeOffset(2034, 4, 2, 9, 0, 0, TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.OK, (await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{wrong}/versions", new CorrectRequest(1, P("DIMENSION NG"), "defect")))).Status);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, wrong, 2, Decisions.Return, ReturnReasons.WrongDefect)).Status);

        // closed: a late booking, a correction, a rebook and a Section Incharge's amendment are all refused
        fl.Clock.Now = new DateTimeOffset(2034, 4, 3, 9, 0, 0, TimeSpan.Zero);
        var late = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        Assert.Equal((HttpStatusCode.Forbidden, "month_closed"), (late.Status, late.Code));
        Assert.StartsWith("March 2034 is closed (month-end).", Title(late));
        Assert.Equal("month_closed", (await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{wrong}/versions", new CorrectRequest(2, P("CHATTERING"), "defect")))).Code);
        Assert.Equal("month_closed", (await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{wrong}/rebook",
            new RebookRequest(Guid.NewGuid(), 2, "MC-LINE", D.AddDays(-1), "A", P("CHATTERING"), "day")))).Code);
        Assert.Equal("month_closed", (await Submit(fl.SupA, "MC-LINE", D, "A", RegisterKinds.Rejection, P("DIMENSION NG"), amends: posted, reason: "recount")).Code);

        // the HOD adjusts it with a reason (before/after, reason, month, actor and time are the amendment's own record) and cannot
        // approve that adjustment; another HOD signs it
        var adj = await Submit(fl.Pqm, "MC-LINE", D, "A", RegisterKinds.Rejection, P("DIMENSION NG"), amends: posted, reason: "month-end recount");
        Assert.True(adj.Status == HttpStatusCode.Created, adj.ToString());
        Assert.Equal("self_approval", (await Decide(fl.Pqm, adj.Id, 1, Decisions.Approve)).Code);
        var hod2 = await F.CreateUserAsync("PlantQualityManager", "GDC", "CNC");
        var hod2c = ClientFor(fl.App, await F.LoginAsync(hod2.Username, hod2.Password));
        Assert.Equal(HttpStatusCode.OK, (await Decide(hod2c, adj.Id, 1, Decisions.Approve)).Status);
        var a = (await Get(fl.Pqm, $"/api/register/submissions/{adj.Id}")).Body.GetProperty("submission");
        Assert.Equal((posted, "month-end recount", fl.PqmId), (a.GetProperty("amendsSubmissionId").GetGuid(), a.GetProperty("reason").GetString(), a.GetProperty("createdBy").GetInt32()));
    }

    [Fact]
    public async Task R59rev_a_dated_reciprocal_cover_lets_a_GDC_Section_Incharge_verify_the_Machine_Shop_on_its_days_only()
    {
        var D = new DateOnly(2034, 3, 12);
        await using var fl = await FloorAsync(D, "R59R9", levels: 2, plantPunch: true, extra: new Dictionary<string, string?>
        {
            ["Register:ReciprocalCover:0:ShopA"] = "GDC", ["Register:ReciprocalCover:0:ShopB"] = "CNC",
            ["Register:ReciprocalCover:0:From"] = $"{D.AddDays(1):yyyy-MM-dd}", ["Register:ReciprocalCover:0:To"] = $"{D.AddDays(1):yyyy-MM-dd}",
        });
        var gdcOnly = await F.CreateUserAsync("Supervisor", "GDC");
        var si = ClientFor(fl.App, await F.LoginAsync(gdcOnly.Username, gdcOnly.Password));
        var cnc = fl.Shops["CNC"].Id;
        RegisterPayload P() => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1);
        // the cover runs for the 13th only: an entry of the 12th stays with the Machine Shop's own verifiers
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var before = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P());
        fl.Clock.Now = fl.Clock.Now.AddDays(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D.AddDays(1), "A", fl.M1)).Status);
        var on = await Punch(fl.OpM, "MC-LINE", D.AddDays(1), "A", RegisterKinds.Rejection, P());
        D = D.AddDays(1);

        // the Machine Shop is offered, its entries of the cover's day are read, listed and counted; the day before is not
        var ctx = (await Get(si, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context");
        Assert.Contains(ctx.GetProperty("shops").EnumerateArray(), x => x.GetProperty("id").GetInt32() == cnc);
        Assert.Equal(HttpStatusCode.OK, (await Get(si, $"/api/register/submissions/{on}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(si, $"/api/register/submissions/{before}")).Status);
        var sum = (await Get(si, $"/api/register/review/summary?shopId={cnc}&from={D.AddDays(-1):yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body;
        var listed = sum.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("entries").EnumerateArray()).Select(e => e.GetProperty("submissionId").GetGuid()).ToList();
        Assert.Equal(new[] { on }, listed);

        // single and group decisions follow the same dated rule
        Assert.Equal(HttpStatusCode.NotFound, (await Decide(si, before, 1, Decisions.Verify)).Status);   // outside the cover it is not even visible
        var grp = await Read(await si.PostAsJsonAsync("/api/register/decisions/group", new GroupDecideRequest(Guid.NewGuid(), Decisions.Verify, [new GroupItem(on, 1), new GroupItem(before, 1)], null)));
        Assert.NotEqual(HttpStatusCode.OK, grp.Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(si, on, 1, Decisions.Verify)).Status);
    }

    [Fact]
    public async Task R59rev_the_shift_map_reports_old_shifts_as_S1_S2_with_an_Unresolved_bucket_and_the_totals_kept()
    {
        var D = new DateOnly(2034, 3, 14);
        await using var fl = await FloorAsync(D, "R59R10", levels: 2, plantPunch: true, extra: new Dictionary<string, string?>
            { ["Register:ShiftMap:A"] = "S1", ["Register:ShiftCutover"] = "2034-04-01" });
        foreach (var sh in new[] { "A", "B" })
        {
            Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, sh, fl.M1)).Status);
            for (var k = 0; k < (sh == "A" ? 2 : 3); k++)
                await Punch(fl.OpM, "MC-LINE", D, sh, RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1));
            await VerifyThenApproveAll(fl.SupA, fl.Pqm, fl.Cnc, D, sh);
        }
        var r = (await Get(fl.Mgmt, $"/api/register/reports/shift-map?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body;
        Assert.True(r.GetProperty("balanced").GetBoolean());
        var rep = r.GetProperty("byReported").EnumerateArray().ToDictionary(t => t.GetProperty("shift").GetString()!, t => t.GetProperty("wheels").GetInt32());
        Assert.Equal(2, rep["S1"]);
        Assert.Equal(3, rep["Unresolved"]);              // B has no agreed mapping: kept whole, never split
        var booked = r.GetProperty("byBooked").EnumerateArray().ToDictionary(t => t.GetProperty("shift").GetString()!, t => t.GetProperty("wheels").GetInt32());
        Assert.Equal((2, 3), (booked["A"], booked["B"]));
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(fl.OpM, $"/api/register/reports/shift-map?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Status);
    }
}
