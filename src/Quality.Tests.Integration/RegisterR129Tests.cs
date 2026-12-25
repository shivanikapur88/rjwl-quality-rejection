using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R129: corrections from the deep check of R128 that need the server.</summary>
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R129_a_machine_without_a_count_is_named_by_its_code_and_shop()
    {
        var d = new DateOnly(2037, 4, 6); await using var f = await FloorAsync(d, "R129M", 2, false);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start");
        await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", null, f.Model, f.Die1));
        using var scope = f.App.Services.CreateScope();
        var code = (await scope.ServiceProvider.GetRequiredService<Quality.Core.Abstractions.IMasterData>().GetMachinesAsync(null, null, null)).Single(m => m.Id == f.M1).MachineCode;
        foreach (var path in new[] { $"period?from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}", $"morning?date={d:yyyy-MM-dd}" })
        {
            var r = await Get(f.Pqm, "/api/register/reports/" + path); Assert.Equal(HttpStatusCode.OK, r.Status);
            var left = r.Body.GetProperty("rates").EnumerateArray().SelectMany(x => x.GetProperty("exclusions").EnumerateArray()).Select(x => x.GetString()!).Where(x => x.Contains(" rejects without")).Distinct().ToList();
            Assert.Equal((path, $"{d:d MMM} A CNC machine {code}: 1 rejects without a production count, left out"), (path, Assert.Single(left)));
        }
    }

    /// <summary>A reader without the Machine Shop, or without the GDC shop, is told so: the screens then make no claim about counts they cannot read.</summary>
    [Fact]
    public async Task R129_the_reports_name_the_shops_the_reader_has()
    {
        var d = new DateOnly(2037, 4, 9); await using var f = await FloorAsync(d, "R129S", 2, false);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start");
        await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", null, f.Model, f.Die1));
        async Task Reads(bool casting, bool machining)
        {
            foreach (var path in new[] { $"period?from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}", $"morning?date={d:yyyy-MM-dd}" })
            {
                var r = await Get(f.SupA, "/api/register/reports/" + path); Assert.Equal((path, HttpStatusCode.OK), (path, r.Status));
                Assert.Equal((path, casting, machining), (path, r.Body.GetProperty("castingInScope").GetBoolean(), r.Body.GetProperty("machiningInScope").GetBoolean()));
            }
        }
        async Task Without(int shop, Func<Task> body)
        {
            await SqlFixture.Scalar<int>(F.MasterCs, $"DELETE qa.UserShops WHERE UserId = {f.SupAId} AND ShopId = {shop}; SELECT 1");
            try { await body(); }
            finally { await SqlFixture.Scalar<int>(F.MasterCs, $"IF NOT EXISTS (SELECT 1 FROM qa.UserShops WHERE UserId = {f.SupAId} AND ShopId = {shop}) INSERT qa.UserShops (UserId, ShopId) VALUES ({f.SupAId}, {shop}); SELECT 1"); }
        }
        await Reads(true, true);
        await Without(f.Cnc, () => Reads(true, false));
        await Without(f.Gdc, () => Reads(false, true));
    }

    /// <summary>Today's behaviour, not a plant decision (decisions 7 and 9 are open): a HOLD confirmed more than 24 hours after it was opened is
    /// neither booked nor released, and it stays in the list. One second inside the limit it is booked.</summary>
    [Fact]
    public async Task R129_a_hold_past_the_limit_is_neither_booked_nor_released()
    {
        var d = new DateOnly(2036, 9, 21); await using var f = await FloorAsync(d, "R129H", 2, true, Trial100()); const string path = "/api/register/issues";
        async Task<Res> Book(string tag, TimeSpan after)
        {
            var made = DateTimeOffset.Parse($"{d:yyyy-MM-dd}T03:40:00Z"); var next = d.AddDays(1); f.Clock.Now = made; await Start(f.OpM, "MC-LINE", d, "A", f.M1); var id = Guid.NewGuid();
            Is(HttpStatusCode.OK, null, await Post(f.OpM, path, new { id, station = "MC-LINE", date = d, shift = "A", issue = 8, modelId = f.Model, @ref = tag }), "open");
            f.Clock.Now = made + after; await Start(f.OpM, "MC-LINE", next, "A", f.M1);
            Is(HttpStatusCode.OK, null, await Post(f.SupA, $"{path}/{id}/resolve", new { cavity = "S1" }), "confirm");
            Assert.Equal(HttpStatusCode.Forbidden, (await Post(f.SupA, $"{path}/{id}/finish", new { released = true })).Status);
            var stamp = (await Post(f.OpM, path + "/confirmation", new { station = "MC-LINE", tag })).Body.GetProperty("resolved").GetString();
            var r = await Submit(f.OpM, "MC-LINE", next, "A", "Rejection", Rej(f.M1, "MR", "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with
            { CastingDate = d, CastingShift = "A", DetectedLocal = (f.Clock.Now + TimeSpan.FromMinutes(330)).ToString("yyyy-MM-dd'T'HH:mm"), DetectionShift = "A", DetectionSource = "hold", DeviceCapturedAt = stamp, HoldTag = tag });
            var open = (await Get(f.SupA, path)).Body.GetRawText(); Assert.Contains(tag, open);
            return r;
        }
        Is(HttpStatusCode.Conflict, "hold_mismatch", await Book("SYN-LATE", TimeSpan.FromSeconds(86401)), "past the limit");
        var inside = await Book("SYN-TIME", TimeSpan.FromSeconds(86399)); Assert.True(inside.Status == HttpStatusCode.Created, inside.ToString());
    }

    /// <summary>One wheel booked twice: one of the two always stays. The entry that is kept must be a booking that counts or still waits.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R129_one_of_two_copies_always_stays(bool snapshot) => WithSnapshotAsync(snapshot, t => t.CopyOfCancelledAsync());

    private async Task CopyOfCancelledAsync()
    {
        var d = new DateOnly(2037, 4, 7); await using var f = await FloorAsync(d, "R129C", 2, false);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start");
        var p = Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", null, f.Model, f.Die1);
        void Tick() => f.Clock.Now = f.Clock.Now.AddMinutes(1);
        async Task<(Guid Kept, Guid Copy, Guid Cancel)> TwiceAsync()
        {
            Tick(); var kept = await Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, p); var copy = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p);
            Tick(); var cancel = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rejection, p, kept, true); Tick(); return (kept, copy, cancel);
        }
        Task<Res> Void(Guid id, Guid of) => Decide(f.SupA, id, 1, Decisions.Void, "booked twice", of);
        Task<Res> Approve(Guid id) => Decide(f.Pqm, id, 1, Decisions.Approve);

        // the approved booking is cancelled first: the waiting one stays
        var (kept, copy, cancel) = await TwiceAsync();
        Is(HttpStatusCode.BadRequest, "duplicate_link_invalid", await Void(copy, cancel), "a copy of a request to cancel");
        Is(HttpStatusCode.OK, null, await Approve(cancel), "cancellation");
        Is(HttpStatusCode.BadRequest, "duplicate_link_invalid", await Void(copy, kept), "a copy of a cancelled booking");
        Is(HttpStatusCode.BadRequest, "duplicate_link_invalid", await Void(copy, cancel), "a copy of the cancellation");
        Assert.Equal("Submitted", (await StoredAsync(f, copy)).Status);
        // restored on purpose, it counts again and the copy can go
        Tick(); var back = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rejection, p, kept); Tick(); Is(HttpStatusCode.OK, null, await Approve(back), "restored");
        Is(HttpStatusCode.OK, null, await Void(copy, kept), "a copy of the restored booking");

        // at one moment, in both orders
        (kept, copy, cancel) = await TwiceAsync();
        var (first, second, _) = await AtTheWrite(f, () => Approve(cancel), () => Void(copy, kept));
        Is(HttpStatusCode.OK, null, first, "cancelled first"); Is(HttpStatusCode.BadRequest, "duplicate_link_invalid", second, "removed second"); Assert.Equal("Submitted", (await StoredAsync(f, copy)).Status);
        (kept, copy, cancel) = await TwiceAsync();
        (first, second, _) = await AtTheWrite(f, () => Void(copy, kept), () => Approve(cancel));
        Is(HttpStatusCode.OK, null, first, "removed first"); Is(HttpStatusCode.Conflict, "approval_copy_removed", second, "cancelled second");
        Is(HttpStatusCode.Conflict, "approval_copy_removed", await Approve(cancel), "cancelled later");
        // a cancellation requested after the copy was removed is a decision of its own
        Tick(); var again = await Change(f.SupA, "MC-LINE", d, RegisterKinds.Rejection, p, kept, true); Tick(); Is(HttpStatusCode.OK, null, await Approve(again), "requested again");

        // a booking sent back for correction still waits: it can be the one that is kept
        Tick(); Guid sent = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p), other = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p);
        Is(HttpStatusCode.OK, null, await DecideWhy(f.SupB, sent, 1, Decisions.Return, ReturnReasons.Other, "check"), "sent back"); Is(HttpStatusCode.OK, null, await Void(other, sent), "a copy of the one sent back");
    }

    /// <summary>A request does not undo what was approved after it was made: not a newer change, and not a booking restored on purpose.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R129_an_older_request_does_not_undo_a_newer_approval(bool snapshot) => WithSnapshotAsync(snapshot, t => t.OlderRequestAsync());

    private async Task OlderRequestAsync()
    {
        var d = new DateOnly(2037, 4, 8); await using var f = await FloorAsync(d, "R129O", 2, false);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var tester = await MakerAsync(f, d, "LEAK"); var wheel = 0;
        var kinds = new (string Kind, string Station, HttpClient Maker, Func<int, RegisterPayload> P)[]
        {
            (RegisterKinds.Rejection, "MC-LINE", f.OpM, n => Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", "n" + n, f.Model, f.Die1)),
            (RegisterKinds.Production, "MC-LINE", f.OpM, n => Prod(f.M1, 40 + n, f.Model, f.Die1)),
            (RegisterKinds.Rework, "MC-LINE", f.OpM, n => R76Fault(f.Model, 1) with { Remarks = "n" + n }),
            (RegisterKinds.LeakTest, "LEAK", tester, n => new() { MachineId = f.M1, WheelId = $"SYN-R129-{++wheel}", CastingDate = d.AddDays(-1), LeakResult = "Pass" }),
        };
        void Tick() => f.Clock.Now = f.Clock.Now.AddMinutes(1);
        async Task<DateTime?> PostedAtAsync(Guid root)
        {
            using var scope = f.App.Services.CreateScope();
            return (await scope.ServiceProvider.GetRequiredService<RegisterService>().PeriodFactsAsync(null, d, d)).Booked.SingleOrDefault(x => x.SubmissionId == root)?.PostedAt;
        }
        Task<Res> Approve(Guid id) => Decide(f.Pqm, id, 1, Decisions.Approve);
        foreach (var (kind, station, maker, p) in kinds)
        {
            async Task<Guid> Ask(HttpClient who, Guid root, int n, bool cancel = false) { Tick(); var id = await Change(who, station, d, kind, p(n), root, cancel); Tick(); return id; }
            Tick(); var root = await Posted(f, maker, station, d, kind, p(1));
            // of two changes, the one made last stays, whichever is approved first
            var older = await Ask(f.SupA, root, 2); var newer = await Ask(f.SupB, root, 3);
            var (first, second, _) = await AtTheWrite(f, () => Approve(newer), () => Approve(older));
            Is(HttpStatusCode.OK, null, first, kind + ": newer change"); Is(HttpStatusCode.Conflict, "approval_newer_change", second, kind + ": older change");
            Is(HttpStatusCode.Conflict, "correction_overtaken", await Post(f.SupA, $"/api/register/submissions/{older}/versions", new CorrectRequest(1, p(4), "typo")), kind + ": older change corrected");
            older = await Ask(f.SupA, root, 5); newer = await Ask(f.SupB, root, 6);
            Is(HttpStatusCode.OK, null, await Approve(older), kind + ": in order, first"); Tick(); Is(HttpStatusCode.OK, null, await Approve(newer), kind + ": in order, second");

            // of two cancellations one is approved, the booking is restored on purpose, then the other is approved
            var left = await Ask(f.SupA, root, 6, true); var cancel = await Ask(f.SupB, root, 6, true); var spare = await Ask(f.SupA, root, 6, true);
            Is(HttpStatusCode.OK, null, await Approve(cancel), kind + ": cancelled"); Tick(); Is(HttpStatusCode.OK, null, await Approve(spare), kind + ": cancelled twice changes nothing"); Assert.Null(await PostedAtAsync(root));
            var back = await Ask(f.SupB, root, 7); Is(HttpStatusCode.OK, null, await Approve(back), kind + ": restored"); var at = await PostedAtAsync(root); Assert.NotNull(at); Tick();
            Is(HttpStatusCode.Conflict, "approval_restored_since", await Approve(left), kind + ": the cancellation left over"); Assert.Equal(at, await PostedAtAsync(root));
            // one requested now is a decision of its own
            var now = await Ask(f.SupA, root, 7, true); Is(HttpStatusCode.OK, null, await Approve(now), kind + ": cancelled again on purpose"); Assert.Null(await PostedAtAsync(root));
        }
    }

    /// <summary>With the detection time taken from the tablet, as at the plant: a rejection cancelled by mistake can be restored hours later, and a request
    /// that was sent back and leaves nothing to do does not keep its shift open.</summary>
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R129_a_cancelled_rejection_is_restored_and_a_settled_request_keeps_no_shift_open(bool snapshot) => WithSnapshotAsync(snapshot, t => t.RestoredAsync());

    private async Task RestoredAsync()
    {
        var d = new DateOnly(2037, 4, 10); await using var f = await FloorAsync(d, "R129R", 2, true, new Dictionary<string, string?> { ["Register:HistoricalFixture"] = "false" });
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start");
        var at = f.Clock.Now.UtcDateTime; const string kind = RegisterKinds.Rejection, line = "MC-LINE";
        var p = Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", null, f.Model, f.Die1) with { CastingDate = d.AddDays(-1), DetectedLocal = at.AddMinutes(330).ToString("yyyy-MM-dd'T'HH:mm"),
            DetectionShift = "A", DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(at) };
        async Task<(int Returned, bool Named, int Morning)> OpenAsync()
        {
            var h = await Get(f.Pqm, $"/api/register/shifts/handover?shopId={f.Cnc}&productionDate={d:yyyy-MM-dd}&shiftCode=A"); var m = await Get(f.Pqm, $"/api/register/reports/morning?date={d:yyyy-MM-dd}");
            return (h.Body.GetProperty("returned").GetInt32(), h.Body.GetProperty("exceptions").EnumerateArray().Any(x => x.GetString()!.Contains("returned for correction")), m.Body.GetProperty("returned").GetInt32());
        }
        async Task<string?> CountedAsync(Guid root)
        {
            using var scope = f.App.Services.CreateScope();
            return (await scope.ServiceProvider.GetRequiredService<RegisterService>().PeriodFactsAsync(null, d, d)).Booked.SingleOrDefault(x => x.SubmissionId == root)?.Payload.Remarks;
        }
        void Later() => f.Clock.Now = f.Clock.Now.AddHours(1);
        Task<Res> Approve(Guid id) => Decide(f.Pqm, id, 1, Decisions.Approve); Task<Res> Back(Guid id) => Decide(f.Pqm, id, 1, Decisions.Return, "sent back");
        Task<Res> Again(Guid id, RegisterPayload x) => Post(f.SupA, $"/api/register/submissions/{id}/versions", new CorrectRequest(1, x, "again"));
        var root = await Posted(f, f.OpM, line, d, kind, p);

        // a change that was sent back and can still be corrected is open work
        Later(); var first = await Change(f.SupA, line, d, kind, p with { Remarks = "first" }, root); Is(HttpStatusCode.OK, null, await Back(first), "sent back"); Assert.Equal((1, true, 1), await OpenAsync());
        // the booking is cancelled: the change can be neither corrected nor approved, so it is not
        Later(); var cancel = await Change(f.SupB, line, d, kind, p, root, true); Is(HttpStatusCode.OK, null, await Approve(cancel), "cancelled");
        Is(HttpStatusCode.Conflict, "correction_reversed_since", await Again(first, p with { Remarks = "second" }), "corrected after the cancellation"); Assert.Equal((0, false, 0), await OpenAsync()); Assert.Null(await CountedAsync(root));

        // restored hours after the wheel was found; the detection stays the one that was recorded
        Later(); Is(HttpStatusCode.BadRequest, "detection_locked", await Submit(f.SupB, line, d, "A", kind, p with { DeviceCapturedAt = ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime) }, amends: root, reason: "restored"), "another detection time");
        var back = await Change(f.SupB, line, d, kind, p with { Remarks = "restored" }, root); Is(HttpStatusCode.OK, null, await Approve(back), "restored"); Assert.Equal("restored", await CountedAsync(root));

        // a cancellation that was sent back is declined: the booking counts on and there is nothing to correct in it
        Later(); var declined = await Change(f.SupA, line, d, kind, p, root, true); Is(HttpStatusCode.OK, null, await Back(declined), "declined"); Assert.Equal((0, false, 0), await OpenAsync()); Assert.Equal("restored", await CountedAsync(root));
        // a change overtaken by a newer one
        Later(); var older = await Change(f.SupA, line, d, kind, p with { Remarks = "older" }, root); Later(); var newer = await Change(f.SupB, line, d, kind, p with { Remarks = "newer" }, root);
        Is(HttpStatusCode.OK, null, await Back(older), "older sent back"); Assert.Equal((1, true, 1), await OpenAsync()); Is(HttpStatusCode.OK, null, await Approve(newer), "newer"); Assert.Equal((0, false, 0), await OpenAsync()); Assert.Equal("newer", await CountedAsync(root));
    }

    /// <summary>A leak test is a copy only of another test of the same wheel: removed as a copy of any other, a FAIL opened its own retest.</summary>
    [Fact]
    public async Task R129_a_leak_test_is_a_copy_only_of_a_test_of_the_same_wheel()
    {
        var d = new DateOnly(2037, 4, 11); await using var f = await FloorAsync(d, "R129L", 2, false); var tester = await MakerAsync(f, d, "LEAK");
        RegisterPayload Test(string wheel, string result) => new() { MachineId = f.M1, WheelId = wheel, CastingDate = d.AddDays(-1), LeakResult = result };
        Guid fail = await Punch(tester, "LEAK", d, "A", RegisterKinds.LeakTest, Test("SYN-W1", "Fail")), other = await Punch(tester, "LEAK", d, "A", RegisterKinds.LeakTest, Test("SYN-W2", "Pass"));
        Is(HttpStatusCode.BadRequest, "duplicate_link_invalid", await Decide(f.SupA, fail, 1, Decisions.Void, "copy", other), "another wheel"); Assert.Equal("Submitted", (await StoredAsync(f, fail)).Status);
    }
}
