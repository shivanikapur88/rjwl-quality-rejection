using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Dtos;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R58 (Astra's review of R57): a covering verifier's summary chosen in SQL (H5), the station's machines on the booking's own day
/// and shift (M3), one replay rule for racing rebooks including the note (M4), work that arrives behind a page cursor (M5), the
/// one-signer index checked for what it holds (M6) and corrections only at an assigned station (M7). Synthetic data only.
/// </summary>
public sealed partial class RegisterTests
{
    private static Guid IdOf(JsonElement view) => view.GetProperty("submission").GetProperty("submissionId").GetGuid();

    [Fact]
    public async Task R58_H5_a_covering_verifier_sees_the_covered_shift_even_behind_2001_older_bookings_of_another_shift()
    {
        var D = new DateOnly(2033, 5, 1);
        await using var fl = await FloorAsync(D, "R58A", levels: 2);
        var alt = await F.CreateUserAsync("Supervisor", "PRE");
        var altC = ClientFor(fl.App, await F.LoginAsync(alt.Username, alt.Password));
        // shift A of GDC holds 2,002 bookings, all older than the one booking of shift B
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var template = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
        Assert.Equal(2001, await SqlFixture.Scalar<int>(F.MasterCs, """
            DECLARE @ids TABLE (Id uniqueidentifier NOT NULL, N int NOT NULL);
            INSERT @ids SELECT TOP (2001) NEWID(), ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) FROM sys.all_objects a CROSS JOIN sys.all_objects b;
            INSERT qa.RegisterSubmissions (SubmissionId, Kind, StationCode, ShopId, ProductionDate, ShiftCode, CreatedBy, CreatedAt, Status, CurrentVersion)
                SELECT i.Id, s.Kind, s.StationCode, s.ShopId, s.ProductionDate, s.ShiftCode, s.CreatedBy, DATEADD(second, -i.N, s.CreatedAt), N'Submitted', 1
                FROM @ids i CROSS JOIN qa.RegisterSubmissions s WHERE s.SubmissionId = @t;
            INSERT qa.RegisterVersions (SubmissionId, VersionNo, Payload, SubmittedBy, SubmittedAt, Note)
                SELECT i.Id, 1, v.Payload, v.SubmittedBy, DATEADD(second, -i.N, v.SubmittedAt), NULL FROM @ids i CROSS JOIN qa.RegisterVersions v WHERE v.SubmissionId = @t;
            SELECT COUNT(*) FROM @ids;
            """, ("@t", template)));
        fl.Clock.Now = fl.Clock.Now.AddHours(8);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "B", fl.G1)).Status);
        var shiftB = await Punch(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 3, "Rim Non Filling", model: fl.Model, die: fl.Die1));
        // a GDC supervisor names the PRE supervisor to cover shift B only
        Assert.Equal(HttpStatusCode.OK, (await Read(await fl.SupA.PostAsJsonAsync("/api/register/shifts/cover", new { shopId = fl.Gdc, productionDate = D, shiftCode = "B", userId = alt.Id }))).Status);

        // the covering verifier's summary holds shift B's booking (before R58: the 2,001 oldest of the shop were read and dropped, so it was empty)
        var day = $"shopId={fl.Gdc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var sum = (await Get(altC, $"/api/register/review/summary?{day}")).Body;
        Assert.Equal((1, false, 1), (sum.GetProperty("entries").GetInt32(), sum.GetProperty("truncated").GetBoolean(), sum.GetProperty("total").GetInt32()));
        var g = Assert.Single(sum.GetProperty("groups").EnumerateArray());
        Assert.Equal((shiftB, "B"), (g.GetProperty("entries")[0].GetProperty("submissionId").GetGuid(), g.GetProperty("shiftCode").GetString()));
        // the list and the counts agree, and nothing of shift A (not covered) is shown
        var list = (await Get(altC, $"/api/register/submissions?{day}&status=Submitted&order=oldest&limit=1000")).Body.EnumerateArray().ToList();
        Assert.Equal([shiftB], list.Select(IdOf));
        var counts = (await Get(altC, $"/api/register/submissions/counts?{day}&status=Submitted")).Body.EnumerateArray().ToList();
        Assert.Equal(("B", 1), (Assert.Single(counts).GetProperty("shiftCode").GetString(), counts[0].GetProperty("count").GetInt32()));
        // the covering verifier verifies it; a shift-A booking stays outside their reach
        Assert.Equal(HttpStatusCode.OK, (await Decide(altC, shiftB, 1, Decisions.Verify)).Status);
        Assert.Equal("not_found", (await Decide(altC, template, 1, Decisions.Verify)).Code);
        // the shop's own verifier still pages through all of shift A
        var own = (await Get(fl.SupA, $"/api/register/review/summary?{day}&shift=A")).Body;
        Assert.Equal((2000, true, 2002), (own.GetProperty("entries").GetInt32(), own.GetProperty("truncated").GetBoolean(), own.GetProperty("total").GetInt32()));
    }

    [Fact]
    public async Task R58_M3_the_station_machines_for_a_booking_are_those_of_its_own_day_and_shift_by_the_rule_the_server_checks()
    {
        var D = new DateOnly(2033, 5, 2);
        // R83 follow-up: the machine list at Start (the rule under test) is asked only with Register:MachinesAtStart on
        await using var fl = await FloorAsync(D, "R58B", levels: 2, extra: new Dictionary<string, string?> { ["Register:MachinesAtStart"] = "true" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        fl.Clock.Now = fl.Clock.Now.AddHours(20);   // G1 retired late on D
        Assert.Equal(HttpStatusCode.OK, (await fl.Admin.PatchAsJsonAsync($"/api/admin/machines/{fl.G1}/status", new SetStatusRequest(false))).StatusCode);
        async Task<int[]> Machines(HttpClient c, DateOnly d, string shift) =>
            (await Get(c, $"/api/register/stations/GDC-CAST/machines?date={d:yyyy-MM-dd}&shift={shift}")).Body.EnumerateArray().Select(m => m.GetProperty("id").GetInt32()).ToArray();
        // a booking moved back to D chooses from D's machines; those of the next day do not hold G1
        var next = D.AddDays(1);
        Assert.Contains(fl.G1, await Machines(fl.OpG, D, "A"));
        Assert.DoesNotContain(fl.G1, await Machines(fl.OpG, next, "A"));
        // the server checks a booking by the same rule
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 60, fl.Model, fl.Die1))).Status);
        Assert.Equal("machine_not_in_service", (await Start(fl.OpG, "GDC-CAST", next, "A", fl.G1)).Code);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", next, "A")).Status);
        fl.Clock.Now = fl.Clock.Now.AddHours(5);   // R128: the next day's shift A has begun
        Assert.Equal("machine_retired", (await Submit(fl.OpG, "GDC-CAST", next, "A", RegisterKinds.Production, Prod(fl.G1, 60, fl.Model, fl.Die1))).Code);
        // scope: an operator sees only their stations; an unknown shift is refused; a reviewer of the shop reads it
        Assert.Equal("station_not_assigned", (await Get(fl.OpG, $"/api/register/stations/MC-LINE/machines?date={D:yyyy-MM-dd}&shift=A")).Code);
        Assert.Equal("shift_unknown", (await Get(fl.OpG, $"/api/register/stations/GDC-CAST/machines?date={D:yyyy-MM-dd}&shift=Z")).Code);
        Assert.Contains(fl.G1, await Machines(fl.SupA, D, "A"));
    }

    [Fact]
    public async Task R58_M4_two_copies_of_one_rebook_racing_get_the_same_entry_and_a_changed_note_is_refused_as_different()
    {
        var D = new DateOnly(2033, 5, 3);
        await using var fl = await FloorAsync(D, "R58C", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 2, "Cold Shot", model: fl.Model, die: fl.Die1);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, id, 1, Decisions.Return, ReturnReasons.WrongDateShift)).Status);
        var newId = Guid.NewGuid();
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        Res? inner = null; var raced = false;
        // the first copy has passed its checks when the second copy (the tablet's retry) overtakes it and is stored
        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: shift B has begun
        hook.RebookBeforeLock = async () => { if (raced) return; raced = true; inner = await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "B", p, newId, "  moved to B  "); };
        Res outer;
        try { outer = await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "B", p, newId, "moved to B"); }
        finally { hook.RebookBeforeLock = null; }
        Assert.Equal((HttpStatusCode.OK, newId), (inner!.Status, inner.Id));
        // before R58 the copy that lost was told "this entry number is already used"; now it gets the same entry
        Assert.True(outer.Status == HttpStatusCode.OK, outer.ToString());
        Assert.Equal(newId, outer.Id);
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE Reason LIKE N'%' + @id + N'%'", ("@id", id.ToString())));
        // the note is part of the request: the same number with another note is refused with where the entry is
        var changed = await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "B", p, newId, "moved to shift B (recount)");
        Assert.Equal((HttpStatusCode.Conflict, "rebook_differs"), (changed.Status, changed.Code));
        Assert.Equal("rebook_differs", (await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "B", p, newId)).Code);   // no note is another request too
        Assert.Equal(HttpStatusCode.OK, (await Rebook(fl.OpG, id, 1, "GDC-CAST", D, "B", p, newId, "moved to B ")).Status);   // the trimmed note is the same
    }

    [Fact]
    public async Task R58_M5_a_page_after_the_first_reports_a_booking_corrected_back_into_the_queue_behind_its_cursor()
    {
        var D = new DateOnly(2033, 5, 4);
        await using var fl = await FloorAsync(D, "R58D", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1);
        var ids = new List<Guid>();
        for (var i = 0; i < 4; i++) { fl.Clock.Now = fl.Clock.Now.AddSeconds(1); ids.Add(await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p)); }
        // the first booking was returned before the verifier started
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, ids[0], 1, Decisions.Return, ReturnReasons.WrongQuantity)).Status);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        var day = $"shopId={fl.Gdc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var first = (await Get(fl.SupB, $"/api/register/review/summary?{day}")).Body;
        var since = first.GetProperty("readAt").GetString()!;
        var cursor = Cursor((await Get(fl.SupB, $"/api/register/submissions/{ids[2]}")).Body);   // page 1 ended at the 3rd booking
        var next = $"/api/register/review/summary?{day}&{cursor}&since={Uri.EscapeDataString(since)}";
        Assert.Equal(0, (await Get(fl.SupB, next)).Body.GetProperty("arrivedBehind").GetInt32());
        // the maker corrects the returned booking: it goes back to its old place, before the cursor, which the next page never shows
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        Assert.Equal(HttpStatusCode.OK, (await Read(await fl.OpG.PostAsJsonAsync($"/api/register/submissions/{ids[0]}/versions", new CorrectRequest(1, p with { Quantity = 2 }, "recount")))).Status);
        var page2 = (await Get(fl.SupB, next)).Body;
        Assert.Equal(1, page2.GetProperty("arrivedBehind").GetInt32());
        Assert.DoesNotContain(page2.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("entries").EnumerateArray()), e => e.GetProperty("submissionId").GetGuid() == ids[0]);
        // the counts say the same for any list (the amendments queue uses them)
        var behind = (await Get(fl.SupB, $"/api/register/submissions/counts?{day}&status=Submitted&order=oldest&enteredSince={Uri.EscapeDataString(since)}&{cursor.Replace("afterAt", "upToAt").Replace("afterId", "upToId")}")).Body;
        Assert.Equal(1, behind.EnumerateArray().Sum(c => c.GetProperty("count").GetInt32()));
        // a change after the cursor is not "behind": the next page shows it
        Assert.Equal(HttpStatusCode.OK, (await Read(await fl.OpG.PostAsJsonAsync($"/api/register/submissions/{ids[3]}/versions", new CorrectRequest(1, p with { Quantity = 3 }, "recount")))).Status);
        Assert.Equal(1, (await Get(fl.SupB, next)).Body.GetProperty("arrivedBehind").GetInt32());
    }

    [Fact]
    public async Task R58_M7_an_operator_corrects_an_entry_only_at_a_station_still_assigned_to_them()
    {
        var D = new DateOnly(2033, 5, 5);
        await using var fl = await FloorAsync(D, "R58E", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var p = Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, p);
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, id, 1, Decisions.Return, ReturnReasons.WrongQuantity)).Status);
        // the operator is moved to heat treatment only
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{fl.OpGId}/stations", new[] { "GDC-HT" })).StatusCode);
        var fix = await Read(await fl.OpG.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(1, p with { Quantity = 2 }, "recount")));
        Assert.Equal((HttpStatusCode.Forbidden, "station_not_assigned"), (fix.Status, fix.Code));
        Assert.Equal(1, (await Get(fl.SupA, $"/api/register/submissions/{id}")).Body.GetProperty("submission").GetProperty("currentVersion").GetInt32());
        // assigned again, the same correction is accepted
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{fl.OpGId}/stations", new[] { "GDC-CAST", "GDC-HT" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Read(await fl.OpG.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(1, p with { Quantity = 2 }, "recount")))).Status);
    }

    /// <summary>M6: an index named UX_RegisterDecisions_Signer that does not hold the one-signer rule (keyed on entry and version only,
    /// another filter, or disabled) is reported by readiness and rebuilt by db/20; after the repair a distinct verifier and approver
    /// sign the same version.</summary>
    [Fact]
    public async Task R58_M6_a_wrongly_defined_or_disabled_signer_index_is_reported_and_rebuilt_and_distinct_signers_then_sign()
    {
        if (SqlFixture.Server is null) return;
        var name = F.Prefix + "_Signer58";
        await using (var c = new SqlConnection(SqlFixture.Server)) { await c.OpenAsync(); await SqlFixture.Exec(c, $"CREATE DATABASE [{name}]"); }
        var cs = new SqlConnectionStringBuilder(SqlFixture.Server) { InitialCatalog = name }.ConnectionString;
        var readiness = (string)typeof(Quality.Api.Controllers.HealthController).GetField("RegisterGrantsSql", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        async Task<List<string>> Missing20(string? asUser = null)
        {
            var list = new List<string>();
            await using var c = new SqlConnection(cs); await c.OpenAsync();
            await using var cmd = new SqlCommand(asUser is null ? readiness : $"EXECUTE AS USER = N'{asUser}'; {readiness}; REVERT;", c);
            await using var rd = await cmd.ExecuteReaderAsync();
            while (await rd.ReadAsync()) if (rd.GetString(0).Contains("db/20", StringComparison.Ordinal)) list.Add(rd.GetString(0));
            return list;
        }
        const string signer = "qa.RegisterDecisions UX_RegisterDecisions_Signer (db/20)";
        try
        {
            await SqlFixture.RunScripts(cs, "01_master_schema", "03_seed_reference", "04_seed_phenomena", "08_upgrade_master_review_fixes", "11_upgrade_master_shifts_corrections",
                "13_upgrade_master_production_counts", "16_upgrade_master_login_known_clients", "17_upgrade_master_phenomenon_report_class", "18_upgrade_master_analysis_datasets",
                "19_upgrade_master_shopfloor_register", "20_upgrade_master_register_verification");
            Assert.Empty(await Missing20());
            var users = new List<int>();
            for (var i = 1; i <= 3; i++)
                users.Add(await SqlFixture.Scalar<int>(cs, $"INSERT qa.Users (EmployeeCode, Username, DisplayName, PasswordHash, RoleId) VALUES (N'SYN-R{i}', N'syn.r58.{i}', N'Synthetic {i}', N'x', (SELECT MIN(Id) FROM qa.Roles)); SELECT CAST(SCOPE_IDENTITY() AS int)"));
            var id = Guid.NewGuid();
            await SqlFixture.Scalar<int>(cs, """
                INSERT qa.RegisterSubmissions (SubmissionId, Kind, StationCode, ShopId, ProductionDate, ShiftCode, CreatedBy, CreatedAt, Status, CurrentVersion)
                    VALUES (@id, N'Rejection', N'GDC-CAST', (SELECT ShopId FROM qa.RegisterStations WHERE StationCode = N'GDC-CAST'), '2033-05-06', N'A', @maker, SYSUTCDATETIME(), N'Verified', 1);
                INSERT qa.RegisterVersions (SubmissionId, VersionNo, Payload, SubmittedBy, SubmittedAt) VALUES (@id, 1, N'{}', @maker, SYSUTCDATETIME());
                INSERT qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt) VALUES (@id, 1, N'Verify', @v, SYSUTCDATETIME());
                SELECT 1
                """, ("@id", id), ("@maker", users[0]), ("@v", users[1]));
            Task<int> Approve() => SqlFixture.Scalar<int>(cs, "INSERT qa.RegisterDecisions (SubmissionId, VersionNo, Decision, DecidedBy, DecidedAt, Signature) VALUES (@id, 1, N'Approve', @a, SYSUTCDATETIME(), REPLICATE('0', 64)); SELECT 1", ("@id", id), ("@a", users[2]));

            // the same name keyed on entry and version only: one Verify blocks every Approve of that version
            await SqlFixture.Scalar<int>(cs, "DROP INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions; CREATE UNIQUE INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions (SubmissionId, VersionNo) WHERE Decision IN (N'Verify', N'Approve'); SELECT 1");
            Assert.Equal([signer], await Missing20());   // before R58 readiness passed (unique and filtered)
            Assert.Equal(2601, (await Assert.ThrowsAsync<SqlException>(Approve)).Number);   // a distinct approver is refused by the wrong index
            await SqlFixture.RunScripts(cs, "20_upgrade_master_register_verification");
            Assert.Empty(await Missing20());
            Assert.Equal("SubmissionId,VersionNo,DecidedBy", await SqlFixture.Scalar<string>(cs, """
                SELECT STRING_AGG(c.name, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE i.name = N'UX_RegisterDecisions_Signer' AND ic.key_ordinal > 0
                """));
            // after the repair a distinct verifier and approver sign the same version; the verifier cannot also approve
            Assert.Equal(1, await Approve());
            Assert.Equal(2, await SqlFixture.Scalar<int>(cs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id", ("@id", id)));

            // keys in another order, a filter on Approve only, and a disabled index are each reported and rebuilt
            foreach (var wrong in new[]
            {
                "DROP INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions; CREATE UNIQUE INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions (DecidedBy, SubmissionId, VersionNo) WHERE Decision IN (N'Verify', N'Approve')",
                "DROP INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions; CREATE UNIQUE INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions (SubmissionId, VersionNo, DecidedBy) WHERE Decision = N'Approve'",
                "ALTER INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions DISABLE",
            })
            {
                await SqlFixture.Scalar<int>(cs, wrong + "; SELECT 1");
                Assert.Equal([signer], await Missing20());
                await SqlFixture.RunScripts(cs, "20_upgrade_master_register_verification");
                Assert.Empty(await Missing20());
            }
            // a filter written the other way round holds the same rule and is kept as it is
            await SqlFixture.Scalar<int>(cs, "DROP INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions; CREATE UNIQUE INDEX UX_RegisterDecisions_Signer ON qa.RegisterDecisions (SubmissionId, VersionNo, DecidedBy) WHERE Decision IN (N'Approve', N'Verify'); SELECT 1");
            Assert.Empty(await Missing20());

            // the API login reads the filter only with VIEW DEFINITION on the table (db/15): without it the filter reads as NULL and
            // even a correct index is reported, so readiness tells the plant to rerun db/15 rather than pass or fail silently
            await SqlFixture.Scalar<int>(cs, "CREATE USER syn_r58_reader WITHOUT LOGIN; GRANT SELECT, INSERT ON qa.RegisterDecisions TO syn_r58_reader; SELECT 1");
            Assert.Equal([signer], await Missing20("syn_r58_reader"));
            await SqlFixture.Scalar<int>(cs, "GRANT VIEW DEFINITION ON qa.RegisterDecisions TO syn_r58_reader; SELECT 1");
            Assert.Empty(await Missing20("syn_r58_reader"));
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
