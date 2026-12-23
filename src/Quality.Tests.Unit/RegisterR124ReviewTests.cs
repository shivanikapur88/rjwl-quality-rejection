using System.IO.Compression;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R124, findings of the independent review of the round. Synthetic data only; every expected figure is written out by hand.</summary>
public class RegisterR124ReviewTests
{
    static readonly ModelInfo[] Models = [new(1, "SYN-A", true, [new(11, 1, "1", true)]), new(2, "SYN-B", true, [new(21, 2, "1", true)])];
    static readonly Dictionary<int, string> Machines = new() { { 1, "SYN-M1" }, { 2, "SYN-M2" } };
    static readonly DateOnly D = new(2036, 9, 1);

    /// <summary>The calls in the order the server makes them.</summary>
    static ManagementReport Report(params (PostedFact Fact, string Stage)[] rows)
    {
        var facts = rows.Select(r => r.Fact).ToArray();
        var r = ManagementReport.Build("2036-09", "S1+S2", true, DateTime.UnixEpoch, DateTime.UnixEpoch.AddDays(1),
            rows.Where(x => x.Stage == Stages.Machining).Select(x => x.Fact).ToArray(), [], Models, Machines, id => "SYN-C" + id, [], confirmedRules: true);
        r.AddExceptions([], (0, 0), 0);
        r.ApplyConfirmed(facts, rows.ToDictionary(x => x.Fact.SubmissionId, x => x.Stage), Models, Machines, id => "SYN-C" + id);
        return r;
    }
    static ManagementTable Table(ManagementReport r, string name) => r.Tables.Concat(r.Tables.SelectMany(t => t.Breakdown)).Single(t => t.Name == name);
    static string Summary(ManagementReport r) => (string)Table(r, "Data completeness").Rows.Single(x => x[0] is "Exceptions")[1]!;

    [Fact]
    public void Setting_that_uses_the_whole_count_is_said_in_every_table_of_the_month()
    {
        // 4 counted, 4 setting, and a casting reject found on the same machine and shift: nothing is left to rate and the count needs a check
        var cram = RegisterR124Tests.Loss(Stages.Machining, RejectCategory.CRAM, 1);
        (PostedFact, string)[] rows = [RegisterR124Tests.Mc(4), RegisterR124Tests.Loss(Stages.Machining, RejectCategory.Setting, 4), cram];
        var r = Report(rows);
        Assert.Equal("Check deductions", Table(r, "Stage performance").Rows.Single(x => x[0] is "MC")[^1]);
        Assert.Equal(["Check deductions", "Check deductions"], Table(r, "Shift comparison").Rows.Select(x => x[^1]));
        foreach (var t in new[] { "Daily", "Model", "Customer", "Machine" }.SelectMany(n => r.Tables.Concat(r.Tables.SelectMany(x => x.Breakdown)).Where(x => x.Name.StartsWith(n, StringComparison.Ordinal) && x.Columns.Contains("Coverage"))))
            Assert.All(t.Rows, x => Assert.Equal("Check deductions", x[t.Columns.ToList().IndexOf("Coverage")]));
        Assert.Equal("Review required", Summary(r));
        // the casting reject is part of the question, so its booking is named with the others
        Assert.Equal(rows.Select(x => x.Item1.SubmissionId.ToString()).Order(), Table(r, "Bookings behind production checks").Rows.Select(x => x.Select(v => v?.ToString()).Single(v => Guid.TryParse(v, out _))!).Order());
        // the plant's machining sheet says the same
        using var zip = new ZipArchive(new MemoryStream(MachiningReview.Write("2036-09", "S1+S2", rows.Select(x => x.Item1).ToArray(), Models, new HashSet<int> { 2 }, id => "SYN-C" + id, true, confirmed: true)));
        Assert.Contains(zip.Entries, e => { using var t = new StreamReader(e.Open()); return t.ReadToEnd().Contains("Check deductions", StringComparison.Ordinal); });
        // without the casting reject the plant's sheet leaves the rate blank and no check is asked for
        Assert.Equal("Recorded", Table(Report(rows[0], rows[1]), "Stage performance").Rows.Single(x => x[0] is "MC")[^1]);
    }

