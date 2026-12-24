using Quality.Core.Analysis;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R125. The findings of the independent review of R124. Synthetic data only; every expected figure is written out by hand.</summary>
public class RegisterR125Tests
{
    static readonly ModelInfo[] Models = [new(1, "SYN-A", true, [new(11, 1, "1", true), new(12, 1, "2", true)]), new(2, "SYN-B", true, [new(21, 2, "1", true)])];
    static readonly Dictionary<int, string> Machines = new() { { 1, "SYN-M1" }, { 2, "SYN-M2" } };
    static readonly string[] Issues = ["Missing production", "Check deductions", "Rejects at zero", "Conflicting counts", "Mixed basis", "No count on some days"];   // the last one since R126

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
    static object? At(ManagementTable t, object?[] row, string column) => row[Array.IndexOf(t.Columns, column)];
    static (PostedFact, string) Cast(int n, int day = 1, int die = 11, int model = 1) => RegisterR124Tests.Cast(n, day, die: die, model: model);
    static (PostedFact, string) Mc(int n, int day = 1, int model = 1) => RegisterR124Tests.Mc(n, day, model: model);
    static (PostedFact, string) Loss(string stage, int n, int day = 1, int die = 11, int model = 1, string? category = null) => RegisterR124Tests.Loss(stage,
        category ?? (stage == Stages.Machining ? RejectCategory.MR : stage is Stages.Gdc or Stages.PostOps ? RejectCategory.Casting : RejectCategory.CRAM), n, day, die: die, model: model);

    // ---- M1: the confirmed profile cannot be weakened by a setting ----

    static readonly RegisterOptions Confirmed = new(null, true, Enabled: true, ApprovalLevels: 2, ConfirmedRules: true, OneWheelPerPunchSetting: true,
        CavityRequiredSetting: true, MonthEndLockDays: 0, MonthEndHodDays: 2, CastingCells: ["SYN-A"]);

    [Fact]
    public void M1_the_confirmed_profile_starts_as_it_is_and_with_every_safeguard_written_out()
    {
        Assert.Null(Confirmed.MonthEndProblem());
        Assert.True(Confirmed.LeakNoRetest && Confirmed.OneWeldPerBooking && Confirmed.CastingDateAtMachining && Confirmed.CavityRequired && Confirmed.StageTraceability);
        Assert.Null((Confirmed with { LeakNoRetestSetting = true, OneWeldPerBookingSetting = true, CastingDateAtMachiningSetting = true }).MonthEndProblem());
    }

    [Theory]
    [InlineData("LeakNoRetest")]
    [InlineData("CavityRequired")]
    [InlineData("OneWeldPerBooking")]
    [InlineData("CastingDateAtMachining")]
    [InlineData("StageTraceability")]
    public void M1_no_setting_switches_a_confirmed_safeguard_off(string setting)
    {
        var weak = setting switch
        {
            "LeakNoRetest" => Confirmed with { LeakNoRetestSetting = false },
            "CavityRequired" => Confirmed with { CavityRequiredSetting = false },
            "OneWeldPerBooking" => Confirmed with { OneWeldPerBookingSetting = false },
            "CastingDateAtMachining" => Confirmed with { CastingDateAtMachiningSetting = false },
            _ => Confirmed with { StageTraceabilitySetting = false },
        };
        var problem = weak.MonthEndProblem();
        Assert.NotNull(problem); Assert.Contains("ConfirmedRules", problem); Assert.Contains(setting, problem);
        // the earlier profiles keep their own choice
        Assert.Null((weak with { ConfirmedRules = false, CastingCells = null }).MonthEndProblem());
    }

    // ---- M2: a cavity gap is never behind a summary that says Clear ----

