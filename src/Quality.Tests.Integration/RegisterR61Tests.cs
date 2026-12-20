using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Quality.Core.Dtos;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R61: Astra's review of R60 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    /// <summary>
    /// Astra R60 M6: the drill-down list applies the machine-setting usage rule (7 Dec 2026) BEFORE its limit, so usage can never fill
    /// the page and hide a genuine rejection, and usage has its own list that matches the dashboard figure. The range crosses the rule
    /// date, with machine and phenomenon filters.
    /// </summary>
    [Fact]
    public async Task R61_M6_drill_down_leaves_setting_usage_out_before_the_limit_and_lists_it_on_its_own()
    {
        var shops = await F.ShopsAsync(); var gdc = shops["GDC"]; var cnc = shops["CNC"];
        var admin = F.Client(await F.AdminTokenAsync());
        var tag = F.Prefix[^5..];
        var c = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(cnc.Id, "U6-" + tag, "U6 name", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!.Id;
        var setting = await SqlFixture.Scalar<int>(F.MasterCs, "SELECT TOP 1 Id FROM qa.RejectionPhenomena WHERE ReportClass = N'MachineSetting' ORDER BY Id");
        var before = new DateOnly(2026, 12, 6); var rule = new DateOnly(2026, 12, 7);
        async Task Insert(DateOnly day, int phen, string name, int qty, int minutesAgo) =>
            await SqlFixture.Scalar<int>(F.CncCs, $"""
                INSERT INTO qa.QualityRejectionEntries (SubmissionId, ShopId, ShopCode, InspectionStageId, StageCode, StageName, MachineId, MachineCode, MachineName,
                  RejectionPhenomenonId, PhenomenonNameSnapshot, Quantity, InspectorId, InspectorEmployeeCode, ServerCreatedAt, ProductionDate, ShiftCode, ReversedAt, ReversedByCorrectionId)
                VALUES (NEWID(), {cnc.Id}, 'CNC', 1, 'CNC_SHOP', 'CNC_SHOP', {c}, 'U6-{tag}', 'n', {phen}, '{name}', {qty}, 1, 'E',
                  DATEADD(MINUTE, -{minutesAgo}, SYSUTCDATETIME()), '{day:yyyy-MM-dd}', 'A', NULL, NULL); SELECT 1
                """);
        await Insert(before, setting, "SETTING", 4, 240);   // before the rule: a rejection (counted in CR)
        await Insert(rule, 7002, "Chattering", 2, 180);     // a genuine rejection, older than the usage rows
        await Insert(rule, setting, "SETTING", 1, 120);     // usage (newest three rows)
        await Insert(rule, setting, "SETTING", 1, 60);
        await Insert(rule, setting, "SETTING", 1, 30);
        var range = $"fromDate={before:yyyy-MM-dd}&toDate={rule:yyyy-MM-dd}";

        // Limit 1: the newest REJECTION, not the newest usage row (before R61 a usage row filled the page).
        var one = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&machineId={c}&limit=1"))!;
        Assert.Equal(("Chattering", rule, true), (one.Items.Single().PhenomenonName, one.Items.Single().ProductionDate, one.HasMore));
        var all = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&machineId={c}&limit=5"))!;
        Assert.Equal(new[] { (rule, 7002), (before, setting) }, all.Items.Select(i => (i.ProductionDate!.Value, i.PhenomenonId)));
        Assert.False(all.HasMore);
        var totals = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?{range}&machineId={c}"))!;
        Assert.Equal((6, 2), (totals.Total.Quantity, totals.Total.Entries));               // the list explains every reject of the headline
        Assert.Equal((3, 3, rule), (totals.SettingUsage!.Quantity, totals.SettingUsage.Entries, totals.SettingUsage.From));

        // The usage view: the same filters, only usage, limited after the rule (limit 1 reports more).
        var usage = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&machineId={c}&settingUsage=true&limit=5"))!;
        Assert.Equal(3, usage.Items.Count);
        Assert.All(usage.Items, i => Assert.Equal((rule, setting), (i.ProductionDate!.Value, i.PhenomenonId)));
        Assert.Equal(usage.Items.Sum(i => i.Quantity), totals.SettingUsage.Quantity);     // the list matches the figure
        var usageOne = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&machineId={c}&settingUsage=true&limit=1"))!;
        Assert.True(usageOne.HasMore);

        // Phenomenon filter (setting) with the machine: before the rule it is a rejection; from it, usage only.
        var ph = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&machineId={c}&phenomenonId={setting}&limit=5"))!;
        Assert.Equal(before, ph.Items.Single().ProductionDate);
        var phu = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&machineId={c}&phenomenonId={setting}&settingUsage=true&limit=5"))!;
        Assert.Equal(3, phu.Items.Count);
        var other = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&machineId={c}&phenomenonId=7002&settingUsage=true&limit=5"))!;
        Assert.Empty(other.Items);                                                           // a non-setting phenomenon has no usage

        // The casting view (setting rows booked in CNC come in as sources): before the rule listed as a CR rejection, from it never.
        var cast = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&shopId={gdc.Id}&limit=200"))!;
        var mine = cast.Items.Where(i => i.MachineId == c).ToList();
        Assert.Equal(new[] { before }, mine.Select(i => i.ProductionDate!.Value));
        var castUsage = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?{range}&shopId={gdc.Id}&settingUsage=true&limit=200"))!;
        Assert.Equal(0, castUsage.Items.Count(i => i.MachineId == c));   // R62 (Astra R61 M2): usage is listed by its booking shop (CNC), never in a GDC-only view

        // A range entirely before the rule has no usage list at all.
        var early = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?fromDate={before:yyyy-MM-dd}&toDate={before:yyyy-MM-dd}&machineId={c}&settingUsage=true"))!;
        Assert.Empty(early.Items);
    }

    /// <summary>
    /// Astra R60 H3 + H4: a month-end correction by the HOD waits for ANOTHER HOD. It is in that HOD's queue (Approve and Return), never
    /// in a verification group, and the handover counts it apart. The route is recorded on the version when it is made, so a later
    /// role change of the HOD who corrected it does not turn it into an ordinary booking a Section Incharge verifies.
    /// </summary>
    [Fact]
    public async Task R61_H3_H4_a_month_end_HOD_correction_waits_for_another_HOD_in_their_queue_whatever_roles_change_later()
    {
        // R81 (Astra R80, isolation): this test reads exact handover totals of its shop and shift, so it has a month-end day of its own
        // (27 July 2034, used by no other test). On 29 May 2034 it shared the day with R60, R61_H6 and R62.
        var D = new DateOnly(2034, 7, 27);
        await using var fl = await FloorAsync(D, "R61A", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "2" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var wrong = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        var plain = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("DIMENSION NG"));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, wrong, 1, Decisions.Return, ReturnReasons.WrongDefect)).Status);
        fl.Clock.Now = new DateTimeOffset(2034, 8, 5, 9, 0, 0, TimeSpan.Zero);   // July is closed
        var fix = await Read(await fl.Pqm.PostAsJsonAsync($"/api/register/submissions/{wrong}/versions", new CorrectRequest(1, P("DIMENSION NG"), "month-end: wrong defect")));
        Assert.True(fix.Status == HttpStatusCode.OK, fix.ToString());
        Assert.Equal(Awaiting.AnotherHod, fix.Body.GetProperty("awaiting").GetString());
        // H4: recorded on the version when it was made
        Assert.Equal(VersionRoutes.HodResolution, await SqlFixture.Scalar<string>(F.MasterCs, "SELECT Route FROM qa.RegisterVersions WHERE SubmissionId = @id AND VersionNo = 2", ("@id", wrong)));
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterVersions WHERE SubmissionId = @id AND Route IS NOT NULL", ("@id", plain)));

        var day = $"shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        async Task<List<Guid>> Ids(HttpClient c, string q) => (await Get(c, $"/api/register/submissions?{day}&{q}")).Body.EnumerateArray()
            .Select(v => v.GetProperty("submission").GetProperty("submissionId").GetGuid()).ToList();
        var hod2 = await F.CreateUserAsync("PlantQualityManager", "GDC", "CNC");
        var hod2c = ClientFor(fl.App, await F.LoginAsync(hod2.Username, hod2.Password));
        Assert.Equal(new[] { wrong }, await Ids(hod2c, "status=Submitted&hodRoute=true"));           // HOD B's queue
        var others = await Ids(hod2c, "status=Submitted&hodRoute=false");                             // other tests may share the day
        Assert.Contains(plain, others);
        Assert.DoesNotContain(wrong, others);
        // never in a verification group of the Section Incharge
        var summary = (await Get(fl.SupA, $"/api/register/review/summary?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&status=Submitted")).Body;
        var listed = summary.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("entries").EnumerateArray()).Select(e => e.GetProperty("submissionId").GetGuid()).ToList();
        Assert.Contains(plain, listed);
        Assert.DoesNotContain(wrong, listed);
        // the handover counts it apart from the verifier's work
        var h = (await Get(fl.Pqm, $"/api/register/shifts/handover?shopId={fl.Cnc}&productionDate={D:yyyy-MM-dd}&shiftCode=A")).Body;
        Assert.Equal((1, 1), (h.GetProperty("awaitingAnotherHod").GetInt32(), h.GetProperty("awaitingVerification").GetInt32()));
        Assert.Contains(h.GetProperty("exceptions").EnumerateArray(), x => x.GetString()!.Contains("awaiting another HOD"));

        // H4: the HOD who corrected it becomes a Section Incharge; the booking still needs another HOD
        await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.Users SET RoleId = (SELECT Id FROM qa.Roles WHERE RoleName = N'Supervisor') WHERE Id = @id; SELECT 1", ("@id", fl.PqmId));
        Assert.Equal("hod_resolution_needs_hod", (await Decide(fl.SupA, wrong, 2, Decisions.Verify)).Code);
        Assert.Equal("hod_resolution_no_verify", (await Decide(hod2c, wrong, 2, Decisions.Verify)).Code);
        Assert.Equal(new[] { wrong }, await Ids(hod2c, "status=Submitted&hodRoute=true"));
        var ok = await Decide(hod2c, wrong, 2, Decisions.Approve);
        Assert.True(ok.Status == HttpStatusCode.OK, ok.ToString());
        Assert.Empty(await Ids(hod2c, "status=Submitted&hodRoute=true"));
    }

    /// <summary>
    /// Astra R60 H5: an amendment that moves a leak result to ANOTHER wheel meets the no-retest rule for that wheel, when it is made
    /// and again when it becomes effective (approval), under the wheel's lock. Keeping the wheel stays a plain correction.
    /// </summary>
    [Fact]
    public async Task R61_H5_a_leak_amendment_to_another_wheel_is_checked_for_that_wheel_when_made_and_when_approved()
    {
        var D = new DateOnly(2034, 5, 12);
        await using var fl = await FloorAsync(D, "R61B", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D, "A")).Status);
        RegisterPayload Leak(string wheel, string result) => new() { MachineId = fl.M1, WheelId = wheel, CastingDate = D.AddDays(-1), LeakResult = result };
        async Task<Guid> Posted(string wheel, string result)
        {
            var id = await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak(wheel, result));
            var v = await Decide(fl.SupA, id, 1, Decisions.Verify); Assert.True(v.Status == HttpStatusCode.OK, v.ToString());
            var a = await Decide(fl.Pqm, id, 1, Decisions.Approve); Assert.True(a.Status == HttpStatusCode.OK, a.ToString());
            return id;
        }
        var w1 = await Posted("SYN-R61-W1", "Pass");
        await Posted("SYN-R61-W2", "Fail");
        // to a wheel that already failed: refused when made
        Assert.Equal("leak_retest", (await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("syn-r61-w2 ", "Pass"), amends: w1, reason: "wrong wheel number")).Code);
        // the same wheel: a correction of that record, allowed
        var same = await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R61-W1", "Fail"), amends: w1, reason: "result misread");
        Assert.True(same.Status == HttpStatusCode.Created, same.ToString());
        var voided = await DecideWhy(fl.Pqm, same.Id, 1, Decisions.Return, ReturnReasons.Other, "keep the original");
        Assert.True(voided.Status == HttpStatusCode.OK, voided.ToString());
        // to a clean wheel: made; the wheel then fails a test of its own before the approval, so the approval is refused
        var moved = await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R61-W3", "Pass"), amends: w1, reason: "wrong wheel number");
        Assert.True(moved.Status == HttpStatusCode.Created, moved.ToString());
        await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R61-W3", "Fail"));
        var late = await Decide(fl.Pqm, moved.Id, 1, Decisions.Approve);
        Assert.Equal((HttpStatusCode.BadRequest, "leak_retest"), (late.Status, late.Code));
        Assert.Equal(SubmissionStatus.Submitted, (await Get(fl.Pqm, $"/api/register/submissions/{moved.Id}")).Body.GetProperty("submission").GetProperty("status").GetString());
        // a move to a wheel that stays clean is approved
        var ok = await Submit(fl.SupA, "LEAK", D, "A", RegisterKinds.LeakTest, Leak("SYN-R61-W4", "Pass"), amends: w1, reason: "wrong wheel number");
        Assert.True(ok.Status == HttpStatusCode.Created, ok.ToString());
        var approved = await Decide(fl.Pqm, ok.Id, 1, Decisions.Approve);
        Assert.True(approved.Status == HttpStatusCode.OK, approved.ToString());
    }

    /// <summary>
    /// Astra R60 H6: the month-end lock is checked again inside the write, so a correction or rebook that passed its checks just before
    /// the lock and reaches the write after it is refused; a rebook already committed before the lock is still answered as stored.
    /// The synthetic clock crosses the boundary between the check and the write.
    /// </summary>
    [Fact]
    public async Task R61_H6_a_correction_or_rebook_crossing_the_month_end_lock_is_refused_and_a_committed_rebook_is_replayed()
    {
        var D = new DateOnly(2034, 5, 29);
        await using var fl = await FloorAsync(D, "R61C", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "2" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        async Task<Guid> Returned(string reason)
        {
            var id = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
            Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, id, 1, Decisions.Return, reason)).Status);
            return id;
        }
        var a = await Returned(ReturnReasons.WrongDefect);
        var b = await Returned(ReturnReasons.WrongDateShift);
        var c = await Returned(ReturnReasons.WrongDateShift);
        var open = new DateTimeOffset(2034, 6, 2, 12, 0, 0, TimeSpan.Zero);     // the last open day
        var closed = new DateTimeOffset(2034, 6, 3, 12, 0, 0, TimeSpan.Zero);   // May closed
        fl.Clock.Now = open;
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        try
        {
            hook.CorrectBeforeLock = () => { fl.Clock.Now = closed; return Task.CompletedTask; };
            var fix = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{a}/versions", new CorrectRequest(1, P("DIMENSION NG"), "defect")));
            Assert.Equal((HttpStatusCode.Forbidden, "month_closed"), (fix.Status, fix.Code));
            Assert.Equal(1, (await Get(fl.Pqm, $"/api/register/submissions/{a}")).Body.GetProperty("submission").GetProperty("currentVersion").GetInt32());
            hook.CorrectBeforeLock = null;

            fl.Clock.Now = open;
            hook.RebookBeforeLock = () => { fl.Clock.Now = closed; return Task.CompletedTask; };
            var rb = await Rebook(fl.OpM, b, 1, "MC-LINE", D, "B", P("CHATTERING"), Guid.NewGuid(), "moved to B");
            Assert.Equal((HttpStatusCode.Forbidden, "month_closed"), (rb.Status, rb.Code));

            // the tablet's retry of a rebook stored before the lock is answered with the stored entry, also after the lock
            fl.Clock.Now = open;
            var newId = Guid.NewGuid(); Res? inner = null; var raced = false;
            hook.RebookBeforeLock = async () =>
            {
                if (raced) return; raced = true;
                inner = await Rebook(fl.OpM, c, 1, "MC-LINE", D, "B", P("CHATTERING"), newId, "moved to B");
                fl.Clock.Now = closed;
            };
            var outer = await Rebook(fl.OpM, c, 1, "MC-LINE", D, "B", P("CHATTERING"), newId, "moved to B");
            Assert.Equal((HttpStatusCode.OK, newId), (inner!.Status, inner.Id));
            Assert.True(outer.Status == HttpStatusCode.OK, outer.ToString());
            Assert.Equal(newId, outer.Id);
        }
        finally { hook.CorrectBeforeLock = null; hook.RebookBeforeLock = null; }
    }

    /// <summary>
    /// Astra R60 M1: one eligibility rule for a rework result, in the awaiting list and in the write: an amendment row and a reversal
    /// row never take a result, and a rework booking reversed by an approved reversal leaves the list and refuses a result.
    /// </summary>
    [Fact]
    public async Task R61_M1_reversed_and_amendment_rows_are_neither_listed_for_nor_given_a_rework_result()
    {
        var D = new DateOnly(2034, 5, 13);
        await using var fl = await FloorAsync(D, "R61D", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var day = $"from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        async Task<List<Guid>> Awaiting() => (await Get(fl.SupA, $"/api/register/submissions?shopId={fl.Cnc}&{day}&awaitingOutcome=true")).Body.EnumerateArray()
            .Select(v => v.GetProperty("submission").GetProperty("submissionId").GetGuid()).ToList();
        async Task<Guid> Approved(string fault)
        {
            var w = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "MACHINING", fault, 1, fl.Model, Stages.Machining));
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, w, 1, Decisions.Approve)).Status);
            return w;
        }
        var kept = await Approved("Machining fault 1");
        var amended = await Approved("Machining fault 2");
        var reversed = await Approved("Machining fault 3");
        var adj = await Submit(fl.SupA, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "MACHINING", "Machining fault 2", 2, fl.Model, Stages.Machining), amends: amended, reason: "recount");
        Assert.True(adj.Status == HttpStatusCode.Created, adj.ToString());
        var rev = await Submit(fl.SupA, "MC-LINE", D, "A", RegisterKinds.Rework, new RegisterPayload(), amends: reversed, reversal: true, reason: "double count");
        Assert.True(rev.Status == HttpStatusCode.Created, rev.ToString());
        var list = await Awaiting();
        Assert.DoesNotContain(adj.Id, list);
        Assert.DoesNotContain(rev.Id, list);
        Assert.Contains(reversed, list);                 // the reversal is not yet approved
        Assert.Equal("outcome_rework_only", (await Decide(fl.SupA, adj.Id, 1, Decisions.ReworkPass)).Code);
        Assert.Equal("outcome_rework_only", (await Decide(fl.SupA, rev.Id, 1, Decisions.ReworkPass)).Code);

        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, rev.Id, 1, Decisions.Approve)).Status);
        list = await Awaiting();
        Assert.DoesNotContain(reversed, list);
        Assert.Contains(kept, list);
        Assert.Equal("outcome_closed", (await Decide(fl.SupA, reversed, 1, Decisions.ReworkPass)).Code);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, kept, 1, Decisions.ReworkPass)).Status);
    }

    /// <summary>
    /// Astra R60 M8: a group number used on decisions recorded before db/23 (named in their note) is reserved by db/24 and refused for
    /// a new group; the reserved list is append-only; db/24 runs again safely.
    /// </summary>
    [Fact]
    public async Task R61_M8_a_group_number_used_before_db23_is_reserved_and_refused()
    {
        var D = new DateOnly(2034, 5, 14);
        await using var fl = await FloorAsync(D, "R61E", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var x = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1));
        static bool Completed(List<string> m) => m.Any(x => x.Contains("completed. Run 15", StringComparison.Ordinal)) && !m.Any(x => x.Contains("did NOT complete", StringComparison.Ordinal));
        var old = Guid.NewGuid();
        // an R59 group verification as it was stored before db/23: the group number is only in the decision's note
        await SqlFixture.Scalar<int>(F.MasterCs, """
            INSERT INTO qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt, Note)
            VALUES (@s, 1, N'Verify', @by, SYSUTCDATETIME(), N'Group ' + @g + N' (3 entries)');
            UPDATE qa.RegisterSubmissions SET Status = N'Verified' WHERE SubmissionId = @s; SELECT 1
            """, ("@s", x), ("@by", fl.SupAId), ("@g", old.ToString("N")));
        Assert.True(Completed(await SqlFixture.RunScriptMessages(F.MasterCs, "24_upgrade_master_register_r61")));
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterReservedGroupIds WHERE GroupId = @g", ("@g", old)));
        Assert.True(Completed(await SqlFixture.RunScriptMessages(F.MasterCs, "24_upgrade_master_register_r61")));   // again: no duplicate
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterReservedGroupIds WHERE GroupId = @g", ("@g", old)));

        var y = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "DIMENSION NG", model: fl.Model, die: fl.Die1));
        var reused = await Read(await fl.SupA.PostAsJsonAsync("/api/register/decisions/group", new GroupDecideRequest(old, Decisions.Verify, [new GroupItem(y, 1)], null)));
        // R64 (Astra R63 H2): the number carries this signer's own earlier decision, which is not this group: reconcile, nothing decided
        Assert.Equal((HttpStatusCode.Conflict, "group_reconcile"), (reused.Status, reused.Code));
        Assert.Equal(SubmissionStatus.Submitted, (await Get(fl.Pqm, $"/api/register/submissions/{y}")).Body.GetProperty("submission").GetProperty("status").GetString());
        // another signer under the same reserved number is refused as reused
        var other = await Read(await fl.SupB.PostAsJsonAsync("/api/register/decisions/group", new GroupDecideRequest(old, Decisions.Verify, [new GroupItem(y, 1)], null)));
        Assert.Equal((HttpStatusCode.Conflict, "group_id_reused"), (other.Status, other.Code));
        Assert.Equal(SubmissionStatus.Submitted, (await Get(fl.Pqm, $"/api/register/submissions/{y}")).Body.GetProperty("submission").GetProperty("status").GetString());
        var del = await Assert.ThrowsAsync<SqlException>(() => SqlFixture.Scalar<int>(F.MasterCs, "DELETE FROM qa.RegisterReservedGroupIds WHERE GroupId = @g; SELECT 1", ("@g", old)));
        Assert.Equal(51908, del.Number);
    }
}
