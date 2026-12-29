using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Abstractions;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R128 (Astra R127 H1): one submission number stands for one action. Written from the review's text (its own scripts were not
/// supplied). Two requests with one number are sent one after the other and at the same moment, with either one winning, with
/// READ_COMMITTED_SNAPSHOT on and off. Each case reads the answer, the stored row, its reason, kind of change and status, and the
/// figures after approval. Synthetic entries only.
/// </summary>
public sealed partial class RegisterTests
{
    private sealed record Row(Guid? Amends, bool Reversal, string? Reason, string Status, int CreatedBy, int Quantity, string? Remarks, int Versions);

    private async Task<Row> StoredAsync(Floor f, Guid id)
    {
        using var scope = f.App.Services.CreateScope();
        var s = await scope.ServiceProvider.GetRequiredService<IRegisterStore>().GetAsync(id) ?? throw new Xunit.Sdk.XunitException("nothing is stored under this number");
        Assert.Equal(1, await Count("SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", id));
        var first = s.Versions.Single(v => v.VersionNo == 1).Payload;
        return new Row(s.AmendsSubmissionId, s.IsReversal, s.Reason, s.Status, s.CreatedBy, first.Quantity ?? 0, first.Remarks, s.Versions.Count);
    }

    /// <summary>The rejected wheels the reports count for a day (approved bookings in force).</summary>
    private static async Task<int> RejectsAsync(Floor f, DateOnly d)
    {
        using var scope = f.App.Services.CreateScope();
        var facts = (await scope.ServiceProvider.GetRequiredService<RegisterService>().PeriodFactsAsync(null, d, d)).Booked;
        return facts.Where(x => x.Kind == RegisterKinds.Rejection).Sum(x => x.Payload.Quantity ?? 0);
    }

    /// <summary><paramref name="slow"/> is sent first and finds nothing stored; <paramref name="quick"/>, with the same number, is stored
    /// before the slow one goes on.</summary>
    private static async Task<(Res Slow, Res Quick)> OvertakenAsync(Floor f, Func<Task<Res>> slow, Func<Task<Res>> quick)
    {
        var hook = f.App.Services.GetRequiredService<RegisterReadHook>(); Res? second = null;
        hook.SubmitNotStored = async () => { hook.SubmitNotStored = null; second = await quick(); };
        try { var first = await slow(); Assert.NotNull(second); return (first, second!); }
        finally { hook.SubmitNotStored = null; }
    }

    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_H1_one_number_is_one_action_whichever_request_wins(bool snapshot) => WithSnapshotAsync(snapshot, t => t.OneNumberAsync());