    [Theory]
    [InlineData(Stages.Machining)]
    [InlineData(Stages.PostOps)]
    [InlineData(Stages.PreTreatment)]
    [InlineData(Stages.Final)]
    public void M2_a_reject_of_a_cavity_that_was_not_cast_is_in_the_summary_and_names_its_booking(string stage)
    {
        var loss = Loss(stage, 1, die: 12);                                       // cavity 2 of a model of which only cavity 1 was cast
        var r = Report(Cast(100), Mc(100), loss);
        var part = Table(r, stage + " | Approved counts");
        Assert.Contains("Missing production", (string)part.Rows.Single(x => x[0] is "Cavity" && x[1] is "SYN-A / 2")[^1]!);
        Assert.Equal(("Review required", "Incomplete"), (State(r, "Exceptions"), State(r, "Cavity production")));
        var t = Table(r, "Cavity source exceptions"); var row = Assert.Single(t.Rows);
        Assert.Equal((stage, "SYN-A / 2", 1, null, "Missing production", loss.Item1.SubmissionId.ToString()),
            ((string)At(t, row, "Stage")!, (string)At(t, row, "Model / cavity")!, (int)At(t, row, "Quantity")!, At(t, row, "Production"), (string)At(t, row, "Check")!, (string)At(t, row, "Booking")!));
    }

    [Fact]
    public void M2_more_rejects_than_wheels_cast_from_the_cavity_is_in_the_summary()
    {
        var one = Loss(Stages.PreTreatment, 30); var two = Loss(Stages.PreTreatment, 21, day: 2);
        var r = Report(Cast(50), Cast(150, die: 12), Mc(200), one, two);
        var row = Table(r, "PT | Approved counts").Rows.Single(x => x[0] is "Cavity" && x[1] is "SYN-A / 1");
        Assert.Equal((51L, 50L, 102.00m, "Check deductions"), ((long)row[2]!, (long)row[3]!, (decimal)row[4]!, (string)row[^1]!));
        Assert.Equal(("Review required", "Review required"), (State(r, "Exceptions"), State(r, "Cavity production")));
        var t = Table(r, "Cavity source exceptions");
        Assert.Equal([one.Item1.SubmissionId.ToString(), two.Item1.SubmissionId.ToString()], t.Rows.Select(x => (string)At(t, x, "Booking")!));
        Assert.All(t.Rows, x => Assert.Equal((50L, "Check deductions"), ((long)At(t, x, "Production")!, (string)At(t, x, "Check")!)));
    }

    [Fact]
    public void M2_a_month_in_order_still_says_clear()
    {
        var r = Report(Cast(100), Cast(100, die: 12), Mc(200), Loss(Stages.Machining, 2), Loss(Stages.PostOps, 1), Loss(Stages.PreTreatment, 3, die: 12), Loss(Stages.Final, 1), Loss(Stages.Gdc, 4));
        Assert.Equal(("Clear", "Recorded", "Recorded"), (State(r, "Exceptions"), State(r, "Casting production"), State(r, "Cavity production")));
        Assert.Empty(Table(r, "Cavity source exceptions").Rows);
        var none = Report(); Assert.Equal(("No entries", "No entries"), (State(none, "Casting production"), State(none, "Cavity production")));
    }

    /// <summary>300 random months: whenever any table shows a gap, the summary says so. No label can be added to a detail and be missed here.</summary>
    [Fact]
    public void M2_the_summary_agrees_with_every_table_for_any_mix_of_entries()
    {
        var random = new Random(125); int clear = 0, review = 0;
        for (int i = 0; i < 300; i++)
        {
            var rows = new List<(PostedFact, string)>();
            for (int day = 1; day <= 2; day++)
                foreach (var (model, die) in new[] { (1, 11), (1, 12), (2, 21) })
                {
                    if (random.Next(8) > 0) rows.Add(Cast(random.Next(12) == 0 ? 0 : 20 + random.Next(80), day, die, model));
                    if (die != 12 && random.Next(8) > 0) rows.Add(Mc(20 + random.Next(80), day, model));
                    foreach (var stage in new[] { Stages.Gdc, Stages.Machining, Stages.PostOps, Stages.PreTreatment, Stages.Final })
                        if (random.Next(5) == 0) rows.Add(Loss(stage, 1 + random.Next(random.Next(10) == 0 ? 90 : 3), day, die, model));
                }
            var r = Report([.. rows]);
            var gaps = All(r).Where(t => t.Name is not ("Period trends" or "Executive summary" or "Comparison inputs" or "Data completeness"))
                .Where(t => t.Rows.Any(x => t.Columns.Select((c, n) => (c, n)).Any(c => c.c is "Coverage" or "Check" && x[c.n] is string s && Issues.Any(s.Contains)))).Select(t => t.Name).ToArray();
            Assert.True((gaps.Length > 0) == (State(r, "Exceptions") == "Review required"), $"month {i}: {State(r, "Exceptions")}, gaps in [{string.Join(", ", gaps)}]");
            _ = gaps.Length > 0 ? review++ : clear++;
        }
        Assert.True(clear > 5 && review > 100, $"{clear} clear, {review} review");
    }

