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
public sealed class RegisterTests(SqlFixture f) : SqlTest(f)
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

    private async Task<Floor> FloorAsync(DateOnly day, string tag)
    {
        var clock = new Clock(new DateTimeOffset(day.ToDateTime(new TimeOnly(1, 0)), TimeSpan.Zero));
        var app = F.CreateFactory(new Dictionary<string, string?> { ["Register:SyntheticData"] = "true" })
            .WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock); }));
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
        };
    }

    // ---------- API helpers ----------
    private static async Task<Res> Start(HttpClient c, string? station, DateOnly d, string shift, params int[] machines) =>
        await Read(await c.PostAsJsonAsync("/api/register/shift/start", new { stationCode = station, productionDate = d, shiftCode = shift, machineIds = machines }));

    private static async Task<Res> StartQm(HttpClient c, int shopId, DateOnly d, string shift) =>
        await Read(await c.PostAsJsonAsync("/api/register/shift/start", new { shopId, productionDate = d, shiftCode = shift }));

    private static async Task<Res> Submit(HttpClient c, string station, DateOnly d, string shift, string kind, RegisterPayload p, Guid? id = null, Guid? amends = null, bool reversal = false, string? reason = null) =>
        await Read(await c.PostAsJsonAsync("/api/register/submissions", new SubmitRequest(id ?? Guid.NewGuid(), kind, station, d, shift, p, amends, reversal, reason)));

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
        var list = await Get(reviewer, $"/api/register/submissions?shopId={shopId}&from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}&shift={shift}&status=Submitted");
        Assert.Equal(HttpStatusCode.OK, list.Status);
        foreach (var v in list.Body.EnumerateArray())
        {
            var s = v.GetProperty("submission");
            var r = await Decide(reviewer, s.GetProperty("submissionId").GetGuid(), s.GetProperty("currentVersion").GetInt32(), Decisions.Approve);
            Assert.True(r.Status == HttpStatusCode.OK, r.ToString());
        }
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

    private static async Task<Res> Close(HttpClient c, int shopId, DateOnly d, string shift, int unsynced = 0) =>
        await Read(await c.PostAsJsonAsync("/api/register/shifts/close", new { shopId, productionDate = d, shiftCode = shift, unsyncedOnDevice = unsynced }));

    private static Dictionary<string, JsonElement> Rates(JsonElement report) =>
        report.GetProperty("rates").EnumerateArray().ToDictionary(r => r.GetProperty("name").GetString()!);

    // ---------- §7: the synthetic two-day walkthrough ----------
    [Fact]
    public async Task Walkthrough_day_one_is_7_percent_day_two_brings_the_period_to_8_percent()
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
        await Punch(fl.OpM, "MC-LINE", D1, "A", RegisterKinds.Rejection, Rej(m, RejectCategory.Setting, "MC", "MC", 1, model: fl.Model));       // booked once, under CR
        await Punch(fl.OpM, "MC-LINE", D1, "A", RegisterKinds.Rejection, Rej(m, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model));
        await Punch(fl.OpM, "MC-LINE", D1, "A", RegisterKinds.Rejection, Rej(m, RejectCategory.CRAM, "MC", "GDC", 2, "POROSITY", model: fl.Model, die: fl.Die1));

        // leak test: wheel 1 clean; wheel 2 fails, is re-run and passes (still one failed wheel)
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "LEAK", D1, "A")).Status);
        foreach (var (wheel, result) in new[] { ("SYN-W-001", "Pass"), ("SYN-W-002", "Fail"), ("syn-w-002 ", "Pass") })
            await Punch(fl.OpM, "LEAK", D1, "A", RegisterKinds.LeakTest, new RegisterPayload { WheelId = wheel, CastingDate = D1.AddDays(-1), LeakResult = result });
        // rework: one wheel welded and run out at PT (two operations), one paint rework at FI with its cause
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "REWORK", D1, "A")).Status);
        await Punch(fl.OpM, "REWORK", D1, "A", RegisterKinds.Rework, new RegisterPayload { ReworkStage = "PT", ReworkOperation = "Welding", Operations = 1, Remarks = "wheel SYN-W-009" });
        await Punch(fl.OpM, "REWORK", D1, "A", RegisterKinds.Rework, new RegisterPayload { ReworkStage = "PT", ReworkOperation = "Runout", Operations = 1, Remarks = "wheel SYN-W-009" });
        await Punch(fl.OpM, "REWORK", D1, "A", RegisterKinds.Rework, new RegisterPayload { ReworkStage = "FI", ReworkOperation = "Paint", Defect = "Hanger touch", Operations = 1 });
        // transfer and return; HT and machining WIP counts (stock counts, not movements)
        await Punch(fl.OpG, "GDC-CAST", D1, "A", RegisterKinds.Transfer, new RegisterPayload { Direction = "Transfer", FromLocation = "GDC", ToLocation = "HT", Quantity = 50 });
        await Punch(fl.OpG, "GDC-CAST", D1, "A", RegisterKinds.Transfer, new RegisterPayload { Direction = "Return", FromLocation = "HT", ToLocation = "GDC", Quantity = 2 });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-HT", D1, "A")).Status);
        await Punch(fl.OpG, "GDC-HT", D1, "A", RegisterKinds.WipCount, new RegisterPayload { WipLocation = "HT", CountedQuantity = 40 });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-WIP", D1, "A")).Status);
        await Punch(fl.OpM, "MC-WIP", D1, "A", RegisterKinds.WipCount, new RegisterPayload { WipLocation = "MC", CountedQuantity = 25 });

        // before approval nothing is posted: the morning screen is provisional and shows what awaits approval
        var early = await Get(fl.Mgmt, $"/api/register/reports/morning?date={D1:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, early.Status);
        Assert.True(early.Body.GetProperty("awaitingApproval").GetInt32() > 0);
        Assert.True(early.Body.GetProperty("provisional").GetBoolean());

        await ZeroForIdleMachines(fl.OpG, "GDC-CAST", fl.SupA, fl.Gdc, D1, "A");
        await ZeroForIdleMachines(fl.OpM, "MC-LINE", fl.SupA, fl.Cnc, D1, "A");
        var closeG = await Close(fl.SupA, fl.Gdc, D1, "A"); var closeM = await Close(fl.SupA, fl.Cnc, D1, "A");
        Assert.True(closeG.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, closeG.ToString());
        Assert.True(closeM.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, closeM.ToString());

        var morning1 = await Get(fl.Mgmt, $"/api/register/reports/morning?date={D1:yyyy-MM-dd}");
        Assert.Equal("Synthetic data (not plant figures)", morning1.Body.GetProperty("source").GetString());
        Assert.False(morning1.Body.GetProperty("provisional").GetBoolean());
        var r1 = Rates(morning1.Body);
        Assert.Equal("Overall: 7 / 100 = 7.00%", r1["Overall"].GetProperty("text").GetString());
        Assert.Equal((4, 100), (r1["CR"].GetProperty("rejects").GetInt32(), r1["CR"].GetProperty("production").GetInt32()));   // 2 warm-up + 1 setting + 1 casting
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
        await Punch(fl.OpM, "MC-LINE", D2, "A", RegisterKinds.Rejection, Rej(m, RejectCategory.CRAM, "MC", "GDC", 1, "POROSITY", model: fl.Model, die: fl.Die1));
        await ZeroForIdleMachines(fl.OpG, "GDC-CAST", fl.SupB, fl.Gdc, D2, "A");
        await ZeroForIdleMachines(fl.OpM, "MC-LINE", fl.SupB, fl.Cnc, D2, "A");
        Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupB, fl.Gdc, D2, "A")).Body.GetProperty("status").GetString());
        Assert.Equal(ShiftCloseStatus.Closed, (await Close(fl.SupB, fl.Cnc, D2, "A")).Body.GetProperty("status").GetString());

        var day2 = Rates((await Get(fl.Mgmt, $"/api/register/reports/morning?date={D2:yyyy-MM-dd}")).Body);
        Assert.Equal("Overall: 1 rejects · no production · rate not assessed", day2["Overall"].GetProperty("text").GetString());
        var period = await Get(fl.Mgmt, $"/api/register/reports/period?from={D1:yyyy-MM-dd}&to={D2:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, period.Status);
        var p = Rates(period.Body);
        Assert.Equal("Overall: 8 / 100 = 8.00%", p["Overall"].GetProperty("text").GetString());   // Σ rejects / Σ production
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
        Assert.Equal(34, line.Count(d => d.GetProperty("category").GetString() == "CRAM"));          // Machine shop CRAM E:AL
        var rework = mc.GetProperty("REWORK").EnumerateArray().ToList();
        Assert.Equal(6, rework.Count(d => d.GetProperty("category").GetString() == "ReworkOperation"));
        Assert.Equal(16, rework.Count(d => d.GetProperty("category").GetString() == "ReworkCause"));

        // reviewers read every stage's list; PT and FI each have the 34 casting defects of their own sheet
        var all = (await Get(fl.SupA, "/api/register/catalogue")).Body;
        Assert.Equal(34, all.GetProperty("PT-INSP").GetArrayLength());
        Assert.Equal(34, all.GetProperty("FI-INSP").GetArrayLength());
        Assert.Equal("no_register_role", (await Get(fl.Admin, "/api/register/catalogue")).Code);

        // every GDC, MR, setting and CRAM option is the same defect as the existing app's phenomenon of that stage
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDefects WHERE Category IN ('Casting','MR','Setting','CRAM') AND PhenomenonId IS NULL"));
        Assert.Equal(169, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterDefects"));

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
        await using (var restarted = F.CreateFactory(new Dictionary<string, string?>()).WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(fl.Clock); })))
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
    public async Task Handover_lists_what_is_open_and_an_alternate_supervisor_covers_a_shift_outside_their_shops()
    {
        var D = new DateOnly(2031, 3, 16);
        await using var fl = await FloorAsync(D, "HAND");
        var alt = await F.CreateUserAsync("Supervisor", "PRE");
        var altC = ClientFor(fl.App, await F.LoginAsync(alt.Username, alt.Password));
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "B", fl.G1)).Status);
        var pending = await Punch(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Dent", model: fl.Model, die: fl.Die1));
        var returned = await Punch(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 4, "Dent", model: fl.Model, die: fl.Die1));
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, returned, 1, Decisions.Return, "which machine?")).Status);

        // the operator closes their shift with 2 punches still on the phone: their stint ends, the shift has exceptions open
        var mine = await Close(fl.OpG, fl.Gdc, D, "B", unsynced: 2);
        Assert.Equal(ShiftCloseStatus.ExceptionsOpen, mine.Body.GetProperty("status").GetString());
        var ex = mine.Body.GetProperty("exceptions").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Contains("1 awaiting approval", ex); Assert.Contains("1 returned for correction", ex);
        Assert.Contains("2 saved on a device and not yet confirmed by the server", ex);
        Assert.Contains(ex, e => e.EndsWith("without a production count"));
        var stint = Assert.Single(mine.Body.GetProperty("attendance").EnumerateArray(), a => a.GetProperty("userId").GetInt32() == fl.OpGId);
        Assert.NotEqual(JsonValueKind.Null, stint.GetProperty("endedAt").ValueKind);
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
}
