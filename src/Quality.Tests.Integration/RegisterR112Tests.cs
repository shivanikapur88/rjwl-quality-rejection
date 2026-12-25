using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;
namespace Quality.Tests.Integration;

/// <summary>R112: the plant's confirmed answers B6 (a HOLD closes when its rejection is approved) and D11 (an offline rejection
/// saved during its shift and delivered after the shift closed is booked against its detection day and shift).</summary>
public sealed partial class RegisterTests
{
    private async Task<(Guid Hold, string Tag, Guid Booking)> HoldBookingAsync(Floor f, DateOnly d, string tag)
    {
        f.Clock.Now = new DateTimeOffset(d.ToDateTime(new TimeOnly(3, 40)), TimeSpan.Zero);
        await Start(f.OpM, "MC-LINE", d, "A", f.M1);
        const string path = "/api/register/issues";
        var hold = new { id = Guid.NewGuid(), station = "MC-LINE", date = d, shift = "A", issue = 8, modelId = f.Model, @ref = tag };
        Assert.Equal(HttpStatusCode.OK, (await f.OpM.PostAsJsonAsync(path, hold)).StatusCode);
        f.Clock.Now = new DateTimeOffset(d.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero);   // 11:30 IST
        Assert.Equal(HttpStatusCode.OK, (await f.SupA.PostAsJsonAsync($"{path}/{hold.id}/resolve", new { cavity = "S1" })).StatusCode);
        var lookup = await Post(f.OpM, path + "/confirmation", new { station = hold.station, tag });
        Assert.Equal(HttpStatusCode.OK, lookup.Status);
        f.Clock.Now = f.Clock.Now.AddMinutes(20);
        var p = Rej(f.M1, "MR", "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with {
            CastingDate = d, CastingShift = "A", DetectedLocal = $"{d:yyyy-MM-dd}T11:30", DetectionShift = "A",
            DetectionSource = "hold", DeviceCapturedAt = lookup.Body.GetProperty("resolved").GetString(), HoldTag = tag };
        var booking = await Punch(f.OpM, hold.station, d, "A", RegisterKinds.Rejection, p);
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, booking, 1, Decisions.Verify)).Status);
        return (hold.id, tag, booking);
    }

    /// <summary>Two-level review of everything pending in the shop-shift, then a confirmed 0 (gross machining where required) for every
    /// other machine in service, also reviewed.</summary>
    // Decisions remove rows from this queue. Incrementing skip would lose the next page.
    private static async Task DrainAsync(Func<Task<(Guid Id,int Version)[]>> read,
        Func<Guid,int,Task> decide)
    {
        var seen=new HashSet<Guid>();
        while (true)
        {
            var page=await read();
            if (page.Length==0) return;
            foreach (var (id,version) in page)
            {
                Assert.True(seen.Add(id), $"Review queue did not advance for {id}.");
                await decide(id,version);
            }
        }
    }

    /// <summary>R123. Decide every booking with this status in the shop-shift, however many pages the queue holds.</summary>
    private static Task DecideAllAsync(HttpClient reviewer, int shopId, DateOnly d, string shift, string status, string decision,
        Func<JsonElement,bool>? keep = null)
    {
        var left = new HashSet<Guid>();   // bookings that this helper leaves for another reviewer
        async Task<(Guid,int)[]> Page()
        {
            var url = $"/api/register/submissions?shopId={shopId}&from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}&shift={shift}&status={status}";
            while (true)
            {
                var list = await Get(reviewer, url + $"&skip={left.Count}");
                Assert.True(list.Status == HttpStatusCode.OK, list.ToString());
                var rows = list.Body.EnumerateArray().Select(v => v.GetProperty("submission")).ToArray();
                var mine = rows.Where(s => keep?.Invoke(s) != false).Select(s => (s.GetProperty("submissionId").GetGuid(),
                    s.GetProperty("currentVersion").GetInt32())).ToArray();
                if (mine.Length > 0 || rows.Length == 0) return mine;
                foreach (var s in rows) Assert.True(left.Add(s.GetProperty("submissionId").GetGuid()), "The review list did not advance.");
            }
        }
        return DrainAsync(Page, async (id,version) =>
        {
            var r = await Decide(reviewer, id, version, decision);
            Assert.True(r.Status == HttpStatusCode.OK, r.ToString());
        });
    }

    [Theory]
    [InlineData(199)]
    [InlineData(200)]
    [InlineData(201)]
    [InlineData(500)]
    [InlineData(1000)]
    [InlineData(1001)]
    public async Task R122_drain_a_shrinking_review_queue(int count)
    {
        var original=Enumerable.Range(1,count).Select(v=>(Guid.NewGuid(),v)).ToArray();
        var queue=new Queue<(Guid,int)>(original);
        var seen=new List<(Guid,int)>();
        await DrainAsync(()=>Task.FromResult(queue.Take(200).ToArray()), (id,v)=>{
            Assert.Equal(queue.Dequeue(),(id,v));
            seen.Add((id,v));
            return Task.CompletedTask;
        });
        Assert.Empty(queue);
        Assert.Equal(original,seen);
    }

    private static async Task ReviewAndZeroAsync(Floor f, HttpClient op, string station, int shop, DateOnly d, string shift, bool gross)
    {
        async Task Review()
        {
            foreach (var (status, who, decision) in new[] { (SubmissionStatus.Submitted, f.SupA, Decisions.Verify), (SubmissionStatus.Verified, f.Pqm, Decisions.Approve) })
                await DecideAllAsync(who, shop, d, shift, status, decision);
        }
        await Review();
        var h = await Get(f.Pqm, $"/api/register/shifts/handover?shopId={shop}&productionDate={d:yyyy-MM-dd}&shiftCode={shift}");
        foreach (var m in h.Body.GetProperty("machines").EnumerateArray().Where(m => m.GetProperty("state").GetString() == MachineShiftState.CountMissing))
            await Punch(op, station, d, shift, RegisterKinds.Production, Prod(m.GetProperty("machineId").GetInt32(), 0) with { GrossMachining = gross ? true : null });
        await Review();
    }

    private static async Task<JsonElement> IssueAsync(HttpClient c, Guid id) =>
        (await Get(c, "/api/register/issues")).Body.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);

    [Fact]
    public async Task R112_approval_closes_the_matching_hold_and_a_later_manual_close_is_answered()
    {
        var d = new DateOnly(2036, 9, 17);
        await using var f = await FloorAsync(d, "R112H", 2, true, Trial100());
        var (hold, _, booking) = await HoldBookingAsync(f, d, "SYN-H112");
        Assert.Equal(JsonValueKind.Null, (await IssueAsync(f.SupA, hold)).GetProperty("finishedAt").ValueKind);
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.Pqm, booking, 1, Decisions.Approve)).Status);
        var closed = await IssueAsync(f.SupA, hold);
        Assert.NotEqual(JsonValueKind.Null, closed.GetProperty("finishedAt").ValueKind);
        Assert.Equal(f.PqmId, closed.GetProperty("finishedBy").GetInt32());
        Assert.Equal(booking, closed.GetProperty("bookingId").GetGuid());
        Assert.Equal(booking, closed.GetProperty("effectiveId").GetGuid());
        Assert.Equal(1, closed.GetProperty("effectiveVersion").GetInt32());
        Assert.False(closed.GetProperty("requiresReconciliation").GetBoolean());
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs,
            $"SELECT COUNT(*) FROM qa.AuditLog WHERE Action='REGISTER_HOLD_CLOSED_ON_APPROVAL' AND EntityId='{hold}'"));
        // A Quality Manager pressing Close HOLD for the same booking (a tablet that had not refreshed) is answered, not refused.
        var url = $"/api/register/issues/{hold}/finish";
        Assert.Equal(HttpStatusCode.OK, (await f.SupA.PostAsJsonAsync(url, new { bookingId = booking, effectiveId = booking, effectiveVersion = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await f.SupA.PostAsJsonAsync(url, new { bookingId = Guid.NewGuid(), effectiveId = booking, effectiveVersion = 1 })).StatusCode);
        // The tag is free again for the next HOLD.
        Assert.Equal(HttpStatusCode.OK, (await f.OpM.PostAsJsonAsync("/api/register/issues",
            new { id = Guid.NewGuid(), station = "MC-LINE", date = d, shift = "A", issue = 8, modelId = f.Model, @ref = "SYN-H112" })).StatusCode);
    }

    // R112 (review M2): a HOLD another request is holding (a manual close, a correction) cannot be closed within the lock wait; the
    // approval still answers OK and the HOLD stays open for the Quality Manager.
    [Fact]
    public async Task R112_a_busy_hold_lock_leaves_the_hold_open_and_the_approval_answered()
    {
        var d = new DateOnly(2036, 9, 20);
        await using var f = await FloorAsync(d, "R112K", 2, true, Trial100());
        var (hold, _, booking) = await HoldBookingAsync(f, d, "SYN-H112K");
        await using (var other = new Microsoft.Data.SqlClient.SqlConnection(F.MasterCs))
        {
            await other.OpenAsync();
            await using var tx = other.BeginTransaction();
            await using var take = new Microsoft.Data.SqlClient.SqlCommand(
                "DECLARE @rc int; EXEC @rc = sys.sp_getapplock @Resource = @r, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 0; SELECT @rc;", other, tx);
            take.Parameters.AddWithValue("@r", RegisterService.HoldKey(hold));
            Assert.True((int)(await take.ExecuteScalarAsync())! >= 0);
            var approved = await Decide(f.Pqm, booking, 1, Decisions.Approve);
            Assert.True(approved.Status == HttpStatusCode.OK, approved.ToString());
            await tx.RollbackAsync();
        }
        Assert.Equal(JsonValueKind.Null, (await IssueAsync(f.SupA, hold)).GetProperty("finishedAt").ValueKind);
        Assert.Equal(0, await SqlFixture.Scalar<int>(F.MasterCs,
            $"SELECT COUNT(*) FROM qa.AuditLog WHERE Action='REGISTER_HOLD_CLOSED_ON_APPROVAL' AND EntityId='{hold}'"));
        Assert.True((await IssueAsync(f.SupA, hold)).GetProperty("closurePending").GetBoolean());
        var candidates=await Get(f.SupA,$"/api/register/issues/{hold}/candidates");
        Assert.Equal(booking,Assert.Single(candidates.Body.EnumerateArray()).GetProperty("bookingId").GetGuid());
        // The approval stands, and the Quality Manager closes the HOLD by hand as before.
        Assert.Equal(SubmissionStatus.Approved, (await Get(f.Pqm, $"/api/register/submissions/{booking}")).Body.GetProperty("submission").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await f.SupA.PostAsJsonAsync($"/api/register/issues/{hold}/finish",
            new { bookingId = booking, effectiveId = booking, effectiveVersion = 1 })).StatusCode);
        var recovered=await IssueAsync(f.SupA,hold);
        Assert.NotEqual(JsonValueKind.Null, recovered.GetProperty("finishedAt").ValueKind);
        Assert.False(recovered.GetProperty("closurePending").GetBoolean());
    }

    [Fact]
    public async Task R112_a_returned_booking_leaves_the_hold_open_until_approval()
    {
        var d = new DateOnly(2036, 9, 18);
        await using var f = await FloorAsync(d, "R112R", 2, true, Trial100());
        var (hold, _, booking) = await HoldBookingAsync(f, d, "SYN-H112R");
        // Only an approval closes it. A returned booking leaves the HOLD for the Quality Manager.
        Assert.Equal(HttpStatusCode.OK, (await DecideWhy(f.Pqm, booking, 1, Decisions.Return, ReturnReasons.WrongQuantity, "synthetic")).Status);
        Assert.Equal(JsonValueKind.Null, (await IssueAsync(f.SupA, hold)).GetProperty("finishedAt").ValueKind);
    }

    [Fact]
    public async Task R112_offline_rejection_saved_before_close_is_booked_on_its_shift_after_close()
    {
        var d = new DateOnly(2036, 9, 16);
        await using var f = await FloorAsync(d, "R112L", 2, true, Trial100());
        f.Clock.Now = DateTimeOffset.Parse("2036-09-16T03:40:00Z");
        var stint = (await Start(f.OpM, "MC-LINE", d, "A", f.M1)).Body.GetProperty("id").GetGuid();
        var prod = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Production, Prod(f.M1, 100, f.Model) with { GrossMachining = true });
        var first = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, Rej(f.M1, "MR", "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with {
            CastingDate = d, CastingShift = "A", DetectedLocal = "2036-09-16T09:10", DetectionShift = "A",
            DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime) });
        f.Clock.Now = f.Clock.Now.AddMinutes(30);
        var saved = f.Clock.Now;   // saved on the tablet, no network
        var p = Rej(f.M1, "MR", "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with {
            CastingDate = d, CastingShift = "A", DetectedLocal = "2036-09-16T09:40", DetectionShift = "A",
            DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(saved.UtcDateTime) };
        f.Clock.Now = f.Clock.Now.AddMinutes(10);
        await ReviewAndZeroAsync(f, f.OpM, "MC-LINE", f.Cnc, d, "A", true);
        Assert.Equal(HttpStatusCode.OK, (await Close(f.OpM, f.Cnc, d, "A", stint: stint)).Status);
        var close = await Close(f.Pqm, f.Cnc, d, "A");
        Assert.True(close.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, close.ToString());

        f.Clock.Now = f.Clock.Now.AddHours(2);   // the tablet reconnects
        var key = Guid.NewGuid();
        // Punched now, on a live tablet (not saved offline): the closed shift refuses it as before.
        var live = p with { DetectedLocal = f.Clock.Now.UtcDateTime.AddMinutes(330).ToString("yyyy-MM-dd'T'HH:mm"),
            DeviceCapturedAt = ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime) };
        Assert.Equal("shift_closed", (await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, live, key, stint: stint)).Code);
        // Saved after the close (the tablet's capture stamp no longer matches the save), or before this stint began: still refused.
        Assert.Equal("shift_closed", (await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p, stint: stint, queuedAt: f.Clock.Now)).Code);
        var early = DateTimeOffset.Parse("2036-09-16T03:30:00Z");
        Assert.Equal("shift_closed", (await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection,
            p with { DetectedLocal = "2036-09-16T09:00", DeviceCapturedAt = ProductionRules.UtcStamp(early.UtcDateTime) }, stint: stint, queuedAt: early)).Code);
        // Production after close stays refused: only rejections are carried.
        Assert.Equal("shift_closed", (await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Production, Prod(f.M1, 0, f.Model) with { GrossMachining = true },
            stint: stint, queuedAt: saved)).Code);

        var late = await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p, key, stint: stint, queuedAt: saved);
        Assert.True(late.Status == HttpStatusCode.Created, late.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p, key, stint: stint, queuedAt: saved)).Status);
        // It is reviewed like any other entry; the shift itself stays closed.
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, key, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.Pqm, key, 1, Decisions.Approve)).Status);
        Assert.Equal("shift_closed", (await Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, live, stint: stint)).Code);
        Assert.Equal(ShiftCloseStatus.Closed, await SqlFixture.Scalar<string>(F.MasterCs,
            "SELECT Status FROM qa.ShiftCloses WHERE ShopId=@s AND ProductionDate=@d AND ShiftCode='A'", ("@s", f.Cnc), ("@d", d.ToDateTime(TimeOnly.MinValue))));
    }

    [Fact]
    public async Task R112_late_offline_rejection_needs_the_confirmed_rules()
    {
        var d = new DateOnly(2036, 9, 19);
        var rules = Trial100(); rules["Register:ConfirmedRules"] = "false";
        await using var f = await FloorAsync(d, "R112N", 2, true, rules);
        f.Clock.Now = DateTimeOffset.Parse("2036-09-19T03:40:00Z");
        var stint = (await Start(f.OpG, "GDC-CAST", d, "A", f.G1)).Body.GetProperty("id").GetGuid();
        var saved = f.Clock.Now;
        var p = Rej(f.G1, RejectCategory.WarmUp, "GDC", "GDC", 1, model: f.Model, die: f.Die1) with {
            DetectedLocal = "2036-09-19T09:10", DetectionShift = "A", DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(saved.UtcDateTime) };
        await Punch(f.OpG, "GDC-CAST", d, "A", RegisterKinds.Production, Prod(f.G1, 50, f.Model, f.Die1));
        await Punch(f.OpG, "GDC-CAST", d, "A", RegisterKinds.Rejection, p);
        await ReviewAndZeroAsync(f, f.OpG, "GDC-CAST", f.Gdc, d, "A", false);
        Assert.Equal(HttpStatusCode.OK, (await Close(f.OpG, f.Gdc, d, "A", stint: stint)).Status);
        var close = await Close(f.Pqm, f.Gdc, d, "A");
        Assert.True(close.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, close.ToString());
        f.Clock.Now = f.Clock.Now.AddHours(2);
        Assert.Equal("shift_closed", (await Submit(f.OpG, "GDC-CAST", d, "A", RegisterKinds.Rejection, p, stint: stint, queuedAt: saved)).Code);
    }

    // R112 (review M1): an offline rejection is judged against the allocation in force when it was saved on the tablet.
    [Fact]
    public async Task R112_offline_rejection_saved_before_the_daily_update_keeps_the_carried_allocation()
    {
        var path = Path.GetTempFileName();
        try
        {
            var d = new DateOnly(2036, 9, 17);
            await using var f = await FloorAsync(d, "R112A", 2, true, Trial100());
            // Only the previous day's allocation exists: today's has not been published yet.
            var ops = new[] { "1", "2", "3A", "4", "5" }.Select(x => new MakerOperation(x, "SYN-Op", ["SYN-A"])).ToArray();
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new MakerFlow(ops, [new DailyCell(d.AddDays(-1), "SYN-1", f.G1, f.Model, f.Die1)])));
            var (app, As) = await SameFloorAsync(f, new Dictionary<string, string?> { ["Register:AllowPreviousAllocation"]="true", ["Register:MakerFlowPath"] = path });
            await using var _ = app;
            var op = await As("OpG");
            f.Clock.Now = DateTimeOffset.Parse("2036-09-17T03:40:00Z");   // 09:10 IST
            var stint = (await Start(op, "GDC-CAST", d, "A", f.G1)).Body.GetProperty("id").GetGuid();
            RegisterPayload At(DateTimeOffset t) => Rej(f.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: f.Model, die: f.Die1) with {
                CastingCell = "SYN-1", CastingDate = d, CastingShift = "A", DetectedLocal = t.UtcDateTime.AddMinutes(330).ToString("yyyy-MM-dd'T'HH:mm"), DetectionShift = "A",
                DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(t.UtcDateTime) };
            var saved = DateTimeOffset.Parse("2036-09-17T04:10:00Z");   // 09:40 IST, saved with no network
            f.Clock.Now = saved;
            var live = await Submit(op, "GDC-CAST", d, "A", RegisterKinds.Rejection, At(saved), stint: stint);
            Assert.True(live.Status == HttpStatusCode.Created, live.ToString());
            f.Clock.Now = DateTimeOffset.Parse("2036-09-17T04:35:00Z");   // 10:05 IST, the tablet reconnects
            var sent = await Submit(op, "GDC-CAST", d, "A", RegisterKinds.Rejection, At(saved), stint: stint, queuedAt: saved);
            Assert.True(sent.Status == HttpStatusCode.Created, sent.ToString());
            // A punch made after 10:00, live or saved offline, needs today's allocation.
            Assert.Equal("maker_workflow", (await Submit(op, "GDC-CAST", d, "A", RegisterKinds.Rejection, At(f.Clock.Now), stint: stint)).Code);
            var after = DateTimeOffset.Parse("2036-09-17T04:31:00Z");
            Assert.Equal("maker_workflow", (await Submit(op, "GDC-CAST", d, "A", RegisterKinds.Rejection, At(after), stint: stint, queuedAt: after)).Code);
            // Sonnet review M-B: a save time outside the entry's own shift, or before its stint began, is not trusted. A 09:00 save
            // claimed for a shift B entry, or a save from before this stint, is judged at receipt and needs today's allocation.
            var early = DateTimeOffset.Parse("2036-09-17T03:30:00Z");   // 09:00 IST, before the stint started at 09:10
            Assert.Equal("maker_workflow", (await Submit(op, "GDC-CAST", d, "A", RegisterKinds.Rejection, At(early), stint: stint, queuedAt: early)).Code);
            f.Clock.Now = DateTimeOffset.Parse("2036-09-17T09:00:00Z");   // R128: 14:30 IST, shift B has begun
            var stintB = (await Start(op, "GDC-CAST", d, "B", f.G1)).Body.GetProperty("id").GetGuid();
            Assert.Equal("maker_workflow", (await Submit(op, "GDC-CAST", d, "B", RegisterKinds.Rejection, At(saved) with { DetectionShift = "B" },
                stint: stintB, queuedAt: saved)).Code);
        }
        finally { File.Delete(path); }
    }
}
