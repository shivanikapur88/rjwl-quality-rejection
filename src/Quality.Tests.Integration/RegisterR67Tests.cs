using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R67 (Astra R66 L1): the reasons the API gives for "Binding unknown", as it sends them (kept as text here, so this file
/// also runs against R66 for the before/after comparison).</summary>
internal static class R67Reason
{
    public const string OutsideHistory = "outside_history", NotInForce = "not_in_force", BeforeBinding = "before_binding", OrderUnclear = "order_unclear";
}

/// <summary>R67: Astra's review of R66 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    /// <summary>The results a rework booking's own read returns (R67 "outcomes"): (version, result, binding, bound number, bound
    /// version, reason), oldest first.</summary>
    private static async Task<List<(int Version, string Decision, string Binding, Guid? Id, int? BoundVersion, string? Reason)>> OutcomesAsync(HttpClient reader, Guid booking)
    {
        var x = await Get(reader, $"/api/register/submissions/{booking}");
        Assert.True(x.Status == HttpStatusCode.OK, x.ToString());
        static string? S(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return x.Body.GetProperty("outcomes").EnumerateArray().Select(e => (e.GetProperty("versionNo").GetInt32(), S(e, "decision")!, S(e, "binding")!,
            e.TryGetProperty("boundId", out var i) && i.ValueKind == JsonValueKind.String ? i.GetGuid() : (Guid?)null,
            e.TryGetProperty("boundVersion", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : (int?)null, S(e, "reason"))).ToList();
    }

    /// <summary>db/27's listing (qa.RegisterUnresolvedBindings): the reason it gives for each listed result of these bookings.</summary>
    private async Task<Dictionary<Guid, string>> UnresolvedAsync(params Guid[] bookings)
    {
        await using var c = new SqlConnection(F.MasterCs);
        await c.OpenAsync();
        await using var cmd = new SqlCommand("EXEC qa.RegisterUnresolvedBindings;", c);
        await using var rd = await cmd.ExecuteReaderAsync();
        var found = new Dictionary<Guid, string>();
        while (await rd.ReadAsync())
            if (bookings.Contains(rd.GetGuid(rd.GetOrdinal("SubmissionId")))) found[rd.GetGuid(rd.GetOrdinal("SubmissionId"))] = rd.GetString(rd.GetOrdinal("Reason"));
        return found;
    }

    /// <summary>
    /// Astra R66 H4: a stored binding was trusted when it named an approved amendment of the booking, whatever was in force when the
    /// result was recorded: a result bound to an amendment that was still PENDING then, and approved the next day, became a trusted
    /// "amendment" result. Now the work in force at the time is established from the recorded order (decision identities): the
    /// amendment approved after the result, and one already replaced by a later approval, are "not_in_force"; a result recorded before
    /// bindings were kept whose recorded order and times disagree (a clock stepped back) is "order_unclear", never "the booking as
    /// booked". The API's own write, bound to the amendment in force, stays "amendment". db/27's listing gives the same reasons.
    /// </summary>
    [Fact]
    public async Task R67_H4_a_result_is_bound_only_to_the_work_in_force_when_it_was_recorded()
    {
        var D = new DateOnly(2034, 12, 1);
        await using var fl = await FloorAsync(D, "R67A", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", q, fl.Model, Stages.Machining);
        var p = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var q = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var c = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var g = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        foreach (var id in new[] { p, q, c, g })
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

        // p: a PASS bound to an amendment still pending when it was recorded (a row the API never writes: trigger lifted)
        var pending = await Amend(p, 3, approve: false);
        await StoreResultAsync(p, 1, Decisions.ReworkPass, fl.SupAId, fl.Clock.Now.UtcDateTime, pending, 1, bypassTrigger: true);
        // q: a PASS bound to an amendment that a later approval had already replaced (the trigger accepts it: an approved amendment)
        var q1 = await Amend(q, 2, approve: true);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        await Amend(q1, 3, approve: true);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        await StoreResultAsync(q, 1, Decisions.ReworkPass, fl.SupAId, fl.Clock.Now.UtcDateTime, q1, 1);
        // c: an amendment approved, then a result recorded before bindings were kept, stamped an hour EARLIER (a clock stepped back)
        await Amend(c, 3, approve: true);
        await StoreResultAsync(c, 1, Decisions.ReworkPass, fl.SupAId, fl.Clock.Now.UtcDateTime.AddHours(-1));
        // g: the API's own write, against the amendment in force
        var g1 = await Amend(g, 2, approve: true);
        fl.Clock.Now = fl.Clock.Now.AddDays(1);
        // the next day the pending amendment of p is approved
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, pending, 1, Decisions.Approve)).Status);
        var ok = await Outcome(fl.SupA, g, 1, Decisions.ReworkFail, g1, 1);
        Assert.True(ok.Status == HttpStatusCode.OK, ok.ToString());

        // R66 trusted p's binding (an approved amendment of p now); it was never what was inspected
        var named = await Outcome(fl.SupA, p, 1, Decisions.ReworkPass, pending, 1);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_binding_unknown"), (named.Status, named.Code));
        Assert.Equal(["PASS", "1", R67Reason.NotInForce], Args(named));
        var title = named.Body.GetProperty("title").GetString()!;
        Assert.Contains("could not be established", title);
        Assert.Contains("were not the work in force when the result was recorded", title);
        Assert.DoesNotContain("recorded before the register kept", title);   // Astra R66 L1: only what the server knows
        Assert.Equal([(1, "ReworkPass", "unknown", (Guid?)null, (int?)null, (string?)R67Reason.NotInForce)], await OutcomesAsync(fl.Pqm, p));
        Assert.Equal([(1, "ReworkPass", "unknown", (Guid?)null, (int?)null, (string?)R67Reason.NotInForce)], await OutcomesAsync(fl.Pqm, q));
        // R66 called c's result "the booking as booked" (its time is before the approval's); the recorded order says otherwise
        Assert.Equal([(1, "ReworkPass", "unknown", (Guid?)null, (int?)null, (string?)R67Reason.OrderUnclear)], await OutcomesAsync(fl.Pqm, c));
        var unclear = await Outcome(fl.SupA, c, 1, Decisions.ReworkPass, null);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_binding_unknown"), (unclear.Status, unclear.Code));
        Assert.Equal(["PASS", "1", R67Reason.OrderUnclear], Args(unclear));
        Assert.Equal([(1, "ReworkFail", "amendment", (Guid?)g1, (int?)1, (string?)null)], await OutcomesAsync(fl.Pqm, g));

        // db/27's listing (Astra R66 M3): the same results, with the same reasons; the API's own write is not listed
        var listed = await UnresolvedAsync(p, q, c, g);
        Assert.Equal(new Dictionary<Guid, string> { [p] = R67Reason.NotInForce, [q] = R67Reason.NotInForce, [c] = R67Reason.OrderUnclear }, listed);
        // nothing new was recorded
        Assert.Equal(4, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId IN (@a, @b, @c, @d) AND Decision IN (N'ReworkPass', N'ReworkFail')", ("@a", p), ("@b", q), ("@c", c), ("@d", g)));
    }

    /// <summary>
    /// Astra R66 H2, H3: a booking with a PASS on version 1 that was then corrected to version 2: the booking's own read returned only
    /// the current version's result (none), so the tablet's lookup said "nothing was recorded". Now every recorded result is returned
    /// (<c>outcomes</c>), each with the binding the server established for it, and the current version's result stays null.
    /// </summary>
    [Fact]
    public async Task R67_H2_every_recorded_result_is_returned_with_its_own_binding()
    {
        var D = new DateOnly(2034, 12, 2);
        await using var fl = await FloorAsync(D, "R67B", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", q, fl.Model, Stages.Machining);
        var r = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var pass = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, null);
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());
        // the reply carries the result list too
        Assert.Equal(1, pass.Body.GetProperty("outcomes").GetArrayLength());
        // the booking is returned and corrected to version 2
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupB, r, 1, Decisions.Return, ReturnReasons.WrongQuantity)).Status);
        var v2 = await Post(fl.OpM, $"/api/register/submissions/{r}/versions", new CorrectRequest(1, W(2), "two operations"));
        Assert.True(v2.Status == HttpStatusCode.OK, v2.ToString());

        var read = await Get(fl.Pqm, $"/api/register/submissions/{r}");
        Assert.Equal(JsonValueKind.Null, read.Body.GetProperty("outcome").ValueKind);   // version 2 has no result
        Assert.Equal([(1, "ReworkPass", "booking", (Guid?)r, (int?)1, (string?)null)], await OutcomesAsync(fl.Pqm, r));
        // version 2's result is recorded on its own, and both are listed, oldest first
        var fail = await Outcome(fl.SupA, r, 2, Decisions.ReworkFail, null);
        Assert.True(fail.Status == HttpStatusCode.OK, fail.ToString());
        Assert.Equal([(1, "ReworkPass", "booking", (Guid?)r, (int?)1, (string?)null), (2, "ReworkFail", "booking", (Guid?)r, (int?)2, (string?)null)], await OutcomesAsync(fl.Pqm, r));
        Assert.Equal("ReworkFail", (await Get(fl.Pqm, $"/api/register/submissions/{r}")).Body.GetProperty("outcome").GetProperty("decision").GetString());
        // a booking that is not a rework booking has no result list
        var other = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1));
        Assert.Equal(JsonValueKind.Null, (await Get(fl.Pqm, $"/api/register/submissions/{other}")).Body.GetProperty("outcomes").ValueKind);
    }

    /// <summary>
    /// Astra R66 M2: db/26's trigger walked at most 50 amendment links from the bound amendment, so a valid result against an amendment
    /// 51 links below the booking was refused (50263) though the API, which walks the whole history, accepted it. db/27 walks the whole
    /// history: results against the 50th and the 51st amendment are recorded, and an amendment of another booking is still refused.
    /// </summary>
    [Fact]
    public async Task R67_M2_a_result_against_an_amendment_51_links_down_is_recorded()
    {
        var D = new DateOnly(2034, 12, 3);
        await using var fl = await FloorAsync(D, "R67C", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", q, fl.Model, Stages.Machining);
        var fifty = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var fiftyOne = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var stranger = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        foreach (var id in new[] { fifty, fiftyOne, stranger })
        {
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupB, id, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status);
        }
        async Task<Guid> Chain(Guid root, int links)
        {
            var last = root;
            for (var i = 1; i <= links; i++)
            {
                fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
                var a = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(1 + i % 3), amends: last, reason: $"link {i}");
                Assert.True(a.Status == HttpStatusCode.Created, a.ToString());
                Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, a.Id, 1, Decisions.Approve)).Status);
                last = a.Id;
            }
            return last;
        }
        var last50 = await Chain(fifty, 50);
        var last51 = await Chain(fiftyOne, 51);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        foreach (var (booking, last) in new[] { (fifty, last50), (fiftyOne, last51) })
        {
            var ok = await Outcome(fl.SupA, booking, 1, Decisions.ReworkPass, last, 1);
            Assert.True(ok.Status == HttpStatusCode.OK, ok.ToString());
        }
        foreach (var (booking, last) in new[] { (fifty, last50), (fiftyOne, last51) })
            Assert.Equal([(1, "ReworkPass", "amendment", (Guid?)last, (int?)1, (string?)null)], await OutcomesAsync(fl.Pqm, booking));
        // the 51st link of one booking is still not another booking's history
        var e = await Assert.ThrowsAsync<SqlException>(() => StoreResultAsync(stranger, 1, Decisions.ReworkPass, fl.SupAId, fl.Clock.Now.UtcDateTime, last51, 1));
        Assert.Equal(50263, e.Number);
        Assert.Empty(await UnresolvedAsync(fifty, fiftyOne, stranger));
    }

    /// <summary>
    /// Astra R66 M3: db/26's count and its listing query saw an approved amendment at the named version and left out a result bound to
    /// ANOTHER booking's amendment, the very row the API reads as unknown. db/27 lists such rows by the API's rule (qa.RegisterUnresolvedBindings),
    /// counts them with the same procedure, and the results recorded before bindings were kept after an amendment ("before_binding").
    /// </summary>
    [Fact]
    public async Task R67_M3_the_upgrade_lists_a_binding_to_another_bookings_amendment()
    {
        var D = new DateOnly(2034, 12, 4);
        await using var fl = await FloorAsync(D, "R67D", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", q, fl.Model, Stages.Machining);
        var r = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var stranger = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var legacy = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        foreach (var id in new[] { r, stranger, legacy })
        {
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupB, id, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status);
        }
        var foreign = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(2), amends: stranger, reason: "the other booking's amendment");
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, foreign.Id, 1, Decisions.Approve)).Status);
        var amended = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(2), amends: legacy, reason: "two operations");
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, amended.Id, 1, Decisions.Approve)).Status);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(5);
        // R66's fixture: a row stored before db/26 that names the other booking's approved amendment at a real version
        await StoreResultAsync(r, 1, Decisions.ReworkPass, fl.SupAId, fl.Clock.Now.UtcDateTime, foreign.Id, 1, bypassTrigger: true);
        // and a result recorded before db/25 after the booking's own amendment was approved
        await StoreResultAsync(legacy, 1, Decisions.ReworkFail, fl.SupAId, fl.Clock.Now.UtcDateTime);

        Assert.Equal(new Dictionary<Guid, string> { [r] = R67Reason.OutsideHistory, [legacy] = R67Reason.BeforeBinding }, await UnresolvedAsync(r, stranger, legacy));
        Assert.Equal(R67Reason.OutsideHistory, (await OutcomesAsync(fl.Pqm, r)).Single().Reason);
        Assert.Equal(R67Reason.BeforeBinding, (await OutcomesAsync(fl.Pqm, legacy)).Single().Reason);
        // the upgrade counts them with that same procedure and says how to list them
        var total = await SqlFixture.Scalar<int>(F.MasterCs, "DECLARE @t TABLE (DecisionId bigint, SubmissionId uniqueidentifier, VersionNo int, Decision nvarchar(20), DecidedBy int, DecidedAt datetime2(3), EffectiveSubmissionId uniqueidentifier NULL, EffectiveVersion int NULL, Reason nvarchar(20)); INSERT INTO @t EXEC qa.RegisterUnresolvedBindings; SELECT COUNT(*) FROM @t");
        var messages = await SqlFixture.RunScriptMessages(F.MasterCs, "27_upgrade_master_register_r67");
        Assert.Contains(messages, m => m.Contains($"27_upgrade_master_register_r67.sql: {total} stored rework result(s) whose booking cannot be established", StringComparison.Ordinal)
            && m.Contains("EXEC qa.RegisterUnresolvedBindings", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("completed. Run 15", StringComparison.Ordinal));
        // L1: this row's refusal says only what is known: not "recorded before the register kept that"
        var again = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, null);
        Assert.Equal(["PASS", "1", R67Reason.OutsideHistory], Args(again));
        Assert.Contains("are not this booking at that version, nor a version of one of its own amendments", again.Body.GetProperty("title").GetString());
        Assert.DoesNotContain("recorded before the register kept", again.Body.GetProperty("title").GetString());
    }

    /// <summary>
    /// Astra R66 M1: a receipt that must leave out the entries (out of scope) was confirmed by its group number and members alone. Every
    /// group receipt now carries the signer and the digest of the frozen request (number, decision, members, the note written on every
    /// member, signer), computed the same way for the first answer, a replay, the out-of-scope replay and the lookup.
    /// </summary>
    [Fact]
    public async Task R67_M1_every_group_receipt_carries_the_signer_and_the_request_digest()
    {
        var D = new DateOnly(2034, 12, 5);
        await using var fl = await FloorAsync(D, "R67E", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string defect) => Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: fl.Model, die: fl.Die1);
        var a = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("CHATTERING"));
        var b = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, P("DIMENSION NG"));
        var sup = await F.CreateUserAsync("Supervisor", "CNC");   // a dedicated synthetic signer
        var sc = ClientFor(fl.App, await F.LoginAsync(sup.Username, sup.Password));
        var gid = Guid.NewGuid();
        var first = await Group(sc, gid, Decisions.Verify, (a, 1), (b, 1));
        Assert.True(first.Status == HttpStatusCode.OK, first.ToString());
        var members = first.Body.GetProperty("members").GetString()!;
        // the documented text, computed here independently of the server's code
        var text = $"{gid:N}\n{Decisions.Verify}\n{members}\n{RegisterService.GroupNote(gid, 2, null)}\n{sup.Id}";
        Assert.Equal($"Group {gid:N} (2 entries)", RegisterService.GroupNote(gid, 2, null));
        var expected = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
        void Receipt(Res x)
        {
            Assert.True(x.Status == HttpStatusCode.OK, x.ToString());
            Assert.Equal(sup.Id, x.Body.GetProperty("decidedBy").GetInt32());
            Assert.Equal(expected, x.Body.GetProperty("digest").GetString());
        }
        Receipt(first);
        Receipt(await Group(sc, gid, Decisions.Verify, (a, 1), (b, 1)));   // replay
        Receipt(await Settle(sc, gid));                                      // lookup
        // the signer loses the reviewer role: the receipts leave the entries out and still carry the signer and digest
        await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.Users SET RoleId = (SELECT Id FROM qa.Roles WHERE RoleName = N'QualityInspector') WHERE Id = @id; SELECT 1", ("@id", sup.Id));
        var sc2 = ClientFor(fl.App, await F.LoginAsync(sup.Username, sup.Password));
        var replayOutside = await Group(sc2, gid, Decisions.Verify, (a, 1), (b, 1));
        Receipt(replayOutside);
        Assert.True(replayOutside.Body.GetProperty("outOfScope").GetBoolean());
        var outside = await Settle(sc2, gid);
        Receipt(outside);
        Assert.True(outside.Body.GetProperty("outOfScope").GetBoolean());
        Assert.Equal(0, outside.Body.GetProperty("entries").GetArrayLength());
    }
}
