using System.Text.Json;
using Quality.Core.Analysis;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R128. Findings D7, D9, L13, L14, L17 and the size of the monthly report. Synthetic data.</summary>
public partial class RegisterR127ExamplesTests
{
    static ManagementReport Named(ManagementReport r) { r.NamePeople(new Dictionary<int, (string, string?)> { [1] = ("DEMO OPERATOR", null), [9] = ("DEMO PLANT HEAD", null) }); return r; }

    [Fact]
    public void R128_D7_a_die_without_a_casting_count_is_missing_and_never_zero()
    {
        static PostedFact F((string Stage, string Kind, RegisterPayload Payload, int Day, string Shift) e) => new(Guid.NewGuid(), e.Kind, e.Stage == Stages.Gdc ? 1 : 2, new(2036, 9, e.Day), e.Shift, e.Payload, DateTime.UnixEpoch);
        var rows = JsonSerializer.SerializeToElement(DieRules.FromFacts([F(P(Stages.Gdc, 2500)), F(R(Stages.Gdc, RejectCategory.Casting, 25)), F(P(Stages.Gdc, 0, die: 12)), F(R(Stages.Final, RejectCategory.CRAM, 4, die: 13)), F(P(Stages.Gdc, null, die: 14)), F(P(Stages.Gdc, 90, die: 14))],
            new HashSet<int> { 1 }, id => "die " + id), JsonSerializerOptions.Web).EnumerateArray().ToDictionary(x => x.GetProperty("die").GetString()!);
        Assert.Equal(("2500", 1.00m, "False"), (rows["die 11"].GetProperty("wheelsCast").ToString(), rows["die 11"].GetProperty("rate").GetDecimal(), rows["die 11"].GetProperty("provisional").ToString()));
        Assert.Equal(JsonValueKind.Null, rows["die 13"].GetProperty("wheelsCast").ValueKind); Assert.Equal(4, rows["die 13"].GetProperty("castingOriginRejects").GetInt32());   // no count
        Assert.Equal(JsonValueKind.Null, rows["die 14"].GetProperty("wheelsCast").ValueKind);   // one count without a number
        Assert.Equal("0", rows["die 12"].GetProperty("wheelsCast").ToString());                 // counted: nothing was cast
        Assert.All(new[] { "die 12", "die 13", "die 14" }, d => Assert.Equal((JsonValueKind.Null, true), (rows[d].GetProperty("rate").ValueKind, rows[d].GetProperty("provisional").GetBoolean())));
    }

    [Fact]
    public void R128_D9_people_are_named_and_every_time_is_plant_time()
    {
        var (all, stage) = Bookings(); var r = Report(all, stage, null);
        Assert.Equal([1, 9], r.People().Order());
        r.NamePeople(new Dictionary<int, (string, string?)> { [9] = ("SYN Head", "E9"), [4] = ("SYN Head", "E4") });   // two people of one name; user 1 has no account any more
        var tables = r.Tables.SelectMany(t => t.Breakdown.Prepend(t)).ToArray();
        foreach (var t in tables)
            foreach (var (column, i) in t.Columns.Select((c, i) => (c, i)))
            {
                Assert.False(column.Contains("UTC"), t.Name + ": " + column);
                if (column is "Authorised by" or "Approved by" or "Requested by") Assert.All(t.Rows, row => Assert.Contains(row[i], new object?[] { "SYN Head (E9)", "User 1" }));
            }
        Assert.Empty(r.People());
        // 02:30 UTC is 08:00 at the plant, in both lists and in the heading of every sheet
        Assert.Equal("2036-09-30 08:00:00", Table(r, "Effect of each approval on the official rate").Rows[0][0]); Assert.Equal("2036-09-30 08:00:00", Table(r, "All approved decisions since baseline").Rows[0][6]);
        var book = Xlsx.Read(new MemoryStream(r.Workbook())); var heading = book.Sheet("Executive summary").Text(2, 0);
        Assert.Contains("Baseline IST 2036-09-30 06:00", heading); Assert.Contains("Generated IST 2036-09-30 12:00", heading); Assert.DoesNotContain("UTC", heading);
        // every audit table names the original booking of each decision
        var known = all.Where(s => s.AmendsSubmissionId == null).Select(s => s.SubmissionId.ToString()).ToHashSet();
        foreach (var name in new[] { "Month-end adjustments", "Effect of each approval on the official rate", "Rejects outside the analysis rate", "Output exceptions", "Bookings behind production checks", "Bookings behind cavity rejection" })
            Assert.All(Table(r, name).Rows, row => Assert.Contains((string)row[Array.IndexOf(Table(r, name).Columns, "Booking")]!, known));
    }

