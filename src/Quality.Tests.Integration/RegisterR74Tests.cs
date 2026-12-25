using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R74 part 2: each welding operation is its own booking (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    private static RegisterPayload Weld(string group, string point, int operations, int model, string where, string fault = "Weld fault 1") =>
        Matrix(group, point, "WELD", fault, operations, model, where);

    private static void WeldRefused(Res r, string code, int n)
    {
        Assert.False(r.Status is HttpStatusCode.OK or HttpStatusCode.Created, r.ToString());
        Assert.Equal(code, r.Code);
        Assert.Equal(n.ToString(System.Globalization.CultureInfo.InvariantCulture), r.Body.GetProperty("args").EnumerateArray().First().GetString());
    }

    private static JsonElement CurrentPayload(JsonElement s) =>
        s.GetProperty("versions").EnumerateArray().Single(v => v.GetProperty("versionNo").GetInt32() == s.GetProperty("currentVersion").GetInt32()).GetProperty("payload");

    private static async Task<List<JsonElement>> ReworkOnAsync(HttpClient reader, int shopId, DateOnly d) =>
        (await Get(reader, $"/api/register/submissions?shopId={shopId}&from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}")).Body.EnumerateArray()
            .Select(v => v.GetProperty("submission")).Where(s => s.GetProperty("kind").GetString() == RegisterKinds.Rework).ToList();

    /// <summary>
    /// R74: a new welding punch is one operation at every entry point that creates welding work: a new booking (matrix welding at
    /// a machining and a GDC booking point, RCM included, and the legacy "Welding" operation), a queued request from a tablet
    /// that still showed the number field (same app version, sent twice by its outbox), a correction, a rebook and an HOD amendment.
    /// Each is refused with <c>weld_one_operation</c> and the count sent; nothing is saved and nothing is changed to 1. The next weld is a
    /// distinct booking; the same save sent again after a lost answer is one booking. Other rework keeps its count.
    /// </summary>
    [Fact]
    public async Task R74_a_new_welding_punch_is_one_operation_at_every_entry_point()
    {
        var D = new DateOnly(2035, 2, 5);
        await using var fl = await FloorAsync(D, "R74W", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);

        // new bookings of two welds: matrix 3B, RCM (G12 at GDC), legacy Welding; then a tablet's queued request
        var ids = new List<Guid>();
        foreach (var (c, st, p) in new[] {
            (fl.OpM, "MC-LINE", Weld("G3B4", "3B", 2, fl.Model, Stages.Machining)),
            (fl.OpG, "GDC-CAST", Weld("G12", "1", 2, fl.Model, Stages.Gdc)),
            (fl.OpM, "REWORK", new RegisterPayload { ReworkStage = "PT", ReworkOperation = "Welding", Operations = 2 }) })
        {
            if (st == "REWORK")
            {
                fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
                Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "REWORK", D, "A")).Status);
            }
            var id = Guid.NewGuid(); ids.Add(id);
            WeldRefused(await Submit(c, st, D, "A", RegisterKinds.Rework, p, id: id), WeldRules.Code, 2);
        }
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var queued = Guid.NewGuid(); ids.Add(queued);
        // an R73 tablet's queued request (the same app version, its number field still showing 3), sent and sent again by its outbox
        foreach (var _ in Enumerable.Range(0, 2))
            WeldRefused(await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Weld("G3B4", "3B", 3, fl.Model, Stages.Machining), id: queued, app: RegisterApp.Current), WeldRules.Code, 3);
        foreach (var id in ids) Assert.Equal(HttpStatusCode.NotFound, (await Get(fl.OpM, $"/api/register/submissions/{id}")).Status);   // nothing saved
        Assert.Empty(await ReworkOnAsync(fl.Pqm, fl.Cnc, D));

        // other rework keeps its count
        var mach = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", 2, fl.Model, Stages.Machining));

        // one weld, then the next weld: two bookings; the first sent again after a lost answer stays one booking
        var firstId = Guid.NewGuid();
        var first = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Weld("G3B4", "3B", 1, fl.Model, Stages.Machining), id: firstId);
        Assert.True(first.Status == HttpStatusCode.Created, first.ToString());
        var again = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Weld("G3B4", "3B", 1, fl.Model, Stages.Machining), id: firstId);
        Assert.True(again.Status is HttpStatusCode.OK or HttpStatusCode.Created, again.ToString());
        Assert.Equal(firstId, again.Id);
        var second = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Weld("G3B4", "3B", 1, fl.Model, Stages.Machining));
        Assert.NotEqual(firstId, second);
        var welds = (await ReworkOnAsync(fl.Pqm, fl.Cnc, D)).Where(s => CurrentPayload(s).GetProperty("reworkOperation").GetString() == "WELD").ToList();
        Assert.Equal(2, welds.Count);
        Assert.All(welds, s => Assert.Equal(1, CurrentPayload(s).GetProperty("operations").GetInt32()));

        // a correction to two welds is refused; the booking stays at version 1 with one weld
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, firstId, 1, Decisions.Return, ReturnReasons.Other, "synthetic: check the defect")).Status);
        WeldRefused(await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{firstId}/versions",
            new CorrectRequest(1, Weld("G3B4", "3B", 2, fl.Model, Stages.Machining, "Weld fault 2"), "two welds"))), WeldRules.Code, 2);
        // machining corrected into two welds is new welding work: refused too
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, mach, 1, Decisions.Return, ReturnReasons.Other, "synthetic: it was welding")).Status);
        WeldRefused(await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{mach}/versions",
            new CorrectRequest(1, Weld("G3B4", "3B", 2, fl.Model, Stages.Machining), "welding"))), WeldRules.Code, 2);
        // a rebook that brings two welds is refused; nothing is booked under the new id
        var rebookId = Guid.NewGuid();
        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: shift B has begun
        WeldRefused(await Rebook(fl.OpM, firstId, 1, "MC-LINE", D, "B", Weld("G3B4", "3B", 2, fl.Model, Stages.Machining), rebookId, "rebook"), WeldRules.Code, 2);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(fl.OpM, $"/api/register/submissions/{rebookId}")).Status);
        // the corrections with one weld go through
        var ok = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{firstId}/versions",
            new CorrectRequest(1, Weld("G3B4", "3B", 1, fl.Model, Stages.Machining, "Weld fault 2"), "the defect")));
        Assert.True(ok.Status == HttpStatusCode.OK, ok.ToString());
        foreach (var id in new[] { firstId, second })
        {
            var s = (await Get(fl.Pqm, $"/api/register/submissions/{id}")).Body.GetProperty("submission");
            Assert.All(s.GetProperty("versions").EnumerateArray(), v => Assert.Equal(1, v.GetProperty("payload").GetProperty("operations").GetInt32()));
        }

        // an HOD amendment of an approved weld that says two welds is refused
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, second, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, second, 1, Decisions.Approve)).Status);
        var amendId = Guid.NewGuid();
        WeldRefused(await Submit(fl.Pqm, "MC-LINE", D, "A", RegisterKinds.Rework, Weld("G3B4", "3B", 2, fl.Model, Stages.Machining), id: amendId, amends: second, reason: "recount"), WeldRules.Code, 2);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(fl.Pqm, $"/api/register/submissions/{amendId}")).Status);
    }

    /// <summary>
    /// R74: a booking of several welds saved before the rule (here: with <c>Register:OneWeldPerBooking</c> off) is kept as booked, with no
    /// split. Once the rule is on, a correction keeps its count or brings it to 1; any other count is refused with
    /// <c>weld_aggregate_count</c>; once at 1 it is an ordinary one-weld booking. Its rework result binds to it as before.
    /// </summary>
    [Fact]
    public async Task R74_a_historical_booking_of_several_welds_keeps_its_count_or_becomes_one()
    {
        var D = new DateOnly(2035, 2, 6);
        await using var fl = await FloorAsync(D, "R74H", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:OneWeldPerBooking"] = "false" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var agg = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Weld("G3B4", "3B", 3, fl.Model, Stages.Machining));
        var agg2 = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Weld("G3B4", "3B", 2, fl.Model, Stages.Machining));

        // the same database, the rule on (the API default with two levels)
        var cfg = new Dictionary<string, string?> { ["Register:SyntheticData"] = "true", ["Register:Enabled"] = "true", ["Register:ApprovalLevels"] = "2",
            ["Register:OneWheelPerPunch"] = "true", ["Register:CavityRequired"] = "true", ["Register:LeakNoRetest"] = "true" };
        await using var on = F.CreateFactory(cfg).WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(fl.Clock); }));
        HttpClient On(HttpClient c)
        {
            var n = on.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            n.DefaultRequestHeaders.Authorization = c.DefaultRequestHeaders.Authorization;
            return n;
        }
        var (opM, supA, pqm) = (On(fl.OpM), On(fl.SupA), On(fl.Pqm));
        Task<Res> Correct(Guid id, int v, int n, string fault) =>
            Task.Run(async () => await Read(await opM.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(v, Weld("G3B4", "3B", n, fl.Model, Stages.Machining, fault), "synthetic"))));

        // kept as booked: three welds in one booking, shown as such
        var s0 = (await Get(pqm, $"/api/register/submissions/{agg}")).Body.GetProperty("submission");
        Assert.Equal(3, s0.GetProperty("versions").EnumerateArray().Single().GetProperty("payload").GetProperty("operations").GetInt32());

        // a correction keeping three goes through; to two is refused with the aggregate code; to one goes through
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(supA, agg, 1, Decisions.Return, ReturnReasons.Other, "synthetic: check the defect")).Status);
        var keep = await Correct(agg, 1, 3, "Weld fault 2");
        Assert.True(keep.Status == HttpStatusCode.OK, keep.ToString());
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(supA, agg, 2, Decisions.Return, ReturnReasons.WrongQuantity, "synthetic: one weld")).Status);
        WeldRefused(await Correct(agg, 2, 2, "Weld fault 2"), WeldRules.AggregateCode, 3);
        var one = await Correct(agg, 2, 1, "Weld fault 2");
        Assert.True(one.Status == HttpStatusCode.OK, one.ToString());
        // once one weld, back to two is new welding work
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(supA, agg, 3, Decisions.Return, ReturnReasons.Other, "synthetic")).Status);
        WeldRefused(await Correct(agg, 3, 2, "Weld fault 2"), WeldRules.Code, 2);
        var s = (await Get(pqm, $"/api/register/submissions/{agg}")).Body.GetProperty("submission");
        Assert.Equal([3, 3, 1], s.GetProperty("versions").EnumerateArray().OrderBy(v => v.GetProperty("versionNo").GetInt32())
            .Select(v => v.GetProperty("payload").GetProperty("operations").GetInt32()).ToArray());

        // the other aggregate is verified, approved and given its result as one booking of two welds
        Assert.Equal(HttpStatusCode.OK, (await Decide(supA, agg2, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(pqm, agg2, 1, Decisions.Approve)).Status);
        var pass = await Decide(supA, agg2, 1, Decisions.ReworkPass, "synthetic");
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());
        Assert.Equal(("ReworkPass", "booking", (Guid?)agg2, (int?)1), await ReviewedOutcomeAsync(pqm, D, agg2));
        var line = (await Get(pqm, $"/api/register/sheets/views?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body.GetProperty("rework").EnumerateArray()
            .Single(r => r.GetProperty("operation").GetString() == "WELD");
        Assert.Equal((2, 1), (line.GetProperty("operations").GetInt32(), line.GetProperty("bookings").GetInt32()));   // operations counted, beside bookings
    }

    /// <summary>
    /// R74 acceptance A (real API, synthetic): PT sends a wheel for welding; it is welded twice, each weld its own punch; the Section
    /// Incharge records FAIL on the first and PASS on the second; FI scraps the wheel on the next production day. Two booking ids
    /// with their own results, two rework operations, one FI rejected wheel on FI's date; the FI booking changes neither weld result
    /// and adds no second scrap. With <c>R74_EVIDENCE</c> set, the figures are written there as JSON (synthetic ids only).
    /// </summary>
    [Fact]
    public async Task R74_A_two_welds_FAIL_then_PASS_and_one_FI_scrap_on_the_next_day()
    {
        var D = new DateOnly(2035, 2, 12);
        var D2 = D.AddDays(1);
        await using var fl = await FloorAsync(D, "R74A", levels: 2, plantPunch: true);
        async Task<HttpClient> User(string role, string[] shops, string[]? stations = null)
        {
            var u = await F.CreateUserAsync(role, shops);
            if (stations is not null) Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{u.Id}/stations", stations)).StatusCode);
            return ClientFor(fl.App, await F.LoginAsync(u.Username, u.Password));
        }
        var opP = await User("QualityInspector", ["PRE"], ["PT-INSP"]);
        var opF = await User("QualityInspector", ["FINAL"], ["FI-INSP"]);
        var si = await User("Supervisor", ["PRE", "FINAL"]);
        int pre = fl.Shops["PRE"].Id, fin = fl.Shops["FINAL"].Id;

        // PT, day 1: two welds of the same wheel, two punches
        Assert.Equal(HttpStatusCode.OK, (await Start(opP, "PT-INSP", D, "A")).Status);
        var weld1 = await Punch(opP, "PT-INSP", D, "A", RegisterKinds.Rework, Weld("G3B4", "4", 1, fl.Model, Stages.PreTreatment));
        var weld2 = await Punch(opP, "PT-INSP", D, "A", RegisterKinds.Rework, Weld("G3B4", "4", 1, fl.Model, Stages.PreTreatment));
        Assert.NotEqual(weld1, weld2);
        var fail = await Decide(si, weld1, 1, Decisions.ReworkFail, "synthetic: first weld failed, welded again");
        Assert.True(fail.Status == HttpStatusCode.OK, fail.ToString());
        var pass = await Decide(si, weld2, 1, Decisions.ReworkPass, "synthetic: second weld passed");
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());
        foreach (var w in new[] { weld1, weld2 })
        {
            Assert.Equal(HttpStatusCode.OK, (await Decide(si, w, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, w, 1, Decisions.Approve)).Status);
        }
        var before = (await ReviewedOutcomeAsync(fl.Pqm, D, weld1), await ReviewedOutcomeAsync(fl.Pqm, D, weld2));
        Assert.Equal(("ReworkFail", "booking", (Guid?)weld1, (int?)1), before.Item1);
        Assert.Equal(("ReworkPass", "booking", (Guid?)weld2, (int?)1), before.Item2);

        // FI, the next production day: the wheel is scrapped, booked once at FI on FI's date
        fl.Clock.Now = fl.Clock.Now.AddDays(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(opF, "FI-INSP", D2, "A")).Status);
        var scrap = await Punch(opF, "FI-INSP", D2, "A", RegisterKinds.Rejection, new RegisterPayload { Category = RejectCategory.CRAM, DetectionStage = Stages.Final,
            SourceStage = Stages.Gdc, Quantity = 1, Defect = "C.I. RING CRACK", Remarks = "synthetic: scrapped after two welds", ModelId = fl.Model, DieId = fl.Die1,
            CastingDate = D.AddDays(-2), CastingShift = "B" });
        Assert.Equal(HttpStatusCode.OK, (await Decide(si, scrap, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, scrap, 1, Decisions.Approve)).Status);

        // the FI decision altered neither weld result, and the welds carry no scrap
        Assert.Equal(before, (await ReviewedOutcomeAsync(fl.Pqm, D, weld1), await ReviewedOutcomeAsync(fl.Pqm, D, weld2)));
        foreach (var w in new[] { weld1, weld2 })
        {
            var s = (await Get(fl.Pqm, $"/api/register/submissions/{w}")).Body.GetProperty("submission");
            Assert.Equal((SubmissionStatus.Approved, 1), (s.GetProperty("status").GetString(), s.GetProperty("currentVersion").GetInt32()));
            Assert.Equal(1, s.GetProperty("decisions").EnumerateArray().Count(d => d.GetProperty("decision").GetString() is Decisions.ReworkPass or Decisions.ReworkFail));
        }

        // register figures: morning report of each day
        var m1 = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("figures");
        var m2 = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D2:yyyy-MM-dd}")).Body.GetProperty("figures");
        int Fig(JsonElement f, string n) => f.GetProperty(n).GetInt32();
        Assert.Equal((2, 0, 0), (Fig(m1, "reworkOperationsApproved"), Fig(m1, "rcmOperationsApproved"), Fig(m1, "rejectedApproved")));
        Assert.Equal((0, 1), (Fig(m2, "reworkOperationsApproved"), Fig(m2, "rejectedApproved")));

        // stage sheets and rework report: the FI CRAM sheet has one wheel on FI's date and nothing on the PT day; rework 2 operations, 2 bookings
        JsonElement Views(DateOnly a, DateOnly b) => Get(fl.Pqm, $"/api/register/sheets/views?from={a:yyyy-MM-dd}&to={b:yyyy-MM-dd}").Result.Body;
        int FiTotal(JsonElement v) => v.GetProperty("views").EnumerateArray().Single(x => x.GetProperty("point").GetString() == "5").GetProperty("totalRow").GetProperty("total").GetProperty("qty").GetInt32();
        var day1 = Views(D, D); var day2 = Views(D2, D2); var both = Views(D, D2);
        Assert.Equal((0, 1, 1), (FiTotal(day1), FiTotal(day2), FiTotal(both)));
        var rw = both.GetProperty("rework").EnumerateArray().Where(r => r.GetProperty("operation").GetString() == "WELD").ToList();
        var weldLine = Assert.Single(rw);
        Assert.Equal(("4", 2, 2), (weldLine.GetProperty("bookingPoint").GetString(), weldLine.GetProperty("operations").GetInt32(), weldLine.GetProperty("bookings").GetInt32()));
        Assert.Empty(day2.GetProperty("rework").EnumerateArray());
        // DPR: the register's DPR measures for the two days (the bridge: printed sheet figure, register headline, DPR measure)
        var fiBridge = both.GetProperty("bridge").EnumerateArray().Single(b => b.GetProperty("measure").GetString() == "CRAM at FI");
        Assert.Equal((1, 1, 1), (fiBridge.GetProperty("printedQty").GetInt32(), fiBridge.GetProperty("headlineQty").GetInt32(), fiBridge.GetProperty("dprQty").GetInt32()));
        var rwBridge = both.GetProperty("bridge").EnumerateArray().Single(b => b.GetProperty("measure").GetString() == "Rework operations");
        Assert.Equal((2, 2), (rwBridge.GetProperty("printedQty").GetInt32(), rwBridge.GetProperty("headlineQty").GetInt32()));
        var bridge = both.GetProperty("bridge").EnumerateArray().Select(b => new
        {
            measure = b.GetProperty("measure").GetString(), printed = b.GetProperty("printedQty").GetInt32(), headline = b.GetProperty("headlineQty").GetInt32(),
            dprMeasure = b.GetProperty("dprMeasure").GetString(), dpr = b.GetProperty("dprQty").ValueKind == JsonValueKind.Number ? b.GetProperty("dprQty").GetInt32() : (int?)null,
        }).ToList();

        if (Environment.GetEnvironmentVariable("R74_EVIDENCE") is { Length: > 0 } path)
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
            {
                synthetic = true, ptDay = D, fiDay = D2,
                welds = new[] { new { id = weld1, result = before.Item1.Outcome, binding = before.Item1.Binding, boundId = before.Item1.Id, boundVersion = before.Item1.Version },
                                new { id = weld2, result = before.Item2.Outcome, binding = before.Item2.Binding, boundId = before.Item2.Id, boundVersion = before.Item2.Version } },
                fiScrap = scrap,
                morning = new { ptDay = new { reworkOperations = Fig(m1, "reworkOperationsApproved"), rcm = Fig(m1, "rcmOperationsApproved"), rejected = Fig(m1, "rejectedApproved") },
                                fiDay = new { reworkOperations = Fig(m2, "reworkOperationsApproved"), rejected = Fig(m2, "rejectedApproved") } },
                stageSheets = new { fiCramPtDay = FiTotal(day1), fiCramFiDay = FiTotal(day2), fiCramBothDays = FiTotal(both) },
                rework = new { point = weldLine.GetProperty("bookingPoint").GetString(), operation = "WELD", operations = weldLine.GetProperty("operations").GetInt32(),
                    bookings = weldLine.GetProperty("bookings").GetInt32(), dprColumn = weldLine.GetProperty("dpr").GetString() },
                bridge,
            }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
