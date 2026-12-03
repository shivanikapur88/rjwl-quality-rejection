using System.Net.Http.Json;
using Quality.Core.Dtos;

namespace Quality.Tests.Integration;

/// <summary>Plant rule of 30 Nov 2026: machine-setting rejections (phenomenon SETTING, recorded in the CNC shop) are casting rejections
/// and count in CR (the GDC shop) only, out of the machining shop's figures. The grand total is unchanged.</summary>
public sealed class SettingRuleTests(SqlFixture f) : SqlTest(f)
{
    [Fact]
    public async Task Machine_setting_rejections_count_in_the_casting_shop_and_not_in_machining()
    {
        var shops = await F.ShopsAsync(); var gdc = shops["GDC"]; var cnc = shops["CNC"];
        var admin = F.Client(await F.AdminTokenAsync());
        var tag = F.Prefix[^5..];
        async Task<int> Machine(ShopDto shop, string code) =>
            (await (await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(shop.Id, code, code + " name", true))).Content.ReadFromJsonAsync<AdminMachineDto>())!.Id;
        var g = await Machine(gdc, "SG-" + tag); var c = await Machine(cnc, "SC-" + tag);
        // db/17: the machine-setting phenomenon is found by its stable reporting class (not by its name).
        var setting = await SqlFixture.Scalar<int>(F.MasterCs, "SELECT TOP 1 Id FROM qa.RejectionPhenomena WHERE ReportClass = N'MachineSetting' ORDER BY Id");
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-317);
        async Task Insert(string cs, ShopDto shop, string stage, int machine, string code, int phen, string phenName, int qty) =>
            await SqlFixture.Scalar<int>(cs, $"""
                INSERT INTO qa.QualityRejectionEntries (SubmissionId, ShopId, ShopCode, InspectionStageId, StageCode, StageName, MachineId, MachineCode, MachineName,
                  RejectionPhenomenonId, PhenomenonNameSnapshot, Quantity, InspectorId, InspectorEmployeeCode, ServerCreatedAt, ProductionDate, ShiftCode, ReversedAt, ReversedByCorrectionId)
                VALUES (NEWID(), {shop.Id}, '{shop.ShopCode}', 1, '{stage}', '{stage}', {machine}, '{code}', 'n', {phen}, '{phenName}', {qty}, 1, 'E', SYSUTCDATETIME(), '{day:yyyy-MM-dd}', 'A', NULL, NULL); SELECT 1
                """);
        await Insert(F.GdcCs, gdc, "GDC_SHOP", g, "SG-" + tag, 7001, "Cold Shot", 5);       // a casting defect
        await Insert(F.CncCs, cnc, "CNC_SHOP", c, "SC-" + tag, setting, "SETTING", 3);       // machine setting: CR
        await Insert(F.CncCs, cnc, "CNC_SHOP", c, "SC-" + tag, 7002, "Chattering", 2);      // a machining defect: MR
        Assert.True((await (await admin.PostAsJsonAsync("/api/admin/production-counts", new ProductionCountUpload(new[]
        {
            new ProductionCountRow("GDC", "SG-" + tag, day, "A", 100), new ProductionCountRow("CNC", "SC-" + tag, day, "A", 200),
        }, DryRun: false))).Content.ReadFromJsonAsync<ProductionCountResult>())!.Applied);

        var both = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&machineId={g}"))!;
        Assert.Null(both.SettingTransfer);                                                  // nothing of the CNC machine in this view

        var all = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&shiftCode=A"))!;
        var gRow = all.Shops.Single(s => s.ShopCode == "GDC"); var cRow = all.Shops.Single(s => s.ShopCode == "CNC");
        // Other tests may book on other machines of these shops; this test's figures are the differences its own rows make.
        Assert.True(gRow.SettingMovedIn >= 3 && cRow.SettingMovedOut >= 3);
        Assert.NotNull(all.SettingTransfer);
        Assert.True(all.SettingTransfer!.ToShopInView);
        Assert.Equal("GDC", all.SettingTransfer.ToShopCode);
        Assert.Contains("CNC", all.SettingTransfer.FromShops);
        Assert.Equal(all.Total.Quantity, all.Shops.Sum(s => s.Quantity));                  // moved once: the shops still add up to the total

        var gOnly = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&shiftCode=A&shopId={gdc.Id}"))!;
        // Astra seventeenth recheck: the GDC drill-down keeps the CR it has in the all-shop view (setting from the machining shops the
        // viewer may access is still counted in it).
        var g1 = Assert.Single(gOnly.Shops);
        Assert.Equal((gRow.Quantity, gRow.SettingMovedIn, gRow.Rate!.Rate, gRow.Rate.Produced), (g1.Quantity, g1.SettingMovedIn, g1.Rate!.Rate, g1.Rate.Produced));
        Assert.Equal(g1.Quantity, gOnly.Total.Quantity);
        // Astra, PR #13: the entries behind the GDC-only view explain every reject of its headline, including the setting entry booked
        // in CNC (its booking shop kept).
        var gEntries = (await admin.GetFromJsonAsync<ReportEntriesDto>($"/api/reports/entries?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&shiftCode=A&shopId={gdc.Id}&limit=200"))!;
        Assert.False(gEntries.HasMore);
        Assert.Equal(gOnly.Total.Quantity, gEntries.Items.Sum(e => e.Quantity));
        Assert.Contains(gEntries.Items, e => e.ShopCode == "CNC" && e.MachineCode == "SC-" + tag && e.Quantity == 3);
        Assert.True(gOnly.SettingTransfer!.ToShopInView);
        var cOnly = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&shiftCode=A&shopId={cnc.Id}"))!;
        // A single-shop view: the machining shop still excludes setting (MR), and says where it went.
        var c1 = Assert.Single(cOnly.Shops);
        Assert.Equal(c1.Quantity + c1.SettingMovedOut, cOnly.Total.Quantity);
        Assert.False(cOnly.SettingTransfer!.ToShopInView);

        // This test's own machines: CR = 5 casting + 3 setting on GDC production 100; MR = 2 on CNC production 200.
        var gr = all.Shops.Single(s => s.ShopCode == "GDC").Rate!; var cr = all.Shops.Single(s => s.ShopCode == "CNC").Rate!;
        Assert.True(gr.RejectedTotal >= 8 && cr.RejectedTotal >= 2);
        var mine = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&machineId={c}"))!;
        var m = mine.Shops.Single(s => s.ShopCode == "CNC");
        Assert.Equal((2, 3), (m.Quantity, m.SettingMovedOut));                               // the CNC machine's view: MR 2, setting 3 moved out
        Assert.Equal(3, mine.Shops.Single(s => s.ShopCode == "GDC").SettingMovedIn);        // ... and counted once in CR
        Assert.Equal(0.01m, m.Rate!.Rate);                                                  // 2 / 200
        var machineRow = Assert.Single(mine.TopMachines);
        Assert.Equal(5, machineRow.Quantity);                                               // machine rows keep everything booked on the machine

        // Astra seventeenth recheck: filtered to SETTING, the casting row keeps the CASTING denominator.
        var bySetting = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&shiftCode=A&phenomenonId={setting}"))!;
        var gs = bySetting.Shops.Single(s => s.ShopCode == "GDC");
        Assert.True(gs.SettingMovedIn >= 3);
        Assert.NotNull(gs.Rate);
        Assert.Equal(gRow.Rate.Produced, gs.Rate!.Produced);
        Assert.Equal(gs.Rate.Produced, bySetting.Total.Rate!.Produced);                    // the total's denominator is casting production

        // A setting reject on a machine-shift with NO count is shown as awaiting a count (decision 13: outside the rate until counted).
        await Insert(F.CncCs, cnc, "CNC_SHOP", c, "SC-" + tag, setting, "SETTING", 1);     // shift A has a count: in the rate
        await SqlFixture.Scalar<int>(F.CncCs, $"UPDATE TOP (1) qa.QualityRejectionEntries SET ShiftCode = 'B' WHERE MachineId = {c} AND Quantity = 1 AND RejectionPhenomenonId = {setting}; SELECT 1");
        var withB = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&shopId={gdc.Id}"))!;
        Assert.True(withB.SettingTransfer!.AwaitingCount >= 1 && withB.SettingTransfer.InRate >= 3);

        // Astra seventeenth recheck: renaming the phenomenon does not rewrite historical CR (classification is stable, db/17).
        var phen = (await (await admin.GetAsync("/api/admin/phenomena")).Content.ReadFromJsonAsync<List<AdminPhenomenonDto>>())!.Single(p => p.Id == setting);
        var renamed = await admin.PutAsJsonAsync($"/api/admin/phenomena/{setting}", new UpdatePhenomenonRequest("Machine setup " + tag, phen.Version));
        renamed.EnsureSuccessStatusCode();
        try
        {
            var after = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&shiftCode=A"))!;
            Assert.Equal(gRow.Quantity, after.Shops.Single(s => s.ShopCode == "GDC").Quantity);
            Assert.Equal(cRow.Quantity, after.Shops.Single(s => s.ShopCode == "CNC").Quantity);
        }
        finally
        {
            var now = (await renamed.Content.ReadFromJsonAsync<AdminPhenomenonDto>())!;
            (await admin.PutAsJsonAsync($"/api/admin/phenomena/{setting}", new UpdatePhenomenonRequest(phen.PhenomenonName, now.Version))).EnsureSuccessStatusCode();
        }
    }
}
