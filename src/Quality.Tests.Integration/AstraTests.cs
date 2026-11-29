using System.Net;
using System.Net.Http.Json;
using Quality.Core.Dtos;

namespace Quality.Tests.Integration;

/// <summary>Astra (Codex) review: the submission lookup the app uses to settle a lost answer; clean shifts in the rate and the
/// day/shift breakdown; completeness of the production counts (expected machine-shifts, explicit zeros).</summary>
public sealed class AstraTests(SqlFixture f) : SqlTest(f)
{
    [Fact]
    public async Task A_save_can_be_looked_up_by_its_submission_id_by_its_inspector_only()
    {
        var shops = await F.ShopsAsync(); var gdc = shops["GDC"];
        var (_, u1, p1) = await F.CreateUserAsync("QualityInspector", "GDC");
        var (_, u2, p2) = await F.CreateUserAsync("QualityInspector", "GDC");
        var insp = F.Client(await F.LoginAsync(u1, p1)); var other = F.Client(await F.LoginAsync(u2, p2));
        var stage = (await insp.GetFromJsonAsync<List<StageDto>>($"/api/shops/{gdc.Id}/stages"))!.Single();
        var phen = (await insp.GetFromJsonAsync<List<PhenomenonDto>>($"/api/shops/{gdc.Id}/stages/{stage.Id}/phenomena"))!.First();
        var machine = (await insp.GetFromJsonAsync<List<MachineDto>>($"/api/shops/{gdc.Id}/stages/{stage.Id}/machines"))!.First();
        var id = Guid.NewGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await insp.GetAsync($"/api/rejection-entries/{gdc.Id}/by-submission/{id}")).StatusCode);   // not saved yet
        (await insp.PostAsJsonAsync("/api/rejection-entries", new CreateEntryRequest(id, gdc.Id, stage.Id, machine.Id, phen.Id, 2, null))).EnsureSuccessStatusCode();
        var found = await insp.GetFromJsonAsync<EntryDto>($"/api/rejection-entries/{gdc.Id}/by-submission/{id}");
        Assert.Equal(id, found!.SubmissionId);
        Assert.Equal(2, found.Quantity);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/rejection-entries/{gdc.Id}/by-submission/{id}")).StatusCode);   // not another inspector's
        Assert.Equal(HttpStatusCode.Forbidden, (await insp.GetAsync($"/api/rejection-entries/{shops["CNC"].Id}/by-submission/{id}")).StatusCode);   // a shop not assigned to them
    }

    [Fact]
    public async Task Clean_shifts_count_in_the_rate_and_breakdown_and_count_completeness_is_reported()
    {
        var shops = await F.ShopsAsync(); var gdc = shops["GDC"];
        var admin = F.Client(await F.AdminTokenAsync());
        var code = "AST-" + F.Prefix[^5..];
        var m = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(gdc.Id, code, "astra", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!;
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-40);
        // Shift A: 100 produced, nothing rejected (clean). Shift B: 100 produced, 2 rejected. Shift C: no count yet.
        Assert.True((await (await admin.PostAsJsonAsync("/api/admin/production-counts", new ProductionCountUpload(new[]
            { new ProductionCountRow("GDC", code, day, "A", 100), new ProductionCountRow("GDC", code, day, "B", 100) }, DryRun: false)))
            .Content.ReadFromJsonAsync<ProductionCountResult>())!.Applied);
        await SqlFixture.Scalar<int>(F.GdcCs, $"""
            INSERT INTO qa.QualityRejectionEntries (SubmissionId, ShopId, ShopCode, InspectionStageId, StageCode, StageName, MachineId, MachineCode, MachineName,
              RejectionPhenomenonId, PhenomenonNameSnapshot, Quantity, InspectorId, InspectorEmployeeCode, ServerCreatedAt, ProductionDate, ShiftCode)
            VALUES (NEWID(), {gdc.Id}, 'GDC', 1, 'GDC_SHOP', 'GDC Shop', {m.Id}, '{code}', 'astra', 1, 'Cold Shot', 2, 1, 'E', SYSUTCDATETIME(), '{day:yyyy-MM-dd}', 'B'); SELECT 1
            """);
        async Task<ReportDto> Report(string? shift = null) => (await admin.GetFromJsonAsync<ReportDto>(
            $"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&machineId={m.Id}" + (shift is null ? "" : $"&shiftCode={shift}")))!;

        var all = await Report();
        Assert.Equal(200, all.Total.Rate!.Produced);
        Assert.Equal(0.01m, all.Total.Rate.Rate);
        Assert.Equal(1m, all.Total.Rate.Coverage);
        Assert.Equal(200, all.ByDayShift.Sum(d => d.Produced ?? 0));   // the clean shift A is in the breakdown (was 100)
        Assert.Contains(all.ByDayShift, d => d.ShiftCode == "A" && d.Quantity == 0 && d.Produced == 100);
        Assert.Equal((2, 3), (all.Total.Rate.CountSlots, all.Total.Rate.ExpectedSlots));   // shift C has no count yet

        var clean = await Report("A");
        Assert.Equal(0m, clean.Total.Rate!.Rate);
        Assert.Null(clean.Total.Rate.Coverage);   // nothing rejected: not "counts missing"
        Assert.Equal((1, 1), (clean.Total.Rate.CountSlots, clean.Total.Rate.ExpectedSlots));

        // Shift C counted as an explicit 0 with a rejection on it: complete counts, and the uncovered part is named.
        Assert.True((await (await admin.PostAsJsonAsync("/api/admin/production-counts", new ProductionCountUpload(new[]
            { new ProductionCountRow("GDC", code, day, "C", 0) }, DryRun: false))).Content.ReadFromJsonAsync<ProductionCountResult>())!.Applied);
        await SqlFixture.Scalar<int>(F.GdcCs, $"""
            INSERT INTO qa.QualityRejectionEntries (SubmissionId, ShopId, ShopCode, InspectionStageId, StageCode, StageName, MachineId, MachineCode, MachineName,
              RejectionPhenomenonId, PhenomenonNameSnapshot, Quantity, InspectorId, InspectorEmployeeCode, ServerCreatedAt, ProductionDate, ShiftCode)
            VALUES (NEWID(), {gdc.Id}, 'GDC', 1, 'GDC_SHOP', 'GDC Shop', {m.Id}, '{code}', 'astra', 1, 'Cold Shot', 1, 1, 'E', SYSUTCDATETIME(), '{day:yyyy-MM-dd}', 'C'); SELECT 1
            """);
        var after = await Report();
        Assert.Equal((3, 3), (after.Total.Rate!.CountSlots, after.Total.Rate.ExpectedSlots));
        Assert.Equal(1, after.Total.Rate.RejectedOnZeroCount);
        Assert.Equal(0, after.Total.Rate.RejectedWithoutCount);
        Assert.Contains(after.ByDayShift, d => d.ShiftCode == "C" && d.Produced == 0);   // explicit zero stays 0, not "missing"
    }
}
