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
        var setting = await SqlFixture.Scalar<int>(F.MasterCs, "SELECT TOP 1 Id FROM qa.RejectionPhenomena WHERE NormalizedName = N'SETTING' ORDER BY Id");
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
        var cOnly = (await admin.GetFromJsonAsync<ReportDto>($"/api/reports/totals?fromDate={day:yyyy-MM-dd}&toDate={day:yyyy-MM-dd}&shiftCode=A&shopId={cnc.Id}"))!;
        // A single-shop view: the machining shop still excludes setting (MR), and says where it went.
        var c1 = Assert.Single(cOnly.Shops);
        Assert.Equal(c1.Quantity + c1.SettingMovedOut, cOnly.Total.Quantity);
        Assert.False(cOnly.SettingTransfer!.ToShopInView);
        Assert.Null(gOnly.SettingTransfer);                                                 // the GDC-only view holds no CNC rows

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
    }
}
