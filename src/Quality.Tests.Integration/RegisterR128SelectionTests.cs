using System.Net;
using Microsoft.Data.SqlClient;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R128 (workstream 10): a selection beside other decisions. A selection kept every row it read locked, up to the end of the decisions, so
/// an approval of one of its entries on its own could meet it half-way: SQL Server ended one of the two and that person was told to try
/// again. Seen once in the second pass of the eighteen situations; the first test below makes it happen every time without the correction.
/// </summary>
public sealed partial class RegisterTests
{
    private static async Task<Guid[]> EntriesAsync(Floor f, DateOnly d, int count)
    {
        var ids = new Guid[count]; for (var i = 0; i < count; i++) ids[i] = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, MrOf(f, d)); return ids;
    }

    private static Task<Res> SelectionAsync(HttpClient who, string word, IEnumerable<Guid> ids) =>
        Post(who, "/api/register/decisions/group", new GroupDecideRequest(Guid.NewGuid(), word, ids.Select(x => new GroupItem(x, 1)).ToList(), null));

    /// <summary>The selection stands in a queue of the server now. A selection that never waits proves nothing, so it fails the test.</summary>
    private static async Task StandsAsync(RegisterTests t, Task selection)
    {
        for (var i = 0; i < 3000; i++)
        {
            Assert.False(selection.IsCompleted, "the selection did not wait for the entry");
            if (await SqlFixture.Scalar<int>(t.F.MasterCs, "SELECT COUNT(*) FROM sys.dm_tran_locks WHERE request_status IN (N'WAIT', N'CONVERT') AND resource_database_id = DB_ID()") > 0) return;
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        Assert.Fail("The selection neither waited nor answered in 30 seconds.");
    }

    /// <summary>The other person's decision, held open between its two writes (the entry, then the decision) until the selection waits for it.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_a_selection_and_a_decision_on_one_of_its_entries_never_end_each_other(bool snapshot) => Races(snapshot, "R128S", new(2036, 12, 1), async (t, r) =>
    {
        var (f, d) = (r.F, r.D); Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start");
        for (var k = 0; k < 3; k++)
        {
            var ids = await EntriesAsync(f, d, 5); Task<Res> selection;
            await using (var c = new SqlConnection(t.F.MasterCs))
            {
                await c.OpenAsync(TestContext.Current.CancellationToken); await using var tx = (SqlTransaction)await c.BeginTransactionAsync(TestContext.Current.CancellationToken);
                async Task Write(string sql) { await using var q = new SqlCommand(sql, c, tx); q.Parameters.AddWithValue("@id", ids[2]); q.Parameters.AddWithValue("@by", f.SupBId); Assert.Equal(1, await q.ExecuteNonQueryAsync()); }
                await Write("UPDATE qa.RegisterSubmissions SET Status = N'Verified' WHERE SubmissionId = @id AND Status = N'Submitted' AND CurrentVersion = 1 AND @by > 0");
                selection = Task.Run(() => SelectionAsync(f.SupA, Decisions.Verify, ids), TestContext.Current.CancellationToken); await StandsAsync(t, selection);
                await Write("INSERT INTO qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt) VALUES (@id, 1, N'Verify', @by, SYSUTCDATETIME())");   // the write that could not be made
                await tx.CommitAsync(TestContext.Current.CancellationToken);
            }
            var answer = await selection; Assert.Equal((HttpStatusCode.Conflict, "already_verified"), (answer.Status, answer.Code));   // refused by the rule and named, not "try again"
            Assert.Equal(1, await t.Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id", ids[2]));
            foreach (var other in ids.Where(x => x != ids[2])) Assert.Equal(0, await t.Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id", other));   // whole or not at all
        }
    });

    /// <summary>Two people decide two selections at the same moment, and both are recorded; when they chose the same entries in the
    /// opposite order, one is recorded and the other is told who was first.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_two_selections_at_the_same_moment(bool snapshot) => Races(snapshot, "R128T", new(2036, 12, 2), async (t, r) =>
    {
        var (f, d) = (r.F, r.D); Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var e = new Evidence(0, "two selections");
        for (var k = 0; k < 10; k++)
        {
            var (one, two) = (await EntriesAsync(f, d, 5), await EntriesAsync(f, d, 5));
            var a = await e.Together(("one", () => SelectionAsync(f.SupA, Decisions.Verify, one)), ("two", () => SelectionAsync(f.SupB, Decisions.Verify, two)));
            Assert.All(a, x => Assert.True(x.Status == HttpStatusCode.OK, x.ToString()));
            foreach (var id in one.Concat(two)) Assert.Equal(1, await t.Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id", id));

            var same = await EntriesAsync(f, d, 5);
            var b = await e.Together(("in order", () => SelectionAsync(f.SupA, Decisions.Verify, same)), ("the other way", () => SelectionAsync(f.SupB, Decisions.Verify, same.Reverse())));
            Assert.Equal(1, b.Count(x => x.Status == HttpStatusCode.OK)); var late = b.Single(x => x.Status != HttpStatusCode.OK);
            Assert.True(late.Status == HttpStatusCode.Conflict && late.Code is "already_verified" or "decided_meanwhile", late.ToString());
            foreach (var id in same) Assert.Equal(1, await t.Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id", id));
        }
    });

    /// <summary>Tablets that lost their answer ask what became of their selections, all at the same moment. Each number is closed.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_selections_settled_at_the_same_moment(bool snapshot) => Races(snapshot, "R128U", new(2036, 12, 3), async (t, r) =>
    {
        var (f, d) = (r.F, r.D); var e = new Evidence(0, "settled");
        for (var k = 0; k < 10; k++)
        {
            var numbers = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
            var a = await e.Together(numbers.Select((g, i) => ($"tablet {i}", (Func<Task<Res>>)(() => Post(i % 2 == 0 ? f.SupA : f.SupB, $"/api/register/decisions/group/{g}/settle", new { })))).ToArray());
            Assert.All(a, x => Assert.True(x.Status == HttpStatusCode.OK, x.ToString()));
            foreach (var g in numbers) Assert.Equal(1, await t.Count("SELECT COUNT(*) FROM qa.RegisterReservedGroupIds WHERE GroupId = @id", g));
        }
    });

    /// <summary>A selection beside the rebooking of an entry it still names (an old list), with a HOLD booking in it, whose check reads the
    /// other rejections of the shop. The rebooking always succeeds; the selection is refused by a rule, never by the database.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_a_selection_beside_a_rebooking(bool snapshot) => Races(snapshot, "R128V", new(2036, 12, 4), async (t, r) =>
    {
        var (f, d) = (r.F, r.D); Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var e = new Evidence(0, "rebooking");
        for (var k = 0; k < 8; k++)
        {
            var (_, held) = await HeldAsync(f, d, $"SYN-128-{k:D2}"); var tagged = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, held);
            var payload = MrOf(f, d); var moved = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, payload);
            Is(HttpStatusCode.OK, null, await DecideWhy(f.SupA, moved, 1, Decisions.Return, ReturnReasons.WrongDateShift), "return");
            var now = f.Clock.Now; f.Clock.Now = new DateTimeOffset(d.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero);   // 14:30 at the plant: shift B has begun
            var a = await e.Together(("selection", () => SelectionAsync(f.SupA, Decisions.Verify, [tagged, moved])), ("rebooking", () => Rebook(f.OpM, moved, 1, "MC-LINE", d, "B", payload)));
            f.Clock.Now = now;
            Assert.True((int)a[1].Status < 300, a[1].ToString()); Assert.True(a[0].Status == HttpStatusCode.Conflict && a[0].Code is "already_decided" or "decided_meanwhile", a[0].ToString());
            Assert.Equal(0, await t.Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id", tagged));
        }
    });

    /// <summary>The month becomes final while the selection waits for one of its entries: it is judged by the time after the wait.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_a_selection_that_waited_past_the_month_end(bool snapshot) => Races(snapshot, "R128W", new(2036, 8, 30), async (t, r) =>
    {
        var (f, d) = (r.F, r.D); Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var ids = await EntriesAsync(f, d, 3);
        foreach (var id in ids) Is(HttpStatusCode.OK, null, await Decide(f.SupA, id, 1, Decisions.Verify), "verify");
        await using var c = new SqlConnection(t.F.MasterCs); await c.OpenAsync(TestContext.Current.CancellationToken);
        await SqlFixture.Exec(c, $"BEGIN TRAN; UPDATE qa.RegisterSubmissions SET Status = Status WHERE SubmissionId = '{ids[1]}';");
        var selection = Task.Run(() => SelectionAsync(f.Pqm, Decisions.Approve, ids), TestContext.Current.CancellationToken); await StandsAsync(t, selection);
        f.Clock.Now = new(2036, 9, 3, 9, 0, 0, TimeSpan.Zero); await SqlFixture.Exec(c, "COMMIT;");
        Is(HttpStatusCode.Forbidden, "month_final", await selection, "after the wait");
        foreach (var id in ids) Assert.Equal(0, await t.Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision = N'Approve'", id));
    });

    /// <summary>The largest selection, 200 entries, while makers save in the same shift: everybody is answered, and nobody is told that the shift is busy.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_the_largest_selection_beside_makers(bool snapshot) => Races(snapshot, "R128X", new(2036, 12, 5), async (t, r) =>
    {
        var (f, d) = (r.F, r.D); Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var e = new Evidence(0, "200 entries");
        var ids = await EntriesAsync(f, d, RegisterService.GroupMax);
        var people = new List<(string, Func<Task<Res>>)> { ("selection", () => SelectionAsync(f.SupA, Decisions.Verify, ids)) };
        for (var i = 0; i < 4; i++) people.Add(($"maker {i}", () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, MrOf(f, d))));
        var a = await e.Together(people.ToArray()); Assert.All(a, x => Assert.True((int)x.Status < 300, x.ToString()));
        Assert.Equal(200, await SqlFixture.Scalar<int>(t.F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE Decision = N'Verify'"));
    });

    /// <summary>A tablet asks what became of its selection while that selection is still being decided: recorded, or closed and never recorded later.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_a_selection_and_the_question_about_it(bool snapshot) => Races(snapshot, "R128Y", new(2036, 12, 6), async (t, r) =>
    {
        var (f, d) = (r.F, r.D); Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var e = new Evidence(0, "settle");
        for (var k = 0; k < 8; k++)
        {
            var ids = await EntriesAsync(f, d, 4); var g = Guid.NewGuid();
            var a = await e.Together(("selection", () => Post(f.SupA, "/api/register/decisions/group", new GroupDecideRequest(g, Decisions.Verify, ids.Select(x => new GroupItem(x, 1)).ToList(), null))),
                ("question", () => Post(f.SupA, $"/api/register/decisions/group/{g}/settle", new { })));
            Assert.Equal(HttpStatusCode.OK, a[1].Status); var recorded = a[0].Status == HttpStatusCode.OK; if (!recorded) Assert.Equal((HttpStatusCode.Conflict, "group_id_reused"), (a[0].Status, a[0].Code));
            foreach (var id in ids) Assert.Equal(recorded ? 1 : 0, await t.Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id", id));
            Assert.Equal((recorded ? 1 : 0, recorded ? 0 : 1), (await t.Count("SELECT COUNT(*) FROM qa.RegisterDecisionGroups WHERE GroupId = @id", g), await t.Count("SELECT COUNT(*) FROM qa.RegisterReservedGroupIds WHERE GroupId = @id", g)));
        }
    });
}
