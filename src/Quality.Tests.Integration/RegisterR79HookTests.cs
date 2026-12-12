using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R79: Astra's review of R78, the checks that need R79's own hook (FinalStamped), kept apart from RegisterR79Tests.cs so that
/// file builds against R78's server for the before/after record.</summary>
public sealed partial class RegisterTests
{
    /// <summary>
    /// Astra R78 M4: the reader's shop assignment is taken away DURING the final stamp of a review read. The account stays active with
    /// the same role (the R78 check of the account passes), so only the reader's effective access, decided again after that stamp,
    /// can see it: the read is refused (403 access_changed) and no booking of the shop is shown. R78 decided the scope before the final
    /// stamp and answered the rows.
    /// </summary>
    [Fact]
    public async Task R79_M4_a_shop_taken_away_during_the_final_stamp_is_refused()
    {
        var D = new DateOnly(2035, 9, 2);
        await using var fl = await FloorAsync(D, "R79S", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        for (var k = 0; k < 2; k++) { await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1)); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        var day = $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var calls = 0;
        hook.FinalStamped = async _ =>
        {
            if (calls++ > 0) return;
            await SqlFixture.Scalar<int>(F.MasterCs, $"DELETE qa.UserShops WHERE UserId = {fl.SupAId} AND ShopId = {fl.Cnc}; SELECT 1");
        };
        Res res, again;
        try
        {
            res = await Get(fl.SupA, day);
            again = await Get(fl.SupA, day);                                                    // the next read: the shop is no longer theirs
        }
        finally
        {
            hook.FinalStamped = null;
            await SqlFixture.Scalar<int>(F.MasterCs, $"IF NOT EXISTS (SELECT 1 FROM qa.UserShops WHERE UserId = {fl.SupAId} AND ShopId = {fl.Cnc}) INSERT qa.UserShops (UserId, ShopId) VALUES ({fl.SupAId}, {fl.Cnc}); SELECT 1");
        }
        Assert.Equal(2, calls);
        Assert.True(res.Status == HttpStatusCode.Forbidden && res.Code == "access_changed", res.ToString());
        Assert.False(res.Body.ValueKind == System.Text.Json.JsonValueKind.Object && res.Body.TryGetProperty("rows", out _), "no rows are answered");
        // the account is unchanged (active, the same role): the next read is answered, without the shop's bookings
        Assert.True(again.Status == HttpStatusCode.OK, again.ToString());
        Assert.Empty(R76Rows(again));
    }

    /// <summary>
    /// Astra R78 M4: the same final check on a look-up of chosen bookings (the tablet's resolve), which shares the read.
    /// </summary>
    [Fact]
    public async Task R79_M4_a_lookup_whose_shop_is_taken_away_during_the_final_stamp_is_refused()
    {
        var D = new DateOnly(2035, 9, 3);
        await using var fl = await FloorAsync(D, "R79T", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var b = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var done = false;
        hook.FinalStamped = async _ =>
        {
            if (done) return;
            done = true;
            await SqlFixture.Scalar<int>(F.MasterCs, $"DELETE qa.UserShops WHERE UserId = {fl.SupAId} AND ShopId = {fl.Cnc}; SELECT 1");
        };
        Res res;
        try { res = await Resolve(fl.SupA, fl.Cnc, D, b); }
        finally
        {
            hook.FinalStamped = null;
            await SqlFixture.Scalar<int>(F.MasterCs, $"IF NOT EXISTS (SELECT 1 FROM qa.UserShops WHERE UserId = {fl.SupAId} AND ShopId = {fl.Cnc}) INSERT qa.UserShops (UserId, ShopId) VALUES ({fl.SupAId}, {fl.Cnc}); SELECT 1");
        }
        Assert.True(done);
        Assert.True(res.Status == HttpStatusCode.Forbidden && res.Code == "access_changed", res.ToString());
    }
}
