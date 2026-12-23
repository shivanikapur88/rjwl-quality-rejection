using System.Net;
using Microsoft.Data.SqlClient;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R69: Astra's review of R67 and R68 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    /// <summary>
    /// Astra R67 L1: the API read a stored result whose recorded order is missing or not positive (decision identity 0, a historical
    /// drift row) as "order_unclear", but db/27's listing had no such test and left it out of the HOD's list. The listing now applies the
    /// API's checks for a non-positive result or approval order. A rerun of db/27 replaces a listing whose text differs (here, the R67
    /// text, simulated by any other body), so an instance that ran the R67 db/27 is brought up to date by running it again.
    /// </summary>
    [Fact]
    public async Task R69_L1_a_result_with_a_nonpositive_recorded_order_is_listed_as_the_api_reads_it()
    {
        var D = new DateOnly(2034, 12, 8);
        await using var fl = await FloorAsync(D, "R69A", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "WELD", "Weld fault 1", q, fl.Model, Stages.Machining);
        var drift = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var plain = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        fl.Clock.Now = fl.Clock.Now.AddMinutes(5);
        // a legacy result (no stored binding) whose decision identity is 0; the booking has no amendment
        await using (var c = new SqlConnection(F.MasterCs))
        {
            await c.OpenAsync();
            await using var cmd = new SqlCommand("SET IDENTITY_INSERT qa.RegisterDecisions ON; INSERT INTO qa.RegisterDecisions (Id, SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt) VALUES (0, @s, 1, @d, @by, @at); SET IDENTITY_INSERT qa.RegisterDecisions OFF;", c);
            cmd.Parameters.AddWithValue("@s", drift); cmd.Parameters.AddWithValue("@d", Decisions.ReworkPass); cmd.Parameters.AddWithValue("@by", fl.SupAId);
            cmd.Parameters.Add(new SqlParameter("@at", System.Data.SqlDbType.DateTime2) { Value = fl.Clock.Now.UtcDateTime });
            await cmd.ExecuteNonQueryAsync();
        }
        // the same kind of legacy result with an ordinary identity: the booking as booked, not listed
        await StoreResultAsync(plain, 1, Decisions.ReworkPass, fl.SupAId, fl.Clock.Now.UtcDateTime);

        Assert.Equal(R67Reason.OrderUnclear, (await OutcomesAsync(fl.Pqm, drift)).Single().Reason);
        var ordinary = (await OutcomesAsync(fl.Pqm, plain)).Single();
        Assert.Equal(("booking", (string?)null), (ordinary.Binding, ordinary.Reason));
        Assert.Equal(new Dictionary<Guid, string> { [drift] = R67Reason.OrderUnclear }, await UnresolvedAsync(drift, plain));

        // an instance whose listing is another text (the R67 one) gets this one back when db/27 runs again
        await using (var c = new SqlConnection(F.MasterCs))
        {
            await c.OpenAsync();
            await SqlFixture.Exec(c, "EXEC (N'ALTER PROCEDURE qa.RegisterUnresolvedBindings AS SELECT 1 AS Stale;');");
        }
        await SqlFixture.RunScriptMessages(F.MasterCs, "27_upgrade_master_register_r67");
        // R125: a listing made anew has no rights yet, so db/15 follows db/27 as the guide says. Without it every later test of this database
        // that reads readiness finds the register unavailable, depending on the order of the tests.
        Assert.Equal("unavailable", await RegisterReadyAsync());
        await RegisterR124DbTests.Rights(F);
        Assert.Equal("ok", await RegisterReadyAsync());
        var def = await SqlFixture.Scalar<string>(F.MasterCs, "SELECT OBJECT_DEFINITION(OBJECT_ID(N'qa.RegisterUnresolvedBindings'))");
        Assert.Contains("res.Id <= 0", def, StringComparison.Ordinal);
        Assert.Equal(new Dictionary<Guid, string> { [drift] = R67Reason.OrderUnclear }, await UnresolvedAsync(drift, plain));
    }

    /// <summary>R125: what a newly started API says of the register (an answer is kept for some seconds, so each reading has its own).</summary>
    private async Task<string> RegisterReadyAsync()
    {
        await using var app = F.CreateFactory(new Dictionary<string, string?> { ["Register:Enabled"] = "true", ["Register:SyntheticData"] = "true" });
        return (await Get(app.CreateClient(), "/api/health/ready")).Body.GetProperty("components").GetProperty("register").GetString()!;
    }
}
