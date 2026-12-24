using Quality.Core.Analysis;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R127, after the independent review: the cases in which two outputs of one month could state different figures. Synthetic data only; the
/// expected figures are worked out by hand.</summary>
public class RegisterR127ReviewTests
{
    static readonly ModelInfo[] Models = [new(1, "SYN-A", true, [new(11, 1, "1", true), new(12, 1, "2", true)])];
    static readonly Dictionary<int, string> Machines = new() { { 1, "SYN-M1" }, { 2, "SYN-M2" } };
    static readonly DateTime T0 = new(2036, 9, 20, 3, 0, 0, DateTimeKind.Utc);
    static readonly DefectOption[] Options = [new(1, "GDC", "Casting", null, "SYN", 1, "GDC Stage", "F", false, null), new(3, "MC", "Setting", null, "SETTING", 1, "Machine shop MR", "E", false, null),
        new(4, "MC", "MR", null, "SYN", 2, "Machine shop MR", "F", false, null), new(5, "MC", "CRAM", null, "SYN", 1, "Machine shop CRAM", "E", false, null), new(6, "PT", "CRAM", null, "SYN", 1, "PT", "E", false, null), new(7, "FI", "CRAM", null, "SYN", 1, "FI", "E", false, null)];

    static (PostedFact Fact, string Stage) Entry(string kind, string stage, int day, RegisterPayload p) => (new(Guid.NewGuid(), kind, stage is Stages.Gdc or Stages.PostOps ? 1 : 2, new(2036, 9, day), "S1", p, T0), stage);
    static (PostedFact Fact, string Stage) Cast(int? n, int day = 1, int die = 11) => Entry(RegisterKinds.Production, Stages.Gdc, day, new() { MachineId = 1, ModelId = 1, DieId = die, CastingCell = "C1", Produced = n });
    static (PostedFact Fact, string Stage) Mc(int n, int day = 1, bool gross = true) => Entry(RegisterKinds.Production, Stages.Machining, day, new() { MachineId = 2, ModelId = 1, Produced = n, GrossMachining = gross ? true : null });
    static (PostedFact Fact, string Stage) Loss(string stage, string category, int n, int day = 1, string defect = "SYN", int die = 11) => Entry(RegisterKinds.Rejection, stage, day, new() { MachineId = stage == Stages.Machining ? 2 : 1,
        ModelId = 1, DieId = die, Category = category, DetectionStage = stage, Defect = category is RejectCategory.WarmUp or RejectCategory.Setting ? null : defect, Quantity = n });

    static ManagementReport Report((PostedFact Fact, string Stage)[] rows, ModelInfo[]? models = null, DefectOption[]? catalogue = null)
    {
        var r = ManagementReport.Build("2036-09", "S1+S2", true, T0, T0.AddDays(1), rows.Where(x => x.Stage == Stages.Machining).Select(x => x.Fact).ToArray(), [], models ?? Models, Machines, id => "SYN-C" + id, [], confirmedRules: true);
        r.AddExceptions([], (0, 0), 0);
        r.ApplyConfirmed(rows.Select(x => x.Fact).ToArray(), rows.ToDictionary(x => x.Fact.SubmissionId, x => x.Stage), models ?? Models, Machines, id => "SYN-C" + id, catalogue: catalogue);
        return r;
    }
    static ManagementTable Table(ManagementReport r, string name) => r.Tables.SelectMany(t => t.Breakdown.Prepend(t)).Single(t => t.Name == name);
    static (long?, long?, decimal?) Rate(ManagementReport r, string measure) { var x = Table(r, ManagementReport.Calculation).Rows.Single(x => Equals(x[1], measure)); return ((long?)x[2], (long?)x[3], (decimal?)x[4]); }
    static DprMonth Month((PostedFact Fact, string Stage)[] rows) => RegisterDpr.ForLayout(RegisterDpr.Build("2036-09", rows.Select(x => x.Fact).ToArray(), rows.Select(x => x.Fact.ProductionDate).ToHashSet(),
        new HashSet<int> { 1 }, new HashSet<int> { 2 }, _ => "SYN-A"), DprLayout.FromOptions(Options));

