using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R55 (plant replies of 7 Dec 2026): maker -> verifier (Section Incharge) -> approver (HOD), with Register:ApprovalLevels = 2.
/// Synthetic accounts: the operator is the maker, a supervisor the verifier, the plant Quality Manager the approver.
/// </summary>
public sealed partial class RegisterTests
{
    private static async Task<Res> DecideWhy(HttpClient c, Guid id, int version, string decision, string? reason, string? note = null) =>
        await Read(await c.PostAsJsonAsync($"/api/register/submissions/{id}/decision", new DecideRequest(version, decision, note, null, reason)));

    private static async Task<JsonElement> Summary(HttpClient c, DateOnly d, string? status = null) =>
        (await Get(c, $"/api/register/review/summary?from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}" + (status is null ? "" : $"&status={status}"))).Body;

    private static string StatusOf(Res r) => r.Body.GetProperty("submission").GetProperty("status").GetString()!;

    [Fact]
    public async Task R55_a_wrong_entry_is_returned_corrected_reverified_and_the_approver_approves_the_exact_verified_version()
    {
        var D = new DateOnly(2033, 2, 1);
        await using var fl = await FloorAsync(D, "R55A", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));

        // the maker cannot verify or approve their own entry; nothing skips verification
        Assert.Equal((HttpStatusCode.Forbidden, "not_reviewer"), ((await Decide(fl.OpG, id, 1, Decisions.Verify)) is var self ? (self.Status, self.Code) : default));
        Assert.Equal("not_verified", (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Code);
        Assert.Equal("not_verified", (await Decide(fl.SupA, id, 1, Decisions.Approve)).Code);

        // "Wrong Entry" needs a reason; "Other" needs words
        Assert.Equal("reason_required", (await DecideWhy(fl.SupA, id, 1, Decisions.Return, null, "wrong")).Code);
        Assert.Equal("reason_required", (await DecideWhy(fl.SupA, id, 1, Decisions.Return, "Typo", "wrong")).Code);
        Assert.Equal("note_required", (await DecideWhy(fl.SupA, id, 1, Decisions.Return, ReturnReasons.Other)).Code);
        var ret = await DecideWhy(fl.SupA, id, 1, Decisions.Return, ReturnReasons.WrongDefect);
        Assert.Equal(HttpStatusCode.OK, ret.Status);
        Assert.Equal(SubmissionStatus.Returned, StatusOf(ret));
        var dec = Assert.Single(ret.Body.GetProperty("submission").GetProperty("decisions").EnumerateArray());
        Assert.Equal(ReturnReasons.WrongDefect, dec.GetProperty("reasonCode").GetString());

        // the verifier cannot edit the booking; the maker corrects it with a reason, and the original stays in the history
        Assert.NotEqual(HttpStatusCode.OK, (await Read(await fl.SupA.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(1, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Pin Deep", model: fl.Model, die: fl.Die1), "fix")))).Status);
        var fixedV = await Read(await fl.OpG.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(1, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Pin Deep", model: fl.Model, die: fl.Die1), "the defect was pin deep")));
        Assert.Equal(HttpStatusCode.OK, fixedV.Status);
        Assert.Equal(SubmissionStatus.Submitted, StatusOf(fixedV));
        Assert.Equal("Pending For Verification", fixedV.Body.GetProperty("statusText").GetString());
        var versions = fixedV.Body.GetProperty("submission").GetProperty("versions").EnumerateArray().ToList();
        Assert.Equal(["Cold Shot", "Pin Deep"], versions.Select(v => v.GetProperty("payload").GetProperty("defect").GetString()));
        Assert.Equal("the defect was pin deep", versions[1].GetProperty("note").GetString());

        // the verifier re-checks version 2 ("Correct Entry"); a stale screen on version 1 is refused
        Assert.Equal("stale_version", (await Decide(fl.SupA, id, 1, Decisions.Verify)).Code);
        var ver = await Decide(fl.SupA, id, 2, Decisions.Verify);
        Assert.Equal(HttpStatusCode.OK, ver.Status);
        Assert.Equal(SubmissionStatus.Verified, StatusOf(ver));
        // a second verifier acting on the same entry is refused, and cannot return it either; nor can it be voided now
        Assert.Equal("already_verified", (await Decide(fl.SupB, id, 2, Decisions.Verify)).Code);
        Assert.Equal("already_verified", (await DecideWhy(fl.SupB, id, 2, Decisions.Return, ReturnReasons.WrongQuantity)).Code);
        // a supervisor cannot give final approval; the maker cannot change a verified entry
        Assert.Equal("approver_only", (await Decide(fl.SupB, id, 2, Decisions.Approve)).Code);
        Assert.Equal(HttpStatusCode.Conflict, (await Read(await fl.OpG.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(2, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 2, "Pin Deep", model: fl.Model, die: fl.Die1), "late")))).Status);
        // not yet in any posted figure
        var morning = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("figures");
        Assert.Equal((0, 1, 0, 1), (morning.GetProperty("rejectedApproved").GetInt32(), morning.GetProperty("rejectedAwaitingSignOff").GetInt32(),
            morning.GetProperty("awaitingVerification").GetInt32(), morning.GetProperty("awaitingApproval").GetInt32()));

        // the approver (HOD) approves the exact verified version; the signature is for version 2
        var ok = await Decide(fl.Pqm, id, 2, Decisions.Approve);
        Assert.Equal(HttpStatusCode.OK, ok.Status);
        var sub = ok.Body.GetProperty("submission");
        Assert.Equal((SubmissionStatus.Approved, 2, fl.PqmId), (sub.GetProperty("status").GetString(), sub.GetProperty("approvedVersion").GetInt32(), sub.GetProperty("approvedBy").GetInt32()));
        Assert.Equal([Decisions.Return, Decisions.Verify, Decisions.Approve], sub.GetProperty("decisions").EnumerateArray().Select(d => d.GetProperty("decision").GetString()));
        morning = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("figures");
        Assert.Equal((1, 0, 0, 0, true), (morning.GetProperty("rejectedApproved").GetInt32(), morning.GetProperty("rejectedAwaitingSignOff").GetInt32(),
            morning.GetProperty("awaitingVerification").GetInt32(), morning.GetProperty("awaitingApproval").GetInt32(), morning.GetProperty("twoLevel").GetBoolean()));
    }

    [Fact]
    public async Task R55_the_verifier_of_an_entry_cannot_approve_it_and_the_approver_may_return_a_verified_entry()
    {
        var D = new DateOnly(2033, 2, 2);
        await using var fl = await FloorAsync(D, "R55B", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var a = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
        var b = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
        // the plant Quality Manager covers verification of a, so a must be approved by someone else
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, a, 1, Decisions.Verify)).Status);
        Assert.Equal("verifier_cannot_approve", (await Decide(fl.Pqm, a, 1, Decisions.Approve)).Code);
        // the approver returns a verified entry with a reason; it goes back to the maker
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, b, 1, Decisions.Verify)).Status);
        var back = await DecideWhy(fl.Pqm, b, 1, Decisions.Return, ReturnReasons.WrongQuantity, "two wheels on the trolley");
        Assert.Equal(SubmissionStatus.Returned, StatusOf(back));
        var mine = (await Get(fl.OpG, $"/api/register/submissions?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&status=Returned")).Body.EnumerateArray().Single();
        Assert.Equal(b, mine.GetProperty("submission").GetProperty("submissionId").GetGuid());
        // the summary keeps the returned one apart from the verified one
        var verified = await Summary(fl.Pqm, D);
        Assert.Equal(SubmissionStatus.Verified, verified.GetProperty("status").GetString());
        var row = Assert.Single(verified.GetProperty("groups").EnumerateArray());
        Assert.Equal((1, "wheels", fl.Model), (row.GetProperty("quantity").GetInt32(), row.GetProperty("unit").GetString(), row.GetProperty("modelId").GetInt32()));
        Assert.Equal(fl.PqmId, Assert.Single(row.GetProperty("entries").EnumerateArray()).GetProperty("verifiedBy").GetInt32());
        var returned = Assert.Single((await Summary(fl.SupA, D, SubmissionStatus.Returned)).GetProperty("groups").EnumerateArray());
        var e = Assert.Single(returned.GetProperty("entries").EnumerateArray());
        Assert.Equal((ReturnReasons.WrongQuantity, "two wheels on the trolley"), (e.GetProperty("returnReason").GetString(), e.GetProperty("returnNote").GetString()));
        // an operator and management have no review summary
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(fl.OpG, $"/api/register/review/summary?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Get(fl.Mgmt, $"/api/register/review/summary?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Status);
    }

    [Fact]
    public async Task R55_ten_bookings_make_one_summary_row_and_one_wrong_booking_is_returned_on_its_own()
    {
        var D = new DateOnly(2033, 2, 3);
        await using var fl = await FloorAsync(D, "R55C", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var ids = new List<Guid>();
        for (var i = 0; i < 10; i++)
        {
            fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
            ids.Add(await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1)));
        }
        // a warm-up and a rework entry of the same shift form rows of their own
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 2, model: fl.Model, die: fl.Die1));

        var s = await Summary(fl.SupA, D);
        Assert.Equal((SubmissionStatus.Submitted, true, 11), (s.GetProperty("status").GetString(), s.GetProperty("twoLevel").GetBoolean(), s.GetProperty("entries").GetInt32()));
        var rows = s.GetProperty("groups").EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);
        var cold = rows.Single(r => r.GetProperty("defect").GetString() == "Cold Shot");
        Assert.Equal((10, 10, "2033-02-03", "A", "GDC-CAST"), (cold.GetProperty("quantity").GetInt32(), cold.GetProperty("entries").GetArrayLength(),
            cold.GetProperty("productionDate").GetString(), cold.GetProperty("shiftCode").GetString(), cold.GetProperty("stationCode").GetString()));
        Assert.Equal(ids, cold.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("submissionId").GetGuid()));

        // the seventh punch was really a blow hole: the verifier returns that one only, and verifies the other nine
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, ids[6], 1, Decisions.Return, ReturnReasons.WrongDefect)).Status);
        foreach (var id in ids.Where(x => x != ids[6])) Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, id, 1, Decisions.Verify)).Status);

        Assert.Equal((2, "Warm-Up"), Assert.Single((await Summary(fl.SupA, D)).GetProperty("groups").EnumerateArray()) is var w ? (w.GetProperty("quantity").GetInt32(), w.GetProperty("category").GetString() == RejectCategory.WarmUp ? "Warm-Up" : "?") : default);   // only the warm-up (2 wheels) is left to verify
        var forHod = Assert.Single((await Summary(fl.Pqm, D)).GetProperty("groups").EnumerateArray());
        Assert.Equal((9, SubmissionStatus.Verified), (forHod.GetProperty("quantity").GetInt32(), forHod.GetProperty("status").GetString()));
        var back = Assert.Single((await Summary(fl.SupA, D, SubmissionStatus.Returned)).GetProperty("groups").EnumerateArray());
        Assert.Equal(ids[6], Assert.Single(back.GetProperty("entries").EnumerateArray()).GetProperty("submissionId").GetGuid());

        // where all ten stand: 9 awaiting approval, 1 returned to the maker; the warm-up awaits verification
        var h = (await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={D:yyyy-MM-dd}&shiftCode=A")).Body;
        Assert.Equal((1, 9, 1), (h.GetProperty("pending").GetInt32(), h.GetProperty("awaitingApproval").GetInt32(), h.GetProperty("returned").GetInt32()));
        Assert.Contains(h.GetProperty("exceptions").EnumerateArray(), x => x.GetString() == "9 verified and awaiting approval");
        Assert.Contains(h.GetProperty("exceptions").EnumerateArray(), x => x.GetString() == "1 pending for verification");

        // the HOD approves the nine; management sees 9 approved wheels, 1 awaiting sign-off (the returned one is not counted as
        // awaiting: it is with its maker), the warm-up apart, and the queues by who must act
        foreach (var id in ids.Where(x => x != ids[6])) Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status);
        var f = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("figures");
        // R59 revised: Warm-Up is in total rejection, so the 2 warm-up wheels still to verify are awaiting sign-off
        Assert.Equal((9, 2, 0, 1, 0, 1), (f.GetProperty("rejectedApproved").GetInt32(), f.GetProperty("rejectedAwaitingSignOff").GetInt32(), f.GetProperty("warmUpApproved").GetInt32(),
            f.GetProperty("awaitingVerification").GetInt32(), f.GetProperty("awaitingApproval").GetInt32(), f.GetProperty("returned").GetInt32()));
        var posted = await SqlFixture.Scalar<int>(F.MasterCs, $"SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE Status = N'Approved' AND ProductionDate = '{D:yyyy-MM-dd}' AND ShopId = {fl.Gdc}");
        Assert.Equal(9, posted);
    }

    [Fact]
    public async Task R55_with_one_level_the_earlier_review_is_unchanged_and_verify_is_refused()
    {
        var D = new DateOnly(2033, 2, 4);
        await using var fl = await FloorAsync(D, "R55D");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
        Assert.Equal("decision_unknown", (await Decide(fl.SupA, id, 1, Decisions.Verify)).Code);
        var ok = await Decide(fl.SupA, id, 1, Decisions.Approve);
        Assert.Equal(SubmissionStatus.Approved, StatusOf(ok));
        Assert.Equal("Approved and posted", ok.Body.GetProperty("statusText").GetString());
        var f = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("figures");
        Assert.Equal((1, false), (f.GetProperty("rejectedApproved").GetInt32(), f.GetProperty("twoLevel").GetBoolean()));
    }
}
