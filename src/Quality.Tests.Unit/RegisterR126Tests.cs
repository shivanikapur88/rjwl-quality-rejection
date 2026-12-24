using System.IO.Compression;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R126 (Astra R125 M2, L1). Rejects found on a day without a production count: said at every stage and in the summary, with the
/// bookings, while every figure stays as it was. Synthetic data only; the expected figures are written out by hand.</summary>
public class RegisterR126Tests
{
    static readonly string[] Stage5 = [Stages.Gdc, Stages.Machining, Stages.PostOps, Stages.PreTreatment, Stages.Final];
    static readonly ModelInfo[] Models = [new(1, "SYN-A", true, [new(11, 1, "1", true), new(12, 1, "2", true)]), new(2, "SYN-B", true, [new(21, 2, "1", true)])];
    static readonly Dictionary<int, string> Machines = new() { { 1, "SYN-M1" }, { 2, "SYN-M2" } };
    const string Named = "Rejects on days without a count", Label = "No count on some days";

    static ManagementReport Report(params (PostedFact Fact, string Stage)[] rows)
    {
        var r = ManagementReport.Build("2036-09", "S1+S2", true, DateTime.UnixEpoch, DateTime.UnixEpoch.AddDays(1),
            rows.Where(x => x.Stage == Stages.Machining).Select(x => x.Fact).ToArray(), [], Models, Machines, id => "SYN-C" + id, [], confirmedRules: true);
        r.AddExceptions([], (0, 0), 0);
        r.ApplyConfirmed(rows.Select(x => x.Fact).ToArray(), rows.ToDictionary(x => x.Fact.SubmissionId, x => x.Stage), Models, Machines, id => "SYN-C" + id);
        return r;
    }
    static IEnumerable<ManagementTable> All(ManagementReport r) => r.Tables.SelectMany(t => t.Breakdown.Prepend(t));
    static ManagementTable Table(ManagementReport r, string name) => All(r).Single(t => t.Name == name);
    static string State(ManagementReport r, string check) => (string)Table(r, "Data completeness").Rows.Single(x => Equals(x[0], check))[1]!;
    static object?[] StageRow(ManagementReport r, string stage) => Table(r, "Stage performance").Rows.Single(x => Equals(x[0], stage));
    static (PostedFact Fact, string) Cast(int n, int day = 1, int die = 11, int model = 1) => RegisterR124Tests.Cast(n, day, die: die, model: model);
    static (PostedFact Fact, string) Mc(int n, int day = 1, int model = 1) => RegisterR124Tests.Mc(n, day, model: model);
    static (PostedFact Fact, string) Loss(string stage, int n, int day = 1, int die = 11, int model = 1, string? category = null) => RegisterR124Tests.Loss(stage,
        category ?? (stage == Stages.Machining ? RejectCategory.MR : stage is Stages.Gdc or Stages.PostOps ? RejectCategory.Casting : RejectCategory.CRAM), n, day, die: die, model: model);

    [Theory]
    [InlineData(Stages.Gdc)]
    [InlineData(Stages.Machining)]
    [InlineData(Stages.PostOps)]
    [InlineData(Stages.PreTreatment)]
    [InlineData(Stages.Final)]
    public void A_reject_on_a_day_without_a_count_is_in_the_summary_with_its_booking(string stage)
    {
        var late = Loss(stage, 1, day: 2); var r = Report(Cast(200), Mc(200), Loss(stage, 1), late);
        Assert.Equal(("Review required", "Incomplete"), (State(r, "Exceptions"), State(r, "Production on reject days")));
        var row = Assert.Single(Table(r, Named).Rows);
        Assert.Equal(new object?[] { "2036-09-02", late.Fact.ShiftCode, stage, "SYN-A / 1", late.Fact.Payload.Category, 1, "No count that day", late.Fact.SubmissionId.ToString() }, row);
        // the figures are as before: 2 of 200; only the state beside them changed
        var figures = StageRow(r, stage); Assert.Equal((2L, 200L, 1.00m), ((long)figures[1]!, (long)figures[2]!, (decimal)figures[4]!));
        Assert.Equal(stage is Stages.Gdc or Stages.Machining ? "Missing production" : Label, figures[5]);   // GDC and MC have their own count, and it is missing
        Assert.Equal(figures[5], Table(r, stage + " | Approved counts").Rows.Single(x => x[0] is "Model")[^1]);
        Assert.Contains("Rejects on days without a count", Text(r));
    }

    /// <summary>The screen, the PDF (printed from the screen) and Excel all read the same tables; this is the Excel text.</summary>
    static string Text(ManagementReport r)
    {
        using var zip = new ZipArchive(new MemoryStream(r.Workbook()));
        return string.Concat(zip.Entries.Where(e => e.FullName.EndsWith(".xml", StringComparison.Ordinal)).Select(e => { using var s = new StreamReader(e.Open()); return s.ReadToEnd(); }));
    }

