using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R79: Astra's review of R78 (synthetic rows only). These tests use only what R78 already had (no new hook), so the same file
/// runs against R78's server for the before/after record.</summary>
public sealed partial class RegisterTests
{
    private static (string Key, string? Next, bool More, string? Digest, List<Guid> Ids) R79Row(Res r, string kind) =>
        r.Body.GetProperty("rows").EnumerateArray().Where(g => g.GetProperty("kind").GetString() == kind).Select(g => (
            g.GetProperty("key").GetString()!, g.TryGetProperty("nextAfter", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null,
            g.GetProperty("more").GetBoolean(), g.TryGetProperty("digest", out var d) ? d.GetString() : null,
            g.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("submissionId").GetGuid()).ToList())).Single();

    /// <summary>
    /// Astra R78 M2: the next page of ONE row reads that row's own station, day, shift and kind only. With SQL pages of one booking, a
    /// range of four rework and four MR bookings at one station, the rework row's second page reads its four bookings (five SQL pages
    /// with the empty one that ends the read) and answers the same bookings and digest as the whole range. R78 read and projected every
    /// booking of the range for each page of one row (nine SQL pages here; 20,000 bookings on the plant's largest screen).
    /// </summary>
    [Fact]
    public async Task R79_M2_a_row_page_reads_only_that_rows_bookings()
    {
        var D = new DateOnly(2035, 9, 5);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "1", ["Register:ReviewRows:RowPage"] = "2" };
        await using var fl = await FloorAsync(D, "R79P", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var rw = new List<Guid>();
        for (var k = 0; k < 4; k++)
        {
            rw.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1))); fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
            await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1)); fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
        }
        var day = $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var first = await Get(fl.SupA, day);
        Assert.True(first.Status == HttpStatusCode.OK, first.ToString());
        var row = R79Row(first, RegisterKinds.Rework);
        Assert.Equal(rw.Take(2), row.Ids);
        Assert.True(row.More && row.Next is not null);
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var pages = new List<(int Attempt, int Page)>();
        hook.RowsBetweenPages = (attempt, page) => { pages.Add((attempt, page)); return Task.CompletedTask; };
        Res next;
        try { next = await Get(fl.SupA, $"{day}&rowKey={Uri.EscapeDataString(row.Key)}&after={Uri.EscapeDataString(row.Next!)}"); } finally { hook.RowsBetweenPages = null; }
        Assert.True(next.Status == HttpStatusCode.OK, next.ToString());
        var page2 = R79Row(next, RegisterKinds.Rework);
        Assert.Equal(rw.Skip(2), page2.Ids);
        Assert.Equal(row.Digest, page2.Digest);                                                // the same row, read narrower
        Assert.Single(next.Body.GetProperty("rows").EnumerateArray());
        Assert.True(pages.Count <= 5 && pages.All(p => p.Attempt == 1), "SQL pages read: " + string.Join(" ", pages));
        // a key outside the range asked for answers no row (and reads nothing)
        var outside = row.Key.Replace(D.ToString("yyyy-MM-dd"), D.AddDays(3).ToString("yyyy-MM-dd"));
        var none = await Get(fl.SupA, $"{day}&rowKey={Uri.EscapeDataString(outside)}&after={Uri.EscapeDataString(row.Next!)}");
        Assert.True(none.Status == HttpStatusCode.OK, none.ToString());
        Assert.Empty(none.Body.GetProperty("rows").EnumerateArray());
    }

    /// <summary>
    /// Astra R78 M2: a refresh restores a deep page in ONE read. `through` returns the row from its first booking up to and including
    /// the booking named, with the row's digest and the cursor after it. A booking not in the row returns at most 51 pages. `through`
    /// without a row, or with `after`, is refused. R78 had no such read: the tablet read up to 50 further pages one after another.
    /// </summary>
    [Fact]
    public async Task R79_M2_through_reads_a_row_up_to_a_booking_in_one_answer()
    {
        var D = new DateOnly(2035, 9, 6);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:RowPage"] = "2" };
        await using var fl = await FloorAsync(D, "R79H", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var b = new List<Guid>();
        for (var k = 0; k < 7; k++) { b.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1))); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        var day = $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var first = R79Row(await Get(fl.SupA, day), RegisterKinds.Rework);
        var key = Uri.EscapeDataString(first.Key);
        var upTo = await Get(fl.SupA, $"{day}&rowKey={key}&through={b[4]}");
        Assert.True(upTo.Status == HttpStatusCode.OK, upTo.ToString());
        var got = R79Row(upTo, RegisterKinds.Rework);
        Assert.Equal(b.Take(5), got.Ids);                                                     // pages 1 to 3 in one answer
        Assert.True(got.More && got.Next is not null);
        Assert.Equal(first.Digest, got.Digest);
        var rest = R79Row(await Get(fl.SupA, $"{day}&rowKey={key}&after={Uri.EscapeDataString(got.Next!)}"), RegisterKinds.Rework);
        Assert.Equal(b.Skip(5), rest.Ids);                                                    // and it continues where it ended
        var unknown = R79Row(await Get(fl.SupA, $"{day}&rowKey={key}&through={Guid.NewGuid()}"), RegisterKinds.Rework);
        Assert.Equal(b, unknown.Ids);                                                         // not in the row: as far as 51 pages
        Assert.False(unknown.More);
        foreach (var bad in new[] { $"{day}&through={b[4]}", $"{day}&rowKey={key}&through={b[4]}&after={Uri.EscapeDataString(first.Next!)}", $"{day}&rowKey={key}&through=x" })
        {
            var r = await Get(fl.SupA, bad);
            Assert.True(r.Status == HttpStatusCode.BadRequest && r.Code == "cursor_invalid", bad + ": " + r);
        }
    }

    /// <summary>
    /// Astra R78 M2: a deep-page refresh measured on 20,000 synthetic bookings (10,000 MR rejections and 10,000 rework bookings with a
    /// recorded PASS: one row each). Measured: the rows of the range; one further page of the rework row; the R78 tablet's refresh to
    /// page 51 (50 further pages, one after another); the R79 tablet's refresh to page 51 (one `through` read of 5,100 bookings); and two
    /// reviewers refreshing to page 51 at once while bookings are made in an unrelated shop. For each: time, bytes allocated, the
    /// allocation rate and the process's peak working set. The API runs with its own logging settings (appsettings.json: Information,
    /// EF Core's commands included). The figures go to R79_MEASURE (a file) when it is set; the test asserts only what does not depend
    /// on the machine (answers, bookings returned, the read not started again by the unrelated shop).
    /// </summary>
    [Fact]
    public async Task R79_M2_a_deep_page_refresh_of_20000_bookings_measured()
    {
        // Keep the 20,000 bookings, machines and closure state out of the shared floor.
        await using var large=new SqlFixture();
        await large.InitializeAsync();
        await new RegisterTests(large).MeasureR79Async();
    }

    private async Task MeasureR79Async()
    {
        var D = new DateOnly(2035, 9, 8);
        await using var fl = await FloorAsync(D, "R79M", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var rej = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1));
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
        var rw = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, rw, 1, Decisions.ReworkPass, "synthetic: passed")).Status);
        var seed = Stopwatch.StartNew();
        await CloneBookingsAsync([rej, rw], 9_999);
        seed.Stop();
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);

        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var sqlPages = 0; var attempts = new System.Collections.Concurrent.ConcurrentBag<int>();
        hook.RowsBetweenPages = (attempt, _) => { Interlocked.Increment(ref sqlPages); attempts.Add(attempt); return Task.CompletedTask; };
        var proc = Process.GetCurrentProcess();
        long Peak() { proc.Refresh(); return proc.PeakWorkingSet64; }
        object Fig(double ms, long bytes, int pages, long peakBefore, int bookings) => new
        {
            ms = Math.Round(ms), allocatedMB = Math.Round(bytes / 1048576.0, 1), allocMBPerSecond = ms > 0 ? Math.Round(bytes / 1048576.0 / (ms / 1000), 1) : 0,
            sqlPages = pages, bookingsReturned = bookings, peakWorkingSetMB = Math.Round(Peak() / 1048576.0), peakWorkingSetMBBefore = Math.Round(peakBefore / 1048576.0),
        };
        async Task<(T Value, object Fig)> Measure<T>(Func<Task<(T, int)>> run)
        {
            sqlPages = 0;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            var peak = Peak(); var bytes = GC.GetTotalAllocatedBytes(true);
            var sw = Stopwatch.StartNew();
            var (v, n) = await run();
            sw.Stop();
            return (v, Fig(sw.Elapsed.TotalMilliseconds, GC.GetTotalAllocatedBytes(true) - bytes, sqlPages, peak, n));
        }
        var day = $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        try
        {
            await Get(fl.SupA, day);                                                           // warm-up (first query plans)
            var (first, rowsFig) = await Measure(async () => { var r = await Get(fl.SupA, day); return (r, R79Row(r, RegisterKinds.Rework).Ids.Count); });
            Assert.True(first.Status == HttpStatusCode.OK, first.ToString());
            var row = R79Row(first, RegisterKinds.Rework);
            var key = Uri.EscapeDataString(row.Key);
            var (page2, pageFig) = await Measure(async () => { var r = await Get(fl.SupA, $"{day}&rowKey={key}&after={Uri.EscapeDataString(row.Next!)}"); return (r, R79Row(r, RegisterKinds.Rework).Ids.Count); });
            Assert.True(page2.Status == HttpStatusCode.OK, page2.ToString());
            // the R78 tablet's refresh to page 51: the first page (above), then 50 further pages one after another
            var (paged, pagedFig) = await Measure(async () =>
            {
                var ids = new List<Guid>(row.Ids); var next = row.Next;
                for (var k = 0; k < 50 && next is not null; k++)
                {
                    var r = await Get(fl.SupA, $"{day}&rowKey={key}&after={Uri.EscapeDataString(next)}");
                    Assert.True(r.Status == HttpStatusCode.OK, r.ToString());
                    var g = R79Row(r, RegisterKinds.Rework); ids.AddRange(g.Ids); next = g.Next;
                }
                return (ids, ids.Count);
            });
            Assert.Equal(5_100, paged.Count);
            var deep = paged[^1];                                                              // the booking shown last on page 51
            // the R79 tablet's refresh to page 51: one read through that booking
            var (through, throughFig) = await Measure(async () => { var r = await Get(fl.SupA, $"{day}&rowKey={key}&through={deep}"); return (r, r.Status == HttpStatusCode.OK ? R79Row(r, RegisterKinds.Rework).Ids.Count : 0); });
            Assert.True(through.Status == HttpStatusCode.OK, through.ToString());
            // two reviewers refresh to page 51 at once while an operator books in an unrelated shop (GDC)
            attempts.Clear();
            var stop = new CancellationTokenSource(); var made = 0;
            var booking = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested && made < 200)
                {
                    await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
                    Interlocked.Increment(ref made);
                }
            });
            var (both, bothFig) = await Measure(async () =>
            {
                var a = Get(fl.SupA, $"{day}&rowKey={key}&through={deep}"); var b = Get(fl.SupB, $"{day}&rowKey={key}&through={deep}");
                var r = await Task.WhenAll(a, b);
                return (r, r.Sum(x => x.Status == HttpStatusCode.OK ? R79Row(x, RegisterKinds.Rework).Ids.Count : 0));
            });
            stop.Cancel(); await booking;
            var report = new
            {
                bookings = 20_000, rejections = 10_000, reworkWithPass = 10_000, rowPage = 100, seedSeconds = Math.Round(seed.Elapsed.TotalSeconds, 1),
                rows = rowsFig, onePageOfOneRow = pageFig, refreshToPage51By50Pages = pagedFig, refreshToPage51ByOneThroughRead = throughFig,
                twoReviewersThroughAtOnce = bothFig, unrelatedShopBookingsMadeMeanwhile = made, readsStartedAgain = attempts.Count(a => a > 1),
                note = "In-process test server and SQL Server in Docker on one machine; allocations and the peak working set are the whole process's (server and test client); the peak working set never falls, so each figure is the highest reached so far. Logging: the API's appsettings.json (Default Information, EF Core commands included).",
            };
            var text = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            Console.WriteLine("R79 measurement: " + text);
            if (Environment.GetEnvironmentVariable("R79_MEASURE") is { Length: > 0 } path) await File.WriteAllTextAsync(path, text + "\n");
            Assert.Equal(paged, R79Row(through, RegisterKinds.Rework).Ids);                  // the same 5,100 bookings, in one answer
            Assert.Equal(row.Digest, R79Row(through, RegisterKinds.Rework).Digest);
            Assert.All(both, r => Assert.True(r.Status == HttpStatusCode.OK, r.ToString()));
            Assert.All(both, r => Assert.Equal(paged, R79Row(r, RegisterKinds.Rework).Ids));
            Assert.DoesNotContain(attempts, a => a > 1);                                     // the unrelated shop never made a read start again
        }
        finally { hook.RowsBetweenPages = null; }
    }
}