    private async Task OneNumberAsync()
    {
        var d = new DateOnly(2037, 2, 3); await using var f = await FloorAsync(d, "R128A", 2, false);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start");
        RegisterPayload Reject(int n, string? remarks = null) => Rej(f.M1, RejectCategory.MR, "MC", "MC", n, "CHATTERING", remarks, f.Model, f.Die1);
        var other = await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, Reject(100));
        // one action: who sends it, what it changes, whether it cancels, why, and the values
        Func<Guid, Guid, Func<Task<Res>>> Change(HttpClient who, int quantity, bool reversal, string reason, bool onOther = false, string? remarks = null) =>
            (id, target) => () => Submit(who, "MC-LINE", d, "A", RegisterKinds.Rejection, Reject(quantity, remarks), id, onOther ? other : target, reversal, reason);
        var amend = Change(f.SupB, 5, false, "Counted again"); var reverse = Change(f.SupB, 5, true, "Counted again");
        var cases = new (string What, Func<Guid, Guid, Func<Task<Res>>> A, Func<Guid, Guid, Func<Task<Res>>> B)[]
        {
            ("a correction and a cancellation", amend, reverse),
            ("a correction and a cancellation without values", amend, (id, target) => () => Submit(f.SupB, "MC-LINE", d, "A", RegisterKinds.Rejection, new RegisterPayload(), id, target, true, "Counted again")),
            ("two reasons of a correction", amend, Change(f.SupB, 5, false, "Wrong tray counted")),
            ("two cancellation payloads", reverse, Change(f.SupB, 6, true, "Counted again")),
            ("empty versus supplied cancellation", reverse, (id, target) => () => Submit(f.SupB, "MC-LINE", d, "A", RegisterKinds.Rejection, new RegisterPayload(), id, target, true, "Counted again")),
            ("two reasons of a cancellation", reverse, Change(f.SupB, 5, true, "Booked twice")),
            ("reasons that differ in capitals only", amend, Change(f.SupB, 5, false, "counted again")),
            ("two quantities", amend, Change(f.SupB, 6, false, "Counted again")),
            ("two remarks", amend, Change(f.SupB, 5, false, "Counted again", remarks: "second tray")),
            ("two bookings changed", amend, Change(f.SupB, 5, false, "Counted again", onOther: true)),
            ("two people", amend, Change(f.SupA, 5, false, "Counted again")),
        };
        var expected = 100;
        foreach (var (what, a, b) in cases)
            foreach (var (winner, loser, order) in new[] { (a, b, "first wins"), (b, a, "second wins") })
                foreach (var together in new[] { false, true })
                {
                    var name = $"{what}, {order}, {(together ? "together" : "one after the other")}";
                    var target = await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, Reject(1)); expected += 1;
                    var id = Guid.NewGuid(); Func<Task<Res>> win = winner(id, target), lose = loser(id, target);
                    Res won, lost;
                    if (together) (lost, won) = await OvertakenAsync(f, lose, win); else { won = await win(); lost = await lose(); }
                    Is(HttpStatusCode.Created, null, won, name + ": the first stored"); Is(HttpStatusCode.Conflict, "submission_id_reused", lost, name + ": the other");
                    Assert.False(lost.Body.TryGetProperty("submission", out _), name + ": a refusal must not carry a receipt");
                    var stored = await StoredAsync(f, id); var sent = won.Body.GetProperty("submission");
                    Assert.Equal((sent.GetProperty("isReversal").GetBoolean(), sent.GetProperty("reason").GetString(), "Submitted", 1), (stored.Reversal, stored.Reason, stored.Status, stored.Versions));
                    // the same request again, before and after the approval, is answered with the first receipt; the other never is
                    var again = await win(); Is(HttpStatusCode.OK, null, again, name + ": the same again"); Assert.True(again.Body.GetProperty("alreadySubmitted").GetBoolean());
                    Is(HttpStatusCode.OK, null, await Decide(f.Pqm, id, 1, Decisions.Approve), name + ": approval");
                    expected += stored.Reversal ? -1 : stored.Quantity - (stored.Amends == target ? 1 : await OtherNowAsync());
                    again = await win(); Is(HttpStatusCode.OK, null, again, name + ": the same after approval");
                    Assert.Equal((id, "Approved"), (again.Id, again.Body.GetProperty("submission").GetProperty("status").GetString()));
                    Is(HttpStatusCode.Conflict, "submission_id_reused", await lose(), name + ": the other after approval");
                    Assert.Equal(stored with { Status = "Approved" }, await StoredAsync(f, id));
                    Assert.Equal(expected, await RejectsAsync(f, d));
                }
        // what the second booking counted just before it was changed
        async Task<int> OtherNowAsync() { var was = otherNow; otherNow = 5; await Task.CompletedTask; return was; }
    }
    private int otherNow = 100;

    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_H1_genuine_retries_are_answered_with_the_first_receipt(bool snapshot) => WithSnapshotAsync(snapshot, t => t.GenuineRetriesAsync());

    private async Task GenuineRetriesAsync()
    {
        var d = new DateOnly(2037, 2, 4); await using var f = await FloorAsync(d, "R128B", 2, false);
        var start = await Start(f.OpM, "MC-LINE", d, "A", f.M1); Is(HttpStatusCode.OK, null, start, "start"); var stint = start.Body.GetProperty("id").GetGuid();
        RegisterPayload Reject(int n) => Rej(f.M1, RejectCategory.MR, "MC", "MC", n, "CHATTERING", null, f.Model, f.Die1);
        var target = await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, Reject(1));
        // 1. equal requests at one moment: one entry, every request acknowledged; blanks around a reason are not a different reason
        var id = Guid.NewGuid();
        Task<Res> Again(string reason) => Submit(f.SupB, "MC-LINE", d, "A", RegisterKinds.Rejection, Reject(3), id, target, false, reason);
        var all = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Again(i % 2 == 0 ? "Counted again" : "  Counted again ")));
        Assert.Equal(1, all.Count(r => r.Status == HttpStatusCode.Created)); Assert.Equal(7, all.Count(r => r.Status == HttpStatusCode.OK && r.Body.GetProperty("alreadySubmitted").GetBoolean()));
        Assert.All(all, r => Assert.Equal(id, r.Id));
        // 2. retries while the entry is being approved: every retry is acknowledged, and the approval is stored once
        var retries = Enumerable.Range(0, 6).Select(_ => Again("Counted again")).ToList(); var approval = Decide(f.Pqm, id, 1, Decisions.Approve); retries.AddRange(Enumerable.Range(0, 6).Select(_ => Again("Counted again")));
        Is(HttpStatusCode.OK, null, await approval, "approval beside retries"); foreach (var r in await Task.WhenAll(retries)) Is(HttpStatusCode.OK, null, r, "retry beside approval");
        Assert.Equal(1, await Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id", id)); Assert.Equal(3, await RejectsAsync(f, d));
        // 3. an offline entry: kept on the tablet and sent again with other delivery details (the queue flag and its save time describe the
        // delivery); then returned and corrected. The retry is compared with what was first accepted, not with the corrected version
        var punch = Guid.NewGuid();
        Task<Res> Send(DateTimeOffset? queued, RegisterPayload p, Guid? named, string? reason = null) => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p, punch, reason: reason, stint: named, queuedAt: queued);
        Is(HttpStatusCode.Created, null, await Send(null, Reject(2), stint), "first send"); Is(HttpStatusCode.OK, null, await Send(f.Clock.Now, Reject(2), stint), "sent again from the queue");
        Is(HttpStatusCode.OK, null, await Decide(f.SupA, punch, 1, Decisions.Return, "count again") is { Status: HttpStatusCode.OK } ok ? ok : await Post(f.SupA, $"/api/register/submissions/{punch}/decision", new DecideRequest(1, Decisions.Return, "count again", null, ReasonCode: ReturnReasons.All.First())), "return");
        Is(HttpStatusCode.OK, null, await Send(f.Clock.Now, Reject(2), stint), "retry of a returned entry");
        Is(HttpStatusCode.OK, null, await Post(f.OpM, $"/api/register/submissions/{punch}/versions", new CorrectRequest(1, Reject(4), null)), "correction");
        var after = await Send(f.Clock.Now, Reject(2), stint); Is(HttpStatusCode.OK, null, after, "retry after the correction"); Assert.Equal(2, after.Body.GetProperty("submission").GetProperty("currentVersion").GetInt32());
        Is(HttpStatusCode.Conflict, "submission_id_reused", await Send(f.Clock.Now, Reject(4), stint), "the corrected values as a first send");
        // 4. a reason on an entry that has none, and a shift this person never started
        Is(HttpStatusCode.Conflict, "submission_id_reused", await Send(null, Reject(2), stint, "a reason"), "a reason added"); Is(HttpStatusCode.OK, null, await Send(null, Reject(2), stint, "  "), "an empty reason");
        Is(HttpStatusCode.Conflict, "submission_id_reused", await Send(null, Reject(2), Guid.NewGuid()), "another shift named");
        // 5. an entry booked again elsewhere has a number of its own; an ordinary send cannot claim it
        Assert.Equal((2, (string?)null, false), ((await StoredAsync(f, punch)).Quantity, (await StoredAsync(f, punch)).Reason, (await StoredAsync(f, punch)).Reversal));
    }

    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_H1_a_correction_on_the_tablet_keeps_its_link(bool snapshot) => WithSnapshotAsync(snapshot, t => t.LinksAsync());

    private async Task LinksAsync()
    {
        var d = new DateOnly(2037, 2, 5); await using var f = await FloorAsync(d, "R128C", 2, false);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start");
        var p = Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", null, f.Model, f.Die1);
        async Task<Guid> Retired() { var id = Guid.NewGuid(); Is(HttpStatusCode.OK, null, await Post(f.OpM, $"/api/register/submissions/{id}/retire", new { }), "retire"); return id; }
        foreach (var linkedWins in new[] { true, false })
        {
            var id = Guid.NewGuid(); Guid one = await Retired(), two = await Retired();
            Func<Task<Res>> Named(Guid? replaces) => () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p, id, replaces: replaces);
            var (lost, won) = await OvertakenAsync(f, Named(linkedWins ? two : one), Named(linkedWins ? one : null));
            Is(HttpStatusCode.Created, null, won, "the first stored");
            Is(HttpStatusCode.Conflict, "submission_id_reused", lost, "another link"); Is(HttpStatusCode.Conflict, "submission_id_reused", await Named(linkedWins ? null : two)(), "no link, or a second one");
            Is(HttpStatusCode.OK, null, await Named(linkedWins ? one : null)(), "the same link"); await StoredAsync(f, id);
        }
    }

    /// <summary>A change prepared before a cancellation cannot bring the wheel back; one made after it, on purpose, can.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_D1_an_older_change_does_not_undo_an_approved_cancellation(bool snapshot) => WithSnapshotAsync(snapshot, t => t.OlderChangeAsync());

    private async Task OlderChangeAsync()
    {
        var d = new DateOnly(2037, 2, 6); await using var f = await FloorAsync(d, "R128D", 2, false);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var tester = await MakerAsync(f, d, "LEAK");
        var wheel = 0;
        var kinds = new (string Kind, string Station, HttpClient Maker, Func<int, RegisterPayload> P)[]
        {
            (RegisterKinds.Rejection, "MC-LINE", f.OpM, n => Rej(f.M1, RejectCategory.MR, "MC", "MC", n, "CHATTERING", null, f.Model, f.Die1)),
            (RegisterKinds.Production, "MC-LINE", f.OpM, n => Prod(f.M1, 40 + n, f.Model, f.Die1)),
            (RegisterKinds.Rework, "MC-LINE", f.OpM, n => R76Fault(f.Model, 1) with { Remarks = "n" + n }),
            (RegisterKinds.LeakTest, "LEAK", tester, n => new() { MachineId = f.M1, WheelId = $"SYN-R128-{++wheel}", CastingDate = d.AddDays(-1), LeakResult = "Pass" }),
        };
        async Task<int> InForceAsync(Guid root)
        {
            using var scope = f.App.Services.CreateScope();
            return (await scope.ServiceProvider.GetRequiredService<RegisterService>().PeriodFactsAsync(null, d, d)).Booked.Count(x => x.SubmissionId == root);
        }
        foreach (var (kind, station, maker, p) in kinds)
        {
            f.Clock.Now = f.Clock.Now.AddMinutes(1);
            var root = await Posted(f, maker, station, d, kind, p(1)); Assert.Equal(1, await InForceAsync(root));
            var older = await Change(f.SupA, station, d, kind, p(2), root); var cancel = await Change(f.SupB, station, d, kind, p(1), root, true);
            f.Clock.Now = f.Clock.Now.AddMinutes(1);
            // the two approvals at one moment: the cancellation is being written when the older change arrives
            var (first, second, _) = await AtTheWrite(f, () => Decide(f.Pqm, cancel, 1, Decisions.Approve), () => Decide(f.Pqm, older, 1, Decisions.Approve));
            Is(HttpStatusCode.OK, null, first, kind + ": cancellation"); Is(HttpStatusCode.Conflict, "approval_reversed_since", second, kind + ": older change");
            Is(HttpStatusCode.Conflict, "approval_reversed_since", await Decide(f.Pqm, older, 1, Decisions.Approve), kind + ": older change later");
            Assert.Equal(0, await InForceAsync(root)); Assert.Equal("Submitted", (await StoredAsync(f, older)).Status);
            // R129: correcting it does not make it a new change (the correction's own time brought the booking back), neither while it waits nor after it was sent back
            f.Clock.Now = f.Clock.Now.AddMinutes(1);
            Is(HttpStatusCode.Conflict, "correction_reversed_since", await Post(f.SupA, $"/api/register/submissions/{older}/versions", new CorrectRequest(1, p(4), "typo")), kind + ": corrected while it waits");
            // it can still be sent back, and a change made now restores the booking on purpose
            Is(HttpStatusCode.OK, null, await Decide(f.Pqm, older, 1, Decisions.Return, "cancelled meanwhile"), kind + ": returned");
            Is(HttpStatusCode.Conflict, "correction_reversed_since", await Post(f.SupA, $"/api/register/submissions/{older}/versions", new CorrectRequest(1, p(4), "typo")), kind + ": corrected after the return");
            Assert.Equal(0, await InForceAsync(root));
            f.Clock.Now = f.Clock.Now.AddMinutes(1);
            var back = await Change(f.SupA, station, d, kind, p(3), root); Is(HttpStatusCode.OK, null, await Decide(f.Pqm, back, 1, Decisions.Approve), kind + ": restored on purpose");
            Assert.Equal(1, await InForceAsync(root));
            // the other order stays as it was: the change first, then the cancellation removes the booking
            var gone = await Change(f.SupB, station, d, kind, p(1), root, true); f.Clock.Now = f.Clock.Now.AddMinutes(1);
            Is(HttpStatusCode.OK, null, await Decide(f.Pqm, gone, 1, Decisions.Approve), kind + ": cancelled again"); Assert.Equal(0, await InForceAsync(root));
        }
    }

    /// <summary>Two people mark A and B as copies of each other: one of the two stays.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R128_D4_two_copies_cannot_both_be_removed(bool snapshot) => WithSnapshotAsync(snapshot, t => t.CopiesAsync());

    private async Task CopiesAsync()
    {
        var d = new DateOnly(2037, 2, 9); await using var f = await FloorAsync(d, "R128E", 2, false);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start");
        var p = Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", null, f.Model, f.Die1);
        Guid a = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p), b = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p);
        var (first, second, _) = await AtTheWrite(f, () => Decide(f.SupA, a, 1, Decisions.Void, "copy", b), () => Decide(f.SupB, b, 1, Decisions.Void, "copy", a));
        Is(HttpStatusCode.OK, null, first, "first"); Is(HttpStatusCode.BadRequest, "duplicate_link_invalid", second, "second");
        Assert.Equal(("Voided", "Submitted"), ((await StoredAsync(f, a)).Status, (await StoredAsync(f, b)).Status));
    }
}
