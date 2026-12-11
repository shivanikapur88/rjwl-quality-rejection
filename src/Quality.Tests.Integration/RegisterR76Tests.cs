using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Dtos;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R76: Astra's review of R75 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    private static RegisterPayload R76Fault(int model, int n) => Matrix("G3B4", "3B", "MACHINING", $"Machining fault {n}", 1, model, Stages.Machining);

    private static List<(string Key, Guid Id, int Version, string? Digest)> R76Rows(Res r) =>
        r.Body.GetProperty("rows").EnumerateArray().SelectMany(row => row.GetProperty("entries").EnumerateArray().Select(e =>
            (row.GetProperty("key").GetString()!, e.GetProperty("submissionId").GetGuid(), e.GetProperty("version").GetInt32(),
             row.TryGetProperty("digest", out var d) ? d.GetString() : null))).ToList();

    /// <summary>
    /// Astra R75 H2 (server): the rows are read as ONE snapshot. With SQL pages of 2, six bookings of one row are read; between the first
    /// and second page the oldest booking (already read at version 1) is corrected to another defect. The read sees the register's range
    /// change and is made again: the answer holds every booking once, the corrected one only in its new row at version 2, and the old
    /// row five bookings. R75 answered with the first page's version 1 in the old row, as if nothing had moved.
    /// </summary>
    [Fact]
    public async Task R76_H2_a_booking_corrected_between_SQL_pages_is_read_again_once_at_its_current_version()
    {
        var D = new DateOnly(2035, 6, 3);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "2", ["Register:ReviewRows:RowPage"] = "50" };
        await using var fl = await FloorAsync(D, "R76S", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var b = new List<Guid>();
        for (var k = 0; k < 6; k++) { b.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1))); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        var day = $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var quiet = await Get(fl.SupA, day);
        Assert.True(quiet.Status == HttpStatusCode.OK, quiet.ToString());
        var oldKey = Assert.Single(quiet.Body.GetProperty("rows").EnumerateArray()).GetProperty("key").GetString();
        var oldDigest = Assert.Single(quiet.Body.GetProperty("rows").EnumerateArray()).GetProperty("digest").GetString();

        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var seen = new List<(int Attempt, int Page)>();
        var corrected = false;
        hook.RowsBetweenPages = async (attempt, page) =>
        {
            seen.Add((attempt, page));
            if (corrected || attempt != 1 || page != 1) return;
            corrected = true;
            var fix = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{b[0]}/versions", new CorrectRequest(1, R76Fault(fl.Model, 2), "synthetic: another fault")));
            Assert.True(fix.Status == HttpStatusCode.OK, fix.ToString());
        };
        Res moved;
        try { moved = await Get(fl.SupA, day); } finally { hook.RowsBetweenPages = null; }
        Assert.True(moved.Status == HttpStatusCode.OK, moved.ToString());
        Assert.Contains(seen, s => s.Attempt == 2);                                          // read again after the change
        Assert.DoesNotContain(seen, s => s.Attempt == 3);
        var got = R76Rows(moved);
        Assert.Equal(6, got.Count);
        Assert.Equal(6, got.Select(g => g.Id).Distinct().Count());                          // each booking once
        var first = Assert.Single(got, g => g.Id == b[0]);
        Assert.Equal(2, first.Version);
        Assert.NotEqual(oldKey, first.Key);                                                  // only in its new row
        Assert.Equal(5, got.Count(g => g.Key == oldKey));
        Assert.NotEqual(oldDigest, got.First(g => g.Key == oldKey).Digest);                  // the old row's digest says it changed
    }

    /// <summary>
    /// Astra R75 H2 (server): a range that keeps changing while it is read (a booking is made between the pages of every attempt) is
    /// read three times, then refused with 503 <c>rows_changing</c>: never answered with a mixture of before and after. Once the
    /// bookings stop changing, the same request answers every booking.
    /// </summary>
    [Fact]
    public async Task R76_H2_a_range_that_keeps_changing_is_refused_after_three_reads()
    {
        var D = new DateOnly(2035, 6, 4);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "2", ["Register:ReviewRows:RowPage"] = "50" };
        await using var fl = await FloorAsync(D, "R76C", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        for (var k = 0; k < 3; k++) await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var attempts = new HashSet<int>();
        hook.RowsBetweenPages = async (attempt, page) =>
        {
            if (page != 1 || !attempts.Add(attempt)) return;
            await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
        };
        var day = $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        Res busy;
        try { busy = await Get(fl.SupA, day); } finally { hook.RowsBetweenPages = null; }
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "rows_changing"), (busy.Status, busy.Code));
        Assert.Equal([1, 2, 3], attempts.Order());
        var calm = await Get(fl.SupA, day);
        Assert.True(calm.Status == HttpStatusCode.OK, calm.ToString());
        Assert.Equal(6, calm.Body.GetProperty("bookings").GetInt32());
        Assert.Equal(6, R76Rows(calm).Select(g => g.Id).Distinct().Count());
    }

    /// <summary>
    /// Astra R75 H2: every page of a row carries the same digest of the whole row while the row is unchanged, and a different one once
    /// one of its bookings is decided, so a screen paging through the row notices the change and reads the row again from its first
    /// booking (the tablet's side is in r76_workflow.js).
    /// </summary>
    [Fact]
    public async Task R76_H2_the_row_digest_is_the_same_on_every_page_and_changes_with_the_row()
    {
        var D = new DateOnly(2035, 6, 5);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "3", ["Register:ReviewRows:RowPage"] = "2" };
        await using var fl = await FloorAsync(D, "R76D", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var b = new List<Guid>();
        for (var k = 0; k < 5; k++) { b.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1))); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        var day = $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var row = Assert.Single((await Get(fl.SupA, day)).Body.GetProperty("rows").EnumerateArray());
        var key = row.GetProperty("key").GetString()!; var digest = row.GetProperty("digest").GetString();
        Assert.Matches("^[0-9a-f]{32}$", digest);
        var pages = 1;
        while (row.GetProperty("more").GetBoolean())
        {
            row = Assert.Single((await Get(fl.SupA, $"{day}&rowKey={Uri.EscapeDataString(key)}&after={Uri.EscapeDataString(row.GetProperty("nextAfter").GetString()!)}")).Body.GetProperty("rows").EnumerateArray());
            Assert.Equal(digest, row.GetProperty("digest").GetString());
            pages++;
        }
        Assert.Equal(3, pages);
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, b[4], 1, Decisions.Verify)).Status);
        var after = Assert.Single((await Get(fl.SupA, day)).Body.GetProperty("rows").EnumerateArray());
        Assert.Equal(key, after.GetProperty("key").GetString());
        Assert.NotEqual(digest, after.GetProperty("digest").GetString());
    }

    /// <summary>
    /// Astra R75 M3 (server): the chosen bookings are looked up by number, whatever pages of their row a screen has loaded. Of four
    /// chosen bookings: one unchanged comes back in its row at version 1; one corrected to another defect comes back at version 2 in its
    /// NEW row; one voided as a duplicate and one of another day (outside the range) are not returned. More than 400 numbers, none, or
    /// an empty number are refused (<c>selected_invalid</c>); a person who does not review is refused (403).
    /// </summary>
    [Fact]
    public async Task R76_M3_chosen_bookings_are_resolved_by_number_with_their_current_row_and_version()
    {
        var D = new DateOnly(2035, 6, 6);
        var D2 = D.AddDays(1);
        await using var fl = await FloorAsync(D, "R76M", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var same = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
        var moves = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
        var dupOf = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
        var dup = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
        var oldKey = Assert.Single((await Get(fl.SupA, $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body.GetProperty("rows").EnumerateArray()).GetProperty("key").GetString();
        fl.Clock.Now = fl.Clock.Now.AddDays(1);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D2, "A", fl.M1)).Status);
        var nextDay = await Punch(fl.OpM, "MC-LINE", D2, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
        var fix = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{moves}/versions", new CorrectRequest(1, R76Fault(fl.Model, 2), "synthetic: another fault")));
        Assert.True(fix.Status == HttpStatusCode.OK, fix.ToString());
        Assert.Equal(HttpStatusCode.OK, (await Decide(fl.SupA, dup, 1, Decisions.Void, "synthetic: punched twice", dupOf)).Status);

        object Body(IEnumerable<Guid> ids) => new { shopId = fl.Cnc, from = D, to = D, selected = ids.ToArray() };
        var r = await Post(fl.SupA, "/api/register/review/rows/resolve", Body([same, moves, dup, nextDay]));
        Assert.True(r.Status == HttpStatusCode.OK, r.ToString());
        var entries = r.Body.GetProperty("entries").EnumerateArray().ToDictionary(e => e.GetProperty("entry").GetProperty("submissionId").GetGuid());
        Assert.Equal(new[] { same, moves }.Order(), entries.Keys.Order());
        Assert.Equal((oldKey, 1), (entries[same].GetProperty("rowKey").GetString(), entries[same].GetProperty("entry").GetProperty("version").GetInt32()));
        Assert.NotEqual(oldKey, entries[moves].GetProperty("rowKey").GetString());
        Assert.Equal(2, entries[moves].GetProperty("entry").GetProperty("version").GetInt32());
        var newKey = (await Get(fl.SupA, $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body.GetProperty("rows").EnumerateArray()
            .Select(x => x.GetProperty("key").GetString()).Single(k => k != oldKey);
        Assert.Equal(newKey, entries[moves].GetProperty("rowKey").GetString());

        var tooMany = await Post(fl.SupA, "/api/register/review/rows/resolve", Body(Enumerable.Range(0, RegisterService.ResolveMax + 1).Select(_ => Guid.NewGuid())));
        Assert.Equal((HttpStatusCode.BadRequest, "selected_invalid"), (tooMany.Status, tooMany.Code));
        Assert.Equal(["400"], Args(tooMany));
        Assert.Equal("selected_invalid", (await Post(fl.SupA, "/api/register/review/rows/resolve", Body([]))).Code);
        Assert.Equal("selected_invalid", (await Post(fl.SupA, "/api/register/review/rows/resolve", Body([Guid.Empty]))).Code);
        var op = await Post(fl.OpM, "/api/register/review/rows/resolve", Body([same]));
        Assert.Equal((HttpStatusCode.Forbidden, "not_reviewer"), (op.Status, op.Code));
    }

    /// <summary>
    /// Astra R75 rehearsal note, real API, synthetic: the TWO-WELD, NEXT-DAY FI SCRAP fixture (R74 acceptance A) exported to the DPR
    /// workbook, both detection dates inspected. PT welds a wheel twice on day 1 (two punches, FAIL then PASS); FI scraps the wheel on
    /// day 2 (CRAM found at final inspection). Both days are finalised (every booking decided, the worked shop-shifts closed, the
    /// others marked not worked). The workbook then reads: day 1, the two welding operations named in the export notes as unmapped
    /// rework (Detailed Rework Data has no column for welding booked at PT, 3B–4, yet: a plant decision), no FI reject, CRAM 0 in
    /// "Rej. Trends"; day 2, no rework, the FI sheet 1 wheel (C.I. RING CRACK), CRAM 1. The scrap is counted once, on FI's date, and
    /// never on the weld day. The seeded inspection-shop machines of the test database (no inspection station counts them) are out of
    /// service for this test and put back afterwards. With <c>R76_EVIDENCE_WB</c> set, the cells read are written there as JSON.
    /// </summary>
    [Fact]
    public async Task R76_rehearsal_two_welds_and_next_day_FI_scrap_exported_on_both_detection_dates()
    {
        var D = new DateOnly(2035, 6, 11);
        var D2 = D.AddDays(1);
        await using var fl = await FloorAsync(D, "R76W", levels: 2, plantPunch: true);
        async Task<HttpClient> User(string role, string[] shops, string[]? stations = null)
        {
            var u = await F.CreateUserAsync(role, shops);
            if (stations is not null) Assert.Equal(HttpStatusCode.NoContent, (await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{u.Id}/stations", stations)).StatusCode);
            return ClientFor(fl.App, await F.LoginAsync(u.Username, u.Password));
        }
        var opP = await User("QualityInspector", ["PRE"], ["PT-INSP"]);
        var opF = await User("QualityInspector", ["FINAL"], ["FI-INSP"]);
        var si = await User("Supervisor", ["PRE", "FINAL"]);
        int pre = fl.Shops["PRE"].Id, fin = fl.Shops["FINAL"].Id;
        // the test database seeds machines in the inspection shops, which no inspection station counts; as at the plant (no production
        // machines at PT or FI) they are out of service for this rehearsal, and put back in service afterwards
        var parked = new List<int>();
        async Task SetActive(int id, bool on)
        {
            var m = (await fl.Admin.GetFromJsonAsync<List<AdminMachineDto>>("/api/admin/machines"))!.Single(x => x.Id == id);
            (await fl.Admin.PatchAsJsonAsync($"/api/admin/machines/{id}/status", new SetStatusRequest(on, m.Version))).EnsureSuccessStatusCode();
        }
        var clockNow = fl.Clock.Now;
        fl.Clock.Now = clockNow.AddDays(-2);   // out of service before both days' shifts (the machine history is by time)
        foreach (var shop in new[] { pre, fin })
            foreach (var m in (await fl.Admin.GetFromJsonAsync<List<AdminMachineDto>>($"/api/admin/machines?shopId={shop}"))!.Where(m => m.IsActive))
            { await SetActive(m.Id, false); parked.Add(m.Id); }
        fl.Clock.Now = clockNow;
        try
        {
            Assert.Equal(HttpStatusCode.OK, (await Start(opP, "PT-INSP", D, "A")).Status);
            var weld1 = await Punch(opP, "PT-INSP", D, "A", RegisterKinds.Rework, Weld("G3B4", "4", 1, fl.Model, Stages.PreTreatment));
            var weld2 = await Punch(opP, "PT-INSP", D, "A", RegisterKinds.Rework, Weld("G3B4", "4", 1, fl.Model, Stages.PreTreatment));
            Assert.Equal(HttpStatusCode.OK, (await Decide(si, weld1, 1, Decisions.ReworkFail, "synthetic: first weld failed, welded again")).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(si, weld2, 1, Decisions.ReworkPass, "synthetic: second weld passed")).Status);
            foreach (var w in new[] { weld1, weld2 })
            {
                Assert.Equal(HttpStatusCode.OK, (await Decide(si, w, 1, Decisions.Verify)).Status);
                Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, w, 1, Decisions.Approve)).Status);
            }

            async Task Finalise(DateOnly d, HttpClient op, string station, int shop)
            {
                // the shop's machines confirmed at 0 produced (an inspection shift on this synthetic day), and those counts decided
                var h = await Get(si, $"/api/register/shifts/handover?shopId={shop}&productionDate={d:yyyy-MM-dd}&shiftCode=A");
                foreach (var m in h.Body.GetProperty("machines").EnumerateArray().Where(m => m.GetProperty("state").GetString() == MachineShiftState.CountMissing))
                    await Punch(op, station, d, "A", RegisterKinds.Production, Prod(m.GetProperty("machineId").GetInt32(), 0));
                foreach (var (status, who, decision) in new[] { ("Submitted", si, Decisions.Verify), ("Verified", fl.Pqm, Decisions.Approve) })
                    foreach (var v in (await Get(who, $"/api/register/submissions?shopId={shop}&from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}&shift=A&status={status}")).Body.EnumerateArray())
                    {
                        var sub = v.GetProperty("submission");
                        var res = await Decide(who, sub.GetProperty("submissionId").GetGuid(), sub.GetProperty("currentVersion").GetInt32(), decision);
                        Assert.True(res.Status == HttpStatusCode.OK, res.ToString());
                    }
                var close = await Close(op, shop, d, "A");
                Assert.True(close.Status == HttpStatusCode.OK, close.ToString());
                var closed = await Close(si, shop, d, "A");
                Assert.True(closed.Status == HttpStatusCode.OK && closed.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, closed.ToString());
                foreach (var (s, sh) in new[] { (fl.Gdc, "A"), (fl.Gdc, "B"), (fl.Gdc, "C"), (fl.Cnc, "A"), (fl.Cnc, "B"), (fl.Cnc, "C"), (pre, "A"), (pre, "B"), (pre, "C"), (fin, "A"), (fin, "B"), (fin, "C") })
                {
                    if (s == shop && sh == "A") continue;
                    var who = s == pre || s == fin ? si : fl.SupA;
                    var nw = await Post(who, "/api/register/shifts/not-worked", new { shopId = s, productionDate = d, shiftCode = sh, note = "Synthetic: one shift only." });
                    Assert.True(nw.Status == HttpStatusCode.OK, $"{s} {sh}: {nw}");
                }
            }
            await Finalise(D, opP, "PT-INSP", pre);

            fl.Clock.Now = fl.Clock.Now.AddDays(1);
            Assert.Equal(HttpStatusCode.OK, (await Start(opF, "FI-INSP", D2, "A")).Status);
            var scrap = await Punch(opF, "FI-INSP", D2, "A", RegisterKinds.Rejection, new RegisterPayload { Category = RejectCategory.CRAM, DetectionStage = Stages.Final,
                SourceStage = Stages.Gdc, Quantity = 1, Defect = "C.I. RING CRACK", Remarks = "synthetic: scrapped after two welds", ModelId = fl.Model, DieId = fl.Die1,
                CastingDate = D.AddDays(-2), CastingShift = "B" });
            Assert.Equal(HttpStatusCode.OK, (await Decide(si, scrap, 1, Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK, (await Decide(fl.Pqm, scrap, 1, Decisions.Approve)).Status);
            await Finalise(D2, opF, "FI-INSP", fin);

            var resp = await fl.Mgmt.GetAsync($"/api/register/export/dpr?month={D:yyyy-MM}");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var days = resp.Headers.TryGetValues("X-Register-Days", out var hv) ? string.Join(",", hv) : "";
            var book = Xlsx.Read(new MemoryStream(await resp.Content.ReadAsByteArrayAsync()));
            var trends = book.Sheet(DprSheets.Trends); var fi = book.Sheet(DprSheets.Fi); var rw = book.Sheet(DprSheets.Rework);
            double Num(object? v) => v is double x ? x : 0;
            double? Cram(DateOnly d) => trends[DprLayout.TrendsFirstRow + d.Day - 1, DprLayout.TCram] as double?;
            var rejCol = Enumerable.Range(0, DprLayout.MaxCol).Single(c => fi.Text(2, c) == DprLayout.RejQty);
            double FiRejected(DateOnly d) { var top = DprLayout.StageFirstRow + DprLayout.DayBlock * (d.Day - 1); return Enumerable.Range(top, DprLayout.DayBlock).Sum(r => Num(fi[r, rejCol])); }
            List<(int Col, double Ops)> Rework(DateOnly d) => Enumerable.Range(DprLayout.ReworkDateCol + 1, DprLayout.MaxCol).Select(c => (c, Num(rw[DprLayout.ReworkFirstRow + d.Day - 1, c]))).Where(x => x.Item2 != 0).ToList();
            string Heading(int col) => string.Join(" / ", Enumerable.Range(0, DprLayout.ReworkFirstRow).Select(r => rw.Text(r, col)).Where(t => t.Length > 0));

            Assert.Contains(D.ToString("yyyy-MM-dd"), days);
            Assert.Contains(D2.ToString("yyyy-MM-dd"), days);
            // day 1 (the welds): the two welding operations are counted in the register, and the workbook names them: Detailed Rework
            // Data has no column for welding booked at PT (3B–4) yet (a plant decision, R59), so they are listed as unmapped rework on
            // that day, never put in the machine shop's Welding column; no FI reject, CRAM 0
            var notes = book.Sheet("Register export").Cells.Values.OfType<string>().ToList();
            var unmapped = Assert.Single(notes, x => x.StartsWith("Unmapped rework", StringComparison.Ordinal));
            Assert.Contains($"Welding · Weld fault 1: 2 operations on {D:d MMM}", unmapped);
            var rw1 = Rework(D);
            Assert.Empty(rw1);
            Assert.Equal(0d, FiRejected(D));
            Assert.True(Cram(D) is null or 0d, $"CRAM on the weld day: {Cram(D)}");
            // day 2 (FI): the wheel once, on the FI sheet and in CRAM; no rework
            Assert.Empty(Rework(D2));
            Assert.Equal(1d, FiRejected(D2));
            Assert.Equal(1d, Cram(D2));

            if (Environment.GetEnvironmentVariable("R76_EVIDENCE_WB") is { Length: > 0 } path)
                await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new
                {
                    synthetic = true, fixture = "two welds (FAIL then PASS) at PT on day 1, the wheel scrapped at FI (CRAM) on day 2",
                    bookings = new { weld1, weld2, scrap }, finalDaysListed = days,
                    weldDay = new { date = D, detailedReworkData = rw1.Select(x => new { column = Heading(x.Col), operations = x.Ops }), unmappedReworkNote = unmapped, fiSheetRejected = FiRejected(D), trendsCram = Cram(D) },
                    fiDay = new { date = D2, detailedReworkData = Rework(D2).Select(x => new { column = Heading(x.Col), operations = x.Ops }), fiSheetRejected = FiRejected(D2), trendsCram = Cram(D2) },
                }, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally { foreach (var id in parked) await SetActive(id, true); }
    }
}