    // ---- M3: the two percentages are put side by side with the quantity that separates them ----

    static ModelDefectDto Analysis((PostedFact Fact, string Stage)[] rows, string? stage)
    {
        var facts = rows.Select(x => x.Fact).ToArray();
        var month = RegisterDpr.Build("2036-09", facts, facts.Select(f => f.ProductionDate).ToHashSet(), new HashSet<int> { 1 }, new HashSet<int> { 2 }, id => Models.Single(m => m.Id == id).ModelName);
        var ds = new StoredAnalysisDataset(Guid.NewGuid(), RegisterAnalysis.Bundle(month, ["CNC", "GDC"], "Synthetic"), DateTime.UnixEpoch, 1, new Dictionary<string, int>());
        return AnalysisCalculator.ModelDefect(ds, new(2036, 9, 1), new(2036, 9, 30), stage, null, "count");
    }

    [Fact]
    public void M3_the_reviewers_example_is_explained_with_the_booking_that_was_left_out()
    {
        var late = Loss(Stages.PreTreatment, 1, day: 2);
        (PostedFact, string)[] rows = [Mc(200), Loss(Stages.PreTreatment, 1), late];
        var r = Report(rows); var t = Table(r, "Rate comparison"); var row = Assert.Single(t.Rows);
        Assert.Equal(new object?[] { "PT", "SYN-A", 2L, 200L, 1.00m, 1L, 200L, 0.50m, 1L, 1, "Different days" }, row);
        // both rules are as they were: the management report 2 / 200, the analysis 1 / 200
        Assert.Equal(1.00m, Table(r, "PT | Approved counts").Rows.Single(x => x[0] is "Model")[4]);
        var a = Analysis(rows, AnalysisStages.Pt).Rows.Single(); Assert.Equal((1, 1, 200L, 0.005), (a.RateNumerator, a.ExcludedFromRate, a.Denominator, a.Rate));
        Assert.Equal((0.01, 200L), (a.PeriodRate, a.PeriodDenominator));       // the analysis screen gives the management figure too
        var left = Table(r, "Rejects outside the analysis rate"); var booking = Assert.Single(left.Rows);
        Assert.Equal(("2036-09-02", "PT", 1, "No count that day", late.Item1.SubmissionId.ToString()),
            ((string)At(left, booking, "Day")!, (string)At(left, booking, "Stage")!, (int)At(left, booking, "Quantity")!, (string)At(left, booking, "Reason")!, (string)At(left, booking, "Booking")!));
    }