    /// <summary>The month deducts every setting wheel once. The DPR total and the management report state the same production and the same rates, and
    /// the DPR says why its days do not add up to it.</summary>
    [Theory]
    [InlineData(5, 95, 5.26, 4.21)]    // the second day: 5 machined and 10 used for setting
    [InlineData(null, 90, 5.56, 4.44)] // the second day: 10 used for setting and no count
    [InlineData(0, 90, 5.56, 4.44)]    // the second day: stopped, a count of 0, and 10 used for setting
    [InlineData(-1, null, null, null)] // the second day has a count without setting taken apart: the two cannot be added
    public void The_dpr_total_and_the_management_report_have_the_same_machining_production(int? second, int? production, double? mr, double? cram)
    {
        var rows = new List<(PostedFact, string)> { Cast(1000), Mc(100), Loss(Stages.Machining, RejectCategory.MR, 5), Loss(Stages.Machining, RejectCategory.CRAM, 4), Loss(Stages.Machining, RejectCategory.Setting, 10, 2) };
        if (second is int n) rows.Add(n >= 0 ? Mc(n, 2) : Mc(100, 2, gross: false));
        var all = rows.ToArray(); var report = Report(all); var month = Month(all); var layout = DprLayout.FromOptions(Options);
        Assert.Equal((5L, (long?)production, (decimal?)mr), Rate(report, "Actual MR")); Assert.Equal((4L, (long?)production, (decimal?)cram), Rate(report, "Overall CRAM"));

        var (file, notes, problems) = DprWorkbook.Write(month, layout, "Synthetic test", profile: DprProfile.StageWise); Assert.Empty(problems);
        var book = Xlsx.Read(new MemoryStream(file)); var trends = book.Sheet(DprSheets.Trends); const int total = 75;
        double? Percent(object? v) => v is double d ? Math.Round(100 * d, 2, MidpointRounding.AwayFromZero) : null;
        Assert.Equal("Total", trends[total, 0]); Assert.Equal((double?)production, trends[total, 6] as double?); Assert.Equal((mr, cram), (Percent(trends[total, 8]), Percent(trends[total, 11]))); Assert.Equal(10d, trends[total, 18]);
        var sheet = book.Sheet(DprProfile.CramDays); var last = Enumerable.Range(3, 5).Single(r => Equals(sheet[r, 0], "Total"));
        Assert.Equal(((double?)production, cram), (sheet[last, 1] as double?, Percent(sheet[last, 9])));
        Assert.Contains(notes, x => x.StartsWith("Machining production without setting:", StringComparison.Ordinal) && (production is null ? x.Contains("no total", StringComparison.Ordinal) : x.Contains("2 Sep (10)", StringComparison.Ordinal)));

        // the workbook reads back without a failed check, and the reader says the same
        var back = DprWorkbook.Read(book, layout); Assert.Empty(back.Controls); Assert.Empty(DprReconcile.Compare(month, back).Lines.Where(l => l.Status != "Agree" && l is not { Register: 0, Sheet: null }));   // no CRAM on a day without a count: 0 here, blank there
        if (production is not null) Assert.Contains(back.Notes, x => x.Contains("2 Sep", StringComparison.Ordinal));
    }

    [Fact]
    public void A_wrong_machining_total_is_still_a_failed_check()
    {
        var all = new[] { Cast(1000), Mc(100), Mc(50, 2) }; var layout = DprLayout.FromOptions(Options);
        var month = Month(all) with { Official = (1000, 140) };   // no setting anywhere, so nothing explains the ten wheels
        var back = DprWorkbook.Read(Xlsx.Read(new MemoryStream(DprWorkbook.Write(month, layout, "Synthetic test", profile: DprProfile.StageWise).File)), layout);
        Assert.Contains(back.Controls, c => c.Where == "Rej. Trends!G76" && c.What.Contains("not the sum of the days", StringComparison.Ordinal));
    }

