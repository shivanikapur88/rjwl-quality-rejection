using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Quality.Core.Dtos;
using Quality.Core.Entities;
using Quality.Core.Register;
using Quality.Core.Services;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R128: what the tablet and dashboard screens need from the server (D11, D15).</summary>
public sealed partial class RegisterTests
{
    /// <summary>D11: a production count file names shifts that were in use on their day. R127 took a retired code on any day, and those
    /// counts then stood beside no rejection of S1 or S2.</summary>
    [Fact]
    public async Task R128_D11_a_count_for_a_shift_not_in_use_on_its_day_is_refused()
    {
        if (SqlFixture.Server is null) return;
        var cut = new DateOnly(2034, 7, 1);
        ShiftDefinition Def(string code, int from, byte sort, bool active) => new() { ShiftCode = code, ShiftName = "Shift " + code, StartTime = new TimeOnly(from, 0), SortOrder = sort, IsActive = active };
        var calendar = new ShiftCalendar([Def("A", 6, 1, false), Def("B", 14, 2, false), Def("C", 22, 3, false), Def("S1", 6, 4, true), Def("S2", 18, 5, true)], R61Ist, null, cut);
        await using var app = F.CreateFactory(new Dictionary<string, string?>()).WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(new Clock(R61At(cut.AddDays(2), 12, 0)));
            s.RemoveAll<IShiftCalendarProvider>(); s.AddSingleton<IShiftCalendarProvider>(new R61FixedShifts(calendar));
        }));
        var admin = ClientFor(app, await F.AdminTokenAsync());
        var gdc = (await F.ShopsAsync())["GDC"];
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(gdc.Id, "R128-D11", "SYN press", true))).StatusCode);
        ProductionCountRow Row(DateOnly d, string shift) => new("GDC", "R128-D11", d, shift, 10);
        async Task<ProductionCountResult> Check(params ProductionCountRow[] rows) =>
            (await (await admin.PostAsJsonAsync("/api/admin/production-counts", new ProductionCountUpload(rows))).Content.ReadFromJsonAsync<ProductionCountResult>())!;
        var ok = await Check(Row(cut.AddDays(-1), "A"), Row(cut.AddDays(-1), "C"), Row(cut, "S1"), Row(cut.AddDays(1), "S2"));
        Assert.Empty(ok.Problems);
        var bad = await Check(Row(cut, "A"), Row(cut.AddDays(1), "C"), Row(cut.AddDays(-1), "S1"), Row(cut, "S2"));
        Assert.Equal([(1, "Shift 'A' was not in use on 2034-07-01."), (2, "Shift 'C' was not in use on 2034-07-02."), (3, "Shift 'S1' was not in use on 2034-06-30.")],
            bad.Problems.Select(p => (p.Row, p.Problem)));
    }

    /// <summary>D15: a machine whose count was entered but is not approved is said to wait for approval, never to have no count.</summary>
    [Fact]
    public async Task R128_D15_the_handover_tells_a_count_awaiting_approval_from_a_missing_one()
    {
        var d = new DateOnly(2036, 11, 18);
        await using var f = await FloorAsync(d, "R128T", 2);
        f.Clock.Now = R61At(d, 9, 30);
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpG, "GDC-CAST", d, "A", f.G1)).Status);
        async Task<(JsonElement View, JsonElement Row, string[] Said)> View()
        {
            var h = (await Get(f.OpG, $"/api/register/shifts/handover?shopId={f.Gdc}&productionDate={d:yyyy-MM-dd}&shiftCode=A")).Body;
            return (h, h.GetProperty("machines").EnumerateArray().Single(m => m.GetProperty("machineId").GetInt32() == f.G1), h.GetProperty("exceptions").EnumerateArray().Select(x => x.GetString()!).ToArray());
        }
        var (empty, _, _) = await View();
        int missing = empty.GetProperty("missingCounts").GetInt32();
        var id = await Punch(f.OpG, "GDC-CAST", d, "A", RegisterKinds.Production, Prod(f.G1, 40, f.Model, f.Die1) with { NoRejectsConfirmed = true });
        async Task Waits(string waits, int awaiting)
        {
            var (h, row, said) = await View();
            Assert.Equal(waits, row.GetProperty("countWaits").GetString());
            Assert.Equal(JsonValueKind.Null, row.GetProperty("produced").ValueKind);   // still not a posted fact
            Assert.Equal((missing - awaiting, awaiting), (h.GetProperty("missingCounts").GetInt32(), h.GetProperty("countsAwaitingApproval").GetInt32()));
            Assert.Equal(awaiting == 1, said.Contains("1 machine with a production count awaiting approval"));
        }
        await Waits("awaiting", 1);
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, id, 1, Decisions.Verify)).Status);
        await Waits("awaiting", 1);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(f.Pqm, id, 1, Decisions.Return, ReturnReasons.WrongDateShift, "SYN: count again")).Status);
        await Waits("returned", 0);
    }
}