    [Fact]
    public void M3_the_comparison_always_equals_what_the_analysis_itself_calculates()
    {
        var random = new Random(3125); int different = 0, same = 0;
        for (int i = 0; i < 200; i++)
        {
            var rows = new List<(PostedFact Fact, string Stage)>();
            for (int day = 1; day <= 4; day++)
                foreach (var (model, die) in new[] { (1, 11), (2, 21) })
                {
                    if (random.Next(3) > 0) rows.Add(Cast(100 + random.Next(80), day, die, model));
                    if (random.Next(3) > 0) rows.Add(Mc(100 + random.Next(80), day, model));
                    if (random.Next(4) == 0) rows.Add(Loss(Stages.Machining, 1, day, die, model, RejectCategory.Setting));
                    if (random.Next(4) == 0) rows.Add(Loss(Stages.Gdc, 1, day, die, model, RejectCategory.WarmUp));
                    foreach (var stage in new[] { Stages.Gdc, Stages.Machining, Stages.PostOps, Stages.PreTreatment, Stages.Final })
                        if (random.Next(3) == 0) rows.Add(Loss(stage, 1 + random.Next(3), day, die, model));
                }
            var t = Table(Report([.. rows]), "Rate comparison");
            foreach (var x in t.Rows)
            {
                var (code, other) = (string)x[0]! switch { Stages.Gdc => (Stages.Gdc, AnalysisStages.Gdc), Stages.Machining => (Stages.Machining, AnalysisStages.Machining), Stages.PostOps => (Stages.PostOps, "POSTOPS"),
                    Stages.PreTreatment => (Stages.PreTreatment, AnalysisStages.Pt), _ => (Stages.Final, AnalysisStages.Final) };
                long left = (long)At(t, x, "Rejects left out")!, lost = (long)At(t, x, "Rejects")!, counted = (long)At(t, x, "Rejects on counted days")!;
                Assert.Equal(lost, counted + left);
                var a = Analysis([.. rows], other).Rows.Where(d => d.Model == (string)x[1]!).ToArray();
                if (a.Length == 0) { Assert.Equal(0, counted); continue; }          // warm-up alone: shown apart in the analysis
                Assert.Equal(counted, a.Sum(d => d.RateNumerator)); 
                if (At(t, x, "Counted-day rate %") is decimal rate)
                {
                    Assert.Equal((long)At(t, x, "Production on those days")!, a[0].Denominator ?? a.First(d => d.Denominator != null).Denominator);
                    Assert.Equal((double)rate, Math.Round(100.0 * a.Sum(d => d.RateNumerator) / a.First(d => d.Denominator != null).Denominator!.Value, 2, MidpointRounding.AwayFromZero), 6);
                }
                else Assert.All(a, d => Assert.Null(d.Rate));
                _ = (string)At(t, x, "Comparison")! == "Matched" ? same++ : different++;
                Assert.Equal((string)At(t, x, "Comparison")! == "Matched", left == 0 && Equals(At(t, x, "Production"), At(t, x, "Production on those days")));
            }
        }
        Assert.True(different > 50 && same > 50, $"{different} different, {same} the same");
    }

    static readonly DateOnly Day = new(2036, 9, 1);

    // ---- workstream 6 and L1: five stages, 16 operations, 56 causes, one at a time ----

    [Fact]
    public void Every_rework_operation_and_cause_belongs_to_its_own_stage_and_is_one_operation()
    {
        // the counts of the supplied matrix, with synthetic names
        var points = new[] { ("1", Stages.Gdc, 2, 9), ("2", Stages.PostOps, 3, 11), ("3A", Stages.Machining, 4, 9), ("4", Stages.PreTreatment, 4, 15), ("5", Stages.Final, 3, 12) };
        var ops = points.SelectMany(t => Enumerable.Range(0, t.Item3).Select(i => new MakerOperation(t.Item1, $"SYN-{t.Item1}-{i}",
            Enumerable.Range(0, t.Item4).Where(c => c % t.Item3 == i).Select(c => $"SYN-{t.Item1}-cause-{c}").ToArray()))).ToArray();
        Assert.Equal((16, 56), (ops.Length, ops.Sum(x => x.Causes.Length)));
        var flow = new MakerFlow(ops, []); var o = Confirmed with { CastingCells = ["SYN-1"], Maker = flow, RequireDailyAssignments = false };
        Assert.True(flow.Valid(o));
        int accepted = 0, refused = 0;
        foreach (var (point, stage, n, causes) in points)
        {
            var bp = o.Points.Single(b => b.Code == point); Assert.Equal(stage, bp.Stage);
            var shown = flow.Options(o, stage).ToArray();
            Assert.Equal((n, causes), (shown.Count(x => x.Category == "ReworkOperation"), shown.Count(x => x.Category == "ReworkCause")));
            foreach (var op in ops.Where(x => x.Point == point)) foreach (var cause in op.Causes)
            {
                var p = new RegisterPayload { BookingPoint = point, ReworkStage = bp.ReworkGroup, ReworkOperation = op.Code, Defect = cause, Operations = 1, ModelId = 1, DieId = 5,
                    CastingDate = Day, CastingShift = "S1", CastingCell = stage == Stages.Gdc ? "SYN-1" : null, MachineId = stage is Stages.Gdc or Stages.Machining ? 21 : null };
                string? Check(RegisterPayload x, string at) => flow.Check(o, at, RegisterKinds.Rework, x, Day, null);
                Assert.Null(Check(p, stage)); Assert.Empty(PunchRules.Check(o, RegisterKinds.Rework, p)); accepted++;
                foreach (var other in points.Where(x => x.Item2 != stage)) { Assert.NotNull(Check(p, other.Item2)); refused++; }
                foreach (var foreign in ops.Where(x => x != op).Select(x => x.Causes[0])) { Assert.NotNull(Check(p with { Defect = foreign }, stage)); refused++; }
                foreach (int? q in new int?[] { null, 0, 2, 10 }) Assert.Contains("one rework operation", Assert.Single(PunchRules.Check(o, RegisterKinds.Rework, p with { Operations = q })));
                Assert.NotNull(Check(p with { DieId = null }, stage)); Assert.NotNull(Check(p with { CastingDate = null }, stage)); Assert.NotNull(Check(p with { CastingShift = null }, stage));
            }
        }
        Assert.Equal((56, 56 * 4 + 56 * 15), (accepted, refused));
    }

