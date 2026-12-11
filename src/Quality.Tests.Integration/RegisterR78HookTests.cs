using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R78: Astra's review of R77, the check that needs R78's own hook (ScopeStamped), kept apart from RegisterR78Tests.cs so that
/// file builds against R77's server for the before/after record.</summary>
public sealed partial class RegisterTests
{
    /// <summary>
    /// Astra R77 M3: a range over the limit is refused by its count, BEFORE any stamp is taken (the stamp reads every booking's
    /// number and row version). R77 took the stamp first and counted after.
    /// </summary>
    [Fact]
    public async Task R78_M3_a_range_over_the_limit_is_refused_before_its_stamp()
    {
        var D = new DateOnly(2035, 8, 12);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "2", ["Register:ReviewRows:RowPage"] = "50", ["Register:ReviewRows:Max"] = "3" };
        await using var fl = await FloorAsync(D, "R78S", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        for (var k = 0; k < 3; k++) { await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1)); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var stamped = 0;
        hook.ScopeStamped = _ => { stamped++; return Task.CompletedTask; };
        var day = $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        try
        {
            var ok = await Get(fl.SupA, day);
            Assert.True(ok.Status == HttpStatusCode.OK, ok.ToString());                        // 3 bookings: within the limit, stamped
            Assert.Equal(1, stamped);
            await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
            stamped = 0;
            var over = await Get(fl.SupA, day);
            Assert.True(over.Status == HttpStatusCode.BadRequest && over.Code == "range_too_large", over.ToString());
            Assert.Equal(0, stamped);                                                          // refused by the count, never stamped
        }
        finally { hook.ScopeStamped = null; }
    }
}
