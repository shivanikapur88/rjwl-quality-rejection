using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R59 part 2: the six booking points, the revised rejection sheets and the rework matrix through the API, on the synthetic
/// catalogue (db/seed/register_catalogue_synthetic.sql: invented operations and phenomena). Synthetic accounts and data only.
/// </summary>
public sealed partial class RegisterTests
{
    private static RegisterPayload Matrix(string group, string point, string op, string phenomenon, int operations, int? model = null, string? where = null) =>
        new() { ReworkStage = group, BookingPoint = point, ReworkOperation = op, Defect = phenomenon, Operations = operations, ModelId = model, WorkLocation = where };

    private static string Title(Res r) => r.Body.GetProperty("title").GetString() ?? "";

    [Fact]
    public async Task R59_B1_matrix_rework_is_checked_point_to_operation_to_phenomenon_and_can_be_corrected()
    {
        var D = new DateOnly(2034, 2, 1);
        await using var fl = await FloorAsync(D, "R59G");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        async Task<Res> Book(RegisterPayload p, string kind = RegisterKinds.Rework) => await Submit(fl.OpM, "MC-LINE", D, "A", kind, p);

        // the station's booking points are 3A (MR, SETTING; rework group 3A) and 3B (CRAM; rework group 3B–4)
        var wrongPhenomenon = await Book(Matrix("G3B4", "3B", "WELD", "Fill fault 1", 1));
        Assert.Equal("invalid_entry", wrongPhenomenon.Code);
        Assert.Contains("is not a phenomenon of Welding in the G3B4 matrix", Title(wrongPhenomenon));
        var wrongGroup = await Book(Matrix("G3B4", "3A", "WELD", "Weld fault 2", 1));
        Assert.Contains("Booking point 3A books rework of group G3A, not G3B4", Title(wrongGroup));
        var otherStation = await Book(Matrix("G5", "5", "WELD", "Weld fault 2", 1));
        Assert.Contains("Booking point 5 (FI CRAM) is not booked at this station", Title(otherStation));
        var noOperation = await Book(Matrix("G3A", "3A", "WELD", "Weld fault 2", 1));
        Assert.Contains("This rework operation is not in the G3A matrix", Title(noOperation));
        var noCount = await Book(Matrix("G3B4", "3B", "WELD", "Weld fault 2", 0));
        Assert.Contains("how many operations", Title(noCount));
        var badPlace = await Book(Matrix("G3B4", "3B", "WELD", "Weld fault 2", 1, where: "ROOF"));
        Assert.Contains("Choose where the rework was done", Title(badPlace));

        // rejects: the stage's own list (Porosity is retired from Machining CRAM) and the booking point of stage and category
        var retired = await Book(Rej(fl.M1, RejectCategory.CRAM, "MC", "GDC", 1, "POROSITY", model: fl.Model, die: fl.Die1), RegisterKinds.Rejection);
        Assert.Equal("invalid_entry", retired.Code);
        Assert.Contains("was retired from the", Title(retired));
        var wrongPoint = await Book(Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model) with { BookingPoint = "3B" }, RegisterKinds.Rejection);
        Assert.Contains("A MR reject at MC is booked at booking point 3A, not 3B", Title(wrongPoint));
        Assert.Equal(HttpStatusCode.Created, (await Book(Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model) with { BookingPoint = "3A", CatalogueVersion = 59 }, RegisterKinds.Rejection)).Status);

        // a good booking: two welds at 3B; returned for the wrong phenomenon and corrected to three welds of another fault
        var ok = await Book(Matrix("G3B4", "3B", "WELD", "Weld fault 2", 2, fl.Model, Stages.Machining) with { CatalogueVersion = 59 });
        Assert.Equal(HttpStatusCode.Created, ok.Status);
        var ret = await DecideWhy(fl.SupA, ok.Id, 1, Decisions.Return, ReturnReasons.WrongQuantity, "wrong weld fault");
        Assert.True(ret.Status == HttpStatusCode.OK, ret.ToString());
        var corrected = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{ok.Id}/versions", new CorrectRequest(1, Matrix("G3B4", "3B", "WELD", "Weld fault 3", 3, fl.Model), "wrong fault")));
        Assert.True(corrected.Status == HttpStatusCode.OK, corrected.ToString());
        var versions = (await Get(fl.OpM, $"/api/register/submissions/{ok.Id}")).Body.GetProperty("submission").GetProperty("versions");
        Assert.Equal(("Weld fault 2", 2), (versions[0].GetProperty("payload").GetProperty("defect").GetString(), versions[0].GetProperty("payload").GetProperty("operations").GetInt32()));
        Assert.Equal(("Weld fault 3", 3, "3B"), (versions[1].GetProperty("payload").GetProperty("defect").GetString(), versions[1].GetProperty("payload").GetProperty("operations").GetInt32(),
            versions[1].GetProperty("payload").GetProperty("bookingPoint").GetString()));

        // the reviewer's summary by review group: the machining bookings belong to MR+CRAM, none to PT+FI; an unknown group is refused
        async Task<Res> Summary(string group) => await Get(fl.SupA, $"/api/register/review/summary?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&status=Submitted&reviewGroup={Uri.EscapeDataString(group)}");
        var mc = await Summary("MR+CRAM");
        Assert.Equal(HttpStatusCode.OK, mc.Status);
        var points = mc.Body.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("bookingPoint").GetString()).ToHashSet();
        Assert.Equal(new HashSet<string?> { "3A", "3B" }, points);
        Assert.Empty((await Summary("PT+FI")).Body.GetProperty("groups").EnumerateArray());
        var unknown = await Summary("NOPE");
        Assert.Equal((HttpStatusCode.BadRequest, "review_group_invalid"), (unknown.Status, unknown.Code));

        // the screen's layout comes with the context: six booking points, three review groups, four rework groups
        var layout = (await Get(fl.OpM, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context").GetProperty("layout");
        Assert.Equal(["1", "2", "3A", "3B", "4", "5"], layout.GetProperty("bookingPoints").EnumerateArray().Select(p => p.GetProperty("code").GetString()).ToArray());
        Assert.Equal(3, layout.GetProperty("reviewGroups").GetArrayLength());
        Assert.Equal(["G12", "G3A", "G3B4", "G5"], layout.GetProperty("reworkGroups").EnumerateArray().Select(p => p.GetProperty("code").GetString()).ToArray());
    }

    [Fact]
    public async Task R59_B2_the_sheet_views_are_incomplete_while_bookings_wait_and_complete_once_approved()
    {
        var D = new DateOnly(2034, 2, 3);
        await using var fl = await FloorAsync(D, "R59H");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 2, "CHATTERING", model: fl.Model));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.Setting, "MC", "MC", 1, model: fl.Model));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.CRAM, "MC", "GDC", 1, "AIR LEAKAGE", model: fl.Model, die: fl.Die1));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 1", 2, fl.Model));
        var url = $"/api/register/sheets/views?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";

        // who may read: Quality Managers, Management and the administrator; not an operator; up to 31 days
        Assert.Equal((HttpStatusCode.Forbidden, "not_sheet_reader"), ((await Get(fl.OpM, url)).Status, (await Get(fl.OpM, url)).Code));
        var tooLong = await Get(fl.Mgmt, $"/api/register/sheets/views?from={D:yyyy-MM-dd}&to={D.AddDays(40):yyyy-MM-dd}");
        Assert.Equal((HttpStatusCode.BadRequest, "range_invalid"), (tooLong.Status, tooLong.Code));

        // four bookings await approval (one level): incomplete, and only that waiting count is named, once
        var waiting = await Get(fl.Mgmt, url);
        Assert.Equal(HttpStatusCode.OK, waiting.Status);
        Assert.Equal("incomplete", waiting.Body.GetProperty("status").GetString());
        Assert.Equal(["4 bookings awaiting approval"], waiting.Body.GetProperty("unresolved").EnumerateArray().Select(u => u.GetString()).ToArray());

        await ApproveAll(fl.SupA, fl.Cnc, D, "A");
        var done = (await Get(fl.Pqm, url)).Body;
        // R60 (Astra R59 M4): the stage sheets agree, but the leak line differs and WELD has no DPR column yet, so the range is
        // "awaiting_reconciliation", not "complete"; the three checks are reported apart
        Assert.Equal("awaiting_reconciliation", done.GetProperty("status").GetString());
        var chk = done.GetProperty("checks");
        Assert.Equal(("agree", "differs", "unmapped"), (chk.GetProperty("stageSheets").GetString(), chk.GetProperty("leak").GetString(), chk.GetProperty("dprCoverage").GetString()));
        var views = done.GetProperty("views").EnumerateArray().ToDictionary(v => v.GetProperty("point").GetString()!);
        Assert.Equal(["1", "2", "3A", "3B", "4", "5"], views.Keys.Order().ToArray());
        // MR sheet: R59 revised, SETTING is usage and adds 0, so the Total is the MR 2; the CRAM sheet holds the air leakage
        Assert.Equal(2, views["3A"].GetProperty("totalRow").GetProperty("total").GetProperty("qty").GetInt32());
        Assert.True(views["3A"].GetProperty("hasSetting").GetBoolean());
        Assert.Equal(1, views["3B"].GetProperty("totalRow").GetProperty("total").GetProperty("qty").GetInt32());
        // the rework report counts operations beside bookings
        var weld = done.GetProperty("rework").EnumerateArray().Single(r => r.GetProperty("operation").GetString() == "WELD");
        Assert.Equal(("3B", 2, 1), (weld.GetProperty("bookingPoint").GetString(), weld.GetProperty("operations").GetInt32(), weld.GetProperty("bookings").GetInt32()));
        // the bridge agrees on every line for a clean day; the Air Leakage booking has no leak-tester record here, so the R59 revised
        // reconciliation line flags it (a note) without making the sheets incomplete
        Assert.All(done.GetProperty("bridge").EnumerateArray().Where(b => b.GetProperty("measure").GetString() != LeakRule.Measure),
            b => Assert.True(b.GetProperty("agrees").GetBoolean(), b.GetProperty("measure").GetString()));
        Assert.False(done.GetProperty("bridge").EnumerateArray().Single(b => b.GetProperty("measure").GetString() == LeakRule.Measure).GetProperty("agrees").GetBoolean());
        Assert.Empty(done.GetProperty("unresolved").EnumerateArray().Where(u => !u.GetString()!.StartsWith("Awaiting ")));
    }

    [Fact]
    public async Task R59_B3_db22_adds_Post_Operations_and_the_catalogue_seed_is_idempotent()
    {
        var po = await SqlFixture.Rows(F.MasterCs, "SELECT Stage, Kinds FROM qa.RegisterStations WHERE StationCode = 'PO-INSP'");
        Assert.Equal(("PO", "Rejection,Rework,Transfer"), ((string)Assert.Single(po)[0], (string)po[0][1]));
        foreach (var st in new[] { "GDC-CAST", "MC-LINE", "PT-INSP", "FI-INSP" })
            Assert.Contains("Rework", await SqlFixture.Scalar<string>(F.MasterCs, "SELECT Kinds FROM qa.RegisterStations WHERE StationCode = @s", ("@s", st)));
        const string Census = "SELECT CONCAT(COUNT(*), '/', SUM(CASE WHEN IsActive = 1 THEN 1 ELSE 0 END), '/', COUNT(DISTINCT StableKey), '/', MAX(CatalogueVersion)) FROM qa.RegisterDefects";
        var before = await SqlFixture.Scalar<string>(F.MasterCs, Census);
        await SqlFixture.RunScripts(F.MasterCs, "22_upgrade_master_register_r59", "seed/register_catalogue_synthetic");
        Assert.Equal(before, await SqlFixture.Scalar<string>(F.MasterCs, Census));
        Assert.StartsWith("231/221/", before);
    }

    [Fact]
    public async Task R59_B4_two_level_repeated_work_is_returned_corrected_to_one_operation_verified_and_approved_at_that_version()
    {
        // Section 9 test 7: two operations in one booking; the Section Incharge returns it, the maker corrects it to one; the
        // corrected version is verified and the HOD approves that exact version; the rework report shows one; the history keeps both
        var D = new DateOnly(2034, 2, 5);
        await using var fl = await FloorAsync(D, "R59K", levels: 2);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var id = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", 2, fl.Model, Stages.Machining));
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(fl.SupA, id, 1, Decisions.Return, ReturnReasons.WrongQuantity, "one weld, not two")).Status);
        var fixedV = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{id}/versions", new CorrectRequest(1, Matrix("G3B4", "3B", "MACHINING", "Machining fault 1", 1, fl.Model, Stages.Machining), "one weld")));
        Assert.True(fixedV.Status == HttpStatusCode.OK, fixedV.ToString());
        // the HOD cannot approve before verification, nor approve the version that was returned
        Assert.NotEqual(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 2, Decisions.Approve)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, id, 2, Decisions.Verify)).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 1, Decisions.Approve)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, id, 2, Decisions.Approve)).Status);

        var s = (await Get(fl.OpM, $"/api/register/submissions/{id}")).Body.GetProperty("submission");
        Assert.Equal((SubmissionStatus.Approved, 2), (s.GetProperty("status").GetString(), s.GetProperty("currentVersion").GetInt32()));
        Assert.Equal([2, 1], s.GetProperty("versions").EnumerateArray().Select(v => v.GetProperty("payload").GetProperty("operations").GetInt32()).ToArray());
        Assert.Equal([(Decisions.Return, 1), (Decisions.Verify, 2), (Decisions.Approve, 2)],
            s.GetProperty("decisions").EnumerateArray().Select(d => (d.GetProperty("decision").GetString(), d.GetProperty("versionNo").GetInt32())).ToArray());

        var views = (await Get(fl.Pqm, $"/api/register/sheets/views?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body;
        // R60 (Astra R59 M4): the sheets agree; the one MACHINING operation (R74: welding is one per booking, so this two-operation story uses machining) has no DPR column yet, so the range awaits reconciliation
        Assert.Equal("awaiting_reconciliation", views.GetProperty("status").GetString());
        var chk = views.GetProperty("checks");
        Assert.Equal(("agree", "agree", "unmapped", 1), (chk.GetProperty("stageSheets").GetString(), chk.GetProperty("leak").GetString(),
            chk.GetProperty("dprCoverage").GetString(), chk.GetProperty("unmappedOperations").GetInt32()));
        var weld = views.GetProperty("rework").EnumerateArray().Single(r => r.GetProperty("operation").GetString() == "MACHINING");
        Assert.Equal(("3B", 1, 1), (weld.GetProperty("bookingPoint").GetString(), weld.GetProperty("operations").GetInt32(), weld.GetProperty("bookings").GetInt32()));
    }
}
