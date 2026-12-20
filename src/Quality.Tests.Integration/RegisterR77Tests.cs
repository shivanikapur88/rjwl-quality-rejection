using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Dtos;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R77: Astra's review of R76 (synthetic rows only).</summary>
public sealed partial class RegisterTests
{
    /// <summary>
    /// Astra R76 M2: a PASS/FAIL result writes a decision only (the booking's status and version stay), yet the card shows it and
    /// stops offering PASS/FAIL. The row digest now changes with the result (and its binding), on every page of the row, so a screen
    /// paging through the row reads it again instead of merging a card that still offers PASS/FAIL. R76 hashed number, version and
    /// status only: the digest stayed the same.
    /// </summary>
    [Fact]
    public async Task R77_M2_a_rework_result_changes_the_row_digest_on_every_page()
    {
        var D = new DateOnly(2035, 7, 3);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "3", ["Register:ReviewRows:RowPage"] = "2" };
        await using var fl = await FloorAsync(D, "R77D", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var b = new List<Guid>();
        for (var k = 0; k < 4; k++) { b.Add(await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1))); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        var day = $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var first = Assert.Single((await Get(fl.SupA, day)).Body.GetProperty("rows").EnumerateArray());
        var key = first.GetProperty("key").GetString()!; var digest = first.GetProperty("digest").GetString()!;
        var next = first.GetProperty("nextAfter").GetString()!;
        // the result of the newest booking (on the SECOND page) is recorded between the two pages
        var pass = await Decide(fl.SupA, b[3], 1, Decisions.ReworkPass, "synthetic: passed");
        Assert.True(pass.Status == HttpStatusCode.OK, pass.ToString());
        var page2 = Assert.Single((await Get(fl.SupA, $"{day}&rowKey={Uri.EscapeDataString(key)}&after={Uri.EscapeDataString(next)}")).Body.GetProperty("rows").EnumerateArray());
        var card = page2.GetProperty("entries").EnumerateArray().Single(e => e.GetProperty("submissionId").GetGuid() == b[3]);
        Assert.Equal((SubmissionStatus.Submitted, 1, Decisions.ReworkPass), (card.GetProperty("status").GetString(), card.GetProperty("version").GetInt32(), card.GetProperty("reworkOutcome").GetString()));
        Assert.NotEqual(digest, page2.GetProperty("digest").GetString());                // the screen sees the row changed
        var again = Assert.Single((await Get(fl.SupA, day)).Body.GetProperty("rows").EnumerateArray());
        Assert.Equal(page2.GetProperty("digest").GetString(), again.GetProperty("digest").GetString());   // the same on every page
    }

    /// <summary>
    /// Astra R76 M3: a shift cover granted to the reader between two SQL pages adds bookings to the later pages. The read's stamp now
    /// includes the reader's covers (and the scope is decided once per attempt), so the range is read again, whole: the answer holds
    /// every booking of both covered shifts, each once. R76 stamped the register's days only and answered the mixture.
    /// </summary>
    [Fact]
    public async Task R77_M3_a_cover_granted_between_pages_reads_the_range_again()
    {
        var D = new DateOnly(2035, 7, 4);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "1", ["Register:ReviewRows:RowPage"] = "50" };
        await using var fl = await FloorAsync(D, "R77C", levels: 2, extra: small);
        var alt = await F.CreateUserAsync("Supervisor", "PRE");
        var altC = ClientFor(fl.App, await F.LoginAsync(alt.Username, alt.Password));
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        var a = new List<Guid>();
        for (var k = 0; k < 2; k++) { a.Add(await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1))); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        fl.Clock.Now = fl.Clock.Now.AddHours(8);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "B", fl.G1)).Status);
        var bs = new List<Guid>();
        for (var k = 0; k < 2; k++) { bs.Add(await Punch(fl.OpG, "GDC-CAST", D, "B", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1))); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        async Task Cover(string shift) => Assert.Equal(HttpStatusCode.OK, (await Read(await fl.SupA.PostAsJsonAsync("/api/register/shifts/cover", new { shopId = fl.Gdc, productionDate = D, shiftCode = shift, userId = alt.Id }))).Status);
        await Cover("A");
        var day = $"/api/register/review/rows?shopId={fl.Gdc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        var onlyA = await Get(altC, day);
        Assert.True(onlyA.Status == HttpStatusCode.OK, onlyA.ToString());
        Assert.Equal(a.Order(), R76Rows(onlyA).Select(g => g.Id).Order());

        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var seen = new List<(int Attempt, int Page)>();
        var granted = false;
        hook.RowsBetweenPages = async (attempt, page) =>
        {
            seen.Add((attempt, page));
            if (granted || attempt != 1 || page != 1) return;
            granted = true;
            await Cover("B");
        };
        Res both;
        try { both = await Get(altC, day); } finally { hook.RowsBetweenPages = null; }
        Assert.True(both.Status == HttpStatusCode.OK, both.ToString());
        Assert.Contains(seen, s => s.Attempt == 2);                                          // read again after the cover
        var got = R76Rows(both).Select(g => g.Id).ToList();
        Assert.Equal(a.Concat(bs).Order(), got.Order());                                     // every booking of A and B, each once
        Assert.Equal(4, both.Body.GetProperty("bookings").GetInt32());
    }

    /// <summary>
    /// Astra R76 M3: a booking made in ANOTHER shop while a range of this shop is read does not make the read start again (it changes
    /// nothing this reader sees). R76's stamp covered every shop of the days, so unrelated activity read the range again and, kept up,
    /// refused it with 503 rows_changing.
    /// </summary>
    [Fact]
    public async Task R77_M3_a_booking_in_an_unrelated_shop_does_not_read_the_range_again()
    {
        var D = new DateOnly(2035, 7, 5);
        var small = new Dictionary<string, string?> { ["Register:ReviewRows:ReadPage"] = "1", ["Register:ReviewRows:RowPage"] = "50" };
        await using var fl = await FloorAsync(D, "R77U", levels: 2, plantPunch: true, extra: small);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        for (var k = 0; k < 3; k++) { await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1)); fl.Clock.Now = fl.Clock.Now.AddSeconds(1); }
        var hook = fl.App.Services.GetRequiredService<RegisterReadHook>();
        var seen = new List<(int Attempt, int Page)>();
        hook.RowsBetweenPages = async (attempt, page) =>
        {
            seen.Add((attempt, page));
            if (page == 1) await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
        };
        var day = $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}";
        Res res;
        try { res = await Get(fl.SupA, day); } finally { hook.RowsBetweenPages = null; }
        Assert.True(res.Status == HttpStatusCode.OK, res.ToString());
        Assert.DoesNotContain(seen, s => s.Attempt == 2);                                    // read once
        Assert.Equal(3, R76Rows(res).Count);
    }
}
