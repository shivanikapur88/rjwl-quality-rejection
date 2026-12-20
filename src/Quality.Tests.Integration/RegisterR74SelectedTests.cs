using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R74 part 3: selected verification and approval with frozen membership (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    private static async Task<JsonElement> RowOf(HttpClient c, int shopId, DateOnly d)
    {
        var r = await Get(c, $"/api/register/review/rows?shopId={shopId}&from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}");
        Assert.True(r.Status == HttpStatusCode.OK, r.ToString());
        Assert.False(r.Body.GetProperty("partial").GetBoolean());
        return Assert.Single(r.Body.GetProperty("rows").EnumerateArray());
    }

    private static (int Total, int Pending, int Verified, int Approved, int Awaiting, int Returned) Counts(JsonElement row) =>
        (row.GetProperty("total").GetInt32(), row.GetProperty("pendingVerification").GetInt32(), row.GetProperty("verified").GetInt32(),
         row.GetProperty("approved").GetInt32(), row.GetProperty("awaitingApproval").GetInt32(), row.GetProperty("returned").GetInt32());

    private static async Task<JsonElement> SubmissionOf(HttpClient c, Guid id) => (await Get(c, $"/api/register/submissions/{id}")).Body.GetProperty("submission");

    private static List<JsonElement> DecisionsOf(JsonElement s, string decision) =>
        s.GetProperty("decisions").EnumerateArray().Where(d => d.GetProperty("decision").GetString() == decision).ToList();

    /// <summary>
    /// R74 acceptance B (real API, synthetic): 20 bookings of one summary row. The Section Incharge returns one with its mandatory
    /// reason, leaves one unchecked, and confirms a frozen selection: one member changed after the selection was frozen (another
    /// Section Incharge verified it), so nothing is decided and a fresh selection is confirmed. The HOD approves 15 of the 18 verified,
    /// and the reply is lost: the same group number and members sent again record nothing more. The returned and the unchecked booking
    /// are not eligible for approval. The rows read: Total 20, Verified 18 (Approved 15 + awaiting approval 3), Returned 1, Pending 1.
    /// Continuation: the maker corrects the returned booking, its new version is verified (the first version and the reason are kept),
    /// and a booking that arrives after a selection was frozen is left untouched.
    /// </summary>
    [Fact]
    public async Task R74_B_select_verify_18_return_1_leave_1_and_approve_15_with_frozen_groups()
    {
        var D = new DateOnly(2035, 2, 20);
        await using var fl = await FloorAsync(D, "R74B", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload P(string fault = "Machining fault 1") => Matrix("G3B4", "3B", "MACHINING", fault, 1, fl.Model, Stages.Machining);
        var b = new List<Guid>();
        for (var k = 0; k < 20; k++) b.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, P()));
        Assert.Equal((20, 20, 0, 0, 0, 0), Counts(await RowOf(fl.SupA, fl.Cnc, D)));

        // return one on its own: the reason is mandatory
        Assert.NotEqual(HttpStatusCode.OK, (await DecideWhy(fl.SupA, b[18], 1, Decisions.Return, null)).Status);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, b[18], 1, Decisions.Return, ReturnReasons.WrongQuantity, "synthetic: count again")).Status);

        // failure 1: the selection b0..b17 is frozen; then another Section Incharge verifies b0 -> nothing of the group is decided
        var frozen = b.Take(18).Select(id => (id, 1)).ToArray();
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupB, b[0], 1, Decisions.Verify)).Status);
        var stale = await Group(fl.SupA, Guid.NewGuid(), Decisions.Verify, frozen);
        Assert.False(stale.Status == HttpStatusCode.OK, stale.ToString());
        Assert.Contains(b[0].ToString(), Args(stale));   // the member that changed is named (with the group number)
        foreach (var id in b.Skip(1).Take(17)) Assert.Equal(SubmissionStatus.Submitted, (await SubmissionOf(fl.SupA, id)).GetProperty("status").GetString());
        Assert.Equal((20, 18, 1, 0, 1, 1), Counts(await RowOf(fl.SupA, fl.Cnc, D)));

        // a fresh selection of the 17 still pending (b19 is left unchecked)
        var fresh = await Group(fl.SupA, Guid.NewGuid(), Decisions.Verify, b.Skip(1).Take(17).Select(id => (id, 1)).ToArray());
        Assert.True(fresh.Status == HttpStatusCode.OK, fresh.ToString());
        Assert.Equal((20, 1, 18, 0, 18, 1), Counts(await RowOf(fl.SupA, fl.Cnc, D)));

        // the returned and the unchecked booking cannot be approved
        foreach (var id in new[] { b[18], b[19] })
        {
            var no = await Group(fl.Pqm, Guid.NewGuid(), Decisions.Approve, (id, 1));
            Assert.False(no.Status == HttpStatusCode.OK, no.ToString());
            Assert.Empty(DecisionsOf(await SubmissionOf(fl.Pqm, id), Decisions.Approve));
        }

        // failure 2: the HOD approves 15 of the 18 verified; the reply is lost and the same group is sent again
        var hodGroup = Guid.NewGuid();
        var chosen = b.Take(15).Select(id => (id, 1)).ToArray();
        var first = await Group(fl.Pqm, hodGroup, Decisions.Approve, chosen);
        Assert.True(first.Status == HttpStatusCode.OK, first.ToString());
        var retry = await Group(fl.Pqm, hodGroup, Decisions.Approve, chosen);
        Assert.True(retry.Status == HttpStatusCode.OK, retry.ToString());
        Assert.True(retry.Body.GetProperty("replayed").GetBoolean());
        foreach (var id in b.Take(15)) Assert.Single(DecisionsOf(await SubmissionOf(fl.Pqm, id), Decisions.Approve));
        foreach (var id in b.Skip(15)) Assert.Empty(DecisionsOf(await SubmissionOf(fl.Pqm, id), Decisions.Approve));
        var hodRow = await RowOf(fl.Pqm, fl.Cnc, D);
        Assert.Equal((20, 1, 18, 15, 3, 1), Counts(hodRow));
        var siRow = await RowOf(fl.SupA, fl.Cnc, D);
        Assert.Equal(Counts(hodRow), Counts(siRow));

        // continuation: the maker corrects the returned booking; its new version is verified. A booking that arrives after the
        // selection {b18 v2} is frozen is left untouched.
        var corrected = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{b[18]}/versions", new CorrectRequest(1, P() with { Remarks = "synthetic: one wheel, counted again" }, "synthetic: counted again")));
        Assert.True(corrected.Status == HttpStatusCode.OK, corrected.ToString());
        var late = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, P());
        var v2 = await Group(fl.SupA, Guid.NewGuid(), Decisions.Verify, (b[18], 2));
        Assert.True(v2.Status == HttpStatusCode.OK, v2.ToString());
        var s18 = await SubmissionOf(fl.Pqm, b[18]);
        Assert.Equal(SubmissionStatus.Verified, s18.GetProperty("status").GetString());
        Assert.Equal(2, s18.GetProperty("versions").GetArrayLength());
        var ret = Assert.Single(DecisionsOf(s18, Decisions.Return));
        Assert.Equal(1, ret.GetProperty("versionNo").GetInt32());
        Assert.Equal(ReturnReasons.WrongQuantity, ret.GetProperty("reasonCode").GetString());
        Assert.Equal(2, Assert.Single(DecisionsOf(s18, Decisions.Verify)).GetProperty("versionNo").GetInt32());
        var lateS = await SubmissionOf(fl.Pqm, late);
        Assert.Equal(SubmissionStatus.Submitted, lateS.GetProperty("status").GetString());
        Assert.Equal(0, lateS.GetProperty("decisions").GetArrayLength());
        var after = await RowOf(fl.Pqm, fl.Cnc, D);
        Assert.Equal((21, 2, 19, 15, 4, 0), Counts(after));

        if (Environment.GetEnvironmentVariable("R74_EVIDENCE_B") is { Length: > 0 } path)
        {
            object C(JsonElement r) { var c = Counts(r); return new { total = c.Total, pendingVerification = c.Pending, verified = c.Verified, approved = c.Approved, awaitingApproval = c.Awaiting, returned = c.Returned }; }
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
            {
                synthetic = true, day = D, bookings = 20,
                failure1 = new { refusedCode = stale.Code, named = Args(stale), decidedInGroup = 0 },
                failure2 = new { groupId = hodGroup, replayed = retry.Body.GetProperty("replayed").GetBoolean(), approvalsPerMember = 1, unselectedApproved = 0 },
                acceptance = C(hodRow), continuation = C(after),
                returnedVersions = 2, returnReason = ReturnReasons.WrongQuantity, lateBookingDecisions = 0,
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