    /// <summary>Ten setting wheels without a count explain a total between 90 and 100, and nothing else.</summary>
    [Theory]
    [InlineData(90, true)]
    [InlineData(89, false)]
    [InlineData(101, false)]
    [InlineData(1, false)]
    [InlineData(9000, false)]
    public void Uncovered_setting_explains_no_more_than_its_own_wheels(int total, bool passes)
    {
        var layout = DprLayout.FromOptions(Options); var month = Month([Cast(1000), Mc(100), Loss(Stages.Machining, RejectCategory.Setting, 10, 2)]) with { Official = (1000, total) };
        var back = DprWorkbook.Read(Xlsx.Read(new MemoryStream(DprWorkbook.Write(month, layout, "Synthetic test", profile: DprProfile.StageWise).File)), layout);
        Assert.Equal(passes, !back.Controls.Any(c => c.Where == "Rej. Trends!G76")); Assert.Equal(passes, back.Controls.Count == 0);
    }

    [Fact]
    public void The_dashboard_has_no_plant_rate_when_a_casting_count_has_no_number()
    {
        (PostedFact, string)[] rows = [Cast(1000), Mc(500), Loss(Stages.Machining, RejectCategory.MR, 5), Loss(Stages.Machining, RejectCategory.CRAM, 4), Cast(null, 2), Loss(Stages.Gdc, RejectCategory.Casting, 5, 2)];
        Assert.Equal((14L, null, null), Rate(Report(rows), "Plant rejection"));
        var set = new StoredAnalysisDataset(Guid.NewGuid(), RegisterAnalysis.Bundle(Month(rows), ["GDC"], "Synthetic test"), DateTime.UnixEpoch, 1, new Dictionary<string, int>());
        var c = AnalysisCalculator.CastingLoss(set, new(2036, 9, 1), new(2036, 9, 30));
        Assert.Equal((14L, null, null), (c.PlantRejects, c.PlantRate, c.PlantCrRate)); Assert.Contains(c.Header.Missing, x => x.Contains("no number: 2 Sep", StringComparison.Ordinal));
        c = AnalysisCalculator.CastingLoss(set, new(2036, 9, 1), new(2036, 9, 1)); Assert.Equal(0.009, c.PlantRate);   // the first day alone is complete
    }

    /// <summary>1000 cast and 25 rejects on the first day, 15 rejects and no count on the second: 40 ÷ 1000, as the management report.</summary>
    [Fact]
    public void The_dashboard_states_the_plant_figure_of_the_management_report()
    {
        (PostedFact, string)[] rows = [Cast(1000), Mc(500), Loss(Stages.Gdc, RejectCategory.Casting, 20), Loss(Stages.Machining, RejectCategory.Setting, 25), Loss(Stages.Final, RejectCategory.CRAM, 5),
            Loss(Stages.Gdc, RejectCategory.Casting, 10, 2), Loss(Stages.PreTreatment, RejectCategory.CRAM, 5, 2)];
        var report = Report(rows); Assert.Equal((40L, 1000L, 4.00m), Rate(report, "Plant rejection")); Assert.Equal((30L, 1000L, 3.00m), Rate(report, "Consolidated CR"));
        var set = new StoredAnalysisDataset(Guid.NewGuid(), RegisterAnalysis.Bundle(Month(rows), ["GDC"], "Synthetic test"), DateTime.UnixEpoch, 1, new Dictionary<string, int>());
        var c = AnalysisCalculator.CastingLoss(set, new(2036, 9, 1), new(2036, 9, 30));
        Assert.Equal((40L, 1000L, 0.04, 0.03), (c.PlantRejects, c.PlantProduction, c.PlantRate, c.PlantCrRate));
        Assert.Equal((25L, 1000L, 0.025), (c.OverallRejectsInRate, c.OverallGdcInRate, c.OverallRate)); Assert.Equal(new DateOnly(2036, 9, 2), Assert.Single(c.MissingCountDays));
    }

    [Fact]
    public void A_cavity_named_unreadable_is_a_cavity_like_any_other()
    {
        var r = Report([Cast(100), Loss(Stages.Gdc, RejectCategory.Casting, 1)], [new(1, "SYN-A", true, [new(11, 1, "Unreadable", true)])]);
        Assert.Equal("Unreadable", Assert.Single(Table(r, "Bookings behind cavity rejection").Rows)[1]);
    }

