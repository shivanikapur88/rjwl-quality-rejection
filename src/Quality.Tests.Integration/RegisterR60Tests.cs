using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Quality.Core.Dtos;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R60 (Astra's review of R59 revised): one rework result per version under concurrency, the result after approval, the HOD's
/// month-end correction of a returned booking, the group record, the category kept by the legacy punch exception, the leak
/// no-retest rule under a wheel lock, the dated cover's end, and the S1/S2 cutover enforced. SYNTHETIC data only.
/// </summary>
public sealed partial class RegisterTests
{
    private static IEnumerable<JsonElement> OutcomesOf(JsonElement s) =>
        s.GetProperty("decisions").EnumerateArray().Where(d => d.GetProperty("decision").GetString() is Decisions.ReworkPass or Decisions.ReworkFail);

    [Fact]
    public async Task R60_PASS_and_FAIL_pressed_at_once_by_two_Section_Incharges_store_one_result()
    {
        var D = new DateOnly(2034, 5, 2);
        await using var fl = await FloorAsync(D, "R60A", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        for (var k = 0; k < 6; k++)
        {
            var w = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 1", 1, fl.Model, Stages.Machining));
            var results = await Task.WhenAll(Decide(fl.SupA, w, 1, Decisions.ReworkPass), Decide(fl.SupB, w, 1, Decisions.ReworkFail));
            // exactly one is recorded; the other person is told what was recorded (never a second, contradicting row)
            Assert.Equal(1, results.Count(r => r.Status == HttpStatusCode.OK));
            var loser = results.Single(r => r.Status != HttpStatusCode.OK);
            Assert.True(loser.Status == HttpStatusCode.Conflict && loser.Code is "outcome_recorded", loser.ToString());
            var s = (await Get(fl.Pqm, $"/api/register/submissions/{w}")).Body.GetProperty("submission");
            Assert.Single(OutcomesOf(s));
        }
        // the database itself refuses a second result for the same version (db/23), whatever the application does
        var dup = await Assert.ThrowsAsync<SqlException>(() => SqlFixture.Scalar<int>(F.MasterCs, """
            INSERT INTO qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt)
            SELECT TOP 1 SubmissionId, VersionNo, CASE Decision WHEN N'ReworkPass' THEN N'ReworkFail' ELSE N'ReworkPass' END, DecidedBy, SYSUTCDATETIME()
            FROM qa.RegisterDecisions WHERE Decision IN (N'ReworkPass', N'ReworkFail') ORDER BY DecidedAt DESC;
            SELECT 1
            """));
        Assert.Contains(dup.Number, new[] { 2601, 2627 });
    }

    [Fact]
    public async Task R60_the_Section_Incharge_records_the_first_result_after_the_HOD_approved_and_the_signature_is_kept()
    {
        var D = new DateOnly(2034, 5, 3);
        await using var fl = await FloorAsync(D, "R60B", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var w = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "MACHINING", "Machining fault 2", 2, fl.Model, Stages.Machining));
        var rej = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1));
        var day = $"from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        async Task<List<Guid>> Awaiting() => (await Get(fl.SupA, $"/api/register/submissions?shopId={fl.Cnc}&{day}&awaitingOutcome=true")).Body.EnumerateArray()
            .Select(v => v.GetProperty("submission").GetProperty("submissionId").GetGuid()).ToList();
        Assert.Equal(new[] { w }, await Awaiting());   // rework only, and only while it has no result

        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, w, 1, Decisions.Approve)).Status);
        Assert.Equal(new[] { w }, await Awaiting());   // approved and still waiting for its result: listed
        var signed = (await Get(fl.Pqm, $"/api/register/submissions/{w}")).Body.GetProperty("submission");

        var pass = await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "passed at FI");
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());
        var after = (await Get(fl.Pqm, $"/api/register/submissions/{w}")).Body.GetProperty("submission");
        Assert.Equal(SubmissionStatus.Approved, after.GetProperty("status").GetString());
        Assert.Equal(1, after.GetProperty("currentVersion").GetInt32());
        Assert.Equal(Decisions.ReworkPass, Assert.Single(OutcomesOf(after)).GetProperty("decision").GetString());
        // the approval and the booked operations are exactly as signed
        JsonElement Approval(JsonElement s) => s.GetProperty("decisions").EnumerateArray().Single(d => d.GetProperty("decision").GetString() == Decisions.Approve);
        Assert.Equal(Approval(signed).GetRawText(), Approval(after).GetRawText());
        Assert.Equal(2, after.GetProperty("versions").EnumerateArray().Single().GetProperty("payload").GetProperty("operations").GetInt32());
        Assert.Empty(await Awaiting());
        Assert.Equal("outcome_rework_only", (await Decide(fl.SupA, rej, 1, Decisions.ReworkPass)).Code);
    }

    [Fact]
    public async Task R60_after_month_end_the_HOD_corrects_a_returned_booking_with_a_reason_and_another_HOD_signs_it()
    {
        var D = new DateOnly(2034, 5, 29);
        await using var fl = await FloorAsync(D, "R60C", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "2" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var wrong = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, wrong, 1, Decisions.Return, ReturnReasons.WrongDefect)).Status);

        fl.Clock.Now = new DateTimeOffset(2034, 6, 5, 9, 0, 0, TimeSpan.Zero);   // June 3rd onwards: May is closed
        async Task<Res> Correct(HttpClient c, int v, string? note) => await Read(await c.PostAsJsonAsync($"/api/register/submissions/{wrong}/versions", new CorrectRequest(v, P("DIMENSION NG"), note)));
        Assert.Equal("month_closed", (await Correct(fl.OpM, 1, "defect")).Code);                 // the maker cannot any more
        Assert.Equal("not_owner", (await Correct(fl.SupA, 1, "defect")).Code);                    // nor the Section Incharge
        Assert.Equal("reason_required", (await Correct(fl.Pqm, 1, "  ")).Code);                   // the HOD gives the reason
        var fix = await Correct(fl.Pqm, 1, "month-end: wrong defect");
        Assert.True(fix.Status == HttpStatusCode.OK, fix.ToString());
        var s = (await Get(fl.Pqm, $"/api/register/submissions/{wrong}")).Body.GetProperty("submission");
        Assert.Equal((SubmissionStatus.Submitted, 2), (s.GetProperty("status").GetString(), s.GetProperty("currentVersion").GetInt32()));
        Assert.Equal(fl.PqmId, s.GetProperty("versions").EnumerateArray().Last().GetProperty("submittedBy").GetInt32());

        // no Section Incharge verifies it, the HOD who corrected it cannot sign it; another HOD approves it directly
        Assert.Equal("hod_resolution_needs_hod", (await Decide(fl.SupA, wrong, 2, Decisions.Verify)).Code);
        Assert.Equal("self_approval", (await Decide(fl.Pqm, wrong, 2, Decisions.Approve)).Code);
        var hod2 = await F.CreateUserAsync("PlantQualityManager", "GDC", "CNC");
        var hod2c = ClientFor(fl.App, await F.LoginAsync(hod2.Username, hod2.Password));
        var ok = await Decide(hod2c, wrong, 2, Decisions.Approve);
        Assert.True(ok.Status == HttpStatusCode.OK, ok.ToString());
        Assert.Equal(SubmissionStatus.Approved, (await Get(fl.Pqm, $"/api/register/submissions/{wrong}")).Body.GetProperty("submission").GetProperty("status").GetString());
    }

    /// <summary>An approved booking of an A/B/C shift is amended after that shift was switched off at the S1/S2 cutover: the
    /// amendment keeps its original's shift. A new booking under the switched-off shift is still refused.</summary>
    [Fact]
    public async Task R60_an_approved_booking_of_a_retired_shift_is_still_amended_under_its_own_shift()
    {
        var D = new DateOnly(2034, 5, 6);
        await using var fl = await FloorAsync(D, "R60D", levels: 2, plantPunch: true);
        fl.Clock.Now = fl.Clock.Now.AddHours(16);   // R128: shift C has begun
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "C", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var posted = await Punch(fl.OpM, "MC-LINE", D, "C", RegisterKinds.Rejection, P("CHATTERING"));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, posted, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, posted, 1, Decisions.Approve)).Status);
        // the register collection runs one test at a time; C is switched back on whatever happens
        await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.ShiftDefinitions SET IsActive = 0 WHERE ShiftCode = N'C'; SELECT 1");
        try
        {
            var adj = await Submit(fl.Pqm, "MC-LINE", D, "C", RegisterKinds.Rejection, P("DIMENSION NG"), amends: posted, reason: "recount after cutover");
            Assert.True(adj.Status == HttpStatusCode.Created, adj.ToString());
            Assert.Equal("C", adj.Body.GetProperty("submission").GetProperty("shiftCode").GetString());
            Assert.Equal("shift_unknown", (await Submit(fl.OpM, "MC-LINE", D, "C", RegisterKinds.Rejection, P("CHATTERING"))).Code);
        }
        finally { await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.ShiftDefinitions SET IsActive = 1 WHERE ShiftCode = N'C'; SELECT 1"); }
    }

    [Fact]
    public async Task R60_a_group_number_is_answered_from_its_record_only_for_the_same_signer_decision_note_and_entries()
    {
        var D = new DateOnly(2034, 5, 7);
        await using var fl = await FloorAsync(D, "R60E", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var ids = new List<Guid>();
        for (var k = 0; k < 3; k++) ids.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1)));
        var others = new List<Guid>();
        for (var k = 0; k < 2; k++) others.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die2)));
        async Task<Res> Group(HttpClient c, Guid g, string decision, IEnumerable<(Guid Id, int V)> items, string? note) =>
            await Read(await c.PostAsJsonAsync("/api/register/decisions/group", new GroupDecideRequest(g, decision, items.Select(x => new GroupItem(x.Id, x.V)).ToList(), note)));
        var g1 = Guid.NewGuid();
        var shown = ids.Select(x => (x, 1)).ToList();
        Assert.Equal(HttpStatusCode.OK, (await Group(fl.SupA, g1, Decisions.Verify, shown, "line 3")).Status);
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, $"SELECT COUNT(*) FROM qa.RegisterDecisionGroups WHERE GroupId = '{g1}' AND MemberCount = 3"));

        // the same press again: answered from the record
        Assert.True((await Group(fl.SupA, g1, Decisions.Verify, shown, " line 3 ")).Body.GetProperty("replayed").GetBoolean());
        // another note, another version, a disjoint set, another signer, another decision: refused, nothing decided, no entries shown
        foreach (var (who, decision, items, note) in new (HttpClient, string, IEnumerable<(Guid, int)>, string?)[]
        {
            (fl.SupA, Decisions.Verify, shown, "line 4"),
            (fl.SupA, Decisions.Verify, new[] { (ids[0], 2), (ids[1], 1), (ids[2], 1) }, "line 3"),
            (fl.SupA, Decisions.Verify, others.Select(x => (x, 1)), "line 3"),
            (fl.SupB, Decisions.Verify, shown, "line 3"),
            (fl.Pqm, Decisions.Approve, shown, "line 3"),
        })
        {
            var r = await Group(who, g1, decision, items, note);
            Assert.True((r.Status, r.Code) == (HttpStatusCode.Conflict, "group_id_reused"), r.ToString());
            Assert.False(r.Body.TryGetProperty("entries", out _));
        }
        foreach (var id in others) Assert.Equal(SubmissionStatus.Submitted, (await Get(fl.Pqm, $"/api/register/submissions/{id}")).Body.GetProperty("submission").GetProperty("status").GetString());

        // the signer who no longer reviews the shop is not shown the entries again
        // R61 (Astra R60 H1): but is told the group IS recorded (out of scope), with the frozen membership as the receipt
        await SqlFixture.Scalar<int>(F.MasterCs, $"DELETE qa.UserShops WHERE UserId = {fl.SupAId} AND ShopId = {fl.Cnc}; SELECT 1");
        var gone = await Group(fl.SupA, g1, Decisions.Verify, shown, "line 3");
        Assert.Equal(HttpStatusCode.OK, gone.Status);
        Assert.True(gone.Body.GetProperty("outOfScope").GetBoolean());
        Assert.True(gone.Body.GetProperty("replayed").GetBoolean());
        Assert.Equal(0, gone.Body.GetProperty("entries").GetArrayLength());
        Assert.Equal(DecisionGroup.MembersOf(shown.Select(x => new GroupItem(x.x, x.Item2))), gone.Body.GetProperty("members").GetString());
        Assert.Equal(g1, gone.Body.GetProperty("groupId").GetGuid());
    }

    [Fact]
    public async Task R60_correct_and_rebook_cannot_turn_setting_usage_into_a_several_wheel_MR_reject_without_a_cavity()
    {
        var D = new DateOnly(2034, 5, 8);
        await using var fl = await FloorAsync(D, "R60F", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var setting = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.Setting, "MC", "MC", 3, model: fl.Model));
        async Task<Res> Correct(int v, RegisterPayload p) => await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{setting}/versions", new CorrectRequest(v, p, "category")));
        var three = await Correct(1, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 3, "CHATTERING", model: fl.Model));
        Assert.Equal(HttpStatusCode.BadRequest, three.Status);
        Assert.Contains(PunchRules.OneWheel, Title(three));
        Assert.Contains(PunchRules.CavityNeeded, Title(await Correct(1, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model))));
        // the same category keeps its own exception: setting usage is recounted
        Assert.Equal(HttpStatusCode.OK, (await Correct(1, Rej(fl.M1, RejectCategory.Setting, "MC", "MC", 4, model: fl.Model))).Status);

        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, setting, 2, Decisions.Return, ReturnReasons.WrongDefect)).Status);
        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: shift B has begun
        var rebook = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{setting}/rebook",
            new RebookRequest(Guid.NewGuid(), 2, "MC-LINE", D, "B", Rej(fl.M1, RejectCategory.MR, "MC", "MC", 4, "CHATTERING", model: fl.Model), "shift")));
        Assert.Equal(HttpStatusCode.BadRequest, rebook.Status);
        Assert.Contains(PunchRules.OneWheel, Title(rebook));
    }

    [Fact]
    public async Task R60_two_leak_bookings_of_one_wheel_at_once_in_two_shifts_book_it_once()
    {
        var D = new DateOnly(2034, 5, 9);
        await using var fl = await FloorAsync(D, "R60G", levels: 2, plantPunch: true);
        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: 14:30 in the plant, both shifts have begun
        var op2 = await F.CreateUserAsync("QualityInspector", "CNC");
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{op2.Id}/stations", new[] { "LEAK" })).StatusCode);
        var op2c = ClientFor(fl.App, await F.LoginAsync(op2.Username, op2.Password));
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D, "A")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(op2c, "LEAK", D, "B")).Status);
        RegisterPayload Leak(string wheel, string result) => new() { MachineId = fl.M1, WheelId = wheel, CastingDate = D.AddDays(-1), LeakResult = result };
        var noMachine = await Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest,
            Leak("SYN-R60-NO-MACHINE", "Pass") with { MachineId = null });
        Assert.Equal("machine_required", noMachine.Code);
        for (var k = 0; k < 6; k++)
        {
            var wheel = $"SYN-R60-{k:D3}";
            var r = await Task.WhenAll(Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak(wheel, "Fail")), Submit(op2c, "LEAK", D, "B", RegisterKinds.LeakTest, Leak(wheel.ToLowerInvariant() + " ", "Fail")));
            Assert.Equal(1, r.Count(x => x.Status == HttpStatusCode.Created));
            var refused = r.Single(x => x.Status != HttpStatusCode.Created);
            Assert.True(refused.Code is "leak_retest", refused.ToString());
        }
    }

    [Fact]
    public async Task R60_the_shop_picker_drops_a_covered_shop_the_day_after_the_cover_ends()
    {
        var D = new DateOnly(2034, 5, 12);
        await using var fl = await FloorAsync(D, "R60H", levels: 2, plantPunch: true, extra: new Dictionary<string, string?>
        {
            ["Register:ReciprocalCover:0:ShopA"] = "GDC", ["Register:ReciprocalCover:0:ShopB"] = "CNC",
            ["Register:ReciprocalCover:0:From"] = $"{D.AddDays(-1):yyyy-MM-dd}", ["Register:ReciprocalCover:0:To"] = $"{D:yyyy-MM-dd}",
        });
        var gdcOnly = await F.CreateUserAsync("Supervisor", "GDC");
        var si = ClientFor(fl.App, await F.LoginAsync(gdcOnly.Username, gdcOnly.Password));
        async Task<bool> Offered(DateOnly day) => (await Get(si, $"/api/register/context?date={day:yyyy-MM-dd}")).Body.GetProperty("context").GetProperty("shops")
            .EnumerateArray().Any(x => x.GetProperty("id").GetInt32() == fl.Cnc);
        Assert.False(await Offered(D.AddDays(-2)));
        Assert.True(await Offered(D.AddDays(-1)));
        Assert.True(await Offered(D));
        Assert.False(await Offered(D.AddDays(1)));   // the day after expiry
    }

    [Fact]
    public async Task R60_readiness_reports_the_shift_calendar_not_ready_when_the_cutover_has_passed_without_S1_S2()
    {
        var D = new DateOnly(2034, 5, 13);
        await using var passed = await FloorAsync(D, "R60I", levels: 2, extra: new Dictionary<string, string?> { ["Register:ShiftCutover"] = "2034-05-01" });
        var r = await Get(passed.App.CreateClient(), "/api/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.Status);
        Assert.Equal("not_s1_s2", r.Body.GetProperty("components").GetProperty("shifts").GetString());
        Assert.Contains(r.Body.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("run db/21", StringComparison.Ordinal));
        await using var ahead = await FloorAsync(D, "R60J", levels: 2, extra: new Dictionary<string, string?> { ["Register:ShiftCutover"] = "2034-06-01" });
        Assert.Equal("ok", (await Get(ahead.App.CreateClient(), "/api/health/ready")).Body.GetProperty("components").GetProperty("shifts").GetString());
    }
}

