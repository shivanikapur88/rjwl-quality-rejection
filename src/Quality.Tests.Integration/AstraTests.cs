using System.Net;
using System.Net.Http.Json;
using Quality.Core.Dtos;

namespace Quality.Tests.Integration;

[CollectionDefinition("Historical machine roster", DisableParallelization = true)]
public sealed class HistoricalRosterCollection { }

/// <summary>Astra (Codex) review: the submission lookup the app uses to settle a lost answer; clean shifts in the rate and the
/// day/shift breakdown; completeness of the production counts (expected machine-shifts, explicit zeros).</summary>
[Collection("Historical machine roster")]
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

    /// <summary>Moves a test machine's MACHINE_CREATED audit row back in time (as if it had been created then).</summary>
    private Task Backdate(int machineId, DateOnly createdOn) => SqlFixture.Scalar<int>(F.MasterCs,
        $"UPDATE qa.AuditLog SET Timestamp = '{createdOn:yyyy-MM-dd} 00:00:00' WHERE EntityType = 'Machine' AND EntityId = '{machineId}' AND Action = 'MACHINE_CREATED'; SELECT 1");

    [Fact]
    public async Task Historical_completeness_uses_the_machines_active_on_that_day()
    {
        // Astra recheck: deactivating the machine whose count is missing used to turn "1 of 2" into "1 of 1" for the SAME old day.
        var shops = await F.ShopsAsync(); var cnc = shops["CNC"];
        var admin = F.Client(await F.AdminTokenAsync());
        var tag = F.Prefix[^5..];
        var m1 = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(cnc.Id, "HC1-" + tag, "h1", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!;
        var m2 = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(cnc.Id, "HC2-" + tag, "h2", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!;
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30);
        await Backdate(m1.Id, day.AddDays(-10)); await Backdate(m2.Id, day.AddDays(-10));
        Assert.True((await (await admin.PostAsJsonAsync("/api/admin/production-counts", new ProductionCountUpload(new[]
            { new ProductionCountRow("CNC", m1.MachineCode, day, "A", 0) }, DryRun: false))).Content.ReadFromJsonAsync<ProductionCountResult>())!.Applied);
        async Task<RateDto> Rate() => (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&shopId={cnc.Id}&shiftCode=A"))!.Total.Rate!;
        var before = await Rate();
        (await admin.PatchAsJsonAsync($"/api/admin/machines/{m2.Id}/status", new SetStatusRequest(false, m2.Version))).EnsureSuccessStatusCode();
        var after = await Rate();
        // Only the two test machines are certain here (other tests' CNC machines may also be active), so compare the change.
        Assert.Equal(before.ExpectedSlots, after.ExpectedSlots);   // m2 is still expected on that old day
        Assert.Equal(before.CountSlots, after.CountSlots);
        Assert.Null(after.Rate);   // 0 produced: undefined rate, completeness still reported
        Assert.True(after.ExpectedSlots >= 2 && after.CountSlots >= 1 && after.CountSlots < after.ExpectedSlots);
    }

    private async Task<AdminMachineDto> MachineAsync(HttpClient admin, string code, bool active, DateOnly createdOn)
    {
        var shops = await F.ShopsAsync();
        var m = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(shops["CNC"].Id, code, code, active))).Content.ReadFromJsonAsync<AdminMachineDto>())!;
        await Backdate(m.Id, createdOn);
        return m;
    }

    private async Task<RateDto?> MachineRateAsync(HttpClient admin, int machineId, DateOnly day) =>
        (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&machineId={machineId}&shiftCode=A"))!.Total.Rate;

    [Fact]
    public async Task Roster_history_uses_exact_times_resulting_status_and_keeps_deleted_machines()
    {
        // Astra second recheck.
        var admin = F.Client(await F.AdminTokenAsync());
        var tag = F.Prefix[^5..];
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-20);

        // No counts at all, but one was due: completeness "0 of 1" is returned (the rate itself stays undefined).
        var due = await MachineAsync(admin, "RD1-" + tag, true, day.AddDays(-5));
        var r = (await MachineRateAsync(admin, due.Id, day))!;
        Assert.Equal((0, 1), (r.CountSlots, r.ExpectedSlots));
        Assert.Null(r.Rate);

        // Created INACTIVE: never expected.
        var inactive = await MachineAsync(admin, "RD2-" + tag, false, day.AddDays(-5));
        Assert.Null(await MachineRateAsync(admin, inactive.Id, day));

        // Deleted later (it was never used): the old day still expects it.
        var gone = await MachineAsync(admin, "RD3-" + tag, true, day.AddDays(-5));
        (await admin.DeleteAsync($"/api/admin/machines/{gone.Id}")).EnsureSuccessStatusCode();
        Assert.Equal((0, 1), ((await MachineRateAsync(admin, gone.Id, day))!.CountSlots, (await MachineRateAsync(admin, gone.Id, day))!.ExpectedSlots));

        // Deactivated exactly at the start of the production day (06:00 IST = 00:30 UTC) and 1 ms earlier: the same answer.
        var dayStartUtc = day.ToDateTime(new TimeOnly(0, 30));
        foreach (var (code, at) in new[] { ("RD4-" + tag, dayStartUtc), ("RD5-" + tag, dayStartUtc.AddMilliseconds(-1)) })
        {
            var m = await MachineAsync(admin, code, true, day.AddDays(-5));
            (await admin.PatchAsJsonAsync($"/api/admin/machines/{m.Id}/status", new SetStatusRequest(false, m.Version))).EnsureSuccessStatusCode();
            await SqlFixture.Scalar<int>(F.MasterCs, $"UPDATE qa.AuditLog SET Timestamp = '{at:yyyy-MM-dd HH:mm:ss.fff}' WHERE EntityType = 'Machine' AND EntityId = '{m.Id}' AND Action = 'MACHINE_DEACTIVATED'; SELECT 1");
            Assert.Null(await MachineRateAsync(admin, m.Id, day));   // inactive when the day began: not expected
        }
    }

    [Fact]
    public async Task An_unknown_earlier_state_is_assumed_active_and_flagged_and_a_zero_today_is_a_count()
    {
        // Astra third recheck.
        var admin = F.Client(await F.AdminTokenAsync());
        var tag = F.Prefix[^5..];
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-15);
        // A machine whose FIRST recorded change is an old-format bulk-loader edit to inactive (no OldValue), after that day began.
        var m = await MachineAsync(admin, "RU1-" + tag, true, day.AddDays(-5));
        var dayStartUtc = day.ToDateTime(new TimeOnly(0, 30));
        await SqlFixture.Scalar<int>(F.MasterCs, $$"""
            DELETE FROM qa.AuditLog WHERE EntityType = 'Machine' AND EntityId = '{{m.Id}}';
            INSERT qa.AuditLog (UserId, Action, EntityType, EntityId, OldValue, NewValue, Timestamp)
            VALUES (NULL, 'MACHINE_EDITED', 'Machine', '{{m.Id}}', NULL, N'{"MachineCode":"RU1-{{tag}}","IsActive":false,"Source":"10_load_production_machines.sql"}', '{{dayStartUtc.AddHours(2):yyyy-MM-dd HH:mm:ss}}');
            UPDATE qa.Machines SET IsActive = 0 WHERE Id = {{m.Id}}; SELECT 1
            """);
        var r = (await MachineRateAsync(admin, m.Id, day))!;
        Assert.Equal((0, 1), (r.CountSlots, r.ExpectedSlots));   // assumed active that morning: its count is shown as MISSING ...
        Assert.True(r.RosterUncertain);                          // ... and flagged as a guess (not a false "complete")

        // An explicit 0 for today's shift is a count row (the dashboard must not say "no counts received").
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5).AddHours(-6));   // plant production day (A starts 06:00 IST)
        var t = await MachineAsync(admin, "RU2-" + tag, true, day);
        Assert.True((await (await admin.PostAsJsonAsync("/api/admin/production-counts", new ProductionCountUpload(new[]
            { new ProductionCountRow("CNC", t.MachineCode, today, "A", 0) }, DryRun: false))).Content.ReadFromJsonAsync<ProductionCountResult>())!.Applied);
        var tr = (await MachineRateAsync(admin, t.Id, today))!;
        Assert.Equal(1, tr.CountRows);
        Assert.Equal(0, tr.ExpectedSlots);                       // today is not a completed day
    }

    [Fact]
    public async Task Count_uploads_and_machine_deletions_at_the_same_time_both_succeed()
    {
        // Found while verifying the second recheck (READ_COMMITTED_SNAPSHOT off): an upload and the deletion of a never-used
        // machine deadlocked (counts index vs machine rows). They now take turns, so both succeed.
        var admin = F.Client(await F.AdminTokenAsync());
        var shops = await F.ShopsAsync(); var cnc = shops["CNC"];
        var tag = F.Prefix[^5..];
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-12);
        for (var i = 0; i < 10; i++)
        {
            var keep = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(cnc.Id, $"UD{i}A-{tag}", "u", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!;
            var drop = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(cnc.Id, $"UD{i}B-{tag}", "d", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!;
            var upload = admin.PostAsJsonAsync("/api/admin/production-counts", new ProductionCountUpload(new[] { new ProductionCountRow("CNC", keep.MachineCode, day, "A", 10 + i) }, DryRun: false));
            var delete = admin.DeleteAsync($"/api/admin/machines/{drop.Id}");
            var (u, d) = (await upload, await delete);
            Assert.True(u.IsSuccessStatusCode, $"upload {i}: {(int)u.StatusCode} {await u.Content.ReadAsStringAsync()}");
            Assert.Equal(HttpStatusCode.NoContent, d.StatusCode);
        }
    }

    [Fact]
    public async Task Entries_leave_out_excluded_shops_before_the_limit()
    {
        var admin = F.Client(await F.AdminTokenAsync());
        var to = DateOnly.FromDateTime(DateTime.UtcNow); var from = to.AddDays(-60);
        var r = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?fromDate={from:yyyy-MM-dd}&toDate={to:yyyy-MM-dd}&limit=5&excludeShops=GDC"))!;
        Assert.DoesNotContain(r.Items, e => e.ShopCode == "GDC");
        Assert.Contains("GDC", r.UnavailableShops);
    }

    [Fact]
    public async Task Rejects_on_a_confirmed_zero_shift_count_in_the_rate_and_missing_counts_stay_out()
    {
        // Astra twelfth recheck, worked example for decision #13: 100 produced with 2 rejects, a confirmed-zero shift with 3 rejects,
        // and a shift with no count with 4 rejects. Rate = 5 / 100 = 5%; 9 rejects in total, 3 booked against zero, 4 left out.
        var shops = await F.ShopsAsync(); var gdc = shops["GDC"];
        var admin = F.Client(await F.AdminTokenAsync());
        var code = "ZRO-" + F.Prefix[^5..];
        var m = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(gdc.Id, code, "zero rule", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!;
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-41);
        await Backdate(m.Id, day.AddDays(-20));
        Assert.True((await (await admin.PostAsJsonAsync("/api/admin/production-counts", new ProductionCountUpload(new[]
            { new ProductionCountRow("GDC", code, day, "A", 100), new ProductionCountRow("GDC", code, day, "B", 0) }, DryRun: false)))
            .Content.ReadFromJsonAsync<ProductionCountResult>())!.Applied);
        foreach (var (shift, qty) in new[] { ("A", 2), ("B", 3), ("C", 4) })
            await SqlFixture.Scalar<int>(F.GdcCs, $"""
                INSERT INTO qa.QualityRejectionEntries (SubmissionId, ShopId, ShopCode, InspectionStageId, StageCode, StageName, MachineId, MachineCode, MachineName,
                  RejectionPhenomenonId, PhenomenonNameSnapshot, Quantity, InspectorId, InspectorEmployeeCode, ServerCreatedAt, ProductionDate, ShiftCode)
                VALUES (NEWID(), {gdc.Id}, 'GDC', 1, 'GDC_SHOP', 'GDC Shop', {m.Id}, '{code}', 'zero rule', 1, 'Cold Shot', {qty}, 1, 'E', SYSUTCDATETIME(), '{day:yyyy-MM-dd}', '{shift}'); SELECT 1
                """);
        var r = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&machineId={m.Id}"))!;
        var rate = r.Total.Rate!;
        Assert.Equal((100L, 0.05m), (rate.Produced, rate.Rate));
        Assert.Equal((9, 5, 3, 4, 2), (rate.RejectedTotal, rate.RejectedInRate, rate.RejectedOnZeroCount, rate.RejectedWithoutCount, rate.RejectedWithProduction));
        Assert.Equal(Math.Round(5m / 9, 6), rate.Coverage);
        Assert.Contains(r.ByDayShift, d => d.ShiftCode == "B" && d.Produced == 0 && d.Quantity == 3);   // "No production" shift
        Assert.Contains(r.ByDayShift, d => d.ShiftCode == "C" && d.Produced is null && d.Quantity == 4);  // no count
    }

    [Fact]
    public async Task Clean_shifts_count_in_the_rate_and_breakdown_and_count_completeness_is_reported()
    {
        var shops = await F.ShopsAsync(); var gdc = shops["GDC"];
        var admin = F.Client(await F.AdminTokenAsync());
        var code = "AST-" + F.Prefix[^5..];
        var m = (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(gdc.Id, code, "astra", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!;
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-40);
        await Backdate(m.Id, day.AddDays(-20));   // the machine existed then (it is created "today" by the test)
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
        // Plant decision 30 Nov 2026: the reject on the confirmed-zero shift counts in the period rate (3 / 200).
        Assert.Equal((3, 3, 0.015m, 1m), (after.Total.Rate.RejectedInRate, after.Total.Rate.RejectedTotal, after.Total.Rate.Rate, after.Total.Rate.Coverage));
        var zeroOnly = await Report("C");   // only the zero shift: no production in the whole selection, so no rate
        Assert.Null(zeroOnly.Total.Rate!.Rate);
        Assert.Equal((0L, 1, 1), (zeroOnly.Total.Rate.Produced, zeroOnly.Total.Rate.RejectedOnZeroCount, zeroOnly.Total.Rate.RejectedInRate));
        Assert.Contains(after.ByDayShift, d => d.ShiftCode == "C" && d.Produced == 0);   // explicit zero stays 0, not "missing"
    }
}
