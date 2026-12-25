using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R126 (Astra R125 M1): approving a change, or recording a rework result, while other people work. Every case is forced, not left to
/// timing: the decision has made its checks and is about to be written when the other person acts. Each runs with
/// READ_COMMITTED_SNAPSHOT on and off, because SQL Server's own default is off. Synthetic entries only.
/// </summary>
public sealed partial class RegisterTests
{
    private static async Task WithSnapshotAsync(bool on, Func<RegisterTests, Task> work)
    {
        await using var own = new SqlFixture { Rcsi = on }; await own.InitializeAsync();
        Assert.Equal(on, await SqlFixture.Scalar<bool>(own.MasterCs, "SELECT is_read_committed_snapshot_on FROM sys.databases WHERE database_id = DB_ID()"));
        await work(new RegisterTests(own));
    }

    /// <summary>The second person acts at the moment the decision is about to be written. Waited (R128): SQL Server showed him waiting for a
    /// lock of the open decision; before, he had no answer after 1.2 seconds, which a busy machine also shows.</summary>
    private async Task<(Res Decision, Res Other, bool Waited)> AtTheWrite(Floor f, Func<Task<Res>> decide, Func<Task<Res>> other)
    {
        var x = await AtTheWriteSeen(f, decide, other); return (x.Decision, x.Other, x.Lock is not null);
    }

    private static void Is(HttpStatusCode status, string? code, Res r, string what) =>
        Assert.True(r.Status == status && (code is null || r.Code == code), $"{what}: expected {(int)status} {code}, got {r}");

    private async Task<HttpClient> MakerAsync(Floor f, DateOnly d, string station)
    {
        var u = await F.CreateUserAsync("QualityInspector", "CNC"); Assert.Equal(HttpStatusCode.NoContent, (await f.Admin.PutAsJsonAsync($"/api/register/admin/users/{u.Id}/stations", new[] { station })).StatusCode);
        var c = ClientFor(f.App, await F.LoginAsync(u.Username, u.Password)); Is(HttpStatusCode.OK, null, station == "LEAK" ? await Start(c, station, d, "A") : await Start(c, station, d, "A", f.M1), "start"); return c;
    }

    private async Task<Guid> Posted(Floor f, HttpClient maker, string station, DateOnly d, string kind, RegisterPayload p)
    {
        var id = await Punch(maker, station, d, "A", kind, p);
        Is(HttpStatusCode.OK, null, await Decide(f.SupA, id, 1, Decisions.Verify), "verify"); Is(HttpStatusCode.OK, null, await Decide(f.Pqm, id, 1, Decisions.Approve), "approve");
        return id;
    }

    private static async Task<Guid> Change(HttpClient who, string station, DateOnly d, string kind, RegisterPayload p, Guid of, bool reversal = false)
    {
        var r = await Submit(who, station, d, "A", kind, reversal ? new RegisterPayload() : p, amends: of, reversal: reversal, reason: "synthetic change"); Is(HttpStatusCode.Created, null, r, "change");
        return r.Id;
    }

    private static Task<Res> Result(HttpClient who, Guid booking, string word, Guid? shown) => Post(who, $"/api/register/submissions/{booking}/decision",
        new DecideRequest(1, word, "synthetic", null, EffectiveId: shown, EffectiveVersion: shown is null ? null : 1));

    private Task<int> Count(string sql, Guid id) => SqlFixture.Scalar<int>(F.MasterCs, sql, ("@id", id));

    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R126_M1_a_decision_never_stops_somebody_else_from_saving(bool snapshot) => WithSnapshotAsync(snapshot, t => t.NobodyWaitsAsync());

