using System.Data;
using System.Net;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R128 (workstream 10 B): who waits for whom, read from SQL Server and not guessed from a clock. R126 called a save "waiting" when it had
/// no answer after 1.2 seconds; on a loaded machine the first leak test of a new database (its plans are compiled and statistics made)
/// took that long without waiting for anybody. Here a decision's transaction is held open; the other person has either answered while it
/// is held, or SQL Server names the lock of that transaction he is waiting for. Nothing else is accepted.
/// </summary>
public sealed partial class RegisterTests
{
    /// <summary>What the other person met while the decision was open. Lock: null when he had his answer; otherwise the lock he waited for.</summary>
    private sealed record Seen(Res Decision, Res Other, string? Lock, TimeSpan Took, int Open, string Holds);

    /// <summary>The sessions of this test's own database that hold a register lock at this moment, and how many of them have a transaction open.</summary>
    private static async Task<(List<short> Sessions, int Open, string Holds)> HoldersAsync(SqlConnection c)
    {
        var ids = new List<short>(); var open = 0; var holds = new List<string>();
        await using var q = new SqlCommand("""
            SELECT l.request_session_id, (SELECT COUNT(*) FROM sys.dm_tran_session_transactions t WHERE t.session_id = l.request_session_id), l.resource_description
            FROM sys.dm_tran_locks l WHERE l.resource_type = N'APPLICATION' AND l.resource_database_id = DB_ID() AND l.request_status = N'GRANT' AND l.request_mode = N'X' AND l.request_session_id <> @@SPID
            """, c);
        await using var r = await q.ExecuteReaderAsync();
        while (await r.ReadAsync()) { var id = Convert.ToInt16(r.GetValue(0)); if (!ids.Contains(id)) { ids.Add(id); if (r.GetInt32(1) > 0) open++; } holds.Add(r.GetString(2)); }
        return (ids, open, string.Join(" ", holds));
    }

    /// <summary>The lock another session of this database waits for and one of these sessions holds; null when nobody waits for them.</summary>
    private static async Task<string?> WaitsForAsync(SqlConnection c, List<short> holders)
    {
        if (holders.Count == 0) return null;
        await using var q = new SqlCommand($"""
            SELECT TOP (1) w.wait_type + N' ' + COALESCE((SELECT TOP (1) l.resource_type + N' ' + l.resource_description + N' ' + COALESCE(OBJECT_NAME(COALESCE(p.object_id, CASE l.resource_type WHEN N'OBJECT' THEN l.resource_associated_entity_id END)), N'')
              FROM sys.dm_tran_locks l LEFT JOIN sys.partitions p ON p.hobt_id = l.resource_associated_entity_id AND l.resource_type IN (N'KEY', N'PAGE', N'RID') WHERE l.request_session_id = w.session_id AND l.request_status IN (N'WAIT', N'CONVERT')), w.resource_description, N'')
            FROM sys.dm_os_waiting_tasks w JOIN sys.dm_exec_sessions s ON s.session_id = w.session_id AND s.database_id = DB_ID()
            WHERE w.wait_type LIKE N'LCK%' AND w.blocking_session_id IN ({string.Join(",", holders)}) AND w.session_id NOT IN ({string.Join(",", holders)})
            """, c);
        return await q.ExecuteScalarAsync() as string;
    }

    /// <summary>Starts the other person's work while the holders keep their transaction open, and follows it until it has answered or SQL
    /// Server shows it waiting for them. A machine that manages neither in a minute is reported as such, never as a wait or as a pass.</summary>
    private static async Task<(Task<Res> Other, string? Lock, TimeSpan Took)> BesideAsync(SqlConnection c, List<short> holders, Func<Task<Res>> other)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew(); var took = TimeSpan.Zero;
        async Task<Res> Timed() { var r = await other(); took = clock.Elapsed; return r; }
        var second = Timed();
        while (!second.IsCompleted)
        {
            if (await WaitsForAsync(c, holders) is { } held && !second.IsCompleted) return (second, held, clock.Elapsed);
            if (clock.Elapsed > TimeSpan.FromMinutes(1)) Assert.Fail("The other request neither answered nor waited for the decision in a minute. This says nothing about the register: look at the machine.");
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
        return (second, null, took);
    }

    private async Task<Seen> AtTheWriteSeen(Floor f, Func<Task<Res>> decide, Func<Task<Res>> other)
    {
        var hook = f.App.Services.GetRequiredService<RegisterReadHook>(); Task<Res>? second = null; string? held = null; var took = TimeSpan.Zero; var open = 0; var holds = "";
        hook.BeforeDecisionWrite = async () =>
        {
            hook.BeforeDecisionWrite = null; await using var c = new SqlConnection(F.MasterCs); await c.OpenAsync();
            (var holders, open, holds) = await HoldersAsync(c); (second, held, took) = await BesideAsync(c, holders, other);
        };
        try { var first = await decide(); Assert.NotNull(second); return new(first, await second!, held, took, open, holds); }
        finally { hook.BeforeDecisionWrite = null; }
    }

