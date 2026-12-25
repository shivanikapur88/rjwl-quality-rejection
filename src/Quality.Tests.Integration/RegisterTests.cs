using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Quality.Core.Dtos;
using Quality.Core.Register;

namespace Quality.Tests.Integration;

[CollectionDefinition("Register", DisableParallelization = true)]
public sealed class RegisterCollection;

/// <summary>
/// The shop-floor register (db/19) through the real API and the low-privilege SQL login, with SYNTHETIC data only. The API runs
/// on a fixed clock in 2031 so its production days never meet another suite's; the collection runs alone because every
/// shop-shift's roster includes every machine in service, and a machine created by a parallel test would change it.
/// </summary>
[Collection("Register")]
public sealed partial class RegisterTests(SqlFixture f) : SqlTest(f)
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record Res(HttpStatusCode Status, JsonElement Body)
    {
        public string? Code => Body.ValueKind == JsonValueKind.Object && Body.TryGetProperty("code", out var c) ? c.GetString() : null;
        public Guid Id => Body.GetProperty("submission").GetProperty("submissionId").GetGuid();
        public override string ToString() => $"{(int)Status} {Body}";
    }

    /// <summary>One synthetic plant: operators, supervisors, the plant QM, management, two machines, and the API on a fixed clock.</summary>
    private sealed class Floor : IAsyncDisposable
    {
        public required WebApplicationFactory<Program> App; public required Clock Clock;
        public required Dictionary<string, ShopDto> Shops;
        public required HttpClient Admin, OpG, OpM, SupA, SupB, Pqm, Mgmt;
        public required int OpGId, OpMId, SupAId, SupBId, PqmId;
        public required int G1, M1;
        public required int Model, Die1, Die2;   // a synthetic model with dies (cavities) S1 and S2
        public DateOnly Today => DateOnly.FromDateTime(Clock.Now.UtcDateTime);
        /// <summary>R83 follow-up: the configuration and the people of this floor, so the same floor can be served again under other
        /// settings (records booked under an earlier rule are then "older records" for the new one).</summary>
        public required IDictionary<string, string?> Cfg; public required Dictionary<string, (int Id, string Username, string Password)> People;
        public int Gdc => Shops["GDC"].Id; public int Cnc => Shops["CNC"].Id;
        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    private static async Task<Res> Read(HttpResponseMessage r)
    {
        var s = await r.Content.ReadAsStringAsync();
        return new Res(r.StatusCode, string.IsNullOrWhiteSpace(s) ? default : JsonDocument.Parse(s).RootElement.Clone());
    }

    private HttpClient ClientFor(WebApplicationFactory<Program> app, string token)
    {
        var c = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    /// <param name="plantPunch">R59 revised: the plant's punch rules of 7 Dec (one wheel per punch; MR and CRAM need the cavity; a leak-test
    /// reject is never retested), which
    /// the API turns on with two levels. Tests written before them book several wheels in one punch to exercise the review workflow,
    /// so they keep the earlier punch rules (false); the tests of the punch rules pass true; the end-to-end run uses the API default.</param>
    private async Task<Floor> FloorAsync(DateOnly day, string tag, int levels = 1, bool plantPunch = false, IDictionary<string, string?>? extra = null, Action<IServiceCollection>? services = null)
    {
        var clock = new Clock(new DateTimeOffset(day.ToDateTime(new TimeOnly(1, 0)), TimeSpan.Zero));
        var cfg = new Dictionary<string, string?> { ["Register:SyntheticData"] = "true", ["Register:Enabled"] = "true", ["Register:ApprovalLevels"] = levels.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Register:OneWheelPerPunch"] = plantPunch ? "true" : "false", ["Register:CavityRequired"] = plantPunch ? "true" : "false",
            ["Register:LeakNoRetest"] = plantPunch ? "true" : "false" };
        foreach (var (k, v) in extra ?? new Dictionary<string, string?>()) cfg[k] = v;
        var app = F.CreateFactory(cfg)
            .WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock); services?.Invoke(s); }));
        var admin = ClientFor(app, await F.AdminTokenAsync());
        var opG = await F.CreateUserAsync("QualityInspector", "GDC");
        var opM = await F.CreateUserAsync("QualityInspector", "CNC");
        var supA = await F.CreateUserAsync("Supervisor", "GDC", "CNC");
        var supB = await F.CreateUserAsync("Supervisor", "GDC", "CNC");
        var pqm = await F.CreateUserAsync("PlantQualityManager", "GDC", "CNC", "PRE", "FINAL");
        var mgmt = await F.CreateUserAsync("Management", "GDC", "CNC", "PRE", "FINAL");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/register/admin/users/{opG.Id}/stations", new[] { "GDC-CAST", "GDC-HT" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync($"/api/register/admin/users/{opM.Id}/stations", new[] { "MC-LINE", "MC-WIP", "LEAK", "REWORK" })).StatusCode);
        var shops = await F.ShopsAsync();
        async Task<int> Machine(string shop, string code)
        {
            var r = await admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(shops[shop].Id, code, "SYNTHETIC " + code, true));
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        }
        var g1 = await Machine("GDC", $"SYN-G-{tag}"); var m1 = await Machine("CNC", $"SYN-M-{tag}");
        var load = await admin.PostAsJsonAsync("/api/register/admin/dies", new[] { new DieMasterRow($"SYN-MODEL-{tag}", "S1"), new DieMasterRow($"SYN-MODEL-{tag}", "S2") });
        Assert.Equal(HttpStatusCode.OK, load.StatusCode);
        var model = (await admin.GetFromJsonAsync<JsonElement>("/api/register/models")).EnumerateArray().Single(x => x.GetProperty("modelName").GetString() == $"SYN-MODEL-{tag}");
        var dies = model.GetProperty("dies").EnumerateArray().Select(d => d.GetProperty("id").GetInt32()).ToList();
        async Task<HttpClient> C((int Id, string Username, string Password) u) => ClientFor(app, await F.LoginAsync(u.Username, u.Password));
        return new Floor
        {
            App = app, Clock = clock, Shops = shops, Admin = admin, OpG = await C(opG), OpM = await C(opM), SupA = await C(supA), SupB = await C(supB), Pqm = await C(pqm), Mgmt = await C(mgmt),
            OpGId = opG.Id, OpMId = opM.Id, SupAId = supA.Id, SupBId = supB.Id, PqmId = pqm.Id, G1 = g1, M1 = m1,
            Model = model.GetProperty("id").GetInt32(), Die1 = dies[0], Die2 = dies[1],
            Cfg = cfg, People = new() { ["OpM"] = opM, ["SupA"] = supA, ["SupB"] = supB, ["Pqm"] = pqm, ["OpG"] = opG },
        };
    }

    /// <summary>R83 follow-up: the same synthetic floor (database, people, clock) served by a second API under changed settings; the
    /// clients are signed in to that API. The caller disposes the returned factory.</summary>
    private async Task<(WebApplicationFactory<Program> App, Func<string, Task<HttpClient>> As)> SameFloorAsync(Floor fl, IDictionary<string, string?> changes, Action<IServiceCollection>? configure = null)
    {
        var cfg = new Dictionary<string, string?>(fl.Cfg);
        foreach (var (k, v) in changes) cfg[k] = v;
        var app = F.CreateFactory(cfg).WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(fl.Clock); configure?.Invoke(s); }));
        async Task<HttpClient> As(string who) { var u = fl.People[who]; return ClientFor(app, await F.LoginAsync(u.Username, u.Password)); }
        return (app, As);
    }

    // ---------- API helpers ----------
    /// <summary>Test databases only: the stations are shared by every test of a run, and a machine's first placement reaches back
    /// to before it was made, so a test that maps machines removes its map history afterwards (the append-only trigger is lifted
    /// for that one statement; the plant database never does this).</summary>
    private Task<int> ForgetStationMapAsync() => SqlFixture.Scalar<int>(F.MasterCs,
        "DISABLE TRIGGER qa.TR_RegisterStationMachineHistory_AppendOnly ON qa.RegisterStationMachineHistory; DELETE qa.RegisterStationMachineHistory; " +
        "ENABLE TRIGGER qa.TR_RegisterStationMachineHistory_AppendOnly ON qa.RegisterStationMachineHistory; SELECT 1");

    private static async Task<Res> Start(HttpClient c, string? station, DateOnly d, string shift, params int[] machines) =>
        await Read(await c.PostAsJsonAsync("/api/register/shift/start", new { stationCode = station, productionDate = d, shiftCode = shift, machineIds = machines, app = RegisterApp.Current }));

    private static async Task<Res> StartQm(HttpClient c, int shopId, DateOnly d, string shift) =>
        await Read(await c.PostAsJsonAsync("/api/register/shift/start", new { shopId, productionDate = d, shiftCode = shift, app = RegisterApp.Current }));

    private static async Task<Res> Submit(HttpClient c, string station, DateOnly d, string shift, string kind, RegisterPayload p, Guid? id = null, Guid? amends = null, bool reversal = false, string? reason = null,
        Guid? replaces = null, int? app = RegisterApp.Current, Guid? attempt = null, Guid? stint = null, DateTimeOffset? queuedAt = null) =>
        await Read(await c.PostAsJsonAsync("/api/register/submissions", new SubmitRequest(id ?? Guid.NewGuid(), kind, station, d, shift, p, amends, reversal, reason, replaces, app, attempt, stint, Queued: queuedAt.HasValue, SavedAtUtc: queuedAt)));

    private static async Task<Res> Decide(HttpClient c, Guid id, int version, string decision, string? note = null, Guid? dup = null) =>
        await Read(await c.PostAsJsonAsync($"/api/register/submissions/{id}/decision", new DecideRequest(version, decision, note, dup)));

    private static async Task<Res> Get(HttpClient c, string url) => await Read(await c.GetAsync(url));

    private static RegisterPayload Prod(int machine, int? n, int? model = null, int? die = null) => new() { MachineId = machine, Produced = n, ModelId = model, DieId = die };
    private static RegisterPayload Rej(int machine, string cat, string found, string made, int qty, string? defect = null, string? remarks = null, int? model = null, int? die = null) =>
        new() { MachineId = machine, Category = cat, DetectionStage = found, SourceStage = made, Quantity = qty, Defect = defect, Remarks = remarks, ModelId = model, DieId = die };

    private static async Task<Guid> Punch(HttpClient c, string station, DateOnly d, string shift, string kind, RegisterPayload p)
    {
        var r = await Submit(c, station, d, shift, kind, p);
        Assert.True(r.Status == HttpStatusCode.Created, r.ToString());
        return r.Id;
    }

    /// <summary>The reviewer ratifies every entry still awaiting approval in the shop-shift.</summary>
    private static async Task ApproveAll(HttpClient reviewer, int shopId, DateOnly d, string shift)
    {
        await DecideAllAsync(reviewer, shopId, d, shift, SubmissionStatus.Submitted, Decisions.Approve);
    }

    /// <summary>Every other machine in service that shift did not run: the operator records a confirmed 0 for it (never a blank).</summary>
    private static async Task ZeroForIdleMachines(HttpClient op, string station, HttpClient reviewer, int shopId, DateOnly d, string shift)
    {
        await ApproveAll(reviewer, shopId, d, shift);
        var h = await Get(reviewer, $"/api/register/shifts/handover?shopId={shopId}&productionDate={d:yyyy-MM-dd}&shiftCode={shift}");
        foreach (var m in h.Body.GetProperty("machines").EnumerateArray().Where(m => m.GetProperty("state").GetString() == MachineShiftState.CountMissing))
            await Punch(op, station, d, shift, RegisterKinds.Production, Prod(m.GetProperty("machineId").GetInt32(), 0));
        await ApproveAll(reviewer, shopId, d, shift);
    }

    /// <summary>"Close my shift" as the tablet sends it (B11, Astra H4): with the stint it closes, here the person's latest stint in
    /// the shop-shift (null for a reviewer, who closes the shop-shift), and optionally the Close's own number.</summary>
    private async Task<Res> Close(HttpClient c, int shopId, DateOnly d, string shift, int unsynced = 0, Guid? closeId = null, Guid? stint = null)
    {
        if (stint is null)
        {
            var me = (await Get(c, $"/api/register/context?date={d:yyyy-MM-dd}")).Body;
            if (me.ValueKind == JsonValueKind.Object && me.TryGetProperty("context", out var ctx))
                stint = await LatestStint(ctx.GetProperty("userId").GetInt32(), shopId, d, shift);
        }
        return await Read(await c.PostAsJsonAsync("/api/register/shifts/close", new { shopId, productionDate = d, shiftCode = shift, unsyncedOnDevice = unsynced, attendanceId = stint, closeId, app = RegisterApp.Current }));
    }
    private async Task<Guid?> LatestStint(int userId, int shopId, DateOnly d, string shift) =>
        await SqlFixture.Scalar<string>(F.MasterCs, "SELECT ISNULL((SELECT TOP 1 CONVERT(nvarchar(36), Id) FROM qa.ShiftAttendance WHERE UserId = @u AND ShopId = @s AND ProductionDate = @d AND ShiftCode = @sh AND StationCode IS NOT NULL ORDER BY CASE WHEN EndedAt IS NULL THEN 0 ELSE 1 END, StartedAt DESC), N'')",
            ("@u", userId), ("@s", shopId), ("@d", d.ToDateTime(TimeOnly.MinValue)), ("@sh", shift)) is { Length: > 0 } x ? Guid.Parse(x) : null;

    private static Dictionary<string, JsonElement> Rates(JsonElement report) =>
        report.GetProperty("rates").EnumerateArray().ToDictionary(r => r.GetProperty("name").GetString()!);

    // ---------- §7: the synthetic two-day walkthrough ----------
    [Fact]
    public async Task Walkthrough_day_one_is_6_percent_day_two_brings_the_period_to_7_percent()
    {
        var D1 = new DateOnly(2031, 3, 3); var D2 = D1.AddDays(1);
        await using var fl = await FloorAsync(D1, "WALK");
        int g = fl.G1, m = fl.M1;

        // Day 1, shift A: each person signs in with their own account and starts their shift at a station with their machines.
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D1, "A", g)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D1, "A", m)).Status);
        Assert.Equal(HttpStatusCode.OK, (await StartQm(fl.SupA, fl.Gdc, D1, "A")).Status);

        await Punch(fl.OpG, "GDC-CAST", D1, "A", RegisterKinds.Production, Prod(g, 100, fl.Model, fl.Die1));
        await Punch(fl.OpG, "GDC-CAST", D1, "A", RegisterKinds.Rejection, Rej(g, RejectCategory.WarmUp, "GDC", "GDC", 2, model: fl.Model, die: fl.Die1));
        // the casting reject is punched as 2 by mistake, returned, corrected to 1 and then approved
        var cast = await Punch(fl.OpG, "GDC-CAST", D1, "A", RegisterKinds.Rejection, Rej(g, RejectCategory.Casting, "GDC", "GDC", 2, "Cold Shot", model: fl.Model, die: fl.Die1));
        Assert.Equal("note_required", (await Decide(fl.SupA, cast, 1, Decisions.Return)).Code);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, cast, 1, Decisions.Return, "Count is 1, not 2")).Status);
        var corrected = await Read(await fl.OpG.PostAsJsonAsync($"/api/register/submissions/{cast}/versions", new CorrectRequest(1, Rej(g, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1), "recounted")));
        Assert.Equal(HttpStatusCode.OK, corrected.Status);
        Assert.Equal(SubmissionStatus.Submitted, corrected.Body.GetProperty("submission").GetProperty("status").GetString());
        var change = Assert.Single(corrected.Body.GetProperty("changesFromPrevious").EnumerateArray());
        Assert.Equal(("quantity", "2", "1"), (change.GetProperty("field").GetString(), change.GetProperty("before").GetString(), change.GetProperty("after").GetString()));
        Assert.Equal("stale_version", (await Decide(fl.SupA, cast, 1, Decisions.Approve)).Code);   // the reviewer must see version 2

        await Punch(fl.OpM, "MC-LINE", D1, "A", RegisterKinds.Production, Prod(m, 80, fl.Model));
        await Punch(fl.OpM, "MC-LINE", D1, "A", RegisterKinds.Rejection, Rej(m, RejectCategory.Setting, "MC", "MC", 1, model: fl.Model));       // usage: adds 0
        await Punch(fl.OpM, "MC-LINE", D1, "A", RegisterKinds.Rejection, Rej(m, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model));
        await Punch(fl.OpM, "MC-LINE", D1, "A", RegisterKinds.Rejection, Rej(m, RejectCategory.CRAM, "MC", "GDC", 2, "AIR LEAKAGE", model: fl.Model, die: fl.Die1));

        // leak test: wheel 1 clean; wheel 2 fails, is re-run and passes (still one failed wheel). R59 revised: the plant workflow never
        // retests a leak-test reject (Register:LeakNoRetest, R59rev_a_leak_test_reject_is_never_retested_…); this one-level walkthrough
        // keeps the re-run as an older record, which still counts as one failed wheel
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);   // B13 (Astra M5): a move starts a new stint after the last one (never the same stored instant)
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D1, "A")).Status);
        foreach (var (wheel, result) in new[] { ("SYN-W-001", "Pass"), ("SYN-W-002", "Fail"), ("syn-w-002 ", "Pass") })
            await Punch(fl.OpM, "LEAK", D1, "A", RegisterKinds.LeakTest, new RegisterPayload { MachineId = m, WheelId = wheel, CastingDate = D1.AddDays(-1), LeakResult = result });
        // rework: one wheel welded and run out at PT (two operations), one paint rework at FI with its cause
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);   // B13 (Astra M5): a move starts a new stint after the last one (never the same stored instant)
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "REWORK", D1, "A")).Status);
        await Punch(fl.OpM, "REWORK", D1, "A", RegisterKinds.Rework, new RegisterPayload { ReworkStage = "PT", ReworkOperation = "Welding", Operations = 1, Remarks = "wheel SYN-W-009" });
        await Punch(fl.OpM, "REWORK", D1, "A", RegisterKinds.Rework, new RegisterPayload { ReworkStage = "PT", ReworkOperation = "Runout", Operations = 1, Remarks = "wheel SYN-W-009" });
        await Punch(fl.OpM, "REWORK", D1, "A", RegisterKinds.Rework, new RegisterPayload { ReworkStage = "FI", ReworkOperation = "Paint", Defect = "Hanger touch", Operations = 1 });
        // transfer and return; HT and machining WIP counts (stock counts, not movements)
        await Punch(fl.OpG, "GDC-CAST", D1, "A", RegisterKinds.Transfer, new RegisterPayload { Direction = "Transfer", FromLocation = "GDC", ToLocation = "HT", Quantity = 50 });
        await Punch(fl.OpG, "GDC-CAST", D1, "A", RegisterKinds.Transfer, new RegisterPayload { Direction = "Return", FromLocation = "HT", ToLocation = "GDC", Quantity = 2 });
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);   // B13 (Astra M5): a move starts a new stint after the last one (never the same stored instant)
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-HT", D1, "A")).Status);
        await Punch(fl.OpG, "GDC-HT", D1, "A", RegisterKinds.WipCount, new RegisterPayload { WipLocation = "HT", WipBoundary = "Opening", CountedQuantity = 0 });
        await Punch(fl.OpG, "GDC-HT", D1, "A", RegisterKinds.WipCount, new RegisterPayload { WipLocation = "HT", WipBoundary = "Closing", CountedQuantity = 40 });
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);   // B13 (Astra M5): a move starts a new stint after the last one (never the same stored instant)
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-WIP", D1, "A")).Status);
        await Punch(fl.OpM, "MC-WIP", D1, "A", RegisterKinds.WipCount, new RegisterPayload { WipLocation = "MC", CountedQuantity = 25 });

        // before approval nothing is posted: the morning screen is provisional and shows what awaits approval
        var early = await Get(fl.Mgmt, $"/api/register/reports/morning?date={D1:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, early.Status);
        Assert.True(early.Body.GetProperty("awaitingApproval").GetInt32() > 0);
        Assert.True(early.Body.GetProperty("provisional").GetBoolean());

        // R99: idle counts are fresh punches. Return to their stations first.
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D1, "A", g)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D1, "A", m)).Status);
        await ZeroForIdleMachines(fl.OpG, "GDC-CAST", fl.SupA, fl.Gdc, D1, "A");
        await ZeroForIdleMachines(fl.OpM, "MC-LINE", fl.SupA, fl.Cnc, D1, "A");
        // B3 (Astra H4): each operator hands over from a tablet with nothing waiting, then the Quality Manager closes
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D1, "A")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpM, fl.Cnc, D1, "A")).Status);
        var closeG = await Close(fl.SupA, fl.Gdc, D1, "A"); var closeM = await Close(fl.SupA, fl.Cnc, D1, "A");
        Assert.True(closeG.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, closeG.ToString());
        Assert.True(closeM.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, closeM.ToString());
        // B3 (Astra M2): shifts B and C did not run; the Quality Manager says so, and the morning screen stops waiting for them
        foreach (var shop in new[] { fl.Gdc, fl.Cnc })
            foreach (var sh in new[] { "B", "C" })
                Assert.Equal(HttpStatusCode.OK, (await Post(fl.SupA, "/api/register/shifts/not-worked", new { shopId = shop, productionDate = D1, shiftCode = sh, note = "Synthetic walkthrough: one shift only." })).Status);

        var morning1 = await Get(fl.Mgmt, $"/api/register/reports/morning?date={D1:yyyy-MM-dd}");
        Assert.Equal("Synthetic data (not plant figures)", morning1.Body.GetProperty("source").GetString());
        Assert.False(morning1.Body.GetProperty("provisional").GetBoolean());
        var periodUrl = $"/api/register/reports/period?from={D1:yyyy-MM-dd}&to={D1:yyyy-MM-dd}";
        var ht = (await Get(fl.Mgmt, periodUrl)).Body.GetProperty("wip").EnumerateArray()
            .Single(x => x.GetProperty("figures").GetProperty("location").GetString() == "HT");
        Assert.Equal(48, ht.GetProperty("expectedClosing").GetInt32());
        Assert.Equal(-8, ht.GetProperty("figures").GetProperty("adjustment").GetInt32());
        Assert.Empty((await Get(fl.SupA, periodUrl)).Body.GetProperty("wip").EnumerateArray());
        var r1 = Rates(morning1.Body);
        Assert.Equal("Overall: 6 / 100 = 6.00%", r1["Overall"].GetProperty("text").GetString());   // R59 revised: setting adds 0
        Assert.Equal((3, 100), (r1["CR"].GetProperty("rejects").GetInt32(), r1["CR"].GetProperty("production").GetInt32()));   // 2 warm-up + 1 casting; setting adds 0
        Assert.Equal((1, 80), (r1["MR"].GetProperty("rejects").GetInt32(), r1["MR"].GetProperty("production").GetInt32()));
        Assert.Equal((2, 80), (r1["CRAM"].GetProperty("rejects").GetInt32(), r1["CRAM"].GetProperty("production").GetInt32()));
        var leak = Assert.Single(morning1.Body.GetProperty("leakage").EnumerateArray());
        Assert.Equal((2, 1, 3), (leak.GetProperty("wheelsTested").GetInt32(), leak.GetProperty("wheelsFailed").GetInt32(), leak.GetProperty("runs").GetInt32()));   // once per wheel
        var rw = morning1.Body.GetProperty("reworkOperations");
        Assert.Equal((1, 1, 1), (rw.GetProperty("PT Welding").GetInt32(), rw.GetProperty("PT Runout").GetInt32(), rw.GetProperty("FI Paint").GetInt32()));
        Assert.Equal(0, morning1.Body.GetProperty("awaitingApproval").GetInt32());

        // Day 2: no casting (a confirmed 0, not a blank), 20 machined, 1 CRAM
        fl.Clock.Now = fl.Clock.Now.AddDays(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D2, "A", g)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D2, "A", m)).Status);
        await Punch(fl.OpG, "GDC-CAST", D2, "A", RegisterKinds.Production, Prod(g, 0));
        await Punch(fl.OpM, "MC-LINE", D2, "A", RegisterKinds.Production, Prod(m, 20, fl.Model));
        await Punch(fl.OpM, "MC-LINE", D2, "A", RegisterKinds.Rejection, Rej(m, RejectCategory.CRAM, "MC", "GDC", 1, "AIR LEAKAGE", model: fl.Model, die: fl.Die1));
        await ZeroForIdleMachines(fl.OpG, "GDC-CAST", fl.SupB, fl.Gdc, D2, "A");
        await ZeroForIdleMachines(fl.OpM, "MC-LINE", fl.SupB, fl.Cnc, D2, "A");
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D2, "A")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpM, fl.Cnc, D2, "A")).Status);
        Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupB, fl.Gdc, D2, "A")).Body.GetProperty("status").GetString());
        Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupB, fl.Cnc, D2, "A")).Body.GetProperty("status").GetString());

        var day2 = Rates((await Get(fl.Mgmt, $"/api/register/reports/morning?date={D2:yyyy-MM-dd}")).Body);
        Assert.Equal("Overall: 1 rejects · no production · rate not assessed", day2["Overall"].GetProperty("text").GetString());
        var period = await Get(fl.Mgmt, $"/api/register/reports/period?from={D1:yyyy-MM-dd}&to={D2:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, period.Status);
        var p = Rates(period.Body);
        Assert.Equal("Overall: 7 / 100 = 7.00%", p["Overall"].GetProperty("text").GetString());   // Σ rejects / Σ production
        Assert.Equal((3, 100), (p["CRAM"].GetProperty("rejects").GetInt32(), p["CRAM"].GetProperty("production").GetInt32()));
        Assert.Empty(period.Body.GetProperty("excluded").EnumerateArray());
        // die-wise: the die cast 100 wheels; its casting-origin rejects are 2 warm-up + 1 casting + 3 CRAM (MR and setting are not the die's)
        var die = Assert.Single(period.Body.GetProperty("dies").EnumerateArray(), d => d.GetProperty("die").GetString() == "SYN-MODEL-WALK S1");
        Assert.Equal((100, 6, 6.00m, true), (die.GetProperty("wheelsCast").GetInt32(), die.GetProperty("castingOriginRejects").GetInt32(), die.GetProperty("rate").GetDecimal(), die.GetProperty("provisional").GetBoolean()));
    }

    // ---------- the model and die master (die = model + cavity no., as in the die-wise workbook) ----------
    [Fact]
    public async Task The_die_master_is_loaded_by_the_administrator_and_every_casting_entry_names_a_live_die_of_its_model()
    {
        var D = new DateOnly(2031, 3, 22);
        await using var fl = await FloorAsync(D, "DIE");
        async Task<Res> Load(HttpClient c, params DieMasterRow[] rows) => await Read(await c.PostAsJsonAsync("/api/register/admin/dies", rows));
        var again = await Load(fl.Admin, new DieMasterRow("SYN-MODEL-DIE", "S1"), new DieMasterRow("syn-model-die ", "s2"), new DieMasterRow("SYN-MODEL-DIE", "S3"));
        Assert.Equal((0, 1), (again.Body.GetProperty("modelsAdded").GetInt32(), again.Body.GetProperty("diesAdded").GetInt32()));   // only S3 is new
        Assert.Equal("duplicate_die", (await Load(fl.Admin, new DieMasterRow("SYN-OTHER", "S1"), new DieMasterRow("SYN-OTHER", "S1"))).Code);
        Assert.Equal("cavity_invalid", (await Load(fl.Admin, new DieMasterRow("SYN-OTHER", "cavity one"))).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await Load(fl.SupA, new DieMasterRow("SYN-OTHER", "S1"))).Status);
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterModels WHERE ModelName = 'SYN-OTHER'"));   // a refused load adds nothing
        var other = await Load(fl.Admin, new DieMasterRow("SYN-OTHER-DIE", "S1"));
        Assert.Equal(HttpStatusCode.OK, other.Status);
        var models = (await Get(fl.OpG, "/api/register/models")).Body.EnumerateArray().ToList();
        var otherDie = models.Single(x => x.GetProperty("modelName").GetString() == "SYN-OTHER-DIE").GetProperty("dies")[0].GetProperty("id").GetInt32();
        Assert.Equal(["S1", "S2", "S3"], models.Single(x => x.GetProperty("id").GetInt32() == fl.Model).GetProperty("dies").EnumerateArray().Select(d => d.GetProperty("cavityNo").GetString()));
        Assert.Equal(HttpStatusCode.OK, (await Get(fl.Mgmt, "/api/register/models")).Status);

        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        Assert.Equal("invalid_entry", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 40))).Code);                  // no model
        Assert.Equal("invalid_entry", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 40, fl.Model))).Code);        // no die
        Assert.Equal("invalid_entry", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 40, fl.Model, otherDie))).Code);   // another model's die
        Assert.Equal("invalid_entry", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Dent", model: fl.Model))).Code);
        // the machine changed die mid-shift: one count per die, and the machine's output is their sum
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 40, fl.Model, fl.Die1) with { NoRejectsConfirmed = true });
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 25, fl.Model, fl.Die2) with { NoRejectsConfirmed = true });
        Assert.Equal("production_already_recorded", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 5, fl.Model, fl.Die1))).Code);
        Assert.Equal("production_already_recorded", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 0))).Code);   // ran and idle at once
        await ApproveAll(fl.SupA, fl.Gdc, D, "A");
        var h = await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={D:yyyy-MM-dd}&shiftCode=A");
        var row = h.Body.GetProperty("machines").EnumerateArray().Single(x => x.GetProperty("machineId").GetInt32() == fl.G1);
        Assert.Equal((65, MachineShiftState.RanConfirmedZero), (row.GetProperty("produced").GetInt32(), row.GetProperty("state").GetString()));
        // a retired die is no longer accepted; its earlier entries keep it
        Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/dies/{fl.Die2}/active", new { isActive = false })).StatusCode);
        Assert.Equal("invalid_entry", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 1, model: fl.Model, die: fl.Die2))).Code);
        var dies = (await Get(fl.Mgmt, $"/api/register/reports/period?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body.GetProperty("dies").EnumerateArray().ToList();
        Assert.Equal(25, dies.Single(d => d.GetProperty("die").GetString() == "SYN-MODEL-DIE S2").GetProperty("wheelsCast").GetInt32());
    }

    // ---------- several casting, machining and leak-testing machines ----------
    [Fact]
    public async Task Several_casting_machining_and_leak_machines_each_work_at_their_own_station()
    {
        var D = new DateOnly(2031, 3, 25);
        await using var fl = await FloorAsync(D, "MULTI");
        async Task<int> Machine(string shop, string code)
        {
            var r = await fl.Admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(fl.Shops[shop].Id, code, "SYNTHETIC " + code, true));
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        }
        int g1 = fl.G1, g2 = await Machine("GDC", "SYN-G2-MULTI"), m1 = fl.M1, m2 = await Machine("CNC", "SYN-M2-MULTI"), l1 = await Machine("CNC", "SYN-L1-MULTI"), l2 = await Machine("CNC", "SYN-L2-MULTI");
        async Task<HttpStatusCode> Map(string station, params int[] ids) => (await fl.Admin.PutAsJsonAsync($"/api/register/admin/stations/{station}/machines", ids)).StatusCode;
        try
        {
            Assert.Equal(HttpStatusCode.BadRequest, await Map("MC-LINE", m1, g1));   // a GDC machine cannot work at a machining station
            Assert.Equal(HttpStatusCode.Forbidden, (await fl.SupA.PutAsJsonAsync("/api/register/admin/stations/LEAK/machines", new[] { l1 })).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, await Map("GDC-CAST", g1, g2));
            Assert.Equal(HttpStatusCode.NoContent, await Map("MC-LINE", m1, m2));
            Assert.Equal(HttpStatusCode.NoContent, await Map("LEAK", l1, l2));

            // the operator's screen gets each station with its own machines
            var ctx = (await Get(fl.OpM, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context");
            var stationShops = ctx.GetProperty("stations").EnumerateArray().Select(s => s.GetProperty("shopId").GetInt32()).Distinct().Order();
            var contextShops = ctx.GetProperty("shops").EnumerateArray().ToArray();
            Assert.Equal(stationShops, contextShops.Select(s => s.GetProperty("id").GetInt32()).Order());
            Assert.All(contextShops, s => Assert.False(string.IsNullOrWhiteSpace(s.GetProperty("code").GetString())));
            int[] Ids(string code) => ctx.GetProperty("stations").EnumerateArray().Single(s => s.GetProperty("code").GetString() == code).GetProperty("machines").EnumerateArray().Select(m => m.GetProperty("id").GetInt32()).ToArray();
            Assert.Equal(new[] { m1, m2 }.Order(), Ids("MC-LINE").Order());
            Assert.Equal(new[] { l1, l2 }.Order(), Ids("LEAK").Order());
            Assert.Empty(Ids("MC-WIP"));
            Assert.Equal(JsonValueKind.Null, ctx.GetProperty("openShift").ValueKind);
            Assert.Equal("Operator", ctx.GetProperty("registerRole").GetString());

            Assert.Equal("machine_not_in_service", (await Start(fl.OpM, "MC-LINE", D, "A", m1, l1)).Code);   // a leak tester is not a machining machine
            Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", m1, m2)).Status);
            var open = (await Get(fl.OpM, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context").GetProperty("openShift");
            Assert.Equal(("MC-LINE", 2), (open.GetProperty("stationCode").GetString(), open.GetProperty("machineIds").GetArrayLength()));   // resumes after a reload
            await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Production, Prod(m1, 80, fl.Model) with { NoRejectsConfirmed = true });
            await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Production, Prod(m2, 60, fl.Model) with { NoRejectsConfirmed = true });
            Assert.Equal("machine_not_at_station", (await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(l1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model))).Code);

            Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D, "A", l1, l2)).Status);
            var leak = new RegisterPayload { WheelId = "SYN-W-1", CastingDate = D, LeakResult = "Pass" };
            Assert.Equal("machine_required", (await Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, leak)).Code);
            Assert.Equal("machine_not_at_station", (await Submit(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, leak with { MachineId = m1 })).Code);
            await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, leak with { MachineId = l1 });
            await Punch(fl.OpM, "LEAK", D, "A", RegisterKinds.LeakTest, leak with { MachineId = l2, WheelId = "SYN-W-2" });

            Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", g1, g2)).Status);
            await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(g1, 100, fl.Model, fl.Die1) with { NoRejectsConfirmed = true });
            await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(g2, 50, fl.Model, fl.Die2) with { NoRejectsConfirmed = true });

            // the handover expects a count from every casting and machining machine, and none from the leak testers
            await ApproveAll(fl.SupA, fl.Cnc, D, "A");
            await ApproveAll(fl.SupA, fl.Gdc, D, "A");
            int[] Rows(Res h) => h.Body.GetProperty("machines").EnumerateArray().Select(x => x.GetProperty("machineId").GetInt32()).Order().ToArray();
            var hc = await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Cnc}&productionDate={D:yyyy-MM-dd}&shiftCode=A");
            var hg = await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={D:yyyy-MM-dd}&shiftCode=A");
            Assert.Equal(new[] { m1, m2 }.Order(), Rows(hc));
            Assert.Equal(new[] { g1, g2 }.Order(), Rows(hg));
            Assert.Equal(0, hc.Body.GetProperty("missingCounts").GetInt32());
            Assert.Equal(0, hg.Body.GetProperty("missingCounts").GetInt32());

            // the Quality Manager's screen gets the shops they review and the alternates they may hand over to
            var qctx = (await Get(fl.SupA, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context");
            Assert.Contains(qctx.GetProperty("shops").EnumerateArray(), s => s.GetProperty("id").GetInt32() == fl.Gdc);
            Assert.Contains(qctx.GetProperty("alternates").EnumerateArray(), p => p.GetProperty("id").GetInt32() == fl.SupBId);
            Assert.DoesNotContain(qctx.GetProperty("alternates").EnumerateArray(), p => p.GetProperty("id").GetInt32() == fl.SupAId);
            Assert.Equal(HttpStatusCode.Forbidden, (await Get(fl.Admin, "/api/register/context")).Status);   // no register role
        }
        finally
        {
            // stations are shared by the other tests: put the shops back to "nothing mapped"
            foreach (var s in new[] { "GDC-CAST", "MC-LINE", "LEAK" }) Assert.Equal(HttpStatusCode.NoContent, await Map(s));
            await ForgetStationMapAsync();
        }
    }

    // ---------- the punch lists ----------
    [Fact]
    public async Task Each_station_offers_every_defect_of_its_DPR_sheet_and_free_text_is_refused()
    {
        var D = new DateOnly(2031, 3, 20);
        await using var fl = await FloorAsync(D, "CAT");
        var g = (await Get(fl.OpG, "/api/register/catalogue")).Body;
        Assert.Equal(["GDC-CAST", "GDC-HT"], g.EnumerateObject().Select(p => p.Name).OrderBy(x => x));   // only the operator's own stations
        var gdc = g.GetProperty("GDC-CAST").EnumerateArray().ToList();
        Assert.Equal(25, gdc.Count(d => d.GetProperty("category").GetString() == "Casting"));        // GDC Stage F:AD
        Assert.Equal("Bore B/H", gdc[0].GetProperty("name").GetString());
        Assert.Equal(("GDC Stage", "F"), (gdc[0].GetProperty("sourceSheet").GetString(), gdc[0].GetProperty("sourceColumn").GetString()));
        Assert.Empty(g.GetProperty("GDC-HT").EnumerateArray());

        var mc = (await Get(fl.OpM, "/api/register/catalogue")).Body;
        var line = mc.GetProperty("MC-LINE").EnumerateArray().ToList();
        Assert.Equal(19, line.Count(d => d.GetProperty("category").GetString() == "MR"));            // Machine shop MR E:X without SETTING
        Assert.Equal("SETTING", Assert.Single(line, d => d.GetProperty("category").GetString() == "Setting").GetProperty("name").GetString());
        // R59: Machine shop CRAM without Porosity, Over Die Coat, Paint Peel Off and Over DFT (the revised sheet's stage rule)
        Assert.Equal(30, line.Count(d => d.GetProperty("category").GetString() == "CRAM"));
        Assert.DoesNotContain(line, d => d.GetProperty("name").GetString() == "POROSITY");
        // R59: the machining station also offers the rework matrix of its booking points (3A and 3B: groups 3A and 3B–4)
        Assert.Equal(["G3A", "G3B4"], line.Where(d => d.GetProperty("category").GetString() == "ReworkOperation").Select(d => d.GetProperty("stage").GetString()).Distinct().Order().ToList());
        var rework = mc.GetProperty("REWORK").EnumerateArray().ToList();
        Assert.Equal(6, rework.Count(d => d.GetProperty("category").GetString() == "ReworkOperation"));
        Assert.Equal(16, rework.Count(d => d.GetProperty("category").GetString() == "ReworkCause"));

        // reviewers read every stage's list; R59: PT and FI each have their own sheet's CRAM list (PT without Air Leakage, Over Die
        // Coat, Paint Peel Off, Over DFT; FI without Air Leakage and Run Out), and Post Operations its own casting list
        var all = (await Get(fl.SupA, "/api/register/catalogue")).Body;
        int Cram(string st) => all.GetProperty(st).EnumerateArray().Count(d => d.GetProperty("category").GetString() == "CRAM");
        Assert.Equal((30, 32), (Cram("PT-INSP"), Cram("FI-INSP")));
        Assert.Contains(all.GetProperty("FI-INSP").EnumerateArray(), d => d.GetProperty("name").GetString() == "OVER DFT");
        Assert.DoesNotContain(all.GetProperty("PT-INSP").EnumerateArray(), d => d.GetProperty("name").GetString() == "OVER DFT");
        Assert.Equal(5, all.GetProperty("PO-INSP").EnumerateArray().Count(d => d.GetProperty("category").GetString() == "Casting"));
        Assert.Equal("no_register_role", (await Get(fl.Admin, "/api/register/catalogue")).Code);

        // every GDC, MR, setting and CRAM option is the same defect as the existing app's phenomenon of that stage (R59: Post
        // Operations options are new; they have no phenomenon in the existing app)
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDefects WHERE Category IN ('Casting','MR','Setting','CRAM') AND Stage <> 'PO' AND PhenomenonId IS NULL"));
        // db/19's 169 options (10 retired by db/22) and the synthetic R59 catalogue: 5 Post Operations options, 13 operations, 44 phenomena
        Assert.Equal(169 + 5 + 13 + 44, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDefects"));
        Assert.Equal(10, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDefects WHERE IsActive = 0"));

        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: shift B has begun
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "B", fl.G1)).Status);
        var free = await Submit(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "cold shot near hub", model: fl.Model, die: fl.Die1));
        Assert.Equal("invalid_entry", free.Code);
        Assert.Equal("invalid_entry", (await Submit(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Others", model: fl.Model, die: fl.Die1))).Code);   // needs a remark
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Others", "flow line", model: fl.Model, die: fl.Die1))).Status);
        Assert.Equal("invalid_entry", (await Submit(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.CRAM, "MC", "GDC", 1, "POROSITY", model: fl.Model, die: fl.Die1))).Code);   // MC's list, at a GDC station
    }

    // ---------- save, submit, retry ----------
    [Fact]
    public async Task A_lost_acknowledgement_is_retried_with_the_same_id_across_a_server_restart_and_never_duplicates()
    {
        var D = new DateOnly(2031, 3, 10);
        await using var fl = await FloorAsync(D, "RETRY");
        Assert.Equal("shift_not_started", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 90, fl.Model, fl.Die1))).Code);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var id = Guid.NewGuid();
        var first = await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 90, fl.Model, fl.Die1), id);
        Assert.Equal(HttpStatusCode.Created, first.Status);
        var again = await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 90, fl.Model, fl.Die1), id);   // the phone never saw the answer
        Assert.Equal(HttpStatusCode.OK, again.Status);
        Assert.True(again.Body.GetProperty("alreadySubmitted").GetBoolean());

        // the server restarts (a new host on the same database); the phone retries once more
        await using (var restarted = F.CreateFactory(new Dictionary<string, string?> { ["Register:SyntheticData"] = "true", ["Register:Enabled"] = "true" }).WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(fl.Clock); })))
        {
            var op = ClientFor(restarted, fl.OpG.DefaultRequestHeaders.Authorization!.Parameter!);
            var third = await Submit(op, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 90, fl.Model, fl.Die1), id);
            Assert.Equal(HttpStatusCode.OK, third.Status);
            Assert.Equal("submission_id_reused", (await Submit(op, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 91, fl.Model, fl.Die1), id)).Code);   // same id, other content
            Assert.Equal("submission_id_reused", (await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Production, Prod(fl.M1, 90, fl.Model, fl.Die1), id)).Code);  // same id, other person
        }
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", id)));
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterVersions WHERE SubmissionId = @id", ("@id", id)));
    }

    [Fact]
    public async Task Blank_production_is_refused_and_a_zero_is_a_confirmed_zero()
    {
        var D = new DateOnly(2031, 3, 19);
        await using var fl = await FloorAsync(D, "BLANK");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var blank = await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, null));
        Assert.Equal("invalid_entry", blank.Code);
        var zero = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 0));
        await ApproveAll(fl.SupA, fl.Gdc, D, "A");
        var h = await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={D:yyyy-MM-dd}&shiftCode=A");
        var row = h.Body.GetProperty("machines").EnumerateArray().Single(x => x.GetProperty("machineId").GetInt32() == fl.G1);
        Assert.Equal(MachineShiftState.ConfirmedZeroProduction, row.GetProperty("state").GetString());
        Assert.NotEqual(Guid.Empty, zero);
    }

    // ---------- review ----------
    [Fact]
    public async Task Two_supervisors_approving_at_once_record_one_decision_and_the_second_is_told_who_won()
    {
        var D = new DateOnly(2031, 3, 11);
        await using var fl = await FloorAsync(D, "CONC");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        for (var round = 0; round < 5; round++)
        {
            var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 1 + round, model: fl.Model, die: fl.Die1));
            var results = await Task.WhenAll(Decide(fl.SupA, id, 1, Decisions.Approve), round % 2 == 0 ? Decide(fl.SupB, id, 1, Decisions.Approve) : Decide(fl.SupB, id, 1, Decisions.Return, "recount"));
            Assert.Single(results, r => r.Status == HttpStatusCode.OK);
            var loser = Assert.Single(results, r => r.Status == HttpStatusCode.Conflict);
            Assert.Contains(loser.Code, new[] { "decided_meanwhile", "already_decided" });
            Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id", ("@id", id)));
        }
    }

    [Fact]
    public async Task Nobody_approves_their_own_entry_or_change_and_the_database_refuses_it_too()
    {
        var D = new DateOnly(2031, 3, 12);
        await using var fl = await FloorAsync(D, "SELF");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 3, "Gas Block", model: fl.Model, die: fl.Die1));
        Assert.Equal("not_reviewer", (await Decide(fl.OpG, id, 1, Decisions.Approve)).Code);   // an operator never ratifies
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, id, 1, Decisions.Approve)).Status);

        // the plant QM records an amendment and may not approve it; a supervisor may not approve an amendment at all
        var amend = await Submit(fl.Pqm, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 2, "Gas Block", model: fl.Model, die: fl.Die1), amends: id, reason: "recount at end of shift");
        Assert.Equal(HttpStatusCode.Created, amend.Status);
        Assert.Equal("self_approval", (await Decide(fl.Pqm, amend.Id, 1, Decisions.Approve)).Code);
        Assert.Equal("amendment_needs_plant_qm", (await Decide(fl.SupA, amend.Id, 1, Decisions.Approve)).Code);
        Assert.Equal("reason_required", (await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 2, "Gas Block", model: fl.Model, die: fl.Die1), amends: id)).Code);

        // the database's own rule: a row approved by its creator is refused even if the API were bypassed
        var ex = await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => SqlFixture.Scalar<int>(F.MasterCs,
            "UPDATE qa.RegisterSubmissions SET Status = 'Approved', ApprovedBy = CreatedBy, ApprovedAt = SYSUTCDATETIME(), ApprovedVersion = 1, Signature = REPLICATE('0', 64) WHERE SubmissionId = @id; SELECT 1", ("@id", amend.Id)));
        Assert.Contains("CK_RegisterSubmissions_NoSelfApproval", ex.Message);
    }

    [Fact]
    public async Task A_duplicate_is_voided_with_a_link_to_the_entry_it_repeats()
    {
        var D = new DateOnly(2031, 3, 21);
        await using var fl = await FloorAsync(D, "DUP");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var a = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Dent", model: fl.Model, die: fl.Die1));
        var b = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Dent", model: fl.Model, die: fl.Die1));
        Assert.Equal("duplicate_link_required", (await Decide(fl.SupA, b, 1, Decisions.Void, "punched twice")).Code);
        Assert.Equal("duplicate_link_invalid", (await Decide(fl.SupA, b, 1, Decisions.Void, "punched twice", b)).Code);
        var v = await Decide(fl.SupA, b, 1, Decisions.Void, "punched twice", a);
        Assert.Equal("Voided as a duplicate", v.Body.GetProperty("statusText").GetString());
        Assert.Equal("already_decided", (await Decide(fl.SupB, b, 1, Decisions.Approve)).Code);
        Assert.Equal(a, await SqlFixture.Scalar<Guid>(F.MasterCs, "SELECT DuplicateOf FROM qa.RegisterDecisions WHERE SubmissionId = @id", ("@id", b)));
    }

    // ---------- machines ----------
    [Fact]
    public async Task A_retired_machine_is_not_offered_after_its_retirement_but_its_earlier_shifts_still_take_entries()
    {
        var D = new DateOnly(2031, 3, 13);
        await using var fl = await FloorAsync(D, "RET");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        fl.Clock.Now = fl.Clock.Now.AddHours(20);   // retired late in the evening of D
        Assert.Equal(HttpStatusCode.OK, (await fl.Admin.PatchAsJsonAsync($"/api/admin/machines/{fl.G1}/status", new SetStatusRequest(false))).StatusCode);
        // a late entry for D (still in service that day) is accepted
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 60, fl.Model, fl.Die1))).Status);
        // the next day it is not in the roster: neither offered at shift start nor accepted
        var next = D.AddDays(1);
        Assert.Equal("machine_not_in_service", (await Start(fl.OpG, "GDC-CAST", next, "A", fl.G1)).Code);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", next, "A")).Status);
        fl.Clock.Now = fl.Clock.Now.AddHours(5);   // R128: the next day's shift A has begun
        Assert.Equal("machine_retired", (await Submit(fl.OpG, "GDC-CAST", next, "A", RegisterKinds.Production, Prod(fl.G1, 10, fl.Model, fl.Die1))).Code);
        var h = await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={next:yyyy-MM-dd}&shiftCode=A");
        Assert.DoesNotContain(h.Body.GetProperty("machines").EnumerateArray(), x => x.GetProperty("machineId").GetInt32() == fl.G1);
    }

    // ---------- shift close, late entry, reopen ----------
    [Fact]
    public async Task A_closed_shift_refuses_a_late_entry_until_the_plant_QM_reopens_it_with_a_reason()
    {
        var D = new DateOnly(2031, 3, 15);
        await using var fl = await FloorAsync(D, "LATE");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var prod = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 70, fl.Model, fl.Die1));
        Assert.Equal("production_already_recorded", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 70, fl.Model, fl.Die1))).Code);   // never counted twice
        await ZeroForIdleMachines(fl.OpG, "GDC-CAST", fl.SupA, fl.Gdc, D, "A");
        // the machine ran with no rejects punched and none confirmed: the shift cannot close
        var open = await Close(fl.SupA, fl.Gdc, D, "A");
        Assert.Equal(ShiftCloseStatus.ExceptionsOpen, open.Body.GetProperty("status").GetString());
        Assert.Contains("1 machine ran with no rejects punched and none confirmed", open.Body.GetProperty("exceptions").EnumerateArray().Select(e => e.GetString()));
        var confirm = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 70, fl.Model, fl.Die1) with { NoRejectsConfirmed = true }, amends: prod, reason: "operator confirms no rejects");
        var ratified = await Decide(fl.Pqm, confirm.Id, 1, Decisions.Approve);
        Assert.True(ratified.Status == HttpStatusCode.OK, ratified.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D, "A")).Status);
        Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupA, fl.Gdc, D, "A")).Body.GetProperty("status").GetString());

        Assert.Equal("shift_closed", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 1, model: fl.Model, die: fl.Die1))).Code);
        Assert.Equal("reopen_needs_plant_qm", (await Read(await fl.SupA.PostAsJsonAsync("/api/register/shifts/reopen", new { shopId = fl.Gdc, productionDate = D, shiftCode = "A", reason = "late warm-up slip" }))).Code);
        Assert.Equal("reason_required", (await Read(await fl.Pqm.PostAsJsonAsync("/api/register/shifts/reopen", new { shopId = fl.Gdc, productionDate = D, shiftCode = "A", reason = " " }))).Code);
        var reopened = await Read(await fl.Pqm.PostAsJsonAsync("/api/register/shifts/reopen", new { shopId = fl.Gdc, productionDate = D, shiftCode = "A", reason = "late warm-up slip" }));
        Assert.Equal(HttpStatusCode.OK, reopened.Status);
        Assert.Equal(ShiftCloseStatus.ExceptionsOpen, reopened.Body.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 1, model: fl.Model, die: fl.Die1))).Status);
        Assert.Equal("late warm-up slip", await SqlFixture.Scalar<string>(F.MasterCs, "SELECT ReopenReason FROM qa.ShiftCloses WHERE ShopId = @s AND ProductionDate = @d AND ShiftCode = 'A'", ("@s", fl.Gdc), ("@d", D.ToDateTime(TimeOnly.MinValue))));
    }

    [Fact]
    public async Task Directory_names_follow_review_scope_and_a_known_alternate_can_cover_one_shift()
    {
        var d = new DateOnly(2031, 6, 12);
        await using var fl = await FloorAsync(d, "DIRECTORY");
        var gdc = await F.CreateUserAsync("Supervisor", "GDC");
        var cnc = await F.CreateUserAsync("Supervisor", "CNC");
        var reviewer = ClientFor(fl.App, await F.LoginAsync(gdc.Username, gdc.Password));
        async Task<JsonElement> Context(HttpClient client) =>
            (await Get(client, $"/api/register/context?date={d:yyyy-MM-dd}")).Body.GetProperty("context");
        static int[] Ids(JsonElement ctx, string key) => ctx.GetProperty(key).EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).ToArray();

        var local = await Context(reviewer);
        Assert.Contains(fl.OpGId, Ids(local, "people"));
        Assert.DoesNotContain(fl.OpMId, Ids(local, "people"));
        Assert.DoesNotContain(cnc.Id, Ids(local, "people"));
        Assert.DoesNotContain(cnc.Id, Ids(local, "alternates"));
        Assert.DoesNotContain(gdc.Id, Ids(local, "alternates"));
        Assert.Contains(fl.SupBId, Ids(local, "alternates"));
        foreach (var client in new[] { fl.OpG, fl.Mgmt })
        {
            var ctx = await Context(client);
            Assert.Empty(Ids(ctx, "people"));
            Assert.Empty(Ids(ctx, "alternates"));
        }
        var plant = await Context(fl.Pqm);
        Assert.Contains(fl.OpMId, Ids(plant, "people"));
        Assert.Contains(cnc.Id, Ids(plant, "alternates"));
        async Task<Res> Cover(HttpClient client, int shop, string login) => await Read(await client.PostAsJsonAsync(
            "/api/register/shifts/cover", new { shopId = shop, productionDate = d, shiftCode = "A", alternateLogin = login }));
        Assert.Equal("not_reviewer", (await Cover(reviewer, fl.Cnc, cnc.Username)).Code);
        Assert.Equal("cover_not_supervisor", (await Cover(reviewer, fl.Gdc, "missing-synthetic")).Code);
        Assert.Equal(HttpStatusCode.OK, (await Cover(reviewer, fl.Gdc, cnc.Username)).Status);
        Assert.DoesNotContain(cnc.Id, Ids(await Context(reviewer), "people"));
    }

    [Fact]
    public async Task Handover_lists_what_is_open_and_an_alternate_supervisor_covers_a_shift_outside_their_shops()
    {
        var D = new DateOnly(2031, 3, 16);
        await using var fl = await FloorAsync(D, "HAND");
        var alt = await F.CreateUserAsync("Supervisor", "PRE");
        var altC = ClientFor(fl.App, await F.LoginAsync(alt.Username, alt.Password));
        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: shift B has begun
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "B", fl.G1)).Status);
        var pending = await Punch(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Dent", model: fl.Model, die: fl.Die1));
        var returned = await Punch(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 4, "Dent", model: fl.Model, die: fl.Die1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, returned, 1, Decisions.Return, "which machine?")).Status);

        // B3 (Astra H4): with 2 punches still on the tablet the operator cannot hand over; the stint stays open
        var refused = await Close(fl.OpG, fl.Gdc, D, "B", unsynced: 2);
        Assert.Equal((HttpStatusCode.Conflict, "entries_on_tablet"), (refused.Status, refused.Code));
        Assert.Equal("2", refused.Body.GetProperty("args")[0].GetString());
        var still = await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={D:yyyy-MM-dd}&shiftCode=B&unsyncedOnDevice=2");
        Assert.Equal(JsonValueKind.Null, Assert.Single(still.Body.GetProperty("attendance").EnumerateArray(), a => a.GetProperty("userId").GetInt32() == fl.OpGId).GetProperty("endedAt").ValueKind);
        Assert.Contains("2 saved on a tablet and not yet confirmed by the server", still.Body.GetProperty("exceptions").EnumerateArray().Select(e => e.GetString()));
        // once they are sent, the operator closes: their stint ends with the handover recorded; the shift has exceptions open
        var mine = await Close(fl.OpG, fl.Gdc, D, "B");
        Assert.Equal(ShiftCloseStatus.ExceptionsOpen, mine.Body.GetProperty("status").GetString());
        var ex = mine.Body.GetProperty("exceptions").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Contains("1 awaiting approval", ex); Assert.Contains("1 returned for correction", ex);
        Assert.Contains(ex, e => e.EndsWith("without a production count"));
        Assert.DoesNotContain(ex, e => e.StartsWith("Handover not confirmed"));
        var stint = Assert.Single(mine.Body.GetProperty("attendance").EnumerateArray(), a => a.GetProperty("userId").GetInt32() == fl.OpGId);
        Assert.NotEqual(JsonValueKind.Null, stint.GetProperty("endedAt").ValueKind);
        Assert.Equal(fl.OpGId, stint.GetProperty("handoverBy").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, mine.Body.GetProperty("lastSync").ValueKind);

        // the alternate (a PRE supervisor) cannot review GDC until a GDC supervisor hands this shift over
        Assert.Equal("not_found", (await Decide(altC, pending, 1, Decisions.Approve)).Code);   // outside their scope it is not even shown
        Assert.Equal(HttpStatusCode.OK, (await Read(await fl.SupA.PostAsJsonAsync("/api/register/shifts/cover", new { shopId = fl.Gdc, productionDate = D, shiftCode = "B", userId = alt.Id }))).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(altC, pending, 1, Decisions.Approve)).Status);
        Assert.Equal("already_decided", (await Decide(altC, returned, 1, Decisions.Approve)).Code);   // a returned entry waits for its correction
        var h = await Get(altC, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={D:yyyy-MM-dd}&shiftCode=B");
        Assert.Contains(alt.Id, h.Body.GetProperty("supervisors").EnumerateArray().Select(x => x.GetInt32()));
        Assert.Equal(0, h.Body.GetProperty("pending").GetInt32());
        // the cover is for that shift only
        Assert.Equal("shop_not_assigned", (await Get(altC, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={D:yyyy-MM-dd}&shiftCode=C")).Code);
    }

    // ---------- scope on every call ----------
    [Fact]
    public async Task Every_call_is_scoped_by_role_station_and_shop_on_the_server()
    {
        var D = new DateOnly(2031, 3, 17);
        await using var fl = await FloorAsync(D, "SCOPE");
        Assert.Equal("station_not_assigned", (await Start(fl.OpG, "MC-LINE", D, "A", fl.M1)).Code);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        Assert.Equal("station_not_assigned", (await Submit(fl.OpG, "MC-LINE", D, "A", RegisterKinds.Production, Prod(fl.M1, 5, fl.Model, fl.Die1))).Code);
        Assert.Equal("action_not_at_station", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.LeakTest, new RegisterPayload { WheelId = "SYN-1", CastingDate = D, LeakResult = "Pass" })).Code);
        Assert.Equal("machine_not_in_shop", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.M1, 5, fl.Model, fl.Die1))).Code);
        Assert.Equal("not_operator", (await Submit(fl.Mgmt, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 5, fl.Model, fl.Die1))).Code);
        Assert.Equal("not_operator", (await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 5, fl.Model, fl.Die1))).Code);

        var gEntry = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 50, fl.Model, fl.Die1));
        var mEntry = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Production, Prod(fl.M1, 40, fl.Model, fl.Die1));
        Assert.Equal("not_found", (await Get(fl.OpG, $"/api/register/submissions/{mEntry}")).Code);   // another operator's entry
        Assert.Equal(HttpStatusCode.OK, (await Get(fl.OpG, $"/api/register/submissions/{gEntry}")).Status);
        var mine = (await Get(fl.OpG, $"/api/register/submissions?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body.EnumerateArray().ToList();
        Assert.All(mine, s => Assert.Equal(fl.OpGId, s.GetProperty("submission").GetProperty("createdBy").GetInt32()));

        // management reads posted facts only and decides nothing
        Assert.Equal("not_found", (await Decide(fl.Mgmt, gEntry, 1, Decisions.Approve)).Code);
        Assert.Empty((await Get(fl.Mgmt, $"/api/register/submissions?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body.EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, gEntry, 1, Decisions.Approve)).Status);
        Assert.Equal(gEntry, Assert.Single((await Get(fl.Mgmt, $"/api/register/submissions?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body.EnumerateArray()).GetProperty("submission").GetProperty("submissionId").GetGuid());

        // a supervisor of GDC only does not review machining
        var gdcOnly = await F.CreateUserAsync("Supervisor", "GDC");
        var g = ClientFor(fl.App, await F.LoginAsync(gdcOnly.Username, gdcOnly.Password));
        Assert.Equal("not_found", (await Decide(g, mEntry, 1, Decisions.Approve)).Code);
        Assert.Equal("not_reader", (await Get(fl.OpG, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Code);
        Assert.Equal("no_register_role", (await Get(fl.Admin, $"/api/register/submissions?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await fl.SupA.PutAsJsonAsync($"/api/register/admin/users/{fl.OpGId}/stations", new[] { "MC-LINE" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fl.App.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") }).GetAsync("/api/register/me")).StatusCode);
    }

    // ---------- post and amend ----------
    [Fact]
    public async Task An_amendment_and_a_reversal_change_the_amended_view_and_leave_the_shift_close_view_as_it_was()
    {
        var D = new DateOnly(2031, 3, 18);
        await using var fl = await FloorAsync(D, "AMEND");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 100, fl.Model, fl.Die1));
        var cast = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 3, "Shrinkage", model: fl.Model, die: fl.Die1));
        var warm = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 2, model: fl.Model, die: fl.Die1));
        await ZeroForIdleMachines(fl.OpG, "GDC-CAST", fl.SupA, fl.Gdc, D, "A");
        fl.Clock.Now = fl.Clock.Now.AddHours(8);
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D, "A")).Status);
        Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupA, fl.Gdc, D, "A")).Body.GetProperty("status").GetString());
        var closedAt = fl.Clock.Now.UtcDateTime;

        fl.Clock.Now = fl.Clock.Now.AddHours(10);   // next morning: the recount finds 2, not 3; the warm-up slip was a double count
        var amend = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 2, "Shrinkage", model: fl.Model, die: fl.Die1), amends: cast, reason: "recount");
        var reverse = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Rejection, new RegisterPayload(), amends: warm, reversal: true, reason: "double count");
        Assert.Equal(HttpStatusCode.Created, amend.Status); Assert.Equal(HttpStatusCode.Created, reverse.Status);
        Assert.Equal("amend_mismatch", (await Submit(fl.SupA, "GDC-CAST", D, "B", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 2, "Shrinkage", model: fl.Model, die: fl.Die1), amends: cast, reason: "x")).Code);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, amend.Id, 1, Decisions.Approve)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, reverse.Id, 1, Decisions.Approve)).Status);

        var amended = Rates((await Get(fl.Mgmt, $"/api/register/reports/period?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body);
        Assert.Equal("Overall: 2 / 100 = 2.00%", amended["Overall"].GetProperty("text").GetString());
        var asClosed = await Get(fl.Mgmt, $"/api/register/reports/period?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&asOf={closedAt:yyyy-MM-ddTHH:mm:ssZ}");
        Assert.Equal("Overall: 5 / 100 = 5.00%", Rates(asClosed.Body)["Overall"].GetProperty("text").GetString());
        Assert.StartsWith("As it stood at", asClosed.Body.GetProperty("view").GetString());
        // the original entries are kept as they were posted (append-only)
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT ApprovedVersion FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", cast)));
        Assert.Equal("Approved", await SqlFixture.Scalar<string>(F.MasterCs, "SELECT Status FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", warm)));
        await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.RegisterVersions SET Note = 'x' WHERE SubmissionId = @id; SELECT 1", ("@id", cast)));
    }

    // ================= Stage B3: Astra's B2 review =================

    private static async Task<Res> Post(HttpClient c, string url, object body) => await Read(await c.PostAsJsonAsync(url, body));

    /// <summary>H4: the Quality Manager cannot close over an operator whose tablet has not reported that nothing is left on it.</summary>
    [Fact]
    public async Task B3_H4_a_shift_closes_only_after_every_operator_hands_over_or_a_QM_confirms_it_with_a_reason()
    {
        var D = new DateOnly(2031, 4, 1);
        await using var fl = await FloorAsync(D, "HO");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 100, fl.Model, fl.Die1) with { NoRejectsConfirmed = true });
        await ZeroForIdleMachines(fl.OpG, "GDC-CAST", fl.SupA, fl.Gdc, D, "A");

        // the operator left without "Close my shift" (an entry may still be on the tablet): the close is refused
        var open = await Close(fl.SupA, fl.Gdc, D, "A");
        Assert.Equal(ShiftCloseStatus.ExceptionsOpen, open.Body.GetProperty("status").GetString());
        Assert.Contains(open.Body.GetProperty("exceptions").EnumerateArray().Select(e => e.GetString()!), e => e.StartsWith("Handover not confirmed: ") && e.EndsWith(" at GDC-CAST"));
        var pending = Assert.Single(open.Body.GetProperty("handovers").EnumerateArray());
        Assert.Equal(fl.OpGId, pending.GetProperty("userId").GetInt32());
        var stint = pending.GetProperty("attendanceId").GetGuid();

        // only a reviewer of the shift confirms, and only with how it was checked
        var body = new { shopId = fl.Gdc, productionDate = D, shiftCode = "A", attendanceId = stint, reason = "Tablet checked with the operator: nothing waiting." };
        Assert.Equal("not_reviewer", (await Post(fl.OpG, "/api/register/shifts/handover/confirm", body)).Code);
        Assert.Equal("reason_required", (await Post(fl.SupA, "/api/register/shifts/handover/confirm", body with { reason = " " })).Code);
        Assert.Equal("attendance_not_found", (await Post(fl.SupA, "/api/register/shifts/handover/confirm", body with { attendanceId = Guid.NewGuid() })).Code);
        var confirmed = await Post(fl.SupA, "/api/register/shifts/handover/confirm", body);
        Assert.True(confirmed.Status == HttpStatusCode.OK, confirmed.ToString());
        Assert.Empty(confirmed.Body.GetProperty("handovers").EnumerateArray());
        Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupA, fl.Gdc, D, "A")).Body.GetProperty("status").GetString());
        Assert.Equal("Tablet checked with the operator: nothing waiting.", await SqlFixture.Scalar<string>(F.MasterCs, "SELECT HandoverNote FROM qa.ShiftAttendance WHERE Id = @id", ("@id", stint)));
        Assert.Equal(fl.SupAId, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT HandoverBy FROM qa.ShiftAttendance WHERE Id = @id", ("@id", stint)));
        // the entry that was still on the tablet is refused after the close and goes the Quality Manager's way
        Assert.Equal("shift_closed", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 1, model: fl.Model, die: fl.Die1))).Code);
    }

    /// <summary>H4/H8: entries for one machine-shift sent at the same moment run one at a time under the shift lock; one is kept.</summary>
    [Fact]
    public async Task B3_H8_concurrent_production_entries_for_one_machine_shift_keep_exactly_one()
    {
        var D = new DateOnly(2031, 4, 2);
        await using var fl = await FloorAsync(D, "RACE");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 90, fl.Model, fl.Die1))));
        Assert.Single(results, r => r.Status == HttpStatusCode.Created);
        Assert.All(results.Where(r => r.Status != HttpStatusCode.Created), r => Assert.Equal("production_already_recorded", r.Code));
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE ShopId = @s AND ProductionDate = @d AND Kind = 'Production' AND CreatedBy = @u",
            ("@s", fl.Gdc), ("@d", D.ToDateTime(TimeOnly.MinValue)), ("@u", fl.OpGId)));
    }

    /// <summary>H8: a correction or an amendment meets the same one-count rule as a new entry.</summary>
    [Fact]
    public async Task B3_H8_a_correction_or_an_amendment_cannot_make_a_second_production_count()
    {
        var D = new DateOnly(2031, 4, 3);
        await using var fl = await FloorAsync(D, "CLASH");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var a = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 100, fl.Model, fl.Die1));
        var b = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 50, fl.Model, fl.Die2));   // another die: allowed
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, b, 1, Decisions.Return, "check the die")).Status);
        async Task<Res> Correct(Guid id, int v, RegisterPayload p) => await Post(fl.OpG, $"/api/register/submissions/{id}/versions", new CorrectRequest(v, p, "fix"));
        Assert.Equal("production_already_recorded", (await Correct(b, 1, Prod(fl.G1, 50, fl.Model, fl.Die1))).Code);   // would be a second Die1 count
        Assert.Equal("production_already_recorded", (await Correct(b, 1, Prod(fl.G1, 0))).Code);                        // a zero beside a count
        Assert.Equal(HttpStatusCode.OK, (await Correct(b, 1, Prod(fl.G1, 60, fl.Model, fl.Die2))).Status);             // its own die: fine
        await ApproveAll(fl.SupA, fl.Gdc, D, "A");
        // an amendment of b onto a's die is refused; amending a itself (it is left out of the check) is fine
        Assert.Equal("production_already_recorded", (await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 60, fl.Model, fl.Die1), amends: b, reason: "die")).Code);
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 120, fl.Model, fl.Die1), amends: a, reason: "recount")).Status);
    }

    /// <summary>H9: filters apply before the row limit, the counts are complete, and the handover and morning count every entry
    /// even past the old 5,000-row page.</summary>
    [Fact]
    public async Task B3_H9_lists_filter_before_the_limit_and_counts_are_complete_beyond_every_row_limit()
    {
        var D = new DateOnly(2031, 4, 4);
        await using var fl = await FloorAsync(D, "LIMIT");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var oldest = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(fl.G1, 100, fl.Model, fl.Die1));
        const int n = 5050;   // just beyond the old handover page (5,000) and the list cap (1,000)
        var payload = Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 1, model: fl.Model, die: fl.Die1).ToJson();
        Assert.Equal(n, await SqlFixture.Scalar<int>(F.MasterCs, @"
            DECLARE @t TABLE (Id uniqueidentifier NOT NULL, I int NOT NULL);
            INSERT @t SELECT NEWID(), i FROM (SELECT TOP (@n) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i FROM sys.all_objects a CROSS JOIN sys.all_objects b) x;
            INSERT qa.RegisterSubmissions (SubmissionId, Kind, StationCode, ShopId, ProductionDate, ShiftCode, CreatedBy, CreatedAt, Status, CurrentVersion)
                SELECT Id, N'Rejection', N'GDC-CAST', @s, @d, N'A', @u, DATEADD(second, I, @at), N'Submitted', 1 FROM @t;
            INSERT qa.RegisterVersions (SubmissionId, VersionNo, Payload, SubmittedBy, SubmittedAt) SELECT Id, 1, @p, @u, DATEADD(second, I, @at) FROM @t;
            SELECT COUNT(*) FROM @t;", ("@n", n), ("@s", fl.Gdc), ("@d", D.ToDateTime(TimeOnly.MinValue)), ("@u", fl.OpGId), ("@at", fl.Clock.Now.UtcDateTime.AddMinutes(5)), ("@p", payload)));

        var counts = await Get(fl.SupA, $"/api/register/submissions/counts?shopId={fl.Gdc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&status=Submitted");
        Assert.Equal(n + 1, counts.Body.EnumerateArray().Sum(c => c.GetProperty("count").GetInt32()));
        var page = await Get(fl.SupA, $"/api/register/submissions?shopId={fl.Gdc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&status=Submitted&limit=1000&order=oldest");
        Assert.Equal(1000, page.Body.GetArrayLength());
        Assert.Equal(oldest, page.Body[0].GetProperty("submission").GetProperty("submissionId").GetGuid());   // the oldest waiting entry is never pushed out
        var h = await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={D:yyyy-MM-dd}&shiftCode=A");
        Assert.Equal(n + 1, h.Body.GetProperty("pending").GetInt32());
        var morning = await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}");
        Assert.True(morning.Body.GetProperty("awaitingApproval").GetInt32() >= n + 1, morning.Body.GetProperty("awaitingApproval").ToString());
        // an operator's own list is filtered the same way
        Assert.Equal(1, (await Get(fl.OpG, $"/api/register/submissions?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}&status=Submitted&limit=1&order=oldest")).Body.GetArrayLength());
    }

    /// <summary>M1: the production day starts at the first shift (06:00 plant time, Asia/Kolkata in the tests), and a shift's roster
    /// is the machines in service during that shift.</summary>
    [Fact]
    public async Task B3_M1_the_roster_follows_the_plant_production_day_and_each_shift()
    {
        var D = new DateOnly(2031, 4, 5);
        await using var fl = await FloorAsync(D, "CAL");   // machines created at 01:00 UTC (06:30 plant time, shift A of D)
        var g2r = await fl.Admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(fl.Gdc, "SYN-G2-CAL", "SYNTHETIC SYN-G2-CAL", true));
        var g2 = (await g2r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        int[] Rows(Res h) => h.Body.GetProperty("machines").EnumerateArray().Select(x => x.GetProperty("machineId").GetInt32()).ToArray();
        async Task<Res> Hand(DateOnly d, string sh) => await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={d:yyyy-MM-dd}&shiftCode={sh}");

        // G1 is retired at 05:00 UTC (10:30 plant time, during shift A): it counts in shift A only
        fl.Clock.Now = new DateTimeOffset(D.ToDateTime(new TimeOnly(5, 0)), TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.OK, (await fl.Admin.PatchAsJsonAsync($"/api/admin/machines/{fl.G1}/status", new SetStatusRequest(false))).StatusCode);
        // G2 is retired at 00:10 UTC the next calendar day (05:40 plant time: still shift C of production day D)
        fl.Clock.Now = new DateTimeOffset(D.AddDays(1).ToDateTime(new TimeOnly(0, 10)), TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.OK, (await fl.Admin.PatchAsJsonAsync($"/api/admin/machines/{g2}/status", new SetStatusRequest(false))).StatusCode);

        Assert.Contains(fl.G1, Rows(await Hand(D, "A")));
        Assert.DoesNotContain(fl.G1, Rows(await Hand(D, "B")));   // the whole-day rule counted it "missing" in shift B
        Assert.Contains(g2, Rows(await Hand(D, "C")));
        Assert.DoesNotContain(g2, Rows(await Hand(D.AddDays(1), "A")));   // midnight UTC counted it on the next production day
    }

    /// <summary>M1: the station-machine map keeps its history (who, when, from where); a past shift keeps the stations it had.</summary>
    [Fact]
    public async Task B3_M1_moving_a_machine_today_leaves_past_shifts_as_they_were_and_the_change_is_recorded()
    {
        var D = new DateOnly(2031, 4, 7);
        await using var fl = await FloorAsync(D, "MAP");
        var g2r = await fl.Admin.PostAsJsonAsync("/api/admin/machines", new CreateMachineRequest(fl.Gdc, "SYN-G2-MAP", "SYNTHETIC SYN-G2-MAP", true));
        var g2 = (await g2r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        async Task<HttpStatusCode> Map(string station, params int[] ids) => (await fl.Admin.PutAsJsonAsync($"/api/register/admin/stations/{station}/machines", ids)).StatusCode;
        int[] Rows(Res h) => h.Body.GetProperty("machines").EnumerateArray().Select(x => x.GetProperty("machineId").GetInt32()).ToArray();
        async Task<Res> Hand(DateOnly d, string sh) => await Get(fl.SupA, $"/api/register/shifts/handover?shopId={fl.Gdc}&productionDate={d:yyyy-MM-dd}&shiftCode={sh}");
        try
        {
            Assert.Equal(HttpStatusCode.NoContent, await Map("GDC-CAST", fl.G1, g2));
            // next day, during shift A (03:00 UTC), G2 moves to heat treatment (no production count there)
            fl.Clock.Now = new DateTimeOffset(D.AddDays(1).ToDateTime(new TimeOnly(3, 0)), TimeSpan.Zero);
            Assert.Equal(HttpStatusCode.NoContent, await Map("GDC-CAST", fl.G1));
            Assert.Equal(HttpStatusCode.NoContent, await Map("GDC-HT", g2));
            Assert.Contains(g2, Rows(await Hand(D, "A")));                // yesterday it was a casting machine
            Assert.Contains(g2, Rows(await Hand(D.AddDays(1), "A")));     // it cast for part of today's shift A
            Assert.DoesNotContain(g2, Rows(await Hand(D.AddDays(1), "B")));
            // a late entry for yesterday at the casting cell is accepted; today's shift B no longer offers it there
            Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1, g2)).Status);
            Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(g2, 40, fl.Model, fl.Die2))).Status);
            Assert.Equal("machine_not_in_service", (await Start(fl.OpG, "GDC-CAST", D.AddDays(1), "B", g2)).Code);
            var history = (await Get(fl.Admin, "/api/register/admin/stations/history")).Body.EnumerateArray().Where(x => x.GetProperty("machineId").GetInt32() == g2).ToList();
            Assert.Contains(history, x => x.GetProperty("stationCode").GetString() == "GDC-CAST" && x.GetProperty("previousStation").ValueKind == JsonValueKind.Null);
            Assert.Contains(history, x => x.GetProperty("stationCode").ValueKind == JsonValueKind.Null && x.GetProperty("previousStation").GetString() == "GDC-CAST");
            Assert.Contains(history, x => x.GetProperty("stationCode").GetString() == "GDC-HT" && x.GetProperty("changedBy").GetInt32() > 0);
            await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => SqlFixture.Scalar<int>(F.MasterCs, "DELETE qa.RegisterStationMachineHistory WHERE MachineId = @m; SELECT 1", ("@m", g2)));   // append-only
        }
        finally
        {
            foreach (var st in new[] { "GDC-CAST", "GDC-HT" }) Assert.Equal(HttpStatusCode.NoContent, await Map(st));
            await ForgetStationMapAsync();
        }
    }

    /// <summary>M2: the morning screen waits for every expected shift: one that never reported is "Awaiting first entry" until a
    /// Quality Manager closes it or confirms it was not worked.</summary>
    [Fact]
    public async Task B3_M2_morning_lists_an_expected_shift_that_never_reported_until_it_is_confirmed_as_not_worked()
    {
        var D = new DateOnly(2031, 4, 9);
        await using var fl = await FloorAsync(D, "NW");
        var m = await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}");
        var open = m.Body.GetProperty("openShifts").EnumerateArray().Select(x => x.GetString()!).ToList();
        Assert.Contains("GDC B: Awaiting first entry", open);
        Assert.True(m.Body.GetProperty("provisional").GetBoolean());

        var body = new { shopId = fl.Gdc, productionDate = D, shiftCode = "B", note = "No casting planned (synthetic)." };
        Assert.Equal("note_required", (await Post(fl.SupA, "/api/register/shifts/not-worked", body with { note = "" })).Code);
        Assert.Equal("not_reviewer", (await Post(fl.OpG, "/api/register/shifts/not-worked", body)).Code);
        var nw = await Post(fl.SupA, "/api/register/shifts/not-worked", body);
        Assert.True(nw.Status == HttpStatusCode.OK, nw.ToString());
        Assert.Equal(ShiftCloseStatus.NotWorked, nw.Body.GetProperty("status").GetString());
        Assert.DoesNotContain("GDC B: Awaiting first entry", (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("openShifts").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("already_final", (await Post(fl.SupA, "/api/register/shifts/not-worked", body)).Code);

        // a shift somebody started was worked: it cannot be marked "not worked"
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "C", fl.G1)).Status);
        Assert.Equal("shift_has_attendance", (await Post(fl.SupA, "/api/register/shifts/not-worked", body with { shiftCode = "C" })).Code);
        // and the not-worked shift is not started (B4, Astra M4), nor takes an entry, until the plant QM reopens it
        Assert.Equal("shift_final", (await Start(fl.OpG, "GDC-CAST", D, "B", fl.G1)).Code);
        Assert.Equal("shift_not_started", (await Submit(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Production, Prod(fl.G1, 10, fl.Model, fl.Die1))).Code);
        Assert.Equal(HttpStatusCode.OK, (await Post(fl.Pqm, "/api/register/shifts/reopen", new { shopId = fl.Gdc, productionDate = D, shiftCode = "B", reason = "the shift did run" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "B", fl.G1)).Status);
        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: shift B has begun
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Production, Prod(fl.G1, 10, fl.Model, fl.Die1))).Status);
    }

    /// <summary>M6: refusals carry their values separately, so the screen can show them in Hindi.</summary>
    [Fact]
    public async Task B3_M6_refusals_with_values_carry_them_as_arguments()
    {
        var D = new DateOnly(2031, 4, 10);
        await using var fl = await FloorAsync(D, "ARGS");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var id = await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 2, model: fl.Model, die: fl.Die1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, id, 1, Decisions.Return, "count")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Post(fl.OpG, $"/api/register/submissions/{id}/versions", new CorrectRequest(1, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 1, model: fl.Model, die: fl.Die1), "1"))).Status);
        var stale = await Decide(fl.SupA, id, 1, Decisions.Approve);
        Assert.Equal("stale_version", stale.Code);
        Assert.Equal(new[] { "1", "2" }, stale.Body.GetProperty("args").EnumerateArray().Select(a => a.GetString()).ToArray());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, id, 2, Decisions.Approve)).Status);
        var done = await Decide(fl.SupB, id, 2, Decisions.Approve);
        Assert.Equal("already_decided", done.Code);
        Assert.Equal("Approved and posted", done.Body.GetProperty("args")[0].GetString());
    }

    // ---------- B3: the plant's sheets stay; the register is reconciled with them, and feeds the morning dashboard ----------
    /// <summary>Replaces one numeric cell of an exported workbook (the "plant's sheet" with one figure written differently).</summary>
    private static byte[] PatchCell(byte[] file, string sheet, string cellRef, int value)
    {
        var book = Xlsx.Read(new MemoryStream(file));
        var idx = book.SheetNames.ToList().IndexOf(sheet) + 1;
        using var ms = new MemoryStream(); ms.Write(file);
        using (var z = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Update, true))
        {
            var e = z.GetEntry($"xl/worksheets/sheet{idx}.xml")!;
            string xml; using (var r = new StreamReader(e.Open())) xml = r.ReadToEnd();
            var c = System.Text.RegularExpressions.Regex.Match(xml, $"<c r=\"{cellRef}\"[^>]*?(/>|>.*?</c>)");
            Assert.True(c.Success, cellRef);
            xml = xml.Remove(c.Index, c.Length).Insert(c.Index, $"<c r=\"{cellRef}\"><v>{value}</v></c>");
            e.Delete();
            using var w = new StreamWriter(z.CreateEntry($"xl/worksheets/sheet{idx}.xml").Open(), new System.Text.UTF8Encoding(false));
            w.Write(xml);
        }
        return ms.ToArray();
    }

    private static async Task<Res> Reconcile(HttpClient c, byte[] file, string name, string? month = "2031-06")
    {
        using var form = new MultipartFormDataContent();
        if (month is not null) form.Add(new StringContent(month), "month");
        var part = new ByteArrayContent(file); part.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(part, "file", name);
        return await Read(await c.PostAsync("/api/register/reconcile", form));
    }

    /// <summary>B3: a closed day is exported as the plant's DPR workbook; the same workbook reconciles figure for figure; a sheet
    /// with one figure written differently is found on its day; each run is kept; roles are enforced; the register month passes
    /// the analysis dataset's checks (dry run). An open day is not exported.</summary>
    [Fact]
    public async Task B3_the_register_exports_the_DPR_workbook_and_reconciles_with_the_plants_sheets_day_by_day()
    {
        var D = new DateOnly(2031, 6, 3); var Open = D.AddDays(1);
        await using var fl = await FloorAsync(D, "DPR");
        int g = fl.G1, m = fl.M1;
        // defects come from the station's own list (the catalogue), never typed here
        var gcat = (await Get(fl.OpG, "/api/register/catalogue")).Body.GetProperty("GDC-CAST").EnumerateArray().ToList();
        var mcat = (await Get(fl.OpM, "/api/register/catalogue")).Body;
        var casting = gcat.First(d => d.GetProperty("category").GetString() == RejectCategory.Casting).GetProperty("name").GetString()!;
        var cram = mcat.GetProperty("MC-LINE").EnumerateArray().First(d => d.GetProperty("category").GetString() == RejectCategory.CRAM).GetProperty("name").GetString()!;
        var paintCause = mcat.GetProperty("REWORK").EnumerateArray().First(d => d.GetProperty("category").GetString() == "ReworkCause" && d.GetProperty("operation").GetString() == "Paint").GetProperty("name").GetString()!;

        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", g)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", m)).Status);
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(g, 100, fl.Model, fl.Die1));
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(g, RejectCategory.WarmUp, "GDC", "GDC", 2, model: fl.Model, die: fl.Die1));
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(g, RejectCategory.Casting, "GDC", "GDC", 1, casting, casting == "Others" ? "synthetic" : null, model: fl.Model, die: fl.Die1));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Production, Prod(m, 80, fl.Model));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(m, RejectCategory.Setting, "MC", "MC", 1, model: fl.Model));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(m, RejectCategory.CRAM, "MC", "GDC", 1, cram, model: fl.Model, die: fl.Die1));
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);   // B13 (Astra M5): a move starts a new stint after the last one (never the same stored instant)
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "REWORK", D, "A")).Status);
        await Punch(fl.OpM, "REWORK", D, "A", RegisterKinds.Rework, new RegisterPayload { ReworkStage = "PT", ReworkOperation = "Welding", Operations = 1 });
        await Punch(fl.OpM, "REWORK", D, "A", RegisterKinds.Rework, new RegisterPayload { ReworkStage = "FI", ReworkOperation = "Paint", Defect = paintCause, Operations = 2 });
        // R99: idle counts are fresh punches. Return to their stations first.
        fl.Clock.Now = fl.Clock.Now.AddSeconds(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", m)).Status);
        await ZeroForIdleMachines(fl.OpG, "GDC-CAST", fl.SupA, fl.Gdc, D, "A");
        await ZeroForIdleMachines(fl.OpM, "MC-LINE", fl.SupA, fl.Cnc, D, "A");
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D, "A")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpM, fl.Cnc, D, "A")).Status);
        Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupA, fl.Gdc, D, "A")).Body.GetProperty("status").GetString());
        Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupA, fl.Cnc, D, "A")).Body.GetProperty("status").GetString());
        foreach (var shop in new[] { fl.Gdc, fl.Cnc })
            foreach (var sh in new[] { "B", "C" })
                Assert.Equal(HttpStatusCode.OK, (await Post(fl.SupA, "/api/register/shifts/not-worked", new { shopId = shop, productionDate = D, shiftCode = sh, note = "Synthetic: one shift only." })).Status);
        // the next day has an approved entry but its shifts are still open: it is not exported
        fl.Clock.Now = fl.Clock.Now.AddDays(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", Open, "A", g)).Status);
        var late = await Punch(fl.OpG, "GDC-CAST", Open, "A", RegisterKinds.Production, Prod(g, 70, fl.Model, fl.Die1));
        await ApproveAll(fl.SupA, fl.Gdc, Open, "A");

        // the export: plant QM / management / admin only
        Assert.Equal("not_plant_reader", (await Get(fl.SupA, "/api/register/export/dpr?month=2031-06")).Code);
        Assert.Equal("month_invalid", (await Get(fl.Mgmt, "/api/register/export/dpr?month=June")).Code);
        var resp = await fl.Mgmt.GetAsync("/api/register/export/dpr?month=2031-06");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("Register_DPR_2031-06_SYNTHETIC.xlsx", resp.Content.Headers.ContentDisposition!.FileNameStar ?? resp.Content.Headers.ContentDisposition.FileName);
        Assert.Equal("2031-06-03", string.Join(",", resp.Headers.GetValues("X-Register-Days")));
        var file = await resp.Content.ReadAsByteArrayAsync();
        var book = Xlsx.Read(new MemoryStream(file));
        var tr = book.Sheet(DprSheets.Trends);
        var row = 40 + D.Day - 1;
        // GDC production, CR (warm-up + casting), machining (net), MR, CRAM, warm-up, machine setting (0: setting adds 0)
        Assert.Equal([100d, 3d, 80d, 0d, 1d, 2d, 0d], new[] { 1, 2, 6, 7, 10, 17, 18 }.Select(c => tr[row, c] is double v ? v : -1));
        Assert.Null(tr[row + 1, 1]);                                                                    // the open day: blank
        Assert.Contains(book.Sheet("Register export").Cells.Values.OfType<string>(), x => x.Contains("4 Jun") && x.Contains("shifts not final"));

        // the plant's sheet is the same: every figure agrees, and the run is kept
        Assert.Equal("not_reconciler", (await Reconcile(fl.OpG, file, "dpr.xlsx")).Code);
        Assert.Equal("not_reconciler", (await Reconcile(fl.Mgmt, file, "dpr.xlsx")).Code);
        Assert.Equal("not_reconciler", (await Reconcile(fl.SupA, file, "dpr.xlsx")).Code);   // B4 (Astra H5): a shop QM does not run plant-wide runs
        Assert.Equal("file_type", (await Reconcile(fl.Pqm, file, "dpr.csv")).Code);
        Assert.Equal("workbook_unreadable", (await Reconcile(fl.Pqm, System.Text.Encoding.UTF8.GetBytes("not a workbook"), "dpr.xlsx")).Code);
        var same = await Reconcile(fl.Pqm, file, "plant_dpr_june.xlsx");
        Assert.True(same.Status == HttpStatusCode.OK, same.ToString());
        var sum = same.Body.GetProperty("summary");
        Assert.True(sum.GetProperty("allAgree").GetBoolean(), sum.ToString());
        Assert.True(sum.GetProperty("agree").GetInt32() >= 10);
        Assert.Equal("2031-06-03", Assert.Single(sum.GetProperty("daysCompared").EnumerateArray()).GetString());

        // the plant's sheet has 101 cast on the 3rd: the day, the figure and both values are named
        var differ = await Reconcile(fl.Pqm, PatchCell(file, DprSheets.Trends, $"B{row + 1}", 101), "plant_dpr_june_v2.xlsx");
        Assert.Equal(HttpStatusCode.OK, differ.Status);
        var ds = differ.Body.GetProperty("summary");
        Assert.False(ds.GetProperty("allAgree").GetBoolean());
        Assert.Equal("2031-06-03", Assert.Single(ds.GetProperty("daysWithDifferences").EnumerateArray()).GetString());
        Assert.Contains(ds.GetProperty("lines").EnumerateArray(), l => l.GetProperty("status").GetString() == "Differs" && l.GetProperty("register").GetInt32() == 100 && l.GetProperty("sheet").GetInt32() == 101);

        var runs = await Get(fl.Mgmt, "/api/register/reconciliations?month=2031-06");
        Assert.Equal(HttpStatusCode.OK, runs.Status);
        Assert.Equal(["plant_dpr_june_v2.xlsx", "plant_dpr_june.xlsx"], runs.Body.EnumerateArray().Select(r => r.GetProperty("fileName").GetString()).Take(2));
        Assert.Equal("not_reconciler", (await Get(fl.OpG, "/api/register/reconciliations")).Code);
        Assert.Equal("not_reconciler", (await Get(fl.SupA, $"/api/register/reconciliations/{differ.Body.GetProperty("id").GetInt64()}")).Code);
        var detail = await Get(fl.Mgmt, $"/api/register/reconciliations/{differ.Body.GetProperty("id").GetInt64()}");
        Assert.Equal(64, detail.Body.GetProperty("fileSha256").GetString()!.Length);
        Assert.True(detail.Body.GetProperty("differs").GetInt32() >= 1);
        Assert.NotEmpty(detail.Body.GetProperty("detail").GetProperty("lines").EnumerateArray());
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterReconciliations WHERE FileName = 'plant_dpr_june_v2.xlsx' AND Differs > 0"));

        // the in-app link: the register month passes the analysis dataset's checks (administrator, dry run; nothing published)
        Assert.Equal(HttpStatusCode.Forbidden, (await fl.Mgmt.PostAsJsonAsync("/api/register/admin/analysis-dataset", new { month = "2031-06", dryRun = true })).StatusCode);
        Assert.Equal("no_complete_days", (await Post(fl.Admin, "/api/register/admin/analysis-dataset", new { month = "2031-08", dryRun = true })).Code);
        var dry = await Post(fl.Admin, "/api/register/admin/analysis-dataset", new { month = "2031-06", dryRun = true });
        Assert.True(dry.Status == HttpStatusCode.OK, dry.ToString());
        Assert.Equal(64, dry.Body.GetProperty("fingerprint").GetString()!.Length);
        Assert.False(dry.Body.GetProperty("published").GetBoolean());
        Assert.Empty(dry.Body.GetProperty("problems").EnumerateArray());
        Assert.Equal("2031-06-03", dry.Body.GetProperty("dataThrough").GetString());
        _ = late;
    }

    /// <summary>B3: plant set-up from one list (operators' stations by username, stations' machines by code). The dry run lists
    /// the changes and writes nothing; any problem refuses the whole list; the apply records each machine move.</summary>
    [Fact]
    public async Task B3_plant_setup_checks_the_whole_list_and_a_dry_run_writes_nothing()
    {
        var D = new DateOnly(2031, 6, 10);
        await using var fl = await FloorAsync(D, "SETUP");
        Task<int> HistoryCount() => SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterStationMachineHistory");
        var historyBefore = await HistoryCount();
        var op = await F.CreateUserAsync("QualityInspector", "GDC");
        var sup = await F.CreateUserAsync("Supervisor", "GDC");
        var gcode = await SqlFixture.Scalar<string>(F.MasterCs, $"SELECT MachineCode FROM qa.Machines WHERE Id = {fl.G1}");
        var mcode = await SqlFixture.Scalar<string>(F.MasterCs, $"SELECT MachineCode FROM qa.Machines WHERE Id = {fl.M1}");
        object Req(bool dry, params object[] ops) => new { dryRun = dry, operators = ops, stations = new[] { new { station = "GDC-CAST", machines = new[] { gcode } } } };
        try
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await fl.SupA.PostAsJsonAsync("/api/register/admin/setup", Req(true))).StatusCode);
            var dry = await Post(fl.Admin, "/api/register/admin/setup", Req(true, new { username = op.Username, stations = new[] { "GDC-CAST" } }));
            Assert.True(dry.Status == HttpStatusCode.OK, dry.ToString());
            Assert.True(dry.Body.GetProperty("dryRun").GetBoolean());
            Assert.False(dry.Body.GetProperty("applied").GetBoolean());
            Assert.Empty(dry.Body.GetProperty("problems").EnumerateArray());
            var changes = dry.Body.GetProperty("changes").EnumerateArray().Select(c => c.GetString()!).ToList();
            Assert.Contains($"{op.Username}: stations none → GDC-CAST", changes);
            Assert.Contains($"GDC-CAST: + {gcode}", changes);
            Assert.Equal(historyBefore, await HistoryCount());   // nothing written

            // every problem is named and nothing is written: unknown account, not an operator, a station of another shop,
            // a machine of another shop, a machine at two stations
            var bad = await Post(fl.Admin, "/api/register/admin/setup", new
            {
                dryRun = false,
                operators = new object[] { new { username = "nobody.syn", stations = new[] { "GDC-CAST" } }, new { username = sup.Username, stations = new[] { "GDC-CAST" } },
                    new { username = op.Username, stations = new[] { "MC-LINE" } } },
                stations = new object[] { new { station = "GDC-CAST", machines = new[] { gcode, mcode } }, new { station = "GDC-HT", machines = new[] { gcode } } },
            });
            Assert.Equal(HttpStatusCode.OK, bad.Status);
            Assert.False(bad.Body.GetProperty("applied").GetBoolean());
            var p = bad.Body.GetProperty("problems").EnumerateArray().Select(x => x.GetString()!).ToList();
            Assert.Contains(p, x => x.Contains("no account \"nobody.syn\""));
            Assert.Contains(p, x => x.Contains(sup.Username) && x.Contains("not an operator account"));
            Assert.Contains(p, x => x.Contains("not assigned to the shop of MC-LINE"));
            Assert.Contains(p, x => x.Contains($"no active machine \"{mcode}\""));
            Assert.Contains(p, x => x.Contains($"{gcode} is also listed at GDC-CAST"));
            Assert.Equal(historyBefore, await HistoryCount());
            Assert.DoesNotContain((await Get(fl.Admin, "/api/register/admin/stations/history")).Body.EnumerateArray(),
                h => h.GetProperty("machineId").GetInt32() == fl.G1);

            var apply = await Post(fl.Admin, "/api/register/admin/setup", Req(false, new { username = op.Username, stations = new[] { "GDC-CAST" } }));
            Assert.True(apply.Body.GetProperty("applied").GetBoolean(), apply.ToString());
            Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, $"SELECT COUNT(*) FROM qa.UserStations WHERE UserId = {op.Id}"));
            Assert.Contains((await Get(fl.Admin, "/api/register/admin/stations/history")).Body.EnumerateArray(), h => h.GetProperty("machineId").GetInt32() == fl.G1);
            var again = await Post(fl.Admin, "/api/register/admin/setup", Req(true, new { username = op.Username, stations = new[] { "GDC-CAST" } }));
            Assert.Equal(["No change: the set-up already matches."], again.Body.GetProperty("changes").EnumerateArray().Select(c => c.GetString()));
        }
        finally
        {
            Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync("/api/register/admin/stations/GDC-CAST/machines", Array.Empty<int>())).StatusCode);
            await ForgetStationMapAsync();
        }
    }

    // ---------- B4: Astra's B3 findings ----------
    private static async Task NotWorked(HttpClient c, int shop, DateOnly d, string sh) =>
        Assert.Equal(HttpStatusCode.OK, (await Post(c, "/api/register/shifts/not-worked", new { shopId = shop, productionDate = d, shiftCode = sh, note = "Synthetic: not worked." })).Status);

    /// <summary>B4 (Astra H5, H2, H1, M2, M4, H9): reconciliation runs are plant-wide (plant QM and administrator run them;
    /// Management reads them; a shop QM does neither); the chosen month travels with the upload and another month is refused;
    /// every date of the month is in the run's coverage, kept with its controls and notes, and an interim result is never a
    /// complete monthly one; a final shift cannot be started again; the month is read as one snapshot (a change during the read
    /// is read again) and the analysis publish is bound to the fingerprint of its dry run.</summary>
    [Fact]
    public async Task B4_reconciliation_is_plant_wide_month_bound_and_every_date_is_accounted_for()
    {
        var D1 = new DateOnly(2031, 9, 1); var D = new DateOnly(2031, 9, 2);
        await using var fl = await FloorAsync(D, "B4R");
        int g = fl.G1, m = fl.M1;
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        // the 1st was not worked anywhere: final, no entries
        foreach (var shop in new[] { fl.Gdc, fl.Cnc }) foreach (var sh in new[] { "A", "B", "C" }) await NotWorked(fl.SupA, shop, D1, sh);
        foreach (var shop in new[] { fl.Gdc, fl.Cnc }) foreach (var sh in new[] { "B", "C" }) await NotWorked(fl.SupA, shop, D, sh);
        // the 2nd: machining complete and closed; casting has its count approved and a warm-up slip still awaiting approval
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", m)).Status);
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Production, Prod(m, 80, fl.Model) with { NoRejectsConfirmed = true });
        await ZeroForIdleMachines(fl.OpM, "MC-LINE", fl.SupA, fl.Cnc, D, "A");
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpM, fl.Cnc, D, "A")).Status);
        var cnc = await Close(fl.SupA, fl.Cnc, D, "A");
        Assert.True(cnc.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, cnc.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", g)).Status);
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Production, Prod(g, 100, fl.Model, fl.Die1));
        await ZeroForIdleMachines(fl.OpG, "GDC-CAST", fl.SupA, fl.Gdc, D, "A");
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(g, RejectCategory.WarmUp, "GDC", "GDC", 3, model: fl.Model, die: fl.Die1));

        // H9: between the reads of the export, the warm-up slip is approved and the casting shift closed. The first read (figures
        // without the slip, the day then found closed) is discarded and the month read again: the day carries the slip.
        hook.BetweenReads = async attempt =>
        {
            if (attempt != 1) return;
            await ApproveAll(fl.SupA, fl.Gdc, D, "A");
            Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D, "A")).Status);
            Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupA, fl.Gdc, D, "A")).Body.GetProperty("status").GetString());
        };
        var raced = await fl.Mgmt.GetAsync("/api/register/export/dpr?month=2031-09");
        hook.BetweenReads = null;
        Assert.Equal(HttpStatusCode.OK, raced.StatusCode);
        Assert.Equal("2", raced.Headers.GetValues("X-Register-Reads").Single());
        Assert.Equal("2031-09-02", raced.Headers.GetValues("X-Register-Days").Single());
        var file = await raced.Content.ReadAsByteArrayAsync();
        var tr = Xlsx.Read(new MemoryStream(file)).Sheet(DprSheets.Trends);
        Assert.Equal((100d, 3d, 3d), ((double)tr[41, 1]!, (double)tr[41, 2]!, (double)tr[41, 17]!));   // GDC 100, CR 3 = the warm-up approved during the read
        var quiet = await fl.Mgmt.GetAsync("/api/register/export/dpr?month=2031-09");
        Assert.Equal("1", quiet.Headers.GetValues("X-Register-Reads").Single());
        Assert.Equal(file, await quiet.Content.ReadAsByteArrayAsync());                                  // the same snapshot, byte for byte

        // B5 (Astra H7): master data the eligibility and the rosters depend on also force a fresh read when they change between the
        // reads: a shift definition, and a machine's in-service history (an audit event of the machine).
        hook.BetweenReads = async attempt => { if (attempt == 1) await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.ShiftDefinitions SET ShiftName = ShiftName + N'*' WHERE ShiftCode = 'C'; SELECT 1"); };
        var shiftRaced = await fl.Mgmt.GetAsync("/api/register/export/dpr?month=2031-09");
        hook.BetweenReads = null;
        await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.ShiftDefinitions SET ShiftName = LEFT(ShiftName, LEN(ShiftName) - 1) WHERE ShiftCode = 'C' AND ShiftName LIKE N'%*'; SELECT 1");
        Assert.Equal(HttpStatusCode.OK, shiftRaced.StatusCode);
        Assert.Equal("2", shiftRaced.Headers.GetValues("X-Register-Reads").Single());
        hook.BetweenReads = async attempt => { if (attempt == 1) await SqlFixture.Scalar<int>(F.MasterCs, $"INSERT qa.AuditLog (Action, EntityType, EntityId, NewValue) VALUES (N'MACHINE_NOTE', N'Machine', N'{g}', N'synthetic B5 test'); SELECT 1"); };
        var machineRaced = await fl.Mgmt.GetAsync("/api/register/export/dpr?month=2031-09");
        hook.BetweenReads = null;
        Assert.Equal(HttpStatusCode.OK, machineRaced.StatusCode);
        Assert.Equal("2", machineRaced.Headers.GetValues("X-Register-Reads").Single());

        // M4: the closed shift is not started again
        var again = await Start(fl.OpG, "GDC-CAST", D, "A", g);
        Assert.Equal((HttpStatusCode.Conflict, "shift_final"), (again.Status, again.Code));

        // H5: plant-wide runs
        Assert.Equal("not_reconciler", (await Reconcile(fl.SupA, file, "dpr.xlsx", "2031-09")).Code);
        Assert.Equal("not_reconciler", (await Reconcile(fl.Mgmt, file, "dpr.xlsx", "2031-09")).Code);
        Assert.Equal("not_reconciler", (await Reconcile(fl.Admin, file, "dpr.xlsx", "2031-09")).Code);   // B5 (Astra M1): the plant QM only
        Assert.Equal("not_reconciler", (await Get(fl.SupA, "/api/register/reconciliations?month=2031-09")).Code);
        // M2: the month is chosen, sent and checked
        Assert.Equal("month_invalid", (await Reconcile(fl.Pqm, file, "dpr.xlsx", null)).Code);
        var wrong = await Reconcile(fl.Pqm, file, "dpr.xlsx", "2031-08");
        Assert.Equal("month_mismatch", wrong.Code);
        Assert.Equal(["2031-09", "2031-08"], wrong.Body.GetProperty("args").EnumerateArray().Select(a => a.GetString()));

        // H2: the run covers every date; the 3rd onwards has not come yet, so this is an interim result
        var run = await Reconcile(fl.Pqm, file, "plant_dpr_sept.xlsx", "2031-09");
        Assert.True(run.Status == HttpStatusCode.OK, run.ToString());
        Assert.Equal("Plant", run.Body.GetProperty("scope").GetString());
        var sum = run.Body.GetProperty("summary");
        Assert.True(sum.GetProperty("allAgree").GetBoolean(), sum.ToString());
        Assert.False(sum.GetProperty("monthComplete").GetBoolean());
        Assert.Equal("Interim: monthly reconciliation incomplete", sum.GetProperty("status").GetString());
        var cov = sum.GetProperty("coverage").EnumerateArray().ToDictionary(c => c.GetProperty("date").GetString()!, c => c.GetProperty("coverage").GetString());
        Assert.Equal(30, cov.Count);
        Assert.Equal((ReconDay.Neither, ReconDay.Compared, DprDayState.NotReached), (cov["2031-09-01"], cov["2031-09-02"], cov["2031-09-03"]));

        // H1: the sheet's Rej. Qty of the model's row on the 2nd (day 2's block is rows 44-82) typed wrong: a failed control, no all-clear
        var gdcSheet = Xlsx.Read(new MemoryStream(file)).Sheet(DprSheets.Gdc);
        var modelRow = Enumerable.Range(43, 39).Single(r => gdcSheet.Text(r, 2) == "SYN-MODEL-B4R") + 1;
        var bad = await Reconcile(fl.Pqm, PatchCell(file, DprSheets.Gdc, $"AE{modelRow}", 91), "plant_dpr_sept_v2.xlsx", "2031-09");
        var bs = bad.Body.GetProperty("summary");
        Assert.False(bs.GetProperty("allAgree").GetBoolean());
        var control = Assert.Single(bs.GetProperty("controls").EnumerateArray());
        Assert.Equal(($"GDC Stage!AE{modelRow}", "91", "3"), (control.GetProperty("where").GetString(), control.GetProperty("recorded").GetString(), control.GetProperty("expected").GetString()));

        // the kept runs: Management lists and opens them; the coverage, controls and notes come back with a reopened run
        var list = await Get(fl.Mgmt, "/api/register/reconciliations?month=2031-09");
        var first = list.Body.EnumerateArray().First();
        Assert.Equal(("plant_dpr_sept_v2.xlsx", "Plant", false, 1), (first.GetProperty("fileName").GetString(), first.GetProperty("scope").GetString(), first.GetProperty("monthComplete").GetBoolean(), first.GetProperty("controls").GetInt32()));
        var detail = (await Get(fl.Mgmt, $"/api/register/reconciliations/{bad.Body.GetProperty("id").GetInt64()}")).Body.GetProperty("detail");
        Assert.Equal(30, detail.GetProperty("coverage").GetArrayLength());
        Assert.Single(detail.GetProperty("controls").EnumerateArray());
        Assert.Equal("Interim: monthly reconciliation incomplete", detail.GetProperty("status").GetString());
        Assert.True(detail.GetProperty("notes").GetArrayLength() >= 0);
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterReconciliations WHERE FileName = 'plant_dpr_sept_v2.xlsx' AND Scope = N'Plant' AND Controls = 1 AND MonthComplete = 0"));

        // H9 and H5: the analysis publish carries its dry run's fingerprint and names every contributing shop
        var dry = await Post(fl.Admin, "/api/register/admin/analysis-dataset", new { month = "2031-09", dryRun = true });
        Assert.True(dry.Status == HttpStatusCode.OK, dry.ToString());
        var fp = dry.Body.GetProperty("fingerprint").GetString()!;
        Assert.Equal("register_changed", (await Post(fl.Admin, "/api/register/admin/analysis-dataset", new { month = "2031-09", dryRun = false })).Code);
        Assert.Equal("register_changed", (await Post(fl.Admin, "/api/register/admin/analysis-dataset", new { month = "2031-09", dryRun = false, fingerprint = new string('0', 64) })).Code);
        Guid? current = dry.Body.TryGetProperty("currentRevision", out var cr) && cr.ValueKind == JsonValueKind.String ? cr.GetGuid() : null;
        var pub = await Post(fl.Admin, "/api/register/admin/analysis-dataset", new { month = "2031-09", dryRun = false, fingerprint = fp, basedOnRevision = current, confirmPeriodChange = true });
        Assert.True(pub.Status == HttpStatusCode.OK && pub.Body.GetProperty("published").GetBoolean(), pub.ToString());
        var info = await Get(fl.Admin, "/api/analysis/dataset");
        Assert.Equal(["CNC", "GDC"], info.Body.GetProperty("shopCodes").EnumerateArray().Select(x => x.GetString()));
    }

    /// <summary>B6 (Astra H6, H7, H8): a model renamed between the two reads of a month is exported under its new name (every input
    /// is read again on the retry, not only the figures); a shift reopened by the plant QM after it was confirmed as not worked is
    /// open, so its day is not final, even with no entry or attendance; a retired shop keeps its approved history in the month.</summary>
    [Fact]
    public async Task B6_a_retry_rereads_names_a_reopened_shift_is_open_and_a_retired_shop_keeps_its_history()
    {
        var D1 = new DateOnly(2031, 10, 1); var D = new DateOnly(2031, 10, 2);
        await using var fl = await FloorAsync(D, "B6");
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        foreach (var shop in new[] { fl.Gdc, fl.Cnc }) foreach (var sh in new[] { "A", "B", "C" }) await NotWorked(fl.SupA, shop, D1, sh);
        foreach (var sh in new[] { "A", "B", "C" }) await NotWorked(fl.SupA, fl.Gdc, D, sh);
        foreach (var sh in new[] { "B", "C" }) await NotWorked(fl.SupA, fl.Cnc, D, sh);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Production, Prod(fl.M1, 80, fl.Model) with { NoRejectsConfirmed = true });
        await ZeroForIdleMachines(fl.OpM, "MC-LINE", fl.SupA, fl.Cnc, D, "A");
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpM, fl.Cnc, D, "A")).Status);
        Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupA, fl.Cnc, D, "A")).Body.GetProperty("status").GetString());
        string ModelOnDay2(byte[] f)
        {
            var mr = Xlsx.Read(new MemoryStream(f)).Sheet(DprSheets.Mr);
            return Enumerable.Range(43, 39).Select(r => mr.Text(r, 2)).Single(n => n.StartsWith("SYN-MODEL-B6", StringComparison.Ordinal));
        }
        try
        {
            // H6: the model is renamed between the reads; the retry exports the new name
            hook.BetweenReads = async attempt => { if (attempt == 1) await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.RegisterModels SET ModelName = N'SYN-MODEL-B6-NEW' WHERE ModelName = N'SYN-MODEL-B6'; SELECT 1"); };
            var renamed = await fl.Mgmt.GetAsync("/api/register/export/dpr?month=2031-10");
            hook.BetweenReads = null;
            Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
            Assert.Equal("2", renamed.Headers.GetValues("X-Register-Reads").Single());
            Assert.Equal("SYN-MODEL-B6-NEW", ModelOnDay2(await renamed.Content.ReadAsByteArrayAsync()));

            // H8: the machining shop is retired; its approved day stays in the month, unchanged
            var before = await fl.Mgmt.GetAsync("/api/register/export/dpr?month=2031-10");
            var beforeFile = await before.Content.ReadAsByteArrayAsync();
            Assert.Equal("2031-10-02", before.Headers.GetValues("X-Register-Days").Single());
            Assert.Equal(80d, (double)Xlsx.Read(new MemoryStream(beforeFile)).Sheet(DprSheets.Trends)[41, DprLayout.TMc]!);
            await SqlFixture.Scalar<int>(F.MasterCs, $"UPDATE qa.Shops SET IsActive = 0 WHERE Id = {fl.Cnc}; SELECT 1");
            var retired = await fl.Mgmt.GetAsync("/api/register/export/dpr?month=2031-10");
            Assert.Equal(HttpStatusCode.OK, retired.StatusCode);
            Assert.Equal("2031-10-02", retired.Headers.GetValues("X-Register-Days").Single());
            Assert.Equal(beforeFile, await retired.Content.ReadAsByteArrayAsync());
            await SqlFixture.Scalar<int>(F.MasterCs, $"UPDATE qa.Shops SET IsActive = 1 WHERE Id = {fl.Cnc}; SELECT 1");

            // H7: casting A on the 1st, confirmed as not worked, is reopened by the plant QM. With no entry and nobody started, it is
            // still open: the morning screen lists it and a fresh reconciliation shows the 1st as open, not final.
            var quiet = await Reconcile(fl.Pqm, beforeFile, "plant_dpr_oct.xlsx", "2031-10");
            var cov0 = quiet.Body.GetProperty("summary").GetProperty("coverage").EnumerateArray().ToDictionary(c => c.GetProperty("date").GetString()!, c => c.GetProperty("coverage").GetString());
            Assert.Equal(ReconDay.Neither, cov0["2031-10-01"]);
            var reopened = await Read(await fl.Pqm.PostAsJsonAsync("/api/register/shifts/reopen", new { shopId = fl.Gdc, productionDate = D1, shiftCode = "A", reason = "Synthetic: a late slip may follow." }));
            Assert.True(reopened.Status == HttpStatusCode.OK, reopened.ToString());
            var open = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D1:yyyy-MM-dd}")).Body.GetProperty("openShifts").EnumerateArray().Select(x => x.GetString()).ToList();
            Assert.Contains("GDC A: Reopened", open);
            var fresh = await Reconcile(fl.Pqm, beforeFile, "plant_dpr_oct_v2.xlsx", "2031-10");
            var cov = fresh.Body.GetProperty("summary").GetProperty("coverage").EnumerateArray().ToDictionary(c => c.GetProperty("date").GetString()!, c => c.GetProperty("coverage").GetString());
            Assert.Equal(DprDayState.Open, cov["2031-10-01"]);
            Assert.Equal("Interim: monthly reconciliation incomplete", fresh.Body.GetProperty("summary").GetProperty("status").GetString());
            // the earlier run is kept as it was (a dated record)
            var runs = (await Get(fl.Mgmt, "/api/register/reconciliations?month=2031-10")).Body.EnumerateArray().Select(x => x.GetProperty("fileName").GetString()).ToList();
            Assert.Contains("plant_dpr_oct.xlsx", runs);
            // confirmed as not worked again, the day is final again
            await NotWorked(fl.SupA, fl.Gdc, D1, "A");
            Assert.DoesNotContain("GDC A: Reopened", (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D1:yyyy-MM-dd}")).Body.GetProperty("openShifts").EnumerateArray().Select(x => x.GetString()));
        }
        finally
        {
            hook.BetweenReads = null;
            await SqlFixture.Scalar<int>(F.MasterCs, $"UPDATE qa.Shops SET IsActive = 1 WHERE Id = {fl.Cnc}; UPDATE qa.RegisterModels SET ModelName = N'SYN-MODEL-B6' WHERE ModelName = N'SYN-MODEL-B6-NEW'; SELECT 1");
        }
    }

    /// <summary>B7 (Astra H1): retiring an entry id and inserting it take the same lock. A stored entry is returned, never retired;
    /// a retired id is refused when its late send arrives (409 id_retired) and nothing is stored; someone else's id is not theirs to
    /// retire. Run together, a send and a retire of one id never both succeed.</summary>
    [Fact]
    public async Task B7_H1_a_retired_entry_id_is_never_stored_and_a_stored_one_is_never_retired()
    {
        var D = new DateOnly(2031, 12, 3);
        await using var fl = await FloorAsync(D, "B7H1");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        RegisterPayload R(int q) => Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", q, "Cold Shot", model: fl.Model, die: fl.Die1);
        // a stored entry: retire answers with it (it arrived), and nothing is retired
        var stored = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(1), stored)).Status);
        var held = await Post(fl.OpG, $"/api/register/submissions/{stored}/retire", new { });
        Assert.Equal(HttpStatusCode.OK, held.Status);
        Assert.False(held.Body.GetProperty("retired").GetBoolean());
        Assert.Equal(stored.ToString(), held.Body.GetProperty("held").GetProperty("submission").GetProperty("submissionId").GetString());
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterRetiredIds WHERE SubmissionId = @id", ("@id", stored)));
        // another person cannot retire it
        Assert.Equal("submission_id_reused", (await Post(fl.OpM, $"/api/register/submissions/{stored}/retire", new { })).Code);
        // an id never stored: retired; its late send is refused and nothing is stored; retiring again gives the same answer
        var lost = Guid.NewGuid();
        var r1 = await Post(fl.OpG, $"/api/register/submissions/{lost}/retire", new { });
        Assert.True(r1.Body.GetProperty("retired").GetBoolean(), r1.ToString());
        var late = await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(2), lost);
        Assert.Equal((HttpStatusCode.Conflict, "id_retired"), (late.Status, late.Code));
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", lost)));
        Assert.True((await Post(fl.OpG, $"/api/register/submissions/{lost}/retire", new { })).Body.GetProperty("retired").GetBoolean());
        // a send and a retire of the same id at the same moment: exactly one wins
        for (var i = 0; i < 8; i++)
        {
            var id = Guid.NewGuid();
            var send = Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(3), id);
            var retire = Post(fl.OpG, $"/api/register/submissions/{id}/retire", new { });
            await Task.WhenAll(send, retire);
            var subs = await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", id));
            var tomb = await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterRetiredIds WHERE SubmissionId = @id", ("@id", id));
            Assert.Equal(1, subs + tomb);
            if (subs == 1) Assert.False(retire.Result.Body.GetProperty("retired").GetBoolean());
            else Assert.Equal("id_retired", send.Result.Code);
        }
    }

    /// <summary>B8 (Astra M3): only an operator settles an entry number (the only role whose entries wait in a tablet outbox), and a
    /// retirement belongs to the operator who made it: another person asking for the same number is refused.</summary>
    [Fact]
    public async Task B8_M3_only_the_operator_who_retired_a_number_holds_its_retirement()
    {
        var D = new DateOnly(2031, 12, 4);
        await using var fl = await FloorAsync(D, "B8M3");
        foreach (var who in new[] { fl.Mgmt, fl.SupA, fl.Pqm, fl.Admin })
        {
            var id = Guid.NewGuid();
            var r = await Post(who, $"/api/register/submissions/{id}/retire", new { });
            Assert.Equal((HttpStatusCode.Forbidden, "retire_not_allowed"), (r.Status, r.Code));
            Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterRetiredIds WHERE SubmissionId = @id", ("@id", id)));
        }
        var lost = Guid.NewGuid();
        Assert.True((await Post(fl.OpG, $"/api/register/submissions/{lost}/retire", new { })).Body.GetProperty("retired").GetBoolean());
        var other = await Post(fl.OpM, $"/api/register/submissions/{lost}/retire", new { });
        Assert.Equal((HttpStatusCode.Conflict, "submission_id_reused"), (other.Status, other.Code));
        Assert.Equal(fl.OpGId, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT RetiredBy FROM qa.RegisterRetiredIds WHERE SubmissionId = @id", ("@id", lost)));
        Assert.True((await Post(fl.OpG, $"/api/register/submissions/{lost}/retire", new { })).Body.GetProperty("retired").GetBoolean());
        // B8 (Astra M5): the retired-id table has its own version marker
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script = N'19b_register_retired_ids'"));
    }

    /// <summary>B9 (Astra H1): a retired entry id is corrected at most once, whichever tab, screen or version sends the corrections:
    /// the correction names the id it replaces and the server links them under that id's lock. An operator's entry from an older
    /// register app (no version, or an older one) is refused before anything is stored. Concurrent corrections: exactly one stored.</summary>
    [Fact]
    public async Task B9_H1_a_retired_id_has_one_correction_and_an_older_app_is_refused()
    {
        var D = new DateOnly(2031, 12, 5);
        await using var fl = await FloorAsync(D, "B9H1");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        RegisterPayload R(int q) => Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", q, "Cold Shot", model: fl.Model, die: fl.Die1);
        async Task<int> Stored(Guid id) => await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", id));
        // an older app (no version; version 8): refused, nothing stored
        foreach (int? app in new int?[] { null, 8 })
        {
            var id = Guid.NewGuid();
            var old = await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(1), id, app: app);
            Assert.Equal((HttpStatusCode.Conflict, "app_out_of_date"), (old.Status, old.Code));
            Assert.Equal(0, await Stored(id));
        }
        // a retired id: the first correction is linked and stored; a repeat of it is answered as already submitted; a second,
        // different correction (another tab's or screen's) is refused and not stored
        var x = Guid.NewGuid();
        Assert.True((await Post(fl.OpG, $"/api/register/submissions/{x}/retire", new { })).Body.GetProperty("retired").GetBoolean());
        var r1 = Guid.NewGuid(); var r2 = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(9), r1, replaces: x)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(9), r1, replaces: x)).Status);
        var second = await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(9), r2, replaces: x);
        Assert.Equal((HttpStatusCode.Conflict, "already_corrected"), (second.Status, second.Code));
        Assert.Equal((1, 0), (await Stored(r1), await Stored(r2)));
        Assert.Equal(r1, await SqlFixture.Scalar<Guid>(F.MasterCs, "SELECT ReplacedBy FROM qa.RegisterRetiredIds WHERE SubmissionId = @id", ("@id", x)));
        // a correction of an id that was never retired, of another operator's retired id, or of itself: refused, nothing stored
        var notRetired = await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(9), Guid.NewGuid(), replaces: r1);
        Assert.Equal((HttpStatusCode.Conflict, "replaces_not_retired"), (notRetired.Status, notRetired.Code));
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var y = Guid.NewGuid();
        Assert.True((await Post(fl.OpM, $"/api/register/submissions/{y}/retire", new { })).Body.GetProperty("retired").GetBoolean());
        var foreign = await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(9), Guid.NewGuid(), replaces: y);
        Assert.Equal((HttpStatusCode.Conflict, "submission_id_reused"), (foreign.Status, foreign.Code));
        var self = Guid.NewGuid();
        Assert.Equal("replaces_invalid", (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(9), self, replaces: self)).Code);
        // two corrections of one retired id at the same moment: exactly one is stored
        for (var i = 0; i < 6; i++)
        {
            var z = Guid.NewGuid();
            Assert.True((await Post(fl.OpG, $"/api/register/submissions/{z}/retire", new { })).Body.GetProperty("retired").GetBoolean());
            var a = Guid.NewGuid(); var b = Guid.NewGuid();
            var sa = Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(4), a, replaces: z);
            var sb = Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(4), b, replaces: z);
            await Task.WhenAll(sa, sb);
            Assert.Equal(1, await Stored(a) + await Stored(b));
            Assert.Contains("already_corrected", new[] { sa.Result.Code, sb.Result.Code });
        }
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.SchemaVersions WHERE Script = N'19c_register_replacements'"));
    }

    /// <summary>B10 (Astra B9 review): H3 a punch needs an open stint (refused after the operator handed over; sent again after a new
    /// start); M1 one correction per ORIGINAL retired id, the earlier attempt linked for the audit; M3 a refusal or a lost insert
    /// never consumes a predecessor link (also under concurrent requests for one id); M4 a replay must name the same predecessors,
    /// and an amendment cannot also be a tablet correction.</summary>
    [Fact]
    public async Task B10_stints_original_links_rollback_and_replay()
    {
        var D = new DateOnly(2031, 12, 6);
        await using var fl = await FloorAsync(D, "B10");
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        RegisterPayload R(int q, string? rem = null) => Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", q, "Cold Shot", remarks: rem, model: fl.Model, die: fl.Die1);
        async Task<int> Stored(Guid id) => await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", id));
        async Task<Guid?> ReplacedBy(Guid id) => await SqlFixture.Scalar<string>(F.MasterCs, "SELECT ISNULL(CONVERT(nvarchar(36), ReplacedBy), N'') FROM qa.RegisterRetiredIds WHERE SubmissionId = @id", ("@id", id)) is { Length: > 0 } s ? Guid.Parse(s) : null;
        async Task<Guid> Retired(HttpClient c) { var g = Guid.NewGuid(); Assert.True((await Post(c, $"/api/register/submissions/{g}/retire", new { })).Body.GetProperty("retired").GetBoolean()); return g; }
        Task<Res> S(Guid id, RegisterPayload p, Guid? replaces = null, Guid? attempt = null, string shift = "A") => Submit(fl.OpG, "GDC-CAST", D, shift, RegisterKinds.Rejection, p, id, replaces: replaces, attempt: attempt);

        // M1: original R, an earlier attempt C1 (retired, never stored); C2 corrects R and names C1: both linked to C2. A correction
        // naming only C1, or naming R again, is refused; a replay must name the same pair
        var r = await Retired(fl.OpG); var c1 = await Retired(fl.OpG); var c2 = Guid.NewGuid();
        Assert.Equal("replaces_invalid", (await S(Guid.NewGuid(), R(9), replaces: null, attempt: c1)).Code);
        Assert.Equal("replaces_invalid", (await S(Guid.NewGuid(), R(9), replaces: r, attempt: r)).Code);
        Assert.Equal(HttpStatusCode.Created, (await S(c2, R(9), r, c1)).Status);
        Assert.Equal((c2, c2), ((await ReplacedBy(r))!.Value, (await ReplacedBy(c1))!.Value));
        Assert.Equal("already_corrected", (await S(Guid.NewGuid(), R(9), c1)).Code);
        Assert.Equal("already_corrected", (await S(Guid.NewGuid(), R(9), r)).Code);
        Assert.Equal(HttpStatusCode.OK, (await S(c2, R(9), r, c1)).Status);
        // M4: a replay that names fewer, other or no predecessors is a different request
        Assert.Equal("submission_id_reused", (await S(c2, R(9), r)).Code);
        Assert.Equal("submission_id_reused", (await S(c2, R(9))).Code);
        var plain = Guid.NewGuid(); var p0 = await Retired(fl.OpG);
        Assert.Equal(HttpStatusCode.Created, (await S(plain, R(2, "SYN-B10-PLAIN"))).Status);
        Assert.Equal("submission_id_reused", (await S(plain, R(2, "SYN-B10-PLAIN"), p0)).Code);
        Assert.Null(await ReplacedBy(p0));
        // M4: an amendment that also names a tablet correction is refused before anything is written
        var amendBoth = await Submit(fl.SupA, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(2), Guid.NewGuid(), amends: plain, reason: "Synthetic", replaces: p0);
        Assert.Equal((HttpStatusCode.BadRequest, "replaces_invalid"), (amendBoth.Status, amendBoth.Code));
        Assert.Null(await ReplacedBy(p0));
        // M3: a refusal after the original was linked rolls the link back: the attempt C3 already belongs to another correction
        var r2 = await Retired(fl.OpG); var c3 = await Retired(fl.OpG); var z = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await S(z, R(3), c3)).Status);
        Assert.Equal("already_corrected", (await S(Guid.NewGuid(), R(3), r2, c3)).Code);
        Assert.Null(await ReplacedBy(r2));
        Assert.Equal(HttpStatusCode.Created, (await S(Guid.NewGuid(), R(3), r2)).Status);
        // M3: an ordinary entry and a correction sent at once under ONE id: whichever wins, the predecessor is linked only to a
        // correction that was stored, and stays free for the next legitimate correction otherwise
        for (var i = 0; i < 6; i++)
        {
            var pred = await Retired(fl.OpG); var x = Guid.NewGuid();
            var a = S(x, R(5, "SYN-B10-RACE-PLAIN")); var b = S(x, R(6, "SYN-B10-RACE-CORR"), pred);
            await Task.WhenAll(a, b);
            Assert.Equal(1, await Stored(x));
            var corrWon = b.Result.Status == HttpStatusCode.Created;
            Assert.Equal(corrWon ? x : null, await ReplacedBy(pred));
            if (!corrWon) Assert.Equal(HttpStatusCode.Created, (await S(Guid.NewGuid(), R(6), pred)).Status);
        }
        // H3: after the operator hands over, a punch of that stint is refused and not stored; started again, it is accepted
        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: shift B has begun
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "B", fl.G1)).Status);
        Assert.Equal(HttpStatusCode.Created, (await S(Guid.NewGuid(), R(1), shift: "B")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D, "B")).Status);
        var late = Guid.NewGuid();
        var refused = await S(late, R(1, "SYN-B10-AFTER-HANDOVER"), shift: "B");
        Assert.Equal((HttpStatusCode.Conflict, "stint_ended"), (refused.Status, refused.Code));
        Assert.Equal(0, await Stored(late));
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "B", fl.G1)).Status);
        Assert.Equal(HttpStatusCode.Created, (await S(late, R(1, "SYN-B10-AFTER-HANDOVER"), shift: "B")).Status);
    }

    /// <summary>B11 (Astra H3, H4, M2, M3, L1). A Close names its stint and carries its own number: a delayed Close of shift A ends
    /// nothing of shift B; a repeat is answered, never done twice; a Close the tablet cancelled is refused when it arrives. A punch
    /// names the stint it was punched in (handover, restart, move, late delivery: accepted). A handover the QM confirmed ends the stint
    /// for the screen and the punch alike. A replay naming the original and the attempt the other way round is refused.</summary>
    [Fact]
    public async Task B11_close_numbers_stints_and_correction_roles()
    {
        var D = new DateOnly(2031, 12, 13);
        await using var fl = await FloorAsync(D, "B11");
        RegisterPayload R(int q, string? rem = null) => Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", q, "Cold Shot", remarks: rem, model: fl.Model, die: fl.Die1);
        async Task<int> Stored(Guid id) => await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", id));
        async Task<(bool Ended, bool HandedOver)> StintRow(Guid id) => (
            await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.ShiftAttendance WHERE Id = @id AND EndedAt IS NOT NULL", ("@id", id)) == 1,
            await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.ShiftAttendance WHERE Id = @id AND HandoverAt IS NOT NULL", ("@id", id)) == 1);
        async Task<Guid> Retired() { var g = Guid.NewGuid(); Assert.True((await Post(fl.OpG, $"/api/register/submissions/{g}/retire", new { })).Body.GetProperty("retired").GetBoolean()); return g; }
        async Task<Guid> StartAt(HttpClient c, string station, string shift, params int[] m) { fl.Clock.Now = fl.Clock.Now.AddMinutes(1); var s = await Start(c, station, D, shift, m); Assert.True(s.Status == HttpStatusCode.OK, s.ToString()); return s.Body.GetProperty("id").GetGuid(); }
        Task<Res> Settle(HttpClient c, Guid id, bool cancel) => Post(c, $"/api/register/shifts/close/{id}/settle", new { cancel });
        async Task<JsonElement> Ctx(HttpClient c) => (await Get(c, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context");

        // L1: a correction stored naming original R and attempt C1; its replay with the two the other way round is refused
        var stintA = await StartAt(fl.OpG, "GDC-CAST", "A", fl.G1);
        var r = await Retired(); var c1 = await Retired(); var c2 = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(9), c2, replaces: r, attempt: c1, stint: stintA)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(9), c2, replaces: r, attempt: c1, stint: stintA)).Status);
        var swapped = await Submit(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, R(9), c2, replaces: c1, attempt: r, stint: stintA);
        Assert.Equal((HttpStatusCode.Conflict, "submission_id_reused"), (swapped.Status, swapped.Code));
        Assert.Equal("Original", await SqlFixture.Scalar<string>(F.MasterCs, "SELECT ReplacedRole FROM qa.RegisterRetiredIds WHERE SubmissionId = @id", ("@id", r)));
        Assert.Equal("Attempt", await SqlFixture.Scalar<string>(F.MasterCs, "SELECT ReplacedRole FROM qa.RegisterRetiredIds WHERE SubmissionId = @id", ("@id", c1)));

        // H4: Close of A pressed (its number X), delayed; meanwhile the operator starts shift B. The Close of A then arrives: A is
        // handed over, B stays open and is not handed over; the repeat of X changes nothing
        var closeX = Guid.NewGuid();
        var stintB = await StartAt(fl.OpG, "GDC-CAST", "B", fl.G1);
        Assert.Equal((true, false), await StintRow(stintA));   // ended by the move to B, not handed over
        var lateClose = await Close(fl.OpG, fl.Gdc, D, "A", closeId: closeX, stint: stintA);
        Assert.True(lateClose.Status == HttpStatusCode.OK, lateClose.ToString());
        Assert.Equal((true, true), await StintRow(stintA));
        Assert.Equal((false, false), await StintRow(stintB));
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D, "A", closeId: closeX, stint: stintA)).Status);
        Assert.Equal((false, false), await StintRow(stintB));
        Assert.Equal(stintB, (await Ctx(fl.OpG)).GetProperty("openShift").GetProperty("id").GetGuid());
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterCloseOps WHERE CloseId = @id AND Outcome = N'Closed'", ("@id", closeX)));
        // a Close that names no stint, a stint of another shift, or a used number with another stint, closes nothing
        var noStint = await Read(await fl.OpG.PostAsJsonAsync("/api/register/shifts/close", new { shopId = fl.Gdc, productionDate = D, shiftCode = "B", unsyncedOnDevice = 0, app = RegisterApp.Current }));
        Assert.Equal((HttpStatusCode.BadRequest, "attendance_required"), (noStint.Status, noStint.Code));
        Assert.Equal("attendance_mismatch", (await Close(fl.OpG, fl.Gdc, D, "A", stint: stintB)).Code);
        Assert.Equal("close_id_reused", (await Close(fl.OpG, fl.Gdc, D, "B", closeId: closeX, stint: stintB)).Code);
        Assert.Equal((false, false), await StintRow(stintB));

        // H3: a Close number never seen is Unknown; with cancel it is Cancelled, and that Close is refused when it arrives
        var y = Guid.NewGuid();
        Assert.Equal("Unknown", (await Settle(fl.OpG, y, false)).Body.GetProperty("outcome").GetString());
        Assert.Equal("Cancelled", (await Settle(fl.OpG, y, true)).Body.GetProperty("outcome").GetString());
        Assert.Equal("Cancelled", (await Settle(fl.OpG, y, false)).Body.GetProperty("outcome").GetString());
        var cancelled = await Close(fl.OpG, fl.Gdc, D, "B", closeId: y, stint: stintB);
        Assert.Equal((HttpStatusCode.Conflict, "close_cancelled"), (cancelled.Status, cancelled.Code));
        Assert.Equal((false, false), await StintRow(stintB));
        var done = (await Settle(fl.OpG, closeX, true)).Body;
        Assert.Equal(("Closed", stintA), (done.GetProperty("outcome").GetString(), done.GetProperty("attendanceId").GetGuid()));
        Assert.Equal(HttpStatusCode.NotFound, (await Settle(fl.OpM, closeX, false)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await Settle(fl.SupA, closeX, false)).Status);
        var z = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D, "B", closeId: z, stint: stintB)).Status);
        Assert.Equal((true, true), await StintRow(stintB));

        // M2: handed over at GDC-CAST in shift C, started again there, a punch saved in that second stint, then a move to GDC-HT
        // before it arrives: the punch names its stint and is stored; one naming the handed-over stint is refused; a stint of
        // another station is not this entry's
        fl.Clock.Now = fl.Clock.Now.AddHours(16);   // R128: shift C has begun
        var s1 = await StartAt(fl.OpG, "GDC-CAST", "C", fl.G1);
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D, "C", stint: s1)).Status);
        var s2 = await StartAt(fl.OpG, "GDC-CAST", "C", fl.G1);
        var savedBeforeMove = fl.Clock.Now.AddSeconds(1);
        var s3 = await StartAt(fl.OpG, "GDC-HT", "C");
        Assert.Equal((true, false), await StintRow(s2));
        var w = Guid.NewGuid();
        var moved = await Submit(fl.OpG, "GDC-CAST", D, "C", RegisterKinds.Rejection, R(2, "SYN-B11-M2"), w, stint: s2, queuedAt: savedBeforeMove);
        Assert.True(moved.Status == HttpStatusCode.Created, moved.ToString());
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "C", RegisterKinds.Rejection, R(1, "SYN-B11-M2-NOSTINT"), queuedAt: savedBeforeMove)).Status);
        var old = Guid.NewGuid();
        Assert.Equal((HttpStatusCode.Conflict, "stint_ended"), await Submit(fl.OpG, "GDC-CAST", D, "C", RegisterKinds.Rejection, R(1, "SYN-B11-M2-OLD"), old, stint: s1) is var o ? (o.Status, o.Code) : default);
        Assert.Equal(0, await Stored(old));
        Assert.Equal("attendance_mismatch", (await Submit(fl.OpG, "GDC-CAST", D, "C", RegisterKinds.Rejection, R(1), stint: s3)).Code);
        // a Close opened on the GDC-CAST stint s2 but pressed after the move to GDC-HT (s3 open) closes nothing: stint_changed
        var stale = await Close(fl.OpG, fl.Gdc, D, "C", stint: s2);
        Assert.Equal((HttpStatusCode.Conflict, "stint_changed"), (stale.Status, stale.Code));
        Assert.Equal((true, false), await StintRow(s2));
        Assert.Equal((false, false), await StintRow(s3));

        // M3: the QM confirms the handover of an operator still at work: the context no longer shows the stint open (it names the
        // QM-confirmed handover), and a punch of it is refused; once the operator starts again, it is accepted
        var sm = await StartAt(fl.OpM, "MC-LINE", "A", fl.M1);
        var confirm = await Post(fl.SupA, "/api/register/shifts/handover/confirm", new { shopId = fl.Cnc, productionDate = D, shiftCode = "A", attendanceId = sm, reason = "Synthetic: tablet checked, nothing waiting." });
        Assert.True(confirm.Status == HttpStatusCode.OK, confirm.ToString());
        Assert.Equal((true, true), await StintRow(sm));
        var ctx = await Ctx(fl.OpM);
        Assert.Equal(JsonValueKind.Null, ctx.GetProperty("openShift").ValueKind);
        Assert.Equal(sm, ctx.GetProperty("handedOverShift").GetProperty("id").GetGuid());
        var p0 = Guid.NewGuid();
        Assert.Equal("stint_ended", (await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Production, Prod(fl.M1, 0), p0, stint: sm)).Code);
        Assert.Equal(0, await Stored(p0));
        var sm2 = await StartAt(fl.OpM, "MC-LINE", "A", fl.M1);
        Assert.Equal(JsonValueKind.Null, (await Ctx(fl.OpM)).GetProperty("handedOverShift").ValueKind);
        Assert.Equal(sm2, (await Ctx(fl.OpM)).GetProperty("openShift").GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Production, Prod(fl.M1, 0), p0, stint: sm)).Status);
    }

    /// <summary>B12 (Astra B11 review): H3 a Close answers with its receipt (number, stint, outcome), also on a repeat; L1 a repeat
    /// naming another shift is refused; H4 a delayed Close of an earlier stint never hands over a LATER stint that already ended;
    /// M1 a correction linked by B10 (roles not recorded) is answered on a replay naming the same ids, refused otherwise, and
    /// never throws.</summary>
    [Fact]
    public async Task B12_close_receipts_chronology_and_legacy_links()
    {
        var D = new DateOnly(2031, 12, 14);
        await using var fl = await FloorAsync(D, "B12");
        RegisterPayload R(int q, string? rem = null) => Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", q, "Cold Shot", remarks: rem, model: fl.Model, die: fl.Die1);
        async Task<(bool Ended, bool HandedOver)> StintRow(Guid id) => (
            await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.ShiftAttendance WHERE Id = @id AND EndedAt IS NOT NULL", ("@id", id)) == 1,
            await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.ShiftAttendance WHERE Id = @id AND HandoverAt IS NOT NULL", ("@id", id)) == 1);
        async Task<Guid> Retired() { var g = Guid.NewGuid(); Assert.True((await Post(fl.OpG, $"/api/register/submissions/{g}/retire", new { })).Body.GetProperty("retired").GetBoolean()); return g; }
        async Task<Guid> StartAt(HttpClient c, string station, string shift, params int[] m) { fl.Clock.Now = fl.Clock.Now.AddMinutes(1); var s = await Start(c, station, D, shift, m); Assert.True(s.Status == HttpStatusCode.OK, s.ToString()); return s.Body.GetProperty("id").GetGuid(); }

        // H4: s1 at GDC-CAST (shift A), then a move to GDC-HT (s2, same shop-shift; s1 ends), then shift B (s2 ends). A delayed
        // Close naming s1 hands over s1 only: s2 started after it and is not covered by that Close
        var s1 = await StartAt(fl.OpG, "GDC-CAST", "A", fl.G1);
        var s2 = await StartAt(fl.OpG, "GDC-HT", "A");
        var sb = await StartAt(fl.OpG, "GDC-CAST", "B", fl.G1);
        Assert.Equal((true, false), await StintRow(s1));
        Assert.Equal((true, false), await StintRow(s2));
        var x = Guid.NewGuid();
        var late = await Close(fl.OpG, fl.Gdc, D, "A", closeId: x, stint: s1);
        Assert.True(late.Status == HttpStatusCode.OK, late.ToString());
        Assert.Equal((true, true), await StintRow(s1));
        Assert.Equal((true, false), await StintRow(s2));
        Assert.Equal((false, false), await StintRow(sb));

        // H3: the answer carries the Close's receipt: its own number, the stint it closed, Closed, the shop-shift; a repeat the same
        var rc = late.Body.GetProperty("close");
        Assert.Equal((x, s1, "Closed", fl.Gdc, "A"), (rc.GetProperty("closeId").GetGuid(), rc.GetProperty("attendanceId").GetGuid(), rc.GetProperty("outcome").GetString(), rc.GetProperty("shopId").GetInt32(), rc.GetProperty("shiftCode").GetString()));
        var again = await Close(fl.OpG, fl.Gdc, D, "A", closeId: x, stint: s1);
        Assert.Equal(HttpStatusCode.OK, again.Status);
        Assert.Equal((x, s1), (again.Body.GetProperty("close").GetProperty("closeId").GetGuid(), again.Body.GetProperty("close").GetProperty("attendanceId").GetGuid()));
        // a Close without a number (an older tablet) answers with no receipt
        Assert.Equal(JsonValueKind.Null, (await Close(fl.OpG, fl.Gdc, D, "B", stint: sb)).Body.GetProperty("close").ValueKind);
        // L1: the same number and stint, but another shift in the request: refused, nothing changes
        var other = await Close(fl.OpG, fl.Gdc, D, "B", closeId: x, stint: s1);
        Assert.Equal((HttpStatusCode.Conflict, "close_id_reused"), (other.Status, other.Code));
        Assert.Equal((true, false), await StintRow(s2));

        // M1: a correction linked to an original and an attempt, then made to look like B10 data (roles not recorded)
        fl.Clock.Now = fl.Clock.Now.AddHours(16);   // R128: shift C has begun
        var sc = await StartAt(fl.OpG, "GDC-CAST", "C", fl.G1);
        var r = await Retired(); var c1 = await Retired(); var c2 = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "C", RegisterKinds.Rejection, R(9, "SYN-B12-M1"), c2, replaces: r, attempt: c1, stint: sc)).Status);
        await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.RegisterRetiredIds SET ReplacedRole = NULL WHERE ReplacedBy = @id; SELECT @@ROWCOUNT", ("@id", c2));
        Assert.Equal(2, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterRetiredIds WHERE ReplacedBy = @id AND ReplacedRole IS NULL", ("@id", c2)));
        var replay = await Submit(fl.OpG, "GDC-CAST", D, "C", RegisterKinds.Rejection, R(9, "SYN-B12-M1"), c2, replaces: r, attempt: c1, stint: sc);
        Assert.True(replay.Status == HttpStatusCode.OK, replay.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Submit(fl.OpG, "GDC-CAST", D, "C", RegisterKinds.Rejection, R(9, "SYN-B12-M1"), c2, replaces: c1, attempt: r, stint: sc)).Status);
        foreach (var bad in new[] { (Guid?)r, null })
        {
            var b = await Submit(fl.OpG, "GDC-CAST", D, "C", RegisterKinds.Rejection, R(9, "SYN-B12-M1"), c2, replaces: bad, stint: sc);
            Assert.Equal((HttpStatusCode.Conflict, "submission_id_reused"), (b.Status, b.Code));
        }
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId = @id", ("@id", c2)));
    }

    /// <summary>B13 (Astra's B12 review): M5 a stint that started at the same stored time as the closed one is never handed over by
    /// that Close (its order cannot be established), while an earlier one is; L1 the server accepts exactly the current app version.</summary>
    [Fact]
    public async Task B13_tied_stint_starts_and_exact_app_version()
    {
        var D = new DateOnly(2031, 12, 15);
        await using var fl = await FloorAsync(D, "B13");
        RegisterPayload R(int q, string rem) => Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", q, "Cold Shot", remarks: rem, model: fl.Model, die: fl.Die1);
        async Task<(bool Ended, bool HandedOver)> StintRow(Guid id) => (
            await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.ShiftAttendance WHERE Id = @id AND EndedAt IS NOT NULL", ("@id", id)) == 1,
            await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.ShiftAttendance WHERE Id = @id AND HandoverAt IS NOT NULL", ("@id", id)) == 1);
        async Task<Guid> StartNow(string station, string shift, params int[] m) { var s = await Start(fl.OpG, station, D, shift, m); Assert.True(s.Status == HttpStatusCode.OK, s.ToString()); return s.Body.GetProperty("id").GetGuid(); }

        // M5: s0 at GDC-CAST; a minute later s1 at GDC-HT (s0 ends); at the SAME stored time s2 back at GDC-CAST (s1 ends); then shift B
        // (s2 ends). A delayed Close naming s1 hands over s1 and the earlier s0, never s2 (it started at the same time as s1)
        var s0 = await StartNow("GDC-CAST", "A", fl.G1);
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        var s1 = await StartNow("GDC-HT", "A");
        var s2 = await StartNow("GDC-CAST", "A", fl.G1);
        Assert.Equal(await SqlFixture.Scalar<DateTime>(F.MasterCs, "SELECT StartedAt FROM qa.ShiftAttendance WHERE Id = @id", ("@id", s1)),
            await SqlFixture.Scalar<DateTime>(F.MasterCs, "SELECT StartedAt FROM qa.ShiftAttendance WHERE Id = @id", ("@id", s2)));
        fl.Clock.Now = fl.Clock.Now.AddMinutes(1);
        fl.Clock.Now = fl.Clock.Now.AddHours(8);   // R128: shift B has begun
        var sb = await StartNow("GDC-CAST", "B", fl.G1);
        Assert.Equal((true, false), await StintRow(s2));
        var c = await Close(fl.OpG, fl.Gdc, D, "A", closeId: Guid.NewGuid(), stint: s1);
        Assert.True(c.Status == HttpStatusCode.OK, c.ToString());
        Assert.Equal((true, true), await StintRow(s1));
        Assert.Equal((true, true), await StintRow(s0));
        Assert.Equal((true, false), await StintRow(s2));
        Assert.Equal((false, false), await StintRow(sb));
        // its own Close still hands it over
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpG, fl.Gdc, D, "A", closeId: Guid.NewGuid(), stint: s2)).Status);
        Assert.Equal((true, true), await StintRow(s2));

        // L1: exactly the current app: the two before it are out of date, the next one (or anything else) is not supported
        const int cur = RegisterApp.Current;
        foreach (var (app, code) in new[] { (cur - 2, "app_out_of_date"), (cur - 1, "app_out_of_date"), (cur + 1, "app_not_supported"), (99, "app_not_supported") })
        {
            var r = await Submit(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, R(2, $"SYN-B13-APPX{app}"), Guid.NewGuid(), app: app, stint: sb);
            Assert.Equal((HttpStatusCode.Conflict, code), (r.Status, r.Code));
        }
        Assert.Equal(HttpStatusCode.Created, (await Submit(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, R(2, "SYN-B13-APPCUR"), Guid.NewGuid(), app: cur, stint: sb)).Status);
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterVersions WHERE Payload LIKE '%SYN-B13-APPX%'"));
    }

    /// <summary>B14 (Astra M1): a wholly cached older app can sign in but cannot change an operator's state: a shift start and a NEW
    /// Close need the current app (older or missing: app_out_of_date; any other: app_not_supported) and change nothing. A repeat of a
    /// Close that was done is answered whatever the version, and an earlier Close is settled by its number without a version.</summary>
    [Fact]
    public async Task B14_M1_state_changes_need_the_current_app_and_settles_stay_open()
    {
        var D = new DateOnly(2031, 12, 16);
        await using var fl = await FloorAsync(D, "B14");
        const int cur = RegisterApp.Current;
        Task<Res> StartApp(int? app) => Post(fl.OpG, "/api/register/shift/start", new { stationCode = "GDC-CAST", productionDate = D, shiftCode = "A", machineIds = new[] { fl.G1 }, app });
        Task<Res> CloseApp(Guid id, Guid stint, int? app) => Post(fl.OpG, "/api/register/shifts/close", new { shopId = fl.Gdc, productionDate = D, shiftCode = "A", unsyncedOnDevice = 0, attendanceId = stint, closeId = id, app });
        Task<int> Stints() => SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.ShiftAttendance WHERE ShopId = @s AND ProductionDate = @d", ("@s", fl.Gdc), ("@d", D));
        Task<int> Ops(Guid id) => SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterCloseOps WHERE CloseId = @id", ("@id", id));

        // a shift start from no version, an older one or an unknown one is refused and starts nothing
        foreach (var (app, code) in new (int?, string)[] { (null, "app_out_of_date"), (cur - 1, "app_out_of_date"), (cur + 1, "app_not_supported") })
        {
            var r = await StartApp(app);
            Assert.Equal((HttpStatusCode.Conflict, code), (r.Status, r.Code));
        }
        Assert.Equal(0, await Stints());
        var s = await StartApp(cur); Assert.True(s.Status == HttpStatusCode.OK, s.ToString());
        var stint = s.Body.GetProperty("id").GetGuid();

        // a NEW Close from an older app (or none) is refused: the stint stays open and the number is not used
        foreach (var reviewer in new[] { fl.SupA, fl.Pqm })
        {
            foreach (var version in new int?[] { null, cur - 1, cur + 1 })
            {
                var result = await Post(reviewer, "/api/register/shifts/close",
                    new { shopId = fl.Gdc, productionDate = D, shiftCode = "A", app = version });
                Assert.Equal(HttpStatusCode.Conflict, result.Status);
                Assert.Equal(version > cur ? "app_not_supported" : "app_out_of_date", result.Code);
            }
        }
        var old = Guid.NewGuid();
        foreach (var (app, code) in new (int?, string)[] { (null, "app_out_of_date"), (cur - 1, "app_out_of_date"), (cur + 1, "app_not_supported") })
        {
            var r = await CloseApp(old, stint, app);
            Assert.Equal((HttpStatusCode.Conflict, code), (r.Status, r.Code));
        }
        Assert.Equal(0, await Ops(old));
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.ShiftAttendance WHERE Id = @id AND EndedAt IS NOT NULL", ("@id", stint)));
        // that number is settled without a version: never seen, so cancelled (and refused if it arrives later)
        var st = await Post(fl.OpG, $"/api/register/shifts/close/{old}/settle", new { cancel = true });
        Assert.True(st.Status == HttpStatusCode.OK, st.ToString());
        Assert.Equal("Cancelled", st.Body.GetProperty("outcome").GetString());

        // the current app closes; a repeat of that Close from an older screen gets the stored answer and changes nothing
        var done = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await CloseApp(done, stint, cur)).Status);
        var rep = await CloseApp(done, stint, cur - 1);
        Assert.True(rep.Status == HttpStatusCode.OK, rep.ToString());
        Assert.Equal(done, rep.Body.GetProperty("close").GetProperty("closeId").GetGuid());
        Assert.Equal(1, await Ops(done));
        // and its settle needs no version either
        Assert.Equal("Closed", (await Post(fl.OpG, $"/api/register/shifts/close/{done}/settle", new { cancel = false })).Body.GetProperty("outcome").GetString());
    }

    /// <summary>B7 (Astra H6): a shift reopened by the plant QM stays open after its shift definition is deactivated: the shift's
    /// own records keep their shift identity, so the morning screen lists it and the month does not export the day as final.</summary>
    [Fact]
    public async Task B7_H6_a_reopened_shift_stays_open_after_its_definition_is_deactivated()
    {
        var D1 = new DateOnly(2031, 11, 1); var D = new DateOnly(2031, 11, 2);
        await using var fl = await FloorAsync(D, "B7H6");
        foreach (var shop in new[] { fl.Gdc, fl.Cnc }) foreach (var sh in new[] { "A", "B", "C" }) await NotWorked(fl.SupA, shop, D1, sh);
        foreach (var sh in new[] { "A", "B", "C" }) await NotWorked(fl.SupA, fl.Gdc, D, sh);
        foreach (var sh in new[] { "B", "C" }) await NotWorked(fl.SupA, fl.Cnc, D, sh);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Production, Prod(fl.M1, 80, fl.Model) with { NoRejectsConfirmed = true });
        await ZeroForIdleMachines(fl.OpM, "MC-LINE", fl.SupA, fl.Cnc, D, "A");
        Assert.Equal(HttpStatusCode.OK, (await Close(fl.OpM, fl.Cnc, D, "A")).Status);
        Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupA, fl.Cnc, D, "A")).Body.GetProperty("status").GetString());
        var final = await fl.Mgmt.GetAsync("/api/register/export/dpr?month=2031-11");
        Assert.Contains("2031-11-02", final.Headers.GetValues("X-Register-Days").Single());
        var reopened = await Post(fl.Pqm, "/api/register/shifts/reopen", new { shopId = fl.Cnc, productionDate = D, shiftCode = "A", reason = "Synthetic: a late slip may follow." });
        Assert.True(reopened.Status == HttpStatusCode.OK, reopened.ToString());
        try
        {
            await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.ShiftDefinitions SET IsActive = 0 WHERE ShiftCode = N'A'; SELECT 1");
            var open = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("openShifts").EnumerateArray().Select(x => x.GetString()).ToList();
            Assert.Contains("CNC A: Reopened", open);
            var after = await fl.Mgmt.GetAsync("/api/register/export/dpr?month=2031-11");
            Assert.Equal(HttpStatusCode.OK, after.StatusCode);
            Assert.DoesNotContain("2031-11-02", after.Headers.GetValues("X-Register-Days").SingleOrDefault() ?? "");
        }
        finally { await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.ShiftDefinitions SET IsActive = 1 WHERE ShiftCode = N'A'; SELECT 1"); }
        // B8 (Astra, shift note): the definition removed altogether (renamed away here): the shift record of the day keeps the shift
        try
        {
            await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.ShiftDefinitions SET ShiftCode = N'Q8' WHERE ShiftCode = N'A'; SELECT 1");
            var open = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("openShifts").EnumerateArray().Select(x => x.GetString()).ToList();
            Assert.Contains("CNC A: Reopened", open);
        }
        finally { await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.ShiftDefinitions SET ShiftCode = N'A' WHERE ShiftCode = N'Q8'; SELECT 1"); }
    }

    /// <summary>B7 (Astra H7, M3): the register is off unless switched on; on an instance with real data and no cutover it needs a
    /// list of trial participants, and refuses everyone else (every endpoint, and the service on submit). Readiness checks the
    /// register's tables and the API login's rights on them, and reports a missing grant.</summary>
    [Fact]
    public async Task B7_H7_M3_the_register_is_off_by_default_limited_to_listed_participants_and_its_grants_are_checked()
    {
        var D = new DateOnly(2031, 12, 10);
        await using var fl = await FloorAsync(D, "B7H7");
        string Token(HttpClient c) => c.DefaultRequestHeaders.Authorization!.Parameter!;
        async Task<string> Emp(int id) => await SqlFixture.Scalar<string>(F.MasterCs, $"SELECT EmployeeCode FROM qa.Users WHERE Id = {id}");
        async Task<(HttpStatusCode, string?)> Ctx(Dictionary<string, string?> cfg, HttpClient who)
        {
            await using var app = F.CreateFactory(cfg);
            var r = await Get(ClientFor(app, Token(who)), "/api/register/context");
            return (r.Status, r.Code);
        }
        // installed with no register settings (the release package): off
        Assert.Equal((HttpStatusCode.Forbidden, "register_off"), await Ctx(new(), fl.OpG));
        Assert.Equal((HttpStatusCode.Forbidden, "register_off"), await Ctx(new() { ["Register:SyntheticData"] = "true" }, fl.OpG));
        // switched on against real data with no cutover and no list: refused to everyone
        Assert.Equal((HttpStatusCode.Forbidden, "register_trial_unlisted"), await Ctx(new() { ["Register:Enabled"] = "true" }, fl.SupA));
        // with a list: the listed person works, anyone else (an existing supervisor too) is refused, at every endpoint and on submit
        var listed = new Dictionary<string, string?> { ["Register:Enabled"] = "true", ["Register:Participants"] = $"{await Emp(fl.OpGId)}, {await Emp(fl.PqmId)}" };
        Assert.Equal(HttpStatusCode.OK, (await Ctx(listed, fl.OpG)).Item1);
        Assert.Equal((HttpStatusCode.Forbidden, "not_participant"), await Ctx(listed, fl.SupA));
        Assert.Equal((HttpStatusCode.Forbidden, "not_participant"), await Ctx(listed, fl.OpM));
        await using (var app = F.CreateFactory(listed))
        {
            var op = ClientFor(app, Token(fl.OpM));
            var sub = await Submit(op, "MC-LINE", D, "A", RegisterKinds.Production, Prod(fl.M1, 10, fl.Model), Guid.NewGuid());
            Assert.Equal((HttpStatusCode.Forbidden, "not_participant"), (sub.Status, sub.Code));
            var ready = await Get(app.CreateClient(), "/api/health/ready");
            Assert.Equal("ok", ready.Body.GetProperty("components").GetProperty("register").GetString());
        }
        await using (var off = F.CreateFactory(new Dictionary<string, string?>()))
            Assert.Equal("off", (await Get(off.CreateClient(), "/api/health/ready")).Body.GetProperty("components").GetProperty("register").GetString());
        // M3: a missing grant (db/15 not rerun after 19) makes readiness say the register is unavailable. B8 (Astra M4): also a missing
        // column of a column grant (an approval column, a handover column)
        foreach (var (revoke, regrant) in new[]
        {
            ("REVOKE INSERT ON qa.RegisterRetiredIds", "GRANT INSERT ON qa.RegisterRetiredIds"),
            ("REVOKE UPDATE ON qa.RegisterSubmissions (ApprovedBy)", "GRANT UPDATE ON qa.RegisterSubmissions (ApprovedBy)"),
            ("REVOKE UPDATE ON qa.ShiftAttendance (HandoverNote)", "GRANT UPDATE ON qa.ShiftAttendance (HandoverNote)"),
        })
        {
            try
            {
                await SqlFixture.Scalar<int>(F.MasterCs, $"{revoke} FROM [{F.ApiLogin}]; SELECT 1");
                await using var app = F.CreateFactory(listed);
                var ready = await Read(await app.CreateClient().GetAsync("/api/health/ready"));
                Assert.True(ready.Status == HttpStatusCode.ServiceUnavailable, revoke);
                Assert.Equal("unavailable", ready.Body.GetProperty("components").GetProperty("register").GetString());
                Assert.Contains(ready.Body.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.Contains("db/19 and db/20, then db/15"));
            }
            finally { await SqlFixture.Scalar<int>(F.MasterCs, $"{regrant} TO [{F.ApiLogin}]; SELECT 1"); }
        }
    }

    /// <summary>B8 (Astra M4): the readiness check names every register right that db/15 grants, column by column, so that a login
    /// missing any one of them is reported before an approval or a handover fails.</summary>
    [Fact]
    public void B8_M4_readiness_checks_every_register_grant_of_db15()
    {
        var sql = (string)typeof(Quality.Api.Controllers.HealthController).GetField("RegisterGrantsSql", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        var db15 = File.ReadAllText(Path.Combine(SqlFixture.DbDir, "15_api_permissions.sql"));
        var expected = new List<string>();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(db15, @"(?<!OBJECT_ID)\(N'(qa\.(?:Register\w+|Shift(?:Closes|Covers|Attendance)|UserStations))',\s*N'([^']+)'\)"))
        {
            var (obj, perms) = (m.Groups[1].Value, m.Groups[2].Value);
            if (perms.StartsWith("UPDATE (", StringComparison.Ordinal))
                foreach (var col in perms[8..^1].Split(',', StringSplitOptions.TrimEntries)) expected.Add($"(N'{obj}', N'UPDATE', N'{col}')");
            else foreach (var p in perms.Split(',', StringSplitOptions.TrimEntries)) expected.Add($"(N'{obj}', N'{p}', NULL)");
        }
        Assert.True(expected.Count > 30, $"{expected.Count} grants read from db/15");
        var flat = System.Text.RegularExpressions.Regex.Replace(sql, @"\s+", " ");
        Assert.All(expected, e => Assert.Contains(e, flat));
    }

    /// <summary>B4 (Astra M3): a station move dated before the machine's latest recorded change is refused as out of sequence.</summary>
    [Fact]
    public async Task B4_M3_a_backdated_machine_move_before_its_latest_change_is_refused()
    {
        var D = new DateOnly(2031, 9, 20);
        await using var fl = await FloorAsync(D, "B4M3");
        var gcode = await SqlFixture.Scalar<string>(F.MasterCs, $"SELECT MachineCode FROM qa.Machines WHERE Id = {fl.G1}");
        object Req(bool dry, string station, DateOnly from) => new { dryRun = dry, effectiveFrom = from, stations = new[] { new { station, machines = new[] { gcode } } } };
        try
        {
            var placed = await Post(fl.Admin, "/api/register/admin/setup", Req(false, "GDC-CAST", D));
            Assert.True(placed.Body.GetProperty("applied").GetBoolean(), placed.ToString());
            var back = await Post(fl.Admin, "/api/register/admin/setup", Req(true, "GDC-HT", D.AddDays(-5)));
            Assert.Contains(back.Body.GetProperty("problems").EnumerateArray().Select(p => p.GetString()!), p => p.Contains(gcode) && p.Contains("out of sequence"));
            var later = await Post(fl.Admin, "/api/register/admin/setup", Req(true, "GDC-HT", D.AddDays(1)));
            Assert.Empty(later.Body.GetProperty("problems").EnumerateArray());

            // B5 (Astra M4): the order is checked inside the write transaction. With a change applied from the 23rd, the direct
            // station-map endpoint (dated by the clock, the 20th) is refused, and a write whose preview passed against the 20th but
            // which the change from the 23rd overtook is refused too; nothing is written.
            var moved = await Post(fl.Admin, "/api/register/admin/setup", Req(false, "GDC-HT", D.AddDays(3)));
            Assert.True(moved.Body.GetProperty("applied").GetBoolean(), moved.ToString());
            var history = await SqlFixture.Scalar<int>(F.MasterCs, $"SELECT COUNT(*) FROM qa.RegisterStationMachineHistory WHERE MachineId = {fl.G1}");
            var direct = await fl.Admin.PutAsJsonAsync("/api/register/admin/stations/GDC-HT/machines", Array.Empty<int>());
            Assert.Equal(HttpStatusCode.Conflict, direct.StatusCode);
            Assert.Contains("out_of_sequence", await direct.Content.ReadAsStringAsync());
            var (scope, store) = F.Scoped<IRegisterStore>();
            using (scope)
            {
                var d20 = D.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
                var e = await Assert.ThrowsAsync<StationMapSequenceException>(() => store.SetStationMachinesAsync("GDC-CAST", [fl.G1], 1, d20, d20.AddDays(1)));
                Assert.Equal(fl.G1, e.MachineId);
            }
            Assert.Equal(history, await SqlFixture.Scalar<int>(F.MasterCs, $"SELECT COUNT(*) FROM qa.RegisterStationMachineHistory WHERE MachineId = {fl.G1}"));
            Assert.Equal("GDC-HT", await SqlFixture.Scalar<string>(F.MasterCs, $"SELECT StationCode FROM qa.RegisterStationMachines WHERE MachineId = {fl.G1}"));
        }
        finally
        {
            await ForgetStationMapAsync();
            Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync("/api/register/admin/stations/GDC-CAST/machines", Array.Empty<int>())).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync("/api/register/admin/stations/GDC-HT/machines", Array.Empty<int>())).StatusCode);
            await ForgetStationMapAsync();
        }
    }
}
