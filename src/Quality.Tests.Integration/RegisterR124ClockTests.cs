using System.Net;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R124: the plant's shifts S1 (06:00 to 18:00) and S2 (18:00 to 06:00) at their edges, over midnight, the end of a leap February
/// and the end of a year, through the API with a clock of its own. Databases of its own, because the shifts are the plant's.</summary>
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R124_every_shift_edge_belongs_to_one_production_day_and_shift()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync();
        await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE");
        await new RegisterTests(own).ShiftEdgesAsync();
    }

    /// <summary>A HOLD put down in one shift and confirmed in another, over midnight and the end of a month: the rejection belongs to the production
    /// day and shift of the confirmation, and a later correction keeps that moment.</summary>
    [Fact]
    public async Task R124_a_hold_confirmed_in_a_later_shift_is_detected_when_it_is_confirmed()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync();
        await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE");
        await new RegisterTests(own).HoldOverMidnightAsync();
    }

    private async Task HoldOverMidnightAsync()
    {
        await using var f = await FloorAsync(new DateOnly(2036, 2, 27), "R124H", 2, true, Trial100());
        // placed (plant time), confirmed, and the production day and shift the confirmation belongs to
        (string Placed, string PlacedDay, string PlacedShift, string Confirmed, string Day, string Shift)[] holds =
        [
            ("2036-02-28T17:50", "2036-02-28", "S1", "2036-02-28T18:05", "2036-02-28", "S2"),   // S1 to S2
            ("2036-02-28T23:50", "2036-02-28", "S2", "2036-02-29T00:10", "2036-02-28", "S2"),   // over midnight, the same shift
            ("2036-02-29T05:50", "2036-02-28", "S2", "2036-02-29T06:10", "2036-02-29", "S1"),   // S2 to the next day's S1
            ("2036-02-29T17:50", "2036-02-29", "S1", "2036-03-01T00:10", "2036-02-29", "S2"),   // March by date, February by production day
        ];
        void At(string local) => f.Clock.Now = new DateTimeOffset(DateTime.Parse(local, System.Globalization.CultureInfo.InvariantCulture), TimeSpan.FromMinutes(330)).ToUniversalTime();
        const string path = "/api/register/issues"; var n = 0;
        foreach (var h in holds)
        {
            var (placedDay, day) = (DateOnly.Parse(h.PlacedDay, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(h.Day, System.Globalization.CultureInfo.InvariantCulture));
            At(h.Placed); Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "MC-LINE", placedDay, h.PlacedShift, f.M1)).Status);
            var tag = new { id = Guid.NewGuid(), station = "MC-LINE", date = placedDay, shift = h.PlacedShift, issue = 8, modelId = f.Model, @ref = "SYN-R124-" + ++n };
            var placed = await Post(f.OpM, path, tag); Assert.True(placed.Status == HttpStatusCode.OK, h.Placed + " " + placed);
            At(h.Confirmed); Assert.Equal(HttpStatusCode.OK, (await Post(f.SupA, $"{path}/{tag.id}/resolve", new { cavity = "S1" })).Status);
            var stamp = ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime);
            var started = await Start(f.OpM, "MC-LINE", day, h.Shift, f.M1); Assert.True(started.Status == HttpStatusCode.OK, h.Confirmed + " " + started);
            f.Clock.Now = f.Clock.Now.AddMinutes(5);   // booked a little later: the detection stays the confirmation
            var p = Rej(f.M1, "MR", "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with { CastingDate = placedDay, CastingShift = h.PlacedShift,
                DetectedLocal = h.Confirmed, DetectionShift = h.Shift, DetectionSource = "hold", DeviceCapturedAt = stamp, HoldTag = tag.@ref };
            if (h.PlacedShift != h.Shift)
            {   // not on the shift the wheel was put down in, and not with that shift's name
                var old = await Submit(f.OpM, "MC-LINE", placedDay, h.PlacedShift, RegisterKinds.Rejection, p); Assert.True((int)old.Status is >= 400 and < 500, h.Confirmed + " " + old);
                var named = await Submit(f.OpM, "MC-LINE", day, h.Shift, RegisterKinds.Rejection, p with { DetectionShift = h.PlacedShift }); Assert.True((int)named.Status is >= 400 and < 500, h.Confirmed + " " + named);
            }
            var id = Guid.NewGuid(); var saved = await Submit(f.OpM, "MC-LINE", day, h.Shift, RegisterKinds.Rejection, p, id); Assert.True(saved.Status == HttpStatusCode.Created, h.Confirmed + " " + saved);
            var again = await Submit(f.OpM, "MC-LINE", day, h.Shift, RegisterKinds.Rejection, p); Assert.True((int)again.Status is >= 400 and < 500, "one HOLD, two bookings: " + again);
            Assert.Equal($"{h.Day} {h.Shift} {h.Confirmed}", await SqlFixture.Scalar<string>(F.MasterCs, "SELECT CONVERT(char(10), s.ProductionDate, 23) + N' ' + s.ShiftCode + N' ' + JSON_VALUE(v.Payload, '$.detectedLocal') FROM qa.RegisterSubmissions s JOIN qa.RegisterVersions v ON v.SubmissionId = s.SubmissionId WHERE s.SubmissionId = @i", ("@i", id)));
            Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, id, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(f.Pqm, id, 1, Decisions.Approve)).Status);
            Assert.NotEqual(System.Text.Json.JsonValueKind.Null, (await IssueAsync(f.SupA, tag.id)).GetProperty("finishedAt").ValueKind);   // closed by the approval
        }
    }

    private async Task ShiftEdgesAsync()
    {
        await using var f = await FloorAsync(new DateOnly(2036, 2, 27), "R124C", 2, true, Trial100());
        (string Now, string Day, string Shift)[] moments =
        [
            ("2036-02-28T06:00", "2036-02-28", "S1"),   // S1 starts
            ("2036-02-28T17:59", "2036-02-28", "S1"),   // its last minute
            ("2036-02-28T18:00", "2036-02-28", "S2"),   // S2 starts
            ("2036-02-28T23:59", "2036-02-28", "S2"),
            ("2036-02-29T00:00", "2036-02-28", "S2"),   // midnight does not change the production day
            ("2036-02-29T05:59", "2036-02-28", "S2"),
            ("2036-02-29T06:00", "2036-02-29", "S1"),   // 29 February
            ("2036-02-29T18:00", "2036-02-29", "S2"),
            ("2036-03-01T00:00", "2036-02-29", "S2"),   // the next month by date, February by production day
            ("2036-03-01T05:59", "2036-02-29", "S2"),
            ("2036-03-01T06:00", "2036-03-01", "S1"),
            ("2036-12-31T18:00", "2036-12-31", "S2"),
            ("2037-01-01T00:00", "2036-12-31", "S2"),   // the next year by date
            ("2037-01-01T05:59", "2036-12-31", "S2"),
            ("2037-01-01T06:00", "2037-01-01", "S1"),
            ("2037-02-28T06:00", "2037-02-28", "S1"),
        ];
        var ist = TimeSpan.FromMinutes(330);
        foreach (var (now, dayText, shift) in moments)
        {
            var local = DateTime.Parse(now, System.Globalization.CultureInfo.InvariantCulture); var day = DateOnly.Parse(dayText, System.Globalization.CultureInfo.InvariantCulture);
            f.Clock.Now = new DateTimeOffset(local, ist).ToUniversalTime().AddSeconds(20);
            var cal = await Get(f.Pqm, "/api/reports/calendar");
            Assert.Equal((dayText, shift), (cal.Body.GetProperty("productionDate").GetString(), cal.Body.GetProperty("currentShift").GetString()));
            var other = shift == "S1" ? "S2" : "S1";
            var started = await Start(f.OpM, "MC-LINE", day, shift, f.M1);
            Assert.True(started.Status == HttpStatusCode.OK, now + " " + started);
            var p = Rej(f.M1, "MR", "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with { CastingDate = day, CastingShift = shift, DetectedLocal = now,
                DetectionShift = shift, DetectionSource = "tablet", DeviceCapturedAt = f.Clock.Now.UtcDateTime.AddSeconds(-10).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture) };
            async Task<string?> Refused(RegisterPayload x, DateOnly? on = null, string? at = null) { var r = await Submit(f.OpM, "MC-LINE", on ?? day, at ?? shift, RegisterKinds.Rejection, x); Assert.True((int)r.Status is >= 400 and < 500, now + " accepted " + r); return r.Code; }
            await Refused(p with { DetectionShift = other });                                                       // the other shift, by name
            await Refused(p, at: other);                                                                            // booked in the other shift
            await Refused(p, on: day.AddDays(1));                                                                   // or on the next day
            Assert.Equal("casting_after_detection", await Refused(p with { CastingDate = day.AddDays(1) }));
            if (shift == "S1") Assert.Equal("casting_window", await Refused(p with { CastingShift = "S2" }));        // S2 of this day has not started
            Assert.Equal("casting_too_old", await Refused(p with { CastingDate = day.AddDays(-367) }));
            var oldest = await Submit(f.OpM, "MC-LINE", day, shift, RegisterKinds.Rejection, p with { CastingDate = day.AddDays(-366) });
            Assert.True(oldest.Status == HttpStatusCode.Created, now + " " + oldest);
            var id = Guid.NewGuid(); var saved = await Submit(f.OpM, "MC-LINE", day, shift, RegisterKinds.Rejection, p, id);
            Assert.True(saved.Status == HttpStatusCode.Created, now + " " + saved);
            // the stored day and shift, and the moment kept as it was read
            Assert.Equal($"{dayText} {shift} {now} {shift}", await SqlFixture.Scalar<string>(F.MasterCs, "SELECT CONVERT(char(10), s.ProductionDate, 23) + N' ' + s.ShiftCode + N' ' + JSON_VALUE(v.Payload, '$.detectedLocal') + N' ' + JSON_VALUE(v.Payload, '$.detectionShift') FROM qa.RegisterSubmissions s JOIN qa.RegisterVersions v ON v.SubmissionId = s.SubmissionId WHERE s.SubmissionId = @id", ("@id", id)));
        }
    }

    /// <summary>Saved on a tablet without a network before the shift was closed; received after the close, and for the last shift of the month after the
    /// next month began. It is booked once, on its own shift, and only if it was saved before the close.</summary>
    [Fact]
    public async Task R124_an_entry_saved_offline_keeps_its_shift_when_it_arrives_after_the_close_or_next_month()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync();
        await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE");
        var on = new RegisterTests(own);
        //                day                          shift  saved (UTC)             closed (UTC)            received (UTC)
        await on.LateEntryAsync(new(2036, 9, 16), "S1", "2036-09-16T12:20:00Z", "2036-09-16T12:40:00Z", "2036-09-16T14:30:00Z", "R124A");
        await on.LateEntryAsync(new(2036, 9, 17), "S2", "2036-09-18T00:20:00Z", "2036-09-18T00:40:00Z", "2036-09-18T02:30:00Z", "R124B");   // saved 05:50, received the next production day
        await on.LateEntryAsync(new(2036, 9, 30), "S2", "2036-10-01T00:05:00Z", "2036-10-01T00:25:00Z", "2036-10-01T01:30:00Z", "R124C");   // the last shift of September, received in October
    }

    private async Task LateEntryAsync(DateOnly d, string shift, string savedAt, string closedAt, string receivedAt, string tag)
    {
        await using var f = await FloorAsync(d, tag, 2, true, Trial100());
        DateTimeOffset At(string utc) => DateTimeOffset.Parse(utc, System.Globalization.CultureInfo.InvariantCulture);
        string Plant(DateTimeOffset utc) => utc.UtcDateTime.AddMinutes(330).ToString("yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var saved = At(savedAt); f.Clock.Now = saved.AddMinutes(-20);
        var stint = (await Start(f.OpM, "MC-LINE", d, shift, f.M1)).Body.GetProperty("id").GetGuid();
        await Punch(f.OpM, "MC-LINE", d, shift, RegisterKinds.Production, Prod(f.M1, 100, f.Model) with { GrossMachining = true });
        Quality.Core.Register.RegisterPayload Reject(DateTimeOffset at) => Rej(f.M1, "MR", "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with { CastingDate = d, CastingShift = shift,
            DetectedLocal = Plant(at), DetectionShift = shift, DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(at.UtcDateTime) };
        await Punch(f.OpM, "MC-LINE", d, shift, RegisterKinds.Rejection, Reject(f.Clock.Now));
        f.Clock.Now = saved; var p = Reject(saved);
        f.Clock.Now = At(closedAt).AddMinutes(-5);
        await ReviewAndZeroAsync(f, f.OpM, "MC-LINE", f.Cnc, d, shift, true);
        Assert.Equal(HttpStatusCode.OK, (await Close(f.OpM, f.Cnc, d, shift, stint: stint)).Status);
        f.Clock.Now = At(closedAt); var close = await Close(f.Pqm, f.Cnc, d, shift);
        Assert.True(close.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, close.ToString());

        f.Clock.Now = At(receivedAt); var key = Guid.NewGuid();
        var live = await Submit(f.OpM, "MC-LINE", d, shift, RegisterKinds.Rejection, p, key, stint: stint);   // not marked as saved offline
        Assert.True((int)live.Status is >= 400 and < 500 && live.Code is "detection_capture" or "shift_closed" or "month_closed", tag + " " + live);
        var after = await Submit(f.OpM, "MC-LINE", d, shift, RegisterKinds.Rejection, Reject(At(closedAt).AddMinutes(1)), stint: stint, queuedAt: At(closedAt).AddMinutes(1));
        Assert.True((int)after.Status is >= 400 and < 500, "saved after the close: " + after);
        var late = await Submit(f.OpM, "MC-LINE", d, shift, RegisterKinds.Rejection, p, key, stint: stint, queuedAt: saved);
        Assert.True(late.Status == HttpStatusCode.Created, tag + " " + late);
        Assert.Equal(HttpStatusCode.OK, (await Submit(f.OpM, "MC-LINE", d, shift, RegisterKinds.Rejection, p, key, stint: stint, queuedAt: saved)).Status);   // the reply was lost: one booking
        Assert.Equal($"{d:yyyy-MM-dd} {shift} 1", await SqlFixture.Scalar<string>(F.MasterCs, "SELECT CONVERT(char(10), MAX(ProductionDate), 23) + N' ' + MAX(ShiftCode) + N' ' + CONVERT(nvarchar(9), COUNT(*)) FROM qa.RegisterSubmissions WHERE SubmissionId = @i", ("@i", key)));
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.SupA, key, 1, Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Decide(f.Pqm, key, 1, Decisions.Approve)).Status);
        Assert.Equal(ShiftCloseStatus.Closed, await SqlFixture.Scalar<string>(F.MasterCs, "SELECT Status FROM qa.ShiftCloses WHERE ShopId = @s AND ProductionDate = @d AND ShiftCode = @c", ("@s", f.Cnc), ("@d", d.ToDateTime(TimeOnly.MinValue)), ("@c", shift)));
    }
}
