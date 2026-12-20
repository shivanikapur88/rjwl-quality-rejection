using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Quality.Tests.Integration;

/// <summary>
/// R62: Astra's review of R61, M5. db/24 checks its result (the route check switched on, trusted and of the expected rule; the
/// reserved group table with its primary key; the append-only trigger switched on) INSIDE its transaction and writes its
/// SchemaVersions row only after that check. What it can repair it repairs first; what it cannot rolls everything back with an
/// error and leaves no SchemaVersions row. Each test uses a scratch database of its own, upgraded to db/23, and runs db/24 as a
/// runner that carries on after a failed batch (sqlcmd without -b, SSMS). Synthetic rows only.
/// QR_TEST_DB24_SCRIPT (optional) names another copy of db/24 to run instead, for a before/after comparison.
/// </summary>
public sealed class RegisterR62DbTests(SqlFixture f) : SqlTest(f)
{
    private const string Marker = "SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script = N'24_upgrade_master_register_r61'";
    private const string Done = "completed. Run 15", NotDone = "did NOT complete";

    private static string ScriptPath => Environment.GetEnvironmentVariable("QR_TEST_DB24_SCRIPT") is { Length: > 0 } p
        ? p : Path.Combine(SqlFixture.DbDir, "24_upgrade_master_register_r61.sql");

    private async Task<string> ScratchAsync(string suffix)
    {
        var name = F.Prefix + "_R62" + suffix;
        await using (var c = new SqlConnection(SqlFixture.Server)) { await c.OpenAsync(); await SqlFixture.Exec(c, $"CREATE DATABASE [{name}]"); }
        var cs = new SqlConnectionStringBuilder(SqlFixture.Server) { InitialCatalog = name }.ConnectionString;
        await SqlFixture.RunScripts(cs, "01_master_schema", "03_seed_reference", "04_seed_phenomena", "08_upgrade_master_review_fixes",
            "11_upgrade_master_shifts_corrections", "13_upgrade_master_production_counts", "16_upgrade_master_login_known_clients",
            "17_upgrade_master_phenomenon_report_class", "18_upgrade_master_analysis_datasets", "19_upgrade_master_shopfloor_register",
            "20_upgrade_master_register_verification", "22_upgrade_master_register_r59", "23_upgrade_master_register_r60");
        return cs;
    }

    private static async Task DropAsync(string cs)
    {
        var name = new SqlConnectionStringBuilder(cs).InitialCatalog;
        SqlConnection.ClearAllPools();
        await using var c = new SqlConnection(SqlFixture.Server);
        await c.OpenAsync();
        await SqlFixture.Exec(c, $"IF DB_ID('{name}') IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END");
    }

