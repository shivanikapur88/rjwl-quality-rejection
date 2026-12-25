using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R124: what db/27's listing costs the people who book meanwhile. Measured only with R124_LISTING (a file), R124_ROOTS (rework
/// bookings with a result) and R124_AMENDS (approved corrections on each). Every way of calling it must give the same rows.</summary>
public sealed partial class RegisterTests
{
    private const string ListingColumns = "DecisionId bigint, SubmissionId uniqueidentifier, VersionNo int, Decision nvarchar(20), DecidedBy int, DecidedAt datetime2(3), EffectiveSubmissionId uniqueidentifier NULL, EffectiveVersion int NULL, Reason nvarchar(20)";

    [Fact]
    public async Task R124_the_listing_waits_instead_of_a_deadlock_with_somebody_booking()
    {
        // Up to R123 the locking form could hold the results and then wait for a booking. Whoever saved that booking then needed the results: a circle.
        // While it waits for the booking it must therefore hold nothing on the other two tables, and it asks for the bookings table once, whole.
        var d = new DateOnly(2036, 9, 18);
        await using var f = await FloorAsync(d, "R124W", 2, true);
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "MC-LINE", d, "A", f.M1)).Status);
        var id = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rework, R76Fault(f.Model, 1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, id, 1, Decisions.ReworkPass, "synthetic: passed")).Status);
        await using var booking = new SqlConnection(F.MasterCs); await booking.OpenAsync(TestContext.Current.CancellationToken);
        async Task Hold(string sql) { await using var c = new SqlCommand(sql, booking) { CommandTimeout = 30 }; c.Parameters.AddWithValue("@id", id); await c.ExecuteNonQueryAsync(); }
        await SqlFixture.Exec(booking, "SET DEADLOCK_PRIORITY HIGH; BEGIN TRANSACTION;");
        await Hold("DECLARE @n int; SELECT @n = COUNT(*) FROM qa.RegisterSubmissions WITH (XLOCK, ROWLOCK) WHERE SubmissionId = @id;");
        await using var hod = new SqlConnection(F.MasterCs); await hod.OpenAsync(TestContext.Current.CancellationToken);
        var spid = hod.ServerProcessId; await using var list = new SqlCommand($"SET NOCOUNT ON; DECLARE @t TABLE ({ListingColumns}); INSERT INTO @t EXEC qa.RegisterUnresolvedBindings; SELECT COUNT(*) FROM @t;", hod) { CommandTimeout = 30 };
        var listing = list.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        for (var i = 0; i < 100 && await SqlFixture.Scalar<int>(F.MasterCs, $"SELECT COUNT(*) FROM sys.dm_exec_requests WHERE session_id = {spid} AND wait_type LIKE N'LCK%'") == 0; i++) await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(listing.IsCompleted, "the listing did not wait for the booking");
        var locks = await SqlFixture.Scalar<string>(F.MasterCs, $"SELECT ISNULL(STRING_AGG(CAST(CONCAT(o.name, N' ', l.request_mode, N' ', l.request_status) AS nvarchar(max)), N'; '), N'') FROM sys.dm_tran_locks l JOIN sys.tables o ON CAST(o.object_id AS bigint) = l.resource_associated_entity_id WHERE l.request_session_id = {spid} AND l.resource_type = N'OBJECT' AND l.resource_database_id = DB_ID()");
        Assert.Equal("RegisterSubmissions S WAIT", locks);
        await Hold("DECLARE @n int; SELECT @n = COUNT(*) FROM qa.RegisterDecisions WITH (XLOCK, ROWLOCK) WHERE SubmissionId = @id;");
        await SqlFixture.Exec(booking, "COMMIT;");
        Assert.NotNull(await listing);
    }

    [Fact(Skip = Measuring.Off, SkipType = typeof(Measuring), SkipUnless = nameof(Measuring.R124_LISTING))]
    public async Task R124_measure_the_listing_beside_bookings()
    {
        var path = Environment.GetEnvironmentVariable("R124_LISTING")!;
        int Env(string n, int otherwise) => int.Parse(Environment.GetEnvironmentVariable(n) ?? otherwise.ToString());
        await using var own = new SqlFixture(); await own.InitializeAsync();
        await new RegisterTests(own).ListingCostAsync(own.Prefix + "_Master", Env("R124_ROOTS", 20000), Env("R124_AMENDS", 1), Env("R124_REPEAT", 5), path);
    }

    private async Task ListingCostAsync(string db, int roots, int amends, int repeat, string path)
    {
        var d = new DateOnly(2036, 9, 17);
        await using var f = await FloorAsync(d, "R124L", 2, true);
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "MC-LINE", d, "A", f.M1)).Status);
        var root = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rework, R76Fault(f.Model, 1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, root, 1, Decisions.ReworkPass, "synthetic: passed")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, root, 1, Decisions.Verify)).Status); Assert.Equal(HttpStatusCode.OK, (await Decide(f.Pqm, root, 1, Decisions.Approve)).Status);
        var fix = await Submit(f.SupB, "MC-LINE", d, "A", RegisterKinds.Rework, R76Fault(f.Model, 1) with { Remarks = "checked" }, amends: root, reason: "synthetic correction");
        Assert.True(fix.Status == HttpStatusCode.Created, fix.ToString()); var amd = fix.Body.GetProperty("submission").GetProperty("submissionId").GetGuid();
        var approved = await Decide(f.Pqm, amd, 1, Decisions.Approve); Assert.True(approved.Status == HttpStatusCode.OK, approved.ToString());
        await CloneBookingsAsync([root], roots); if (amends > 0) await CloneBookingsAsync([amd], roots * amends);
        await using (var c = new SqlConnection(F.MasterCs))
        {
            await c.OpenAsync();
            // each booking gets its corrections as one chain (the second corrects the first); one result in 50 is stored without its binding
            await using var cmd = new SqlCommand("""
                SET NOCOUNT ON; SET XACT_ABORT ON;
                DISABLE TRIGGER qa.TR_RegisterSubmissions_Final ON qa.RegisterSubmissions;
                SELECT SubmissionId, ROW_NUMBER() OVER (ORDER BY SubmissionId) - 1 n INTO #a FROM qa.RegisterSubmissions WHERE AmendsSubmissionId = @root AND SubmissionId <> @amd;
                SELECT SubmissionId, ROW_NUMBER() OVER (ORDER BY SubmissionId) - 1 n INTO #r FROM qa.RegisterSubmissions WHERE Kind = N'Rework' AND AmendsSubmissionId IS NULL AND SubmissionId <> @root;
                CREATE UNIQUE CLUSTERED INDEX A ON #a(n); CREATE UNIQUE CLUSTERED INDEX R ON #r(n);
                UPDATE s SET AmendsSubmissionId = CASE WHEN a.n % @k = 0 THEN r.SubmissionId ELSE p.SubmissionId END
                FROM qa.RegisterSubmissions s JOIN #a a ON a.SubmissionId = s.SubmissionId JOIN #r r ON r.n = a.n / @k LEFT JOIN #a p ON p.n = a.n - 1;
                ENABLE TRIGGER qa.TR_RegisterSubmissions_Final ON qa.RegisterSubmissions;
                DISABLE TRIGGER ALL ON qa.RegisterDecisions;
                UPDATE d SET EffectiveSubmissionId = NULL, EffectiveVersion = NULL FROM qa.RegisterDecisions d JOIN #r r ON r.SubmissionId = d.SubmissionId WHERE d.Decision = N'ReworkPass' AND r.n % 50 = 0;
                ENABLE TRIGGER ALL ON qa.RegisterDecisions;
                UPDATE STATISTICS qa.RegisterSubmissions; UPDATE STATISTICS qa.RegisterVersions; UPDATE STATISTICS qa.RegisterDecisions;
                """, c) { CommandTimeout = 600 };
            cmd.Parameters.AddWithValue("@root", root); cmd.Parameters.AddWithValue("@amd", amd); cmd.Parameters.AddWithValue("@k", Math.Max(amends, 1));
            await cmd.ExecuteNonQueryAsync();
        }
        var total = await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions");
        string alone = "EXEC qa.RegisterUnresolvedBindings;", keep = $"SET NOCOUNT ON; DECLARE @t TABLE ({ListingColumns}); INSERT INTO @t EXEC qa.RegisterUnresolvedBindings; SELECT * FROM @t ORDER BY DecisionId;",
               inside = "SET NOCOUNT ON; BEGIN TRANSACTION; EXEC qa.RegisterUnresolvedBindings; COMMIT;";
        List<string>? first = null; var lines = new List<object>();
        foreach (var (snapshot, rcsi) in new[] { ("OFF", "ON"), ("ON", "ON"), ("ON", "OFF"), ("OFF", "OFF") })
        {
            await using (var c = new SqlConnection(F.MasterCs))
            {
                await c.OpenAsync();
                await SqlFixture.Exec(c, $"USE master; ALTER DATABASE [{db}] SET ALLOW_SNAPSHOT_ISOLATION {snapshot}; ALTER DATABASE [{db}] SET READ_COMMITTED_SNAPSHOT {rcsi} WITH ROLLBACK IMMEDIATE; USE [{db}];");
            }
            SqlConnection.ClearAllPools();
            foreach (var (name, sql) in new[] { ("no listing", ""), ("standalone", alone), ("INSERT EXEC", keep), ("in a transaction", inside), ("script db/27", "db27") })
            {
                // People work without a pause while the listing runs: book, correct, verify, approve, record a result, correct after approval, cancel.
                var stop = new CancellationTokenSource(); var waits = new System.Collections.Concurrent.ConcurrentBag<(string Step, double Ms, int Status)>();
                async Task<Res> Timed(string step, Func<Task<Res>> call) { var sw = Stopwatch.StartNew(); var r = await call(); waits.Add((step, sw.Elapsed.TotalMilliseconds, (int)r.Status)); return r; }
                async Task Work()
                {
                    while (!stop.IsCancellationRequested)
                    {
                        var b = await Timed("book", () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rework, R76Fault(f.Model, 1))); if ((int)b.Status != 201) continue;
                        var id = b.Body.GetProperty("submission").GetProperty("submissionId").GetGuid();
                        await Timed("result", () => Decide(f.SupA, id, 1, Decisions.ReworkPass, "synthetic: passed"));
                        await Timed("verify", () => Decide(f.SupA, id, 1, Decisions.Verify)); await Timed("approve", () => Decide(f.Pqm, id, 1, Decisions.Approve));
                        var a = await Timed("correct", () => Submit(f.SupB, "MC-LINE", d, "A", RegisterKinds.Rework, R76Fault(f.Model, 1) with { Remarks = "again" }, amends: id, reason: "synthetic"));
                        if ((int)a.Status == 201) await Timed("approve", () => Decide(f.Pqm, a.Body.GetProperty("submission").GetProperty("submissionId").GetGuid(), 1, Decisions.Approve));
                    }
                }
                const string dead = "SELECT CAST(SUM(cntr_value) AS bigint) FROM sys.dm_os_performance_counters WHERE counter_name LIKE N'Number of Deadlocks/sec%'";
                var before = await SqlFixture.Scalar<long>(F.MasterCs, dead); var times = new List<double>(); long reads = 0, cpu = 0, grant = 0; var same = true; var n = 0;
                var work = Task.WhenAll(Work(), Work(), Work());
                await Task.Delay(300, TestContext.Current.CancellationToken);
                for (var i = 0; i < repeat; i++)
                {
                    var sw = Stopwatch.StartNew();
                    if (sql.Length == 0) await Task.Delay(1500, TestContext.Current.CancellationToken);
                    else if (sql == "db27") await SqlFixture.RunScripts(F.MasterCs, "27_upgrade_master_register_r67");
                    else { var rows = await ListAsync(F.MasterCs, sql); n = rows.Count; first ??= rows; same &= first.SequenceEqual(rows); }
                    times.Add(sw.Elapsed.TotalMilliseconds);
                    await Task.Delay(200, TestContext.Current.CancellationToken);
                }
                stop.Cancel(); await work;
                if (sql.Length > 0)
                {
                    await using var c = new SqlConnection(F.MasterCs); await c.OpenAsync();
                    await using var q = new SqlCommand("SELECT TOP (1) last_logical_reads, last_worker_time / 1000, ISNULL((SELECT MAX(max_grant_kb) FROM sys.dm_exec_query_stats q WHERE q.sql_handle = p.sql_handle), 0) FROM sys.dm_exec_procedure_stats p WHERE p.database_id = DB_ID() AND p.object_id = OBJECT_ID(N'qa.RegisterUnresolvedBindings') ORDER BY last_execution_time DESC", c);
                    await using var rd = await q.ExecuteReaderAsync(); if (await rd.ReadAsync()) { reads = rd.GetInt64(0); cpu = rd.GetInt64(1); grant = rd.GetInt64(2); }
                }
                var w = waits.Select(x => x.Ms).Order().ToArray();
                lines.Add(new { bookings = total, amends, snapshot, rcsi, mode = name, rows = n, sameRows = same, medianMs = Math.Round(times.Order().ElementAt(times.Count / 2)), minMs = Math.Round(times.Min()), maxMs = Math.Round(times.Max()),
                    logicalReads = reads, cpuMs = cpu, grantKB = grant, writes = w.Length, writeMedianMs = Math.Round(w[w.Length / 2]), writeLongestMs = Math.Round(w[^1]), longestStep = waits.MaxBy(x => x.Ms).Step,
                    refused = waits.Where(x => x.Status is not (200 or 201)).GroupBy(x => x.Status).ToDictionary(g => g.Key.ToString(), g => g.Count()), deadlocks = await SqlFixture.Scalar<long>(F.MasterCs, dead) - before });
                await File.WriteAllTextAsync(path, JsonSerializer.Serialize(lines, new JsonSerializerOptions { WriteIndented = true }) + "\n");
                Assert.True(same, name + ": the rows differ");
            }
        }
        Assert.True(first!.Count > 0);
    }
}