    [Fact]
    public void L1_with_the_confirmed_rules_every_rejection_is_one_wheel_whatever_its_category()
    {
        var earlier = Confirmed with { ConfirmedRules = false };
        foreach (var c in RejectCategory.All)
        {
            RegisterPayload P(int q) => new() { Category = c, Quantity = q, ModelId = 1, DieId = 5, CastingDate = Day, CastingShift = "S1", DetectionStage = Stages.Machining };
            Assert.Empty(PunchRules.Check(Confirmed, RegisterKinds.Rejection, P(1)));
            Assert.Equal([PunchRules.OneWheel], PunchRules.Check(Confirmed, RegisterKinds.Rejection, P(3)));
            Assert.Equal(c == RejectCategory.Setting, PunchRules.Check(earlier, RegisterKinds.Rejection, P(3)).Count == 0);
            Assert.Empty(PunchRules.Check(Confirmed, RegisterKinds.Rejection, P(3) with { Defect = "SYN-B" }, P(3)));      // an older record keeps what it had
        }
    }

    // ---- L2: a defect found at Post Operations is never shown as found at GDC ----

    [Fact]
    public void L2_post_operations_keeps_its_name_in_the_management_report_the_analysis_and_the_dpr()
    {
        (PostedFact Fact, string Stage)[] rows = [Cast(200), Loss(Stages.Gdc, 3), Loss(Stages.PostOps, 2)];
        Assert.Equal((3L, 2L), ((long)Table(Report(rows), "Stage performance").Rows.Single(x => x[0] is "GDC")[1]!, (long)Table(Report(rows), "Stage performance").Rows.Single(x => x[0] is "PO")[1]!));
        var a = Analysis(rows, null);
        Assert.Equal([("GDC", 3, 200L, 0.015), ("POSTOPS", 2, 200L, 0.01)], a.Rows.Select(x => (x.Stage, x.Rejected, x.Denominator!.Value, x.Rate!.Value)));
        Assert.Contains("Post Operations", a.Rows[1].StageLabel); Assert.DoesNotContain("GDC", a.Rows[1].StageLabel);
        Assert.Equal((2, 3), (Analysis(rows, "POSTOPS").TotalRejects, Analysis(rows, AnalysisStages.Gdc).TotalRejects));
        // a model with Post Operations defects only still shows what they are rated on
        var only = Analysis([Cast(200), Loss(Stages.PostOps, 2)], null).Models.Single();
        Assert.Equal((0, 2, 2, 200L, 0.01), (only.GdcRejected, only.PostOpsRejected, only.PostOpsInRate, only.PostOpsCast!.Value, only.PostOpsRate!.Value)); Assert.Equal(0, only.LaterRejected);
        // the plant's sheet has one GDC Stage sheet: the total stays there, and the month says how much of it was found later
        var month = RegisterDpr.Build("2036-09", rows.Select(x => x.Fact).ToArray(), new HashSet<DateOnly> { new(2036, 9, 1) }, new HashSet<int> { 1 }, new HashSet<int> { 2 }, id => "SYN-A");
        Assert.Equal((5, 5), (month.Rows.Single(x => x.Sheet == DprSheets.Gdc).Rejected, month.Days.Single().CastingDefects));
        Assert.Contains(month.Notes, n => n.Contains("2 of the 5 casting defects") && n.Contains("Post Operations"));
    }
}