    /// <summary>Runs db/24 as a runner that CARRIES ON after a failed batch: every batch is run; the error numbers and the PRINTed
    /// messages are kept.</summary>
    private static async Task<(List<int> Errors, List<string> Messages)> RunDb24Async(string cs)
    {
        var (errors, messages) = (new List<int>(), new List<string>());
        var script = await File.ReadAllTextAsync(ScriptPath);
        await using var c = new SqlConnection(cs);
        c.InfoMessage += (_, e) => messages.Add(e.Message);
        await c.OpenAsync();
        foreach (var batch in Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase).Where(b => b.Trim().Length > 0))
            try { await SqlFixture.Exec(c, batch); }
            catch (SqlException ex) { errors.Add(ex.Number); }
        return (errors, messages);
    }

    private static Task Sql(string cs, string sql) => SqlFixture.Scalar<int>(cs, sql + "; SELECT 1");

    private static void AssertCompleted((List<int> Errors, List<string> Messages) run)
    {
        Assert.Empty(run.Errors);
        Assert.Contains(run.Messages, m => m.Contains(Done, StringComparison.Ordinal));
        Assert.DoesNotContain(run.Messages, m => m.Contains(NotDone, StringComparison.Ordinal));
    }

    private static void AssertFailed((List<int> Errors, List<string> Messages) run, int number)
    {
        Assert.Equal([number], run.Errors);
        Assert.DoesNotContain(run.Messages, m => m.Contains(Done, StringComparison.Ordinal));
        Assert.Contains(run.Messages, m => m.Contains(NotDone, StringComparison.Ordinal));
    }

    /// <summary>Everything db/24 may touch: the Route column, the route check, the reserved table (columns, keys), the trigger
    /// (parent, switched on, events, definition), the number of reserved rows and the SchemaVersions row. Object ids and
    /// modification dates are included, so a rerun that rewrites anything shows.</summary>
    private static async Task<string> StateAsync(string cs)
    {
        static string Flat(List<object[]> rows) => string.Join("\n", rows.Select(r => string.Join("|", r.Select(v => v is DateTime d
            ? d.ToString("O", CultureInfo.InvariantCulture) : Convert.ToString(v, CultureInfo.InvariantCulture)))));
        var parts = new List<string>();
        foreach (var sql in new[]
        {
            "SELECT c.name, TYPE_NAME(c.system_type_id), c.max_length, c.is_nullable FROM sys.columns c WHERE c.object_id IN (OBJECT_ID(N'qa.RegisterVersions'), OBJECT_ID(N'qa.RegisterReservedGroupIds')) ORDER BY c.object_id, c.column_id",
            "SELECT OBJECT_NAME(parent_object_id), name, object_id, modify_date, is_disabled, is_not_trusted, definition FROM sys.check_constraints WHERE name = N'CK_RegisterVersions_Route'",
            "SELECT name, object_id, modify_date FROM sys.tables WHERE name = N'RegisterReservedGroupIds'",
            "SELECT i.name, i.is_primary_key, i.is_disabled, (SELECT STRING_AGG(c.name, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0) FROM sys.indexes i WHERE i.object_id = OBJECT_ID(N'qa.RegisterReservedGroupIds') ORDER BY i.index_id",
            "SELECT t.name, OBJECT_NAME(t.parent_id), t.object_id, t.modify_date, t.is_disabled, (SELECT STRING_AGG(e.type_desc, N',') WITHIN GROUP (ORDER BY e.type_desc) FROM sys.trigger_events e WHERE e.object_id = t.object_id), OBJECT_DEFINITION(t.object_id) FROM sys.triggers t WHERE t.name = N'TR_RegisterReservedGroupIds_AppendOnly'",
            "IF OBJECT_ID(N'qa.RegisterReservedGroupIds', N'U') IS NOT NULL EXEC (N'SELECT COUNT(*) FROM qa.RegisterReservedGroupIds') ELSE SELECT -1",
            "SELECT Script, AppliedAt FROM qa.SchemaVersions WHERE Script = N'24_upgrade_master_register_r61'",
        })
            parts.Add(Flat(await SqlFixture.Rows(cs, sql)));
        return string.Join("\n--\n", parts);
    }

    /// <summary>The objects db/24 creates, each as the API and this review need it.</summary>
    private static async Task AssertValidAsync(string cs)
    {
        Assert.Equal(1, await SqlFixture.Scalar<int>(cs, """
            SELECT COUNT(*) FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterVersions') AND name = N'CK_RegisterVersions_Route'
                AND is_disabled = 0 AND is_not_trusted = 0 AND definition = N'([Route] IS NULL OR ([Route]) collate Latin1_General_BIN2=N''HodResolution'' AND datalength([Route])=(26))'
            """));
        Assert.Equal(1, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterVersions') AND name = N'Route' AND TYPE_NAME(system_type_id) = N'nvarchar' AND max_length = 40 AND is_nullable = 1"));
        Assert.Equal("PK_RegisterReservedGroupIds|GroupId", await SqlFixture.Scalar<string>(cs, """
            SELECT i.name + N'|' + (SELECT STRING_AGG(c.name, N',') FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0)
            FROM sys.indexes i WHERE i.object_id = OBJECT_ID(N'qa.RegisterReservedGroupIds') AND i.is_primary_key = 1 AND i.is_disabled = 0
            """));
        Assert.Equal(1, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM sys.triggers WHERE object_id = OBJECT_ID(N'qa.TR_RegisterReservedGroupIds_AppendOnly') AND parent_id = OBJECT_ID(N'qa.RegisterReservedGroupIds') AND is_disabled = 0"));
        // the trigger works: a synthetic reserved number is refused an update and a delete (51908), then removed with the trigger
        // switched off for the moment, so the table is as it was
        var g = Guid.NewGuid();
        await SqlFixture.Scalar<int>(cs, "INSERT INTO qa.RegisterReservedGroupIds (GroupId) VALUES (@g); SELECT 1", ("@g", g));
        Assert.Equal(51908, (await Assert.ThrowsAsync<SqlException>(() => SqlFixture.Scalar<int>(cs, "DELETE FROM qa.RegisterReservedGroupIds WHERE GroupId = @g; SELECT 1", ("@g", g)))).Number);
        Assert.Equal(51908, (await Assert.ThrowsAsync<SqlException>(() => SqlFixture.Scalar<int>(cs, "UPDATE qa.RegisterReservedGroupIds SET ReservedAt = SYSUTCDATETIME() WHERE GroupId = @g; SELECT 1", ("@g", g)))).Number);
        await SqlFixture.Scalar<int>(cs, """
            BEGIN TRAN; DISABLE TRIGGER qa.TR_RegisterReservedGroupIds_AppendOnly ON qa.RegisterReservedGroupIds;
            DELETE FROM qa.RegisterReservedGroupIds WHERE GroupId = @g;
            ENABLE TRIGGER qa.TR_RegisterReservedGroupIds_AppendOnly ON qa.RegisterReservedGroupIds; COMMIT; SELECT 1
            """, ("@g", g));
        // a version with a Route the check refuses (written in a transaction that the refusal rolls back)
        var refused = await Assert.ThrowsAsync<SqlException>(() => Sql(cs, "SET XACT_ABORT ON; BEGIN TRANSACTION; " + StoreVersionSql + "; COMMIT TRANSACTION"));
        Assert.Equal(547, refused.Number);
        Assert.Contains("CK_RegisterVersions_Route", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1, await SqlFixture.Scalar<int>(cs, Marker));
    }

    /// <summary>Readiness (HealthController.RegisterGrantsSql) lines naming db/24.</summary>
    private static async Task<List<string>> ReadinessDb24Async(string cs)
    {
        var readiness = (string)typeof(Quality.Api.Controllers.HealthController).GetField("RegisterGrantsSql", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        var list = new List<string>();
        await using var c = new SqlConnection(cs); await c.OpenAsync();
        await using var cmd = new SqlCommand(readiness, c);
        await using var rd = await cmd.ExecuteReaderAsync();
        while (await rd.ReadAsync()) if (rd.GetString(0).Contains("(db/24)", StringComparison.Ordinal)) list.Add(rd.GetString(0));
        return list;
    }

    /// <summary>A synthetic user, booking and version whose Route (N'Other') the route check refuses.</summary>
    private const string StoreVersionSql = """
        DECLARE @u int, @s uniqueidentifier = NEWID();
        INSERT INTO qa.Users (EmployeeCode, Username, DisplayName, PasswordHash, RoleId) SELECT N'R62SYN', N'r62.synthetic', N'Synthetic R62', N'not-a-hash', MIN(Id) FROM qa.Roles;
        SET @u = SCOPE_IDENTITY();
        INSERT INTO qa.RegisterSubmissions (SubmissionId, Kind, StationCode, ShopId, ProductionDate, ShiftCode, CreatedBy, CreatedAt, Status, CurrentVersion)
        SELECT TOP (1) @s, N'Rejection', StationCode, ShopId, '2034-05-14', N'A', @u, SYSUTCDATETIME(), N'Submitted', 1 FROM qa.RegisterStations ORDER BY StationCode;
        INSERT INTO qa.RegisterVersions (SubmissionId, VersionNo, Payload, SubmittedBy, SubmittedAt, Route) VALUES (@s, 1, N'{}', @u, SYSUTCDATETIME(), N'Other')
        """;

    /// <summary>Stores that version while the route check is switched off.</summary>
    private static Task StoreRefusedRouteAsync(string cs) => Sql(cs, "SET XACT_ABORT ON; " + StoreVersionSql);

    /// <summary>(1) A fresh run on a database at db/23: no error, "completed", one SchemaVersions row, every object valid, and
    /// readiness reports nothing for db/24.</summary>
    [Fact]
    public async Task R62_M5_fresh_run_completes_writes_the_marker_and_every_object_is_valid()
    {
        var cs = await ScratchAsync("Fresh");
        try
        {
            Assert.Equal(0, await SqlFixture.Scalar<int>(cs, Marker));
            Assert.Single(await ReadinessDb24Async(cs));
            AssertCompleted(await RunDb24Async(cs));
            await AssertValidAsync(cs);
            Assert.Empty(await ReadinessDb24Async(cs));
        }
        finally { await DropAsync(cs); }
    }

    /// <summary>(2) A second run on an upgraded database changes nothing (the same objects, ids and modification dates, the same
    /// SchemaVersions row) and still completes, after running every check.</summary>
    [Fact]
    public async Task R62_M5_a_second_run_changes_nothing_and_still_completes()
    {
        var cs = await ScratchAsync("Rerun");
        try
        {
            AssertCompleted(await RunDb24Async(cs));
            var once = await StateAsync(cs);
            AssertCompleted(await RunDb24Async(cs));
            Assert.Equal(once, await StateAsync(cs));
            await AssertValidAsync(cs);
        }
        finally { await DropAsync(cs); }
    }

    /// <summary>(3) The route check of Astra's repro: present but switched off (NOCHECK) and so untrusted. Left by an earlier partial
    /// run (no SchemaVersions row yet), db/24 switches it on WITH CHECK before it writes the row; on an upgraded database (row
    /// present) a rerun repairs it the same way. R61 kept it switched off, wrote the row and only PRINTed "did NOT complete".</summary>
    [Fact]
    public async Task R62_M5_a_disabled_route_check_is_switched_on_and_trusted_before_the_marker_is_written()
    {
        var cs = await ScratchAsync("Nocheck");
        try
        {
            await Sql(cs, "ALTER TABLE qa.RegisterVersions ADD Route nvarchar(20) NULL");
            await Sql(cs, "ALTER TABLE qa.RegisterVersions WITH CHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK (Route IS NULL OR Route = N'HodResolution'); ALTER TABLE qa.RegisterVersions NOCHECK CONSTRAINT CK_RegisterVersions_Route");
            Assert.Equal(1, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM sys.check_constraints WHERE name = N'CK_RegisterVersions_Route' AND is_disabled = 1 AND is_not_trusted = 1"));
            AssertCompleted(await RunDb24Async(cs));
            await AssertValidAsync(cs);

            // upgraded database, the check switched off afterwards: readiness reports it, a rerun repairs it
            await Sql(cs, "ALTER TABLE qa.RegisterVersions NOCHECK CONSTRAINT CK_RegisterVersions_Route");
            Assert.Single(await ReadinessDb24Async(cs));
            AssertCompleted(await RunDb24Async(cs));
            await AssertValidAsync(cs);
            Assert.Empty(await ReadinessDb24Async(cs));
            // switched on but untrusted (WITH NOCHECK): the same
            await Sql(cs, "ALTER TABLE qa.RegisterVersions NOCHECK CONSTRAINT CK_RegisterVersions_Route; ALTER TABLE qa.RegisterVersions WITH NOCHECK CHECK CONSTRAINT CK_RegisterVersions_Route");
            Assert.Equal(1, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM sys.check_constraints WHERE name = N'CK_RegisterVersions_Route' AND is_disabled = 0 AND is_not_trusted = 1"));
            AssertCompleted(await RunDb24Async(cs));
            await AssertValidAsync(cs);
        }
        finally { await DropAsync(cs); }
    }

    /// <summary>(3) A route check of that name with another rule (it lets N'Other' through) is replaced by the expected one before the
    /// SchemaVersions row is written. R61 kept the wrong rule and even PRINTed "completed", as it is switched on and trusted.</summary>
    [Fact]
    public async Task R62_M5_a_route_check_of_another_rule_is_replaced_before_the_marker_is_written()
    {
        var cs = await ScratchAsync("Rule");
        try
        {
            await Sql(cs, "ALTER TABLE qa.RegisterVersions ADD Route nvarchar(20) NULL");
            await Sql(cs, "ALTER TABLE qa.RegisterVersions WITH CHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK (Route IS NULL OR Route IN (N'HodResolution', N'Other'))");
            AssertCompleted(await RunDb24Async(cs));
            await AssertValidAsync(cs);
            // R64 (Astra R63 M5): the expected rule (binary, by length) is kept as it is by a rerun
            var kept = await StateAsync(cs);
            AssertCompleted(await RunDb24Async(cs));
            Assert.Equal(kept, await StateAsync(cs));
        }
        finally { await DropAsync(cs); }
    }

    /// <summary>(3) Unrepairable: the route check is switched off over a stored version with Route = N'Other'. db/24 stops with 50241
    /// before any change (it changes no stored version): no SchemaVersions row, no reserved table, the check still switched off, and
    /// it says it did not complete.</summary>
    [Fact]
    public async Task R62_M5_a_stored_route_the_check_refuses_stops_with_50241_and_writes_no_marker()
    {
        var cs = await ScratchAsync("Refused");
        try
        {
            await Sql(cs, "ALTER TABLE qa.RegisterVersions ADD Route nvarchar(20) NULL");
            await Sql(cs, "ALTER TABLE qa.RegisterVersions WITH CHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK (Route IS NULL OR Route = N'HodResolution'); ALTER TABLE qa.RegisterVersions NOCHECK CONSTRAINT CK_RegisterVersions_Route");
            await StoreRefusedRouteAsync(cs);
            var before = await StateAsync(cs);
            AssertFailed(await RunDb24Async(cs), 50241);
            Assert.Equal(0, await SqlFixture.Scalar<int>(cs, Marker));
            Assert.Equal(before, await StateAsync(cs));
            Assert.Equal(1, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM qa.RegisterVersions WHERE Route = N'Other'"));
        }
        finally { await DropAsync(cs); }
    }

    /// <summary>(3) Unrepairable after the change: whatever db/24 repaired inside its transaction is rolled back with the error, and
    /// no SchemaVersions row is written. A Route column of another size (50242: the route check WAS switched on inside the
    /// transaction, and is switched off again afterwards); a reserved table whose primary key is not (GroupId) (50242); a trigger of
    /// that name on another table (the database's own 2110).</summary>
    [Fact]
    public async Task R62_M5_an_unrepairable_result_is_rolled_back_with_an_error_and_no_marker()
    {
        var cs = await ScratchAsync("Unfix");
        try
        {
            foreach (var (setup, number, teardown) in new[]
            {
                ("ALTER TABLE qa.RegisterVersions ADD Route nvarchar(5) NULL; EXEC (N'ALTER TABLE qa.RegisterVersions WITH NOCHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK (Route IS NULL OR Route = N''HodResolution''); ALTER TABLE qa.RegisterVersions NOCHECK CONSTRAINT CK_RegisterVersions_Route;')",
                 50242, "ALTER TABLE qa.RegisterVersions DROP CONSTRAINT CK_RegisterVersions_Route; ALTER TABLE qa.RegisterVersions DROP COLUMN Route"),
                ("CREATE TABLE qa.RegisterReservedGroupIds (GroupId uniqueidentifier NOT NULL, ReservedAt datetime2(3) NOT NULL CONSTRAINT DF_R62_At DEFAULT SYSUTCDATETIME(), CONSTRAINT PK_R62_Wrong PRIMARY KEY (GroupId, ReservedAt))",
                 50242, "DROP TABLE qa.RegisterReservedGroupIds"),
                ("CREATE TABLE qa.R62Other (Id int NOT NULL CONSTRAINT PK_R62Other PRIMARY KEY); EXEC (N'CREATE TRIGGER qa.TR_RegisterReservedGroupIds_AppendOnly ON qa.R62Other AFTER DELETE AS BEGIN SET NOCOUNT ON; END;')",
                 2110, "DROP TABLE qa.R62Other"),
            })
            {
                await Sql(cs, setup);
                var before = await StateAsync(cs);
                AssertFailed(await RunDb24Async(cs), number);
                Assert.Equal(0, await SqlFixture.Scalar<int>(cs, Marker));
                Assert.Equal(before, await StateAsync(cs));
                await Sql(cs, teardown);
            }
            // with nothing in the way, the same database completes
            AssertCompleted(await RunDb24Async(cs));
            await AssertValidAsync(cs);
        }
        finally { await DropAsync(cs); }
    }

    /// <summary>(4) The append-only trigger switched off (left by an earlier run, no SchemaVersions row): db/24 switches it on before it
    /// writes the row, and a delete is refused again (51908). R61's CREATE OR ALTER kept it switched off and wrote the row.</summary>
    [Fact]
    public async Task R62_M5_a_disabled_append_only_trigger_is_switched_on_before_the_marker_is_written()
    {
        var cs = await ScratchAsync("Trig");
        try
        {
            AssertCompleted(await RunDb24Async(cs));
            await Sql(cs, "DELETE FROM qa.SchemaVersions WHERE Script = N'24_upgrade_master_register_r61'; DISABLE TRIGGER qa.TR_RegisterReservedGroupIds_AppendOnly ON qa.RegisterReservedGroupIds");
            AssertCompleted(await RunDb24Async(cs));
            await AssertValidAsync(cs);
            // on an upgraded database (row present) a rerun switches it on as well
            await Sql(cs, "DISABLE TRIGGER qa.TR_RegisterReservedGroupIds_AppendOnly ON qa.RegisterReservedGroupIds");
            AssertCompleted(await RunDb24Async(cs));
            await AssertValidAsync(cs);
        }
        finally { await DropAsync(cs); }
    }

    /// <summary>R63 (Astra R62 M4): a route check whose literal differs from N'HodResolution' only by a space inside it (N'Hod Resolution')
    /// is another rule. R62 removed every space before comparing, the literal's too, so db/24 kept such a check and wrote its marker,
    /// and the first real HodResolution write then failed. Now the definition is compared as SQL Server keeps it: db/24 drops and adds
    /// the check again before its marker, and readiness reports the drifted check on an upgraded database until db/24 runs again.</summary>
    [Fact]
    public async Task R63_M4_a_route_check_with_a_space_inside_its_literal_is_replaced_and_reported()
    {
        var cs = await ScratchAsync("Space");
        try
        {
            await Sql(cs, "ALTER TABLE qa.RegisterVersions ADD Route nvarchar(20) NULL");
            await Sql(cs, "ALTER TABLE qa.RegisterVersions WITH CHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK (Route IS NULL OR Route = N'Hod Resolution')");
            AssertCompleted(await RunDb24Async(cs));
            await AssertValidAsync(cs);   // the canonical rule, and a HodResolution version is accepted
            await Sql(cs, "SET XACT_ABORT ON; BEGIN TRANSACTION; " + StoreVersionSql.Replace("N'Other'", "N'HodResolution'", StringComparison.Ordinal) + "; ROLLBACK TRANSACTION");
            Assert.Empty(await ReadinessDb24Async(cs));

            // upgraded database, the check replaced afterwards by the spaced literal (either order): readiness reports it, a rerun repairs it
            await Sql(cs, "ALTER TABLE qa.RegisterVersions DROP CONSTRAINT CK_RegisterVersions_Route; ALTER TABLE qa.RegisterVersions WITH CHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK (Route = N'Hod Resolution' OR Route IS NULL)");
            Assert.Single(await ReadinessDb24Async(cs));
            AssertCompleted(await RunDb24Async(cs));
            await AssertValidAsync(cs);
            Assert.Empty(await ReadinessDb24Async(cs));
            // R64 (Astra R63 M5): R61-R63's rule (either order) lets "hodresolution" and "HodResolution " through under the database's
            // case-insensitive collation: readiness reports it and a rerun replaces it with the exact-value rule
            foreach (var old in new[] { "Route IS NULL OR Route = N'HodResolution'", "Route = N'HodResolution' OR Route IS NULL" })
            {
                await Sql(cs, $"ALTER TABLE qa.RegisterVersions DROP CONSTRAINT CK_RegisterVersions_Route; ALTER TABLE qa.RegisterVersions WITH CHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK ({old})");
                Assert.Single(await ReadinessDb24Async(cs));
                AssertCompleted(await RunDb24Async(cs));
                await AssertValidAsync(cs);
                Assert.Empty(await ReadinessDb24Async(cs));
            }
        }
        finally { await DropAsync(cs); }
    }

    /// <summary>R64 (Astra R63 M5): a stored route that is "HodResolution" only to the database's case-insensitive collation, or only
    /// once trailing spaces are ignored, passed R63's preflight and check while the API reads the exact value only (so the version
    /// left the HOD's month-end queue). db/24 now stops with 50241 before any change, and the new check refuses such a value.</summary>
    [Theory]
    [InlineData("hodresolution")]
    [InlineData("HodResolution ")]
    [InlineData("HODRESOLUTION")]
    public async Task R64_M5_a_route_that_is_not_exactly_HodResolution_stops_db24_and_the_check_refuses_it(string route)
    {
        var cs = await ScratchAsync("Exact" + route.Trim().Length + (route.EndsWith(' ') ? "s" : "") + (route == route.ToUpperInvariant() ? "u" : "l"));
        try
        {
            // stored under R63's rule (which lets it through)
            await Sql(cs, "ALTER TABLE qa.RegisterVersions ADD Route nvarchar(20) NULL");
            await Sql(cs, "ALTER TABLE qa.RegisterVersions WITH CHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK (Route IS NULL OR Route = N'HodResolution')");
            await Sql(cs, "SET XACT_ABORT ON; " + StoreVersionSql.Replace("N'Other'", "N'" + route + "'", StringComparison.Ordinal).Replace("R62SYN", "R64PRE", StringComparison.Ordinal).Replace("r62.synthetic", "r64.pre", StringComparison.Ordinal));
            var before = await StateAsync(cs);
            AssertFailed(await RunDb24Async(cs), 50241);
            Assert.Equal(0, await SqlFixture.Scalar<int>(cs, Marker));
            Assert.Equal(before, await StateAsync(cs));

            // settled by the database owner (the exact value): db/24 completes; the new check refuses the value again
            // (test database only: the versions are append-only, so the owner's settlement is played with the trigger lifted for it)
            await Sql(cs, "DISABLE TRIGGER qa.TR_RegisterVersions_AppendOnly ON qa.RegisterVersions; UPDATE qa.RegisterVersions SET Route = N'HodResolution' WHERE Route IS NOT NULL; ENABLE TRIGGER qa.TR_RegisterVersions_AppendOnly ON qa.RegisterVersions");
            AssertCompleted(await RunDb24Async(cs));
            await AssertValidAsync(cs);
            Assert.Empty(await ReadinessDb24Async(cs));
            string Another(string r) => StoreVersionSql.Replace("N'Other'", "N'" + r + "'", StringComparison.Ordinal).Replace("R62SYN", "R64SYN", StringComparison.Ordinal).Replace("r62.synthetic", "r64.synthetic", StringComparison.Ordinal);
            var refused = await Assert.ThrowsAsync<SqlException>(() => Sql(cs, "SET XACT_ABORT ON; BEGIN TRANSACTION; " + Another(route) + "; COMMIT TRANSACTION"));
            Assert.Contains("CK_RegisterVersions_Route", refused.Message, StringComparison.Ordinal);
            await Sql(cs, "SET XACT_ABORT ON; BEGIN TRANSACTION; " + Another("HodResolution") + "; ROLLBACK TRANSACTION");
        }
        finally { await DropAsync(cs); }
    }
}
