using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Quality.Core.Register;
using Xunit;
namespace Quality.Tests.Integration;

/// <summary>R128 (D3): the offline practice page lets a reviewer book, verify, return, approve, amend and reverse. It answers from its own
/// practice_server.js. One script of about 150 requests is played against the API; the same requests then go to that file (node), and every
/// answer is compared: status, code, sentence, status words, amounts and percentages. Databases of its own, because the shifts are S1 and S2.</summary>
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R128_the_practice_page_answers_as_the_server_does()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync();
        await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE");
        await new RegisterTests(own).PracticeAnswersAsync();
    }

    private async Task PracticeAnswersAsync()
    {
        var d = new DateOnly(2036, 9, 17); var day = d.ToString("yyyy-MM-dd"); var file = Path.GetTempFileName(); var matrix = Path.GetTempFileName(); var log = new JsonArray();
        try
        {
            await File.WriteAllTextAsync(matrix, JsonSerializer.Serialize(new MakerFlow(new[] { "1", "2", "3A", "4", "5" }.Select(x => new MakerOperation(x, "SYN-Op", ["SYN-A", "SYN-B"])).ToArray(), [])));
            var opts = Trial100(); opts["Register:MakerFlowPath"] = matrix;
            await using var f = await FloorAsync(d, "R128P", 2, true, opts);
            var second = await F.CreateUserAsync("PlantQualityManager", "GDC", "CNC", "PRE", "FINAL");
            var hod2 = ClientFor(f.App, await F.LoginAsync(second.Username, second.Password));
            var people = new Dictionary<string, HttpClient> { ["OpG"] = f.OpG, ["OpM"] = f.OpM, ["SupA"] = f.SupA, ["SupB"] = f.SupB, ["Hod"] = f.Pqm, ["Hod2"] = hod2, ["Mgmt"] = f.Mgmt };
            void At(string plant) => f.Clock.Now = DateTimeOffset.Parse($"{day}T{plant}+05:30", System.Globalization.CultureInfo.InvariantCulture);
            At("08:00:00");

            async Task<Res> Call(string who, string method, string path, object? body = null)
            {
                f.Clock.Now = f.Clock.Now.AddSeconds(1);   // no two decisions at the same moment: the figures apply them in time order
                var at = f.Clock.Now.UtcDateTime; path = "/api/register/" + path;
                var r = await Read(method == "GET" ? await people[who].GetAsync(path) : await people[who].PostAsJsonAsync(path, body));
                log.Add(new JsonObject { ["as"] = who, ["method"] = method, ["path"] = path, ["body"] = body is null ? null : JsonSerializer.SerializeToNode(body, JsonSerializerOptions.Web), ["at"] = at.ToString("O"),
                    ["status"] = (int)r.Status, ["answer"] = r.Body.ValueKind == JsonValueKind.Undefined ? null : JsonNode.Parse(r.Body.GetRawText()) });
                return r;
            }
            async Task Is(HttpStatusCode status, string? code, Task<Res> call) { var r = await call; Assert.True(r.Status == status && r.Code == code, $"expected {(int)status} {code}: {r}"); }
            const HttpStatusCode Ok = HttpStatusCode.OK, Made = HttpStatusCode.Created, Bad = HttpStatusCode.BadRequest, No = HttpStatusCode.Forbidden, Clash = HttpStatusCode.Conflict;
            object Entry(Guid id, string kind, string station, RegisterPayload p, Guid? amends = null, bool reversal = false, string? reason = null, string shift = "S1") =>
                new SubmitRequest(id, kind, station, d, shift, p, amends, reversal, reason, null, RegisterApp.Current);
            object Say(int version, string decision, string? note = null, Guid? dup = null, string? why = null) => new DecideRequest(version, decision, note, dup, why);
            Task<Res> Save(string who, Guid id, string kind, RegisterPayload p) => Call(who, "POST", "submissions", Entry(id, kind, who == "OpG" ? "GDC-CAST" : "MC-LINE", p));
            Task<Res> Judge(string who, Guid id, object b) => Call(who, "POST", $"submissions/{id}/decision", b);
            Task<Res> Correct(string who, Guid id, int version, RegisterPayload p) => Call(who, "POST", $"submissions/{id}/versions", new CorrectRequest(version, p, "SYN corrected"));
            RegisterPayload Found(RegisterPayload p, string cast = "S1") { var now = f.Clock.Now.UtcDateTime.AddMinutes(330);
                return p with { CastingDate = d.AddDays(-1), CastingShift = cast, DetectedLocal = now.ToString("yyyy-MM-dd'T'HH:mm"), DetectionShift = "S1", DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime) }; }
            RegisterPayload Mr(string defect = "CHATTERING") => Found(Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, defect, model: f.Model, die: f.Die1));
            RegisterPayload Cast(string category, string? defect) => Found(Rej(f.G1, category, "GDC", "GDC", 1, defect, model: f.Model, die: f.Die1)) with { CastingCell = "SYN-1" };
            RegisterPayload Pour(int n, int? die) => Prod(f.G1, n, n == 0 ? null : f.Model, die) with { CastingCell = "SYN-1" };
            RegisterPayload Machined(int n) => Prod(f.M1, n, f.Model) with { GrossMachining = true };
            async Task Reports() { foreach (var who in new[] { "SupA", "Hod", "Mgmt", "OpM" }) foreach (var path in new[] { $"reports/morning?date={day}", $"reports/period?from={d.AddDays(-6):yyyy-MM-dd}&to={day}", $"reports/shift-map?from={d.AddDays(-6):yyyy-MM-dd}&to={day}" }) await Call(who, "GET", path); }
            async Task Lists()
            {
                var range = $"from={day}&to={day}";
                foreach (var who in new[] { "SupA", "Hod", "OpM" }) foreach (var path in new[] { $"submissions?{range}", $"submissions?{range}&status=Submitted&order=oldest", $"submissions?{range}&status=Submitted&amendments=true", $"submissions/counts?{range}",
                    $"review/rows?{range}", $"review/rows?{range}&reviewGroup=MR%2BCRAM&shift=S1", $"review/summary?{range}", $"review/summary?{range}&status=Returned", $"shifts/handover?shopId={f.Cnc}&productionDate={day}&shiftCode=S1", "issues" }) await Call(who, "GET", path);
            }
            var defects = (await Get(f.OpG, "/api/register/catalogue")).Body.GetProperty("GDC-CAST").EnumerateArray().Where(x => x.GetProperty("category").GetString() == "Casting" && !x.GetProperty("requiresRemark").GetBoolean()).Select(x => x.GetProperty("name").GetString()!).ToArray();
            var cram = (await Get(f.OpM, "/api/register/catalogue")).Body.GetProperty("MC-LINE").EnumerateArray().First(x => x.GetProperty("category").GetString() == "CRAM" && !x.GetProperty("requiresRemark").GetBoolean()).GetProperty("name").GetString()!;
            Guid N() => Guid.NewGuid();

            // the maker: a shift first, then counts and rejects; each rule refused once
            await Is(Clash, "shift_not_started", Save("OpM", N(), "Production", Machined(60)));
            foreach (var (who, station, machine) in new[] { ("OpM", "MC-LINE", f.M1), ("OpG", "GDC-CAST", f.G1) })
                await Is(Ok, null, Call(who, "POST", "shift/start", new { stationCode = station, productionDate = d, shiftCode = "S1", machineIds = new[] { machine }, app = RegisterApp.Current }));
            Guid machined = N(), pour1 = N(), pour2 = N(), mr1 = N(), mr2 = N(), mr3 = N(), mr4 = N(), setting = N(), cram1 = N(), warm = N(), cast1 = N(), cast2 = N(), weld = N();
            await Is(Bad, "production_stage", Save("OpM", N(), "Production", Machined(60) with { GrossMachining = null }));
            await Is(Made, null, Save("OpM", machined, "Production", Machined(60)));
            await Is(Clash, "production_already_recorded", Save("OpM", N(), "Production", Machined(5)));
            await Is(Clash, "production_already_recorded", Save("OpM", N(), "Production", Prod(f.M1, 0) with { GrossMachining = true }));
            await Is(Bad, "maker_workflow", Save("OpG", N(), "Production", Pour(66, f.Die1) with { CastingCell = "SYN-9" }));
            await Is(Bad, "invalid_entry", Save("OpG", N(), "Production", Pour(66, null)));
            await Is(Made, null, Save("OpG", pour1, "Production", Pour(66, f.Die1))); await Is(Made, null, Save("OpG", pour2, "Production", Pour(64, f.Die2)));
            foreach (var p in new[] { Mr() with { DieId = null }, Mr() with { ModelId = null }, Mr() with { Quantity = 2 }, Mr() with { Defect = "SYN-UNKNOWN" }, Mr() with { Category = "SYN" }, Mr() with { CastingDate = null }, Mr() with { CastingShift = null },
                Mr() with { DetectionStage = "GDC" }, Mr() with { CavityUnreadable = true, DieId = null }, Mr() with { MachineId = null }, Mr() with { DieId = 999999 }, Mr() with { BookingPoint = "1" }, Prod(f.M1, null) with { GrossMachining = true },
                Prod(f.M1, 5) with { GrossMachining = true } }) await Is(Bad, "invalid_entry", Save("OpM", N(), p.Category is null ? "Production" : "Rejection", p));
            await Is(Bad, "machine_not_in_shop", Save("OpM", N(), "Rejection", Mr() with { MachineId = f.G1 }));
            await Is(Bad, "casting_after_detection", Save("OpM", N(), "Rejection", Mr() with { CastingDate = d.AddDays(1) }));
            await Is(Bad, "casting_window", Save("OpM", N(), "Rejection", Mr() with { CastingDate = d, CastingShift = "S2" }));
            await Is(Bad, "casting_shift_unknown", Save("OpM", N(), "Rejection", Mr() with { CastingShift = "Z" }));
            await Is(Bad, "casting_too_old", Save("OpM", N(), "Rejection", Mr() with { CastingDate = d.AddDays(-400) }));
            await Is(Bad, "detection_capture", Save("OpM", N(), "Rejection", Mr() with { DetectionSource = "hold" }));
            await Is(Bad, "detection_time", Save("OpM", N(), "Rejection", Mr() with { DetectedLocal = $"{day}T05:00" }));
            await Is(Bad, "action_not_at_station", Save("OpM", N(), "LeakTest", new RegisterPayload()));
            foreach (var (who, id, p) in new[] { ("OpM", mr1, Mr()), ("OpM", mr2, Mr("DENT")), ("OpM", mr4, Mr()), ("OpM", setting, Mr() with { Category = "Setting", Defect = null }),
                ("OpM", cram1, Found(Rej(f.M1, "CRAM", "MC", "GDC", 1, cram, model: f.Model, die: f.Die2))), ("OpG", warm, Cast("WarmUp", null)), ("OpG", cast1, Cast("Casting", defects[0])), ("OpG", cast2, Cast("Casting", defects[1])) })
                await Is(Made, null, Save(who, id, "Rejection", p));
            var kept = Mr();
            await Is(Made, null, Save("OpM", mr3, "Rejection", kept)); await Is(Ok, null, Save("OpM", mr3, "Rejection", kept));
            await Is(Clash, "submission_id_reused", Save("OpM", mr3, "Rejection", kept with { Defect = "DENT" }));
            var rework = new RegisterPayload { BookingPoint = "3A", ReworkStage = "G3A", ReworkOperation = "3A-SYN-Op", Operations = 1, Defect = "SYN-A", ModelId = f.Model, DieId = f.Die1, MachineId = f.M1, CastingDate = d, CastingShift = "S1" };
            foreach (var p in new[] { rework with { CastingShift = null }, rework with { MachineId = null }, rework with { DieId = null }, rework with { CastingCell = "SYN-1" } }) await Is(Bad, "maker_workflow", Save("OpM", N(), "Rework", p));
            foreach (var p in new[] { rework with { Operations = 2 }, rework with { Defect = "SYN-Z" }, rework with { ReworkOperation = "4-SYN-Op", BookingPoint = "4", ReworkStage = "G3B4" } }) await Is(Bad, "invalid_entry", Save("OpM", N(), "Rework", p));
            await Is(Made, null, Save("OpM", weld, "Rework", rework));
            await Is(No, "amend_not_allowed", Call("OpM", "POST", "submissions", Entry(N(), "Rejection", "MC-LINE", kept, mr3, reason: "SYN")));
            await Is(No, "not_operator", Save("SupA", N(), "Rejection", kept));
            await Lists(); await Reports();   // nothing is approved: no booking is in a report

            // the Section Incharge: verify, return with a reason; the maker corrects
            At("09:00:00");
            await Is(No, "not_reviewer", Judge("OpM", mr1, Say(1, Decisions.Verify)));
            await Is(No, "approver_only", Judge("SupA", (await Verified(mr1)), Say(1, Decisions.Approve)));
            async Task<Guid> Verified(Guid id) { await Is(Clash, "not_verified", Judge("Hod", id, Say(1, Decisions.Approve))); await Is(Clash, "stale_version", Judge("SupA", id, Say(2, Decisions.Verify))); await Is(Ok, null, Judge("SupA", id, Say(1, Decisions.Verify))); return id; }
            await Is(Clash, "already_verified", Judge("SupB", mr1, Say(1, Decisions.Verify)));
            await Is(Clash, "already_verified", Judge("SupA", mr1, Say(1, Decisions.Return, "SYN", why: "WrongDefect")));
            await Is(Clash, "already_verified", Judge("SupA", mr1, Say(1, Decisions.Void, "SYN", mr2)));
            await Is(Bad, "reason_required", Judge("SupA", mr2, Say(1, Decisions.Return, "SYN"))); await Is(Bad, "note_required", Judge("SupA", mr2, Say(1, Decisions.Return, why: "Other")));
            await Is(Bad, "decision_unknown", Judge("SupA", mr2, Say(1, "Perhaps")));
            await Is(Ok, null, Judge("SupA", mr2, Say(1, Decisions.Return, "SYN wrong defect", why: "WrongDefect")));
            await Is(Clash, "already_decided", Judge("SupA", mr2, Say(1, Decisions.Verify)));
            var stored = (await Get(f.OpM, $"/api/register/submissions/{mr2}")).Body.GetProperty("submission").GetProperty("current").Deserialize<RegisterPayload>(JsonSerializerOptions.Web)!;
            await Lists();
            await Is(Bad, "no_change", Correct("OpM", mr2, 1, stored)); await Is(Clash, "stale_version", Correct("OpM", mr2, 2, stored with { Defect = "CHATTERING" }));
            await Is(Bad, "invalid_entry", Correct("OpM", mr2, 1, stored with { Defect = "SYN-UNKNOWN" }));
            await Is(Bad, "invalid_entry", Correct("OpM", mr2, 1, stored with { DetectedLocal = $"{day}T08:30" }));
            await Is(HttpStatusCode.NotFound, "not_found", Correct("OpG", mr2, 1, stored with { Defect = "CHATTERING" }));
            await Is(No, "not_owner", Correct("SupA", mr2, 1, stored with { Defect = "CHATTERING" }));
            await Is(Ok, null, Correct("OpM", mr2, 1, stored with { Defect = "CHATTERING", DieId = f.Die2 }));
            await Is(Clash, "not_correctable", Correct("OpM", mr1, 1, stored)); await Is(Ok, null, Judge("SupA", mr2, Say(2, Decisions.Verify)));
            await Is(Ok, null, Judge("Hod", mr2, Say(2, Decisions.Return, "SYN check again", why: "Other"))); await Is(Ok, null, Correct("OpM", mr2, 2, stored with { Defect = "CHATTERING" }));
            await Is(Bad, "duplicate_link_required", Judge("SupA", mr3, Say(1, Decisions.Void, "SYN twice"))); await Is(Bad, "duplicate_link_invalid", Judge("SupA", mr3, Say(1, Decisions.Void, "SYN twice", mr3)));
            await Is(Ok, null, Judge("SupA", mr3, Say(1, Decisions.Void, "SYN twice", mr1)));

            // one decision for a group: all or none, and a repeated request gets the same receipt
            object Group(Guid id, string decision, string? note, params (Guid Id, int Version)[] of) => new GroupDecideRequest(id, decision, [.. of.Select(x => new GroupItem(x.Id, x.Version))], note);
            (Guid, int)[] rest = [(machined, 1), (pour1, 1), (pour2, 1), (setting, 1), (cram1, 1), (warm, 1), (cast1, 1), (cast2, 1), (mr2, 3), (weld, 1)]; Guid bad = N(), g1 = N(), g2 = N();
            await Is(Clash, "already_verified", Call("SupA", "POST", "decisions/group", Group(bad, Decisions.Verify, null, [(machined, 1), (mr1, 1)])));
            await Is(Clash, "group_id_reused", Call("SupA", "POST", "decisions/group", Group(bad, Decisions.Verify, null, (machined, 1))));
            await Is(Ok, null, Call("SupA", "GET", $"decisions/group/{bad}")); await Is(Ok, null, Call("SupA", "POST", $"decisions/group/{bad}/settle", new { }));
            await Is(Bad, "group_decision_unknown", Call("SupA", "POST", "decisions/group", Group(N(), Decisions.Return, null, (machined, 1)))); await Is(Bad, "group_size", Call("SupA", "POST", "decisions/group", Group(N(), Decisions.Verify, null)));
            await Is(Bad, "group_duplicate", Call("SupA", "POST", "decisions/group", Group(N(), Decisions.Verify, null, (machined, 1), (machined, 1)))); await Is(No, "not_reviewer", Call("OpM", "POST", "decisions/group", Group(N(), Decisions.Verify, null, (machined, 1))));
            foreach (var again in new[] { 1, 2 }) await Is(Ok, null, Call("SupA", "POST", "decisions/group", Group(g1, Decisions.Verify, " SYN checked ", rest)));
            await Is(Clash, "group_id_reused", Call("SupA", "POST", "decisions/group", Group(g1, Decisions.Verify, null, rest))); await Is(Clash, "group_id_reused", Call("Hod", "POST", "decisions/group", Group(g1, Decisions.Verify, "SYN checked", rest)));
            await Is(Ok, null, Call("SupA", "GET", $"decisions/group/{g1}")); await Is(Ok, null, Call("SupA", "GET", $"decisions/group/{N()}"));
            await Lists(); await Reports();   // verified only: still nothing in a report

            // the HOD: approval posts the bookings
            await Is(Ok, null, Judge("Hod", mr1, Say(1, Decisions.Approve))); await Is(Clash, "already_decided", Judge("Hod", mr1, Say(1, Decisions.Approve))); await Reports();
            await Is(No, "approver_only", Call("SupB", "POST", "decisions/group", Group(N(), Decisions.Approve, null, rest)));
            await Is(Ok, null, Call("Hod", "POST", "decisions/group", Group(g2, Decisions.Approve, null, rest))); await Lists(); await Reports();
            Assert.Equal("Overall: 6 / 130 = 4.62%", (await Call("Hod", "GET", $"reports/morning?date={day}")).Body.GetProperty("rates")[0].GetProperty("text").GetString());

            // amendment and reversal: made by one person, approved by another HOD, in the reports only after that
            At("10:00:00"); Guid less = N(), gone = N(), late = N();
            Task<Res> Amend(string who, Guid id, string kind, string station, Guid of, RegisterPayload p, bool reversal = false, string? reason = "SYN recount") => Call(who, "POST", "submissions", Entry(id, kind, station, p, of, reversal, reason));
            await Is(Bad, "reason_required", Amend("Hod", less, "Production", "MC-LINE", machined, Machined(58), reason: " ")); await Is(Clash, "amend_target_not_posted", Amend("Hod", less, "Rejection", "MC-LINE", mr3, kept));
            await Is(Bad, "amend_mismatch", Amend("Hod", less, "Rejection", "MC-LINE", machined, kept));
            await Is(Made, null, Amend("Hod", less, "Production", "MC-LINE", machined, Machined(58))); await Lists(); await Reports();
            await Is(No, "self_approval", Judge("Hod", less, Say(1, Decisions.Approve))); await Is(No, "amendment_needs_plant_qm", Judge("SupA", less, Say(1, Decisions.Approve))); await Is(Bad, "decision_unknown", Judge("Hod2", less, Say(1, Decisions.Verify)));
            await Is(Bad, "note_required", Judge("Hod2", less, Say(1, Decisions.Return))); await Is(Bad, "group_amendment", Call("Hod2", "POST", "decisions/group", Group(N(), Decisions.Approve, null, (less, 1))));
            await Is(Ok, null, Judge("Hod2", less, Say(1, Decisions.Return, "SYN count again"))); await Is(Ok, null, Correct("Hod", less, 1, Machined(55))); await Is(Ok, null, Judge("Hod2", less, Say(2, Decisions.Approve))); await Reports();
            var mrNow = (await Get(f.Pqm, $"/api/register/submissions/{mr1}")).Body.GetProperty("submission").GetProperty("current").Deserialize<RegisterPayload>(JsonSerializerOptions.Web)!;
            await Is(Made, null, Amend("SupA", gone, "Rejection", "MC-LINE", mr1, mrNow, true, "SYN wrong wheel")); await Is(Ok, null, Judge("Hod", gone, Say(1, Decisions.Approve))); await Lists(); await Reports();
            // R129: cancelled by mistake: it is no original for a copy, a new change restores it, an older request does not undo what came after it, and a request that was sent back keeps no shift open
            At("10:20:00"); Guid back = N(), more = N(), old = N(), newer = N();
            await Is(Bad, "duplicate_link_invalid", Judge("SupA", mr4, Say(1, Decisions.Void, "SYN twice", mr1))); await Is(Bad, "duplicate_link_invalid", Judge("SupA", mr4, Say(1, Decisions.Void, "SYN twice", gone)));
            await Is(Bad, "detection_locked", Amend("SupA", N(), "Rejection", "MC-LINE", mr1, mrNow with { DeviceCapturedAt = $"{day}T02:00:00Z" }));
            await Is(Made, null, Amend("SupA", back, "Rejection", "MC-LINE", mr1, mrNow with { DieId = f.Die2 }, reason: "SYN cancelled by mistake")); await Is(Ok, null, Judge("Hod", back, Say(1, Decisions.Approve))); await Lists(); await Reports();
            await Is(Made, null, Amend("SupA", more, "Rejection", "MC-LINE", mr1, mrNow, true, "SYN check")); await Is(Ok, null, Judge("Hod", more, Say(1, Decisions.Return, "SYN it counts"))); await Lists(); await Reports();
            await Is(Made, null, Amend("SupA", old, "Rejection", "MC-LINE", mr1, mrNow)); await Is(Made, null, Amend("SupA", newer, "Rejection", "MC-LINE", mr1, mrNow with { DieId = f.Die2, Defect = "CHATTERING" }, reason: "SYN newer"));
            await Is(Ok, null, Judge("Hod", newer, Say(1, Decisions.Approve))); await Is(Clash, "approval_newer_change", Judge("Hod", old, Say(1, Decisions.Approve))); await Is(Clash, "correction_overtaken", Correct("SupA", old, 1, mrNow with { DieId = f.Die2 }));
            await Is(Ok, null, Judge("Hod", old, Say(1, Decisions.Return, "SYN overtaken"))); await Lists(); await Reports();
            Assert.Equal(0, (await Call("SupA", "GET", $"shifts/handover?shopId={f.Cnc}&productionDate={day}&shiftCode=S1")).Body.GetProperty("returned").GetInt32());
            var castNow = (await Get(f.Pqm, $"/api/register/submissions/{cast1}")).Body.GetProperty("submission").GetProperty("current").Deserialize<RegisterPayload>(JsonSerializerOptions.Web)!;
            await Is(Bad, "detection_locked", Amend("SupA", late, "Rejection", "GDC-CAST", cast1, castNow with { DeviceCapturedAt = $"{day}T02:00:00Z" })); await Is(Bad, "invalid_entry", Amend("SupA", late, "Rejection", "GDC-CAST", cast1, castNow with { Quantity = 3 }));
            await Is(Made, null, Amend("SupA", late, "Rejection", "GDC-CAST", cast1, castNow with { DieId = f.Die2 })); await Is(Ok, null, Judge("Hod", late, Say(1, Decisions.Approve))); await Reports();
            await Is(Clash, "production_already_recorded", Save("OpM", N(), "Production", Machined(3)));

            // HOLD: put aside, confirmed by the Section Incharge, booked, approved, and then closed by itself
            At("11:00:00"); var hold = N(); var tag = "SYN-H1"; object Tagged(Guid id, string t) => new { id, station = "MC-LINE", date = d, shift = "S1", issue = 8, modelId = f.Model, @ref = t };
            await Is(Ok, null, Call("OpM", "POST", "issues", Tagged(hold, tag))); await Is(Ok, null, Call("OpM", "POST", "issues", Tagged(hold, tag))); await Is(Clash, null, Call("OpM", "POST", "issues", Tagged(N(), "syn-h1")));
            await Is(HttpStatusCode.NotFound, null, Call("OpM", "POST", "issues/confirmation", new { station = "MC-LINE", tag })); await Is(Clash, "hold_mismatch", Save("OpM", N(), "Rejection", Mr() with { HoldTag = tag, DetectionSource = "hold" }));
            At("11:10:00");
            await Is(No, "forbidden", Call("Hod", "POST", $"issues/{hold}/resolve", new { cavity = "S1" })); await Is(Bad, null, Call("SupA", "POST", $"issues/{hold}/resolve", new { cavity = "S9" })); await Is(Clash, null, Call("SupA", "POST", $"issues/{hold}/resolve", new { cavity = "" }));
            await Is(Ok, null, Call("SupA", "POST", $"issues/{hold}/resolve", new { cavity = "S1" })); await Is(Ok, null, Call("SupA", "POST", $"issues/{hold}/resolve", new { cavity = "S1" }));
            var stamp = (await Call("OpM", "POST", "issues/confirmation", new { station = "MC-LINE", tag })).Body.GetProperty("resolved").GetString()!; var wheel = N();
            var held = Mr() with { HoldTag = tag, DetectionSource = "hold", DeviceCapturedAt = stamp, DetectedLocal = $"{day}T11:10" };
            await Is(Clash, "hold_mismatch", Save("OpM", N(), "Rejection", held with { DieId = f.Die2 })); await Is(Made, null, Save("OpM", wheel, "Rejection", held)); await Is(Clash, "hold_mismatch", Save("OpM", N(), "Rejection", held));
            await Is(Ok, null, Judge("SupA", wheel, Say(1, Decisions.Verify))); await Call("SupA", "GET", "issues"); await Is(Ok, null, Judge("Hod", wheel, Say(1, Decisions.Approve)));
            Assert.Equal(wheel, (await Call("SupA", "GET", "issues")).Body.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == hold).GetProperty("bookingId").GetGuid()); await Lists(); await Reports();

            // the shift: handover, close, a late entry, reopening, and a shift that was not worked
            object Shift(int shop, string shift = "S1") => new { shopId = shop, productionDate = d, shiftCode = shift, app = RegisterApp.Current };
            await Is(Bad, "reason_required", Call("SupA", "POST", "shifts/handover/confirm", new { shopId = f.Cnc, productionDate = d, shiftCode = "S1", attendanceId = Guid.Empty, reason = "" }));
            await Is(Ok, null, Call("SupA", "POST", "shifts/close", Shift(f.Cnc)));   // the maker's handover is open: ended, not closed
            await Is(Ok, null, Judge("SupB", mr4, Say(1, Decisions.Verify))); await Is(Ok, null, Judge("Hod", mr4, Say(1, Decisions.Approve)));
            foreach (var shop in new[] { f.Cnc, f.Gdc })
            {
                // the machines that did not run: a confirmed zero, checked and approved like every other count
                var seen = (await Call("SupA", "GET", $"shifts/handover?shopId={shop}&productionDate={day}&shiftCode=S1")).Body; var idle = new List<(Guid, int)>(); var by = shop == f.Gdc ? "OpG" : "OpM";
                foreach (var m in seen.GetProperty("machines").EnumerateArray().Where(x => x.GetProperty("produced").ValueKind == JsonValueKind.Null).Select(x => x.GetProperty("machineId").GetInt32()))
                { var zero = N(); idle.Add((zero, 1)); await Is(Made, null, Save(by, zero, "Production", Prod(m, 0) with { GrossMachining = shop == f.Cnc ? true : null, CastingCell = shop == f.Gdc ? "SYN-2" : null })); }
                await Is(Ok, null, Call("SupA", "POST", "decisions/group", Group(N(), Decisions.Verify, null, [.. idle]))); await Is(Ok, null, Call("Hod", "POST", "decisions/group", Group(N(), Decisions.Approve, null, [.. idle])));
                var open = seen.GetProperty("handovers")[0].GetProperty("attendanceId").GetGuid();
                await Is(Ok, null, Call("SupA", "POST", "shifts/handover/confirm", new { shopId = shop, productionDate = d, shiftCode = "S1", attendanceId = open, reason = "SYN tablet checked" })); await Is(Ok, null, Call("SupA", "POST", "shifts/close", Shift(shop)));
            }
            await Is(Clash, "shift_final", Call("OpM", "POST", "shift/start", new { stationCode = "MC-LINE", productionDate = d, shiftCode = "S1", machineIds = new[] { f.M1 }, app = RegisterApp.Current }));
            await Is(No, "reopen_needs_plant_qm", Call("SupA", "POST", "shifts/reopen", new { shopId = f.Cnc, productionDate = d, shiftCode = "S1", reason = "SYN" })); await Is(Bad, "reason_required", Call("Hod", "POST", "shifts/reopen", new { shopId = f.Cnc, productionDate = d, shiftCode = "S1", reason = "" }));
            await Is(Bad, "note_required", Call("SupA", "POST", "shifts/not-worked", new { shopId = f.Gdc, productionDate = d, shiftCode = "S2", note = "" })); await Is(Clash, "shift_has_entries", Call("SupA", "POST", "shifts/not-worked", new { shopId = f.Cnc, productionDate = d, shiftCode = "S1", note = "SYN" }));
            await Is(Bad, "shift_not_begun", Call("SupA", "POST", "shifts/close", Shift(f.Gdc, "S2")));
            foreach (var shop in new[] { f.Gdc, f.Cnc }) await Is(Ok, null, Call("SupA", "POST", "shifts/not-worked", new { shopId = shop, productionDate = d, shiftCode = "S2", note = "SYN no plan" }));
            await Is(Clash, "already_final", Call("SupA", "POST", "shifts/not-worked", new { shopId = f.Gdc, productionDate = d, shiftCode = "S2", note = "SYN" })); await Reports();
            await Is(Ok, null, Call("Hod", "POST", "shifts/reopen", new { shopId = f.Cnc, productionDate = d, shiftCode = "S1", reason = "SYN late entry" })); await Is(Clash, "not_closed", Call("Hod", "POST", "shifts/reopen", new { shopId = f.Cnc, productionDate = d, shiftCode = "S1", reason = "SYN" }));
            await Lists(); await Reports(); await Is(Bad, "period_invalid", Call("Hod", "GET", $"reports/period?from={d.AddDays(-200):yyyy-MM-dd}&to={day}")); await Is(Bad, "range_invalid", Call("Hod", "GET", $"review/rows?from={d.AddDays(-40):yyyy-MM-dd}&to={day}"));

            // the same lists and people for the practice register
            var list = new JsonObject { ["day"] = day, ["log"] = log, ["contexts"] = new JsonObject(), ["catalogues"] = new JsonObject() };
            foreach (var (who, c) in people)
            {
                list["contexts"]![who] = JsonNode.Parse((await Get(c, $"/api/register/context?date={day}")).Body.GetRawText());
                if (who.StartsWith("Op")) list["catalogues"]![who] = JsonNode.Parse((await Get(c, "/api/register/catalogue")).Body.GetRawText());
            }
            list["models"] = JsonNode.Parse((await Get(f.Pqm, "/api/register/models")).Body.GetRawText());
            await File.WriteAllTextAsync(file, list.ToJsonString());
            if (Environment.GetEnvironmentVariable("R128_PRACTICE_LOG") is { Length: > 0 } copy) File.Copy(file, copy, true);
            var root = new DirectoryInfo(AppContext.BaseDirectory); while (!File.Exists(Path.Combine(root!.FullName, "tools/register/practice/r128_compare.cjs"))) root = root.Parent;
            using var node = Process.Start(new ProcessStartInfo("node", [Path.Combine(root.FullName, "tools/register/practice/r128_compare.cjs"), file]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var said = node.StandardOutput.ReadToEndAsync(); var faults = node.StandardError.ReadToEndAsync(); await node.WaitForExitAsync();
            Assert.True(node.ExitCode == 0, await said + await faults);
            Assert.True(log.Count >= 300 && (await said).Contains($"PASS {log.Count} answers"), await said);
        }
        finally { if (Environment.GetEnvironmentVariable("R128_PRACTICE_LOG") is { Length: > 0 } keep) File.WriteAllText(keep + ".log", log.ToJsonString()); File.Delete(file); File.Delete(matrix); }
    }
}
