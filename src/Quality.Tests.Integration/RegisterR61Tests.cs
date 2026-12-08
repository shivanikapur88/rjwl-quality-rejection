using System.Net.Http.Json;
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
        Assert.Equal(3, castUsage.Items.Count(i => i.MachineId == c));

        // A range entirely before the rule has no usage list at all.
        var early = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?fromDate={before:yyyy-MM-dd}&toDate={before:yyyy-MM-dd}&machineId={c}&settingUsage=true"))!;
        Assert.Empty(early.Items);
    }
}
