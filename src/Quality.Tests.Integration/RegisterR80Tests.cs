using System.Net;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>R80: the owner's review of R79 (synthetic rows only). This file uses only what R79 already had, so it runs against R79's
/// server for the before/after record.</summary>
public sealed partial class RegisterTests
{
    /// <summary>
    /// The owner's R79 review, 2: "up to 31 days" counts both ends. A range of 31 days (the first day and the 30 after it) is read by the
    /// review summary, the review rows, the resolve of chosen bookings and the sheet views; 32 days is refused with range_invalid by
    /// each. R79 refused only from 33 days (to − from &gt; 31), so 32 inclusive days were read. A day of its own (2036-01-10) and a
    /// booking of its own, so no other test's bookings change what it reads.
    /// </summary>
    [Fact]
    public async Task R80_a_range_is_up_to_31_days_counting_both_ends_on_every_review_and_sheet_read()
    {
        var D = new DateOnly(2036, 1, 10);
        await using var fl = await FloorAsync(D, "R80R", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var booked = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, R76Fault(fl.Model, 1));
        foreach (var (days, ok) in new[] { (31, true), (32, false), (1, true), (40, false) })
        {
            var to = D.AddDays(days - 1);
            var range = $"from={D:yyyy-MM-dd}&to={to:yyyy-MM-dd}";
            var reads = new (string What, Res R)[]
            {
                ("summary", await Get(fl.SupA, $"/api/register/review/summary?shopId={fl.Cnc}&{range}")),
                ("rows", await Get(fl.SupA, $"/api/register/review/rows?shopId={fl.Cnc}&{range}")),
                ("resolve", await Post(fl.SupA, "/api/register/review/rows/resolve", new { shopId = fl.Cnc, from = D, to, selected = new[] { booked } })),
                ("sheets", await Get(fl.Mgmt, $"/api/register/sheets/views?{range}")),
            };
            foreach (var (what, r) in reads)
            {
                if (ok) Assert.True(r.Status == HttpStatusCode.OK, $"{days} days, {what}: {r}");
                else Assert.True(r.Status == HttpStatusCode.BadRequest && r.Code == "range_invalid", $"{days} days, {what}: {r}");
            }
            if (ok)   // the booking of the first day is read at both lengths
                Assert.Contains(reads[2].R.Body.GetProperty("entries").EnumerateArray(), e => e.GetProperty("entry").GetProperty("submissionId").GetGuid() == booked);
        }
        // a range that ends before it starts is refused too (unchanged)
        Assert.Equal("range_invalid", (await Get(fl.SupA, $"/api/register/review/rows?shopId={fl.Cnc}&from={D:yyyy-MM-dd}&to={D.AddDays(-1):yyyy-MM-dd}")).Code);
    }
}
