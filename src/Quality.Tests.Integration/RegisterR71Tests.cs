using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R71: Astra's review of R70 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    /// <summary>
    /// Astra R70 M1, real API: v1's PASS is stored, its reply lost, and the booking is returned. While it is still Returned at v1
    /// (before the maker corrects it), the same v1 press sent again is answered by the stored result, never "outcome_closed", which the
    /// tablet would read as "not recorded". A different result is told what is recorded. After the correction to v2 the stored v1
    /// result still answers, and v2 takes its own result.
    /// </summary>
    [Fact]
    public async Task R71_M1_a_resend_while_the_booking_is_returned_at_v1_is_answered_by_the_stored_result()
    {
        var D = new DateOnly(2034, 9, 11);
        await using var fl = await FloorAsync(D, "R71A", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var w = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 1", 1, fl.Model, Stages.Machining));

        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "synthetic weld ok")).Status);   // reply lost
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupB, w, 1, Decisions.Return, ReturnReasons.WrongDefect)).Status);
        Assert.Equal(1, (await Get(fl.Pqm, $"/api/register/submissions/{w}")).Body.GetProperty("submission").GetProperty("currentVersion").GetInt32());

        // returned, still at v1: the same press is a replay of the stored result (R70 answered outcome_closed)
        var again = await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "synthetic weld ok");
        Assert.True(again.Status == HttpStatusCode.OK, again.ToString());
        var v1 = Assert.Single(again.Body.GetProperty("outcomes").EnumerateArray());
        Assert.Equal((1, Decisions.ReworkPass, "synthetic weld ok"), (v1.GetProperty("versionNo").GetInt32(), v1.GetProperty("decision").GetString(), v1.GetProperty("note").GetString()));
        // a different result, a different note or another signer: told what is recorded, never "closed"
        Assert.Equal("outcome_recorded", (await Decide(fl.SupA, w, 1, Decisions.ReworkFail, "synthetic weld ok")).Code);
        Assert.Equal(["PASS", "", "", "note"], Args(await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "another synthetic note")));
        Assert.Equal("outcome_recorded", (await Decide(fl.SupB, w, 1, Decisions.ReworkPass, "synthetic weld ok")).Code);

        // a returned booking with NO result on the version pressed is still closed to a new result
        var w2 = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 2", 1, fl.Model, Stages.Machining));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupB, w2, 1, Decisions.Return, ReturnReasons.WrongDefect)).Status);
        Assert.Equal("outcome_closed", (await Decide(fl.SupA, w2, 1, Decisions.ReworkPass)).Code);

        // corrected to v2: the v1 press is still answered by its stored result; v2 takes its own result
        Assert.Equal(HttpStatusCode.OK, (await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{w}/versions",
            new CorrectRequest(1, Matrix("G3B4", "3B", "WELD", "Weld fault 3", 1, fl.Model, Stages.Machining), "defect")))).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "synthetic weld ok")).Status);
        var v2 = await Decide(fl.SupA, w, 2, Decisions.ReworkFail, "synthetic second weld");
        Assert.True(v2.Status == HttpStatusCode.OK, v2.ToString());
        Assert.Equal(2, v2.Body.GetProperty("outcomes").GetArrayLength());
        Assert.Equal(2, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision IN (N'ReworkPass', N'ReworkFail')", ("@id", w)));
    }

    /// <summary>
    /// Astra R70 L1: the server trims a rework note of exactly the characters the tablet trims (NoteSpace / OC_SPACE): U+0085 around
    /// a note is trimmed (the tablet now trims it too), U+FEFF is trimmed (.NET's Trim() kept it, JavaScript trimmed it), and case and
    /// inner spaces are kept.
    /// </summary>
    [Fact]
    public async Task R71_L1_the_note_is_trimmed_of_the_same_characters_as_on_the_tablet()
    {
        var D = new DateOnly(2034, 9, 12);
        await using var fl = await FloorAsync(D, "R71B", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var w = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 1", 1, fl.Model, Stages.Machining));

        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "\u0085SYN\u0085")).Status);
        var o = Assert.Single((await Get(fl.Pqm, $"/api/register/submissions/{w}")).Body.GetProperty("outcomes").EnumerateArray());
        Assert.Equal("SYN", o.GetProperty("note").GetString());
        foreach (var same in new[] { "SYN", "\uFEFFSYN", " SYN\u3000", "\u2028SYN\t" })
            Assert.True((await Decide(fl.SupA, w, 1, Decisions.ReworkPass, same)).Status == HttpStatusCode.OK, $"replay of {same.Length} chars");
        Assert.Equal("outcome_recorded", (await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "syn")).Code);    // case is kept
        Assert.Equal("outcome_recorded", (await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "S YN")).Code);   // inner spaces are kept

        // a note of only those characters is no note
        var w2 = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 2", 1, fl.Model, Stages.Machining));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w2, 1, Decisions.ReworkFail, "\uFEFF\u0085 ")).Status);
        Assert.Equal(JsonValueKind.Null, Assert.Single((await Get(fl.Pqm, $"/api/register/submissions/{w2}")).Body.GetProperty("outcomes").EnumerateArray()).GetProperty("note").ValueKind);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, w2, 1, Decisions.ReworkFail)).Status);
    }
}
