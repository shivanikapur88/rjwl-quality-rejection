using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R128. The reports through the API: one set of figures (W6), a part of the plant (D2), names (D9) and the lists on demand (W10 C). Synthetic data only.</summary>
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R128_the_reports_agree_name_their_part_and_send_long_lists_on_demand()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE");   // the management report is by S1 and S2
        await new RegisterTests(own).ReportsAsync();
    }

    private async Task ReportsAsync()
    {
        var D = new DateOnly(2036, 9, 8); var count = new CommandCount();
        await using var f = await FloorAsync(D, "R128R", 2, true, Trial100(), s => s.AddSingleton<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<Quality.Data.MasterDbContext>>(new Counted(count)));
        async Task Sign(Guid id) { Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, id, 1, Decisions.Verify)).Status); Assert.Equal(HttpStatusCode.OK, (await Decide(f.Pqm, id, 1, Decisions.Approve)).Status); }
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "MC-LINE", D, "S1", f.M1)).Status); Assert.Equal(HttpStatusCode.OK, (await Start(f.OpG, "GDC-CAST", D, "S1", f.G1)).Status);
        await Sign(await Punch(f.OpG, "GDC-CAST", D, "S1", RegisterKinds.Production, Prod(f.G1, 5000, f.Model, f.Die1) with { CastingCell = "SYN-1" }));
        await Sign(await Punch(f.OpM, "MC-LINE", D, "S1", RegisterKinds.Production, Prod(f.M1, 4000, f.Model) with { GrossMachining = true }));
        var p = Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with { CastingDate = D, CastingShift = "S1", DetectedLocal = $"{D:yyyy-MM-dd}T06:30", DetectionShift = "S1", DetectionSource = "tablet", DeviceCapturedAt = f.Clock.Now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'") };
        var late = await Punch(f.OpM, "MC-LINE", D, "S1", RegisterKinds.Rejection, p);
        var waiting = await Punch(f.OpM, "MC-LINE", D, "S1", RegisterKinds.Rejection, p);
        f.Clock.Now = f.Clock.Now.AddDays(1); await Sign(late);   // after the baseline: a late approval, by a person with a name
        const int more = 349, rejects = more + 1; await CloneBookingsAsync([late], more);

        // D2: a reader of one shop gets that shop's part, and the server says so; the plant's readers get the plant
        var one = await F.CreateUserAsync("Supervisor", "CNC"); var part = ClientFor(f.App, await F.LoginAsync(one.Username, one.Password)); var name = f.Shops["CNC"].ShopName;
        foreach (var path in new[] { $"period?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}", $"morning?date={D:yyyy-MM-dd}" })
        {
            async Task<(bool Whole, string Shops, bool Counted, string Overall)> Seen(HttpClient who)
            {
                var r = await Get(who, "/api/register/reports/" + path); Assert.True(r.Status == HttpStatusCode.OK, r.ToString()); var o = r.Body.GetProperty("rates").EnumerateArray().Single(x => x.GetProperty("name").GetString() == "Overall");
                return (r.Body.GetProperty("wholePlant").GetBoolean(), string.Join(",", r.Body.GetProperty("shops").EnumerateArray().Select(x => x.GetString())), r.Body.GetProperty("rejectsCounted").GetBoolean(), $"{o.GetProperty("rejects")}/{o.GetProperty("production")}");
            }
            foreach (var all in new[] { f.Pqm, f.Mgmt }) Assert.Equal((path, (true, "", true, $"{rejects}/5000")), (path, await Seen(all)));
            var (whole, shops, _, _) = await Seen(part); Assert.Equal((path, false, name), (path, whole, shops));
            // R129: a reader without a casting shop is told so; the plant's readers have it
            foreach (var (who, has) in new[] { (part, false), (f.Pqm, true) }) Assert.Equal((path, has), (path, (await Get(who, "/api/register/reports/" + path)).Body.GetProperty("castingInScope").GetBoolean()));
        }

        // W6: the management report, its workbook, the analysis of the register and the DPR hold the figures of the period report
        const string month = "/api/register/reports/management?month=2036-09&shift=S1%2BS2";
        async Task<(JsonElement Body, int Commands, int Bytes)> Read(string url) { count.Take(); var r = await f.Mgmt.GetAsync(url); var b = await r.Content.ReadAsByteArrayAsync(); Assert.Equal(HttpStatusCode.OK, r.StatusCode); return (JsonDocument.Parse(b).RootElement.Clone(), count.Take(), b.Length); }
        static Dictionary<string, JsonElement> Tables(JsonElement r) => r.GetProperty("tables").EnumerateArray().SelectMany(t => t.GetProperty("breakdown").EnumerateArray().Prepend(t)).ToDictionary(t => t.GetProperty("name").GetString()!);
        await Read(month); var full = await Read(month); var screen = await Read(month + "&lists=on-demand"); var tables = Tables(full.Body); var opened = Tables(screen.Body);
        var plant = tables["Stage-wise calculation"].GetProperty("rows").EnumerateArray().Single(r => r[1].GetString() == "Plant rejection"); Assert.Equal((rejects, 5000, 7.00m), (plant[2].GetInt32(), plant[3].GetInt32(), plant[4].GetDecimal()));
        var mr = tables["Stage-wise calculation"].GetProperty("rows").EnumerateArray().Single(r => r[1].GetString() == "Actual MR"); Assert.Equal((rejects, 4000, 8.75m), (mr[2].GetInt32(), mr[3].GetInt32(), mr[4].GetDecimal()));
        var book = Xlsx.Read(new MemoryStream(await f.Mgmt.GetByteArrayAsync(month + "&excel=true"))); var sheet = book.Sheet("Stage-wise calculation"); var row = Enumerable.Range(6, 40).Single(i => sheet.Text(i, 1) == "Plant rejection");
        Assert.Equal((350d, 5000d), (sheet[row, 2], sheet[row, 3]));
        var dpr = await f.Pqm.GetAsync("/api/register/export/dpr?month=2036-09"); Assert.Equal(HttpStatusCode.OK, dpr.StatusCode); var trend = Xlsx.Read(new MemoryStream(await dpr.Content.ReadAsByteArrayAsync())).Sheet(DprSheets.Trends);
        Assert.All(Enumerable.Range(30, 60), i => Assert.True(trend[i, 1] is not 5000d));   // the DPR holds closed days only, and this day is open: a stated difference of scope, not of figures

        // D9: a person, never a number
        var approved = tables["All approved decisions since baseline"]; var by = approved.GetProperty("columns").EnumerateArray().Select(x => x.GetString()).ToList().IndexOf("Authorised by");
        Assert.True(by >= 0); Assert.Equal(rejects, approved.GetProperty("rows").GetArrayLength()); Assert.All(approved.GetProperty("rows").EnumerateArray(), r => Assert.Equal(JsonValueKind.String, r[by].ValueKind)); Assert.DoesNotContain("User ", approved.GetProperty("rows")[0][by].GetString());

        // W10 C: the screen gets the same report, and for a long list its length; the figures and the short tables are the same to the letter
        Assert.Equal(full.Body.GetProperty("stamp").GetString(), screen.Body.GetProperty("stamp").GetString()); Assert.Equal(tables.Keys, opened.Keys); var omitted = 0;
        foreach (var (key, t) in tables)
            if (opened[key].TryGetProperty("omittedRows", out var n) && n.ValueKind == JsonValueKind.Number) { omitted++; Assert.Equal((key, t.GetProperty("rows").GetArrayLength(), 0), (key, n.GetInt32(), opened[key].GetProperty("rows").GetArrayLength())); Assert.True(n.GetInt32() > ManagementReport.ListShown); }
            else Assert.Equal(t.GetProperty("rows").GetRawText(), opened[key].GetProperty("rows").GetRawText());
        Assert.InRange(omitted, 3, 20); Assert.True(screen.Bytes * 2 < full.Bytes, $"{screen.Bytes} of {full.Bytes} bytes"); Assert.DoesNotContain("omittedRows", full.Body.GetRawText());
        Assert.True(full.Commands <= 40 && screen.Commands <= full.Commands, $"commands: {full.Commands} complete, {screen.Commands} on the screen");
        // a booking is approved: the stamp says so
        await Sign(waiting); Assert.NotEqual(full.Body.GetProperty("stamp").GetString(), (await Read(month + "&lists=on-demand")).Body.GetProperty("stamp").GetString());
    }
}
