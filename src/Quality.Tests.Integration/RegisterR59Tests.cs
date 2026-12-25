using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R59 part 1: the rebook replay rule on a consistent original/replacement pair (also when a competing copy commits between the
/// two reads), the reviewer queue's earlier-page warning decided by commit (a watermark) rather than by a clock, the signer index
/// compared with its quoted values as written, a covering verifier up to the date the cover ends, and the screen's station and
/// roster rules at Save. Synthetic accounts and data only.
/// </summary>
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R59_P1_a_competing_copy_committed_between_the_two_reads_gets_the_same_receipt_and_a_changed_one_a_conflict()
    {
        var D = new DateOnly(2034, 1, 2);
        await using var fl = await FloorAsync(D, "R59A", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 2, "Cold Shot", model: fl.Model, die: fl.Die1);
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        async Task<Guid> Returned()
        {
            var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
            Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, id, 1, Decisions.Return, ReturnReasons.WrongDateShift)).Status);
            return id;
        }
        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: shift B has begun
        async Task<(Res Outer, Res Inner)> Race(Guid id, Guid newId, string? outerNote, string? innerNote)
        {
            Res? inner = null; var done = false;
            // the outer request has read the original (still returned) when the competing copy commits; then it reads the new number
            hook.RebookBetweenReads = async () => { if (done) return; done = true; inner = await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "B", p, newId, innerNote); };
            try { return (await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "B", p, newId, outerNote), inner!); }
            finally { hook.RebookBetweenReads = null; }
        }
        Task<int> Live(Guid id) => SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE Reason LIKE N'%' + @id + N'%' AND Status <> N'Voided'", ("@id", id.ToString()));

        // the same request: before R59 the outer copy judged the replacement against its stale read of the original ("number already used")
        var a = await Returned(); var na = Guid.NewGuid();
        var (outer, inner) = await Race(a, na, "moved", "moved");
        Assert.Equal((HttpStatusCode.OK, na), (inner.Status, inner.Id));
        Assert.True(outer.Status == HttpStatusCode.OK, outer.ToString());
        Assert.Equal(na, outer.Id);
        Assert.Equal(inner.Body.GetProperty("submission").GetProperty("createdAt").GetString(), outer.Body.GetProperty("submission").GetProperty("createdAt").GetString());   // the same stored receipt
        Assert.Equal(1, await Live(a));

        // a changed request under the same number gets the conflict with where the entry is; still exactly one live replacement
        var b = await Returned(); var nb = Guid.NewGuid();
        var (outer2, inner2) = await Race(b, nb, "moved to B (recount)", "moved");
        Assert.Equal(HttpStatusCode.OK, inner2.Status);
        Assert.Equal((HttpStatusCode.Conflict, "rebook_differs"), (outer2.Status, outer2.Code));
        Assert.Equal(1, await Live(b));
    }

    // R126: the read passes an open change only with snapshot reading on, so the test makes its database that way whatever the run uses
    [Fact]
    public Task R59_Q1_the_earlier_page_warning_is_decided_by_commit_not_by_the_clock() => WithSnapshotAsync(true, t => t.EarlierPageWarningAsync());
    private async Task EarlierPageWarningAsync()
    {
        var D = new DateOnly(2034, 1, 3);
        await using var fl = await FloorAsync(D, "R59B", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1);
        var ids = new List<Guid>();
        for (var i = 0; i < 4; i++) { fl.Clock.Now = fl.Clock.Now.AddSeconds(1); ids.Add(await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p)); }
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, ids[0], 1, Decisions.Return, ReturnReasons.WrongQuantity)).Status);
        // a booking committed at the very clock time of the read (the clock does not move again): it is on page one
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
        ids.Add(await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p));
        // a change of the returned booking is still being written (its transaction is open) when page one is read
        await using var open = new SqlConnection(F.MasterCs);
        await open.OpenAsync();
        await using var tx = (SqlTransaction)await open.BeginTransactionAsync();
        await using (var cmd = new SqlCommand("UPDATE qa.RegisterSubmissions SET Status = N'Submitted' WHERE SubmissionId = @id", open, tx))
        { cmd.Parameters.AddWithValue("@id", ids[0]); Assert.Equal(1, await cmd.ExecuteNonQueryAsync()); }
        var day = $"shopId={fl.Gdc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var first = (await Get(fl.SupB, $"/api/register/review/summary?{day}")).Body;
        var shown = first.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("entries").EnumerateArray()).Select(e => e.GetProperty("submissionId").GetGuid()).ToHashSet();
        Assert.Equal(ids.Skip(1).ToHashSet(), shown);   // the open change is not visible yet
        var wm = first.GetProperty("watermark").GetString()!;
        var readAt = first.GetProperty("readAt").GetString()!;
        await tx.CommitAsync();
        var cursor = Cursor((await Get(fl.SupB, $"/api/register/submissions/{ids[4]}")).Body);   // page one ended at the last booking
        // by commit: exactly the booking that became visible after page one, never the one page one showed at the same time
        var page2 = (await Get(fl.SupB, $"/api/register/review/summary?{day}&{cursor}&fromWatermark={wm}")).Body;
        Assert.Equal(1, page2.GetProperty("arrivedBehind").GetInt32());
        Assert.Equal([ids[0]], page2.GetProperty("behind").EnumerateArray().Select(e => e.GetProperty("submissionId").GetGuid()).ToList());
        // the R58 clock rule counted the booking shown on page one (written at the read time) and missed the late commit (one, but the wrong one)
        var byClock = (await Get(fl.SupB, $"/api/register/review/summary?{day}&{cursor}&since={Uri.EscapeDataString(readAt)}")).Body;
        Assert.Equal(1, byClock.GetProperty("arrivedBehind").GetInt32());
        var upTo = cursor.Replace("afterAt", "upToAt").Replace("afterId", "upToId");
        var behind = (await Get(fl.SupB, $"/api/register/submissions/behind?{day}&status=Submitted&order=oldest&changedFrom={wm}&{upTo}")).Body;
        Assert.Equal([ids[0]], behind.EnumerateArray().Select(e => e.GetProperty("submissionId").GetGuid()).ToList());
        var counts = (await Get(fl.SupB, $"/api/register/submissions/counts?{day}&status=Submitted&order=oldest&changedFrom={wm}&{upTo}")).Body;
        Assert.Equal(1, counts.EnumerateArray().Sum(c => c.GetProperty("count").GetInt32()));
        // a fresh first page has a later watermark: nothing is behind it
        var wm2 = (await Get(fl.SupB, $"/api/register/review/summary?{day}")).Body.GetProperty("watermark").GetString()!;
        Assert.True(long.Parse(wm2, System.Globalization.CultureInfo.InvariantCulture) > long.Parse(wm, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(0, (await Get(fl.SupB, $"/api/register/review/summary?{day}&{cursor}&fromWatermark={wm2}")).Body.GetProperty("arrivedBehind").GetInt32());
    }

    [Fact]
    public async Task R59_Q2_a_verifier_covering_the_night_shift_of_another_shop_sees_it_up_to_the_last_covered_day_in_list_count_and_summary()
    {
        var D = new DateOnly(2034, 1, 5);
        await using var fl = await FloorAsync(D, "R59C", levels: 2);
        var alt = await F.CreateUserAsync("Supervisor", "PRE");
        var altC = ClientFor(fl.App, await F.LoginAsync(alt.Username, alt.Password));
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1);
        var night = new List<Guid>();
        for (var d = 0; d < 3; d++)
        {
            var day = D.AddDays(d);
            fl.Clock.Now = new DateTimeOffset(day.ToDateTime(new TimeOnly(7, 0)), TimeSpan.Zero);
            Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", day, "A", fl.G1)).Status);
            await Punch(fl.OpG, "GDC-CAST", day, "A", RegisterKinds.Rejection, p);
            fl.Clock.Now = new DateTimeOffset(day.ToDateTime(new TimeOnly(15, 0)), TimeSpan.Zero);
            Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", day, "B", fl.G1)).Status);
            night.Add(await Punch(fl.OpG, "GDC-CAST", day, "B", RegisterKinds.Rejection, p));
        }
        // the cover is for shift B of the first two days only: it ends on D+1
        foreach (var d in new[] { D, D.AddDays(1) })
            Assert.Equal(HttpStatusCode.OK, (await Read(await fl.SupA.PostAsJsonAsync("/api/register/shifts/cover", new { shopId = fl.Gdc, productionDate = d, shiftCode = "B", userId = alt.Id }))).Status);
        var range = $"shopId={fl.Gdc}&from={D:yyyy-MM-dd}&to={D.AddDays(2):yyyy-MM-dd}";
        var list = (await Get(altC, $"/api/register/submissions?{range}&status=Submitted&order=oldest&limit=1000")).Body.EnumerateArray().Select(IdOf).ToList();
        var counts = (await Get(altC, $"/api/register/submissions/counts?{range}&status=Submitted")).Body.EnumerateArray().ToList();
        var sum = (await Get(altC, $"/api/register/review/summary?{range}")).Body;
        var summed = sum.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("entries").EnumerateArray()).Select(e => e.GetProperty("submissionId").GetGuid()).ToList();
        Assert.Equal(night.Take(2).ToList(), list);
        Assert.Equal(2, counts.Sum(c => c.GetProperty("count").GetInt32()));
        Assert.All(counts, c => Assert.Equal("B", c.GetProperty("shiftCode").GetString()));
        Assert.Equal(new[] { D.ToString("yyyy-MM-dd"), D.AddDays(1).ToString("yyyy-MM-dd") }, counts.Select(c => c.GetProperty("productionDate").GetString()).Order().ToArray());
        Assert.Equal((2, 2), (sum.GetProperty("entries").GetInt32(), sum.GetProperty("total").GetInt32()));
        Assert.Equal(night.Take(2).Order().ToList(), summed.Order().ToList());
        // the day after the cover ended: the covering verifier cannot decide it; the shop's own verifier can
        Assert.Equal("not_found", (await Decide(altC, night[2], 1, Decisions.Verify)).Code);
        Assert.Equal(HttpStatusCode.OK, (await Decide(altC, night[1], 1, Decisions.Verify)).Status);
    }

    [Fact]
    public async Task R59_E1_a_correction_meets_the_screens_station_and_shop_rule_and_a_retired_die_must_be_replaced()
    {
        var D = new DateOnly(2034, 1, 8);
        await using var fl = await FloorAsync(D, "R59D", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, id, 1, Decisions.Return, ReturnReasons.WrongQuantity)).Status);
        async Task<Res> Correct(RegisterPayload x) => await Read(await fl.OpG.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(1, x, "recount")));
        // the shop is taken away while the correction is open on the tablet (the station stays assigned): refused, as the screen does
        await SqlFixture.Scalar<int>(F.MasterCs, "DELETE qa.UserShops WHERE UserId = @u AND ShopId = @s; SELECT 1", ("@u", fl.OpGId), ("@s", fl.Gdc));
        var refused = await Correct(p with { Quantity = 2 });
        Assert.Equal((HttpStatusCode.Forbidden, "station_not_assigned"), (refused.Status, refused.Code));
        await SqlFixture.Scalar<int>(F.MasterCs, "INSERT qa.UserShops (UserId, ShopId) VALUES (@u, @s); SELECT 1", ("@u", fl.OpGId), ("@s", fl.Gdc));
        // the die is retired meanwhile: kept on the entry as history, but a correction must name a die in service
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/dies/{fl.Die1}/active", new { isActive = false })).StatusCode);
        var retired = await Correct(p with { Quantity = 2 });
        Assert.Equal("invalid_entry", retired.Code);
        Assert.Contains("retired", retired.Body.GetProperty("title").GetString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(fl.Die1, (await Get(fl.OpG, $"/api/register/submissions/{id}")).Body.GetProperty("submission").GetProperty("versions")[0].GetProperty("payload").GetProperty("dieId").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await Correct(p with { Quantity = 2, DieId = fl.Die2 })).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/dies/{fl.Die1}/active", new { isActive = true })).StatusCode);
    }

    [Fact]
    public async Task R59_E2_a_backdated_rebook_across_a_machine_move_is_checked_against_that_days_station()
    {
        var D = new DateOnly(2034, 1, 12);
        await using var fl = await FloorAsync(D, "R59E", levels: 2);
        try
        {
            fl.Clock.Now = new DateTimeOffset(D.ToDateTime(new TimeOnly(2, 0)), TimeSpan.Zero);   // the synthetic machine exists from D
            Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync("/api/register/admin/stations/GDC-CAST/machines", new[] { fl.G1 })).StatusCode);
            fl.Clock.Now = new DateTimeOffset(D.AddDays(1).ToDateTime(new TimeOnly(7, 0)), TimeSpan.Zero);
            Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D.AddDays(1), "A", fl.G1)).Status);
            var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1);
            var id = await Punch(fl.OpG, "GDC-CAST", D.AddDays(1), "A", RegisterKinds.Rejection, p);
            Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, id, 1, Decisions.Return, ReturnReasons.WrongDateShift)).Status);
            // the machine moves to heat treatment from D+3
            var M = D.AddDays(3);
            fl.Clock.Now = new DateTimeOffset(M.ToDateTime(new TimeOnly(1, 0)), TimeSpan.Zero);
            Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync("/api/register/admin/stations/GDC-CAST/machines", Array.Empty<int>())).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync("/api/register/admin/stations/GDC-HT/machines", new[] { fl.G1 })).StatusCode);
            fl.Clock.Now = new DateTimeOffset(M.ToDateTime(new TimeOnly(15, 0)), TimeSpan.Zero);
            async Task<int[]> Machines(DateOnly d, string shift) =>
                (await Get(fl.OpG, $"/api/register/stations/GDC-CAST/machines?date={d:yyyy-MM-dd}&shift={shift}")).Body.EnumerateArray().Select(m => m.GetProperty("id").GetInt32()).ToArray();
            // the screen's list and the Save agree: from D+3 the machine is not at the casting cell; on D+2 it was
            Assert.DoesNotContain(fl.G1, await Machines(M, "B"));
            Assert.Contains(fl.G1, await Machines(M.AddDays(-1), "B"));
            var today = await Rebook(fl.OpG, id, 1, "GDC-CAST", M, "B", p);
            Assert.Equal(HttpStatusCode.BadRequest, today.Status);
            Assert.StartsWith("machine_", today.Code);
            var back = await Rebook(fl.OpG, id, 1, "GDC-CAST", M.AddDays(-1), "B", p);   // backdated to the day before the move
            Assert.True(back.Status == HttpStatusCode.OK, back.ToString());
        }
        finally
        {
            foreach (var s in new[] { "GDC-CAST", "GDC-HT" }) await fl.Admin.PutAsJsonAsync($"/api/register/admin/stations/{s}/machines", Array.Empty<int>());
            await ForgetStationMapAsync();
        }
    }

    /// <summary>R59: the signer index's filter is compared with its quoted values as written; a literal with a space inside it and a
    /// descending key are reported by readiness, rebuilt by db/20, and db/20's final message applies the same checks. Fresh
    /// install, rerun (the index is kept) and repair of a drifted database.</summary>
    [Fact]
    public async Task R59_S1_the_signer_index_check_keeps_quoted_values_and_migration_readiness_and_message_agree()
    {
        if (SqlFixture.Server is null) return;
        var name = F.Prefix + "_Signer59";
        await using (var c = new SqlConnection(SqlFixture.Server)) { await c.OpenAsync(); await SqlFixture.Exec(c, $"CREATE DATABASE [{name}]"); }
        var cs = new SqlConnectionStringBuilder(SqlFixture.Server) { InitialCatalog = name }.ConnectionString;
        var readiness = (string)typeof(Quality.Api.Controllers.HealthController).GetField("RegisterGrantsSql", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        async Task<List<string>> Missing(string? asUser = null)
        {
            var list = new List<string>();
            await using var c = new SqlConnection(cs); await c.OpenAsync();
            await using var cmd = new SqlCommand(asUser is null ? readiness : $"EXECUTE AS USER = N'{asUser}'; {readiness}; REVERT;", c);
            await using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync()) if (rd.GetString(0).Contains("(db/2", StringComparison.Ordinal)) list.Add(rd.GetString(0));
            return list;
        }
        const string signer = "qa.RegisterDecisions UX_RegisterDecisions_Signer (db/20)";
        Task<int> IndexId() => SqlFixture.Scalar<int>(cs, "SELECT index_id FROM sys.indexes WHERE name = N'UX_RegisterDecisions_Signer'");
        // a kept index keeps a fill factor set on it; a rebuilt one would come back with the default
        Task<int> Built() => SqlFixture.Scalar<int>(cs, "SELECT CAST(fill_factor AS int) FROM sys.indexes WHERE name = N'UX_RegisterDecisions_Signer'");
        static bool Completed(List<string> m) => m.Any(x => x.Contains("completed. Run 15", StringComparison.Ordinal)) && !m.Any(x => x.Contains("did NOT complete", StringComparison.Ordinal));
        try
        {
            await SqlFixture.RunScripts(cs, "01_master_schema", "03_seed_reference", "04_seed_phenomena", "08_upgrade_master_review_fixes", "11_upgrade_master_shifts_corrections",
                "13_upgrade_master_production_counts", "16_upgrade_master_login_known_clients", "17_upgrade_master_phenomenon_report_class", "18_upgrade_master_analysis_datasets",
                "19_upgrade_master_shopfloor_register");
            // fresh install: db/20 and db/22 report completion; readiness finds nothing missing
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "20_upgrade_master_register_verification")));
            // R59 revised: db/22 also widens the decision kinds (the Section Incharge's rework result)
            const string oneOutcome = "qa.RegisterDecisions UX_RegisterDecisions_OneOutcome (db/23)";
            const string route = "qa.RegisterVersions Route CK_RegisterVersions_Route (db/24)";   // R61
            const string effective = "qa.RegisterDecisions EffectiveSubmissionId EffectiveVersion CK_RegisterDecisions_Effective (db/25)";   // R65
            const string binding = "qa.TR_RegisterDecisions_EffectiveBinding (db/27)";   // R66; R67: db/27's text
            const string listing = "qa.RegisterUnresolvedBindings missing or not readable (db/27)";   // R124: and its listing
            const string amends = "qa.RegisterSubmissions IX_RegisterSubmissions_Amends (db/29)";   // R124: and the index that keeps decisions from locking the whole register
            Assert.Equal(["qa.RegisterSubmissions RowVerNum (db/22)", route, effective, binding, listing, "qa.RegisterDecisions CK_RegisterDecisions_Decision ReworkPass/ReworkFail (db/22)", oneOutcome, amends], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "22_upgrade_master_register_r59")));
            // R60 (Astra R59-revised H1): readiness also names the one-outcome index until db/23 has run
            Assert.Equal([route, effective, binding, listing, oneOutcome, amends], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "23_upgrade_master_register_r60")));
            // R61 (Astra R60 H4): and the recorded route until db/24 has run
            Assert.Equal([route, effective, binding, listing, amends], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "24_upgrade_master_register_r61")));
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "24_upgrade_master_register_r61")));   // safe to run again
            // R65 (Astra R64 H4): and the rework result's binding until db/25 has run
            Assert.Equal([effective, binding, listing, amends], await Missing());
            // R66 (Astra R65 M6): db/26 needs db/25 first (50260, nothing changed)
            Assert.Equal(50260, (await Assert.ThrowsAsync<SqlException>(() => SqlFixture.RunScriptMessages(cs, "26_upgrade_master_register_r66"))).Number);
            // R67 (Astra R66 M2): and so does db/27 (50270, nothing changed)
            Assert.Equal(50270, (await Assert.ThrowsAsync<SqlException>(() => SqlFixture.RunScriptMessages(cs, "27_upgrade_master_register_r67"))).Number);
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "25_upgrade_master_register_r65")));
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "25_upgrade_master_register_r65")));   // safe to run again
            // R66 (Astra R65 M6): and the binding trigger until db/26 has run
            Assert.Equal([binding, listing, amends], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "26_upgrade_master_register_r66")));
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "26_upgrade_master_register_r66")));   // safe to run again
            // R67 (Astra R66 M2): db/26's trigger (walk cut at 50 links) is reported until db/27 replaces it
            Assert.Equal([binding, listing, amends], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "27_upgrade_master_register_r67")));
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "27_upgrade_master_register_r67")));   // safe to run again
            Assert.Equal([amends], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "29_upgrade_master_register_r124")));
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "29_upgrade_master_register_r124")));   // safe to run again
            Assert.Empty(await Missing());
            // and db/26 run again afterwards puts its own text back: reported until db/27 runs again
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "26_upgrade_master_register_r66")));
            Assert.Equal([binding], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "27_upgrade_master_register_r67")));
            Assert.Empty(await Missing());
            // a binding trigger switched off, or of another text, is reported until db/27 puts it back
            await SqlFixture.Scalar<int>(cs, "DISABLE TRIGGER qa.TR_RegisterDecisions_EffectiveBinding ON qa.RegisterDecisions; SELECT 1");
            Assert.Equal([binding], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "27_upgrade_master_register_r67")));
            Assert.Empty(await Missing());
            await using (var alter = new SqlConnection(cs))
            {
                await alter.OpenAsync();
                await SqlFixture.Exec(alter, "ALTER TRIGGER qa.TR_RegisterDecisions_EffectiveBinding ON qa.RegisterDecisions AFTER INSERT, UPDATE AS BEGIN SET NOCOUNT ON; END");
            }
            Assert.Equal([binding], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "27_upgrade_master_register_r67")));
            Assert.Empty(await Missing());
            // R65 (Astra R64): the route column by the shape db/24 checks (nvarchar(20) NULL): a wider column with the right rule is
            // reported (R64 readiness checked only that the column existed), and db/24 refuses to mark it done (50242)
            await SqlFixture.Scalar<int>(cs, "ALTER TABLE qa.RegisterVersions DROP CONSTRAINT CK_RegisterVersions_Route; ALTER TABLE qa.RegisterVersions ALTER COLUMN Route nvarchar(40) NULL; " +
                "ALTER TABLE qa.RegisterVersions WITH CHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK (Route IS NULL OR (Route COLLATE Latin1_General_BIN2 = N'HodResolution' AND DATALENGTH(Route) = 26)); SELECT 1");
            Assert.Equal([route], await Missing());
            Assert.Equal(50242, (await Assert.ThrowsAsync<SqlException>(() => SqlFixture.RunScriptMessages(cs, "24_upgrade_master_register_r61"))).Number);
            await SqlFixture.Scalar<int>(cs, "ALTER TABLE qa.RegisterVersions DROP CONSTRAINT CK_RegisterVersions_Route; ALTER TABLE qa.RegisterVersions ALTER COLUMN Route nvarchar(20) NULL; SELECT 1");
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "24_upgrade_master_register_r61")));
            Assert.Empty(await Missing());
            // and the reserved group table by its columns and primary key: a missing key is reported until db/24 adds it again
            const string reserved = "qa.RegisterReservedGroupIds GroupId ReservedAt PK_RegisterReservedGroupIds (db/24)";
            await SqlFixture.Scalar<int>(cs, "ALTER TABLE qa.RegisterReservedGroupIds DROP CONSTRAINT PK_RegisterReservedGroupIds; SELECT 1");
            Assert.Equal([reserved], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "24_upgrade_master_register_r61")));
            Assert.Empty(await Missing());
            // R62 (Astra R61 M5): a route check of another rule, switched on and trusted, is reported until db/24 replaces it
            await SqlFixture.Scalar<int>(cs, "ALTER TABLE qa.RegisterVersions DROP CONSTRAINT CK_RegisterVersions_Route; ALTER TABLE qa.RegisterVersions WITH CHECK ADD CONSTRAINT CK_RegisterVersions_Route CHECK (Route IS NULL OR Route = N'Other'); SELECT 1");
            Assert.Equal([route], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "24_upgrade_master_register_r61")));
            Assert.Empty(await Missing());
            // the API login reads the rule only with VIEW DEFINITION on qa.RegisterVersions (db/15, R62): without it the rule reads as NULL
            // and even a correct check is reported, so readiness tells the plant to rerun db/15
            await SqlFixture.Scalar<int>(cs, "CREATE USER syn_r62_reader WITHOUT LOGIN; GRANT SELECT, INSERT ON qa.RegisterVersions TO syn_r62_reader; GRANT VIEW DEFINITION ON qa.RegisterDecisions TO syn_r62_reader; SELECT 1");
            Assert.Contains(route, await Missing("syn_r62_reader"));
            await SqlFixture.Scalar<int>(cs, "GRANT VIEW DEFINITION ON qa.RegisterVersions TO syn_r62_reader; SELECT 1");
            Assert.DoesNotContain(route, await Missing("syn_r62_reader"));
            // rerun: the correct index is kept, not rebuilt
            await SqlFixture.Scalar<int>(cs, "ALTER INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions REBUILD WITH (FILLFACTOR = 90); SELECT 1");
            var before = (await IndexId(), await Built());
            Assert.Equal(90, before.Item2);
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "20_upgrade_master_register_verification")));
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "22_upgrade_master_register_r59")));
            Assert.Equal(before, (await IndexId(), await Built()));
            Assert.Empty(await Missing());
            // drift: a literal with a space inside it (it passed R58's check, which removed every space) and a descending key
            foreach (var wrong in new[]
            {
                "CREATE UNIQUE INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions (SubmissionId, VersionNo, DecidedBy) WHERE Decision IN (N'Ver ify', N'Approve')",
                "CREATE UNIQUE INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions (SubmissionId, VersionNo, DecidedBy) WHERE Decision IN (N'Verify', N'App rove')",
                "CREATE UNIQUE INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions (SubmissionId, VersionNo DESC, DecidedBy) WHERE Decision IN (N'Verify', N'Approve')",
            })
            {
                await SqlFixture.Scalar<int>(cs, "DROP INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions; " + wrong + "; SELECT 1");
                Assert.Equal([signer], await Missing());
                Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "20_upgrade_master_register_verification")));
                Assert.Empty(await Missing());
                Assert.Equal("([Decision] IN (N'Verify', N'Approve'))", await SqlFixture.Scalar<string>(cs, "SELECT filter_definition FROM sys.indexes WHERE name = N'UX_RegisterDecisions_Signer'"));
            }
            // the other unique index by keys too: a descending key is reported
            await SqlFixture.Scalar<int>(cs, "DROP INDEX UX_RegisterDecisions_VersionDecision ON qa.RegisterDecisions; CREATE UNIQUE INDEX UX_RegisterDecisions_VersionDecision ON qa.RegisterDecisions (SubmissionId, VersionNo DESC, Decision); SELECT 1");
            Assert.Equal(["qa.RegisterDecisions UX_RegisterDecisions_VersionDecision (db/20)"], await Missing());
            Assert.True(Completed(await SqlFixture.RunScriptMessages(cs, "20_upgrade_master_register_verification")));
            Assert.Empty(await Missing());
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var c = new SqlConnection(SqlFixture.Server);
            await c.OpenAsync();
            await SqlFixture.Exec(c, $"IF DB_ID('{name}') IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END");
        }
    }
}
