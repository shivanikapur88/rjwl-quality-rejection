using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    /// <summary>
    /// R123. The unresolved-binding listing runs with snapshot isolation allowed, as INSTALL.md recommends. R122 created an index inside
    /// the snapshot transaction, so a standalone call failed with error 3964. The R67 cases cover rows with every kind of reason.
    /// </summary>
    [Fact]
    public async Task R123_listing_runs_with_snapshot_isolation_allowed()
    {
        await using var own = new SqlFixture();
        await own.InitializeAsync();
        await using (var c = new SqlConnection(own.MasterCs))
        {
            await c.OpenAsync();
            await SqlFixture.Exec(c, $"ALTER DATABASE [{own.Prefix}_Master] SET ALLOW_SNAPSHOT_ISOLATION ON;");
        }
        const string state = "SELECT CAST(snapshot_isolation_state AS int) FROM sys.databases WHERE database_id = DB_ID()";
        Assert.Equal(1, await SqlFixture.Scalar<int>(own.MasterCs, state));
        var cases = new RegisterTests(own);
        await cases.R67_H4_a_result_is_bound_only_to_the_work_in_force_when_it_was_recorded();
        await cases.R67_M3_the_upgrade_lists_a_binding_to_another_bookings_amendment();

        // The standalone snapshot read and the locking read used by the upgrade script give the same rows.
        const string columns = "DecisionId bigint, SubmissionId uniqueidentifier, VersionNo int, Decision nvarchar(20), DecidedBy int, DecidedAt datetime2(3), EffectiveSubmissionId uniqueidentifier NULL, EffectiveVersion int NULL, Reason nvarchar(20)";
        var locked = await ListAsync(own.MasterCs, $"SET NOCOUNT ON; DECLARE @t TABLE ({columns}); INSERT INTO @t EXEC qa.RegisterUnresolvedBindings; SELECT * FROM @t ORDER BY DecisionId;");
        Assert.True(locked.Count >= 5, $"{locked.Count} rows");
        Assert.Equal(locked, await ListAsync(own.MasterCs, "EXEC qa.RegisterUnresolvedBindings;"));

        // A second call on the same connection starts clean, and leaves no transaction open.
        await using var again = new SqlConnection(own.MasterCs);
        await again.OpenAsync();
        for (var i = 0; i < 2; i++) await SqlFixture.Exec(again, "EXEC qa.RegisterUnresolvedBindings;");
        await using var open = new SqlCommand("SELECT @@TRANCOUNT", again);
        Assert.Equal(0, Convert.ToInt32(await open.ExecuteScalarAsync()));
    }

    private static async Task<List<string>> ListAsync(string cs, string sql)
    {
        await using var c = new SqlConnection(cs);
        await c.OpenAsync();
        await using var cmd = new SqlCommand(sql, c);
        await using var rd = await cmd.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await rd.ReadAsync()) rows.Add(string.Join("|", Enumerable.Range(0, rd.FieldCount).Select(i => rd.IsDBNull(i) ? "" : Convert.ToString(rd.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        return rows;
    }

    /// <summary>R123. The older helpers decide a complete queue. One page holds 200 bookings.</summary>
    [Fact]
    public async Task R123_review_helpers_decide_more_than_one_page()
    {
        await using var own = new SqlFixture();
        await own.InitializeAsync();
        await new RegisterTests(own).ReviewTwoPagesAsync();
    }

    private async Task ReviewTwoPagesAsync()
    {
        var D = new DateOnly(2036, 11, 4);
        await using var f = await FloorAsync(D, "R123P", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "MC-LINE", D, "A", f.M1)).Status);
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", q, f.Model, Stages.Machining);
        // The kept bookings are the newest and the oldest, so they fall on both pages.
        var ids = new List<Guid>();
        for (var i = 0; i < 230; i++) ids.Add(await Punch(f.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1)));
        var kept = ids.Take(3).Concat(ids.TakeLast(3)).ToHashSet();
        async Task<int> Count(string status) => (await Get(f.Pqm, $"/api/register/submissions?shopId={f.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&shift=A&status={status}&limit=1000")).Body.GetArrayLength();
        Assert.Equal(230, await Count(SubmissionStatus.Submitted));
        await DecideAllAsync(f.SupA, f.Cnc, D, "A", SubmissionStatus.Submitted, Decisions.Verify, s => !kept.Contains(s.GetProperty("submissionId").GetGuid()));
        Assert.Equal((6, 224), (await Count(SubmissionStatus.Submitted), await Count(SubmissionStatus.Verified)));
        await VerifyThenApproveAll(f.SupA, f.Pqm, f.Cnc, D, "A");
        Assert.Equal((0, 0, 230), (await Count(SubmissionStatus.Submitted), await Count(SubmissionStatus.Verified), await Count(SubmissionStatus.Approved)));
    }
}