    private async Task NobodyWaitsAsync()
    {
        var d = new DateOnly(2036, 11, 3); await using var f = await FloorAsync(d, "R126A", 2, true);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var tester = await MakerAsync(f, d, "LEAK");
        RegisterPayload rework = R76Fault(f.Model, 1), reject = Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1);
        RegisterPayload Leak(string wheel) => new() { MachineId = f.M1, WheelId = wheel, CastingDate = d.AddDays(-1), LeakResult = "Fail" };
        var n = 0; List<double> beside = [], alone = [];
        async Task Beside(string what, Func<Task<Res>> decide)
        {
            foreach (var (kind, save) in new (string, Func<Task<Res>>)[] {
                ("rework", () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rework, rework)), ("a reject", () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, reject)),
                ("a leak test", () => Submit(tester, "LEAK", d, "A", RegisterKinds.LeakTest, Leak($"SYN-R126-{n++}"))) })
            {
                // R128: the decision's transaction is open and holds the booking's lock; the save has its answer before the decision goes on
                var x = await AtTheWriteSeen(f, decide, save);
                Is(HttpStatusCode.OK, null, x.Decision, $"{what} beside {kind}"); Is(HttpStatusCode.Created, null, x.Other, $"{kind} beside {what}");
                Assert.True(x.Open == 1 && x.Holds.Contains("qr-register-chain"), $"{what}: {x.Open} open transactions, holding {x.Holds}"); Assert.True(x.Lock is null, $"{kind} waited for {what}: {x.Lock}");
                var clock = System.Diagnostics.Stopwatch.StartNew(); Is(HttpStatusCode.Created, null, await save(), $"{kind} alone"); alone.Add(clock.Elapsed.TotalMilliseconds); beside.Add(x.Took.TotalMilliseconds);
            }
        }
        // each call decides a change (or a booking) of its own
        async Task Approve(string what, string station, string kind, Func<RegisterPayload> booked, Func<RegisterPayload> changed, bool reversal = false)
        {
            var ready = new Queue<Guid>(); for (var i = 0; i < 3; i++) ready.Enqueue(await Change(f.SupB, station, d, kind, changed(), await Posted(f, station == "LEAK" ? tester : f.OpM, station, d, kind, booked()), reversal));
            await Beside(what, () => Decide(f.Pqm, ready.Dequeue(), 1, Decisions.Approve));
        }
        await Approve("approving changed rework", "MC-LINE", RegisterKinds.Rework, () => rework, () => rework with { Remarks = "checked" });
        await Approve("approving reversed rework", "MC-LINE", RegisterKinds.Rework, () => rework, () => rework, true);
        await Approve("approving a changed reject", "MC-LINE", RegisterKinds.Rejection, () => reject, () => reject with { Remarks = "checked" });
        await Approve("approving a changed wheel", "LEAK", RegisterKinds.LeakTest, () => Leak($"SYN-R126-{n++}"), () => Leak($"SYN-R126-{n++}"));
        foreach (var word in new[] { Decisions.ReworkPass, Decisions.ReworkFail })
        {
            var ready = new Queue<Guid>(); for (var i = 0; i < 3; i++) ready.Enqueue(await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rework, rework));
            await Beside(word, () => Result(f.SupA, ready.Dequeue(), word, null));
        }
        SavesKeepTheirPace(beside, alone);
        // the reviewer's own case: four makers keep saving while the HOD approves changes. Nobody is told to try again.
        var makers = new List<HttpClient> { f.OpM };
        while (makers.Count < 4) makers.Add(await MakerAsync(f, d, "MC-LINE"));
        var changes = new List<Guid>(); for (var i = 0; i < 12; i++) changes.Add(await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rework, rework with { Remarks = "checked" }, await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rework, rework)));
        var done = false; var saves = makers.Select(async m => { var k = 0; for (; !Volatile.Read(ref done); k++) Is(HttpStatusCode.Created, null, await Submit(m, "MC-LINE", d, "A", RegisterKinds.Rework, rework), "save beside approvals"); return k; }).ToArray();
        try { foreach (var id in changes) Is(HttpStatusCode.OK, null, await Decide(f.Pqm, id, 1, Decisions.Approve), "approval beside four makers"); }
        finally { Volatile.Write(ref done, true); }
        Assert.True((await Task.WhenAll(saves)).Sum() >= 4, "the makers did not save");
    }

    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R126_M1_every_rule_the_wider_lock_protected_still_holds(bool snapshot) => WithSnapshotAsync(snapshot, t => t.RulesHoldAsync());

    private async Task RulesHoldAsync()
    {
        const string approvals = "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision = N'Approve'", bound = "SELECT COUNT(*) FROM qa.RegisterDecisions WHERE EffectiveSubmissionId = @id";
        var d = new DateOnly(2036, 11, 4); await using var f = await FloorAsync(d, "R126B", 2, true);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var tester = await MakerAsync(f, d, "LEAK");
        var two = await F.CreateUserAsync("PlantQualityManager", "GDC", "CNC"); var hod2 = ClientFor(f.App, await F.LoginAsync(two.Username, two.Password));
        RegisterPayload Leak(string wheel, string result) => new() { MachineId = f.M1, WheelId = wheel, CastingDate = d.AddDays(-1), LeakResult = result };
        Task<Res> Test(string wheel, string result) => Submit(tester, "LEAK", d, "A", RegisterKinds.LeakTest, Leak(wheel, result));
        Func<Task<Res>> Approve(Guid id, HttpClient? who = null) => () => Decide(who ?? f.Pqm, id, 1, Decisions.Approve);
        var rework = R76Fault(f.Model, 1);

        // 1. No retest after a FAIL. The FAIL is moved to wheel B; a new test of B is refused, before and after the approval.
        var moved = await Change(f.SupA, "LEAK", d, RegisterKinds.LeakTest, Leak("SYN-126-1B", "Fail"), await Posted(f, tester, "LEAK", d, RegisterKinds.LeakTest, Leak("SYN-126-1A", "Fail")));
        var (a, b, waited) = await AtTheWrite(f, Approve(moved), () => Test("SYN-126-1B", "Pass"));
        Is(HttpStatusCode.OK, null, a, "1 approval"); Is(HttpStatusCode.BadRequest, "leak_retest", b, "1 retest"); Is(HttpStatusCode.BadRequest, "leak_retest", await Test("SYN-126-1B", "Pass"), "1 retest afterwards");
        // ... and the other way round: B fails first, then a PASS cannot be moved onto it.
        var late = await Change(f.SupA, "LEAK", d, RegisterKinds.LeakTest, Leak("SYN-126-1D", "Pass"), await Posted(f, tester, "LEAK", d, RegisterKinds.LeakTest, Leak("SYN-126-1C", "Fail")));
        Is(HttpStatusCode.Created, null, await Test("SYN-126-1D", "Fail"), "1 first"); Is(HttpStatusCode.BadRequest, "leak_retest", await Approve(late)(), "1 moved onto a failed wheel");
        // ... and a FAIL of the wheel a PASS is being moved to waits until the approval is stored.
        var pass = await Change(f.SupA, "LEAK", d, RegisterKinds.LeakTest, Leak("SYN-126-1F", "Pass"), await Posted(f, tester, "LEAK", d, RegisterKinds.LeakTest, Leak("SYN-126-1E", "Pass")));
        (a, b, waited) = await AtTheWrite(f, Approve(pass), () => Test("SYN-126-1F", "Fail"));
        Is(HttpStatusCode.OK, null, a, "1 approval of a PASS"); Is(HttpStatusCode.Created, null, b, "1 FAIL afterwards"); Assert.True(waited, "1: the test of the same wheel did not wait");

        // 2. Old and new wheel numbers. Until the change is written the old wheel is the failed one, afterwards the new one is.
        var swap = await Change(f.SupA, "LEAK", d, RegisterKinds.LeakTest, Leak("SYN-126-2B", "Fail"), await Posted(f, tester, "LEAK", d, RegisterKinds.LeakTest, Leak("SYN-126-2A", "Fail")));
        (a, b, _) = await AtTheWrite(f, Approve(swap), () => Test("SYN-126-2A", "Pass"));
        Is(HttpStatusCode.OK, null, a, "2 approval"); Is(HttpStatusCode.BadRequest, "leak_retest", b, "2 old wheel before");
        Is(HttpStatusCode.Created, null, await Test("SYN-126-2A", "Pass"), "2 old wheel after"); Is(HttpStatusCode.BadRequest, "leak_retest", await Test("SYN-126-2B", "Pass"), "2 new wheel after");

        // 3. Against the latest booking. A second change waits for the first and is judged on what is in force then: its own FAIL stays on
        // wheel B, so it may keep B; and a reject whose cavity the first change established cannot lose it again.
        var chain = await Posted(f, tester, "LEAK", d, RegisterKinds.LeakTest, Leak("SYN-126-3A", "Fail"));
        var c1 = await Change(f.SupA, "LEAK", d, RegisterKinds.LeakTest, Leak("SYN-126-3B", "Fail"), chain); var c2 = await Change(f.SupB, "LEAK", d, RegisterKinds.LeakTest, Leak("SYN-126-3C", "Fail"), chain);
        (a, b, waited) = await AtTheWrite(f, Approve(c1), Approve(c2, hod2));
        Is(HttpStatusCode.OK, null, a, "3 first change"); Is(HttpStatusCode.OK, null, b, "3 second change"); Assert.True(waited, "3: the second change did not wait for the first");
        Is(HttpStatusCode.Created, null, await Test("SYN-126-3B", "Pass"), "3 wheel between"); Is(HttpStatusCode.BadRequest, "leak_retest", await Test("SYN-126-3C", "Pass"), "3 wheel in force");

        // 4. A reversal in between. The result waits for the reversal and is then refused; no result is kept for a removed booking.
        var gone = await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rework, rework); var undo = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rework, rework, gone, true);
        (a, b, waited) = await AtTheWrite(f, Approve(undo), () => Result(f.SupA, gone, Decisions.ReworkPass, null));
        Is(HttpStatusCode.OK, null, a, "4 reversal"); Assert.True(b.Status == HttpStatusCode.Conflict && b.Code is "outcome_closed" or "outcome_booking_changed", "4 result: " + b); Assert.True(waited, "4: the result did not wait");
        Assert.Equal(0, await Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision LIKE N'Rework%'", gone));

        // 7. Two HODs approve one change: one approval is kept.
        var once = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rework, rework with { Remarks = "checked" }, await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rework, rework));
        (a, b, waited) = await AtTheWrite(f, Approve(once), Approve(once, hod2));
        Is(HttpStatusCode.OK, null, a, "7 first"); Assert.True(b.Status == HttpStatusCode.Conflict && b.Code is "already_decided" or "decided_meanwhile", "7 second: " + b); Assert.True(waited); Assert.Equal(1, await Count(approvals, once));

        // 8. PASS or FAIL belongs to the booking that is in force when it is stored.
        var worked = await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rework, rework); var now = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rework, rework with { Remarks = "checked" }, worked);
        (a, b, waited) = await AtTheWrite(f, Approve(now), () => Result(f.SupA, worked, Decisions.ReworkPass, null));
        Is(HttpStatusCode.OK, null, a, "8 change"); Is(HttpStatusCode.Conflict, "outcome_booking_changed", b, "8 result for the earlier booking"); Assert.True(waited);
        Is(HttpStatusCode.OK, null, await Result(f.SupA, worked, Decisions.ReworkPass, now), "8 result for the booking in force"); Assert.Equal(1, await Count(bound, now));
        // ... and a change approved while a result is being stored waits for it.
        var first = await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rework, rework); var then = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rework, rework with { Remarks = "checked" }, first);
        (a, b, waited) = await AtTheWrite(f, () => Result(f.SupA, first, Decisions.ReworkFail, null), Approve(then));
        Is(HttpStatusCode.OK, null, a, "8 result first"); Is(HttpStatusCode.OK, null, b, "8 change afterwards"); Assert.True(waited); Assert.Equal((1, 0), (await Count(bound, first), await Count(bound, then)));

        await MonthEndAsync(); await HoldAsync();
    }

    // 5. The month becomes final while the approval waits for the booking's lock, or for the wheel's lock: it is refused and nothing is kept.
    private async Task MonthEndAsync()
    {
        var d = new DateOnly(2036, 8, 30); await using var f = await FloorAsync(d, "R126M", 2, true, extra: new Dictionary<string, string?> { ["Register:MonthEndLockDays"] = "0", ["Register:MonthEndHodDays"] = "2" });
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var tester = await MakerAsync(f, d, "LEAK");
        RegisterPayload Leak(string wheel) => new() { MachineId = f.M1, WheelId = wheel, CastingDate = d.AddDays(-1), LeakResult = "Fail" };
        var rework = R76Fault(f.Model, 1); var reject = Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1);
        var hook = f.App.Services.GetRequiredService<RegisterReadHook>(); DateTimeOffset open = f.Clock.Now, late = new(2036, 9, 3, 9, 0, 0, TimeSpan.Zero);
        foreach (var (kind, station, booked, changed) in new[] { (RegisterKinds.Rework, "MC-LINE", rework, rework with { Remarks = "checked" }), (RegisterKinds.Rejection, "MC-LINE", reject, reject with { Remarks = "checked" }),
            (RegisterKinds.LeakTest, "LEAK", Leak("SYN-126-5A"), Leak("SYN-126-5B")), ("wheel", "LEAK", Leak("SYN-126-5C"), Leak("SYN-126-5D")) })
        {
            f.Clock.Now = open; var type = kind == "wheel" ? RegisterKinds.LeakTest : kind;
            var root = await Posted(f, station == "LEAK" ? tester : f.OpM, station, d, type, booked); var change = await Change(f.SupB, station, d, type, changed, root); Res r;
            if (kind == "wheel")
            {
                hook.BeforeWheelLock = () => { hook.BeforeWheelLock = null; f.Clock.Now = late; return Task.CompletedTask; };
                r = await Decide(f.Pqm, change, 1, Decisions.Approve);
            }
            else
            {
                await using var other = new SqlConnection(F.MasterCs); await other.OpenAsync(TestContext.Current.CancellationToken);
                await SqlFixture.Exec(other, $"BEGIN TRANSACTION; EXEC sys.sp_getapplock @Resource = N'{RegisterService.ChainKey(root)}', @LockMode = N'Exclusive', @LockOwner = N'Transaction';");
                var approval = Decide(f.Pqm, change, 1, Decisions.Approve);
                for (var i = 0; i < 100 && await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_type = N'APPLICATION' AND request_status = N'WAIT' AND resource_database_id = DB_ID()") == 0; i++) await Task.Delay(50, TestContext.Current.CancellationToken);
                Assert.False(approval.IsCompleted, $"5 {kind}: the approval did not wait"); f.Clock.Now = late;
                await SqlFixture.Exec(other, "COMMIT;"); r = await approval;
            }
            Is(HttpStatusCode.Forbidden, "month_final", r, $"5 {kind}"); Assert.Equal(0, await Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id", change));
        }
        f.Clock.Now = open;
    }

    // 6. HOLD closing and tag reuse while a change to the HOLD's reject is approved.
    private async Task HoldAsync()
    {
        var d = new DateOnly(2036, 10, 14); await using var f = await FloorAsync(d, "R126H", 2, true, Trial100()); f.Clock.Now = new DateTimeOffset(d.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); const string path = "/api/register/issues";
        async Task<(Guid Hold, RegisterPayload Reject)> Held(string tag)
        {
            var hold = Guid.NewGuid();
            Is(HttpStatusCode.OK, null, await Post(f.OpM, path, new { id = hold, station = "MC-LINE", date = d, shift = "A", issue = 8, modelId = f.Model, @ref = tag }), "hold");
            Is(HttpStatusCode.OK, null, await Post(f.SupA, $"{path}/{hold}/resolve", new { cavity = "S1" }), "confirm");
            var at = (await Post(f.OpM, path + "/confirmation", new { station = "MC-LINE", tag })).Body.GetProperty("resolved").GetString();
            return (hold, Rej(f.M1, "MR", "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with { CastingDate = d, CastingShift = "A", DetectedLocal = $"{d:yyyy-MM-dd}T11:30", DetectionShift = "A", DetectionSource = "hold", DeviceCapturedAt = at, HoldTag = tag });
        }
        Task<int> Booked(string tag) => SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions s JOIN qa.RegisterVersions v ON v.SubmissionId = s.SubmissionId AND v.VersionNo = 1 WHERE s.AmendsSubmissionId IS NULL AND JSON_VALUE(v.Payload, '$.holdTag') = @tag", ("@tag", tag));
        foreach (var reversal in new[] { false, true })
        {
            var tag = $"SYN-126-6{(reversal ? "R" : "A")}"; var (hold, p) = await Held(tag); var root = await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, p);
            Task<Res> Close(Guid effective) => Post(f.SupA, $"{path}/{hold}/finish", new { bookingId = root, effectiveId = effective, effectiveVersion = 1 });
            await SqlFixture.Scalar<int>(F.MasterCs, "UPDATE qa.RegisterIssue SET FinishedAt = NULL, FinishedBy = NULL, EffectiveId = NULL, EffectiveVersion = NULL, BookingId = NULL WHERE Id = @id; SELECT 1", ("@id", hold));   // left open for the Quality Manager
            var change = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rejection, p with { Remarks = "checked" }, root, reversal);
            // the Quality Manager closes the HOLD with the booking as it was shown before the change
            var (a, b, waited) = await AtTheWrite(f, () => Decide(f.Pqm, change, 1, Decisions.Approve), () => Close(root));
            Is(HttpStatusCode.OK, null, a, "6 approval"); Is(HttpStatusCode.Conflict, null, b, "6 closing with the earlier booking"); Assert.True(waited, "6: closing did not wait for the approval");
            // a second booking of the tag, during and after: never
            Is(HttpStatusCode.Conflict, "hold_mismatch", await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p), "6 second booking"); Assert.Equal(1, await Booked(tag));
            if (reversal) continue;
            Is(HttpStatusCode.OK, null, await Close(change), "6 closing with the booking in force");
            Assert.Equal(1, await Count("SELECT COUNT(*) FROM qa.RegisterIssue WHERE Id = @id AND FinishedAt IS NOT NULL AND EffectiveId <> BookingId", hold));
        }
        var (_, q) = await Held("SYN-126-6S"); var owner = await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, q); var remark = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rejection, q with { Remarks = "checked" }, owner);
        var (x, y, _) = await AtTheWrite(f, () => Decide(f.Pqm, remark, 1, Decisions.Approve), () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, q));
        Is(HttpStatusCode.OK, null, x, "6 approval beside a second booking"); Is(HttpStatusCode.Conflict, "hold_mismatch", y, "6 second booking at that moment"); Assert.Equal(1, await Booked("SYN-126-6S"));
    }

    /// <summary>With snapshot reading off a page waits for a change that is being written, and then shows it.
    /// The next page mentions it once more, because the page was numbered before the wait: never an entry missed, and the screen leaves out what it already shows.</summary>
    [Fact]
    public Task R126_Q1_without_snapshot_reading_a_page_waits_for_the_open_change_and_shows_it() => WithSnapshotAsync(false, t => t.PageWaitsAsync());

    private async Task PageWaitsAsync()
    {
        var d = new DateOnly(2034, 1, 3); await using var f = await FloorAsync(d, "R126Q", levels: 2);
        Is(HttpStatusCode.OK, null, await Start(f.OpG, "GDC-CAST", d, "A", f.G1), "start");
        var p = Rej(f.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: f.Model, die: f.Die1); var ids = new List<Guid>();
        for (var i = 0; i < 3; i++) { f.Clock.Now = f.Clock.Now.AddSeconds(1); ids.Add(await Punch(f.OpG, "GDC-CAST", d, "A", RegisterKinds.Rejection, p)); }
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(f.SupA, ids[0], 1, Decisions.Return, ReturnReasons.WrongQuantity)).Status);
        await using var open = new SqlConnection(F.MasterCs); await open.OpenAsync(TestContext.Current.CancellationToken);
        await SqlFixture.Exec(open, $"BEGIN TRANSACTION; UPDATE qa.RegisterSubmissions SET Status = N'Submitted' WHERE SubmissionId = '{ids[0]}';");
        var day = $"shopId={f.Gdc}&from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}"; var reading = Get(f.SupB, $"/api/register/review/summary?{day}");
        await Task.WhenAny(reading, Task.Delay(1500, TestContext.Current.CancellationToken)); Assert.False(reading.IsCompleted, "the page did not wait for the open change");
        await SqlFixture.Exec(open, "COMMIT;"); var first = (await reading).Body;
        var shown = first.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("entries").EnumerateArray()).Select(e => e.GetProperty("submissionId").GetGuid()).ToHashSet();
        Assert.Equal(ids.ToHashSet(), shown);
        var cursor = Cursor((await Get(f.SupB, $"/api/register/submissions/{ids[2]}")).Body);
        var next = (await Get(f.SupB, $"/api/register/review/summary?{day}&{cursor}&fromWatermark={first.GetProperty("watermark").GetString()}")).Body;
        Assert.Equal([ids[0]], next.GetProperty("behind").EnumerateArray().Select(e => e.GetProperty("submissionId").GetGuid()).ToList());
    }
}
