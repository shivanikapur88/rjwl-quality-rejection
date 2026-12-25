using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R124: the HOLD register's cost. The answers must not depend on how many records there are per query: the number of
/// database commands is counted, which does not depend on the machine. With R124_MEASURE (a file) and R124_SIZES (for example
/// 1000,10000,50000; R124_RECORDS closed records are added each time) the same steps are timed. Synthetic bookings in databases of its own.</summary>
public sealed partial class RegisterTests
{
    private sealed class CommandCount : DbCommandInterceptor
    {
        private int _n; public int Take() => Interlocked.Exchange(ref _n, 0);
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<DbDataReader> r, CancellationToken t = default) { Interlocked.Increment(ref _n); return ValueTask.FromResult(r); }
    }

    [Fact]
    public async Task R124_the_hold_register_reads_many_records_with_the_same_commands_as_few()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync();
        await new RegisterTests(own).HoldRegisterCostAsync([100, 300], [20, 60], null, 1);
    }

    [Fact(Skip = Measuring.Off, SkipType = typeof(Measuring), SkipUnless = nameof(Measuring.R124_MEASURE))]
    public async Task R124_measure_the_hold_register()
    {
        var path = Environment.GetEnvironmentVariable("R124_MEASURE")!;
        var sizes = Environment.GetEnvironmentVariable("R124_SIZES")!.Split(',').Select(int.Parse).ToArray();
        await using var own = new SqlFixture(); await own.InitializeAsync();
        await new RegisterTests(own).HoldRegisterCostAsync(sizes, [.. sizes.Select(_ => int.Parse(Environment.GetEnvironmentVariable("R124_RECORDS") ?? "100"))], path, int.Parse(Environment.GetEnvironmentVariable("R124_REPEAT") ?? "7"));
    }

    /// <summary>Adds bookings in steps. Each step has closed HOLD records, confirmed ones whose approval did not close them, and new ones.</summary>
    private async Task HoldRegisterCostAsync(int[] bookings, int[] records, string? path, int repeat)
    {
        var d = new DateOnly(2036, 9, 17); var count = new CommandCount();
        await using var f = await FloorAsync(d, "R124P", 2, true, Trial100(), s => s.AddSingleton<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<Quality.Data.MasterDbContext>>(new Counted(count)));
        var (hold, tag, booking) = await HoldBookingAsync(f, d, "SYN-0");
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.Pqm, booking, 1, Decisions.Approve)).Status);
        Assert.NotEqual(JsonValueKind.Null, (await IssueAsync(f.SupA, hold)).GetProperty("finishedAt").ValueKind);
        var made = 1; var closed = 1; var lines = new List<object>(); var commands = new List<(int List, int Candidates, int Finish)>();
        for (var step = 0; step < bookings.Length; step++)
        {
            await CloneBookingsAsync([booking], bookings[step] - made); 
            // each copy gets a tag of its own, and the wanted number of records: closed, confirmed but left open, and unconfirmed
            await using (var c = new SqlConnection(F.MasterCs))
            {
                await c.OpenAsync();
                await using var cmd = new SqlCommand("""
                    SET NOCOUNT ON; SET XACT_ABORT ON;
                    DISABLE TRIGGER qa.TR_RegisterVersions_AppendOnly ON qa.RegisterVersions;
                    SELECT s.SubmissionId AS Id, ROW_NUMBER() OVER (ORDER BY s.SubmissionId) + @made AS n INTO #new FROM qa.RegisterSubmissions s
                        JOIN qa.RegisterVersions v ON v.SubmissionId = s.SubmissionId AND v.VersionNo = 1 WHERE s.SubmissionId <> @src AND v.Payload LIKE N'%"SYN-0"%';
                    UPDATE v SET Payload = REPLACE(v.Payload, N'"SYN-0"', N'"SYN-' + CONVERT(nvarchar(10), n.n) + N'"') FROM qa.RegisterVersions v JOIN #new n ON n.Id = v.SubmissionId;
                    ENABLE TRIGGER qa.TR_RegisterVersions_AppendOnly ON qa.RegisterVersions;
                    INSERT qa.RegisterIssue (Id, OwnerId, ShopId, Station, [Date], Shift, Machine, Ref, Issue, Created, Resolved, ResolvedBy, Cavity, ModelId, FinishedAt, FinishedBy, BookingId, EffectiveId, EffectiveVersion)
                    SELECT NEWID(), i.OwnerId, i.ShopId, i.Station, i.[Date], i.Shift, i.Machine, N'SYN-' + CONVERT(nvarchar(10), n.n), 8, i.Created,
                        CASE WHEN n.k <= @closed + 20 THEN i.Resolved END, CASE WHEN n.k <= @closed + 20 THEN i.ResolvedBy END, CASE WHEN n.k <= @closed + 20 THEN i.Cavity END, i.ModelId,
                        CASE WHEN n.k <= @closed THEN i.FinishedAt END, CASE WHEN n.k <= @closed THEN i.FinishedBy END,
                        CASE WHEN n.k <= @closed THEN n.Id END, CASE WHEN n.k <= @closed THEN n.Id END, CASE WHEN n.k <= @closed THEN 1 END
                    FROM (SELECT *, ROW_NUMBER() OVER (ORDER BY n) AS k FROM #new) n JOIN qa.RegisterIssue i ON i.Id = @hold WHERE n.k <= @closed + 25;
                    UPDATE STATISTICS qa.RegisterSubmissions; UPDATE STATISTICS qa.RegisterVersions;
                    """, c) { CommandTimeout = 600 };
                cmd.Parameters.AddWithValue("@made", made); cmd.Parameters.AddWithValue("@src", booking); cmd.Parameters.AddWithValue("@hold", hold); cmd.Parameters.AddWithValue("@closed", records[step]);
                await cmd.ExecuteNonQueryAsync();
            }
            made = bookings[step] > made ? bookings[step] : made; closed += records[step];
            var times = new Dictionary<string, List<double>>(); var used = new Dictionary<string, int>();
            async Task<T> Time<T>(string name, Func<Task<T>> run)
            {
                T v = default!; await run();
                for (var i = 0; i < repeat; i++) { count.Take(); var sw = Stopwatch.StartNew(); v = await run(); (times.TryGetValue(name, out var l) ? l : times[name] = []).Add(sw.Elapsed.TotalMilliseconds); used[name] = count.Take(); }
                return v;
            }
            var list = await Time("list", () => Get(f.SupA, "/api/register/issues"));
            Assert.True(list.Status == HttpStatusCode.OK, list.ToString());
            var rows = list.Body.EnumerateArray().ToArray();
            Assert.Equal(closed, rows.Count(r => r.GetProperty("finishedAt").ValueKind != JsonValueKind.Null));
            Assert.All(rows, r => Assert.False(r.GetProperty("requiresReconciliation").GetBoolean()));
            var waiting = rows.Where(r => r.GetProperty("closurePending").GetBoolean()).ToArray();
            Assert.Equal((step + 1) * 20, waiting.Length);
            var one = waiting[0].GetProperty("id").GetGuid();
            var found = await Time("candidates", () => Get(f.SupA, $"/api/register/issues/{one}/candidates"));
            var match = Assert.Single(found.Body.EnumerateArray());
            await Time("operator list", () => Get(f.OpM, "/api/register/issues"));
            commands.Add((used["list"], used["candidates"], used["operator list"]));
            lines.Add(new { bookings = made, records = rows.Length, closed, steps = times.ToDictionary(t => t.Key, t => new { commands = used[t.Key], medianMs = Math.Round(t.Value.Order().ElementAt(t.Value.Count / 2)), minMs = Math.Round(t.Value.Min()), maxMs = Math.Round(t.Value.Max()) }) });
        }
        if (path != null) await File.WriteAllTextAsync(path, JsonSerializer.Serialize(lines, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        else Assert.True(commands.Distinct().Count() == 1 && commands[0].List < 100, "commands per step: " + string.Join(", ", commands));
    }

    /// <summary>Every register list and report over one month of bookings: 60 in 100 rejections, 30 rework with a result, 10 approved
    /// corrections of different rejections. Writes the commands, times and sizes; only the answers are asserted.</summary>
    [Fact(Skip = Measuring.Off, SkipType = typeof(Measuring), SkipUnless = nameof(Measuring.R124_SURVEY))]
    public async Task R124_measure_every_list_and_report()
    {
        var path = Environment.GetEnvironmentVariable("R124_SURVEY")!;
        await using var own = new SqlFixture(); await own.InitializeAsync(); await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE");   // the management report is by S1 and S2
        await new RegisterTests(own).SurveyAsync(Environment.GetEnvironmentVariable("R124_SIZES")!.Split(',').Select(int.Parse).ToArray(), path, int.Parse(Environment.GetEnvironmentVariable("R124_REPEAT") ?? "3"));
    }

    private async Task SurveyAsync(int[] sizes, string path, int repeat)
    {
        var d = new DateOnly(2036, 9, 17); var count = new CommandCount();
        await using var f = await FloorAsync(d, "R124V", 2, true, Trial100(), s => s.AddSingleton<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<Quality.Data.MasterDbContext>>(new Counted(count)));
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "MC-LINE", d, "S1", f.M1)).Status);
        await Punch(f.OpM, "MC-LINE", d, "S1", RegisterKinds.Production, Prod(f.M1, 900, f.Model) with { GrossMachining = true });
        var p = Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with { CastingDate = d, CastingShift = "S1", DetectedLocal = $"{d:yyyy-MM-dd}T06:30", DetectionShift = "S1", DetectionSource = "tablet",
            DeviceCapturedAt = f.Clock.Now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'") };
        var rej = await Punch(f.OpM, "MC-LINE", d, "S1", RegisterKinds.Rejection, p); var rw = await Punch(f.OpM, "MC-LINE", d, "S1", RegisterKinds.Rework, R76Fault(f.Model, 1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, rw, 1, Decisions.ReworkPass, "synthetic: passed")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, rej, 1, Decisions.Verify)).Status); Assert.Equal(HttpStatusCode.OK, (await Decide(f.Pqm, rej, 1, Decisions.Approve)).Status);
        var fix = await Submit(f.SupB, "MC-LINE", d, "S1", RegisterKinds.Rejection, p with { Remarks = "checked" }, amends: rej, reason: "synthetic correction");
        Assert.True(fix.Status == HttpStatusCode.Created, fix.ToString()); var amd = fix.Body.GetProperty("submission").GetProperty("submissionId").GetGuid();
        var approved = await Decide(f.Pqm, amd, 1, Decisions.Approve); Assert.True(approved.Status == HttpStatusCode.OK, approved.ToString());
        var made = 0; var lines = new List<object>();
        foreach (var size in sizes)
        {
            var add = size - made; made = size;
            await CloneBookingsAsync([rej], add * 6 / 10); await CloneBookingsAsync([rw], add * 3 / 10); await CloneBookingsAsync([amd], add / 10);
            await using (var c = new SqlConnection(F.MasterCs))
            {
                await c.OpenAsync();
                await using var cmd = new SqlCommand("""
                    SET NOCOUNT ON; SET XACT_ABORT ON;
                    DISABLE TRIGGER qa.TR_RegisterSubmissions_Final ON qa.RegisterSubmissions;
                    WITH a AS (SELECT AmendsSubmissionId, ROW_NUMBER() OVER (ORDER BY SubmissionId) n FROM qa.RegisterSubmissions WHERE AmendsSubmissionId = @rej AND SubmissionId <> @amd),
                         r AS (SELECT SubmissionId, ROW_NUMBER() OVER (ORDER BY SubmissionId) n FROM qa.RegisterSubmissions x WHERE Kind = N'Rejection' AND AmendsSubmissionId IS NULL AND SubmissionId <> @rej
                               AND NOT EXISTS (SELECT 1 FROM qa.RegisterSubmissions y WHERE y.AmendsSubmissionId = x.SubmissionId))
                    UPDATE a SET AmendsSubmissionId = r.SubmissionId FROM a JOIN r ON r.n = a.n;
                    UPDATE s SET ProductionDate = DATEADD(day, -(ABS(CHECKSUM(ISNULL(s.AmendsSubmissionId, s.SubmissionId))) % 17), @d) FROM qa.RegisterSubmissions s WHERE SubmissionId NOT IN (@rej, @amd, @rw) AND Kind <> N'Production';
                    ENABLE TRIGGER qa.TR_RegisterSubmissions_Final ON qa.RegisterSubmissions;
                    UPDATE STATISTICS qa.RegisterSubmissions; UPDATE STATISTICS qa.RegisterVersions; UPDATE STATISTICS qa.RegisterDecisions;
                    """, c) { CommandTimeout = 600 };
                cmd.Parameters.AddWithValue("@rej", rej); cmd.Parameters.AddWithValue("@amd", amd); cmd.Parameters.AddWithValue("@rw", rw); cmd.Parameters.AddWithValue("@d", d.ToDateTime(TimeOnly.MinValue));
                await cmd.ExecuteNonQueryAsync();
            }
            // R128: the allocation list of the day, 40 cells, read as after a change
            var dir = Directory.CreateTempSubdirectory(); var flow = Path.Combine(dir.FullName, "input.json"); 
            await File.WriteAllTextAsync(flow, JsonSerializer.Serialize(new MakerFlow([.. new[] { "1", "2", "3A", "4", "5" }.Select(x => new MakerOperation(x, "SYN-Op", ["SYN-A"]))],
                [.. Enumerable.Range(1, 40).Select(i => new DailyCell(d, $"SYN-{i}", f.G1, f.Model, f.Die1))])));
            var (second, As) = await SameFloorAsync(f, new Dictionary<string, string?> { ["Register:CastingCells"] = string.Join(',', Enumerable.Range(1, 40).Select(i => $"SYN-{i}")), ["Register:RequireDailyAssignments"] = "true", ["Register:MakerFlowPath"] = flow, ["Register:AllocationJournal"] = Path.Combine(dir.FullName, "versions.json") },
                s => s.AddSingleton<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<Quality.Data.MasterDbContext>>(new Counted(count)));
            await using var _ = second; var publisher = await As("SupA");
            string month = "from=2036-09-01&to=2036-09-30", list = "/api/register/submissions", reports = "/api/register/reports", day = $"from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}";
            foreach (var (name, who, url) in new (string, HttpClient, string)[]
            {
                ("review list, first page", f.SupA, $"{list}?{month}&limit=200"), ("review list, page 26", f.SupA, $"{list}?{month}&limit=200&skip=5000"), ("corrections", f.Pqm, $"{list}?{month}&amendments=true&limit=200"),
                ("rework awaiting a result", f.SupA, $"{list}?{month}&awaitingOutcome=true&limit=200"), ("HOD route", f.Pqm, $"{list}?{month}&hodRoute=true&limit=200"), ("status counts", f.SupA, $"{list}/counts?{month}"),
                ("review summary, one day", f.SupA, $"/api/register/review/summary?shopId={f.Cnc}&{day}"), ("review rows, one day", f.SupA, $"/api/register/review/rows?shopId={f.Cnc}&{day}"), ("maker's own list", f.OpM, $"{list}?{day}&limit=200"),
                ("maker's context", f.OpM, "/api/register/context"), ("one booking with a correction", f.Pqm, $"{list}/{rej}"), ("handover", f.Pqm, $"/api/register/shifts/handover?shopId={f.Cnc}&productionDate={d:yyyy-MM-dd}&shiftCode=S1"),
                ("morning report", f.Mgmt, $"{reports}/morning?date={d:yyyy-MM-dd}"), ("period report, month", f.Mgmt, $"{reports}/period?{month}"), ("management report, month", f.Mgmt, $"{reports}/management?month=2036-09&shift=S1"), ("management report, as the screen opens it", f.Mgmt, $"{reports}/management?month=2036-09&shift=S1&lists=on-demand"),
                ("daily management report", f.Mgmt, $"{reports}/management?month=2036-09&shift=S1&day={d:yyyy-MM-dd}"), ("review list, page 51", f.SupA, $"{list}?{month}&limit=200&skip=10000"),
                ("two reviewers at once, first page", f.SupA, "2:" + $"{list}?{month}&limit=200"), ("two reviewers at once, rows of one day", f.SupA, "2:" + $"/api/register/review/rows?shopId={f.Cnc}&{day}"), ("allocation refresh, 40 cells", publisher, $"/api/register/allocations?day={d:yyyy-MM-dd}"),
                ("machining workbook", f.Mgmt, "/api/register/export/machining-review?month=2036-09&shift=S1"), ("DPR workbook", f.Pqm, "/api/register/export/dpr?month=2036-09"), ("sheet views, month", f.Mgmt, $"/api/register/sheets/views?{month}"),
                ("leak tests", f.SupA, $"{list}?{month}&kind=LeakTest&limit=200"), ("rework", f.SupA, $"{list}?{month}&kind=Rework&limit=200"),
            })
            {
                var ms = new List<double>(); var n = 0; long bytes = 0; var status = 0; var before = GC.GetTotalAllocatedBytes(); 
                for (var i = 0; i <= repeat; i++)
                {
                    count.Take(); var sw = Stopwatch.StartNew(); var other = url.StartsWith("2:") ? f.SupB.GetAsync(url[2..]) : null; var r = await who.GetAsync(url.StartsWith("2:") ? url[2..] : url); if (other != null) Assert.Equal(r.StatusCode, (await other).StatusCode); bytes = (await r.Content.ReadAsByteArrayAsync()).LongLength; status = (int)r.StatusCode;
                    if (i > 0) ms.Add(sw.Elapsed.TotalMilliseconds); else before = GC.GetTotalAllocatedBytes(); n = count.Take();
                }
                lines.Add(new { size, name, status, commands = n, medianMs = Math.Round(ms.Order().ElementAt(ms.Count / 2)), minMs = Math.Round(ms.Min()), maxMs = Math.Round(ms.Max()), p95Ms = ms.Count >= 20 ? Math.Round(ms.Order().ElementAt((int)Math.Ceiling(ms.Count * 0.95) - 1)) : (double?)null, samplesMs = ms.Select(x => Math.Round(x, 1)), kB = bytes / 1024, allocatedMB = (GC.GetTotalAllocatedBytes() - before) / 1048576 / repeat });
            }
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(lines, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
    }

    private sealed class Counted(CommandCount count) : Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<Quality.Data.MasterDbContext>
    { public void Configure(IServiceProvider sp, Microsoft.EntityFrameworkCore.DbContextOptionsBuilder o) => o.AddInterceptors(count); }
}
