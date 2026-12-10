using System.Net;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R73: Astra's review of R72 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    /// <summary>
    /// Astra R72 M2, real API: a refusal of a rework result names the request it refused (<c>request</c>: the action, the booking, and
    /// for a decision its version and decision), with the status the register uses for that code, so the tablet can tell the
    /// register's answer to exactly its press from a gateway's 404 or a known code on another status. A read the register refuses
    /// names the booking read. A successful answer carries no <c>request</c>.
    /// </summary>
    [Fact]
    public async Task R73_M2_a_refusal_names_the_request_it_refused()
    {
        var D = new DateOnly(2034, 9, 18);
        await using var fl = await FloorAsync(D, "R73A", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var w = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 1", 1, fl.Model, Stages.Machining));

        static void Names(Res r, HttpStatusCode status, string code, string action, Guid id, int? version = null, string? decision = null)
        {
            Assert.True(r.Status == status, r.ToString());
            Assert.Equal(code, r.Code);
            var q = r.Body.GetProperty("request");
            Assert.Equal(action, q.GetProperty("action").GetString());
            Assert.Equal(id, q.GetProperty("submissionId").GetGuid());
            if (version is int v) Assert.Equal(v, q.GetProperty("version").GetInt32());
            if (decision is not null) Assert.Equal(decision, q.GetProperty("decision").GetString());
        }

        // the HOD may read the booking but does not record its rework result: 403 outcome_section_incharge, naming the press
        Names(await Decide(fl.Pqm, w, 1, Decisions.ReworkPass), HttpStatusCode.Forbidden, "outcome_section_incharge", "decision", w, 1, Decisions.ReworkPass);
        // no such booking: 404 not_found, naming the press; and the read of it: 404 not_found, naming the read
        var none = Guid.NewGuid();
        Names(await Decide(fl.SupA, none, 2, Decisions.ReworkFail), HttpStatusCode.NotFound, "not_found", "decision", none, 2, Decisions.ReworkFail);
        Names(await Get(fl.SupA, $"/api/register/submissions/{none}"), HttpStatusCode.NotFound, "not_found", "read", none);
        // a version that is not the current one: 409 stale_version, naming the version sent
        Names(await Decide(fl.SupA, w, 3, Decisions.ReworkPass), HttpStatusCode.Conflict, "stale_version", "decision", w, 3, Decisions.ReworkPass);

        // recorded: the answer is the booking, with no `request`; the read too
        var ok = await Decide(fl.SupA, w, 1, Decisions.ReworkPass, "synthetic weld ok");
        Assert.True(ok.Status == HttpStatusCode.OK, ok.ToString());
        Assert.False(ok.Body.TryGetProperty("request", out _));
        Assert.False((await Get(fl.SupA, $"/api/register/submissions/{w}")).Body.TryGetProperty("request", out _));
        // another result on the stored version: 409 outcome_recorded, naming the press refused
        Names(await Decide(fl.SupA, w, 1, Decisions.ReworkFail), HttpStatusCode.Conflict, "outcome_recorded", "decision", w, 1, Decisions.ReworkFail);
    }
}
