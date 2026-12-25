using System.Net;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R128 (M1, M3, WS5). The outcome of a reconciliation in the answer, in the kept run, and the layout named with the export. Synthetic data only.</summary>
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R128_a_reconciliation_says_what_was_verified_and_the_kept_run_says_it_too()
    {
        var D = new DateOnly(2032, 6, 3);
        await using var fl = await FloorAsync(D, "R128S");
        var casting = (await Get(fl.OpG, "/api/register/catalogue")).Body.GetProperty("GDC-CAST").EnumerateArray().First(d => d.GetProperty("category").GetString() == RejectCategory.Casting).GetProperty("name").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 100, fl.Model, fl.Die1));
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 2, model: fl.Model, die: fl.Die1));
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, casting, casting == "Others" ? "synthetic" : null, model: fl.Model, die: fl.Die1));
        await ZeroForIdleMachines(fl.OpG, "GDC-CAST", fl.SupA, fl.Gdc, D, "A");
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D, "A")).Status); Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupA, fl.Gdc, D, "A")).Body.GetProperty("status").GetString());
        foreach (var (shop, sh) in new[] { (fl.Gdc, "B"), (fl.Gdc, "C"), (fl.Cnc, "A"), (fl.Cnc, "B"), (fl.Cnc, "C") })
            Assert.Equal(HttpStatusCode.OK, (await Post(fl.SupA, "/api/register/shifts/not-worked", new { shopId = shop, productionDate = D, shiftCode = sh, note = "Synthetic: one shift only." })).Status);

        async Task<byte[]> Export(string layout, string version, string dashboard)
        {
            var r = await fl.Mgmt.GetAsync("/api/register/export/dpr?month=2032-06" + layout); Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal((version, dashboard), (r.Headers.GetValues("X-Register-Layout").Single(), r.Headers.GetValues("X-Register-Dashboard").Single())); return await r.Content.ReadAsByteArrayAsync();
        }
        byte[] old = await Export("", "earlier", "reads"), next = await Export("&layout=stage-wise-1", "stage-wise-1", "does-not-read");
        async Task<JsonElement> Run(byte[] file, string name, string outcome, bool clean)
        {
            var r = await Reconcile(fl.Pqm, file, name, "2032-06"); Assert.True(r.Status == HttpStatusCode.OK, r.ToString()); var sum = r.Body.GetProperty("summary");
            Assert.True((outcome, clean) == (sum.GetProperty("outcome").GetString(), sum.GetProperty("clean").GetBoolean()), sum.ToString());
            var kept = (await Get(fl.Mgmt, $"/api/register/reconciliations/{r.Body.GetProperty("id").GetInt64()}")).Body.GetProperty("detail");
            Assert.Equal((outcome, clean), (kept.GetProperty("outcome").GetString(), kept.GetProperty("clean").GetBoolean())); Assert.Equal(sum.GetProperty("checks").ToString(), kept.GetProperty("checks").ToString());
            return sum;
        }
        await Run(old, "earlier.xlsx", DprOutcome.Saved, true);
        var all = (await Run(next, "new.xlsx", DprOutcome.Calculated, true)).GetProperty("checks"); Assert.Equal(all.GetProperty("formulas").GetInt32(), all.GetProperty("verified").GetInt32());
        // CR % of the day typed as 3 in place of its formula: right in points, no longer a formula
        var typed = await Run(PatchCell(next, DprSheets.Trends, "D48", 3), "typed.xlsx", DprOutcome.Review, false);
        Assert.True(typed.GetProperty("allAgree").GetBoolean()); Assert.Contains("requires review", typed.GetProperty("verdict").GetString());
        Assert.Equal("Rej. Trends!D48", Assert.Single(typed.GetProperty("checks").GetProperty("open").EnumerateArray()).GetProperty("where").GetString());
        await Run(PatchCell(next, DprSheets.Trends, "D48", 300), "hundredfold.xlsx", DprOutcome.Errors, false);
    }
}
