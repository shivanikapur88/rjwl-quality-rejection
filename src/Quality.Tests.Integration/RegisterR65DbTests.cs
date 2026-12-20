using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Quality.Core.Services;

namespace Quality.Tests.Integration;

/// <summary>
/// R65: Astra's review of R64. db/25 (the booking a rework result was recorded against) on scratch databases upgraded to db/24, run
/// as a runner that carries on after a failed batch; and the shift calendar's freshness after a failed read. Synthetic rows only.
/// </summary>
public sealed class RegisterR65DbTests(SqlFixture f) : SqlTest(f)
{
    private const string Marker = "SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script = N'25_upgrade_master_register_r65'";
    private const string Done = "completed. Run 15", NotDone = "did NOT complete";
    private const string Rule = "([EffectiveSubmissionId] IS NULL AND [EffectiveVersion] IS NULL OR [EffectiveSubmissionId] IS NOT NULL AND [EffectiveVersion] IS NOT NULL AND [EffectiveVersion]>=(1) AND ([Decision]=N'ReworkFail' OR [Decision]=N'ReworkPass'))";

    private async Task<string> ScratchAsync(string suffix)
    {
        var name = F.Prefix + "_R65" + suffix;
        await using (var c = new SqlConnection(SqlFixture.Server)) { await c.OpenAsync(); await SqlFixture.Exec(c, $"CREATE DATABASE [{name}]"); }
        var cs = new SqlConnectionStringBuilder(SqlFixture.Server) { InitialCatalog = name }.ConnectionString;
        await SqlFixture.RunScripts(cs, "01_master_schema", "03_seed_reference", "04_seed_phenomena", "08_upgrade_master_review_fixes",
            "11_upgrade_master_shifts_corrections", "13_upgrade_master_production_counts", "16_upgrade_master_login_known_clients",
            "17_upgrade_master_phenomenon_report_class", "18_upgrade_master_analysis_datasets", "19_upgrade_master_shopfloor_register",
            "20_upgrade_master_register_verification", "22_upgrade_master_register_r59", "23_upgrade_master_register_r60", "24_upgrade_master_register_r61");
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

    /// <summary>Runs db/25 as a runner that CARRIES ON after a failed batch; the error numbers and PRINTed messages are kept.</summary>
    private static async Task<(List<int> Errors, List<string> Messages)> RunDb25Async(string cs)
    {
        var (errors, messages) = (new List<int>(), new List<string>());
        var script = await File.ReadAllTextAsync(Path.Combine(SqlFixture.DbDir, "25_upgrade_master_register_r65.sql"));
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

    private static Task<string> StateAsync(string cs) => SqlFixture.Scalar<string>(cs, """
        SELECT CONCAT(
          (SELECT STRING_AGG(CONCAT(name, ':', TYPE_NAME(system_type_id), ':', is_nullable, ':', column_id), ',') FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name LIKE N'Effective%'), '|',
          (SELECT STRING_AGG(CONCAT(object_id, ':', definition, ':', is_disabled, ':', is_not_trusted, ':', CONVERT(nvarchar(30), modify_date, 126)), ',') FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Effective'), '|',
          (SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script = N'25_upgrade_master_register_r65'))
        """);

    /// <summary>
    /// db/25 on a database upgraded to db/24: it adds the two columns and the check exactly as SQL Server keeps it, writes its
    /// SchemaVersions row, and a rerun changes nothing. A check of another rule is replaced, a disabled one switched on WITH CHECK.
    /// </summary>
    [Fact]
    public async Task R65_db25_adds_the_binding_and_a_rerun_changes_nothing()
    {
        if (SqlFixture.Server is null) return;
        var cs = await ScratchAsync("Fresh");
        try
        {
            AssertCompleted(await RunDb25Async(cs));
            Assert.Equal(1, await SqlFixture.Scalar<int>(cs, Marker));
            Assert.Equal(Rule, await SqlFixture.Scalar<string>(cs, "SELECT definition FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Effective'"));
            var state = await StateAsync(cs);
            AssertCompleted(await RunDb25Async(cs));
            Assert.Equal(state, await StateAsync(cs));

            // another rule under the name is replaced; a disabled check is switched on with every row checked
            await Sql(cs, "ALTER TABLE qa.RegisterDecisions DROP CONSTRAINT CK_RegisterDecisions_Effective; ALTER TABLE qa.RegisterDecisions WITH CHECK ADD CONSTRAINT CK_RegisterDecisions_Effective CHECK (EffectiveVersion IS NULL OR EffectiveVersion >= 0)");
            AssertCompleted(await RunDb25Async(cs));
            Assert.Equal(Rule, await SqlFixture.Scalar<string>(cs, "SELECT definition FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Effective'"));
            await Sql(cs, "ALTER TABLE qa.RegisterDecisions NOCHECK CONSTRAINT CK_RegisterDecisions_Effective");
            AssertCompleted(await RunDb25Async(cs));
            Assert.Equal(0, await SqlFixture.Scalar<int>(cs, "SELECT CAST(is_disabled AS int) + CAST(is_not_trusted AS int) FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Effective'"));
        }
        finally { await DropAsync(cs); }
    }

    /// <summary>
    /// db/25 preflight: run before db/24 it stops with 50250; a column of that name with another type stops it with 50251 before any
    /// change, with no SchemaVersions row; nothing it cannot make right is ever marked done.
    /// </summary>
    [Fact]
    public async Task R65_db25_stops_before_any_change_when_it_cannot_make_the_result_right()
    {
        if (SqlFixture.Server is null) return;
        var cs = await ScratchAsync("Pre");
        try
        {
            await Sql(cs, "ALTER TABLE qa.RegisterDecisions ADD EffectiveVersion bigint NULL");
            var run = await RunDb25Async(cs);
            AssertFailed(run, 50251);
            Assert.Equal(0, await SqlFixture.Scalar<int>(cs, Marker));
            Assert.Equal(0, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'EffectiveSubmissionId'"));
            await Sql(cs, "ALTER TABLE qa.RegisterDecisions DROP COLUMN EffectiveVersion");
            AssertCompleted(await RunDb25Async(cs));

            await Sql(cs, "DROP TABLE qa.RegisterReservedGroupIds");   // as if db/24 had not run
            AssertFailed(await RunDb25Async(cs), 50250);
        }
        finally { await DropAsync(cs); }
    }

    private sealed class R65Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>Counts the reads of the shift table and can make one fail (synthetic test hook).</summary>
    private sealed class FailingRead : DbCommandInterceptor
    {
        private int _reads;
        public int Reads => Volatile.Read(ref _reads);
        public int FailOn;
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            var n = Interlocked.Increment(ref _reads);
            if (n == FailOn) throw new InvalidOperationException("synthetic: the shift table could not be read");
            return ValueTask.FromResult(result);
        }
    }

    /// <summary>
    /// Astra R64 M4: after a failed read the provider keeps the older good calendar for stamping, but the snapshot says so (IsStale),
    /// so no machine is checked against it; the next good read is current again. Each snapshot carries when its read started.
    /// </summary>
    [Fact]
    public async Task R65_M4_the_calendar_kept_after_a_failed_read_is_marked_stale()
    {
        if (SqlFixture.Server is null) return;
        var cs = await ScratchAsync("Cal");
        try
        {
            var clock = new R65Clock(new DateTimeOffset(2034, 10, 1, 4, 0, 0, TimeSpan.Zero));
            var hook = new FailingRead { FailOn = 2 };
            var services = new ServiceCollection();
            services.AddDbContext<Quality.Data.MasterDbContext>(o => o.UseSqlServer(cs).AddInterceptors(hook));
            await using var sp = services.BuildServiceProvider();
            var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Plant:TimeZoneId"] = "Asia/Kolkata" }).Build();
            var provider = new Quality.Api.Infrastructure.ShiftCalendarProvider(sp.GetRequiredService<IServiceScopeFactory>(), cfg, clock, NullLogger<Quality.Api.Infrastructure.ShiftCalendarProvider>.Instance);
            var day = new DateOnly(2034, 10, 1);

            var first = await provider.GetAsync();
            Assert.True(first.IsCurrentFor(day));
            Assert.Equal(clock.Now.UtcDateTime, first.ReadStartedUtc);
            clock.Now = clock.Now.AddMinutes(6);              // past the cache: read again, and this read fails
            var kept = await provider.GetAsync();
            Assert.Equal(2, hook.Reads);
            Assert.True(provider.LastLoadFailed);
            Assert.True(kept.IsStale);
            Assert.False(kept.IsFallback);
            Assert.False(kept.IsCurrentFor(day));
            Assert.Equal(first.ReadStartedUtc, kept.ReadStartedUtc);   // the copy is the earlier read's
            Assert.False(first.IsStale);                               // the snapshot handed out earlier is unchanged
            clock.Now = clock.Now.AddSeconds(16);             // a failed read is retried after 15 seconds
            var again = await provider.GetAsync();
            Assert.Equal(3, hook.Reads);
            Assert.False(provider.LastLoadFailed);
            Assert.True(again.IsCurrentFor(day));
        }
        finally { await DropAsync(cs); }
    }
}
