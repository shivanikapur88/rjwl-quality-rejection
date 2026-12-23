using System.Data.Common;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Quality.Core.Entities;
using Quality.Core.Services;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R61: Astra's review of R60, database scripts and readiness. db/21 checks before it changes anything and keeps everything in one
/// transaction (M3); readiness and the shift-calendar cache use the instant the S1/S2 day of the cutover starts (M4); db/23's index
/// is checked for its keys and exact filter, and a runner that carries on after a failed batch cannot apply db/23 after a failed
/// prerequisite (M5). Each script test uses a scratch database of its own. Synthetic rows only.
/// </summary>
public sealed partial class RegisterTests
{
    private static readonly TimeZoneInfo R61Ist = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private static readonly DateOnly R61Cut = new(2034, 7, 1);
    private static DateTimeOffset R61At(DateOnly d, int h, int m, int s = 0) =>
        new(TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(new TimeOnly(h, m, s)), R61Ist), TimeSpan.Zero);

    private async Task<string> R61ScratchAsync(string suffix, params string[] scripts)
    {
        var name = F.Prefix + "_" + suffix;
        await using (var c = new SqlConnection(SqlFixture.Server)) { await c.OpenAsync(); await SqlFixture.Exec(c, $"CREATE DATABASE [{name}]"); }
        var cs = new SqlConnectionStringBuilder(SqlFixture.Server) { InitialCatalog = name }.ConnectionString;
        await SqlFixture.RunScripts(cs, scripts);
        return cs;
    }

    private static async Task R61DropAsync(string cs)
    {
        var name = new SqlConnectionStringBuilder(cs).InitialCatalog;
        SqlConnection.ClearAllPools();
        await using var c = new SqlConnection(SqlFixture.Server);
        await c.OpenAsync();
        await SqlFixture.Exec(c, $"IF DB_ID('{name}') IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END");
    }

    /// <summary>A runner that CARRIES ON after a failed batch (sqlcmd without -b, SSMS): splits on GO and runs every batch, keeping
    /// the error numbers and the PRINTed messages.</summary>
    private static async Task<(List<int> Errors, List<string> Messages)> R61RunContinuingAsync(string cs, string script)
    {
        var (errors, messages) = (new List<int>(), new List<string>());
        await using var c = new SqlConnection(cs);
        c.InfoMessage += (_, e) => messages.Add(e.Message);
        await c.OpenAsync();
        foreach (var batch in Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase).Where(b => b.Trim().Length > 0))
            try { await SqlFixture.Exec(c, batch); }
            catch (SqlException ex) { errors.Add(ex.Number); }
        return (errors, messages);
    }

    private static Task<string> R61ScriptAsync(string name) => File.ReadAllTextAsync(Path.Combine(SqlFixture.DbDir, name + ".sql"));

    /// <summary>Everything db/21 may touch: the shift rows, the table's constraints (with definitions) and its indexes (keys, order,
    /// uniqueness and filter).</summary>
    private static async Task<string> R61ShiftStateAsync(string cs)
    {
        static string Flat(List<object[]> rows) => string.Join("\n", rows.Select(r => string.Join("|", r.Select(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)))));
        var rows = await SqlFixture.Rows(cs, "SELECT Id, ShiftCode, ShiftName, CONVERT(char(8), StartTime, 108), SortOrder, IsActive FROM qa.ShiftDefinitions ORDER BY Id");
        var constraints = await SqlFixture.Rows(cs, """
            SELECT o.name, o.type, ISNULL(cc.definition, N''), ISNULL(dc.definition, N''), ISNULL(CAST(cc.is_disabled AS int), 0)
            FROM sys.objects o LEFT JOIN sys.check_constraints cc ON cc.object_id = o.object_id LEFT JOIN sys.default_constraints dc ON dc.object_id = o.object_id
            WHERE o.parent_object_id = OBJECT_ID(N'qa.ShiftDefinitions') ORDER BY o.name
            """);
        var indexes = await SqlFixture.Rows(cs, """
            SELECT i.name, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, i.has_filter, ISNULL(i.filter_definition, N''), i.is_disabled,
                   ISNULL((SELECT STRING_AGG(c.name + CASE WHEN ic.is_descending_key = 1 THEN N' DESC' ELSE N'' END, N',') WITHIN GROUP (ORDER BY ic.key_ordinal)
                           FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                           WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0), N'')
            FROM sys.indexes i WHERE i.object_id = OBJECT_ID(N'qa.ShiftDefinitions') AND i.index_id > 0 ORDER BY i.name
            """);
        return "rows:\n" + Flat(rows) + "\nconstraints:\n" + Flat(constraints) + "\nindexes:\n" + Flat(indexes);
    }

    /// <summary>M3: db/21 runs every check before its first change and keeps every change, the unique rules included, in one
    /// transaction. A forced 50211 (a code with a space), 50210 (S2 before S1), 50212 (a wrong result after the changes) and an
    /// error of the database itself half-way (a CHECK constraint refusing S2) leave the rows, constraints and indexes exactly as they
    /// were, also under a runner that carries on after a failed batch. The real run and a rerun still give S1/S2.</summary>
    [Fact]
    public async Task R61_M3_db21_failures_leave_shift_rows_constraints_and_indexes_unchanged()
    {
        if (SqlFixture.Server is null) return;
        var cs = await R61ScratchAsync("S21c", "01_master_schema", "08_upgrade_master_review_fixes", "11_upgrade_master_shifts_corrections");
        try
        {
            var script = await R61ScriptAsync("21_shifts_s1_s2_TEMPLATE");
            var abc = await R61ShiftStateAsync(cs);
            Assert.Contains("UQ_ShiftDefinitions_Start", abc);
            Assert.DoesNotContain("UX_ShiftDefinitions_ActiveStart", abc);

            async Task FailsUnchanged(string text, int number)
            {
                var before = await R61ShiftStateAsync(cs);
                var (errors, messages) = await R61RunContinuingAsync(cs, text);
                Assert.Equal([number], errors);
                Assert.DoesNotContain(messages, m => m.Contains("db/21 completed", StringComparison.Ordinal));
                Assert.Equal(before, await R61ShiftStateAsync(cs));
            }

            // 50211: a shift code with a space (switched off, so it blocks nothing else)
            await SqlFixture.Scalar<int>(cs, "INSERT INTO qa.ShiftDefinitions (ShiftCode, ShiftName, StartTime, SortOrder, IsActive) VALUES (N' X', N'Synthetic', '03:00', 9, 0); SELECT 1");
            await FailsUnchanged(script, 50211);
            await SqlFixture.Scalar<int>(cs, "DELETE FROM qa.ShiftDefinitions WHERE ShiftCode = N' X'; SELECT 1");
            Assert.Equal(abc, await R61ShiftStateAsync(cs));

            // 50210: S2 before S1
            var early = script.Replace("@S2 time(0) = '18:00'", "@S2 time(0) = '05:00'", StringComparison.Ordinal);
            Assert.NotEqual(script, early);
            await FailsUnchanged(early, 50210);

            // 50212: the result is checked after the unique rules were changed and the rows written; all of it is undone
            var wrongOrder = script.Replace("UPDATE qa.ShiftDefinitions SET StartTime = @S2, SortOrder = 2, IsActive = 1 WHERE ShiftCode = N'S2';",
                "UPDATE qa.ShiftDefinitions SET StartTime = @S2, SortOrder = 3, IsActive = 1 WHERE ShiftCode = N'S2';", StringComparison.Ordinal);
            Assert.NotEqual(script, wrongOrder);
            await FailsUnchanged(wrongOrder, 50212);

            // another failure half-way: the database refuses the S2 row (547) after the constraints were dropped and S1 written
            await SqlFixture.Scalar<int>(cs, "ALTER TABLE qa.ShiftDefinitions ADD CONSTRAINT CK_R61_NoS2 CHECK (ShiftCode <> N'S2'); SELECT 1");
            await FailsUnchanged(script, 547);
            await SqlFixture.Scalar<int>(cs, "ALTER TABLE qa.ShiftDefinitions DROP CONSTRAINT CK_R61_NoS2; SELECT 1");
            Assert.Equal(abc, await R61ShiftStateAsync(cs));

            // the real run, then a rerun (idempotent): S1/S2, the active-only unique indexes in place of the old constraints
            var messages = await SqlFixture.RunScriptMessages(cs, "21_shifts_s1_s2_TEMPLATE");
            Assert.Contains(messages, m => m.Contains("db/21 completed", StringComparison.Ordinal));
            var s1s2 = await R61ShiftStateAsync(cs);
            Assert.Contains("S1|Shift S1|06:00:00|1|True", s1s2);
            Assert.Contains("S2|Shift S2|18:00:00|2|True", s1s2);
            Assert.Contains("UX_ShiftDefinitions_ActiveStart|NONCLUSTERED|True|False|False|True|([IsActive]=(1))|False|StartTime", s1s2);
            Assert.Contains("UX_ShiftDefinitions_ActiveSort|NONCLUSTERED|True|False|False|True|([IsActive]=(1))|False|SortOrder", s1s2);
            Assert.DoesNotContain("UQ_ShiftDefinitions_Start", s1s2);
            Assert.DoesNotContain("UQ_ShiftDefinitions_Sort", s1s2);
            var (rerunErrors, _) = await R61RunContinuingAsync(cs, script);
            Assert.Empty(rerunErrors);
            Assert.Equal(s1s2, await R61ShiftStateAsync(cs));
        }
        finally { await R61DropAsync(cs); }
    }

    private static async Task<List<string>> R61MissingAsync(string cs)
    {
        var readiness = (string)typeof(Quality.Api.Controllers.HealthController).GetField("RegisterGrantsSql", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        var list = new List<string>();
        await using var c = new SqlConnection(cs); await c.OpenAsync();
        await using var cmd = new SqlCommand(readiness, c);
        await using var rd = await cmd.ExecuteReaderAsync();
        while (await rd.ReadAsync()) if (rd.GetString(0).Contains("(db/2", StringComparison.Ordinal) && !rd.GetString(0).Contains("(db/29)", StringComparison.Ordinal) && !rd.GetString(0).Contains("(db/24)", StringComparison.Ordinal) && !rd.GetString(0).Contains("(db/25)", StringComparison.Ordinal) && !rd.GetString(0).Contains("(db/26)", StringComparison.Ordinal) && !rd.GetString(0).Contains("(db/27)", StringComparison.Ordinal)) list.Add(rd.GetString(0)); // db/24 to db/27 are not run on these scratch databases
        return list;
    }

    /// <summary>R124: db/29 before the register tables exist stops (52901), changes nothing and says so; after them it completes.</summary>
    [Fact]
    public async Task R124_db29_says_whether_it_completed()
    {
        if (SqlFixture.Server is null) return;
        var cs = await R61ScratchAsync("R124Pre", "01_master_schema", "03_seed_reference", "04_seed_phenomena", "08_upgrade_master_review_fixes", "11_upgrade_master_shifts_corrections",
            "13_upgrade_master_production_counts", "16_upgrade_master_login_known_clients", "17_upgrade_master_phenomenon_report_class", "18_upgrade_master_analysis_datasets");
        try
        {
            const string version = "SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script = N'29_upgrade_master_register_r124'";
            var script = await R61ScriptAsync("29_upgrade_master_register_r124");
            var (errors, messages) = await R61RunContinuingAsync(cs, script);
            Assert.Equal([52901], errors); Assert.Equal(0, await SqlFixture.Scalar<int>(cs, version));
            Assert.Contains(messages, m => m.Contains("did NOT complete", StringComparison.Ordinal)); Assert.DoesNotContain(messages, m => m.Contains("completed. Run 15", StringComparison.Ordinal));
            await SqlFixture.RunScripts(cs, "19_upgrade_master_shopfloor_register");
            for (var run = 0; run < 2; run++)
            {
                (errors, messages) = await R61RunContinuingAsync(cs, script);
                Assert.Empty(errors); Assert.Equal(1, await SqlFixture.Scalar<int>(cs, version));
                Assert.Contains(messages, m => m.Contains("completed. Run 15", StringComparison.Ordinal)); Assert.DoesNotContain(messages, m => m.Contains("did NOT complete", StringComparison.Ordinal));
            }
        }
        finally { await R61DropAsync(cs); }
    }

    /// <summary>M5: a missing db/22 stops db/23 at its prerequisite (50040), and a runner that carries on after the failed batch
    /// changes nothing: no index, no group table, no trigger, no SchemaVersions row, and it says the script did not complete.</summary>
    [Fact]
    public async Task R61_M5_db23_after_a_failed_prerequisite_changes_nothing_under_a_runner_that_carries_on()
    {
        if (SqlFixture.Server is null) return;
        var cs = await R61ScratchAsync("R61Pre", "01_master_schema", "03_seed_reference", "04_seed_phenomena", "08_upgrade_master_review_fixes",
            "11_upgrade_master_shifts_corrections", "13_upgrade_master_production_counts", "16_upgrade_master_login_known_clients",
            "17_upgrade_master_phenomenon_report_class", "18_upgrade_master_analysis_datasets", "19_upgrade_master_shopfloor_register", "20_upgrade_master_register_verification");
        try
        {
            Task<int> Count(string sql) => SqlFixture.Scalar<int>(cs, sql);
            const string index = "SELECT COUNT(*) FROM sys.indexes WHERE name = N'UX_RegisterDecisions_OneOutcome'";
            const string table = "SELECT COUNT(*) FROM sys.tables WHERE name = N'RegisterDecisionGroups'";
            const string trigger = "SELECT COUNT(*) FROM sys.triggers WHERE name = N'TR_RegisterDecisionGroups_AppendOnly'";
            const string version = "SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script = N'23_upgrade_master_register_r60'";
            var (errors, messages) = await R61RunContinuingAsync(cs, await R61ScriptAsync("23_upgrade_master_register_r60"));
            Assert.Equal([50040], errors);
            Assert.Equal((0, 0, 0, 0), (await Count(index), await Count(table), await Count(trigger), await Count(version)));
            Assert.Contains(messages, m => m.Contains("did NOT complete", StringComparison.Ordinal));
            Assert.DoesNotContain(messages, m => m.Contains("completed. Run 15", StringComparison.Ordinal));
            // after db/22 the same script completes
            Assert.True((await SqlFixture.RunScriptMessages(cs, "22_upgrade_master_register_r59")).Any(m => m.Contains("completed", StringComparison.Ordinal)));
            var (errors2, messages2) = await R61RunContinuingAsync(cs, await R61ScriptAsync("23_upgrade_master_register_r60"));
            Assert.Empty(errors2);
            Assert.Contains(messages2, m => m.Contains("completed. Run 15", StringComparison.Ordinal));
            Assert.DoesNotContain(messages2, m => m.Contains("did NOT complete", StringComparison.Ordinal));
            Assert.Equal((1, 1, 1, 1), (await Count(index), await Count(table), await Count(trigger), await Count(version)));
            Assert.Empty(await R61MissingAsync(cs));
        }
        finally { await R61DropAsync(cs); }
    }

    /// <summary>M5: readiness checks the one-outcome index for its keys (SubmissionId, VersionNo, ascending) and its exact filter, as
    /// it checks the signer index of db/20; each wrong index is reported, db/23 rebuilds it, and a rerun keeps a correct one.</summary>
    [Fact]
    public async Task R61_M5_a_wrong_one_outcome_index_is_reported_by_readiness_and_repaired_by_db23()
    {
        if (SqlFixture.Server is null) return;
        var cs = await R61ScratchAsync("R61Idx", "01_master_schema", "03_seed_reference", "04_seed_phenomena", "08_upgrade_master_review_fixes",
            "11_upgrade_master_shifts_corrections", "13_upgrade_master_production_counts", "16_upgrade_master_login_known_clients",
            "17_upgrade_master_phenomenon_report_class", "18_upgrade_master_analysis_datasets", "19_upgrade_master_shopfloor_register",
            "20_upgrade_master_register_verification", "22_upgrade_master_register_r59", "23_upgrade_master_register_r60");
        try
        {
            const string oneOutcome = "qa.RegisterDecisions UX_RegisterDecisions_OneOutcome (db/23)";
            static bool Completed(List<string> m) => m.Any(x => x.Contains("completed. Run 15", StringComparison.Ordinal)) && !m.Any(x => x.Contains("did NOT complete", StringComparison.Ordinal));
            const string keys = """
                SELECT STRING_AGG(c.name + CASE WHEN ic.is_descending_key = 1 THEN N' DESC' ELSE N'' END, N',') WITHIN GROUP (ORDER BY ic.key_ordinal)
                FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0
                JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE i.name = N'UX_RegisterDecisions_OneOutcome'
                """;
            const string filter = "SELECT filter_definition FROM sys.indexes WHERE name = N'UX_RegisterDecisions_OneOutcome'";
            Assert.Empty(await R61MissingAsync(cs));
            // a rerun keeps the correct index (a fill factor set on it survives; a rebuilt one would come back with the default)
            await SqlFixture.Scalar<int>(cs, "ALTER INDEX UX_RegisterDecisions_OneOutcome ON qa.RegisterDecisions REBUILD WITH (FILLFACTOR = 90); SELECT 1");
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "23_upgrade_master_register_r60")));
            Assert.Equal(90, await SqlFixture.Scalar<int>(cs, "SELECT CAST(fill_factor AS int) FROM sys.indexes WHERE name = N'UX_RegisterDecisions_OneOutcome'"));
            // the same filter with its values the other way round is accepted as it is
            await SqlFixture.Scalar<int>(cs, "DROP INDEX UX_RegisterDecisions_OneOutcome ON qa.RegisterDecisions; CREATE UNIQUE INDEX UX_RegisterDecisions_OneOutcome ON qa.RegisterDecisions (SubmissionId, VersionNo) WHERE Decision IN (N'ReworkFail', N'ReworkPass'); SELECT 1");
            Assert.Empty(await R61MissingAsync(cs));
            foreach (var wrong in new[]
            {
                "(VersionNo, SubmissionId) WHERE Decision IN (N'ReworkPass', N'ReworkFail')",          // keys in the wrong order
                "(SubmissionId, VersionNo DESC) WHERE Decision IN (N'ReworkPass', N'ReworkFail')",     // a descending key
                "(SubmissionId DESC, VersionNo) WHERE Decision IN (N'ReworkPass', N'ReworkFail')",
                "(SubmissionId) WHERE Decision IN (N'ReworkPass', N'ReworkFail')",                     // a key missing
                "(SubmissionId, VersionNo, DecidedBy) WHERE Decision IN (N'ReworkPass', N'ReworkFail')",   // a key too many
                "(SubmissionId, VersionNo) WHERE Decision IN (N'Rework Pass', N'ReworkFail')",         // a quoted value not as written
                "(SubmissionId, VersionNo) WHERE Decision IN (N'ReworkPass', N'ReworkFail', N'Void')", // a value too many
                "(SubmissionId, VersionNo) WHERE Decision = N'ReworkPass'",                            // one kind only
            })
            {
                await SqlFixture.Scalar<int>(cs, "DROP INDEX UX_RegisterDecisions_OneOutcome ON qa.RegisterDecisions; CREATE UNIQUE INDEX UX_RegisterDecisions_OneOutcome ON qa.RegisterDecisions " + wrong + "; SELECT 1");
                Assert.Equal([oneOutcome], await R61MissingAsync(cs));
                Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "23_upgrade_master_register_r60")), wrong);
                Assert.Empty(await R61MissingAsync(cs));
                Assert.Equal("SubmissionId,VersionNo", await SqlFixture.Scalar<string>(cs, keys));
                Assert.Equal("([Decision] IN (N'ReworkPass', N'ReworkFail'))", await SqlFixture.Scalar<string>(cs, filter));
            }
            Assert.Equal(1, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script = N'23_upgrade_master_register_r60'"));
        }
        finally { await R61DropAsync(cs); }
    }

    /// <summary>Reviewer note: the API does not start with a malformed Reports:SettingNotRejectionFrom, and says which key is wrong.</summary>
    [Fact]
    public async Task R61_a_malformed_SettingNotRejectionFrom_stops_the_API_at_start_up()
    {
        if (SqlFixture.Server is null) return;
        await using var app = F.CreateFactory(new Dictionary<string, string?> { ["Reports:SettingNotRejectionFrom"] = "07/12/2026" });
        var ex = Assert.Throws<InvalidOperationException>(() => app.CreateClient());
        Assert.StartsWith("Reports:SettingNotRejectionFrom = '07/12/2026' is not a date in the form yyyy-MM-dd", ex.Message, StringComparison.Ordinal);
    }

    private sealed class R61FixedShifts(ShiftCalendar calendar) : IShiftCalendarProvider
    {
        public Task<ShiftCalendar> GetAsync() => Task.FromResult(calendar);
    }

    /// <summary>M4: readiness compares the clock with the instant the S1/S2 day of Register:ShiftCutover starts (06:00 plant time),
    /// not with the production date of the calendar in use. A legacy calendar whose day starts at 08:00 is still "ok" just before
    /// 06:00 of the cutover day and "not_s1_s2" from 06:00 (R60 said "ok" until 08:00); S1/S2 already active just before 06:00 is
    /// the "ran early" warning, and from 06:00 is right.</summary>
    [Fact]
    public async Task R61_M4_readiness_uses_the_cutover_instant_with_a_legacy_calendar_starting_at_08_00()
    {
        if (SqlFixture.Server is null) return;
        var legacy = new ShiftCalendar(
        [
            new ShiftDefinition { ShiftCode = "A", ShiftName = "Shift A", StartTime = new(8, 0), SortOrder = 1 },
            new ShiftDefinition { ShiftCode = "B", ShiftName = "Shift B", StartTime = new(16, 0), SortOrder = 2 },
            new ShiftDefinition { ShiftCode = "C", ShiftName = "Shift C", StartTime = new(0, 0), SortOrder = 3 },
        ], R61Ist);
        async Task<List<(string Shifts, bool Early)>> Probe(ShiftCalendar calendar, params DateTimeOffset[] instants)
        {
            var clock = new Clock(instants[0]);
            await using var app = F.CreateFactory(new Dictionary<string, string?> { ["Register:ShiftCutover"] = R61Cut.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) })
                .WithWebHostBuilder(b => b.ConfigureTestServices(s =>
                {
                    s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock);
                    s.RemoveAll<IShiftCalendarProvider>(); s.AddSingleton<IShiftCalendarProvider>(new R61FixedShifts(calendar));
                }));
            var http = app.CreateClient();
            var seen = new List<(string, bool)>();
            foreach (var at in instants)   // ascending and at least 10 s apart: each request is a new probe, not the cached answer
            {
                clock.Now = at;
                var r = await Get(http, "/api/health/ready");
                Assert.True(r.Status is HttpStatusCode.OK or HttpStatusCode.ServiceUnavailable, r.ToString());
                seen.Add((r.Body.GetProperty("components").GetProperty("shifts").GetString()!,
                    r.Body.GetProperty("warnings").EnumerateArray().Any(w => w.GetString()!.Contains("active before Register:ShiftCutover", StringComparison.Ordinal))));
            }
            return seen;
        }
        Assert.Equal([("ok", false), ("ok", false), ("not_s1_s2", false), ("not_s1_s2", false), ("not_s1_s2", false)],
            await Probe(legacy, R61At(R61Cut.AddDays(-1), 23, 0), R61At(R61Cut, 5, 59, 45), R61At(R61Cut, 6, 0), R61At(R61Cut, 7, 0), R61At(R61Cut, 8, 30)));
        var s1s2 = Quality.Core.Register.PlantShifts.Calendar(R61Ist);
        Assert.Equal([("ok", true), ("ok", false), ("ok", false)],
            await Probe(s1s2, R61At(R61Cut, 5, 59, 45), R61At(R61Cut, 6, 0), R61At(R61Cut, 7, 0)));
    }

    /// <summary>Counts the reads of the shift table and runs a step before or after each one (synthetic test hook).</summary>
    private sealed class R61ReadHook : DbCommandInterceptor
    {
        private int _reads;
        public int Reads => Volatile.Read(ref _reads);
        public Func<int, Task>? Before;
        public Action<int>? After;

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            var n = Interlocked.Increment(ref _reads);
            if (Before is not null) await Before(n);
            return result;
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            After?.Invoke(Reads);
            return ValueTask.FromResult(result);
        }
    }

    private static (Quality.Api.Infrastructure.ShiftCalendarProvider Provider, ServiceProvider Services) R61Provider(string cs, TimeProvider clock, R61ReadHook hook)
    {
        var services = new ServiceCollection();
        services.AddDbContext<Quality.Data.MasterDbContext>(o => o.UseSqlServer(cs).AddInterceptors(hook));
        var sp = services.BuildServiceProvider();
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Plant:TimeZoneId"] = "Asia/Kolkata", ["Register:ShiftCutover"] = R61Cut.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        }).Build();
        return (new Quality.Api.Infrastructure.ShiftCalendarProvider(sp.GetRequiredService<IServiceScopeFactory>(), cfg, clock,
            NullLogger<Quality.Api.Infrastructure.ShiftCalendarProvider>.Instance), sp);
    }

    /// <summary>M4: the shift-calendar cache. A read that finishes before the cutover instant is kept until that instant and then read
    /// again (R60). A read that STARTS before the instant and finishes after it (db/21 commits at 06:00, just after the read took the
    /// A/B/C rows) is not kept: the table is read again at once, so the first caller after the cutover already gets S1/S2, and that
    /// second read is kept for the usual 5 minutes.</summary>
    [Fact]
    public async Task R61_M4_a_shift_read_spanning_the_cutover_is_not_cached()
    {
        if (SqlFixture.Server is null) return;
        var cs = await R61ScratchAsync("R61Cal", "01_master_schema", "08_upgrade_master_review_fixes", "11_upgrade_master_shifts_corrections");
        static string Codes(ShiftCalendar c) => string.Join(",", c.Shifts.Select(s => s.ShiftCode));
        try
        {
            // control: a read wholly before the instant is kept until it, then the table is read again
            var clock = new Clock(R61At(R61Cut, 5, 56));   // within the 5 minutes of the cache at 05:59:59
            var hook = new R61ReadHook();
            var (provider, sp) = R61Provider(cs, clock, hook);
            await using (sp)
            {
                Assert.Equal("A,B,C", Codes(await provider.GetAsync()));
                clock.Now = R61At(R61Cut, 5, 59, 59);
                Assert.Equal("A,B,C", Codes(await provider.GetAsync()));
                Assert.Equal(1, hook.Reads);
                clock.Now = R61At(R61Cut, 6, 0);
                await provider.GetAsync();
                Assert.Equal(2, hook.Reads);
            }

            // the spanning read: it starts at 05:59:50 and the clock passes 06:00 while it runs; db/21 commits before the next read
            clock = new Clock(R61At(R61Cut, 5, 59, 50));
            hook = new R61ReadHook
            {
                After = n => { if (n == 1) clock.Now = R61At(R61Cut, 6, 0, 5); },
                Before = async n => { if (n == 2) await SqlFixture.RunScripts(cs, "21_shifts_s1_s2_TEMPLATE"); },
            };
            (provider, sp) = R61Provider(cs, clock, hook);
            await using (sp)
            {
                var first = await provider.GetAsync();
                Assert.Equal(2, hook.Reads);                    // the spanning read was discarded and the table read again
                Assert.Equal("S1,S2", Codes(first));            // R60 returned A,B,C here and kept it for 5 minutes
                Assert.False(provider.LastLoadFailed);
                clock.Now = R61At(R61Cut, 6, 4);
                Assert.Same(first, await provider.GetAsync());   // the second read is kept
                Assert.Equal(2, hook.Reads);
                clock.Now = R61At(R61Cut, 6, 5, 10);
                Assert.Equal("S1,S2", Codes(await provider.GetAsync()));   // 5 minutes later: read again as usual
                Assert.Equal(3, hook.Reads);
            }
        }
        finally { await R61DropAsync(cs); }
    }
}