    /// <summary>The time protection that stays. Two limits, both free of the speed of the machine:
    /// each save ends well before 10 seconds, the register's own lock limit (EfRegisterStore: @LockTimeout = 10000), after which a maker is
    /// told to try again; and the middle save beside an open decision is at most 1,200 ms (R126's figure) slower than the middle one of
    /// the same saves made alone in between, on the same machine in the same minutes. Alone and beside are both 25 to 75 ms on an idle
    /// machine and 200 to 600 ms on one with eight times more work than processors, so the difference shows the register and not the host.</summary>
    private static void SavesKeepTheirPace(List<double> beside, List<double> alone)
    {
        static double Middle(List<double> l) => l.Order().ElementAt(l.Count / 2);
        Assert.Equal((18, 18), (beside.Count, alone.Count)); var text = $"beside {string.Join(", ", beside.Select(x => $"{x:0}"))}; alone {string.Join(", ", alone.Select(x => $"{x:0}"))} ms";
        Assert.True(beside.Max() < 10_000, "a save took as long as the lock limit: " + text); Assert.True(Middle(beside) <= Middle(alone) + 1200, "saves beside a decision are slower: " + text);
    }

    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_the_lock_a_save_waits_for_is_named_and_a_written_decision_is_known(bool snapshot) => WithSnapshotAsync(snapshot, t => t.NamedAsync(snapshot));

    private async Task NamedAsync(bool snapshot)
    {
        var d = new DateOnly(2036, 11, 6); await using var f = await FloorAsync(d, "R128L", 2, true);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var tester = await MakerAsync(f, d, "LEAK");
        var rework = R76Fault(f.Model, 1); var n = 0;
        var saves = new (string Kind, Func<Task<Res>> Save)[] {
            ("rework", () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rework, rework)),
            ("a reject", () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1))),
            ("a leak test", () => Submit(tester, "LEAK", d, "A", RegisterKinds.LeakTest, new() { MachineId = f.M1, WheelId = $"SYN-R128-{n++}", CastingDate = d.AddDays(-1), LeakResult = "Fail" })) };
        await using var watch = new SqlConnection(F.MasterCs); await watch.OpenAsync(TestContext.Current.CancellationToken);

        // the fault R126 corrected, put back from outside: somebody keeps the shop-shift lock. The save is seen waiting for that lock and is stored afterwards
        foreach (var (kind, save) in saves)
        {
            await using var keep = new SqlConnection(F.MasterCs); await keep.OpenAsync(TestContext.Current.CancellationToken);
            await SqlFixture.Exec(keep, $"BEGIN TRANSACTION; EXEC sys.sp_getapplock @Resource = N'qr-register-shift:{f.Cnc}:{d:yyyy-MM-dd}:A', @LockMode = N'Exclusive', @LockOwner = N'Transaction';");
            var (holders, open, _) = await HoldersAsync(watch); Assert.Equal((1, 1), (holders.Count, open));
            var (other, held, _) = await BesideAsync(watch, holders, save); Assert.True(held?.Contains("qr-register-shift") == true, $"{kind}: waited for {held ?? "nothing"}");
            await SqlFixture.Exec(keep, "COMMIT;"); Is(HttpStatusCode.Created, null, await other, kind + " after the lock");
        }

        // a decision that is written but not committed yet (a gate in this disposable database holds it there): the saves are answered while it is held
        await using var gate = new SqlConnection(F.MasterCs); await gate.OpenAsync(TestContext.Current.CancellationToken);
        await SqlFixture.Exec(gate, "CREATE TRIGGER qa.TR_R128_Gate ON qa.RegisterDecisions AFTER INSERT AS BEGIN SET NOCOUNT ON; DECLARE @rc int; EXEC @rc = sys.sp_getapplock @Resource = N'R128-gate', @LockMode = N'Shared', @LockOwner = N'Transaction', @LockTimeout = 60000; END");
        foreach (var (kind, save) in saves)
        {
            var change = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rework, rework with { Remarks = "checked" }, await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rework, rework));
            await SqlFixture.Exec(gate, "EXEC sys.sp_getapplock @Resource = N'R128-gate', @LockMode = N'Exclusive', @LockOwner = N'Session';");
            var approval = Decide(f.Pqm, change, 1, Decisions.Approve); short decider = 0;
            while (decider == 0) { Assert.False(approval.IsCompleted, "the approval did not reach the gate"); await using var q = new SqlCommand("SELECT request_session_id FROM sys.dm_tran_locks WHERE resource_type = N'APPLICATION' AND resource_database_id = DB_ID() AND request_status = N'WAIT'", watch); decider = Convert.ToInt16(await q.ExecuteScalarAsync(TestContext.Current.CancellationToken) ?? 0); }
            var (other, held, _) = await BesideAsync(watch, [decider], save);
            Assert.True(held is null, $"{kind} waited for a written approval: {held}"); Assert.False(approval.IsCompleted, "the approval left the gate");
            await SqlFixture.Exec(gate, "EXEC sys.sp_releaseapplock @Resource = N'R128-gate', @LockOwner = N'Session';");
            Is(HttpStatusCode.OK, null, await approval, "approval at the gate"); Is(HttpStatusCode.Created, null, await other, kind + " beside a written approval");
        }
    }
}
