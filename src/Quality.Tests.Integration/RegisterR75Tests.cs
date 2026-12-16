using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R75: Astra's review of R74 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    /// <summary>
    /// Astra R74 H1: an earlier booking of three welds (made before per-weld booking) is posted. Two amendments of it wait together: one
    /// corrects it to one weld, the other keeps three. The first is approved; the second is then refused at approval
    /// (<c>approval_weld_count</c>, 3 and 1), because it is checked again, under the chain's lock, against the booking IN FORCE. A new
    /// amendment of the original row asking for three is refused when it is made (<c>weld_one_operation</c>): the original row's three is no
    /// longer in force. The posted figures keep one operation. R74 judged an amendment against the row it named and did not check again
    /// at approval, so the latest approval put three operations back.
    /// </summary>
    [Fact]
    public async Task R75_H1_an_amendment_cannot_restore_a_superseded_several_weld_count()
    {
        var D = new DateOnly(2035, 3, 6);
        await using var fl = await FloorAsync(D, "R75H", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:OneWeldPerBooking"] = "false" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var agg = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Weld("G3B4", "3B", 3, fl.Model, Stages.Machining));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, agg, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, agg, 1, Decisions.Approve)).Status);

        // the same database, the rule on (the plant default with two levels)
        var cfg = new Dictionary<string, string?> { ["Register:SyntheticData"] = "true", ["Register:Enabled"] = "true", ["Register:ApprovalLevels"] = "2",
            ["Register:OneWheelPerPunch"] = "true", ["Register:CavityRequired"] = "true", ["Register:LeakNoRetest"] = "true" };
        await using var on = F.CreateFactory(cfg).WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(fl.Clock); }));
        HttpClient On(HttpClient c)
        {
            var n = on.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            n.DefaultRequestHeaders.Authorization = c.DefaultRequestHeaders.Authorization;
            return n;
        }
        var (supA, pqm) = (On(fl.SupA), On(fl.Pqm));
        Task<Res> Amend(int n, string why) => Submit(supA, "MC-LINE", D, "A", RegisterKinds.Rework, Weld("G3B4", "3B", n, fl.Model, Stages.Machining), amends: agg, reason: why);

        var toOne = await Amend(1, "synthetic: one weld was done");
        Assert.True(toOne.Status is HttpStatusCode.OK or HttpStatusCode.Created, toOne.ToString());
        var keepThree = await Amend(3, "synthetic: three welds after all");
        Assert.True(keepThree.Status is HttpStatusCode.OK or HttpStatusCode.Created, keepThree.ToString());   // three is still in force
        var (a1, a2) = (toOne.Id, keepThree.Id);

        Assert.Equal(HttpStatusCode.OK, (await Decide(pqm, a1, 1, Decisions.Approve)).Status);
        var refused = await Decide(pqm, a2, 1, Decisions.Approve);
        Assert.Equal(HttpStatusCode.Conflict, refused.Status);
        Assert.Equal("approval_weld_count", refused.Code);
        Assert.Equal(["3", "1"], Args(refused));
        Assert.Equal(SubmissionStatus.Submitted, (await SubmissionOf(pqm, a2)).GetProperty("status").GetString());
        Assert.Empty(DecisionsOf(await SubmissionOf(pqm, a2), Decisions.Approve));

        // a new amendment of the original row is judged against the booking in force (one weld), not the row's three
        WeldRefused(await Amend(3, "synthetic: restore three"), WeldRules.Code, 3);
        Assert.True((await Amend(1, "synthetic: one weld, other fault")).Status is HttpStatusCode.OK or HttpStatusCode.Created);

        var line = (await Get(pqm, $"/api/register/sheets/views?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body.GetProperty("rework").EnumerateArray()
            .Single(r => r.GetProperty("operation").GetString() == "WELD");
        Assert.Equal((1, 1), (line.GetProperty("operations").GetInt32(), line.GetProperty("bookings").GetInt32()));
    }

    /// <summary>
    /// Astra R74 H2: the rows count every booking of the range, and show each row's bookings page by page. With small pages for the test
    /// (SQL pages of 5, 3 bookings per row page): 12 bookings of one row, the second voided as a duplicate and the newest left pending.
    /// The row counts 11 (the voided one is no booking; the newest is counted), the answer is complete (not partial, 11 in range), and
    /// following the row's cursor gives the 11 bookings, oldest first, each once. A cursor that is not one is refused. Above
    /// <c>Register:ReviewRows:Max</c> the request is refused with the count (<c>range_too_large</c>), never answered with part of the range.
    /// R74 read the oldest 2,001 bookings, dropped the voided one afterwards and answered "complete" without the newest pending booking.
    /// </summary>
    [Fact]
    public async Task R75_H2_the_rows_count_every_booking_and_page_each_row_by_cursor()
    {
        var D = new DateOnly(2035, 3, 7);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "5", ["Register:ReviewRows:RowPage"] = "3", ["Register:ReviewRows:Max"] = "40" };
        await using var fl = await FloorAsync(D, "R75R", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P() => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", 1, fl.Model, Stages.Machining);
        var b = new List<Guid>();
        for (var k = 0; k < 12; k++) { b.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, P())); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, b[1], 1, Decisions.Void, "synthetic: punched twice", b[0])).Status);

        var day = $"shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var first = await Get(fl.SupA, $"/api/register/review/rows?{day}");
        Assert.True(first.Status == HttpStatusCode.OK, first.ToString());
        Assert.False(first.Body.GetProperty("partial").GetBoolean());
        Assert.Equal((11, 11), (first.Body.GetProperty("bookings").GetInt32(), first.Body.GetProperty("inRange").GetInt32()));
        var row = Assert.Single(first.Body.GetProperty("rows").EnumerateArray());
        Assert.Equal((11, 11, 0, 0, 0, 0), Counts(row));
        Assert.Equal(3, row.GetProperty("entries").GetArrayLength());
        Assert.True(row.GetProperty("more").GetBoolean());

        var key = row.GetProperty("key").GetString()!;
        var seen = row.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("submissionId").GetGuid()).ToList();
        var pages = 1;
        while (row.GetProperty("more").GetBoolean())
        {
            var next = await Get(fl.SupA, $"/api/register/review/rows?{day}&rowKey={Uri.EscapeDataString(key)}&after={Uri.EscapeDataString(row.GetProperty("nextAfter").GetString()!)}");
            Assert.True(next.Status == HttpStatusCode.OK, next.ToString());
            row = Assert.Single(next.Body.GetProperty("rows").EnumerateArray());
            Assert.Equal((11, 11, 0, 0, 0, 0), Counts(row));   // every page carries the row's full counts
            seen.AddRange(row.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("submissionId").GetGuid()));
            Assert.True(++pages <= 4);
        }
        Assert.Equal(4, pages);
        Assert.Equal(b.Where((_, i) => i != 1).ToList(), seen);   // oldest first, each once, the voided one left out, the newest included

        var bad = await Get(fl.SupA, $"/api/register/review/rows?{day}&rowKey={Uri.EscapeDataString(key)}&after=not-a-cursor");
        Assert.Equal(("cursor_invalid", HttpStatusCode.BadRequest), (bad.Code, bad.Status));

        // the same database with a lower limit: refused with the count, never part of the range
        var tight = new Dictionary<string, string?> { ["Register:SyntheticData"] = "true", ["Register:Enabled"] = "true", ["Register:ApprovalLevels"] = "2",
            ["Register:ReviewRows:ReadPage"] = "5", ["Register:ReviewRows:Max"] = "10" };
        await using var lim = F.CreateFactory(tight).WithWebHostBuilder(x => x.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(fl.Clock); }));
        var c = lim.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = fl.SupA.DefaultRequestHeaders.Authorization;
        var tooMany = await Get(c, $"/api/register/review/rows?{day}");
        Assert.Equal(("range_too_large", HttpStatusCode.BadRequest), (tooMany.Code, tooMany.Status));
        Assert.Equal(["11", "10"], Args(tooMany));
    }

    /// <summary>
    /// Astra R74 M2: two approved bookings of one row. The first was verified by a Section Incharge and approved by an HOD. The second was
    /// returned, corrected after month-end by an HOD (the HOD resolution route) and approved directly by another HOD. The row counts the
    /// first as Verified 1 = Approved 1 + awaiting 0, and the second apart (<c>approvedDirectHod</c> 1, its entry's route
    /// <c>hod_direct</c>), so Verified = Approved + awaiting approval holds. R74 showed Verified 1, Approved 2, and called the second a
    /// one-level approval.
    /// </summary>
    [Fact]
    public async Task R75_M2_a_direct_HOD_approval_is_counted_apart_by_its_recorded_route()
    {
        var D = new DateOnly(2035, 5, 29);
        await using var fl = await FloorAsync(D, "R75M", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "2" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P() => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "DIMENSION NG", model: fl.Model, die: fl.Die1);
        var verified = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P());
        var direct = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, verified, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, verified, 1, Decisions.Approve)).Status);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, direct, 1, Decisions.Return, ReturnReasons.WrongQuantity, "synthetic: count again")).Status);
        fl.Clock.Now = new DateTimeOffset(2035, 6, 5, 9, 0, 0, TimeSpan.Zero);   // May is closed
        var fix = await Read(await fl.Pqm.PostAsJsonAsync($"/api/register/submissions/{direct}/versions", new CorrectRequest(1, P() with { Remarks = "synthetic: counted again" }, "month-end: counted again")));
        Assert.True(fix.Status == HttpStatusCode.OK, fix.ToString());
        Assert.Equal(Awaiting.AnotherHod, fix.Body.GetProperty("awaiting").GetString());
        var hod2 = await F.CreateUserAsync("PlantQualityManager", "GDC", "CNC");
        var hod2c = ClientFor(fl.App, await F.LoginAsync(hod2.Username, hod2.Password));
        Assert.Equal(HttpStatusCode.OK, (await Decide(hod2c, direct, 2, Decisions.Approve)).Status);

        var row = await RowOf(fl.Pqm, fl.Cnc, D);
        Assert.Equal((2, 0, 1, 1, 0, 0), Counts(row));
        Assert.Equal((1, 0, 0), (row.GetProperty("approvedDirectHod").GetInt32(), row.GetProperty("approvedUnverified").GetInt32(), row.GetProperty("otherRoute").GetInt32()));
        var routes = row.GetProperty("entries").EnumerateArray().ToDictionary(e => e.GetProperty("submissionId").GetGuid(), e => e.GetProperty("approvalRoute").GetString());
        Assert.Equal(ApprovalRoutes.Verified, routes[verified]);
        Assert.Equal(ApprovalRoutes.HodDirect, routes[direct]);
        Assert.Equal(row.GetProperty("verified").GetInt32(), row.GetProperty("approved").GetInt32() + row.GetProperty("awaitingApproval").GetInt32());
    }

    /// <summary>
    /// The plant's literal example (Astra R74 acceptance note), real API, synthetic: 20 rejection bookings (MR, one wheel each) of one
    /// row. The Section Incharge returns one with its reason, leaves one unchecked, and verifies the other 18 in ONE confirmed group. The
    /// HOD approves 15 of them in one group. Each of the 18 holds exactly one verification, written by that group (its group number in the
    /// decision's note) at its own version; each of the 15 one approval; the returned and the unchecked booking none. The row reads
    /// Total 20, Verified 18 (Approved 15 + awaiting approval 3), Returned 1, Pending 1. With <c>R75_EVIDENCE</c> set, the per-member
    /// decision records are written there as JSON (synthetic ids only).
    /// </summary>
    [Fact]
    public async Task R75_plant_example_20_rejections_one_group_of_18_verified_then_15_approved()
    {
        var D = new DateOnly(2035, 3, 8);
        await using var fl = await FloorAsync(D, "R75P", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P() => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "DIMENSION NG", model: fl.Model, die: fl.Die1);
        var b = new List<Guid>();
        for (var k = 0; k < 20; k++) b.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P()));
        Assert.Equal((20, 20, 0, 0, 0, 0), Counts(await RowOf(fl.SupA, fl.Cnc, D)));

        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, b[18], 1, Decisions.Return, ReturnReasons.WrongDefect, "synthetic: another defect")).Status);
        var siGroup = Guid.NewGuid();
        var verify = await Group(fl.SupA, siGroup, Decisions.Verify, b.Take(18).Select(id => (id, 1)).ToArray());
        Assert.True(verify.Status == HttpStatusCode.OK, verify.ToString());
        Assert.Equal((20, 1, 18, 0, 18, 1), Counts(await RowOf(fl.SupA, fl.Cnc, D)));
        var hodGroup = Guid.NewGuid();
        var approve = await Group(fl.Pqm, hodGroup, Decisions.Approve, b.Take(15).Select(id => (id, 1)).ToArray());
        Assert.True(approve.Status == HttpStatusCode.OK, approve.ToString());
        var row = await RowOf(fl.Pqm, fl.Cnc, D);
        Assert.Equal((20, 1, 18, 15, 3, 1), Counts(row));
        Assert.Equal(Counts(row), Counts(await RowOf(fl.SupA, fl.Cnc, D)));

        var records = new List<object>();
        for (var i = 0; i < 20; i++)
        {
            var s = await SubmissionOf(fl.Pqm, b[i]);
            var v = DecisionsOf(s, Decisions.Verify); var a = DecisionsOf(s, Decisions.Approve);
            if (i < 18)
            {
                var one = Assert.Single(v);
                Assert.Equal(1, one.GetProperty("versionNo").GetInt32());
                Assert.StartsWith($"Group {siGroup:N} (", one.GetProperty("note").GetString());
            }
            else Assert.Empty(v);
            if (i < 15) Assert.StartsWith($"Group {hodGroup:N} (", Assert.Single(a).GetProperty("note").GetString());
            else Assert.Empty(a);
            records.Add(new { booking = i + 1, id = b[i], status = s.GetProperty("status").GetString(), verifications = v.Count, approvals = a.Count,
                verifiedInGroup = v.Count == 1 ? siGroup : (Guid?)null, approvedInGroup = a.Count == 1 ? hodGroup : (Guid?)null });
        }
        if (Environment.GetEnvironmentVariable("R75_EVIDENCE") is { Length: > 0 } path)
        {
            var c = Counts(row);
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
            {
                synthetic = true, day = D, kind = "Rejection (MR, one wheel per booking)", bookings = 20, verifyGroup = siGroup, verifyGroupMembers = 18,
                approveGroup = hodGroup, approveGroupMembers = 15,
                row = new { total = c.Total, pendingVerification = c.Pending, verified = c.Verified, approved = c.Approved, awaitingApproval = c.Awaiting, returned = c.Returned },
                members = records,
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    /// <summary>
    /// The plant example's workbook export (Astra R74 rehearsal note), real API, synthetic. The same 20 MR rejections: one returned, 18
    /// verified in one group, 15 approved in one group. While the day is not final (1 pending, 3 awaiting approval, 1 returned, the shift
    /// open) the DPR export leaves the day's row blank and names it as not final: no partial count of 15 reaches the workbook. Once every
    /// booking is decided (the 3 approved, the pending one verified and approved, the returned one corrected by its maker and approved),
    /// the machines' counts confirmed and the shift closed, the export counts all 20 rejections in the day's MR cell (one wheel each),
    /// and the day is listed in X-Register-Days. With <c>R75_EVIDENCE_WB</c> set, both readings are written there as JSON.
    /// </summary>
    [Fact]
    public async Task R75_plant_example_workbook_export_counts_the_day_only_when_final()
    {
        var D = new DateOnly(2035, 4, 10);
        await using var fl = await FloorAsync(D, "R75W", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P() => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "DIMENSION NG", model: fl.Model, die: fl.Die1);
        var b = new List<Guid>();
        for (var k = 0; k < 20; k++) b.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P()));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, b[18], 1, Decisions.Return, ReturnReasons.WrongDefect, "synthetic: another defect")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Group(fl.SupA, Guid.NewGuid(), Decisions.Verify, b.Take(18).Select(id => (id, 1)).ToArray())).Status);
        Assert.Equal(HttpStatusCode.OK, (await Group(fl.Pqm, Guid.NewGuid(), Decisions.Approve, b.Take(15).Select(id => (id, 1)).ToArray())).Status);
        Assert.Equal((20, 1, 18, 15, 3, 1), Counts(await RowOf(fl.Pqm, fl.Cnc, D)));
        var row = 40 + D.Day - 1;

        async Task<(double? Mr, string Days, IReadOnlyList<string> Notes)> Export()
        {
            var resp = await fl.Mgmt.GetAsync($"/api/register/export/dpr?month={D:yyyy-MM}");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var days = resp.Headers.TryGetValues("X-Register-Days", out var v) ? string.Join(",", v) : "";
            var book = Xlsx.Read(new MemoryStream(await resp.Content.ReadAsByteArrayAsync()));
            var notes = book.Sheet("Register export").Cells.Values.OfType<string>().Where(x => x.Contains(D.ToString("d MMM"))).ToList();
            return (book.Sheet(DprSheets.Trends)[row, 7] as double?, days, notes);
        }

        var open = await Export();
        Assert.Null(open.Mr);                                                      // not final: blank, never a partial 15
        Assert.DoesNotContain(D.ToString("yyyy-MM-dd"), open.Days);
        Assert.Contains(open.Notes, x => x.Contains("not final"));

        // every booking decided: the 3 awaiting approval, the pending one, the returned one corrected by its maker
        Assert.Equal(HttpStatusCode.OK, (await Group(fl.Pqm, Guid.NewGuid(), Decisions.Approve, b.Skip(15).Take(3).Select(id => (id, 1)).ToArray())).Status);
        var fix = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{b[18]}/versions", new CorrectRequest(1, P() with { Remarks = "synthetic: counted again" }, "synthetic: counted again")));
        Assert.True(fix.Status == HttpStatusCode.OK, fix.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Group(fl.SupA, Guid.NewGuid(), Decisions.Verify, (b[18], 2), (b[19], 1))).Status);
        Assert.Equal(HttpStatusCode.OK, (await Group(fl.Pqm, Guid.NewGuid(), Decisions.Approve, (b[18], 2), (b[19], 1))).Status);
        Assert.Equal((20, 0, 20, 20, 0, 0), Counts(await RowOf(fl.Pqm, fl.Cnc, D)));
        // the machines' counts confirmed (200 on the machine with 20 rejects, zero only on idle machines) and decided, the shift closed, the other shop-shifts not worked
        var h = await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Cnc}&productionDate={D:yyyy-MM-dd}&shiftCode=A");
        foreach (var m in h.Body.GetProperty("machines").EnumerateArray().Where(m => m.GetProperty("state").GetString() == MachineShiftState.CountMissing))
        {
            var machine = m.GetProperty("machineId").GetInt32();
            var count = machine == fl.M1 ? Prod(machine, 200, fl.Model) : Prod(machine, 0);
            await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Production, count);
        }
        foreach (var (status, who, decision) in new[] { ("Submitted", fl.SupA, Decisions.Verify), ("Verified", fl.Pqm, Decisions.Approve) })
            foreach (var v in (await Get(who, $"/api/register/submissions?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&shift=A&status={status}")).Body.EnumerateArray())
            {
                var sub = v.GetProperty("submission");
                var res = await Decide(who, sub.GetProperty("submissionId").GetGuid(), sub.GetProperty("currentVersion").GetInt32(), decision);
                Assert.True(res.Status == HttpStatusCode.OK, res.ToString());
            }
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpM, fl.Cnc, D, "A")).Status);
        var closed = await Close(fl.SupA, fl.Cnc, D, "A");
        Assert.True(closed.Status == HttpStatusCode.OK && closed.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, closed.ToString());
        foreach (var (shop, sh) in new[] { (fl.Gdc, "A"), (fl.Gdc, "B"), (fl.Gdc, "C"), (fl.Cnc, "B"), (fl.Cnc, "C") })
            Assert.Equal(HttpStatusCode.OK, (await Post(fl.SupA, "/api/register/shifts/not-worked", new { shopId = shop, productionDate = D, shiftCode = sh, note = "Synthetic: one shift only." })).Status);

        var final = await Export();
        Assert.Equal(20d, final.Mr);                                               // all 20, one wheel each
        Assert.Contains(D.ToString("yyyy-MM-dd"), final.Days);

        if (Environment.GetEnvironmentVariable("R75_EVIDENCE_WB") is { Length: > 0 } path)
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
            {
                synthetic = true, day = D, sheet = DprSheets.Trends, cell = $"row {row + 1}, MR",
                whileNotFinal = new { mr = open.Mr, listedInRegisterDays = open.Days.Contains(D.ToString("yyyy-MM-dd")), notes = open.Notes },
                whenFinal = new { mr = final.Mr, listedInRegisterDays = final.Days.Contains(D.ToString("yyyy-MM-dd")) },
            }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