    [Fact]
    public void A_defect_named_like_the_last_column_is_counted_once()
    {
        List<(PostedFact, string)> rows = [Cast(1000), Loss(Stages.Gdc, RejectCategory.Casting, 7, defect: DieWiseReport.Other)];
        for (var i = 0; i < 30; i++) rows.Add(Loss(Stages.Gdc, RejectCategory.Casting, 1, defect: "SYN " + i.ToString("00")));
        var g = Xlsx.Read(new MemoryStream(Report([.. rows], catalogue: [new(1, "GDC", "Casting", null, DieWiseReport.Other, 1, "", "", false, null)]).Workbook())).Sheet(DieWiseReport.SheetName);
        var columns = Enumerable.Range(DieWiseReport.CastingFirst, DieWiseReport.CastingLast - DieWiseReport.CastingFirst + 1).ToArray();
        Assert.Single(columns, c => Equals(g[DieWiseReport.FirstRow - 1, c], DieWiseReport.Other));
        Assert.Equal((37d, 37d), (columns.Sum(c => g[DieWiseReport.FirstRow, c] as double? ?? 0), (double)g[DieWiseReport.FirstRow, DieWiseReport.CastingTotalAt]!));
    }

    /// <summary>Third review, 9: names that differ in case only have a column each, and each reject is in one of them.</summary>
    [Fact]
    public void Two_names_that_differ_in_case_are_counted_once_on_the_cavity_sheet()
    {
        var g = Xlsx.Read(new MemoryStream(Report([Cast(1000), Loss(Stages.Gdc, RejectCategory.Casting, 3, defect: "Syn foo"), Loss(Stages.Gdc, RejectCategory.Casting, 4, defect: "SYN FOO")]).Workbook())).Sheet(DieWiseReport.SheetName);
        var columns = Enumerable.Range(DieWiseReport.CastingFirst, DieWiseReport.CastingLast - DieWiseReport.CastingFirst + 1).ToArray(); double At(int row, string head) => columns.Where(c => Equals(g[DieWiseReport.FirstRow - 1, c], head)).Sum(c => g[row, c] as double? ?? 0);
        Assert.Equal((3d, 4d), (At(DieWiseReport.FirstRow, "Syn foo"), At(DieWiseReport.FirstRow, "SYN FOO")));
        Assert.Equal((7d, 7d), (columns.Sum(c => g[DieWiseReport.FirstRow, c] as double? ?? 0), (double)g[DieWiseReport.FirstRow, DieWiseReport.CastingTotalAt]!));
    }

    [Fact]
    public void A_count_without_a_number_gives_no_total_in_the_report_and_on_the_cavity_sheet()
    {
        var r = Report([Cast(null), Cast(100, 2), Cast(200, 2, 12), Loss(Stages.Gdc, RejectCategory.Casting, 2, 2)]);
        Assert.Equal((2L, null, null), Rate(r, "Consolidated CR"));
        var g = Xlsx.Read(new MemoryStream(r.Workbook())).Sheet(DieWiseReport.SheetName); int row = DieWiseReport.FirstRow;
        Assert.Null(g[row, 2]); Assert.Null(g[row, DieWiseReport.RateAt]); Assert.Equal("Missing production", g[row, DieWiseReport.RateAt + 2]);
        Assert.Equal(200d, g[row + 1, 2]); Assert.Equal("Total", g[row + 2, 0]); Assert.Null(g[row + 2, 2]); Assert.Null(g[row + 2, DieWiseReport.RateAt]);
    }

    [Theory]
    [InlineData(6, "Machining production excluding setting wheels", true)]
    [InlineData(6, "Actual machining production", true)]
    [InlineData(18, "Actual setting wheels", true)]
    [InlineData(6, "Gross machining production", false)]
    [InlineData(6, "Machining production including setting", false)]
    [InlineData(18, "Setting %", false)]
    public void The_plants_own_headings_are_known_and_a_gross_count_is_not(int column, string heading, bool known) => Assert.Equal(known, DprProfile.Counted[column].Head.IsMatch(heading));
}
