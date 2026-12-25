using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R56 (Astra's review of R55): rebook at the right station/day/shift (H2), morning figures with adjustments apart (H3), the
/// HOD's amendment queue selected in SQL (H4), distinct signers enforced by the database (H5), PT/FI casting date and shift (M1),
/// and the db/19 - db/20 rerun order with a drifted database (M3). Synthetic accounts and data only.
/// </summary>
public sealed partial class RegisterTests
{
    private static async Task<Res> Rebook(HttpClient c, Guid id, int version, string station, DateOnly d, string shift, RegisterPayload p, Guid? newId = null, string? note = null) =>
        await Read(await c.PostAsJsonAsync($"/api/register/submissions/{id}/rebook", new RebookRequest(newId ?? Guid.NewGuid(), version, station, d, shift, p, note)));

    private static JsonElement Figures(Res r) => r.Body.GetProperty("figures");

    [Fact]
    public async Task R56_H2_a_booking_on_the_wrong_shift_is_rebooked_linked_and_verified_again_and_the_original_keeps_its_history()
    {
        var D = new DateOnly(2033, 3, 1);
        await using var fl = await FloorAsync(D, "R56A", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 2, "Cold Shot", model: fl.Model, die: fl.Die1);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
        var other = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);

        // only a returned entry is rebooked
        fl.Clock.Now = fl.Clock.Now.AddHours(16);   // R128: shift C has begun
        Assert.Equal("not_rebookable", (await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "B", p)).Code);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, id, 1, Decisions.Return, ReturnReasons.WrongDateShift, "this was shift B")).Status);

        // only its maker rebooks it; the station, day and shift must change; the target must be the maker's station
        Assert.NotEqual(HttpStatusCode.OK, (await Rebook(fl.SupA, id, 1, "GDC-CAST", D, "B", p)).Status);
        Assert.Equal("rebook_same_place", (await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "A", p)).Code);
        Assert.Equal("station_not_assigned", (await Rebook(fl.OpG, id, 1, "MC-LINE", D, "B", p)).Code);
        Assert.Equal("stale_version", (await Rebook(fl.OpG, id, 2, "GDC-CAST", D, "B", p)).Code);
        Assert.Equal("shift_unknown", (await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "Q", p)).Code);

        // the rebook: a new entry on shift B (no stint needed: the maker corrects a booking), awaiting verification
        var newId = Guid.NewGuid();
        var r = await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "B", p, newId, "punched on the wrong shift");
        Assert.True(r.Status == HttpStatusCode.OK, r.ToString());
        var ns = r.Body.GetProperty("submission");
        Assert.Equal((newId, "B", SubmissionStatus.Submitted, 1), (ns.GetProperty("submissionId").GetGuid(), ns.GetProperty("shiftCode").GetString(), ns.GetProperty("status").GetString(), ns.GetProperty("currentVersion").GetInt32()));
        Assert.Equal("Pending For Verification", r.Body.GetProperty("statusText").GetString());
        Assert.Contains(id.ToString(), ns.GetProperty("reason").GetString());

        // the original keeps its identity, versions and the verifier's Return; it is closed by the maker's Void naming the new entry
        var orig = await Get(fl.OpG, $"/api/register/submissions/{id}");
        var os = orig.Body.GetProperty("submission");
        Assert.Equal(("A", SubmissionStatus.Voided, "Rebooked as a new entry"), (os.GetProperty("shiftCode").GetString(), os.GetProperty("status").GetString(), orig.Body.GetProperty("statusText").GetString()));
        var decs = os.GetProperty("decisions").EnumerateArray().ToList();
        Assert.Equal([Decisions.Return, Decisions.Void], decs.Select(d => d.GetProperty("decision").GetString()));
        Assert.Equal((fl.OpGId, newId), (decs[1].GetProperty("decidedBy").GetInt32(), decs[1].GetProperty("duplicateOf").GetGuid()));
        Assert.StartsWith("Rebooked at GDC-CAST · 2033-03-01 · shift B", decs[1].GetProperty("note").GetString());
        Assert.Single(os.GetProperty("versions").EnumerateArray());

        // a retry after a lost answer is answered with the same new entry; a second rebook is refused
        var again = await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "B", p, newId, "punched on the wrong shift");
        Assert.Equal((HttpStatusCode.OK, newId), (again.Status, again.Id));
        Assert.Equal("already_rebooked", (await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "C", p)).Code);   // R57: says where it went
        // an entry number already in use is refused, and nothing is written
        var ret2 = await DecideWhy(fl.SupA, other, 1, Decisions.Return, ReturnReasons.WrongDateShift);
        Assert.Equal(HttpStatusCode.OK, ret2.Status);
        Assert.Equal("submission_id_reused", (await Rebook(fl.OpG, other, 1, "GDC-CAST", D, "B", p, id)).Code);
        Assert.Equal(SubmissionStatus.Returned, (await Get(fl.OpG, $"/api/register/submissions/{other}")).Body.GetProperty("submission").GetProperty("status").GetString());

        // the replacement goes through verification and approval like any new entry; only it is counted
        Assert.Equal("not_verified", (await Decide(fl.Pqm, newId, 1, Decisions.Approve)).Code);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, newId, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, newId, 1, Decisions.Approve)).Status);
        var f = Figures(await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}"));
        Assert.Equal((2, 0, 1), (f.GetProperty("rejectedApproved").GetInt32(), f.GetProperty("rejectedAwaitingSignOff").GetInt32(), f.GetProperty("returned").GetInt32()));
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, $"SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE Status = N'Approved' AND ProductionDate = '{D:yyyy-MM-dd}' AND ShopId = {fl.Gdc}"));
    }

    [Fact]
    public async Task R56_H2_a_rebook_into_a_closed_shift_is_refused_and_leaves_the_original_returned()
    {
        var D = new DateOnly(2033, 3, 12);   // the rebook targets the 13th: no other test books that day
        await using var fl = await FloorAsync(D, "R56B", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, id, 1, Decisions.Return, ReturnReasons.WrongDateShift)).Status);
        var prev = D.AddDays(1);   // shift B of the next day is closed (written directly: a synthetic closed shift)
        await SqlFixture.Scalar<int>(F.MasterCs,
            "INSERT qa.ShiftCloses (ShopId, ProductionDate, ShiftCode, Status, ClosedBy, ClosedAt, Version) VALUES (@s, @d, N'B', N'Closed', @u, SYSUTCDATETIME(), 1); SELECT 1",
            ("@s", fl.Gdc), ("@d", prev.ToDateTime(TimeOnly.MinValue)), ("@u", fl.PqmId));
        var newId = Guid.NewGuid();
        fl.Clock.Now = fl.Clock.Now.AddDays(1).AddHours(8);   // R128: shift B of the next day has begun
        Assert.Equal("shift_closed", (await Rebook(fl.OpG, id, 1, "GDC-CAST", prev, "B", p, newId)).Code);
        Assert.Equal(SubmissionStatus.Returned, (await Get(fl.OpG, $"/api/register/submissions/{id}")).Body.GetProperty("submission").GetProperty("status").GetString());
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", newId)));
        // an open shift of the same day works
        Assert.Equal(HttpStatusCode.OK, (await Rebook(fl.OpG, id, 1, "GDC-CAST", prev, "A", p, newId)).Status);
    }

    [Fact]
    public async Task R56_H3_a_pending_reversal_and_amendment_leave_the_approved_figure_and_are_shown_as_adjustments()
    {
        var D = new DateOnly(2033, 3, 3);
        await using var fl = await FloorAsync(D, "R56C", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var ids = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
            ids.Add(await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1)));
        }
        foreach (var id in ids) { Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, id, 1, Decisions.Verify)).Status); Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status); }

        // a reversal of the first and an amendment of the second (1 -> 3 wheels), both awaiting the HOD; one fresh booking awaits verification
        var reverse = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Rejection, new RegisterPayload(), amends: ids[0], reversal: true, reason: "double count");
        var amend = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 3, "Cold Shot", model: fl.Model, die: fl.Die1), amends: ids[1], reason: "recount");
        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (reverse.Status, amend.Status));
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));

        JsonElement Morning() => Figures(Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}").GetAwaiter().GetResult());
        var f = Morning();
        // was: 4 approved + 4 "awaiting sign-off" (the amendment's 3 and the fresh 1) + the reversal counted as awaiting verification
        Assert.Equal((4, 1, 1, 0, 2), (f.GetProperty("rejectedApproved").GetInt32(), f.GetProperty("rejectedAwaitingSignOff").GetInt32(),
            f.GetProperty("awaitingVerification").GetInt32(), f.GetProperty("awaitingApproval").GetInt32(), f.GetProperty("adjustmentsAwaitingApproval").GetInt32()));

        // the HOD approves the reversal: 4 - 1 = 3; then the amendment: 3 - 1 + 3 = 5
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, reverse.Id, 1, Decisions.Approve)).Status);
        f = Morning();
        Assert.Equal((3, 1), (f.GetProperty("rejectedApproved").GetInt32(), f.GetProperty("adjustmentsAwaitingApproval").GetInt32()));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, amend.Id, 1, Decisions.Approve)).Status);
        f = Morning();
        Assert.Equal((5, 0, 1), (f.GetProperty("rejectedApproved").GetInt32(), f.GetProperty("adjustmentsAwaitingApproval").GetInt32(), f.GetProperty("rejectedAwaitingSignOff").GetInt32()));
    }

    [Fact]
    public async Task R56_H4_the_newest_amendment_is_found_with_a_thousand_older_bookings_pending_and_the_summary_cap_counts_bookings_only()
    {
        var D = new DateOnly(2033, 3, 4);
        await using var fl = await FloorAsync(D, "R56D", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1);
        var approved = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, approved, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, approved, 1, Decisions.Approve)).Status);
        var template = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
        // 1000 more ordinary bookings, all older than the amendment below (synthetic copies of one booking, written directly)
        Assert.Equal(1000, await SqlFixture.Scalar<int>(F.MasterCs, """
            DECLARE @ids TABLE (Id uniqueidentifier NOT NULL, N int NOT NULL);
            INSERT @ids SELECT TOP (1000) NEWID(), ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) FROM sys.all_objects a CROSS JOIN sys.all_objects b;
            INSERT qa.RegisterSubmissions (SubmissionId, Kind, StationCode, ShopId, ProductionDate, ShiftCode, CreatedBy, CreatedAt, Status, CurrentVersion)
                SELECT i.Id, s.Kind, s.StationCode, s.ShopId, s.ProductionDate, s.ShiftCode, s.CreatedBy, DATEADD(second, -i.N, s.CreatedAt), N'Submitted', 1
                FROM @ids i CROSS JOIN qa.RegisterSubmissions s WHERE s.SubmissionId = @t;
            INSERT qa.RegisterVersions (SubmissionId, VersionNo, Payload, SubmittedBy, SubmittedAt, Note)
                SELECT i.Id, 1, v.Payload, v.SubmittedBy, DATEADD(second, -i.N, v.SubmittedAt), NULL FROM @ids i CROSS JOIN qa.RegisterVersions v WHERE v.SubmissionId = @t;
            SELECT COUNT(*) FROM @ids;
            """, ("@t", template)));
        fl.Clock.Now = fl.Clock.Now.AddMinutes(5);
        var amend = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Rejection, p with { Quantity = 2 }, amends: approved, reason: "recount");
        Assert.Equal(HttpStatusCode.Created, amend.Status);

        var day = $"from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        // before: the oldest 1000 awaiting review are all ordinary bookings, so a browser-side filter never sees the amendment
        var oldest = (await Get(fl.Pqm, $"/api/register/submissions?{day}&status=Submitted&order=oldest&limit=1000")).Body.EnumerateArray().ToList();
        Assert.Equal(1000, oldest.Count);
        Assert.DoesNotContain(oldest, x => x.GetProperty("submission").GetProperty("submissionId").GetGuid() == amend.Id);
        // now: amendments are selected in SQL before the limit, with their own count and pages
        var mine = (await Get(fl.Pqm, $"/api/register/submissions?{day}&status=Submitted&order=oldest&limit=1000&amendments=true")).Body.EnumerateArray().ToList();
        Assert.Equal(amend.Id, Assert.Single(mine).GetProperty("submission").GetProperty("submissionId").GetGuid());
        var counts = (await Get(fl.Pqm, $"/api/register/submissions/counts?{day}&status=Submitted&amendments=true")).Body.EnumerateArray().ToList();
        Assert.Equal(1, counts.Sum(c => c.GetProperty("count").GetInt32()));
        var ordinary = (await Get(fl.Pqm, $"/api/register/submissions/counts?{day}&status=Submitted&amendments=false")).Body.EnumerateArray().Sum(c => c.GetProperty("count").GetInt32());
        Assert.Equal(1001, ordinary);
        var page2 = (await Get(fl.Pqm, $"/api/register/submissions?{day}&status=Submitted&order=oldest&limit=1000&amendments=false&skip=1000")).Body.EnumerateArray().ToList();
        Assert.Equal(template, Assert.Single(page2).GetProperty("submission").GetProperty("submissionId").GetGuid());   // the newest ordinary one

        // the verifier's summary holds bookings only: 1001 entries, the amendment is not among them, and the total is given
        var s = await Summary(fl.SupA, D);
        Assert.Equal((1001, false, 1001), (s.GetProperty("entries").GetInt32(), s.GetProperty("truncated").GetBoolean(), s.GetProperty("total").GetInt32()));
        Assert.DoesNotContain(s.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("entries").EnumerateArray()), e => e.GetProperty("submissionId").GetGuid() == amend.Id);
    }

    [Fact]
    public async Task R56_H5_the_database_refuses_one_person_verifying_and_approving_a_version_or_signing_their_own_entry()
    {
        var D = new DateOnly(2033, 3, 5);
        await using var fl = await FloorAsync(D, "R56E", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, id, 1, Decisions.Verify)).Status);

        async Task<int?> Insert(string decision, int by)
        {
            try
            {
                await SqlFixture.Scalar<int>(F.MasterCs,
                    "INSERT qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt, Signature) VALUES (@id, 1, @d, @by, SYSUTCDATETIME(), CASE WHEN @d = N'Approve' THEN REPLICATE('0', 64) END); SELECT 1",
                    ("@id", id), ("@d", decision), ("@by", by));
                return null;
            }
            catch (SqlException e) { return e.Number; }
        }
        // a direct write past the service: the verifier approving the same version, and the maker approving their own entry
        // R57 (Astra R56 M5): the one-signer index refuses it first (2601), before the trigger's own check (51906) is reached
        Assert.Equal(2601, await Insert(Decisions.Approve, fl.SupAId));
        Assert.Equal(51905, await Insert(Decisions.Approve, fl.OpGId));
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision = N'Approve'", ("@id", id)));
        // a different approver is accepted by the database
        Assert.Null(await Insert(Decisions.Approve, fl.PqmId));
        // and the API login sees the trigger (readiness)
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.ApiDb("Master"), "SELECT CASE WHEN OBJECT_ID(N'qa.TR_RegisterDecisions_Signers', N'TR') IS NULL THEN 0 ELSE 1 END"));
    }

    [Fact]
    public async Task R56_M1_with_two_levels_a_PT_or_FI_reject_needs_its_casting_date_and_a_real_casting_shift_on_submit_and_correct()
    {
        var D = new DateOnly(2033, 3, 6);
        await using var fl = await FloorAsync(D, "R56F", levels: 2);
        var opP = await F.CreateUserAsync("QualityInspector", "PRE");
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{opP.Id}/stations", new[] { "PT-INSP" })).StatusCode);
        var op = ClientFor(fl.App, await F.LoginAsync(opP.Username, opP.Password));
        var start = await Start(op, "PT-INSP", D, "A");
        Assert.True(start.Status == HttpStatusCode.OK, start.ToString());
        RegisterPayload Pt(DateOnly? cd, string? cs) => new()
        {
            Category = RejectCategory.CRAM, DetectionStage = Stages.PreTreatment, SourceStage = Stages.Gdc, Quantity = 1, Defect = "C.I. RING CRACK",
            ModelId = fl.Model, DieId = fl.Die1, CastingDate = cd, CastingShift = cs,
        };
        Assert.Equal("casting_required", (await Submit(op, "PT-INSP", D, "A", RegisterKinds.Rejection, Pt(null, null))).Code);
        Assert.Equal("casting_required", (await Submit(op, "PT-INSP", D, "A", RegisterKinds.Rejection, Pt(D.AddDays(-2), null))).Code);
        Assert.Equal("casting_shift_unknown", (await Submit(op, "PT-INSP", D, "A", RegisterKinds.Rejection, Pt(D.AddDays(-2), "Q"))).Code);
        Assert.Equal("casting_after_detection", (await Submit(op, "PT-INSP", D, "A", RegisterKinds.Rejection, Pt(D.AddDays(1), "A"))).Code);
        var id = await Punch(op, "PT-INSP", D, "A", RegisterKinds.Rejection, Pt(D.AddDays(-2), "B"));
        // a correction is held to the same rule
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.Pqm, id, 1, Decisions.Return, ReturnReasons.WrongQuantity)).Status);
        Assert.Equal("casting_required", (await Read(await op.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(1, Pt(null, null) with { Quantity = 2 }, "two")))).Code);
        Assert.Equal("casting_shift_unknown", (await Read(await op.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(1, Pt(D.AddDays(-2), "Q") with { Quantity = 2 }, "two")))).Code);
        Assert.Equal(HttpStatusCode.OK, (await Read(await op.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(1, Pt(D.AddDays(-2), "B") with { Quantity = 2 }, "two")))).Status);
    }

    [Fact]
    public async Task R56_M1_with_one_level_the_casting_details_stay_optional_but_an_unknown_casting_shift_is_refused()
    {
        var D = new DateOnly(2033, 3, 7);
        await using var fl = await FloorAsync(D, "R56G");
        var opP = await F.CreateUserAsync("QualityInspector", "PRE");
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{opP.Id}/stations", new[] { "PT-INSP" })).StatusCode);
        var op = ClientFor(fl.App, await F.LoginAsync(opP.Username, opP.Password));
        Assert.Equal(HttpStatusCode.OK, (await Start(op, "PT-INSP", D, "A")).Status);
        var pt = new RegisterPayload { Category = RejectCategory.CRAM, DetectionStage = Stages.PreTreatment, SourceStage = Stages.Gdc, Quantity = 1, Defect = "C.I. RING CRACK", ModelId = fl.Model, DieId = fl.Die1 };
        Assert.Equal(HttpStatusCode.Created, (await Submit(op, "PT-INSP", D, "A", RegisterKinds.Rejection, pt)).Status);
        Assert.Equal("casting_shift_unknown", (await Submit(op, "PT-INSP", D, "A", RegisterKinds.Rejection, pt with { CastingDate = D, CastingShift = "Q" })).Code);
    }

    /// <summary>M3: on a scratch database, db/20 stops before any change when the data would make it fail half-way, applies in
    /// full once the data is put right, and db/19 then db/20 can be run again over verified and approved entries.</summary>
    [Fact]
    public async Task R56_M3_db20_stops_cleanly_on_a_drifted_database_and_db19_db20_rerun_over_verified_and_approved_data()
    {
        if (SqlFixture.Server is null) return;
        var name = F.Prefix + "_Drift";
        await using (var c = new SqlConnection(SqlFixture.Server)) { await c.OpenAsync(); await SqlFixture.Exec(c, $"CREATE DATABASE [{name}]"); }
        var cs = new SqlConnectionStringBuilder(SqlFixture.Server) { InitialCatalog = name }.ConnectionString;
        try
        {
            await SqlFixture.RunScripts(cs, "01_master_schema", "03_seed_reference", "04_seed_phenomena", "08_upgrade_master_review_fixes", "11_upgrade_master_shifts_corrections",
                "13_upgrade_master_production_counts", "16_upgrade_master_login_known_clients", "17_upgrade_master_phenomenon_report_class", "18_upgrade_master_analysis_datasets", "19_upgrade_master_shopfloor_register");
            var users = new List<int>();
            for (var i = 1; i <= 3; i++)
                users.Add(await SqlFixture.Scalar<int>(cs, $"INSERT qa.Users (EmployeeCode, Username, DisplayName, PasswordHash, RoleId) VALUES (N'SYN-D{i}', N'syn.drift{i}', N'Synthetic {i}', N'x', (SELECT MIN(Id) FROM qa.Roles)); SELECT CAST(SCOPE_IDENTITY() AS int)"));
            var sub = Guid.NewGuid();
            await SqlFixture.Scalar<int>(cs, """
                INSERT qa.RegisterSubmissions (SubmissionId, Kind, StationCode, ShopId, ProductionDate, ShiftCode, CreatedBy, CreatedAt, Status, CurrentVersion)
                    VALUES (@id, N'Rejection', N'GDC-CAST', (SELECT ShopId FROM qa.RegisterStations WHERE StationCode = N'GDC-CAST'), '2033-03-08', N'A', @maker, SYSUTCDATETIME(), N'Returned', 1);
                INSERT qa.RegisterVersions (SubmissionId, VersionNo, Payload, SubmittedBy, SubmittedAt) VALUES (@id, 1, N'{}', @maker, SYSUTCDATETIME());
                SELECT 1
                """, ("@id", sub), ("@maker", users[0]));
            // drift: the one-decision-per-version index was dropped by hand and a version carries two Returns
            await SqlFixture.Scalar<int>(cs, """
                DROP INDEX UX_RegisterDecisions_Version ON qa.RegisterDecisions;
                INSERT qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt) VALUES (@id, 1, N'Return', @r, SYSUTCDATETIME()), (@id, 1, N'Return', @r, SYSUTCDATETIME());
                SELECT 1
                """, ("@id", sub), ("@r", users[1]));
            var stop = await Assert.ThrowsAsync<SqlException>(() => SqlFixture.RunScripts(cs, "20_upgrade_master_register_verification"));
            Assert.Equal(50021, stop.Number);
            // nothing was changed
            Assert.Equal((0, 0, 0, 0), (
                await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM sys.check_constraints WHERE name = N'CK_RegisterDecisions_Decision' AND definition LIKE N'%Verify%'"),
                await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM sys.indexes WHERE name = N'UX_RegisterDecisions_VersionDecision'"),
                await SqlFixture.Scalar<int>(cs, "SELECT CASE WHEN OBJECT_ID(N'qa.TR_RegisterDecisions_Signers', N'TR') IS NULL AND COL_LENGTH(N'qa.RegisterDecisions', N'ReasonCode') IS NULL THEN 0 ELSE 1 END"),
                await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script LIKE N'20%'")));

            // put right: one of the two Returns removed; db/20 applies in full
            await SqlFixture.Scalar<int>(cs, "DISABLE TRIGGER ALL ON qa.RegisterDecisions; DELETE TOP (1) FROM qa.RegisterDecisions WHERE SubmissionId = @id; ENABLE TRIGGER ALL ON qa.RegisterDecisions; SELECT 1", ("@id", sub));
            await SqlFixture.RunScripts(cs, "20_upgrade_master_register_verification");
            Assert.Equal(2, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script LIKE N'20%'"));

            // a verified and approved entry: one version carries a Verify and an Approve
            var ok = Guid.NewGuid();
            await SqlFixture.Scalar<int>(cs, """
                INSERT qa.RegisterSubmissions (SubmissionId, Kind, StationCode, ShopId, ProductionDate, ShiftCode, CreatedBy, CreatedAt, Status, CurrentVersion, ApprovedVersion, ApprovedBy, ApprovedAt, Signature)
                    VALUES (@id, N'Rejection', N'GDC-CAST', (SELECT ShopId FROM qa.RegisterStations WHERE StationCode = N'GDC-CAST'), '2033-03-08', N'A', @maker, SYSUTCDATETIME(), N'Approved', 1, 1, @a, SYSUTCDATETIME(), REPLICATE('0', 64));
                INSERT qa.RegisterVersions (SubmissionId, VersionNo, Payload, SubmittedBy, SubmittedAt) VALUES (@id, 1, N'{}', @maker, SYSUTCDATETIME());
                INSERT qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt) VALUES (@id, 1, N'Verify', @v, SYSUTCDATETIME());
                INSERT qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt, Signature) VALUES (@id, 1, N'Approve', @a, SYSUTCDATETIME(), REPLICATE('0', 64));
                SELECT 1
                """, ("@id", ok), ("@maker", users[0]), ("@v", users[1]), ("@a", users[2]));
            // the rerun order of the runbook: 19 then 20, twice; 19 must not bring back the one-decision-per-version index
            await SqlFixture.RunScripts(cs, "19_upgrade_master_shopfloor_register", "20_upgrade_master_register_verification", "19_upgrade_master_shopfloor_register", "20_upgrade_master_register_verification");
            Assert.Equal((0, 1), (
                await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM sys.indexes WHERE name = N'UX_RegisterDecisions_Version'"),
                await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM sys.indexes WHERE name = N'UX_RegisterDecisions_VersionDecision'")));
            Assert.Equal(3, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM qa.RegisterDecisions"));   // one Return, one Verify, one Approve: nothing lost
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
