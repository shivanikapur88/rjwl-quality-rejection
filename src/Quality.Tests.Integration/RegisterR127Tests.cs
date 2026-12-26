using System.Net;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R127. The daily management report through the API. Synthetic data only.</summary>
public sealed partial class RegisterTests
{
    // W3: the management report of one day. Its own day only, its month to date as in the month, and never a day outside the month.
    [Fact]
    public async Task R127_the_daily_management_report_reads_one_day_of_the_month()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE");   // the management report is by S1 and S2
        await new RegisterTests(own).DailyReportAsync();
    }

    private async Task DailyReportAsync()
    {
        var D = new DateOnly(2036, 9, 8);
        await using var f = await FloorAsync(D, "R127D", 2, true, Trial100());
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "MC-LINE", D, "S1", f.M1)).Status);
        var made = await Punch(f.OpM, "MC-LINE", D, "S1", RegisterKinds.Production, Prod(f.M1, 200, f.Model) with { GrossMachining = true });
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, made, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.Pqm, made, 1, Decisions.Approve)).Status);
        const string month = "/api/register/reports/management?month=2036-09&shift=S1%2BS2";
        static string Punched(JsonElement report, string period) => report.GetProperty("tables").EnumerateArray().Single(t => t.GetProperty("name").GetString() == "Executive summary")
            .GetProperty("rows").EnumerateArray().Single(r => r[0].GetString() == period)[1].ToString();
        var whole = (await Get(f.Mgmt, month)).Body; var day = (await Get(f.Mgmt, month + "&day=2036-09-08")).Body; var other = (await Get(f.Mgmt, month + "&day=2036-09-07")).Body;
        Assert.Equal(("200", "200"), (Punched(whole, "Month to date"), Punched(day, "Month to date")));
        Assert.Equal("200", Punched(day, "Production day")); Assert.NotEqual("200", Punched(other, "Production day"));
        Assert.Equal(("2036-09", "2036-09-08"), (day.GetProperty("month").GetString(), day.GetProperty("day").GetString()));
        var file = await f.Mgmt.GetAsync(month + "&excel=true&day=2036-09-08");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode); Assert.Contains("2036-09-08", file.Content.Headers.ContentDisposition!.ToString());
        foreach (var wrong in new[] { "2036-10-01", "2036-9-8", "8" })
        {
            var refused = await Get(f.Mgmt, month + "&day=" + wrong);
            Assert.Equal((wrong, HttpStatusCode.BadRequest, "day_invalid"), (wrong, refused.Status, refused.Body.GetProperty("code").GetString()));
        }
        // Confirmed shop quality readers have view and workbook access within their assigned shops.
        var url = month + "&day=2036-09-08";
        Assert.Equal(HttpStatusCode.Forbidden, (await f.SupA.GetAsync(url)).StatusCode);
        var g = await F.CreateUserAsync("Supervisor", "GDC");
        var (app, login) = await SameFloorAsync(f, new Dictionary<string,string?> {
            ["Register:ShopReportManagers"] = $"{f.SupAId},{g.Id},{f.OpMId}" });
        using var scoped = app;
        using var manager = await login("SupA");
        Assert.Equal("200", Punched((await Get(manager, url)).Body, "Production day"));
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync(url + "&excel=true")).StatusCode);
        using var maker = await login("OpM");
        Assert.Equal(HttpStatusCode.Forbidden, (await maker.GetAsync(url)).StatusCode);
        using var casting = ClientFor(app, await F.LoginAsync(g.Username, g.Password));
        var limited = await Get(casting, url);
        Assert.Equal(HttpStatusCode.OK, limited.Status);
        Assert.NotEqual("200", Punched(limited.Body, "Production day"));
        Assert.DoesNotContain("SYN-M-R127D", limited.Body.GetRawText());
        Assert.Equal(HttpStatusCode.Forbidden, (await f.OpM.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await f.OpM.GetAsync(url + "&excel=true")).StatusCode);
    }
}