    [Fact]
    public void The_summary_is_never_clear_while_another_stage_has_an_exception()
    {
        Assert.Equal("Clear", Summary(Report(RegisterR124Tests.Cast(100), RegisterR124Tests.Mc(100), RegisterR124Tests.Loss(Stages.Machining, RejectCategory.MR, 2))));
        // machining is in order; the casting reject has no casting count, and the PT reject has no machining of its model
        Assert.Equal("Review required", Summary(Report(RegisterR124Tests.Mc(100), RegisterR124Tests.Loss(Stages.Gdc, RejectCategory.Casting, 2))));
        Assert.Equal("Review required", Summary(Report(RegisterR124Tests.Cast(100), RegisterR124Tests.Mc(100), RegisterR124Tests.Loss("PT", RejectCategory.CRAM, 1, model: 2, die: 21))));
    }

    [Theory]
    [InlineData(200, 4, "MR: 6 / 196 = 3.06%")]
    [InlineData(4, 6, "setting above the production count")]
    [InlineData(null, 0, "production count missing")]
    public void The_months_rate_says_why_it_is_not_assessed(int? made, int setting, string says)
    {
        var rows = new List<PostedFact> { RegisterR124Tests.Loss(Stages.Machining, RejectCategory.MR, 6).Item1 };
        if (made is int m) rows.Add(RegisterR124Tests.Mc(m).Item1);
        if (setting > 0) rows.Add(RegisterR124Tests.Loss(Stages.Machining, RejectCategory.Setting, setting).Item1);
        var text = RegisterRates.Period(rows, new HashSet<int> { 1 }, new HashSet<int> { 2 }).Single(r => r.Name == "MR").Text;
        Assert.Contains(says, text); if (setting == 6) Assert.DoesNotContain("missing", text);
    }

    [Theory]
    [InlineData(10, 15, 100, 95L)]     // model A: 15 setting of 10 made; model B 100: the day is 110 - 15
    [InlineData(null, 4, 200, 196L)]   // model A: 4 setting and no count; model B 200
    public void A_day_that_differs_from_its_model_rows_says_so(int? madeA, int setting, int madeB, long day)
    {
        PostedFact One(string kind, int? made, int? q, int model) => new(Guid.NewGuid(), kind, 2, D, "S1",
            new() { MachineId = 1, ModelId = model, Produced = made, GrossMachining = made == null ? null : true, Quantity = q, Category = q == null ? null : RejectCategory.Setting, DetectionStage = q == null ? null : Stages.Machining }, DateTime.UnixEpoch);
        var facts = new List<PostedFact> { One("Rejection", null, setting, 1), One("Production", madeB, null, 2) };
        if (madeA is int a) facts.Add(One("Production", a, null, 1));
        DprMonth Month(IReadOnlyList<PostedFact> f) => RegisterDpr.Build("2036-09", f, new HashSet<DateOnly> { D }, new HashSet<int> { 1 }, new HashSet<int> { 2 }, id => id == 1 ? "SYN-A" : "SYN-B");
        var m = Month(facts);
        Assert.Equal(day, (long)m.Days.Single().MachiningProduction!);
        var note = Assert.Single(m.Notes, n => n.Contains("SYN-A", StringComparison.Ordinal) && n.Contains($"{setting} setting wheels", StringComparison.Ordinal));
        Assert.StartsWith("1 Sep 2036", note);
        // a model that carries its own setting needs no note
        Assert.DoesNotContain(Month([One("Production", 200, null, 1), One("Rejection", null, 4, 1)]).Notes, n => n.Contains("setting wheels", StringComparison.Ordinal));
    }
}
