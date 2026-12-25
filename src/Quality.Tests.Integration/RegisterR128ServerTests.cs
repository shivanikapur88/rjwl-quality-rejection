using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R128: the server corrections found in our own check of R127 (shifts not started, whose shops a report shows, dates at the
/// edge of the calendar, long texts, answers and their headers, the administration record). Synthetic entries only.</summary>
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R128_D5_nothing_is_booked_or_closed_in_a_shift_that_has_not_started()
    {
        var d = new DateOnly(2037, 3, 3); await using var f = await FloorAsync(d, "R128F", 2, false);   // 06:30 in the plant: shift A runs, B starts at 14:00
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start A");
        var p = Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", null, f.Model, f.Die1);
        // signing in early is allowed; a booking waits for the shift
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "B", f.M1), "early start of B"); var id = Guid.NewGuid();
        Is(HttpStatusCode.BadRequest, "shift_not_begun", await Submit(f.OpM, "MC-LINE", d, "B", RegisterKinds.Rejection, p, id), "a reject of B before 14:00");
        Is(HttpStatusCode.BadRequest, "shift_not_begun", await Submit(f.OpM, "MC-LINE", d, "B", RegisterKinds.Production, Prod(f.M1, 40, f.Model, f.Die1)), "a count of B before 14:00");
        Assert.Equal(0, await Count("SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", id));
        Task<Res> Close(DateOnly day, string shift) => Post(f.SupA, "/api/register/shifts/close", new { shopId = f.Cnc, productionDate = day, shiftCode = shift, app = RegisterApp.Current });
        Is(HttpStatusCode.BadRequest, "shift_not_begun", await Close(d.AddDays(1), "A"), "closing tomorrow"); Is(HttpStatusCode.BadRequest, "shift_unknown", await Close(d, "Z9"), "closing a shift that does not exist");
        f.Clock.Now = f.Clock.Now.AddHours(7).AddMinutes(30);   // 14:00
        Is(HttpStatusCode.Created, null, await Submit(f.OpM, "MC-LINE", d, "B", RegisterKinds.Rejection, p, id), "the same reject at 14:00");
    }

    [Fact]
    public async Task R128_D6_the_rejection_sheets_show_a_section_incharge_their_own_shops()
    {
        var d = new DateOnly(2037, 3, 4); await using var f = await FloorAsync(d, "R128G", 2, false);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); Is(HttpStatusCode.OK, null, await Start(f.OpG, "GDC-CAST", d, "A", f.G1), "start casting");
        await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, Rej(f.M1, RejectCategory.MR, "MC", "MC", 7, "CHATTERING", null, f.Model, f.Die1));
        await Posted(f, f.OpG, "GDC-CAST", d, RegisterKinds.Rejection, Rej(f.G1, RejectCategory.Casting, "GDC", "GDC", 3, "Cold Shot", null, f.Model, f.Die1));
        await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", null, f.Model, f.Die1));   // still waiting, at machining
        var one = await F.CreateUserAsync("Supervisor", "GDC"); var gdc = ClientFor(f.App, await F.LoginAsync(one.Username, one.Password));
        var url = $"/api/register/sheets/views?from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}";
        static int Wheels(Res r) => r.Body.GetProperty("views").EnumerateArray().Sum(v => v.GetProperty("totalRow").GetProperty("total").GetProperty("qty").GetInt32());
        static string[] Said(Res r, string list) => r.Body.GetProperty(list).EnumerateArray().Select(x => x.GetString()!).ToArray();
        var all = await Get(f.Pqm, url); var own = await Get(gdc, url); Is(HttpStatusCode.OK, null, all, "HOD"); Is(HttpStatusCode.OK, null, own, "casting incharge");
        Assert.Equal((10, 3), (Wheels(all), Wheels(own)));
        Assert.Contains(RegisterSheetsService.OwnShopsOnly, Said(own, "notes")); Assert.DoesNotContain(RegisterSheetsService.OwnShopsOnly, Said(all, "notes"));
        Assert.Contains(Said(all, "unresolved"), x => x.Contains("pending for verification")); Assert.DoesNotContain(Said(own, "unresolved"), x => x.Contains("pending for verification"));
    }

    [Fact]
    public async Task R128_L_requests_at_the_edge_are_refused_by_name_and_answers_stay_private()
    {
        var d = new DateOnly(2037, 3, 5); await using var f = await FloorAsync(d, "R128H", 2, false);
        foreach (var day in new[] { "0001-01-01", "9999-12-31" })
            foreach (var url in new[] { $"context?date={day}", $"reports/morning?date={day}", $"reports/period?from={day}&to={day}", $"reports/shift-map?from={day}&to={day}", $"sheets/views?from={day}&to={day}",
                         $"submissions?from={day}&to={day}", $"review/rows?from={day}&to={day}", $"shifts/handover?shopId={f.Cnc}&productionDate={day}&shiftCode=A", $"reports/period?from=2037-03-05&to=2037-03-05&asOf={day}T00:00:00Z" })
                Is(HttpStatusCode.BadRequest, "date_out_of_bounds", await Get(f.Pqm, "/api/register/" + url), url);
        foreach (var month in new[] { "9999-12", "0001-01" })
            foreach (var url in new[] { $"export/dpr?month={month}", $"reports/management?month={month}&shift=A", $"reconciliations?month={month}" }) Is(HttpStatusCode.BadRequest, "date_out_of_bounds", await Get(f.Pqm, "/api/register/" + url), url);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start");
        var p = Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", null, f.Model, f.Die1);
        Is(HttpStatusCode.BadRequest, "date_out_of_bounds", await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p with { CastingDate = DateOnly.MinValue }), "casting date 0001");
        Is(HttpStatusCode.BadRequest, "date_out_of_bounds", await Submit(f.OpM, "MC-LINE", DateOnly.MaxValue, "A", RegisterKinds.Rejection, p), "production day 9999");
        // texts have the form's own limits
        Is(HttpStatusCode.BadRequest, "invalid_entry", await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p with { Remarks = new string('x', 501) }), "long remarks");
        Is(HttpStatusCode.Created, null, await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p with { Remarks = new string('x', 500) }), "remarks of 500");
        Is(HttpStatusCode.BadRequest, "invalid_entry", await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p with { WheelId = new string('x', 5000) }), "long wheel number");
        var booked = await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, p);
        Is(HttpStatusCode.BadRequest, "note_too_long", await Submit(f.SupA, "MC-LINE", d, "A", RegisterKinds.Rejection, p, amends: booked, reversal: true, reason: new string('x', 501)), "long reason");
        Is(HttpStatusCode.BadRequest, "reversal_target_required", await Submit(f.SupA, "MC-LINE", d, "A", RegisterKinds.Rejection, p, reversal: true, reason: "nothing named"), "a cancellation of nothing");
        // an empty row, and a value of the wrong type: the field is named, the program's own names are not
        Is(HttpStatusCode.BadRequest, "rows_invalid", await Read(await f.Admin.PostAsync("/api/register/admin/dies", new StringContent("[null]", Encoding.UTF8, "application/json"))), "an empty row");
        foreach (var body in new[] { "{\"submissionId\":\"x\"}", "{\"productionDate\":5}", "[]", "{" })
        {
            var r = await Read(await f.OpM.PostAsync("/api/register/submissions", new StringContent(body, Encoding.UTF8, "application/json"))); Is(HttpStatusCode.BadRequest, "validation", r, body);
            Assert.DoesNotContain("Quality.", r.Body.GetRawText()); Assert.DoesNotContain("System.", r.Body.GetRawText());
        }
        // answers are not kept by a browser
        foreach (var url in new[] { "/api/register/context", "/api/register/models", "/api/register/submissions", "/api/health", $"/api/register/submissions/{Guid.NewGuid()}" })
        {
            var r = await f.Pqm.GetAsync(url); Assert.True(r.Headers.CacheControl?.NoStore, url); Assert.Equal("nosniff", Assert.Single(r.Headers.GetValues("X-Content-Type-Options")));
        }
        // somebody who may not reconcile is refused before the workbook is read: the body here is not even a form
        var upload = new ByteArrayContent(new byte[1024]); upload.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=none");
        Is(HttpStatusCode.Forbidden, "not_reconciler", await Read(await f.OpM.PostAsync("/api/register/reconcile", upload)), "a maker's workbook");
    }

    [Fact]
    public async Task R128_L7_who_may_book_and_which_dies_exist_leave_a_record()
    {
        var d = new DateOnly(2037, 3, 6); await using var f = await FloorAsync(d, "R128I", 2, false);
        Task<int> Records(string action, string id) => SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.AuditLog a JOIN qa.Users u ON u.Id = a.UserId WHERE a.Action = @a AND ISNULL(a.EntityId, '') = @i AND u.RoleId = (SELECT Id FROM qa.Roles WHERE RoleName = N'Administrator')", ("@a", action), ("@i", id));
        Assert.Equal(1, await Records("MAKER_STATIONS_SET", f.OpGId.ToString()));   // set when the floor was made
        foreach (var codes in new[] { new[] { "GDC-CAST" }, ["GDC-CAST"] }) Assert.Equal(HttpStatusCode.NoContent, (await f.Admin.PutAsJsonAsync($"/api/register/admin/users/{f.OpGId}/stations", codes)).StatusCode);
        Assert.Equal(2, await Records("MAKER_STATIONS_SET", f.OpGId.ToString()));   // one change; setting the same list again is none
        var dies = await Records("DIES_ADDED", "");
        foreach (var on in new[] { false, false, true }) Assert.Equal(HttpStatusCode.NoContent, (await f.Admin.PutAsJsonAsync($"/api/register/admin/dies/{f.Die2}/active", new { isActive = on })).StatusCode);
        Assert.Equal((1, 1), (await Records("DIE_DEACTIVATED", f.Die2.ToString()), await Records("DIE_ACTIVATED", f.Die2.ToString())));
        Assert.Equal(HttpStatusCode.NotFound, (await f.Admin.PutAsJsonAsync("/api/register/admin/dies/99999999/active", new { isActive = true })).StatusCode);
        foreach (var _ in new[] { 1, 2 }) Assert.Equal(HttpStatusCode.OK, (await f.Admin.PostAsJsonAsync("/api/register/admin/dies", new[] { new DieMasterRow("SYN-MODEL-R128I", "S9") })).StatusCode);
        Assert.Equal(dies + 1, await Records("DIES_ADDED", ""));
    }
}
