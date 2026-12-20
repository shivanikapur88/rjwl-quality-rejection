using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Quality.Api.Infrastructure;
using Quality.Core.Register;
using Quality.Data;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R66: Astra's review of R65 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    /// <summary>A rework result written straight to the table, as a result recorded before db/25 kept its binding (NULL binding), or
    /// with a binding the API never writes (db/26's trigger is lifted for that row only: test databases only).</summary>
    private async Task StoreResultAsync(Guid booking, int version, string decision, int by, DateTime at, Guid? effectiveId = null, int? effectiveVersion = null, bool bypassTrigger = false)
    {
        await using var c = new SqlConnection(F.MasterCs);
        await c.OpenAsync();
        if (bypassTrigger) await SqlFixture.Exec(c, "DISABLE TRIGGER qa.TR_RegisterDecisions_EffectiveBinding ON qa.RegisterDecisions;");
        try
        {
            await using var cmd = new SqlCommand("INSERT INTO qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt, EffectiveSubmissionId, EffectiveVersion) VALUES (@s, @v, @d, @by, @at, @e, @ev);", c);
            cmd.Parameters.AddWithValue("@s", booking); cmd.Parameters.AddWithValue("@v", version); cmd.Parameters.AddWithValue("@d", decision); cmd.Parameters.AddWithValue("@by", by);
            cmd.Parameters.Add(new SqlParameter("@at", System.Data.SqlDbType.DateTime2) { Value = at });
            cmd.Parameters.AddWithValue("@e", (object?)effectiveId ?? DBNull.Value); cmd.Parameters.AddWithValue("@ev", (object?)effectiveVersion ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync();
        }
        finally { if (bypassTrigger) await SqlFixture.Exec(c, "ENABLE TRIGGER qa.TR_RegisterDecisions_EffectiveBinding ON qa.RegisterDecisions;"); }
    }

    /// <summary>The recorded result of a booking as the entry's own read shows it (R66 "outcome"): (result, binding kind, bound
    /// number, bound version).</summary>
    private static async Task<(string? Outcome, string? Binding, Guid? Id, int? Version)> ReviewedOutcomeAsync(HttpClient reader, DateOnly d, Guid booking)
    {
        var x = await Get(reader, $"/api/register/submissions/{booking}");
        Assert.True(x.Status == HttpStatusCode.OK, x.ToString());
        if (!x.Body.TryGetProperty("outcome", out var e) || e.ValueKind != JsonValueKind.Object) return (null, null, null, null);
        static string? S(JsonElement x, string n) => x.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return (S(e, "decision"), S(e, "binding"),
            e.TryGetProperty("boundId", out var i) && i.ValueKind == JsonValueKind.String ? i.GetGuid() : null,
            e.TryGetProperty("boundVersion", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null);
    }

    /// <summary>R66 (Astra R65 H1): the review summary shows the binding of a result recorded on a booking still awaiting approval.</summary>
    private static async Task<string?> SummaryBindingAsync(HttpClient reviewer, DateOnly d, Guid booking, string status)
    {
        var summary = await Get(reviewer, $"/api/register/review/summary?from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}&status={status}");
        Assert.True(summary.Status == HttpStatusCode.OK, summary.ToString());
        var e = summary.Body.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("entries").EnumerateArray()).Single(x => x.GetProperty("submissionId").GetGuid() == booking);
        return e.TryGetProperty("outcomeBinding", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }

    /// <summary>
    /// Astra R65 H1: a PASS recorded before db/25 kept the binding (NULL) on a one-operation booking, then a three-operation amendment
    /// approved the next day. R65 answered the same PASS naming the amendment as a replay, bound to the amendment (a PASS for work
    /// nobody inspected). Now a result recorded before any amendment was approved is established as the booking as booked, at its
    /// version: the request naming the amendment is told so (never a replay), and the review summary says "booking". A result recorded
    /// AFTER an amendment was approved cannot be established: "outcome_binding_unknown", and the summary says "unknown" (the HOD
    /// reconciles it), never the amendment in force now.
    /// </summary>
    [Fact]
    public async Task R66_H1_a_result_recorded_before_bindings_is_never_reported_for_a_later_amendment()
    {
        var D = new DateOnly(2034, 11, 1);
        await using var fl = await FloorAsync(D, "R66A", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", q, fl.Model, Stages.Machining);
        var early = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var late = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        foreach (var id in new[] { early, late })
        {
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupB, id, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status);
        }
        // the old PASS on the one-operation booking, recorded before bindings were kept
        await StoreResultAsync(early, 1, Decisions.ReworkPass, fl.SupAId, fl.Clock.Now.UtcDateTime);
        // the next day a three-operation amendment of each booking is approved
        fl.Clock.Now = fl.Clock.Now.AddDays(1);
        var a1 = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(3), amends: early, reason: "three operations");
        var a2 = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(3), amends: late, reason: "three operations");
        foreach (var a in new[] { a1, a2 })
        {
            Assert.True(a.Status == HttpStatusCode.Created, a.ToString());
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, a.Id, 1, Decisions.Approve)).Status);
        }
        // and a PASS for the other booking recorded (before db/25) only after its amendment was in force
        fl.Clock.Now = fl.Clock.Now.AddMinutes(5);
        await StoreResultAsync(late, 1, Decisions.ReworkPass, fl.SupAId, fl.Clock.Now.UtcDateTime);

        // the old PASS is the booking as booked (version 1), never the amendment: the same PASS naming the amendment is no replay
        var named = await Outcome(fl.SupA, early, 1, Decisions.ReworkPass, a1.Id, 1);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_recorded"), (named.Status, named.Code));
        Assert.Equal(["PASS", "", ""], Args(named));
        Assert.Contains("against the booking as booked (version 1)", named.Body.GetProperty("title").GetString());
        // nor naming the booking itself (a result without a stored binding is never answered as recorded now)
        var asBooked = await Outcome(fl.SupA, early, 1, Decisions.ReworkPass, null);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_recorded"), (asBooked.Status, asBooked.Code));
        Assert.Equal(("ReworkPass", "booking", (Guid?)early, (int?)1), await ReviewedOutcomeAsync(fl.Pqm, D, early));

        // recorded after an amendment was in force: what was inspected cannot be established
        var unknown = await Outcome(fl.SupA, late, 1, Decisions.ReworkPass, a2.Id, 1);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_binding_unknown"), (unknown.Status, unknown.Code));
        Assert.Equal(["PASS", "1", BindingReasons.BeforeBinding], Args(unknown));   // R67 (Astra R66 L1): with its reason
        var other = await Outcome(fl.SupA, late, 1, Decisions.ReworkFail, null);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_binding_unknown"), (other.Status, other.Code));
        Assert.Equal(("ReworkPass", "unknown", (Guid?)null, (int?)null), await ReviewedOutcomeAsync(fl.Pqm, D, late));
        // nothing new was recorded
        Assert.Equal(2, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId IN (@a, @b) AND Decision IN (N'ReworkPass', N'ReworkFail')", ("@a", early), ("@b", late)));
    }

    /// <summary>
    /// Astra R65 M6: db/25's check said only that a result names a booking and a version. db/26's trigger refuses a binding outside the
    /// booking's own history (another booking's amendment; the booking itself at another version) and accepts the API's own writes.
    /// A row stored before db/26 (written here with the trigger lifted) is read as "Binding unknown", never trusted: no replay, and
    /// the review summary says "unknown".
    /// </summary>
    [Fact]
    public async Task R66_M6_a_binding_outside_the_bookings_own_history_is_refused_and_never_trusted()
    {
        var D = new DateOnly(2034, 11, 2);
        await using var fl = await FloorAsync(D, "R66B", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        RegisterPayload W(int q) => Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", q, fl.Model, Stages.Machining);
        var r = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        var stranger = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, W(1));
        foreach (var id in new[] { r, stranger })
        {
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupB, id, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status);
        }
        var foreign = await Submit(fl.SupB, "MC-LINE", D, "A", RegisterKinds.Rework, W(2), amends: stranger, reason: "the other booking's amendment");
        Assert.True(foreign.Status == HttpStatusCode.Created, foreign.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, foreign.Id, 1, Decisions.Approve)).Status);

        // the database refuses both shapes (50263) and records nothing
        var e1 = await Assert.ThrowsAsync<SqlException>(() => StoreResultAsync(r, 1, Decisions.ReworkPass, fl.SupAId, fl.Clock.Now.UtcDateTime, foreign.Id, 1));
        Assert.Equal(50263, e1.Number);
        var e2 = await Assert.ThrowsAsync<SqlException>(() => StoreResultAsync(r, 1, Decisions.ReworkPass, fl.SupAId, fl.Clock.Now.UtcDateTime, r, 2));
        Assert.Equal(50263, e2.Number);
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision IN (N'ReworkPass', N'ReworkFail')", ("@id", r)));

        // a row stored before db/26 that names the other booking's amendment is never trusted
        await StoreResultAsync(r, 1, Decisions.ReworkPass, fl.SupAId, fl.Clock.Now.UtcDateTime, foreign.Id, 1, bypassTrigger: true);
        var replay = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, null);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_binding_unknown"), (replay.Status, replay.Code));
        var named = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, foreign.Id, 1);
        Assert.Equal((HttpStatusCode.Conflict, "outcome_binding_unknown"), (named.Status, named.Code));
        Assert.Equal(("ReworkPass", "unknown", (Guid?)null, (int?)null), await ReviewedOutcomeAsync(fl.Pqm, D, r));

        // the API's own write on the other booking (bound to its approved amendment) passes the trigger
        var ok = await Outcome(fl.SupA, stranger, 1, Decisions.ReworkFail, foreign.Id, 1);
        Assert.True(ok.Status == HttpStatusCode.OK, ok.ToString());
        Assert.Equal(("ReworkFail", "amendment", (Guid?)foreign.Id, (int?)1), await ReviewedOutcomeAsync(fl.Pqm, D, stranger));
    }

    /// <summary>
    /// Astra R65 M5: the booking shown is named completely or not at all. A version without its amendment (R65 read it as the booking
    /// itself at the booking's own version) and the empty number are refused 400 "outcome_effective_version"; nothing is recorded.
    /// </summary>
    [Fact]
    public async Task R66_M5_an_amendment_version_without_its_amendment_is_refused()
    {
        var D = new DateOnly(2034, 11, 3);
        await using var fl = await FloorAsync(D, "R66C", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var r = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 1", 1, fl.Model, Stages.Machining));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupB, r, 1, Decisions.Verify)).Status);   // awaiting approval: in the review summary
        foreach (var (id, v) in new (Guid?, int?)[] { (null, 1), (null, 7), (Guid.Empty, 1), (Guid.Empty, null) })
        {
            var x = await Read(await fl.SupA.PostAsJsonAsync($"/api/register/submissions/{r}/decision", new DecideRequest(1, Decisions.ReworkPass, null, null, null, id, v)));
            Assert.Equal((HttpStatusCode.BadRequest, "outcome_effective_version"), (x.Status, x.Code));
        }
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision IN (N'ReworkPass', N'ReworkFail')", ("@id", r)));
        var pass = await Outcome(fl.SupA, r, 1, Decisions.ReworkPass, null);
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());
        Assert.Equal(("ReworkPass", "booking", (Guid?)r, (int?)1), await ReviewedOutcomeAsync(fl.Pqm, D, r));
        Assert.Equal("booking", await SummaryBindingAsync(fl.Pqm, D, r, "Verified"));
        var o = pass.Body.GetProperty("outcome");   // the answer carries the result it recorded, with its binding
        Assert.Equal(("ReworkPass", 1, fl.SupAId, "booking", r), (o.GetProperty("decision").GetString(), o.GetProperty("versionNo").GetInt32(), o.GetProperty("decidedBy").GetInt32(), o.GetProperty("binding").GetString(), o.GetProperty("boundId").GetGuid()));
    }

    /// <summary>Astra R65 L9: the production the plant sees for the day: the GDC production cell of the DPR export (the CR rate's
    /// denominator), after the shop-shifts are made final (GDC shift A closed, the other shifts and shop not worked).</summary>
    private async Task<double?> ExportedGdcProductionAsync(Floor fl, DateOnly d)
    {
        // two levels: the Section Incharge verifies, the HOD approves (amendments go straight to the HOD); a confirmed 0 for idle machines
        async Task Settle()
        {
            foreach (var (status, who, decision) in new[] { ("Submitted", fl.SupA, Decisions.Verify), ("Verified", fl.Pqm, Decisions.Approve) })
                foreach (var v in (await Get(who, $"/api/register/submissions?shopId={fl.Gdc}&from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}&shift=A&status={status}")).Body.EnumerateArray())
                {
                    var sub = v.GetProperty("submission");
                    if (sub.TryGetProperty("amendsSubmissionId", out var am) && am.ValueKind == JsonValueKind.String) continue;
                    var res = await Decide(who, sub.GetProperty("submissionId").GetGuid(), sub.GetProperty("currentVersion").GetInt32(), decision);
                    Assert.True(res.Status == HttpStatusCode.OK, res.ToString());
                }
        }
        await Settle();
        var h = await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={d:yyyy-MM-dd}&shiftCode=A");
        foreach (var m in h.Body.GetProperty("machines").EnumerateArray().Where(m => m.GetProperty("state").GetString() == MachineShiftState.CountMissing))
            await Punch(fl.OpG, "GDC-CAST", d, "A", RegisterKinds.Production, Prod(m.GetProperty("machineId").GetInt32(), 0));
        await Settle();
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, d, "A")).Status);
        var closed = await Close(fl.SupA, fl.Gdc, d, "A");
        Assert.True(closed.Status == HttpStatusCode.OK, closed.ToString());
        Assert.True(closed.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, closed.ToString());
        foreach (var (shop, sh) in new[] { (fl.Gdc, "B"), (fl.Gdc, "C"), (fl.Cnc, "A"), (fl.Cnc, "B"), (fl.Cnc, "C") })
            Assert.Equal(HttpStatusCode.OK, (await Post(fl.SupA, "/api/register/shifts/not-worked", new { shopId = shop, productionDate = d, shiftCode = sh, note = "Synthetic: one shift only." })).Status);
        var resp = await fl.Mgmt.GetAsync($"/api/register/export/dpr?month={d:yyyy-MM}");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains(d.ToString("yyyy-MM-dd"), string.Join(",", resp.Headers.GetValues("X-Register-Days")));
        var book = Xlsx.Read(new MemoryStream(await resp.Content.ReadAsByteArrayAsync()));
        return book.Sheet(DprSheets.Trends)[40 + d.Day - 1, 1] as double?;
    }

    /// <summary>
    /// Astra R65 M8: the calendar provider publishes the calendar and its freshness in one snapshot. A good read is current; a failed
    /// read hands back the older copy marked stale (never current) with LastLoadFailed, and a caller within the retry window gets that
    /// same stale snapshot (never an unmarked copy); the next good read is current again.
    /// </summary>
    [Fact]
    public async Task R66_M8_the_calendar_and_its_freshness_are_published_together()
    {
        var cs = new SqlConnectionStringBuilder(F.MasterCs);
        var good = cs.ConnectionString;
        cs.InitialCatalog = "R66_no_such_database"; cs.ConnectTimeout = 2;
        var bad = cs.ConnectionString;
        var which = good;
        var services = new ServiceCollection();
        services.AddDbContext<MasterDbContext>(o => o.UseSqlServer(which));
        await using var sp = services.BuildServiceProvider();
        var clock = new Clock(new DateTimeOffset(2034, 11, 4, 3, 0, 0, TimeSpan.Zero));
        var cfg = Microsoft.Extensions.Configuration.MemoryConfigurationBuilderExtensions.AddInMemoryCollection(new Microsoft.Extensions.Configuration.ConfigurationBuilder(), new Dictionary<string, string?> { ["Plant:TimeZoneId"] = "Asia/Kolkata" }).Build();
        var provider = new ShiftCalendarProvider(sp.GetRequiredService<IServiceScopeFactory>(), cfg, clock, NullLogger<ShiftCalendarProvider>.Instance);
        var day = new DateOnly(2034, 11, 4);

        var first = await provider.GetAsync();
        Assert.True(first.IsCurrentFor(day));
        Assert.False(provider.LastLoadFailed);

        which = bad;
        clock.Now = clock.Now.AddMinutes(6);
        var failed = await provider.GetAsync();
        Assert.True(failed.IsStale);
        Assert.False(failed.IsCurrentFor(day));
        Assert.True(provider.LastLoadFailed);
        clock.Now = clock.Now.AddSeconds(5);   // inside the 15-second retry window: the same snapshot, still marked
        var quick = await provider.GetAsync();
        Assert.Same(failed, quick);
        Assert.False(quick.IsCurrentFor(day));

        which = good;
        clock.Now = clock.Now.AddSeconds(20);
        var again = await provider.GetAsync();
        Assert.True(again.IsCurrentFor(day));
        Assert.False(provider.LastLoadFailed);
    }
}
