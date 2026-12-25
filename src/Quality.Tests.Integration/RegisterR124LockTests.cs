using System.Net;
using Microsoft.Data.SqlClient;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R124: what a decision locks in a large register. Synthetic data, databases of its own (the locks are counted there).</summary>
public sealed partial class RegisterTests
{
    /// <summary>Every step of a booking's life in a register of 9,000 bookings. A step that reads thousands of rows inside its transaction
    /// makes SQL Server lock the whole table, and two people deciding together then refuse each other (concurrent_change). db/29 and
    /// EfRegisterStore.ChainDownAsync, RemovedAsync. R123: every decision did.</summary>
    [Fact]
    public async Task R124_no_step_of_a_booking_locks_the_whole_register()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync();
        await new RegisterTests(own).StepLocksAsync();
    }

    private async Task StepLocksAsync()
    {
        var d = new DateOnly(2036, 9, 17); await using var f = await FloorAsync(d, "R124K", 2, true, Trial100());
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "MC-LINE", d, "A", f.M1)).Status);
        var seed = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rework, R76Fault(f.Model, 1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, seed, 1, Decisions.Verify)).Status); Assert.Equal(HttpStatusCode.OK, (await Decide(f.Pqm, seed, 1, Decisions.Approve)).Status);
        await CloneBookingsAsync([seed], 9_000);
        await using var c = new SqlConnection(F.MasterCs); await c.OpenAsync();
        async Task<long> Tried()
        {
            await using var q = new SqlCommand("SELECT SUM(index_lock_promotion_attempt_count) FROM sys.dm_db_index_operational_stats(DB_ID(), OBJECT_ID(N'qa.RegisterSubmissions'), NULL, NULL)", c);
            return Convert.ToInt64(await q.ExecuteScalarAsync());
        }
        var wide = new List<string>();
        async Task<Res> Step(string name, HttpStatusCode want, Func<Task<Res>> call)
        {
            var before = await Tried(); var r = await call(); Assert.True(r.Status == want, name + ": " + r);
            if (await Tried() is var after && after > before) wide.Add($"{name} ({after - before})");
            return r;
        }
        Guid Id(Res r) => r.Body.GetProperty("submission").GetProperty("submissionId").GetGuid();
        var a = Id(await Step("book", HttpStatusCode.Created, () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rework, R76Fault(f.Model, 1))));
        await Step("rework result", HttpStatusCode.OK, () => Decide(f.SupA, a, 1, Decisions.ReworkPass, "synthetic: passed"));
        await Step("verify", HttpStatusCode.OK, () => Decide(f.SupA, a, 1, Decisions.Verify));
        await Step("approve", HttpStatusCode.OK, () => Decide(f.Pqm, a, 1, Decisions.Approve));
        var fix = Id(await Step("correct after approval", HttpStatusCode.Created, () => Submit(f.SupB, "MC-LINE", d, "A", RegisterKinds.Rework, R76Fault(f.Model, 1) with { Remarks = "checked" }, amends: a, reason: "synthetic correction")));
        await Step("approve the correction", HttpStatusCode.OK, () => Decide(f.Pqm, fix, 1, Decisions.Approve));
        var undo = Id(await Step("reverse", HttpStatusCode.Created, () => Submit(f.SupB, "MC-LINE", d, "A", RegisterKinds.Rework, R76Fault(f.Model, 1), amends: fix, reversal: true, reason: "synthetic reversal")));
        await Step("approve the reversal", HttpStatusCode.OK, () => Decide(f.Pqm, undo, 1, Decisions.Approve));
        // the other kinds, in a register that also holds 6,000 leak tests
        RegisterPayload Leak(string w, string result) => new() { MachineId = f.M1, WheelId = w, CastingDate = d.AddDays(-1), LeakResult = result };
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "LEAK", d, "A", f.M1)).Status);
        var tested = await Punch(f.OpM, "LEAK", d, "A", RegisterKinds.LeakTest, Leak("SYN-K-0", "Pass")); await CloneBookingsAsync([tested], 6_000);
        var leak = Id(await Step("leak test", HttpStatusCode.Created, () => Submit(f.OpM, "LEAK", d, "A", RegisterKinds.LeakTest, Leak("SYN-K-1", "Fail"))));
        await Step("leak test of a failed wheel", HttpStatusCode.BadRequest, () => Submit(f.OpM, "LEAK", d, "A", RegisterKinds.LeakTest, Leak("syn-k-1 ", "Pass")));
        await Step("verify the leak test", HttpStatusCode.OK, () => Decide(f.SupA, leak, 1, Decisions.Verify)); await Step("approve the leak test", HttpStatusCode.OK, () => Decide(f.Pqm, leak, 1, Decisions.Approve));
        var moved = Id(await Step("move the leak test", HttpStatusCode.Created, () => Submit(f.SupB, "LEAK", d, "A", RegisterKinds.LeakTest, Leak("SYN-K-2", "Fail"), amends: leak, reason: "synthetic correction")));
        await Step("approve the move", HttpStatusCode.OK, () => Decide(f.Pqm, moved, 1, Decisions.Approve));
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "MC-LINE", d, "A", f.M1)).Status);
        var made = Id(await Step("production", HttpStatusCode.Created, () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Production, Prod(f.M1, 900, f.Model) with { GrossMachining = true })));
        var rej = Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with { CastingDate = d, CastingShift = "A", DetectedLocal = $"{d:yyyy-MM-dd}T06:30", DetectionShift = "A", DetectionSource = "tablet",
            DeviceCapturedAt = f.Clock.Now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'") };
        var one = Id(await Step("rejection", HttpStatusCode.Created, () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, rej)));
        await Step("group verify", HttpStatusCode.OK, () => Group(f.SupA, Guid.NewGuid(), Decisions.Verify, (made, 1), (one, 1)));
        await Step("group approve", HttpStatusCode.OK, () => Group(f.Pqm, Guid.NewGuid(), Decisions.Approve, (made, 1), (one, 1)));
        var recount = Id(await Step("correct the count", HttpStatusCode.Created, () => Submit(f.SupB, "MC-LINE", d, "A", RegisterKinds.Production, Prod(f.M1, 901, f.Model) with { GrossMachining = true }, amends: made, reason: "synthetic recount")));
        await Step("approve the count", HttpStatusCode.OK, () => Decide(f.Pqm, recount, 1, Decisions.Approve));
        Assert.True(wide.Count == 0, "these steps tried to lock the whole table: " + string.Join(", ", wide));
    }

    /// <summary>Booking and deciding a leak test when many wheels were tested before (one in 20 failed). Measured only with R124_LEAK (a file)
    /// and R124_SIZES (leak tests stored).</summary>
    [Fact(Skip = Measuring.Off, SkipType = typeof(Measuring), SkipUnless = nameof(Measuring.R124_LEAK))]
    public async Task R124_measure_leak_tests()
    {
        var path = Environment.GetEnvironmentVariable("R124_LEAK")!;
        await using var own = new SqlFixture(); await own.InitializeAsync();
        await new RegisterTests(own).LeakCostAsync(Environment.GetEnvironmentVariable("R124_SIZES")!.Split(',').Select(int.Parse).ToArray(), int.Parse(Environment.GetEnvironmentVariable("R124_REPEAT") ?? "5"), path);
    }

    private async Task LeakCostAsync(int[] sizes, int repeat, string path)
    {
        var d = new DateOnly(2036, 9, 17); await using var f = await FloorAsync(d, "R124W", 2, true);
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "LEAK", d, "A", f.M1)).Status);
        RegisterPayload Leak(string w, string result) => new() { MachineId = f.M1, WheelId = w, CastingDate = d.AddDays(-1), LeakResult = result };
        var pass = await Punch(f.OpM, "LEAK", d, "A", RegisterKinds.LeakTest, Leak("SYN-K-P", "Pass")); var fail = await Punch(f.OpM, "LEAK", d, "A", RegisterKinds.LeakTest, Leak("SYN-K-F", "Fail"));
        var lines = new List<object>(); var have = 2; var wheel = 0;
        foreach (var size in sizes)
        {
            var add = size - have; await CloneBookingsAsync([fail], add / 20); await CloneBookingsAsync([pass], add - add / 20); have = size;
            await using var c = new SqlConnection(F.MasterCs); await c.OpenAsync();
            await using (var u = new SqlCommand("""
                DISABLE TRIGGER ALL ON qa.RegisterVersions;
                UPDATE qa.RegisterVersions SET Payload = REPLACE(REPLACE(Payload, N'SYN-K-P', N'SYN-P-' + LEFT(CONVERT(nvarchar(36), SubmissionId), 13)), N'SYN-K-F', N'SYN-F-' + LEFT(CONVERT(nvarchar(36), SubmissionId), 13)) WHERE SubmissionId NOT IN (@p, @f);
                ENABLE TRIGGER ALL ON qa.RegisterVersions; UPDATE STATISTICS qa.RegisterVersions; UPDATE STATISTICS qa.RegisterSubmissions;
                """, c) { CommandTimeout = 600 }) { u.Parameters.AddWithValue("@p", pass); u.Parameters.AddWithValue("@f", fail); await u.ExecuteNonQueryAsync(); }
            async Task<long> Tried() { await using var q = new SqlCommand("SELECT SUM(index_lock_promotion_attempt_count) FROM sys.dm_db_index_operational_stats(DB_ID(), NULL, NULL, NULL)", c); return Convert.ToInt64(await q.ExecuteScalarAsync()); }
            var times = new Dictionary<string, List<double>>(); var locks = new Dictionary<string, long>();
            async Task<Res> Step(string name, HttpStatusCode want, Func<Task<Res>> call)
            {
                var before = await Tried(); var sw = System.Diagnostics.Stopwatch.StartNew(); var r = await call(); var ms = sw.Elapsed.TotalMilliseconds; Assert.True(r.Status == want, name + ": " + r);
                (times.TryGetValue(name, out var l) ? l : times[name] = []).Add(ms); locks[name] = locks.GetValueOrDefault(name) + await Tried() - before; return r;
            }
            Guid Id(Res r) => r.Body.GetProperty("submission").GetProperty("submissionId").GetGuid();
            for (var i = 0; i <= repeat; i++)
            {
                if (i == 1) { times.Clear(); locks.Clear(); }   // the first pass warms up
                var a = Id(await Step("book", HttpStatusCode.Created, () => Submit(f.OpM, "LEAK", d, "A", RegisterKinds.LeakTest, Leak($"SYN-K-{++wheel}", "Pass"))));
                await Step("refuse a retest", HttpStatusCode.BadRequest, () => Submit(f.OpM, "LEAK", d, "A", RegisterKinds.LeakTest, Leak("SYN-K-F", "Pass")));
                await Step("verify", HttpStatusCode.OK, () => Decide(f.SupA, a, 1, Decisions.Verify)); await Step("approve", HttpStatusCode.OK, () => Decide(f.Pqm, a, 1, Decisions.Approve));
                var fix = Id(await Step("move to another wheel", HttpStatusCode.Created, () => Submit(f.SupB, "LEAK", d, "A", RegisterKinds.LeakTest, Leak($"SYN-K-{++wheel}", "Pass"), amends: a, reason: "synthetic correction")));
                await Step("approve the move", HttpStatusCode.OK, () => Decide(f.Pqm, fix, 1, Decisions.Approve));
            }
            foreach (var (name, l) in times) lines.Add(new { leakTests = size, step = name, medianMs = Math.Round(l.Order().ElementAt(l.Count / 2)), minMs = Math.Round(l.Min()), maxMs = Math.Round(l.Max()), tableLocksTried = locks[name] });
            await File.WriteAllTextAsync(path, System.Text.Json.JsonSerializer.Serialize(lines, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
    }
}
