using System.Globalization;
using System.Net;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

// R132. Regression cases adapted from the independent synthetic SQL probes.
// The clock is held inside S1 so tests are independent of the host shift.
public sealed partial class RegisterTests
{
    private sealed class Assist : IAsyncDisposable
    {
        public required RegisterTests T; public required Floor F; public required string File; public required string Flow; public required DateOnly Day; public required string Shift;
        public required Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> App; public required Func<string, Task<HttpClient>> As; public required HttpClient Op; public required HttpClient Cast;
        public Guid Stint, CastStint;
        public DateTimeOffset T0;
        public async ValueTask DisposeAsync() { await App.DisposeAsync(); await F.DisposeAsync(); System.IO.File.Delete(File); System.IO.File.Delete(Flow); }
        public void Rows(params ProductionSignal[] rows) => System.IO.File.WriteAllText(File, JsonSerializer.Serialize(rows));
        public ProductionSignal Mc(int actual, DateTimeOffset? at = null, string run = "RUN-1", int? model = null) => new(F.M1, model ?? F.Model, actual, at ?? T0, Shift, Day, "VMC", run, null, null, "SYN-CUSTOMER");
        public ProductionSignal Gdc(int actual, int die, DateTimeOffset? at = null, string run = "RUN-1", int? model = null) => new(F.G1, model ?? F.Model, actual, at ?? T0, Shift, Day, "GDC", run, "SYN-1", die, "SYN-CUSTOMER");
        public async Task<(string State, string? Proof, JsonElement Body)> Preview(HttpClient c, int machine)
        {
            var r = await Get(c, $"/api/register/production-preview?machine={machine}&day={Day:yyyy-MM-dd}"); Assert.Equal(HttpStatusCode.OK, r.Status);
            return (r.Body.GetProperty("state").GetString()!, r.Body.TryGetProperty("proof", out var p) ? p.GetString() : null, r.Body);
        }
        public SelectionTrace Trace(ProductionSignal s, string? proof, bool used = false, bool changed = false) => new("selection", s.MachineId, s.ModelId, s.DieId, s.Source, s.At, s.Actual, used, changed, proof);
        public RegisterPayload Reject(SelectionTrace? t = null)
        {
            var now = F.Clock.Now; var local = now.ToOffset(TimeSpan.FromMinutes(330));
            return Rej(F.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: F.Model, die: F.Die1) with { CastingDate = Day.AddDays(-1), CastingShift = "S1",
                DetectedLocal = local.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture), DetectionShift = Shift, DetectionSource = "tablet",
                DeviceCapturedAt = ProductionRules.UtcStamp(now.UtcDateTime), SelectionTrace = t };
        }
    }

    private static async Task<Assist> AssistAsync(string tag, SqlFixture own, IDictionary<string, string?>? more = null, bool twoDies = true)
    {
        await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE"); var t = new RegisterTests(own);
        var now = new DateTimeOffset(2036,9,9,6,0,0,TimeSpan.Zero); var local = now.ToOffset(TimeSpan.FromMinutes(330)); var day = DateOnly.FromDateTime(local.DateTime.AddHours(-6)); var shift = local.Hour is >= 6 and < 18 ? "S1" : "S2";
        var f = await t.FloorAsync(day, tag, 2, true, Trial100()); f.Clock.Now = now;
        var file = Path.GetTempFileName(); var flowPath = Path.GetTempFileName();
        DailyCell[] cells = twoDies ? [new(day, "SYN-1", f.G1, f.Model, f.Die1), new(day, "SYN-1", f.G1, f.Model, f.Die2)] : [new(day, "SYN-1", f.G1, f.Model, f.Die1)];
        await File.WriteAllTextAsync(flowPath, JsonSerializer.Serialize(new MakerFlow(new[] { "1", "2", "3A", "4", "5" }.Select(p => new MakerOperation(p, "SYN-Op", ["SYN-A"])).ToArray(), cells)));
        var set = new Dictionary<string, string?> { ["Register:MakerFlowPath"] = flowPath, ["Register:EnableMachineAssist"] = "true", ["Register:AndonSnapshot"] = file };
        foreach (var (k, v) in more ?? new Dictionary<string, string?>()) set[k] = v;
        var (app, who) = await t.SameFloorAsync(f, set);
        var a = new Assist { T = t, F = f, File = file, Flow = flowPath, Day = day, Shift = shift, App = app, As = who, Op = await who("OpM"), Cast = await who("OpG"), T0 = now.AddSeconds(-2) };
        var s = await Start(a.Op, "MC-LINE", day, shift, f.M1); Assert.True(s.Status == HttpStatusCode.OK, s.ToString()); a.Stint = s.Body.GetProperty("id").GetGuid();
        s = await Start(a.Cast, "GDC-CAST", day, shift, f.G1); Assert.True(s.Status == HttpStatusCode.OK, s.ToString()); a.CastStint = s.Body.GetProperty("id").GetGuid();
        a.F.Clock.Now = a.T0.AddSeconds(2); return a;
    }
    private static Task<Res> Send(Assist a, RegisterPayload p, DateTimeOffset? queued = null, Guid? id = null, string kind = "Rejection") => Submit(a.Op, "MC-LINE", a.Day, a.Shift, kind, p, id, stint: a.Stint, queuedAt: queued);
    private static Task<Res> SendCast(Assist a, RegisterPayload p, DateTimeOffset? queued = null, string kind = "Production") => Submit(a.Cast, "GDC-CAST", a.Day, a.Shift, kind, p, stint: a.CastStint, queuedAt: queued);
    private static async Task<JsonElement> Stored(Assist a, Guid id) { var r = await Get(await a.As("Pqm"), $"/api/register/submissions/{id}"); Assert.Equal(HttpStatusCode.OK, r.Status); return r.Body.GetProperty("submission"); }
    private static async Task Approve(Assist a, Guid id) { var v = await Decide(await a.As("SupA"), id, 1, Decisions.Verify); Assert.True(v.Status == HttpStatusCode.OK, v.ToString()); v = await Decide(await a.As("Pqm"), id, 1, Decisions.Approve); Assert.True(v.Status == HttpStatusCode.OK, v.ToString()); }

    [Fact]
    public async Task R132_01_control_a_proven_reading_is_accepted_and_a_forged_one_is_refused()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P01", own);
        var s = a.Mc(200); a.Rows(s); var (state, proof, _) = await a.Preview(a.Op, a.F.M1); Assert.Equal("current", state);
        var ok = await Send(a, a.Reject(a.Trace(s, proof))); Assert.True(ok.Status == HttpStatusCode.Created, ok.ToString());
        Assert.Equal("machine_observation", (await Send(a, a.Reject(a.Trace(s, null)))).Code);
        Assert.Equal("machine_observation", (await Send(a, a.Reject(a.Trace(s with { Actual = 5000 }, proof)))).Code);
        // another operator's proof
        Assert.Equal("machine_observation", (await SendCast(a, Prod(a.F.G1, 200, a.F.Model, a.F.Die1) with { CastingCell = "SYN-1", SelectionTrace = new("selection", a.F.G1, a.F.Model, a.F.Die1, "GDC", s.At, 200, true, false, proof) })).Code);
        // a manual entry needs no reading
        var plain = await Send(a, a.Reject()); Assert.True(plain.Status == HttpStatusCode.Created, plain.ToString());
    }

    [Fact]
    public async Task R132_02_an_amendment_cannot_carry_an_invented_reading()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P02", own);
        a.Rows(a.Mc(200)); var id = Guid.NewGuid(); var p = a.Reject(); var made = await Send(a, p, id: id); Assert.True(made.Status == HttpStatusCode.Created, made.ToString()); await Approve(a, id);
        var forged = new SelectionTrace("qr", a.F.M1, a.F.Model, null, "VMC", a.T0.AddDays(-3), 99999, false, false);
        var r = await Submit(await a.As("Pqm"), "MC-LINE", a.Day, a.Shift, "Rejection", p with { Remarks = "changed", SelectionTrace = forged }, amends: id, reason: "review");
        Assert.True(r.Status != HttpStatusCode.Created, "accepted: a dashboard reading of 99999, three days old, that no server ever gave");
    }

    [Fact]
    public async Task R132_03_a_correction_cannot_carry_an_invented_reading()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P03", own);
        a.Rows(a.Mc(200)); var id = Guid.NewGuid(); var p = a.Reject(); var made = await Send(a, p, id: id); Assert.True(made.Status == HttpStatusCode.Created, made.ToString());
        var forged = new SelectionTrace("selection", a.F.M1, a.F.Model, null, "VMC", a.T0.AddDays(-3), 99999, false, false);
        var r = await Post(a.Op, $"/api/register/submissions/{id}/versions", new CorrectRequest(1, p with { SelectionTrace = forged }, "review"));
        Assert.True((int)r.Status is >= 400 and < 500 && r.Code == "machine_observation", "expected machine_observation, got " + r);
    }

    [Fact]
    public async Task R132_correction_keeps_verified_observation_out_of_field_changes()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P24", own);
        var s = a.Mc(200); a.Rows(s); var (_, proof, _) = await a.Preview(a.Op, a.F.M1);
        var id = Guid.NewGuid(); var original = a.Reject(a.Trace(s, proof));
        Assert.Equal(HttpStatusCode.Created, (await Send(a, original, id:id)).Status);
        var corrected = a.Reject() with { Remarks="reviewed" };
        var r = await Post(a.Op, $"/api/register/submissions/{id}/versions", new CorrectRequest(1,corrected,"review"));
        Assert.Equal(HttpStatusCode.OK,r.Status);
        Assert.DoesNotContain("selectionTrace", r.Body.GetProperty("changesFromPrevious").GetRawText());
        var versions=(await Stored(a,id)).GetProperty("versions");
        Assert.Equal(200,versions[1].GetProperty("payload").GetProperty("selectionTrace").GetProperty("counter").GetInt32());
    }

    [Fact]
    public async Task R132_04_an_entry_at_normal_speed_is_not_refused_because_the_reading_was_already_old()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P04", own);
        // the reading is 4 minutes old and shown as current; the operator saves 90 seconds later. A rejection does not use the count.
        var s = a.Mc(200, a.T0.AddSeconds(2).AddMinutes(-4)); a.Rows(s); var (state, proof, _) = await a.Preview(a.Op, a.F.M1); Assert.Equal("current", state);
        a.F.Clock.Now = a.T0.AddSeconds(2).AddSeconds(90); a.Rows(s with { Actual = 203, At = a.F.Clock.Now.AddSeconds(-5) });   // the source is alive and still on the same run
        var r = await Send(a, a.Reject(a.Trace(s, proof))); Assert.True(r.Status == HttpStatusCode.Created, "a rejection saved 90 s after a reading shown as current: " + r);
    }


    [Fact]
    public async Task R132_06_a_count_is_not_accepted_after_the_run_changed_by_calling_the_entry_queued()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P06", own);
        var s = a.Mc(200); a.Rows(s); var (_, proof, _) = await a.Preview(a.Op, a.F.M1);
        a.Rows(s with { Actual = 12, Run = "RUN-2", At = a.T0.AddSeconds(2) }); a.F.Clock.Now = a.T0.AddSeconds(2);
        var p = Prod(a.F.M1, 200, a.F.Model) with { GrossMachining = true, SelectionTrace = a.Trace(s, proof, used: true) };
        Assert.Equal("machine_observation", (await Send(a, p, kind: "Production")).Code);   // online: refused
        var r = await Send(a, p, a.F.Clock.Now, kind: "Production");                        // the same request with queued=true, sent at the same moment
        Assert.True(r.Status != HttpStatusCode.Created, "the word 'queued' from the client switches the current-run check off");
    }

    [Fact]
    public async Task R132_07_a_displayed_count_can_be_saved_while_the_machine_keeps_running()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P07", own);
        var s = a.Mc(200); a.Rows(s); var (_, proof, _) = await a.Preview(a.Op, a.F.M1);
        a.Rows(s with { Actual = 201, At = a.T0.AddSeconds(2) }); a.F.Clock.Now = a.T0.AddSeconds(2);   // one more wheel, seconds later, the same run
        var r = await Send(a, Prod(a.F.M1, 200, a.F.Model) with { GrossMachining = true, SelectionTrace = a.Trace(s, proof, used: true) }, kind: "Production");
        Assert.True(r.Status == HttpStatusCode.Created, "one wheel later: " + r);
    }

    [Fact]
    public async Task R132_08_a_machine_running_two_cavities_gives_a_reading_without_naming_one_of_them()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P08", own);
        a.Rows(a.Gdc(100, a.F.Die1), a.Gdc(100, a.F.Die2)); var two = await a.Preview(a.Cast, a.F.G1);
        a.Rows(a.Gdc(200, a.F.Die1)); var one = await a.Preview(a.Cast, a.F.G1);
        // one row per cavity is the only true description of two cavities; one row naming S1 for the machine's whole count is not
        Assert.Null(two.Proof);
        Assert.Equal(("current", "not current"), (two.State, one.State == "current" ? "current, cavity S1 for all 200" : "not current"));
    }

    [Fact]
    public async Task R132_09_a_reading_survives_an_upgrade_of_the_application_folder()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P09", own);
        var s = a.Mc(200); a.Rows(s); var (_, proof, _) = await a.Preview(a.Op, a.F.M1); a.F.Clock.Now = a.T0.AddSeconds(2); var p = a.Reject(a.Trace(s, proof)); var saved = a.F.Clock.Now;
        var other = Directory.CreateTempSubdirectory(); Directory.CreateDirectory(Path.Combine(other.FullName, "wwwroot"));
        await using var next = a.App.WithWebHostBuilder(b => Microsoft.AspNetCore.Hosting.HostingAbstractionsWebHostBuilderExtensions.UseContentRoot(b, other.FullName));   // the new release in its own folder, same keys, same database
        var u = a.F.People["OpM"]; var op = ClientFor(next, await own.LoginAsync(u.Username, u.Password)); a.F.Clock.Now = saved.AddMinutes(20);
        var r = await Submit(op, "MC-LINE", a.Day, a.Shift, "Rejection", p, stint: a.Stint, queuedAt: saved);
        Assert.True(r.Status == HttpStatusCode.Created, "saved offline before the upgrade, sent after it: " + r);
    }

    [Fact]
    public async Task R132_10_a_selection_note_without_a_source_cannot_claim_a_suggestion_the_allocation_never_made()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P10", own);
        a.Rows(); var r = await Send(a, a.Reject(new SelectionTrace("qr", a.F.M1, 999999, null, null, null, null, false, true)) with { Remarks = "x" });
        Assert.True(r.Status != HttpStatusCode.Created, "stored: read by QR, suggested model 999999 (no such model)");
    }

    [Fact]
    public async Task R132_11_the_approved_reports_do_not_depend_on_the_selection_note()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P11", own);
        var s = a.Mc(200); a.Rows(s); var (_, proof, _) = await a.Preview(a.Op, a.F.M1); a.F.Clock.Now = a.T0.AddSeconds(2);
        async Task<string> Reports() { var pqm = await a.As("Pqm"); var x = await Get(pqm, $"/api/register/reports/period?from={a.Day:yyyy-MM-dd}&to={a.Day:yyyy-MM-dd}"); Assert.Equal(HttpStatusCode.OK, x.Status); return x.Body.GetProperty("rates").GetRawText(); }
        var prodId = Guid.NewGuid(); var pr = await Send(a, Prod(a.F.M1, 200, a.F.Model) with { GrossMachining = true, SelectionTrace = a.Trace(s, proof, used: true) }, id: prodId, kind: "Production"); Assert.True(pr.Status == HttpStatusCode.Created, pr.ToString());
        var before = await Reports(); await Approve(a, prodId); var posted = await Reports(); Assert.NotEqual(before, posted);   // nothing before approval
        // a second count for the machine and shift is refused, with or without a reading
        Assert.Equal("production_already_recorded", (await Send(a, Prod(a.F.M1, 200, a.F.Model) with { GrossMachining = true, SelectionTrace = a.Trace(s, proof, used: true) }, kind: "Production")).Code);
        Assert.Equal("production_already_recorded", (await Send(a, Prod(a.F.M1, 200, a.F.Model) with { GrossMachining = true }, kind: "Production")).Code);
        var id1 = Guid.NewGuid(); var with = a.Reject(a.Trace(s, proof)); Assert.Equal(HttpStatusCode.Created, (await Send(a, with, id: id1)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(a, with, id: id1)).Status);   // the same entry again: one booking
        Assert.Equal(1, await SqlFixture.Scalar<int>(own.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE Kind=N'Rejection'"));
        await Approve(a, id1); var one = await Reports(); Assert.Contains("200", one);
        TestContext.Current.TestOutputHelper?.WriteLine(one[..Math.Min(1500, one.Length)]);
    }

    [Fact]
    public async Task R132_12_the_protected_reading_is_not_sent_to_every_reader_of_the_lists()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P12", own);
        var s = a.Mc(200); a.Rows(s); var (_, proof, _) = await a.Preview(a.Op, a.F.M1); a.F.Clock.Now = a.T0.AddSeconds(2);
        var plain = Guid.NewGuid(); var traced = Guid.NewGuid(); Assert.Equal(HttpStatusCode.Created, (await Send(a, a.Reject(), id: plain)).Status); Assert.Equal(HttpStatusCode.Created, (await Send(a, a.Reject(a.Trace(s, proof)), id: traced)).Status);
        int Size(Guid id) => SqlFixture.Scalar<int>(own.MasterCs, $"SELECT CAST(DATALENGTH(Payload)/2 AS int) FROM qa.RegisterVersions WHERE SubmissionId='{id}'").Result;
        var list = await Get(await a.As("SupA"), $"/api/register/submissions?from={a.Day:yyyy-MM-dd}&to={a.Day:yyyy-MM-dd}");
        Assert.False(list.Body.GetRawText().Contains(proof!), $"stored {Size(plain)} characters without and {Size(traced)} with a reading; the proof is {proof!.Length} characters and is in every reviewer's list");
    }

    [Fact]
    public async Task R132_20_long_Hindi_remarks_can_be_saved_with_a_reading()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P20", own); var rs = new List<string>(); var ok = true;
        foreach (var (run, n, trace) in new[] { ("RUN-1", 500, false), ("RUN-1", 500, true), (new string('R', 80), 500, true), (new string('R', 80), 350, true) })
        {
            var s = a.Mc(200) with { Run = run }; a.Rows(s); a.F.Clock.Now = a.T0.AddSeconds(2); var (state, proof, _) = await a.Preview(a.Op, a.F.M1); var id = Guid.NewGuid();
            var p = (trace ? a.Reject(a.Trace(s, proof)) : a.Reject()) with { Remarks = new string('\u0915', n) }; string got;
            try { var r = await Send(a, p, id: id); got = (int)r.Status + " " + r.Code; ok &= r.Status == HttpStatusCode.Created; } catch (Exception e) { got = "server error: " + e.GetBaseException().Message.Split('\n')[0]; ok = false; }
            var len = await SqlFixture.Scalar<int>(own.MasterCs, $"SELECT CAST(ISNULL(MAX(DATALENGTH(Payload)/2),0) AS int) FROM qa.RegisterVersions WHERE SubmissionId='{id}'");
            rs.Add($"{n} letters, reading {trace}, run name {run.Length} characters, {state}: {got}; stored {len}");
        }
        Assert.True(ok, string.Join("\n", rs));
    }

    [Fact]
    public async Task R132_21_a_casting_shop_reader_sees_the_open_entries_of_the_casting_shop()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE"); var t = new RegisterTests(own);
        var D = new DateOnly(2036, 9, 8); await using var f = await t.FloorAsync(D, "P21", 2, true, Trial100()); var g = await own.CreateUserAsync("Supervisor", "GDC");
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpG, "GDC-CAST", D, "S1", f.G1)).Status);
        await Punch(f.OpG, "GDC-CAST", D, "S1", RegisterKinds.Rework, Matrix("G12", "1", "WELD", "Weld fault 1", 1, f.Model, Stages.Gdc));
        await Punch(f.OpG, "GDC-CAST", D, "S1", RegisterKinds.Rejection, Rej(f.G1, "Casting", Stages.Gdc, Stages.Gdc, 1, "Bore B/H", model: f.Model, die: f.Die1) with { CastingDate = D, CastingShift = "S1", DetectedLocal = f.Clock.Now.ToOffset(TimeSpan.FromMinutes(330)).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture), DetectionShift = "S1", DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime) });
        var (app, _) = await t.SameFloorAsync(f, new Dictionary<string, string?> { ["Register:ShopReportManagers"] = $"{g.Id}" }); await using var scoped = app; using var c = ClientFor(app, await own.LoginAsync(g.Username, g.Password));
        string Rows(JsonElement r) => string.Join(" / ", r.GetProperty("tables").EnumerateArray().Where(x => x.GetProperty("name").GetString() == "Open review").SelectMany(x => x.GetProperty("breakdown").EnumerateArray()).Where(x => x.GetProperty("name").GetString() == "Exception summary").Select(x => x.GetProperty("rows").GetRawText()));
        var mine = await Get(c, "/api/register/reports/management?month=2036-09&shift=S1%2BS2"); Assert.Equal(HttpStatusCode.OK, mine.Status); var plant = (await Get(f.Mgmt, "/api/register/reports/management?month=2036-09&shift=S1%2BS2")).Body;
        foreach(var report in new[]{mine.Body,plant})
            Assert.Contains("[\"Submitted\",2]",Rows(report));
    }

    [Fact]
    public async Task R132_22_a_queued_entry_survives_a_small_clock_difference()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P22", own); var rs = new List<string>(); var ok = true;
        foreach (var off in new[] { 0, -60, 90 })
        {
            var s = a.Mc(200, a.T0.AddSeconds(2).AddSeconds(-20)); a.Rows(s); var (_, proof, _) = await a.Preview(a.Op, a.F.M1); a.F.Clock.Now = a.T0.AddSeconds(2); var saved = a.F.Clock.Now.AddSeconds(off);
            a.F.Clock.Now = saved; var p = a.Reject(a.Trace(s, proof)); var bare = a.Reject(); a.F.Clock.Now = saved.AddSeconds(-off); var r = await Send(a, p, saved); var plain = await Send(a, bare, saved);
            rs.Add($"tablet clock {off:+0;-0;0} s: with a reading {(int)r.Status} {r.Code}, manual {(int)plain.Status} {plain.Code}");
            // A future detection minute is forbidden even for manual entries.
            Assert.Equal((plain.Status, plain.Code),(r.Status,r.Code));
            if (off>0) Assert.Equal("detection_time",r.Code);
            else ok &= r.Status == HttpStatusCode.Created;
        }
        Assert.True(ok, string.Join("\n", rs));
    }


    [Fact]
    public async Task R132_14_the_reading_uses_the_applications_clock()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P14", own);
        a.F.Clock.Now = a.T0.AddMinutes(10); a.Rows(a.Mc(200, a.F.Clock.Now.AddSeconds(-5))); var (state, _, _) = await a.Preview(a.Op, a.F.M1);
        Assert.Equal("current", state);
    }

    [Fact]
    public async Task R132_15_two_operators_and_a_moved_stint_cannot_reuse_a_reading()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P15", own);
        var s = a.Mc(200); a.Rows(s); var (_, proof, _) = await a.Preview(a.Op, a.F.M1); a.F.Clock.Now = a.T0.AddSeconds(2);
        var p = a.Reject(a.Trace(s, proof)); var none = await Submit(a.Op, "MC-LINE", a.Day, a.Shift, "Rejection", p); Assert.Equal("machine_observation", none.Code);   // no stint named
        Assert.Equal("machine_observation", (await Send(a, p with { SelectionTrace = p.SelectionTrace! with { Changed = true } , Remarks = null })).Code is { } c && c is "machine_observation" or "invalid_entry" ? "machine_observation" : "other");
        // the same reading for two different wheels is allowed (a suggestion, not a wheel identity)
        Assert.Equal(HttpStatusCode.Created, (await Send(a, p)).Status); Assert.Equal(HttpStatusCode.Created, (await Send(a, p)).Status);
        // every untrusted state
        foreach (var (name, rows, want) in new (string, ProductionSignal[], string)[] { ("none", [], "missing"), ("two runs", [s, s with { Run = "RUN-2" }], "ambiguous"), ("future", [a.Mc(200, a.T0.AddSeconds(2).AddMinutes(1))], "invalid"),
            ("old", [a.Mc(200, a.T0.AddSeconds(2).AddMinutes(-6))], "stale"), ("source", [s with { Source = "OTHER" }], "invalid"), ("cavity at machining", [s with { DieId = a.F.Die1 }], "invalid") })
        { a.Rows(rows); Assert.Equal((name, want), (name, (await a.Preview(a.Op, a.F.M1)).State)); }
        Assert.Equal("scope", (await a.Preview(a.Op, a.F.G1)).State);
    }

    [Fact]
    public async Task R132_16_an_unknown_or_retired_model_in_the_reading_is_not_called_current()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P16", own);
        a.Rows(a.Mc(200, model: 987654)); Assert.NotEqual("current", (await a.Preview(a.Op, a.F.M1)).State);
    }

    [Fact]
    public async Task R132_17_offline_expiry_is_explained_and_cannot_be_reset()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await using var a = await AssistAsync("P17", own);
        a.F.Clock.Now = a.T0.AddSeconds(2); var p = a.Reject(); var saved = a.F.Clock.Now; a.F.Clock.Now = saved.AddHours(49);
        var first = await Send(a, p, saved); Assert.Equal("offline_expired", first.Code);
        // "Correct and send again" as the tablet does it: a new number, saved now, the original detection stamp kept
        var again = await Send(a, p with { Remarks = "sent again" }, a.F.Clock.Now);
        Assert.Equal("offline_expired", again.Code);
    }

    [Fact]
    public async Task R132_18_the_workbook_of_a_shop_reader_says_which_shops_it_covers()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE"); var t = new RegisterTests(own);
        await using var f = await t.FloorAsync(new DateOnly(2036, 9, 8), "P18", 2, true, Trial100()); var g = await own.CreateUserAsync("Supervisor", "GDC");
        var (app, _) = await t.SameFloorAsync(f, new Dictionary<string, string?> { ["Register:ShopReportManagers"] = $"{g.Id}" }); await using var scoped = app; using var c = ClientFor(app, await own.LoginAsync(g.Username, g.Password));
        async Task<(string Name, string Text)> Book(HttpClient who)
        {
            var r = await who.GetAsync("/api/register/reports/management?month=2036-09&shift=S1%2BS2&excel=true"); Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            using var z = new System.IO.Compression.ZipArchive(await r.Content.ReadAsStreamAsync()); var all = new System.Text.StringBuilder();
            foreach (var e in z.Entries.Where(e => e.FullName.EndsWith(".xml"))) { using var rd = new StreamReader(e.Open()); all.Append(rd.ReadToEnd()); }
            return (r.Content.Headers.ContentDisposition?.FileName ?? "", all.ToString());
        }
        var part = await Book(c); var whole = await Book(f.Mgmt); static bool Says(string x) => System.Text.RegularExpressions.Regex.IsMatch(x, "assigned shop|not the consolidated|shops? covered|Shops?: ", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        Assert.True(Says(part.Text) && part.Name != whole.Name && !Says(whole.Text), $"file name of both: {part.Name}; the shop reader's workbook ({part.Text.Length} characters) names no scope; plant workbook says it: {Says(whole.Text)}");
    }

    [Fact]
    public async Task R132_19_rework_decisions_and_operations_of_one_report_cover_the_same_shops()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE"); var t = new RegisterTests(own);
        var D = new DateOnly(2036, 9, 8); await using var f = await t.FloorAsync(D, "P19", 2, true, Trial100());
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpG, "GDC-CAST", D, "S1", f.G1)).Status);
        var id = await Punch(f.OpG, "GDC-CAST", D, "S1", RegisterKinds.Rework, Matrix("G12", "1", "WELD", "Weld fault 1", 1, f.Model, Stages.Gdc));
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, id, 1, Decisions.ReworkPass)).Status);
        var v = await Decide(f.SupA, id, 1, Decisions.Verify); var a = await Decide(f.Pqm, id, 1, Decisions.Approve); Assert.True(a.Status == HttpStatusCode.OK, v + " / " + a);
        var r = (await Get(f.Mgmt, "/api/register/reports/management?month=2036-09&shift=S1%2BS2")).Body; var s = r.GetProperty("tables").EnumerateArray().Single(x => x.GetProperty("name").GetString() == "Recorded rework decisions");
        var ops = s.GetProperty("breakdown").EnumerateArray().Single(x => x.GetProperty("name").GetString() == "Approved operations");
        Assert.True(s.GetProperty("rows").GetArrayLength() == ops.GetProperty("rows").GetArrayLength(), "decisions " + s.GetProperty("rows").GetRawText() + " ; approved operations " + ops.GetProperty("rows").GetRawText());
    }
}
