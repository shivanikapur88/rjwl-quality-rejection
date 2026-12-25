using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R57 (Astra's review of R56): a rebook number bound to its request (H1), a maker's returned bookings across shifts (H3), pages
/// that start after the last entry shown (M1, M2), the morning figures as one snapshot (M3), the handover's queues (M4), db/20's
/// signer preflight, enabled trigger and one-signer index (M5), and a maximum-length rebook note (M6). Synthetic data only.
/// </summary>
public sealed partial class RegisterTests
{
    private static string Cursor(JsonElement view)
    {
        var s = view.GetProperty("submission");
        return $"afterAt={Uri.EscapeDataString(s.GetProperty("createdAt").GetString()!)}&afterId={s.GetProperty("submissionId").GetGuid()}";
    }

    [Fact]
    public async Task R57_H1_a_rebook_retry_with_another_destination_is_refused_with_where_the_entry_is_and_the_same_retry_gets_the_stored_entry()
    {
        var D = new DateOnly(2033, 4, 1);
        await using var fl = await FloorAsync(D, "R57A", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 2, "Cold Shot", model: fl.Model, die: fl.Die1);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, id, 1, Decisions.Return, ReturnReasons.WrongDateShift)).Status);

        // M6: a note over the column's 500 characters is refused before anything is written; 500 exactly is kept, once
        fl.Clock.Now = fl.Clock.Now.AddDays(2);   // R128: every shift this test books again to has begun
        Assert.Equal("note_too_long", (await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "B", p, note: new string('n', 501))).Code);
        var note = new string('n', 500);
        // the first request (2nd, shift B) is stored, but its answer is lost
        var newId = Guid.NewGuid();
        var first = await Rebook(fl.OpG, id, 1, "GDC-CAST", D.AddDays(1), "B", p, newId, note);
        Assert.True(first.Status == HttpStatusCode.OK, first.ToString());
        Assert.Equal(note, first.Body.GetProperty("submission").GetProperty("versions")[0].GetProperty("note").GetString());
        var voidNote = (await Get(fl.OpG, $"/api/register/submissions/{id}")).Body.GetProperty("submission").GetProperty("decisions").EnumerateArray().Last().GetProperty("note").GetString();
        Assert.Equal("Rebooked at GDC-CAST · 2033-04-02 · shift B.", voidNote);   // the place only: the note is not stored twice

        // H1: the maker retries with the same number but another day and shift: refused, with where the entry really is
        var changed = await Rebook(fl.OpG, id, 1, "GDC-CAST", D.AddDays(2), "A", p, newId, note);
        Assert.Equal((HttpStatusCode.Conflict, "rebook_differs"), (changed.Status, changed.Code));
        Assert.Equal(["GDC-CAST", "2033-04-02", "B", newId.ToString()], changed.Body.GetProperty("args").EnumerateArray().Select(a => a.GetString()));
        // other values under the same number are refused the same way
        Assert.Equal("rebook_differs", (await Rebook(fl.OpG, id, 1, "GDC-CAST", D.AddDays(1), "B", p with { Quantity = 3 }, newId, note)).Code);
        // the identical retry gets the stored entry
        var same = await Rebook(fl.OpG, id, 1, "GDC-CAST", D.AddDays(1), "B", p, newId, note);
        Assert.Equal((HttpStatusCode.OK, newId), (same.Status, same.Id));
        // a second rebook under another number is told where the entry already went
        var second = await Rebook(fl.OpG, id, 1, "GDC-CAST", D.AddDays(2), "A", p);
        Assert.Equal((HttpStatusCode.Conflict, "already_rebooked"), (second.Status, second.Code));
        Assert.Equal(newId.ToString(), second.Body.GetProperty("args")[3].GetString());
        // nothing else was written: one replacement, in the place of the first request
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE Reason LIKE N'%' + @id + N'%'", ("@id", id.ToString())));
        var stored = (await Get(fl.OpG, $"/api/register/submissions/{newId}")).Body.GetProperty("submission");
        Assert.Equal(("2033-04-02", "B"), (stored.GetProperty("productionDate").GetString(), stored.GetProperty("shiftCode").GetString()));
    }

    [Fact]
    public async Task R57_H3_a_booking_returned_after_handover_is_listed_for_its_maker_across_shifts_and_corrected_without_reopening_that_shift()
    {
        var D = new DateOnly(2033, 4, 3);
        await using var fl = await FloorAsync(D, "R57B", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1);
        var monday = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
        Assert.Equal(HttpStatusCode.OK, (await Read(await fl.OpG.PostAsync("/api/register/shift/end", null))).Status);
        // the next day, shift B: the verifier returns Monday's booking
        fl.Clock.Now = fl.Clock.Now.AddDays(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D.AddDays(1), "B", fl.G1)).Status);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, monday, 1, Decisions.Return, ReturnReasons.WrongQuantity, "it was 2")).Status);

        // the shift screen's own list (today's shift) does not hold it
        var today = (await Get(fl.OpG, $"/api/register/submissions?from={D.AddDays(1):yyyy-MM-dd}&to={D.AddDays(1):yyyy-MM-dd}&shift=B&limit=1000")).Body.EnumerateArray();
        Assert.DoesNotContain(today, x => x.GetProperty("submission").GetProperty("submissionId").GetGuid() == monday);
        // "Returned to me": every returned booking of this maker, any day or shift, oldest first (the screen's list)
        var mine = (await Get(fl.OpG, "/api/register/submissions?status=Returned&order=oldest&limit=200")).Body.EnumerateArray().ToList();
        Assert.Contains(mine, x => x.GetProperty("submission").GetProperty("submissionId").GetGuid() == monday);
        Assert.All(mine, x => Assert.Equal(fl.OpGId, x.GetProperty("submission").GetProperty("createdBy").GetInt32()));
        // another maker's returned bookings never appear in it
        Assert.Empty((await Get(fl.OpM, "/api/register/submissions?status=Returned&order=oldest&limit=200")).Body.EnumerateArray()
            .Where(x => x.GetProperty("submission").GetProperty("submissionId").GetGuid() == monday));

        // corrected from today's screen, while Monday's stint is over: no restart of Monday's shift is needed
        var fix = await Read(await fl.OpG.PostAsJsonAsync($"/api/register/submissions/{monday}/versions", new CorrectRequest(1, p with { Quantity = 2 }, "recounted")));
        Assert.True(fix.Status == HttpStatusCode.OK, fix.ToString());
        var s = fix.Body.GetProperty("submission");
        Assert.Equal((SubmissionStatus.Submitted, 2, "2033-04-03", "A"), (s.GetProperty("status").GetString(), s.GetProperty("currentVersion").GetInt32(), s.GetProperty("productionDate").GetString(), s.GetProperty("shiftCode").GetString()));
        // and it can also be booked again at the right day from today's screen
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, monday, 2, Decisions.Return, ReturnReasons.WrongDateShift)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Rebook(fl.OpG, monday, 2, "GDC-CAST", D.AddDays(1), "A", p with { Quantity = 2 })).Status);
    }

    [Fact]
    public async Task R57_M1_a_page_after_the_last_entry_shown_does_not_skip_an_entry_when_one_on_the_page_before_is_decided()
    {
        // R80 (the owner's R79 review, 3): a day of its own. The list it pages is every station's Submitted bookings of the day, and
        // R57_H3 books again onto 2033-04-04 (its day + 1) at the same station: run after it, page 1 began with that booking
        var D = new DateOnly(2033, 4, 14);
        await using var fl = await FloorAsync(D, "R57C", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
            ids.Add(await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1)));
        }
        var q = $"from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&status=Submitted&order=oldest&limit=2&amendments=false";
        var page1 = (await Get(fl.SupA, $"/api/register/submissions?{q}")).Body.EnumerateArray().ToList();
        Assert.Equal(ids[..2], page1.Select(x => x.GetProperty("submission").GetProperty("submissionId").GetGuid()));
        // another reviewer clears the first entry of page 1
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupB, ids[0], 1, Decisions.Verify)).Status);
        // by count, page 2 would now start at the 4th entry and the 3rd (still waiting) would be skipped
        var bySkip = (await Get(fl.SupA, $"/api/register/submissions?{q}&skip=2")).Body.EnumerateArray().Select(x => x.GetProperty("submission").GetProperty("submissionId").GetGuid()).ToList();
        Assert.DoesNotContain(ids[2], bySkip);
        // after the last entry shown, it is not
        var page2 = (await Get(fl.SupA, $"/api/register/submissions?{q}&{Cursor(page1[^1])}")).Body.EnumerateArray().Select(x => x.GetProperty("submission").GetProperty("submissionId").GetGuid()).ToList();
        Assert.Equal(ids[2..4], page2);
        // the count after a cursor is what is left
        var left = (await Get(fl.SupA, $"/api/register/submissions/counts?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&status=Submitted&amendments=false")).Body.EnumerateArray().Sum(c => c.GetProperty("count").GetInt32());
        Assert.Equal(4, left);
    }

    [Fact]
    public async Task R57_M2_booking_2001_of_one_day_is_reached_on_the_next_page_of_the_summary_while_the_older_2000_still_wait()
    {
        var D = new DateOnly(2033, 4, 5);
        await using var fl = await FloorAsync(D, "R57D", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var template = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
        Assert.Equal(1999, await SqlFixture.Scalar<int>(F.MasterCs, """
            DECLARE @ids TABLE (Id uniqueidentifier NOT NULL, N int NOT NULL);
            INSERT @ids SELECT TOP (1999) NEWID(), ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) FROM sys.all_objects a CROSS JOIN sys.all_objects b;
            INSERT qa.RegisterSubmissions (SubmissionId, Kind, StationCode, ShopId, ProductionDate, ShiftCode, CreatedBy, CreatedAt, Status, CurrentVersion)
                SELECT i.Id, s.Kind, s.StationCode, s.ShopId, s.ProductionDate, s.ShiftCode, s.CreatedBy, DATEADD(second, -i.N, s.CreatedAt), N'Submitted', 1
                FROM @ids i CROSS JOIN qa.RegisterSubmissions s WHERE s.SubmissionId = @t;
            INSERT qa.RegisterVersions (SubmissionId, VersionNo, Payload, SubmittedBy, SubmittedAt, Note)
                SELECT i.Id, 1, v.Payload, v.SubmittedBy, DATEADD(second, -i.N, v.SubmittedAt), NULL FROM @ids i CROSS JOIN qa.RegisterVersions v WHERE v.SubmissionId = @t;
            SELECT COUNT(*) FROM @ids;
            """, ("@t", template)));
        fl.Clock.Now = fl.Clock.Now.AddMinutes(5);
        var last = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Rim Non Filling", model: fl.Model, die: fl.Die1));

        var day = $"from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var p1 = (await Get(fl.SupA, $"/api/register/review/summary?{day}")).Body;
        Assert.Equal((2000, true, 2001, 0), (p1.GetProperty("entries").GetInt32(), p1.GetProperty("truncated").GetBoolean(), p1.GetProperty("total").GetInt32(), p1.GetProperty("before").GetInt32()));
        Assert.DoesNotContain(p1.GetProperty("groups").EnumerateArray(), g => g.GetProperty("defect").GetString() == "Rim Non Filling");
        var next = $"afterAt={Uri.EscapeDataString(p1.GetProperty("nextAt").GetString()!)}&afterId={p1.GetProperty("nextId").GetGuid()}";
        var p2 = (await Get(fl.SupA, $"/api/register/review/summary?{day}&{next}")).Body;
        Assert.Equal((1, false, 2001, 2000), (p2.GetProperty("entries").GetInt32(), p2.GetProperty("truncated").GetBoolean(), p2.GetProperty("total").GetInt32(), p2.GetProperty("before").GetInt32()));
        var g2 = Assert.Single(p2.GetProperty("groups").EnumerateArray());
        Assert.Equal(("Rim Non Filling", last), (g2.GetProperty("defect").GetString(), g2.GetProperty("entries")[0].GetProperty("submissionId").GetGuid()));
        // the shift is chosen in SQL too: shift B of that day holds none of them
        var b = (await Get(fl.SupA, $"/api/register/review/summary?{day}&shift=B")).Body;
        Assert.Equal((0, 0), (b.GetProperty("entries").GetInt32(), b.GetProperty("total").GetInt32()));
    }

    [Fact]
    public async Task R57_M3_an_approval_between_the_reads_of_the_morning_report_is_never_missing_from_both_figures()
    {
        var D = new DateOnly(2033, 4, 6);
        await using var fl = await FloorAsync(D, "R57E", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, id, 1, Decisions.Verify)).Status);
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        // the HOD approves after the report read the posted facts and before it read the waiting entries
        hook.MorningBetweenReads = async attempt => { if (attempt == 1) Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status); };
        Res r;
        try { r = await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}"); }
        finally { hook.MorningBetweenReads = null; }
        var f = Figures(r);
        Assert.Equal((1, 0), (f.GetProperty("rejectedApproved").GetInt32(), f.GetProperty("rejectedAwaitingSignOff").GetInt32()));
        Assert.Equal(2, r.Body.GetProperty("reads").GetInt32());   // the first read was discarded
        // with nothing changing meanwhile, one read
        Assert.Equal(1, (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("reads").GetInt32());
    }

    [Fact]
    public async Task R57_M4_with_two_levels_the_handover_lists_a_pending_amendment_as_awaiting_the_HOD_not_the_verifier()
    {
        var D = new DateOnly(2033, 4, 7);
        await using var fl = await FloorAsync(D, "R57F", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1);
        var posted = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, posted, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, posted, 1, Decisions.Approve)).Status);
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Rejection, p with { Quantity = 2 }, amends: posted, reason: "recount")).Status);

        var h = (await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={D:yyyy-MM-dd}&shiftCode=A")).Body;
        var ex = h.GetProperty("exceptions").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.DoesNotContain(ex, e => e.Contains("pending for verification"));
        Assert.Contains("1 adjustment awaiting the HOD's approval", ex);
        Assert.Equal((0, 1), (h.GetProperty("awaitingVerification").GetInt32(), h.GetProperty("adjustmentsAwaitingApproval").GetInt32()));
        // the morning screen says the same
        var f = Figures(await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}"));
        Assert.Equal((0, 1), (f.GetProperty("awaitingVerification").GetInt32(), f.GetProperty("adjustmentsAwaitingApproval").GetInt32()));
        // an ordinary booking still waits for the verifier
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
        h = (await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={D:yyyy-MM-dd}&shiftCode=A")).Body;
        Assert.Contains("1 pending for verification", h.GetProperty("exceptions").EnumerateArray().Select(e => e.GetString()));
    }

    /// <summary>M5: on a scratch database, db/20 stops (50024, naming the entry) when a stored decision already breaks the signer
    /// rule; once put right it applies; a disabled trigger is switched on again by a rerun; the one-signer rule is a unique index
    /// that holds even with the trigger off; and readiness names a disabled trigger or a missing index.</summary>
    [Fact]
    public async Task R57_M5_db20_stops_on_stored_signer_conflicts_and_the_trigger_and_signer_index_are_checked_by_readiness()
    {
        if (SqlFixture.Server is null) return;
        var name = F.Prefix + "_Signers";
        await using (var c = new SqlConnection(SqlFixture.Server)) { await c.OpenAsync(); await SqlFixture.Exec(c, $"CREATE DATABASE [{name}]"); }
        var cs = new SqlConnectionStringBuilder(SqlFixture.Server) { InitialCatalog = name }.ConnectionString;
        var readiness = (string)typeof(Quality.Api.Controllers.HealthController).GetField("RegisterGrantsSql", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        async Task<List<string>> Missing20()
        {
            var list = new List<string>();
            await using var c = new SqlConnection(cs); await c.OpenAsync();
            await using var cmd = new SqlCommand(readiness, c);
            await using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync()) if (rd.GetString(0).Contains("db/20", StringComparison.Ordinal)) list.Add(rd.GetString(0));
            return list;
        }
        try
        {
            await SqlFixture.RunScripts(cs, "01_master_schema", "03_seed_reference", "04_seed_phenomena", "08_upgrade_master_review_fixes", "11_upgrade_master_shifts_corrections",
                "13_upgrade_master_production_counts", "16_upgrade_master_login_known_clients", "17_upgrade_master_phenomenon_report_class", "18_upgrade_master_analysis_datasets", "19_upgrade_master_shopfloor_register");
            var users = new List<int>();
            for (var i = 1; i <= 3; i++)
                users.Add(await SqlFixture.Scalar<int>(cs, $"INSERT qa.Users (EmployeeCode, Username, DisplayName, PasswordHash, RoleId) VALUES (N'SYN-S{i}', N'syn.sign{i}', N'Synthetic {i}', N'x', (SELECT MIN(Id) FROM qa.Roles)); SELECT CAST(SCOPE_IDENTITY() AS int)"));
            // an entry of the R55 era approved by one level: the approver is also the person who changed version 2 (a stored conflict)
            var bad = Guid.NewGuid();
            await SqlFixture.Scalar<int>(cs, """
                INSERT qa.RegisterSubmissions (SubmissionId, Kind, StationCode, ShopId, ProductionDate, ShiftCode, CreatedBy, CreatedAt, Status, CurrentVersion, ApprovedVersion, ApprovedBy, ApprovedAt, Signature)
                    VALUES (@id, N'Rejection', N'GDC-CAST', (SELECT ShopId FROM qa.RegisterStations WHERE StationCode = N'GDC-CAST'), '2033-04-08', N'A', @maker, SYSUTCDATETIME(), N'Approved', 2, 2, @a, SYSUTCDATETIME(), REPLICATE('0', 64));
                INSERT qa.RegisterVersions (SubmissionId, VersionNo, Payload, SubmittedBy, SubmittedAt) VALUES (@id, 1, N'{}', @maker, SYSUTCDATETIME()), (@id, 2, N'{}', @a, SYSUTCDATETIME());
                INSERT qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt, Signature) VALUES (@id, 2, N'Approve', @a, SYSUTCDATETIME(), REPLICATE('0', 64));
                SELECT 1
                """, ("@id", bad), ("@maker", users[0]), ("@a", users[1]));
            var stop = await Assert.ThrowsAsync<SqlException>(() => SqlFixture.RunScripts(cs, "20_upgrade_master_register_verification"));
            Assert.Equal(50024, stop.Number);
            Assert.Contains(bad.ToString(), stop.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script LIKE N'20%'"));   // nothing changed
            Assert.Equal(0, await SqlFixture.Scalar<int>(cs, "SELECT CASE WHEN OBJECT_ID(N'qa.TR_RegisterDecisions_Signers', N'TR') IS NULL THEN 0 ELSE 1 END"));

            // put right with the owner (here: the conflicting decision removed); db/20 applies in full and readiness is satisfied
            await SqlFixture.Scalar<int>(cs, "DISABLE TRIGGER ALL ON qa.RegisterDecisions; DELETE FROM qa.RegisterDecisions WHERE SubmissionId = @id; ENABLE TRIGGER ALL ON qa.RegisterDecisions; DISABLE TRIGGER ALL ON qa.RegisterSubmissions; UPDATE qa.RegisterSubmissions SET Status = N'Submitted', ApprovedVersion = NULL, ApprovedBy = NULL, ApprovedAt = NULL, Signature = NULL WHERE SubmissionId = @id; ENABLE TRIGGER ALL ON qa.RegisterSubmissions; SELECT 1", ("@id", bad));
            await SqlFixture.RunScripts(cs, "20_upgrade_master_register_verification");
            Assert.Empty(await Missing20());

            // the one-signer rule holds even with the trigger switched off (two writers at once cannot both pass the trigger)
            var ok = Guid.NewGuid();
            await SqlFixture.Scalar<int>(cs, """
                INSERT qa.RegisterSubmissions (SubmissionId, Kind, StationCode, ShopId, ProductionDate, ShiftCode, CreatedBy, CreatedAt, Status, CurrentVersion)
                    VALUES (@id, N'Rejection', N'GDC-CAST', (SELECT ShopId FROM qa.RegisterStations WHERE StationCode = N'GDC-CAST'), '2033-04-08', N'A', @maker, SYSUTCDATETIME(), N'Verified', 1);
                INSERT qa.RegisterVersions (SubmissionId, VersionNo, Payload, SubmittedBy, SubmittedAt) VALUES (@id, 1, N'{}', @maker, SYSUTCDATETIME());
                INSERT qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt) VALUES (@id, 1, N'Verify', @v, SYSUTCDATETIME());
                SELECT 1
                """, ("@id", ok), ("@maker", users[0]), ("@v", users[1]));
            await SqlFixture.Scalar<int>(cs, "DISABLE TRIGGER qa.TR_RegisterDecisions_Signers ON qa.RegisterDecisions; SELECT 1");
            Assert.Equal(["qa.TR_RegisterDecisions_Signers (db/20)"], await Missing20());   // a disabled trigger is reported
            var dup = await Assert.ThrowsAsync<SqlException>(() => SqlFixture.Scalar<int>(cs,
                "INSERT qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt, Signature) VALUES (@id, 1, N'Approve', @v, SYSUTCDATETIME(), REPLICATE('0', 64)); SELECT 1", ("@id", ok), ("@v", users[1])));
            Assert.Equal(2601, dup.Number);
            // a rerun switches the trigger on again
            await SqlFixture.RunScripts(cs, "20_upgrade_master_register_verification");
            Assert.Equal(0, await SqlFixture.Scalar<int>(cs, "SELECT CAST(is_disabled AS int) FROM sys.triggers WHERE name = N'TR_RegisterDecisions_Signers'"));
            // an index of the expected name with other keys is reported, and rebuilt by a rerun; a missing signer index likewise
            await SqlFixture.Scalar<int>(cs, "DROP INDEX UX_RegisterDecisions_VersionDecision ON qa.RegisterDecisions; CREATE INDEX UX_RegisterDecisions_VersionDecision ON qa.RegisterDecisions (SubmissionId); DROP INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions; SELECT 1");
            Assert.Equal(["qa.RegisterDecisions UX_RegisterDecisions_Signer (db/20)", "qa.RegisterDecisions UX_RegisterDecisions_VersionDecision (db/20)"], (await Missing20()).Order(StringComparer.Ordinal));
            await SqlFixture.RunScripts(cs, "20_upgrade_master_register_verification");
            Assert.Empty(await Missing20());
            Assert.Equal(1, await SqlFixture.Scalar<int>(cs, "SELECT CAST(is_unique AS int) FROM sys.indexes WHERE name = N'UX_RegisterDecisions_VersionDecision'"));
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
