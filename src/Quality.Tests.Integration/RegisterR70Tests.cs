using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R70: Astra's review of R69 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    /// <summary>
    /// Astra R69 H1, real API: v1's PASS is stored but its reply is lost, the booking is returned and corrected to v2, and the tablet
    /// then sends the same v1 press again. The stored v1 result answers (a replay of the signer's own press), never "stale version",
    /// which the tablet would read as "not recorded". A different result or note for v1 is told what is recorded. A signer who lost
    /// the shop is refused before any replay (the booking is not found for them), so the tablet keeps the press for the HOD's reconciliation.
    /// </summary>
    [Fact]
    public async Task R70_H1_a_delayed_resend_of_a_stored_v1_result_after_correction_to_v2_is_answered_by_the_stored_result()
    {
        var D = new DateOnly(2034, 9, 4);
        await using var fl = await FloorAsync(D, "R70A", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var w = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 1", 1, fl.Model, Stages.Machining));

        var pass = await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "  passed at FI ");
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());   // stored; the tablet never sees this reply

        // the booking is returned and corrected: v2
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupB, w, 1, Decisions.Return, ReturnReasons.WrongDefect)).Status);
        var fix = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{w}/versions",
            new CorrectRequest(1, Matrix("G3B4", "3B", "WELD", "Weld fault 2", 1, fl.Model, Stages.Machining), "defect")));
        Assert.True(fix.Status == HttpStatusCode.OK, fix.ToString());
        Assert.Equal(2, (await Get(fl.Pqm, $"/api/register/submissions/{w}")).Body.GetProperty("submission").GetProperty("currentVersion").GetInt32());

        // the delayed resend of the same v1 press (same note, trimmed as stored): the stored v1 result, not stale_version
        var again = await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "passed at FI");
        Assert.True(again.Status == HttpStatusCode.OK, again.ToString());
        var v1 = again.Body.GetProperty("outcomes").EnumerateArray().Single(o => o.GetProperty("versionNo").GetInt32() == 1);
        Assert.Equal((Decisions.ReworkPass, "passed at FI"), (v1.GetProperty("decision").GetString(), v1.GetProperty("note").GetString()));
        Assert.Equal(2, again.Body.GetProperty("submission").GetProperty("currentVersion").GetInt32());

        // a different result, or the same result with another note, for v1: told what is recorded, nothing new is stored
        var fail = await Decide(fl.SupA, w, 1, Decisions.ReworkFail, "passed at FI");
        Assert.Equal((HttpStatusCode.Conflict, "outcome_recorded"), (fail.Status, fail.Code));
        var note = await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "passed at the leak station");
        Assert.Equal((HttpStatusCode.Conflict, "outcome_recorded"), (note.Status, note.Code));
        Assert.Contains("different note", note.Body.GetProperty("title").GetString());
        // another signer's press for v1 is told who recorded it, never a replay
        Assert.Equal("outcome_recorded", (await Decide(fl.SupB, w, 1, Decisions.ReworkPass, "passed at FI")).Code);
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision IN (N'ReworkPass', N'ReworkFail')", ("@id", w)));

        // v1 has no result and the booking moved on: stale_version, as before (nothing stored for the version pressed)
        var w2 = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 3", 1, fl.Model, Stages.Machining));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupB, w2, 1, Decisions.Return, ReturnReasons.WrongDefect)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{w2}/versions",
            new CorrectRequest(1, Matrix("G3B4", "3B", "WELD", "Weld fault 4", 1, fl.Model, Stages.Machining), "defect")))).Status);
        Assert.Equal("stale_version", (await Decide(fl.SupA, w2, 1, Decisions.ReworkPass)).Code);

        // the signer loses the shop: refused before any replay (the tablet keeps the press for the HOD)
        await SqlFixture.Scalar<int>(F.MasterCs, $"DELETE qa.UserShops WHERE UserId = {fl.SupAId} AND ShopId = {fl.Cnc}; SELECT 1");
        // (the booking is no longer readable for them: not_found, as for any booking outside their shops; never a replay)
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "passed at FI")) is var lost ? (lost.Status, lost.Code) : default);
        Assert.Equal(HttpStatusCode.NotFound, (await Get(fl.SupA, $"/api/register/submissions/{w}")).Status);   // the tablet's lookup: kept for the HOD
    }

    /// <summary>
    /// Astra R69 M1: the replay compares the note too. Two presses of the same result on the same version with different notes are not
    /// both confirmed: the second is told a result is recorded with a different note. The note is in the booking's outcomes.
    /// </summary>
    [Fact]
    public async Task R70_M1_the_same_result_with_a_different_note_is_not_confirmed_as_a_replay()
    {
        var D = new DateOnly(2034, 9, 5);
        await using var fl = await FloorAsync(D, "R70B", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var w = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 1", 1, fl.Model, Stages.Machining));

        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w, 1, Decisions.ReworkFail, "crack at spoke")).Status);
        var same = await Decide(fl.SupA, w, 1, Decisions.ReworkFail, " crack at spoke  ");
        Assert.True(same.Status == HttpStatusCode.OK, same.ToString());   // the same note, as stored: a replay
        var other = await Decide(fl.SupA, w, 1, Decisions.ReworkFail, "porosity");
        Assert.Equal((HttpStatusCode.Conflict, "outcome_recorded"), (other.Status, other.Code));
        Assert.Contains("different note", other.Body.GetProperty("title").GetString());
        Assert.Equal(["FAIL", "", "", "note"], Args(other));   // the 4th value tells the tablet the note differs
        Assert.Equal(3, Args(await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "crack at spoke")).Count);   // another result: no 4th value
        var none = await Decide(fl.SupA, w, 1, Decisions.ReworkFail);
        Assert.Equal("outcome_recorded", none.Code);   // no note against a stored note: also different

        var read = (await Get(fl.Pqm, $"/api/register/submissions/{w}")).Body;
        var o = Assert.Single(read.GetProperty("outcomes").EnumerateArray());
        Assert.Equal("crack at spoke", o.GetProperty("note").GetString());

        // a result recorded without a note replays without one, and a note sent later is a different press
        var w2 = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 2", 1, fl.Model, Stages.Machining));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w2, 1, Decisions.ReworkPass, "   ")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w2, 1, Decisions.ReworkPass)).Status);
        Assert.Equal("outcome_recorded", (await Decide(fl.SupA, w2, 1, Decisions.ReworkPass, "late note")).Code);
        Assert.Equal(JsonValueKind.Null, Assert.Single((await Get(fl.Pqm, $"/api/register/submissions/{w2}")).Body.GetProperty("outcomes").EnumerateArray()).GetProperty("note").ValueKind);
    }
}