/// <summary>R60: the db/21 template on a database of its own (Astra R59 M5; the suite's shift table is shared), and the old report's
/// setting rule from the plant rule date (Astra R59 M1).</summary>
public sealed class RegisterR60SqlTests(SqlFixture f) : SqlTest(f)
{
    [Fact]
    public async Task Db21_sets_S1_order_1_and_S2_order_2_checks_the_result_and_refuses_wrong_times()
    {
        var name = F.Prefix + "_S21";
        var cs = new SqlConnectionStringBuilder(SqlFixture.Server) { InitialCatalog = name }.ConnectionString;
        await using (var c = new SqlConnection(SqlFixture.Server)) { await c.OpenAsync(); await SqlFixture.Exec(c, $"CREATE DATABASE [{name}]"); }
        try
        {
            await SqlFixture.RunScripts(cs, "01_master_schema", "08_upgrade_master_review_fixes", "11_upgrade_master_shifts_corrections");
            async Task<string> Active() => string.Join(" ", (await SqlFixture.Rows(cs, "SELECT ShiftCode, CONVERT(char(5), StartTime, 108), SortOrder FROM qa.ShiftDefinitions WHERE IsActive = 1 ORDER BY SortOrder"))
                .Select(x => $"{x[0]}@{x[1]}#{x[2]}"));
            Assert.Equal("A@06:00#1 B@14:00#2 C@22:00#3", await Active());
            await SqlFixture.RunScripts(cs, "21_shifts_s1_s2_TEMPLATE");
            Assert.Equal("S1@06:00#1 S2@18:00#2", await Active());
            Assert.Equal(3, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM qa.ShiftDefinitions WHERE ShiftCode IN (N'A', N'B', N'C') AND IsActive = 0"));
            // a hand-edited order is put right on a rerun (idempotent)
            await SqlFixture.Scalar<int>(cs, "UPDATE qa.ShiftDefinitions SET SortOrder = 9 WHERE ShiftCode = N'S2'; UPDATE qa.ShiftDefinitions SET SortOrder = 7 WHERE ShiftCode = N'S1'; SELECT 1");
            await SqlFixture.RunScripts(cs, "21_shifts_s1_s2_TEMPLATE");
            Assert.Equal("S1@06:00#1 S2@18:00#2", await Active());

            // S2 before S1 is refused before anything changes
            var text = await File.ReadAllTextAsync(Path.Combine(SqlFixture.DbDir, "21_shifts_s1_s2_TEMPLATE.sql"));
            var bad = text.Replace("@S2 time(0) = '18:00'", "@S2 time(0) = '05:00'", StringComparison.Ordinal);
            Assert.NotEqual(text, bad);
            var ex = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await using var c = new SqlConnection(cs);
                await c.OpenAsync();
                foreach (var batch in System.Text.RegularExpressions.Regex.Split(bad, @"^\s*GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline).Where(b => b.Trim().Length > 0))
                    await SqlFixture.Exec(c, batch);
            });
            Assert.Equal(50210, ex.Number);
            Assert.Equal("S1@06:00#1 S2@18:00#2", await Active());
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var c = new SqlConnection(SqlFixture.Server);
            await c.OpenAsync();
            await SqlFixture.Exec(c, $"IF DB_ID('{name}') IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END");
        }
    }

    [Fact]
    public async Task Setting_usage_on_and_after_the_plant_rule_date_is_shown_apart_and_never_moved_into_CR()
    {
        var shops = await F.ShopsAsync(); var gdc = shops["GDC"]; var cnc = shops["CNC"];
        var admin = F.Client(await F.AdminTokenAsync());
        var tag = F.Prefix[^5..];
        async Task<int> Machine(ShopDto shop, string code) =>
            (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(shop.Id, code, code + " name", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!.Id;
        var g = await Machine(gdc, "UG-" + tag); var c = await Machine(cnc, "UC-" + tag);
        var setting = await SqlFixture.Scalar<int>(F.MasterCs, "SELECT TOP 1 Id FROM qa.RejectionPhenomena WHERE ReportClass = N'MachineSetting' ORDER BY Id");
        var day = new DateOnly(2026, 12, 7);   // the plant rule's first day (Reports:SettingNotRejectionFrom default)
        async Task Insert(string cs, ShopDto shop, string stage, int machine, string code, int phen, string phenName, int qty) =>
            await SqlFixture.Scalar<int>(cs, $"""
                INSERT INTO qa.QualityRejectionEntries (SubmissionId, ShopId, ShopCode, InspectionStageId, StageCode, StageName, MachineId, MachineCode, MachineName,
                  RejectionPhenomenonId, PhenomenonNameSnapshot, Quantity, InspectorId, InspectorEmployeeCode, ServerCreatedAt, ProductionDate, ShiftCode, ReversedAt, ReversedByCorrectionId)
                VALUES (NEWID(), {shop.Id}, '{shop.ShopCode}', 1, '{stage}', '{stage}', {machine}, '{code}', 'n', {phen}, '{phenName}', {qty}, 1, 'E', SYSUTCDATETIME(), '{day:yyyy-MM-dd}', 'A', NULL, NULL); SELECT 1
                """);
        await Insert(F.GdcCs, gdc, "GDC_SHOP", g, "UG-" + tag, 7001, "Cold Shot", 5);
        await Insert(F.CncCs, cnc, "CNC_SHOP", c, "UC-" + tag, setting, "SETTING", 3);
        await Insert(F.CncCs, cnc, "CNC_SHOP", c, "UC-" + tag, 7002, "Chattering", 2);

        var mine = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&machineId={c}"))!;
        var m = mine.Shops.Single(s => s.ShopCode == "CNC");
        Assert.Equal((2, 0), (m.Quantity, m.SettingMovedOut));              // MR 2; the 3 setting wheels are not moved anywhere
        Assert.DoesNotContain(mine.Shops, s => s.ShopCode == "GDC" && s.SettingMovedIn > 0);
        Assert.Null(mine.SettingTransfer);
        Assert.NotNull(mine.SettingUsage);
        Assert.Equal((3, 1, day), (mine.SettingUsage!.Quantity, mine.SettingUsage.Entries, mine.SettingUsage.From));
        Assert.Equal(2, mine.Total.Quantity);                               // the total agrees with the register: setting adds 0
        var cast = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&machineId={g}"))!;
        Assert.Equal(5, cast.Total.Quantity);                               // CR: the casting defects only
        // R82 (Fable check M4): a viewer who cannot see the machining shops gets no 30 Nov transfer note for a period on or after
        // the rule date (there is nothing to transfer); before R82 the hidden sources alone made a transfer with the old wording
        var (_, su, sp) = await F.CreateUserAsync("Supervisor", "GDC");
        var gdcView = (await F.Client(await F.LoginAsync(su, sp)).GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}"))!;
        Assert.Null(gdcView.SettingTransfer);
    }
}
