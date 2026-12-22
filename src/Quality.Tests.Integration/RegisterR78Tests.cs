using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Dtos;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R78: Astra's review of R77 (synthetic rows only). These tests use only what R77 already had (no new hook), so the same
/// file runs against R77's server for the before/after record.</summary>
public sealed partial class RegisterTests
{
    private static Task<Res> Resolve(HttpClient c, int shopId, DateOnly d, params Guid[] ids) =>
        Task.Run(async () => await Read(await c.PostAsJsonAsync("/api/register/review/rows/resolve", new { shopId, from = d, to = d, selected = ids })));

    /// <summary>
    /// Astra R77 M3: looking up ONE chosen booking reads that booking only (one SQL page), under the same scope and checks as the rows.
    /// R77 read and projected every booking of the range to answer it (here 6 pages of one booking each).
    /// </summary>
    [Fact]
    public async Task R78_M3_a_lookup_reads_only_the_chosen_bookings()
    {
        var D = new DateOnly(2035, 8, 1);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "1", ["Register:ReviewRows:RowPage"] = "50" };
        await using var fl = await FloorAsync(D, "R78L", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var b = new List<Guid>();
        for (var k = 0; k < 6; k++) { b.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1))); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        var rows = await Get(fl.SupA, $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}");
        var key = Assert.Single(rows.Body.GetProperty("rows").EnumerateArray()).GetProperty("key").GetString();
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var pages = new List<(int Attempt, int Page)>();
        hook.RowsBetweenPages = (attempt, page) => { pages.Add((attempt, page)); return Task.CompletedTask; };
        Res one;
        try { one = await Resolve(fl.SupA, fl.Cnc, D, b[4]); } finally { hook.RowsBetweenPages = null; }
        Assert.True(one.Status == HttpStatusCode.OK, one.ToString());
        var e = Assert.Single(one.Body.GetProperty("entries").EnumerateArray());
        Assert.Equal((b[4], key), (e.GetProperty("entry").GetProperty("submissionId").GetGuid(), e.GetProperty("rowKey").GetString()));
        // the chosen booking's page, and the empty page that ends the read; read once (R77: every booking of the range, 7 pages)
        Assert.True(pages.Count <= 2 && pages.All(x => x.Attempt == 1), string.Join(" ", pages));
        // a booking of another shop, outside this reader's scope, is not answered
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var other = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
        var none = await Resolve(fl.SupA, fl.Cnc, D, other);
        Assert.True(none.Status == HttpStatusCode.OK, none.ToString());
        Assert.Empty(none.Body.GetProperty("entries").EnumerateArray());
    }

    /// <summary>
    /// Astra R77 M4: a cover granted to the reader for ANOTHER day while a range is read (on every attempt) adds nothing to that range,
    /// so the read is not started again. R77 stamped every cover of the person: the range was read again on each grant and, kept up,
    /// refused with 503 rows_changing.
    /// </summary>
    [Fact]
    public async Task R78_M4_a_cover_on_another_day_does_not_read_the_range_again()
    {
        var D = new DateOnly(2035, 8, 4);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "1", ["Register:ReviewRows:RowPage"] = "50" };
        await using var fl = await FloorAsync(D, "R78C", levels: 2, extra: small);
        var alt = await F.CreateUserAsync("Supervisor", "PRE");
        var altC = ClientFor(fl.App, await F.LoginAsync(alt.Username, alt.Password));
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var a = new List<Guid>();
        for (var k = 0; k < 2; k++) { a.Add(await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1))); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        async Task Cover(DateOnly day, string shift)
        {
            var r = await Read(await fl.SupA.PostAsJsonAsync("/api/register/shifts/cover", new { shopId = fl.Gdc, productionDate = day, shiftCode = shift, userId = alt.Id }));
            Assert.True(r.Status == HttpStatusCode.OK, r.ToString());
        }
        await Cover(D, "A");
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var seen = new List<(int Attempt, int Page)>();
        hook.RowsBetweenPages = async (attempt, page) =>
        {
            seen.Add((attempt, page));
            if (page == 1) await Cover(D.AddDays(-attempt), "A");                          // another day, outside the range read
        };
        Res res;
        try { res = await Get(altC, $"/api/register/review/rows?shopId={fl.Gdc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}"); } finally { hook.RowsBetweenPages = null; }
        Assert.True(res.Status == HttpStatusCode.OK, res.ToString());
        Assert.DoesNotContain(seen, s => s.Attempt == 2);                                    // read once
        Assert.Equal(a.Order(), R76Rows(res).Select(g => g.Id).Order());
    }

    /// <summary>
    /// Astra R77 M4: an amendment of an AMENDMENT (the chain a result's binding reads) approved while the range is read makes the read
    /// start again. R77 stamped the direct amendments only: approving the second amendment changed nothing it stamped.
    /// </summary>
    [Fact]
    public async Task R78_M4_an_amendment_of_an_amendment_reads_the_range_again()
    {
        var D = new DateOnly(2035, 8, 6);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "1", ["Register:ReviewRows:RowPage"] = "50" };
        await using var fl = await FloorAsync(D, "R78A", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", q, fl.Model, Stages.Machining);
        var p = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var x = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        foreach (var id in new[] { p, x })
        {
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupB, id, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status);
        }
        async Task<Guid> Amend(Guid target, int ops, bool approve)
        {
            var a = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(ops), amends: target, reason: $"{ops} operations");
            Assert.True(a.Status == HttpStatusCode.Created, a.ToString());
            if (approve) Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, a.Id, 1, Decisions.Approve)).Status);
            return a.Id;
        }
        var q1 = await Amend(p, 2, approve: true);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        var q2 = await Amend(q1, 3, approve: false);                                        // an amendment of the amendment, pending
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var seen = new List<(int Attempt, int Page)>();
        var approved = false;
        hook.RowsBetweenPages = async (attempt, page) =>
        {
            seen.Add((attempt, page));
            if (approved || attempt != 1 || page != 1) return;
            approved = true;
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, q2, 1, Decisions.Approve)).Status);
        };
        Res res;
        try { res = await Get(fl.SupA, $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}"); } finally { hook.RowsBetweenPages = null; }
        Assert.True(res.Status == HttpStatusCode.OK, res.ToString());
        Assert.True(approved);
        Assert.Contains(seen, s => s.Attempt == 2);                                          // read again after the approval
    }

    /// <summary>
    /// Astra R77 M4: the reader's role taken away while the range is read (the token was checked at the start of the request). The
    /// read ends by reading the account afresh and refuses (403 access_changed). R77 decided the scope again from the request's own
    /// identity and answered the rows.
    /// </summary>
    [Fact]
    public async Task R78_M4_a_role_removed_during_the_read_is_refused()
    {
        var D = new DateOnly(2035, 8, 8);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "1", ["Register:ReviewRows:RowPage"] = "50" };
        await using var fl = await FloorAsync(D, "R78R", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        for (var k = 0; k < 2; k++) { await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1)); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var changed = false;
        hook.RowsBetweenPages = async (attempt, page) =>
        {
            if (changed) return;
            changed = true;
            await using var c = new SqlConnection(F.MasterCs);
            await c.OpenAsync();
            await using var cmd = new SqlCommand("UPDATE qa.Users SET RoleId = (SELECT Id FROM qa.Roles WHERE RoleName = N'QualityInspector') WHERE Id = @id", c);
            cmd.Parameters.AddWithValue("@id", fl.SupAId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        };
        Res res;
        try { res = await Get(fl.SupA, $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}"); } finally { hook.RowsBetweenPages = null; }
        Assert.True(changed);
        Assert.True(res.Status == HttpStatusCode.Forbidden && res.Code == "access_changed", res.ToString());
    }

    /// <summary>
    /// Astra R77 M3: a range of 20,000 synthetic bookings (10,000 MR rejections and 10,000 rework bookings, each with a recorded PASS),
    /// measured: the rows of the range, a look-up of one chosen booking, and the refusal of 20,001. The bookings are copies, in SQL,
    /// of two bookings made through the API (each copy with its own number, time, versions and decisions). The figures are written to
    /// R78_MEASURE (a file) when it is set; the test asserts only what does not depend on the machine (pages read, answers).
    /// </summary>
    [Fact]
    public async Task R78_M3_a_range_of_20000_bookings_measured()
    {
        // Keep the 20,000 bookings, machines and closure state out of the shared floor.
        await using var large=new SqlFixture();
        await large.InitializeAsync();
        await new RegisterTests(large).MeasureR78Async();
    }

    private async Task MeasureR78Async()
    {
        var D = new DateOnly(2035, 8, 10);
        await using var fl = await FloorAsync(D, "R78P", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var rej = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1));
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
        var rw = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
        var pass = await Decide(fl.SupA, rw, 1, Decisions.ReworkPass, "synthetic: passed");
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());
        var seed = Stopwatch.StartNew();
        await CloneBookingsAsync([rej, rw], 9_999);
        seed.Stop();
        // Exercise the complete administrative listing under its normal SQL timeout.
        Assert.Empty(await UnresolvedAsync(rw));

        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var pages = 0;
        hook.RowsBetweenPages = (_, _) => { Interlocked.Increment(ref pages); return Task.CompletedTask; };
        var day = $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        async Task<(Res Res, double Ms, long Bytes, int Pages)> Measure(Func<Task<Res>> call)
        {
            pages = 0;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            var bytes = GC.GetTotalAllocatedBytes(true);
            var sw = Stopwatch.StartNew();
            var r = await call();
            sw.Stop();
            return (r, sw.Elapsed.TotalMilliseconds, GC.GetTotalAllocatedBytes(true) - bytes, pages);
        }
        try
        {
            await Get(fl.SupA, day);                                                         // warm-up (first query plans)
            var rows = await Measure(() => Get(fl.SupA, day));
            Assert.True(rows.Res.Status == HttpStatusCode.OK, rows.Res.ToString());
            Assert.Equal(20_000, rows.Res.Body.GetProperty("bookings").GetInt32());
            var one = await Measure(() => Resolve(fl.SupA, fl.Cnc, D, rw));
            Assert.True(one.Res.Status == HttpStatusCode.OK, one.Res.ToString());
            var got = Assert.Single(one.Res.Body.GetProperty("entries").EnumerateArray()).GetProperty("entry");
            Assert.Equal((rw, Decisions.ReworkPass), (got.GetProperty("submissionId").GetGuid(), got.GetProperty("reworkOutcome").GetString()));
            await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1));
            var over = await Measure(() => Get(fl.SupA, day));
            Assert.True(over.Res.Status == HttpStatusCode.BadRequest && over.Res.Code == "range_too_large", over.Res.ToString());
            var report = new
            {
                bookings = 20_000, rejections = 10_000, reworkWithPass = 10_000, seedSeconds = Math.Round(seed.Elapsed.TotalSeconds, 1),
                rows = new { ms = Math.Round(rows.Ms), allocatedMB = Math.Round(rows.Bytes / 1048576.0, 1), sqlPages = rows.Pages },
                resolveOne = new { ms = Math.Round(one.Ms), allocatedMB = Math.Round(one.Bytes / 1048576.0, 1), sqlPages = one.Pages },
                refused20001 = new { ms = Math.Round(over.Ms), allocatedMB = Math.Round(over.Bytes / 1048576.0, 1), sqlPages = over.Pages },
                note = "In-process test server and SQL Server in Docker on one machine; allocations are the whole process's (server and test client).",
            };
            var text = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            Console.WriteLine("R78 measurement: " + text);
            if (Environment.GetEnvironmentVariable("R78_MEASURE") is { Length: > 0 } path) await File.WriteAllTextAsync(path, text + "\n");
            Assert.Equal(0, over.Pages);                                                     // refused before any page is read
        }
        finally { hook.RowsBetweenPages = null; }
    }

    /// <summary>Copies each booking <paramref name="copies"/> times in SQL (submission, versions, decisions), each copy with its own number,
    /// a booking time some milliseconds later, and its decisions bound to the copy itself where the original's were bound to it.</summary>
    private async Task CloneBookingsAsync(IReadOnlyList<Guid> sources, int copies)
    {
        await using var c = new SqlConnection(F.MasterCs);
        await c.OpenAsync();
        const string sql = """
            SET NOCOUNT ON;
            CREATE TABLE #src (Id uniqueidentifier PRIMARY KEY);
            INSERT #src (Id) SELECT CONVERT(uniqueidentifier, value) FROM STRING_SPLIT(@ids, ',');
            SELECT s.Id AS Src, NEWID() AS Dst, n.k INTO #map
            FROM #src s CROSS JOIN (SELECT TOP (@copies) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS k FROM sys.all_objects a CROSS JOIN sys.all_objects b) n;
            DECLARE @t sysname, @cols nvarchar(max), @vals nvarchar(max), @q nvarchar(max);
            DECLARE t CURSOR LOCAL FAST_FORWARD FOR SELECT v FROM (VALUES (N'RegisterSubmissions', 1), (N'RegisterVersions', 2), (N'RegisterDecisions', 3)) x(v, o) ORDER BY o;
            OPEN t; FETCH NEXT FROM t INTO @t;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                SELECT @cols = STRING_AGG(CONVERT(nvarchar(max), QUOTENAME(c.name)), N',') WITHIN GROUP (ORDER BY c.column_id),
                       @vals = STRING_AGG(CONVERT(nvarchar(max), CASE
                           WHEN c.name = N'SubmissionId' THEN N'm.Dst'
                           WHEN c.name IN (N'EffectiveSubmissionId') THEN N'CASE WHEN x.' + QUOTENAME(c.name) + N' = m.Src THEN m.Dst ELSE x.' + QUOTENAME(c.name) + N' END'
                           WHEN c.name IN (N'CreatedAt', N'SubmittedAt', N'DecidedAt') THEN N'DATEADD(millisecond, m.k * 3, x.' + QUOTENAME(c.name) + N')'
                           ELSE N'x.' + QUOTENAME(c.name) END), N',') WITHIN GROUP (ORDER BY c.column_id)
                FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'qa.' + @t) AND c.is_identity = 0 AND c.is_computed = 0 AND c.system_type_id <> 189;
                SET @q = N'INSERT qa.' + QUOTENAME(@t) + N' (' + @cols + N') SELECT ' + @vals + N' FROM #map m JOIN qa.' + QUOTENAME(@t) + N' x ON x.SubmissionId = m.Src ORDER BY m.k';
                EXEC sp_executesql @q;
                FETCH NEXT FROM t INTO @t;
            END
            CLOSE t; DEALLOCATE t;
            """;
        await using var cmd = new SqlCommand(sql, c) { CommandTimeout = 600 };
        cmd.Parameters.AddWithValue("@ids", string.Join(",", sources));
        cmd.Parameters.AddWithValue("@copies", copies);
        await cmd.ExecuteNonQueryAsync();
    }
}
