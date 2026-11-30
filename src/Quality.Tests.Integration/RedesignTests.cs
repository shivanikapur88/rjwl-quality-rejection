using System.Net;
using System.Net.Http.Json;
using Quality.Core.Dtos;

namespace Quality.Tests.Integration;

/// <summary>Mobile redesign §4: the observation-mode list of entries that may be one rejection saved twice.</summary>
public sealed class RedesignTests(SqlFixture f) : SqlTest(f)
{
    [Fact]
    public async Task Possible_duplicates_lists_two_matching_entries_within_ten_minutes_only()
    {
        var shops = await F.ShopsAsync(); var gdc = shops["GDC"];
        var admin = F.Client(await F.AdminTokenAsync());
        var m = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(gdc.Id, "PD-1", "PD-1 name", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!.Id;
        var day = new DateOnly(2033, 3, 14);
        async Task Insert(int minutes, int inspector, int qty, bool reversed = false) =>
            await SqlFixture.Scalar<int>(F.GdcCs, $"""
                INSERT INTO qa.QualityRejectionEntries (SubmissionId, ShopId, ShopCode, InspectionStageId, StageCode, StageName, MachineId, MachineCode, MachineName,
                  RejectionPhenomenonId, PhenomenonNameSnapshot, Quantity, InspectorId, InspectorEmployeeCode, ServerCreatedAt, ProductionDate, ShiftCode, ReversedAt, ReversedByCorrectionId)
                VALUES (NEWID(), {gdc.Id}, 'GDC', 1, 'GDC_SHOP', 'GDC Shop', {m}, 'PD-1', 'n', 7101, 'Blow Hole', {qty}, {inspector}, 'E{inspector}',
                        DATEADD(minute, {minutes}, '{day:yyyy-MM-dd}T03:00:00'), '{day:yyyy-MM-dd}', 'A', {(reversed ? "SYSUTCDATETIME(), 1" : "NULL, NULL")}); SELECT 1
                """);
        await Insert(0, 42, 2);
        await Insert(7, 42, 2);                  // 7 minutes later, same everything: listed
        await Insert(30, 42, 2);                 // 23 minutes after that: not listed
        await Insert(31, 43, 2);                 // other inspector: not a match
        await Insert(32, 42, 3);                 // other quantity: not a match
        await Insert(34, 42, 2, reversed: true); // reversed: left out
        var (_, su, spw) = await F.CreateUserAsync("Supervisor", "GDC");
        var sup = F.Client(await F.LoginAsync(su, spw));
        var range = $"fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&shopId={gdc.Id}&machineId={m}";
        var r = (await sup.GetFromJsonAsync<PossibleDuplicatesDto>($"/api/reports/possible-duplicates?{range}"))!;
        var pair = Assert.Single(r.Items);
        Assert.Equal((420, 2, 42, 10), (pair.SecondsApart, pair.Second.Quantity, pair.Second.InspectorId, r.WindowMinutes));
        Assert.NotEqual(pair.First.SubmissionId, pair.Second.SubmissionId);
        Assert.Empty(r.UnavailableShops); Assert.Empty(r.TruncatedShops);

        var (_, iu, ipw) = await F.CreateUserAsync("QualityInspector", "GDC");   // inspectors cannot read it
        var insp = F.Client(await F.LoginAsync(iu, ipw));
        Assert.Equal(HttpStatusCode.Forbidden, (await insp.GetAsync($"/api/reports/possible-duplicates?{range}")).StatusCode);
    }

    [Fact]
    public async Task A_pair_across_the_production_day_change_is_listed_on_the_later_day()
    {
        var shops = await F.ShopsAsync(); var gdc = shops["GDC"];
        var admin = F.Client(await F.AdminTokenAsync());
        var m = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(gdc.Id, "PD-2", "PD-2 name", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!.Id;
        var day = new DateOnly(2033, 4, 20);
        // 05:59 belongs to the previous production day (shift C), 06:01 to this day (shift A): plant time = UTC + 05:30.
        async Task Insert(string utc, DateOnly pday, string shift) =>
            await SqlFixture.Scalar<int>(F.GdcCs, $"""
                INSERT INTO qa.QualityRejectionEntries (SubmissionId, ShopId, ShopCode, InspectionStageId, StageCode, StageName, MachineId, MachineCode, MachineName,
                  RejectionPhenomenonId, PhenomenonNameSnapshot, Quantity, InspectorId, InspectorEmployeeCode, ServerCreatedAt, ProductionDate, ShiftCode)
                VALUES (NEWID(), {gdc.Id}, 'GDC', 1, 'GDC_SHOP', 'GDC Shop', {m}, 'PD-2', 'n', 7102, 'Gas Block', 2, 42, 'E42', '{utc}', '{pday:yyyy-MM-dd}', '{shift}'); SELECT 1
                """);
        await Insert($"{day:yyyy-MM-dd}T00:29:00", day.AddDays(-1), "C");   // 05:59 plant time
        await Insert($"{day:yyyy-MM-dd}T00:31:00", day, "A");               // 06:01 plant time
        var (_, su, spw) = await F.CreateUserAsync("Supervisor", "GDC");
        var sup = F.Client(await F.LoginAsync(su, spw));
        async Task<PossibleDuplicatesDto> Report(DateOnly d, string? shift = null) =>
            (await sup.GetFromJsonAsync<PossibleDuplicatesDto>($"/api/reports/possible-duplicates?fromDate={d:yyyy-MM-dd}&toDate={d:yyyy-MM-dd}&shopId={gdc.Id}&machineId={m}" + (shift is null ? "" : "&shiftCode=" + shift)))!;
        Assert.Equal(120, Assert.Single((await Report(day)).Items).SecondsApart);          // listed on the later day ...
        Assert.Single((await Report(day, "A")).Items);                                     // ... and in the later shift
        Assert.Empty((await Report(day.AddDays(-1))).Items);                              // once, not on the earlier day too
    }
}
