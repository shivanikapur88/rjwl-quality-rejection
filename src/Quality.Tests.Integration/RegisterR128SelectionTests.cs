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
                selection = Task.Run(() => SelectionAsync(f.SupA, Decisions.Verify, ids), TestContext.Current.CancellationToken); await r.Blocked(selection);
                Assert.False(selection.IsCompleted, "the selection did not wait for the entry");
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
}
