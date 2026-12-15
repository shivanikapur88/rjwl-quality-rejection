using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Quality.Core.Dtos;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R62: Astra's review of R61 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    private static async Task<Res> Group(HttpClient c, Guid id, string decision, params (Guid Id, int Version)[] items) =>
        await Read(await c.PostAsJsonAsync("/api/register/decisions/group", new GroupDecideRequest(id, decision, items.Select(i => new GroupItem(i.Id, i.Version)).ToList(), null)));
    private static async Task<Res> Settle(HttpClient c, Guid id) => await Read(await c.PostAsync($"/api/register/decisions/group/{id}/settle", null));
    private static List<string> Args(Res r) => r.Body.TryGetProperty("args", out var a) ? a.EnumerateArray().Select(x => x.GetString()!).ToList() : [];
    private static string StatusOf(JsonElement view) => view.GetProperty("submission").GetProperty("status").GetString()!;

    /// <summary>
    /// Astra R61 H1: a group refusal names the group number it answers, and the number is then closed, so a copy of the request still on
    /// its way can never be recorded after the refusal. A number the tablet still holds is settled for its signer: "not recorded" (then
    /// final) or the recorded group's receipt. The record is read before the role, so a signer who lost the reviewer role is answered
    /// from it, without the entries they may no longer read.
    /// </summary>
    [Fact]
    public async Task R62_H1_group_refusals_name_and_close_their_number_and_a_signer_who_lost_the_role_is_answered_from_the_record()
    {
        var D = new DateOnly(2034, 7, 6);
        await using var fl = await FloorAsync(D, "R62A", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var x = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        var y = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("DIMENSION NG"));
        var sup = await F.CreateUserAsync("Supervisor", "CNC");
        var sc = ClientFor(fl.App, await F.LoginAsync(sup.Username, sup.Password));

        // a refusal names its number and closes it: the same number with the right versions is not recorded later
        var a = Guid.NewGuid();
        var stale = await Group(sc, a, Decisions.Verify, (x, 2));
        Assert.Equal((HttpStatusCode.Conflict, "stale_version"), (stale.Status, stale.Code));
        Assert.Contains(RegisterService.GroupMarker(a), Args(stale));
        var late = await Group(sc, a, Decisions.Verify, (x, 1));
        Assert.Equal((HttpStatusCode.Conflict, "group_id_reused"), (late.Status, late.Code));
        Assert.Contains(RegisterService.GroupMarker(a), Args(late));
        Assert.Equal(SubmissionStatus.Submitted, StatusOf((await Get(fl.Pqm, $"/api/register/submissions/{x}")).Body));

        // settling a number nothing was recorded under closes it
        var b = Guid.NewGuid();
        var none = await Settle(sc, b);
        Assert.True(none.Status == HttpStatusCode.OK, none.ToString());
        Assert.Equal(GroupSettleResult.NotRecorded, none.Body.GetProperty("settled").GetString());
        Assert.Equal("group_id_reused", (await Group(sc, b, Decisions.Verify, (x, 1))).Code);

        // recorded, then the signer loses the reviewer role: the same group and a settle are answered from the record, without entries
        var c = Guid.NewGuid();
        var ok = await Group(sc, c, Decisions.Verify, (x, 1), (y, 1));
        Assert.True(ok.Status == HttpStatusCode.OK, ok.ToString());
        await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.Users SET RoleId = (SELECT Id FROM qa.Roles WHERE RoleName = N'QualityInspector') WHERE Id = @id; SELECT 1", ("@id", sup.Id));
        var sc2 = ClientFor(fl.App, await F.LoginAsync(sup.Username, sup.Password));
        var again = await Group(sc2, c, Decisions.Verify, (x, 1), (y, 1));
        Assert.True(again.Status == HttpStatusCode.OK, again.ToString());
        Assert.True(again.Body.GetProperty("replayed").GetBoolean());
        Assert.True(again.Body.GetProperty("outOfScope").GetBoolean());
        Assert.Equal(0, again.Body.GetProperty("entries").GetArrayLength());
        var settled = await Settle(sc2, c);
        Assert.True(settled.Status == HttpStatusCode.OK, settled.ToString());
        Assert.Equal((GroupSettleResult.Recorded, Decisions.Verify, true), (settled.Body.GetProperty("settled").GetString(), settled.Body.GetProperty("decision").GetString(), settled.Body.GetProperty("outOfScope").GetBoolean()));
        Assert.Equal(DecisionGroup.MembersOf([new GroupItem(x, 1), new GroupItem(y, 1)]), settled.Body.GetProperty("members").GetString());
        // another person cannot settle it; a new group without the role is refused, naming its number
        var other = await Settle(fl.SupB, c);
        Assert.Equal((HttpStatusCode.Conflict, "group_id_reused"), (other.Status, other.Code));
        Assert.Contains(RegisterService.GroupMarker(c), Args(other));
        var d = Guid.NewGuid();
        var noRole = await Group(sc2, d, Decisions.Verify, (x, 1));
        Assert.Equal((HttpStatusCode.Forbidden, "not_reviewer"), (noRole.Status, noRole.Code));
        Assert.Contains(RegisterService.GroupMarker(d), Args(noRole));
    }

    /// <summary>
    /// Astra R61 H4: an amendment or reversal is never a member of a group: the group is refused whole (nothing decided), and the
    /// amendment is approved on its own, through its own checks.
    /// </summary>
    [Fact]
    public async Task R62_H4_a_group_with_an_amendment_is_refused_whole_and_the_amendment_is_approved_on_its_own()
    {
        var D = new DateOnly(2034, 7, 7);
        await using var fl = await FloorAsync(D, "R62B", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var posted = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, posted, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, posted, 1, Decisions.Approve)).Status);
        var adj = await Submit(fl.SupA, "MC-LINE", D, "A", RegisterKinds.Rejection, P("DIMENSION NG"), amends: posted, reason: "wrong defect");
        Assert.True(adj.Status == HttpStatusCode.Created, adj.ToString());
        var plain = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("DIMENSION NG"));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, plain, 1, Decisions.Verify)).Status);

        var g = await Group(fl.Pqm, Guid.NewGuid(), Decisions.Approve, (plain, 1), (adj.Id, 1));
        Assert.Equal((HttpStatusCode.BadRequest, "group_amendment"), (g.Status, g.Code));
        Assert.Equal(SubmissionStatus.Verified, StatusOf((await Get(fl.Pqm, $"/api/register/submissions/{plain}")).Body));
        Assert.Equal(SubmissionStatus.Submitted, StatusOf((await Get(fl.Pqm, $"/api/register/submissions/{adj.Id}")).Body));
        var alone = await Group(fl.Pqm, Guid.NewGuid(), Decisions.Approve, (adj.Id, 1));
        Assert.Equal("group_amendment", alone.Code);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, adj.Id, 1, Decisions.Approve)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Group(fl.Pqm, Guid.NewGuid(), Decisions.Approve, (plain, 1))).Status);
    }

    /// <summary>
    /// Astra R61 H5: the month-end check runs after EVERY lock the write needs, at the instant the record is stamped with. A leak test,
    /// its correction and its rebook that pass the month check, then wait for the wheel's lock while the month closes, are refused
    /// (nothing stored), instead of being written with a time inside the closed month.
    /// </summary>
    [Fact]
    public async Task R62_H5_a_write_that_waits_for_the_wheel_lock_across_month_end_is_refused()
    {
        var D = new DateOnly(2034, 5, 29);
        await using var fl = await FloorAsync(D, "R62C", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "2" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D, "A")).Status);
        RegisterPayload Leak(string wheel, string result) => new() { MachineId = fl.M1, WheelId = wheel, CastingDate = D.AddDays(-1), LeakResult = result };
        var open = new DateTimeOffset(2034, 6, 2, 12, 0, 0, TimeSpan.Zero);
        var closed = new DateTimeOffset(2034, 6, 3, 12, 0, 0, TimeSpan.Zero);
        fl.Clock.Now = open;
        var fix = await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R62-H5A", "Pass"));
        var move = await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R62-H5B", "Pass"));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, fix, 1, Decisions.Return, ReturnReasons.Other, "wheel number")).Status);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, move, 1, Decisions.Return, ReturnReasons.WrongDateShift)).Status);
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        try
        {
            hook.BeforeWheelLock = () => { fl.Clock.Now = closed; return Task.CompletedTask; };
            var id = Guid.NewGuid();
            var punch = await Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R62-H5C", "Pass"), id: id);
            Assert.Equal((HttpStatusCode.Forbidden, "month_closed"), (punch.Status, punch.Code));
            Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", id)));

            fl.Clock.Now = open;
            var corr = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{fix}/versions", new CorrectRequest(1, Leak("SYN-R62-H5D", "Pass"), "wheel number")));
            Assert.Equal((HttpStatusCode.Forbidden, "month_closed"), (corr.Status, corr.Code));
            Assert.Equal(1, (await Get(fl.Pqm, $"/api/register/submissions/{fix}")).Body.GetProperty("submission").GetProperty("currentVersion").GetInt32());

            fl.Clock.Now = open;
            var rb = await Rebook(fl.OpM, move, 1, "LEAK", D, "B", Leak("SYN-R62-H5B", "Pass"), Guid.NewGuid(), "shift B");
            Assert.Equal((HttpStatusCode.Forbidden, "month_closed"), (rb.Status, rb.Code));
            Assert.Equal(SubmissionStatus.Returned, StatusOf((await Get(fl.Pqm, $"/api/register/submissions/{move}")).Body));
        }
        finally { hook.BeforeWheelLock = null; }
    }

    /// <summary>
    /// Astra R61 M2: from the usage rule date, machine-setting usage is selected by its BOOKING shop: a GDC-only view never shows CNC
    /// usage. The historical transfer (CNC setting rejections counted in CR) applies to rows before the rule date only. GDC alone, CNC
    /// alone and both, across the boundary.
    /// </summary>
    [Fact]
    public async Task R62_M2_usage_is_selected_by_its_booking_shop_and_the_CR_transfer_stops_at_the_rule_date()
    {
        var shops = await F.ShopsAsync(); var gdc = shops["GDC"]; var cnc = shops["CNC"];
        var admin = F.Client(await F.AdminTokenAsync());
        var tag = F.Prefix[^5..];
        var c = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(cnc.Id, "U7-" + tag, "U7 name", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!.Id;
        var setting = await SqlFixture.Scalar<int>(F.MasterCs, "SELECT TOP 1 Id FROM qa.RejectionPhenomena WHERE ReportClass = N'MachineSetting' ORDER BY Id");
        var before = new DateOnly(2026, 12, 5); var after = new DateOnly(2026, 12, 8);
        async Task Insert(DateOnly day, int qty) =>
            await SqlFixture.Scalar<int>(F.CncCs, $"""
                INSERT INTO qa.QualityRejectionEntries (SubmissionId, ShopId, ShopCode, InspectionStageId, StageCode, StageName, MachineId, MachineCode, MachineName,
                  RejectionPhenomenonId, PhenomenonNameSnapshot, Quantity, InspectorId, InspectorEmployeeCode, ServerCreatedAt, ProductionDate, ShiftCode, ReversedAt, ReversedByCorrectionId)
                VALUES (NEWID(), {cnc.Id}, 'CNC', 1, 'CNC_SHOP', 'CNC_SHOP', {c}, 'U7-{tag}', 'n', {setting}, 'SETTING', {qty}, 1, 'E',
                  SYSUTCDATETIME(), '{day:yyyy-MM-dd}', 'A', NULL, NULL); SELECT 1
                """);
        await Insert(before, 3);   // a CR rejection (transferred to the casting view)
        await Insert(after, 2);    // usage, booked in CNC
        await Insert(after, 1);
        var range = $"fromDate={before:yyyy-MM-dd}&toDate={after:yyyy-MM-dd}";

        // GDC alone: the pre-rule row is listed as a CR rejection; no CNC usage in its figure or its usage list
        var cast = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&shopId={gdc.Id}&limit=200"))!;
        Assert.Equal(new[] { before }, cast.Items.Where(i => i.MachineId == c).Select(i => i.ProductionDate!.Value));
        var castUsage = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&shopId={gdc.Id}&settingUsage=true&limit=200"))!;
        Assert.DoesNotContain(castUsage.Items, i => i.ShopCode == "CNC");
        var castTotals = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?{range}&shopId={gdc.Id}"))!;
        Assert.DoesNotContain("CNC", castTotals.SettingUsage?.Shops ?? []);
        var lateOnly = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={after:yyyy-MM-dd}&toDate={after:yyyy-MM-dd}&shopId={gdc.Id}"))!;
        Assert.DoesNotContain("CNC", lateOnly.SettingUsage?.Shops ?? []);

        // CNC alone and both shops (all): the usage booked in CNC, once
        var cncTotals = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?{range}&shopId={cnc.Id}&machineId={c}"))!;
        Assert.Equal((3, 2), (cncTotals.SettingUsage!.Quantity, cncTotals.SettingUsage.Entries));
        Assert.Equal(new[] { "CNC" }, cncTotals.SettingUsage.Shops);
        var cncUsage = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&shopId={cnc.Id}&machineId={c}&settingUsage=true&limit=10"))!;
        Assert.Equal(2, cncUsage.Items.Count);
        var both = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?{range}&machineId={c}"))!;
        Assert.Equal(3, both.SettingUsage!.Quantity);
        var bothUsage = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&machineId={c}&settingUsage=true&limit=10"))!;
        Assert.Equal(2, bothUsage.Items.Count);
    }

    /// <summary>
    /// Astra R61 M3: R, then A1 amends R, A2 amends A1, then a reversal of A2: the rework booking R is removed (as the posted figures
    /// read it), so it leaves the awaiting-result list and refuses a PASS/FAIL, through any number of amendments.
    /// </summary>
    [Fact]
    public async Task R62_M3_a_rework_reversed_through_two_amendments_no_longer_awaits_a_result()
    {
        var D = new DateOnly(2034, 7, 8);
        await using var fl = await FloorAsync(D, "R62D", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        async Task<List<Guid>> Awaiting() => (await Get(fl.SupA, $"/api/register/submissions?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&awaitingOutcome=true")).Body.EnumerateArray()
            .Select(v => v.GetProperty("submission").GetProperty("submissionId").GetGuid()).ToList();
        RegisterPayload W(string fault, int q) => Matrix("G3B4", "3B", "MACHINING", fault, q, fl.Model, Stages.Machining);
        var r = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W("Machining fault 1", 1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, r, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, r, 1, Decisions.Approve)).Status);
        var a1 = await Submit(fl.SupA, "MC-LINE", D, "A", RegisterKinds.Rework, W("Machining fault 1", 2), amends: r, reason: "recount");
        Assert.True(a1.Status == HttpStatusCode.Created, a1.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, a1.Id, 1, Decisions.Approve)).Status);
        var a2 = await Submit(fl.SupA, "MC-LINE", D, "A", RegisterKinds.Rework, W("Machining fault 1", 3), amends: a1.Id, reason: "recount again");
        Assert.True(a2.Status == HttpStatusCode.Created, a2.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, a2.Id, 1, Decisions.Approve)).Status);
        Assert.Contains(r, await Awaiting());
        var rev = await Submit(fl.SupA, "MC-LINE", D, "A", RegisterKinds.Rework, new RegisterPayload(), amends: a2.Id, reversal: true, reason: "never reworked");
        Assert.True(rev.Status == HttpStatusCode.Created, rev.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, rev.Id, 1, Decisions.Approve)).Status);
        Assert.DoesNotContain(r, await Awaiting());
        Assert.Equal("outcome_closed", (await Decide(fl.SupA, r, 1, Decisions.ReworkPass)).Code);
    }

    /// <summary>
    /// Astra R61 M4: a leak FAIL booked on the wrong wheel (A) and moved to wheel B by an approved amendment bars B, not A: A gets its
    /// first test. The original record stays as it was signed (audit).
    /// </summary>
    [Fact]
    public async Task R62_M4_a_leak_fail_moved_to_another_wheel_by_an_approved_amendment_bars_that_wheel_not_the_first()
    {
        var D = new DateOnly(2034, 7, 9);
        await using var fl = await FloorAsync(D, "R62E", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D, "A")).Status);
        RegisterPayload Leak(string wheel, string result) => new() { MachineId = fl.M1, WheelId = wheel, CastingDate = D.AddDays(-1), LeakResult = result };
        var wrong = await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R62-WA", "Fail"));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, wrong, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, wrong, 1, Decisions.Approve)).Status);
        Assert.Equal("leak_retest", (await Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R62-WA", "Pass"))).Code);
        var moved = await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R62-WB", "Fail"), amends: wrong, reason: "wrong wheel number");
        Assert.True(moved.Status == HttpStatusCode.Created, moved.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, moved.Id, 1, Decisions.Approve)).Status);
        var first = await Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R62-WA", "Pass"));
        Assert.True(first.Status == HttpStatusCode.Created, first.ToString());
        Assert.Equal("leak_retest", (await Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("syn-r62-wb", "Pass"))).Code);
        Assert.Equal("SYN-R62-WA", (await Get(fl.Pqm, $"/api/register/submissions/{wrong}")).Body.GetProperty("submission").GetProperty("current").GetProperty("wheelId").GetString());
    }

    /// <summary>
    /// Astra R61 M7: another HOD who returns a HOD's month-end correction gives the reason, which is stored with the note; the returned
    /// booking reads "Returned to the HODs" and awaits a HOD's correction (the maker cannot correct a closed month), and an HOD corrects it.
    /// </summary>
    [Fact]
    public async Task R62_M7_a_HOD_return_of_a_month_end_correction_stores_its_reason_and_waits_for_a_HOD()
    {
        var D = new DateOnly(2034, 5, 30);
        await using var fl = await FloorAsync(D, "R62F", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "2" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var wrong = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, wrong, 1, Decisions.Return, ReturnReasons.WrongDefect)).Status);
        fl.Clock.Now = new DateTimeOffset(2034, 6, 5, 9, 0, 0, TimeSpan.Zero);
        var fix = await Read(await fl.Pqm.PostAsJsonAsync($"/api/register/submissions/{wrong}/versions", new CorrectRequest(1, P("DIMENSION NG"), "month-end: wrong defect")));
        Assert.True(fix.Status == HttpStatusCode.OK, fix.ToString());
        var hod2 = await F.CreateUserAsync("PlantQualityManager", "GDC", "CNC");
        var hod2c = ClientFor(fl.App, await F.LoginAsync(hod2.Username, hod2.Password));
        Assert.Equal("reason_required", (await DecideWhy(hod2c, wrong, 2, Decisions.Return, null, "not this defect either")).Code);
        var back = await DecideWhy(hod2c, wrong, 2, Decisions.Return, ReturnReasons.WrongDefect, "not this defect");
        Assert.True(back.Status == HttpStatusCode.OK, back.ToString());
        Assert.Equal(ReturnReasons.WrongDefect, await SqlFixture.Scalar<string>(F.MasterCs, "SELECT TOP 1 ReasonCode FROM qa.RegisterDecisions WHERE SubmissionId = @id AND VersionNo = 2 AND Decision = N'Return'", ("@id", wrong)));
        Assert.Equal(Awaiting.HodCorrection, back.Body.GetProperty("awaiting").GetString());
        Assert.StartsWith("Returned to the HODs", back.Body.GetProperty("statusText").GetString());
        Assert.Equal("month_closed", (await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{wrong}/versions", new CorrectRequest(2, P("CHATTERING"), "fix")))).Code);   // not the maker
        var again = await Read(await fl.Pqm.PostAsJsonAsync($"/api/register/submissions/{wrong}/versions", new CorrectRequest(2, P("CHATTERING"), "defect after all")));
        Assert.True(again.Status == HttpStatusCode.OK, again.ToString());
        Assert.Equal(Awaiting.AnotherHod, again.Body.GetProperty("awaiting").GetString());
    }
}