    [Fact]
    public void R128_L14_a_daily_report_compares_the_day_with_the_day_before()
    {
        var (all, stage) = Bookings(); var facts = PostedView.ResolveStages(all).ToArray(); var before = new DateOnly(2036, 9, 27);   // nobody worked on the 28th
        long On(DateOnly d, string defect) => facts.Where(f => f.ProductionDate == d && f.Payload.Category == RejectCategory.MR && f.Payload.Defect == defect).Sum(f => (long)f.Payload.Quantity!);
        var t = Table(Report(all, stage, before), "Defect Pareto"); Assert.Equal("Previous day MR", t.Columns[^1]); Assert.NotEmpty(t.Rows);
        Assert.All(t.Rows, x => Assert.Equal(On(before.AddDays(-1), (string)x[0]!) is > 0 and var n ? n : null, x[5]));
        Assert.All(Table(Report(all, stage, Reviewed), "Defect Pareto").Rows, x => Assert.Null(x[5]));   // the day before the 29th had no shift: no figure, never the month's
        Assert.Equal("Prior MR", Table(Report(all, stage, null), "Defect Pareto").Columns[^1]);
    }

    [Fact]
    public void R128_L17_a_dataset_whose_quantities_cannot_be_added_up_is_refused_before_it_is_published()
    {
        DateOnly from = new(2036, 9, 1), to = new(2036, 9, 30);
        AnalysisBundle Of(int rows) => new() { Calculation = AnalysisBundle.Confirmed, Source = "Synthetic", PeriodFrom = from, PeriodTo = to, DataThrough = to, ShopCodes = ["GDC"],
            Register = [new RegisterDay { Date = from, GdcProduction = 100, WarmUp = 0, MrRegister = 0, CramMachining = 0, CramPt = 0, CramFinal = 0 }], StageDefects = [.. Enumerable.Range(0, rows).Select(i => new StageDefectRow { Date = from, Stage = AnalysisStages.Gdc, DefectClass = DefectClasses.CastingDefect, Defect = "SYN " + i, Sheet = "GDC Stage", Quantity = AnalysisValidator.MaxQuantity })] };
        Assert.Contains(AnalysisValidator.Validate(Of(300)), p => p.Table == "stageDefects" && p.Message.Contains("add up"));   // three thousand million: more than the screens can add
        var most = Of(100); Assert.Empty(AnalysisValidator.Validate(most));
        var ds = Stored(most); Assert.Equal(1_000_000_000, AnalysisCalculator.ModelDefect(ds, from, to, null, null, "count").TotalRejects);
        // what was accepted is always readable: every stage, with the parts of the register on top
        Assert.Equal(1_000_000_000, AnalysisCalculator.CastingLoss(ds, from, to).PlantRejects); AnalysisCalculator.Reconciliation(ds, from, null);
    }

    [Fact]
    public void R128_W10_the_screen_opens_the_report_without_its_long_lists_and_says_how_long_they_are()
    {
        var (all, stage) = Bookings(); var full = Report(all, stage, null); full.StampFrom(all); var screen = full.ForScreen();
        string Json(object o) => JsonSerializer.Serialize(o, JsonSerializerOptions.Web);
        Assert.Equal(full.Tables.Select(t => t.Name), screen.Tables.Select(t => t.Name)); Assert.Equal(full.Stamp, screen.Stamp);
        foreach (var (a, b) in full.Tables.Zip(screen.Tables))
        {
            Assert.Equal((a.Name, Json(a.Rows)), (b.Name, Json(b.Rows))); Assert.Equal(a.Breakdown.Count, b.Breakdown.Count);
            foreach (var (x, y) in a.Breakdown.Zip(b.Breakdown))
            {
                Assert.Equal((x.Name, string.Join('|', x.Columns)), (y.Name, string.Join('|', y.Columns)));
                if (x.Rows.Count > ManagementReport.ListShown && x.Name != "MR detail") Assert.Equal((x.Name, x.Rows.Count, 0), (y.Name, y.OmittedRows!.Value, y.Rows.Count)); else { Assert.Null(y.OmittedRows); Assert.Equal(Json(x.Rows), Json(y.Rows)); }
            }
        }
        Assert.Contains(screen.Tables.SelectMany(t => t.Breakdown), t => t.OmittedRows == 867);
        Assert.True(Json(screen).Length < Json(full).Length * 7 / 10); Assert.DoesNotContain("omittedRows", Json(full));
        // the same bookings give the same stamp in any order; a change of one does not
        var again = Report(all, stage, null); again.StampFrom(all.Reverse()); Assert.Equal(full.Stamp, again.Stamp);
        again.StampFrom(all.Select((s, i) => i == 5 ? s with { Status = SubmissionStatus.Voided } : s)); Assert.NotEqual(full.Stamp, again.Stamp);
        again.StampFrom(all.Skip(1)); Assert.NotEqual(full.Stamp, again.Stamp);
    }
}