    [Fact]
    public void Nothing_is_said_when_every_reject_has_a_count_that_day_or_is_warm_up()
    {
        (PostedFact, string)[] full = [Cast(200), Mc(200), .. Stage5.Select(s => Loss(s, 1))];
        var r = Report(full); Assert.Equal(("Clear", "Recorded"), (State(r, "Exceptions"), State(r, "Production on reject days"))); Assert.Empty(Table(r, Named).Rows);
        // warm-up is kept apart by the analysis on purpose; on a counted day it is no exception
        r = Report([.. full, Loss(Stages.Gdc, 3, category: RejectCategory.WarmUp)]);
        Assert.Equal("Clear", State(r, "Exceptions")); Assert.Empty(Table(r, Named).Rows); Assert.Contains(Table(r, "Rejects outside the analysis rate").Rows, x => x[6] is "Warm-up shown apart");
        Assert.Equal("No entries", State(Report(Cast(200), Mc(200)), "Production on reject days"));
    }

    [Fact]
    public void A_count_that_cannot_be_used_is_not_called_absent()
    {
        var hit = Loss(Stages.PreTreatment, 1, day: 2);
        var r = Report(Mc(200), Mc(4, day: 2), Loss(Stages.Machining, 9, day: 2, category: RejectCategory.Setting), hit);
        var row = Table(r, Named).Rows.Single(x => (string)x[^1]! == hit.Fact.SubmissionId.ToString());
        Assert.Equal("No usable count that day", row[6]); Assert.Contains("Check deductions", (string)StageRow(r, Stages.PreTreatment)[5]!); Assert.DoesNotContain(Label, (string)StageRow(r, Stages.PreTreatment)[5]!);
    }

    [Fact]
    public void One_models_count_never_hides_the_missing_day_of_another()
    {
        var hidden = Loss(Stages.PostOps, 2, day: 2); var r = Report(Cast(200), Cast(300, day: 2, die: 21, model: 2), hidden, Loss(Stages.PostOps, 1, day: 2, die: 21, model: 2));
        var part = Table(r, "PO | Approved counts").Rows; string Of(string model) => (string)part.Single(x => x[0] is "Model" && (string)x[1]! == model)[^1]!;
        Assert.Equal((Label, "Recorded", Label), (Of("SYN-A"), Of("SYN-B"), (string)StageRow(r, Stages.PostOps)[5]!));
        Assert.Equal(hidden.Fact.SubmissionId.ToString(), Assert.Single(Table(r, Named).Rows)[^1]);
    }

    [Fact]
    public void A_long_list_is_cut_in_the_summary_and_says_so()
    {
        var late = Enumerable.Range(0, ManagementReport.MissingDayShown + 5).Select(_ => Loss(Stages.Final, 2, day: 2)).ToArray(); var r = Report([Cast(200), Mc(200), .. late]);
        var t = Table(r, Named); Assert.Equal(ManagementReport.MissingDayShown + 1, t.Rows.Count);
        Assert.Equal((10L, "5 more bookings. See Rejects outside the analysis rate."), ((long)t.Rows[^1][5]!, (string)t.Rows[^1][6]!));
        Assert.Equal(late.Length, Table(r, "Rejects outside the analysis rate").Rows.Count);
    }

    /// <summary>200 random months against a calculation made here: the rejects named are exactly those without a usable count of their model that day,
    /// and Clear is never said beside one.</summary>
    [Fact]
    public void The_rejects_named_are_exactly_those_without_a_count_that_day()
    {
        var random = new Random(126); int with = 0, without = 0;
        for (int i = 0; i < 200; i++)
        {
            var rows = new List<(PostedFact Fact, string Stage)>(); var counted = new HashSet<(bool Cast, int Model, int Day)>(); var expected = new List<string>();
            for (int day = 1; day <= 4; day++)
                foreach (var (model, die) in new[] { (1, 11), (2, 21) })
                {
                    if (random.Next(20) > 0) { rows.Add(Cast(100 + random.Next(80), day, die, model)); counted.Add((true, model, day)); }
                    if (random.Next(20) > 0) { rows.Add(Mc(100 + random.Next(80), day, model)); counted.Add((false, model, day)); }
                    foreach (var stage in Stage5)
                        if (random.Next(4) == 0) { var x = Loss(stage, 1 + random.Next(3), day, die, model); rows.Add(x); if (!counted.Contains((stage is Stages.Gdc or Stages.PostOps, model, day))) expected.Add(x.Fact.SubmissionId.ToString()); }
                }
            var r = Report([.. rows]); var named = Table(r, "Rejects outside the analysis rate").Rows.Select(x => (string)x[^1]!).ToArray();
            Assert.Equal(expected.Order(StringComparer.Ordinal), named.Order(StringComparer.Ordinal));
            if (expected.Count > 0) { with++; Assert.Equal("Review required", State(r, "Exceptions")); Assert.Equal(Math.Min(expected.Count, ManagementReport.MissingDayShown), Table(r, Named).Rows.Count(x => x[0] != null)); }
            else { without++; Assert.Empty(Table(r, Named).Rows); }
        }
        Assert.True(with > 30 && without > 30, $"{with} with, {without} without");
    }
}
