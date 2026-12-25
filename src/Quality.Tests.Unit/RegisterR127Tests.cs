using System.Numerics;
using Quality.Core.Analysis;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R127. The plant's confirmed stage-wise calculation (formulas A to E) in every table that states it. Synthetic data only. The expected
/// figures are written out by hand or come from a calculator made here, which uses whole numbers and calls no rule of the code under test.</summary>
public class RegisterR127Tests
{
    static readonly ModelInfo[] Models = [new(1, "SYN-A", true, [new(11, 1, "1", true), new(12, 1, "2", true)]), new(2, "SYN-B", true, [new(21, 2, "1", true)])];
    static readonly Dictionary<int, string> Machines = new() { { 1, "SYN-M1" }, { 2, "SYN-M2" } };
    static readonly DateTime T0 = new(2036, 9, 20, 3, 0, 0, DateTimeKind.Utc);

    static ManagementReport Report(IReadOnlyList<(PostedFact Fact, string Stage)> rows, IReadOnlyList<PostedFact>? baseline = null, IReadOnlyList<Submission>? records = null)
    {
        var r = ManagementReport.Build("2036-09", "S1+S2", true, T0, T0.AddDays(1),
            rows.Where(x => x.Stage == Stages.Machining).Select(x => x.Fact).ToArray(), [], Models, Machines, id => "SYN-C" + id, [], confirmedRules: true);
        r.AddExceptions([], (0, 0), 0);
        var stages = rows.ToDictionary(x => x.Fact.SubmissionId, x => x.Stage);
        foreach (var s in records ?? []) stages[s.SubmissionId] = s.StationCode;
        r.ApplyConfirmed(rows.Select(x => x.Fact).ToArray(), stages, Models, Machines, id => "SYN-C" + id, baseline, records, baseline == null ? null : T0);
        return r;
    }
    static ManagementReport Report(params (PostedFact, string)[] rows) => Report((IReadOnlyList<(PostedFact, string)>)rows);
    static ManagementTable Table(ManagementReport r, string name) => r.Tables.SelectMany(t => t.Breakdown.Prepend(t)).Single(t => t.Name == name);
    static object?[] Line(ManagementReport r, string measure) => Table(r, ManagementReport.Calculation).Rows.Single(x => Equals(x[1], measure));
    static (long?, long?, decimal?, string?) Rated(ManagementReport r, string measure) { var x = Line(r, measure); return ((long?)x[2], (long?)x[3], (decimal?)x[4], (string?)x[6]); }
    static string State(ManagementReport r, string check) => (string)Table(r, "Data completeness").Rows.Single(x => Equals(x[0], check))[1]!;
    static (PostedFact Fact, string Stage) Cast(int n, int day = 1, int die = 11, int model = 1) => RegisterR124Tests.Cast(n, day, die: die, model: model);
    static (PostedFact Fact, string Stage) Mc(int n, int day = 1, int model = 1) => RegisterR124Tests.Mc(n, day, model: model);
    static (PostedFact Fact, string Stage) Loss(string stage, string category, int n, int day = 1, int model = 1, int die = 11) => RegisterR124Tests.Loss(stage, category, n, day, die: die, model: model);

    static ManagementReport ReportOf(IReadOnlyList<ModelInfo> models, (PostedFact Fact, string Stage)[] rows, IReadOnlyList<DefectOption>? catalogue = null)
    {
        var r = ManagementReport.Build("2036-09", "S1+S2", true, T0, T0.AddDays(1), rows.Where(x => x.Stage == Stages.Machining).Select(x => x.Fact).ToArray(), [], models, Machines, id => "SYN-C" + id, [], confirmedRules: true);
        r.AddExceptions([], (0, 0), 0);
        r.ApplyConfirmed(rows.Select(x => x.Fact).ToArray(), rows.ToDictionary(x => x.Fact.SubmissionId, x => x.Stage), models, Machines, id => "SYN-C" + id, catalogue: catalogue);
        return r;
    }
    static (PostedFact, string) Named((PostedFact Fact, string Stage) x, string defect) => (x.Fact with { Payload = x.Fact.Payload with { Defect = defect } }, x.Stage);
    static (PostedFact, string)[] Worked() => [Cast(1000), Mc(810), Loss(Stages.Gdc, RejectCategory.WarmUp, 12), Loss(Stages.Gdc, RejectCategory.Casting, 23), Loss(Stages.PostOps, RejectCategory.Casting, 5),
        Loss(Stages.Machining, RejectCategory.Setting, 10), Loss(Stages.Machining, RejectCategory.MR, 16), Loss(Stages.Machining, RejectCategory.CRAM, 8), Loss(Stages.PreTreatment, RejectCategory.CRAM, 6), Loss(Stages.Final, RejectCategory.CRAM, 4)];

    [Fact]
    public void The_five_confirmed_formulas_give_the_figures_worked_out_by_hand()
    {
        var r = Report(Worked());
        Assert.Equal((35L, 1000L, 3.50m, "Recorded"), Rated(r, "GDC rejection"));              // A: 23 + 12
        Assert.Equal((5L, 1000L, 0.50m, "Recorded"), Rated(r, "Post Operations rejection"));
        Assert.Equal((40L, 1000L, 4.00m, "Recorded"), Rated(r, "Consolidated CR"));            // B: 35 + 5
        Assert.Equal((810L, 10L, 800L, 26L), ((long)Line(r, "Gross production")[2]!, (long)Line(r, "Setting")[2]!, (long)Line(r, "Actual production")[2]!, (long)Line(r, "MR including setting")[2]!));
        Assert.Equal((16L, 800L, 2.00m, "Recorded"), Rated(r, "Actual MR"));                   // C: 26 − 10 over 810 − 10
        Assert.Equal((8L, 800L, 1.00m, "Recorded"), Rated(r, "Machine Shop CRAM"));
        Assert.Equal((6L, 800L, 0.75m, "Recorded"), Rated(r, "PT rejection"));
        Assert.Equal((4L, 800L, 0.50m, "Recorded"), Rated(r, "FI rejection"));
        Assert.Equal((18L, 800L, 2.25m, "Recorded"), Rated(r, "Overall CRAM"));                // D: 8 + 6 + 4, MR not deducted from 800
        Assert.Equal((74L, 1000L, 7.40m, "Recorded"), Rated(r, "Plant rejection"));            // E: 40 + 16 + 18. Adding the percentages would give 8.25
        Assert.Equal(("Clear", "Recorded"), (State(r, "Exceptions"), State(r, "Production on reject days")));
        Assert.Contains("Stage-wise calculation", string.Join('|', r.Tables.Select(t => t.Name))); Assert.NotEmpty(r.Workbook());
    }

    [Fact]
    public void The_morning_figures_and_the_management_report_are_the_same_calculation()
    {
        var facts = Worked(); var r = Report(facts);
        var short4 = RegisterRates.Period(facts.Select(x => x.Item1).ToArray(), new HashSet<int> { 1 }, new HashSet<int> { 2 }).ToDictionary(x => x.Name);
        foreach (var (name, measure) in new[] { ("Overall", "Plant rejection"), ("CR", "Consolidated CR"), ("MR", "Actual MR"), ("CRAM", "Overall CRAM") })
            Assert.Equal(Rated(r, measure), ((long)short4[name].Rejects, short4[name].Production, short4[name].Rate, "Recorded"));
    }

    [Fact]
    public void Four_percentages_that_differ_have_four_names()
    {
        // 2 of the 9 rejects have no count of their model that day: they stay in the official figure and are named as awaiting
        var late = Loss(Stages.Final, RejectCategory.CRAM, 2, day: 2);
        var r = Report(Cast(100), Mc(100), Loss(Stages.Gdc, RejectCategory.WarmUp, 3), Loss(Stages.Gdc, RejectCategory.Casting, 4), late);
        Assert.Equal(new (string, long, long?, decimal?)[] { ("Official rejection percentage", 9, 100, 9.00m), ("Rejection percentage on days with recorded production", 7, 100, 7.00m),
            ("Warm-up rejection", 3, 100, 3.00m), ("Rejections awaiting production reconciliation", 2, null, null) },
            Table(r, "Which percentage is which").Rows.Select(x => ((string)x[0]!, (long)x[1]!, (long?)x[2], (decimal?)x[3])));
        Assert.Contains(Table(r, "Rejects outside the analysis rate").Rows, x => Equals(x[^1], late.Fact.SubmissionId.ToString()) && x[6] is "No count that day");
    }

    /// <summary>W6. Each kind of reject, alone and without its production: kept, named with its booking, never rated, and the summary never says Clear.</summary>
    [Theory]
    [InlineData(Stages.Gdc, RejectCategory.WarmUp, "Consolidated CR", "GDC")]
    [InlineData(Stages.Gdc, RejectCategory.Casting, "Consolidated CR", "GDC")]
    [InlineData(Stages.PostOps, RejectCategory.Casting, "Consolidated CR", "PO")]
    [InlineData(Stages.Machining, RejectCategory.MR, "Actual MR", "MC")]
    [InlineData(Stages.Machining, RejectCategory.CRAM, "Overall CRAM", "MC CRAM")]
    [InlineData(Stages.PreTreatment, RejectCategory.CRAM, "Overall CRAM", "PT")]
    [InlineData(Stages.Final, RejectCategory.CRAM, "Overall CRAM", "FI")]
    public void A_reject_alone_without_production_is_kept_and_named(string stage, string category, string measure, string code)
    {
        var x = Loss(stage, category, 3); var r = Report(x);
        Assert.Equal((3L, null, null, "Missing production"), Rated(r, measure)); Assert.Equal((3L, null, null, "Missing production"), Rated(r, "Plant rejection"));
        Assert.Equal(("Review required", "Incomplete"), (State(r, "Exceptions"), State(r, "Production on reject days")));
        var named = Assert.Single(Table(r, "Rejects on days without a count").Rows);
        Assert.Equal((code, 3, "No count that day", x.Fact.SubmissionId.ToString()), ((string)named[2]!, (int)named[5]!, (string)named[6]!, (string)named[7]!));

        // the other shop's production, another model's and another day's do not hide it
        r = Report(x, Cast(500, model: 2, die: 21), Mc(400, model: 2), Cast(300, day: 2), Mc(300, day: 2));
        Assert.Equal("Review required", State(r, "Exceptions")); Assert.Single(Table(r, "Rejects on days without a count").Rows);
        Assert.Contains("Missing production|No count on some days".Split('|'), s => ((string)Line(r, measure)[6]!).Contains(s));
        Assert.NotEqual("Recorded", Line(r, "Plant rejection")[6]);
    }

    /// <summary>W6. A good total does not hide a day, a model or a cavity without its count, however many there are and at the end of the month.</summary>
    [Fact]
    public void Every_gap_inside_a_month_with_production_is_listed()
    {
        // production on days 1 to 3; one reject on each of days 1 to 30, so 27 days have a reject and no count
        var late = Enumerable.Range(4, 27).Select(d => Loss(Stages.Final, RejectCategory.CRAM, 1, day: d)).ToArray();
        var r = Report([.. Enumerable.Range(1, 3).SelectMany(d => new[] { Cast(100, d), Mc(100, d), Loss(Stages.Final, RejectCategory.CRAM, 1, day: d) }), .. late]);
        Assert.Equal((30L, 300L, 10.00m, "No count on some days"), Rated(r, "FI rejection")); Assert.Equal("Review required", State(r, "Exceptions"));
        Assert.Equal(late.Select(x => x.Fact.SubmissionId.ToString()).Order(), Table(r, "Rejects outside the analysis rate").Rows.Select(x => (string)x[^1]!).Order());   // all 27, by booking
        Assert.Contains(Table(r, "Rejects on days without a count").Rows, x => x[7] == null);   // the short list of the summary says that there are more
        Assert.Equal((27L, "Missing production"), ((long)Line(r, "Rejects without a count that day")[2]!, Line(r, "Rejects without a count that day")[6]));

        // the last day of the month: the reject stays on its day and in its month. The next month's production does not take it, and nothing is carried over.
        var last = Loss(Stages.Machining, RejectCategory.MR, 2, day: 30);
        r = Report(Cast(100, 29), Mc(100, 29), last);
        Assert.Equal((2L, 100L, 2.00m, "Missing production"), Rated(r, "Actual MR")); Assert.Equal("2036-09-30", Table(r, "Rejects on days without a count").Rows.Single()[0]);
        var next = Report(Cast(100, 1), Mc(100, 1)); Assert.Equal((0L, 100L, 0.00m, "Recorded"), Rated(next, "Actual MR")); Assert.Equal("Clear", State(next, "Exceptions"));

        // one cavity without its count beside another that has one; one model beside another
        r = Report(Cast(100, die: 11), Mc(100), Loss(Stages.Gdc, RejectCategory.Casting, 2, die: 12), Loss(Stages.Gdc, RejectCategory.Casting, 1, die: 11));
        Assert.Equal("Review required", State(r, "Exceptions"));
        var rows = Table(r, "Die-wise rejection").Rows.ToDictionary(x => $"{x[0]} {x[1]}"); Assert.Contains(rows["SYN-A 2"], v => v is string t && t.Contains("Missing production")); Assert.DoesNotContain(rows["SYN-A 1"], v => v is string t && t.Contains("Missing"));
        r = Report(Cast(100), Mc(100), Loss(Stages.PreTreatment, RejectCategory.CRAM, 1, model: 2, die: 21)); Assert.Equal("Review required", State(r, "Exceptions"));
    }

    [Fact]
    public void The_summary_counts_its_exceptions_and_the_approvals_since_the_baseline()
    {
        string?[] Exceptions(ManagementReport x) => Table(x, ManagementReport.Calculation).Rows.Where(v => v[0] is "Exceptions").Select(v => $"{v[2]} {v[6]}").ToArray();
        Assert.Equal(["0 None", "0 None", "0 None", "0 None"], Exceptions(Report(Worked())));
        // model 2 has a zero and a positive casting count for one cell and machine that shift, and as many setting wheels as wheels machined
        var r = Report(Cast(50, model: 2, die: 21), RegisterR124Tests.Cast(0, 1, model: 2, die: 21), Mc(5, model: 2), Loss(Stages.Machining, RejectCategory.Setting, 5, model: 2, die: 21), Loss(Stages.Final, RejectCategory.CRAM, 4));
        Assert.Equal(["4 Missing production", "1 Zero production", "2 Conflicting counts", "1 Check deductions"], Exceptions(r)); Assert.Equal("Review required", State(r, "Exceptions"));
        // the quantity of the valid count stays
        Assert.Equal(50L, Line(r, "Casting production")[2]);
        var first = Worked(); var late = Loss(Stages.Gdc, RejectCategory.Casting, 6);
        r = Report([.. first, late], first.Select(x => x.Item1).ToArray(), []);
        Assert.Equal((74L, 1000L, 7.40m, null), Rated(r, "Plant rejection previously reported")); Assert.Equal(6L, Line(r, "Approved since then")[2]);
        Assert.Equal((80L, 1000L, 8.00m, null), Rated(r, "Revised plant rejection")); Assert.Equal(Rated(r, "Plant rejection").Item3, Rated(r, "Revised plant rejection").Item3);
    }

    [Fact]
    public void Production_states_are_told_apart()
    {
        (decimal? Rate, string? State) Mr(params (PostedFact, string)[] rows) { var x = Rated(Report(rows), "Actual MR"); return (x.Item3, x.Item4); }
        var cram = Loss(Stages.Machining, RejectCategory.CRAM, 1); var set = Loss(Stages.Machining, RejectCategory.Setting, 5);
        Assert.Equal((0.00m, "Recorded"), Mr(Cast(100), Mc(100)));                               // counted, nothing rejected: 0.00%
        Assert.Equal((null, "Zero production"), Mr(Cast(100), RegisterR124Tests.Mc(0, model: 0)));   // a zero that was entered
        Assert.Equal((null, "No entries"), Mr(Cast(100)));                                        // nothing recorded: neither 0% nor a gap in MR
        Assert.Null(Mr(Cast(100), Mc(5), set).Rate);                                              // setting used every wheel: nothing left to rate
        Assert.Equal((null, "Check deductions"), Mr(Cast(100), Mc(4), set));                      // more setting than wheels
        var r = Report(Cast(100), Mc(5), set, cram);
        Assert.Equal((1L, 0L, null), (Rated(r, "Overall CRAM").Item1, Rated(r, "Overall CRAM").Item2, Rated(r, "Overall CRAM").Item3)); Assert.Equal("Review required", State(r, "Exceptions"));
    }

    /// <summary>The CRAM found at machining has its own table with the link to its machine, and it is not in the MR rows.</summary>
    [Fact]
    public void Machine_shop_cram_is_rated_by_model_machine_and_cavity_apart_from_mr()
    {
        var r = Report(Cast(200), Mc(100), Loss(Stages.Machining, RejectCategory.MR, 3), Loss(Stages.Machining, RejectCategory.CRAM, 2));
        var rows = Table(r, "MC CRAM | Approved counts").Rows.ToDictionary(x => (string)x[0]!);
        Assert.Equal((2L, 100L, 2.00m), ((long)rows["Machine"][2]!, (long)rows["Machine"][3]!, (decimal)rows["Machine"][4]!)); Assert.Equal((2L, 200L, 1.00m), ((long)rows["Cavity"][2]!, (long)rows["Cavity"][3]!, (decimal)rows["Cavity"][4]!));
        Assert.Equal(3L, Table(r, "MC | Approved counts").Rows.Single(x => x[0] is "Machine")[2]);
        Assert.Equal(["GDC", "MC", "PO", "PT", "FI"], Table(r, "Stage performance").Rows.Select(x => x[0]));   // MC there is MR only
    }

    static Submission Sub(Guid id, string kind, string station, RegisterPayload p, DateTime? approved, Guid? amends = null, bool reversal = false, string? reason = null) => new()
    {
        SubmissionId = id, Kind = kind, StationCode = station, ShopId = station == Stages.Gdc ? 1 : 2, ProductionDate = new(2036, 9, 1), ShiftCode = "S1", AmendsSubmissionId = amends, IsReversal = reversal, Reason = reason,
        Status = approved == null ? SubmissionStatus.Submitted : SubmissionStatus.Approved, ApprovedVersion = approved == null ? null : 1, ApprovedAt = approved, ApprovedBy = approved == null ? null : 7, Versions = [new(1, p, 1, T0, null)],
    };
    static RegisterPayload Lost(string stage, string category, int n) => new() { ModelId = 1, DieId = 11, MachineId = 1, Quantity = n, Category = category, DetectionStage = stage, Defect = "SYN" };

    [Fact]
    public void The_plant_head_sees_reported_adjusted_and_revised_figures_on_one_definition()
    {
        Guid warm = Guid.NewGuid(), po = Guid.NewGuid(), mr = Guid.NewGuid();
        var before = T0.AddHours(-1);
        Submission[] all = [
            Sub(Guid.NewGuid(), "Production", Stages.Gdc, new() { ModelId = 1, DieId = 11, MachineId = 1, CastingCell = "SYN-1", Produced = 1000 }, before),
            Sub(Guid.NewGuid(), "Production", Stages.Machining, new() { ModelId = 1, MachineId = 1, Produced = 500, GrossMachining = true }, before),
            Sub(warm, "Rejection", Stages.Gdc, Lost(Stages.Gdc, RejectCategory.WarmUp, 10), before), Sub(po, "Rejection", Stages.PostOps, Lost(Stages.PostOps, RejectCategory.Casting, 5), before),
            Sub(mr, "Rejection", Stages.Machining, Lost(Stages.Machining, RejectCategory.MR, 4), before),
            Sub(Guid.NewGuid(), "Rejection", Stages.Gdc, Lost(Stages.Gdc, RejectCategory.WarmUp, 6), T0.AddMinutes(5), warm, reason: "Counted again"),
            Sub(Guid.NewGuid(), "Rejection", Stages.PostOps, Lost(Stages.PostOps, RejectCategory.Casting, 5), T0.AddMinutes(10), po, reversal: true, reason: "Booked twice"),
            Sub(Guid.NewGuid(), "Rejection", Stages.Final, Lost(Stages.Final, RejectCategory.CRAM, 3), T0.AddMinutes(15)),
            Sub(Guid.NewGuid(), "Rejection", Stages.Final, Lost(Stages.Final, RejectCategory.CRAM, 9), null)];
        var stage = all.ToDictionary(s => s.SubmissionId, s => s.StationCode);
        var r = Report(PostedView.ResolveStages(all).Select(f => (f, stage[f.SubmissionId])).ToArray(), PostedView.ResolveStages(all, T0), all);
        var rows = Table(r, "Official figures: reported and revised").Rows.ToDictionary(x => (string)x[0]!);
        Assert.Equal(new object?[] { "Consolidated CR", 15L, -9L, 6L, 1000L, 1000L, 1.50m, 0.60m, "-0.90" }, rows["Consolidated CR"]);
        Assert.Equal(new object?[] { "Overall CRAM", 0L, 3L, 3L, 500L, 500L, 0.00m, 0.60m, "+0.60" }, rows["Overall CRAM"]);
        Assert.Equal(new object?[] { "Plant rejection", 19L, -6L, 13L, 1000L, 1000L, 1.90m, 1.30m, "-0.60" }, rows["Plant rejection"]);
        var steps = Table(r, "Effect of each approval on the official rate").Rows;
        Assert.Equal([("Amendment", 10L, 6L, -4L, 1.50m, 1.10m, 1.90m, 1.50m, "Counted again"), ("Reversal", 5L, null, -5L, 1.10m, 0.60m, 1.50m, 1.00m, "Booked twice"), ("Late approval", null, 3L, 3L, 0.00m, 0.60m, 1.00m, 1.30m, null)],
            steps.Select(x => ((string)x[4]!, (long?)x[5], (long?)x[6], (long)x[7]!, (decimal)x[9]!, (decimal)x[10]!, (decimal)x[11]!, (decimal)x[12]!, (string?)x[13])));
        Assert.All(steps, x => Assert.Equal(7, x[14])); Assert.Equal("Matched", Table(r, "Official adjustment check").Rows.Single()[1]);
        Assert.Equal(new object?[] { "FI", "Rejection", "Submitted", 1, 9L }, Assert.Single(Table(r, "Quantities by approval status").Rows));   // awaiting approval: in no figure
    }

    // ---------------------------------------------------------------------------------------------- the analysis screens
    static DateOnly Day(int d) => new(2036, 9, d);
    static AnalysisBundle Bundle(string? calculation, int? setting, int? crRegister) => new()
    {
        Source = "Synthetic", Calculation = calculation, PeriodFrom = Day(1), PeriodTo = Day(1), DataThrough = Day(1),
        Register = [new RegisterDay { Date = Day(1), GdcProduction = 1000, WarmUp = 12, CastingDefects = 28, MachineSetting = setting, CrRegister = crRegister, MachiningProduction = 800, MrRegister = 16, CramMachining = 8, CramPt = 6, CramFinal = 4 }],
    };
    static StoredAnalysisDataset Stored(AnalysisBundle b) => new(Guid.NewGuid(), b, DateTime.UnixEpoch, 1, new Dictionary<string, int>());

    /// <summary>Setting never adds to CR on the stage-wise calculation. A workbook on the earlier basis keeps the figure it always had.</summary>
    [Theory]
    [InlineData(AnalysisBundle.Confirmed, 10, null, 40, "NoRegister", 0.074)]
    [InlineData(AnalysisBundle.Confirmed, 10, 40, 40, "Matches", 0.074)]
    [InlineData(AnalysisBundle.Confirmed, null, 40, 40, "Matches", 0.074)]       // no setting recorded: the day is still complete
    [InlineData(AnalysisBundle.Confirmed, 10, 50, 50, "Unresolved", 0.084)]      // a register that has setting in CR is shown as it is and flagged
    [InlineData(null, 10, 40, 50, "SettingAdded", 0.084)]
    [InlineData(null, 10, 50, 50, "AlreadyIncluded", 0.084)]
    [InlineData(null, 10, null, 50, "NoRegister", 0.084)]
    public void Setting_is_a_part_of_cr_only_on_the_earlier_workbook_basis(string? calculation, int? setting, int? register, int cr, string rule, double overall)
    {
        var ds = Stored(Bundle(calculation, setting, register)); var loss = AnalysisCalculator.CastingLoss(ds, Day(1), Day(1));
        Assert.Equal((cr, rule), (loss.Cr, loss.Days[0].Rule)); Assert.Equal(overall, loss.OverallRate!.Value, 12); Assert.Equal(calculation, loss.Header.Calculation);
        Assert.Equal(overall, AnalysisCalculator.Reconciliation(ds, Day(1), null).Period.OverallRate!.Value, 12);
        Assert.Equal(calculation == null, loss.Header.Notes.Any(n => n.Contains("Setting counts once")));
    }

    [Fact]
    public void An_unknown_calculation_basis_is_refused()
    {
        Assert.Contains(AnalysisValidator.Validate(Bundle("stage-wise-9", 0, 40)), e => e.Message.Contains("calculation"));
        Assert.DoesNotContain(AnalysisValidator.Validate(Bundle(AnalysisBundle.Confirmed, 0, 40)), e => e.Message.Contains("calculation"));
    }

    // ---------------------------------------------------------------------------------------------- die-wise rejection
    [Fact]
    public void The_cavity_report_keeps_every_combination_and_says_what_is_missing()
    {
        ModelInfo[] models = [new(1, "SYN-A", true, [new(11, 1, "1", true), new(12, 1, "2", true), new(13, 1, "3", true), new(14, 1, "4", true), new(15, 1, "5", true), new(16, 1, "6", true)]), new(2, "SYN-B", true, [new(21, 2, "1", true)]),
            new(3, "SYN-A", true, [new(31, 3, "1", true)]), new(4, "SYN-C", true, [new(41, 4, "7", true), new(42, 4, "7", true)])];
        (PostedFact, string)[] rows = [Cast(1000, die: 11), Loss(Stages.Gdc, RejectCategory.WarmUp, 12), Loss(Stages.Gdc, RejectCategory.Casting, 8), Loss(Stages.PostOps, RejectCategory.Casting, 5),
            Loss(Stages.Machining, RejectCategory.CRAM, 3), Loss(Stages.PreTreatment, RejectCategory.CRAM, 2), Loss(Stages.Final, RejectCategory.CRAM, 1), Loss(Stages.Machining, RejectCategory.MR, 50),
            Cast(500, die: 12),                                             // production only
            Loss(Stages.Final, RejectCategory.CRAM, 4, die: 13),            // rejection only
            RegisterR124Tests.Cast(0, die: 14, machine: 2), RegisterR124Tests.Cast(0, die: 15, machine: 2), RegisterR124Tests.Loss(Stages.Gdc, RejectCategory.Casting, 2, die: 15, machine: 2),   // R128 (L13): on a machine of their own, or the counts contradict each other
            Cast(200, day: 2, die: 16), Loss(Stages.Gdc, RejectCategory.Casting, 1, day: 1, die: 16),   // counted, but not on the day of the reject
            Loss(Stages.Gdc, RejectCategory.Casting, 6, model: 2, die: 21), // same displayed number as SYN-A 1, whose production is not borrowed
            Cast(40, model: 3, die: 31), Cast(10, model: 4, die: 41), Loss(Stages.Final, RejectCategory.CRAM, 11, model: 4, die: 41), Cast(20, model: 4, die: 42), Loss(Stages.Final, RejectCategory.CRAM, 9, die: 99)];
        var r = ReportOf(models, rows); var t = Table(r, ManagementReport.DieWise);
        Assert.Equal(new (string, string, long?, long, long, long, long, decimal?, string)[]
        {
            ("SYN-A", "1", 1000, 25, 5, 6, 31, 3.10m, "Recorded"), ("SYN-A", "2", 500, 0, 0, 0, 0, 0.00m, "Recorded"), ("SYN-A", "3", null, 0, 0, 4, 4, null, "Missing production"),
            ("SYN-A", "4", 0, 0, 0, 0, 0, null, "Zero production"), ("SYN-A", "5", 0, 2, 0, 0, 2, null, "Rejects at zero"), ("SYN-A", "6", 200, 1, 0, 0, 1, 0.50m, "No count on some days"),
            ("SYN-A", "#99", null, 0, 0, 9, 9, null, "Mapping pending · Missing production"), ("SYN-A", "1", 40, 0, 0, 0, 0, 0.00m, "Recorded"), ("SYN-B", "1", null, 6, 0, 0, 6, null, "Missing production"),
            ("SYN-C", "7 (ID 41)", 10, 0, 0, 11, 11, 110.00m, "Rejects above casting"), ("SYN-C", "7 (ID 42)", 20, 0, 0, 0, 0, 0.00m, "Recorded"),
        }, t.Rows.SkipLast(1).Select(x => ((string)x[0]!, (string)x[1]!, (long?)x[2], (long)x[3]!, (long)x[4]!, (long)x[5]!, (long)x[6]!, (decimal?)x[7], (string)x[8]!)));
        Assert.Equal(new object?[] { "Total", null, 1770L, 34L, 5L, 30L, 64L, 3.62m, "Review required" }, t.Rows[^1]);
        // the bridge to the plant total: MR is outside the cavity total and is named
        Assert.Equal([("Overall cavity rejection", 64L), ("Actual MR", 50L), ("Plant rejection", 114L)], Table(r, "Cavity and plant totals").Rows.Select(x => ((string)x[0]!, (long)x[1]!)));
        // every reject can be followed to its booking, and the parts add up to the rows
        var behind = Table(r, "Bookings behind cavity rejection").Rows; Assert.Equal(rows.Count(x => x.Item1.Kind == "Rejection" && x.Item1.Payload.Category != RejectCategory.MR), behind.Count);
        Assert.Equal(64, behind.Sum(x => (int)x[7]!)); Assert.Equal(64L, Table(r, "Cavity rejection by defect").Rows.Sum(x => (long)x[4]!));
        Assert.Equal("Review required", State(r, "Exceptions"));
    }

    [Fact]
    public void The_plant_layout_has_the_agreed_columns_true_fractions_and_live_formulas()
    {
        DefectOption O(int id, string category, string name) => new(id, "x", category, null, name, id, "", "", false, null);
        var catalogue = Enumerable.Range(1, 24).Select(i => O(i, RejectCategory.Casting, "Cast " + i)).Concat(Enumerable.Range(30, 31).Select(i => O(i, RejectCategory.CRAM, "Cram " + i))).ToArray();
        (PostedFact, string)[] rows = [Cast(400), Named(Loss(Stages.Gdc, RejectCategory.Casting, 3), "Cast 24"), Named(Loss(Stages.PostOps, RejectCategory.Casting, 2), "Cast 24"), Named(Loss(Stages.Gdc, RejectCategory.Casting, 1), "=1+1"),
            Loss(Stages.Gdc, RejectCategory.WarmUp, 4), Named(Loss(Stages.Final, RejectCategory.CRAM, 6), "Cram 60"), Loss(Stages.Final, RejectCategory.CRAM, 5, die: 12)];
        var bytes = ReportOf(Models, rows, catalogue).Workbook(); var sheet = Xlsx.Read(new MemoryStream(bytes)).Sheet(DieWiseReport.SheetName)!;
        object? At(string a) { var letters = new string(a.TakeWhile(char.IsLetter).ToArray()); return sheet[int.Parse(a[letters.Length..]) - 1, Xlsx.ColIndex(letters)]; }
        Assert.Equal(["Model", "Cavity", "Casting production", "Warm-up shots", "Total casting rejection", "Cram 30", "Total after-machining rejection", "Overall cavity rejection", "Overall cavity rejection %"],
            new[] { "A6", "B6", "C6", "D6", "AF6", "AG6", "BO6", "BP6", "BQ6" }.Select(a => (string)At(a)!));
        Assert.Equal(("Cast 24", "=1+1", 5.0, 1.0, 4.0), ((string)At("AB6")!, (string)At("AC6")!, (double)At("AB7")!, (double)At("AC7")!, (double)At("D7")!));   // the booking's text stays text
        Assert.Equal((10.0, 6.0, 16.0, 0.04), ((double)At("AF7")!, (double)At("BO7")!, (double)At("BP7")!, (double)At("BQ7")!));   // 16 ÷ 400 as a fraction, not 4
        Assert.Equal(("2", 5.0, "Missing production"), ((string)At("B8")!, (double)At("BP8")!, (string)At("BS8")!)); Assert.Null(At("C8"));
        Assert.Equal(("SYN-B", "No entries", "Total", 21.0), ((string)At("A9")!, (string)At("BS9")!, (string)At("A10")!, (double)At("BP10")!)); Assert.Equal(0.0525, (double)At("BQ10")!, 12);
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(bytes)); var xml = zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/")).Select(e => new StreamReader(e.Open()).ReadToEnd()).Single(x => x.Contains("SUM(D7:AE7)"));
        foreach (var f in new[] { "SUM(AG7:BN7)", "AF7+BO7", "BP7/C7", "SUM(C7:C9)" }) Assert.Contains("<f>" + f + "</f>", xml);
        Assert.DoesNotContain("hidden", xml);   // nothing on the sheet is out of sight
    }

    [Fact]
    public void More_defect_names_than_columns_lose_no_quantity()
    {
        var rows = Enumerable.Range(1, 40).Select(i => Named(Loss(Stages.Gdc, RejectCategory.Casting, i), $"Defect {i:00}")).Prepend(Cast(5000)).ToArray();
        var sheet = Xlsx.Read(new MemoryStream(ReportOf(Models, rows).Workbook())).Sheet(DieWiseReport.SheetName)!;
        Assert.Equal("Other defects", sheet[5, DieWiseReport.CastingLast]); Assert.Equal(820.0, sheet[6, DieWiseReport.CastingTotalAt]);
        Assert.Equal(820.0, Enumerable.Range(DieWiseReport.CastingFirst, 28).Sum(c => sheet[6, c] as double? ?? 0));
    }

    // ---------------------------------------------------------------------------------------------- 1,000 random selections
    static decimal? Hundredths(long n, long? d) => d is not > 0 ? null : (decimal)((new BigInteger(n) * 20000 + d.Value) / (2 * new BigInteger(d.Value))) / 100m;

    [Fact]
    public void A_thousand_random_selections_agree_with_an_independent_calculation()
    {
        var random = new Random(127); int compared = 0, unrated = 0, gapped = 0; string[] kinds = ["cast", "mc", "warm", "gdc", "po", "set", "mr", "cram", "pt", "fi"];
        for (int i = 0; i < 1000; i++)
        {
            var plain = new List<(string Kind, int Day, int Model, int N)>(); var rows = new List<(PostedFact, string)>();
            for (int n = random.Next(1, 25); n > 0; n--)
            {
                var kind = kinds[random.Next(3) == 0 ? random.Next(2) : random.Next(kinds.Length)]; int day = random.Next(1, 4), model = random.Next(1, 3), die = model == 1 ? 11 + random.Next(2) : 21;
                int units = kind is "cast" or "mc" ? random.Next(1, 900) : random.Next(1, 9); plain.Add((kind, day, model, units));
                rows.Add(kind switch
                {
                    "cast" => Cast(units, day, die, model), "mc" => Mc(units, day, model), "warm" => Loss(Stages.Gdc, RejectCategory.WarmUp, units, day, model, die), "gdc" => Loss(Stages.Gdc, RejectCategory.Casting, units, day, model, die),
                    "po" => Loss(Stages.PostOps, RejectCategory.Casting, units, day, model, die), "set" => Loss(Stages.Machining, RejectCategory.Setting, units, day, model, die), "mr" => Loss(Stages.Machining, RejectCategory.MR, units, day, model, die),
                    "cram" => Loss(Stages.Machining, RejectCategory.CRAM, units, day, model, die), "pt" => Loss(Stages.PreTreatment, RejectCategory.CRAM, units, day, model, die), _ => Loss(Stages.Final, RejectCategory.CRAM, units, day, model, die),
                });
            }
            var r = Report((IReadOnlyList<(PostedFact, string)>)rows);
            void Check(Func<(string Kind, int Day, int Model, int N), bool> mine, Func<string, (long?, long?, decimal?)?> shown)
            {
                long Sum(params string[] k) => plain.Where(x => mine(x) && k.Contains(x.Kind)).Sum(x => (long)x.N);
                long? made = plain.Any(x => mine(x) && x.Kind == "cast") ? Sum("cast") : null, net = plain.Any(x => mine(x) && x.Kind == "mc") && Sum("mc") >= Sum("set") ? Sum("mc") - Sum("set") : null;
                foreach (var (name, lost, d) in new[] { ("Consolidated CR", Sum("warm", "gdc", "po"), made), ("Actual MR", Sum("mr"), net), ("Overall CRAM", Sum("cram", "pt", "fi"), net), ("Plant rejection", Sum("warm", "gdc", "po", "mr", "cram", "pt", "fi"), made) })
                {
                    if (shown(name) is not { } x) { Assert.Equal(0, lost); continue; }
                    Assert.Equal((lost, d, Hundredths(lost, d)), (x.Item1 ?? 0, x.Item2, x.Item3)); compared++; if (x.Item3 == null) unrated++;
                }
            }
            Check(_ => true, name => { var x = Rated(r, name); return (x.Item1, x.Item2, x.Item3); });
            foreach (var (group, label, mine) in Enumerable.Range(1, 3).Select(d => ("Day", $"2036-09-0{d}", (Func<(string Kind, int Day, int Model, int N), bool>)(x => x.Day == d))).Concat([("Model", "SYN-A", x => x.Model == 1), ("Model", "SYN-B", x => x.Model == 2)]))
            {
                var cast = Table(r, "Casting and plant rejection by group").Rows.SingleOrDefault(x => Equals(x[0], group) && Equals(x[1], label)); var mach = Table(r, "Machining and CRAM by group").Rows.SingleOrDefault(x => Equals(x[0], group) && Equals(x[1], label));
                Check(mine, name => name switch
                {
                    "Consolidated CR" => cast == null ? null : ((long?)cast[6], (long?)cast[2], (decimal?)cast[7]), "Plant rejection" => cast == null ? null : ((long?)cast[10], (long?)cast[2], (decimal?)cast[11]),
                    "Actual MR" => mach == null ? null : ((long?)mach[5], (long?)mach[4], (decimal?)mach[6]), _ => mach == null ? null : ((long?)mach[10], (long?)mach[4], (decimal?)mach[11]),
                });
            }
            // a reject whose model was not counted that day is always named, and then the summary is never Clear
            bool Counted(bool casting, int day, int model) => plain.Any(x => x.Kind == (casting ? "cast" : "mc") && x.Day == day && x.Model == model) &&
                (casting || plain.Where(x => x.Day == day && x.Model == model && x.Kind == "mc").Sum(x => x.N) >= plain.Where(x => x.Day == day && x.Model == model && x.Kind == "set").Sum(x => x.N));
            var gaps = plain.Count(x => x.Kind is not ("cast" or "mc" or "set") && !Counted(x.Kind is "warm" or "gdc" or "po", x.Day, x.Model));
            Assert.Equal(gaps, Table(r, "Rejects outside the analysis rate").Rows.Count(x => x[6] is not "Warm-up shown apart"));
            if (gaps > 0) { gapped++; Assert.Equal("Review required", State(r, "Exceptions")); }
        }
        Assert.True(compared > 15000 && unrated > 1000 && gapped is > 300 and < 1000, $"{compared} compared, {unrated} without a rate, {gapped} with a gap");
    }

    /// <summary>The reviewer's synthetic cases, with the reviewer's expected results: every one through the shared rule and through the management report.
    /// A missing count is null. The last case adds the quantities of the first two; its rates are not the average of theirs.</summary>
    [Theory]
    [InlineData("A", 1000, 10, 2, 3, 200, 4, 6, 3, 2, 2, 15, 196, 7, 28, 1.50, 3.06, 3.57, 2.80)]
    [InlineData("B warm-up only", 250, 0, 5, 0, 100, 0, 0, 0, 0, 0, 5, 100, 0, 5, 2.00, 0.00, 0.00, 2.00)]
    [InlineData("C Post Operations only", 400, 0, 0, 4, 100, 0, 0, 0, 0, 0, 4, 100, 0, 4, 1.00, 0.00, 0.00, 1.00)]
    [InlineData("D CRAM is not MR", 800, 0, 0, 0, 125, 25, 0, 1, 2, 3, 0, 100, 6, 6, 0.00, 0.00, 6.00, 0.75)]
    [InlineData("E every wheel used for setting", 100, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, null, 1, 2, 0.00, null, null, 2.00)]
    [InlineData("F casting count of zero", 0, 0, 1, 0, 50, 0, 1, 0, 0, 0, 1, 50, 0, 2, null, 2.00, 0.00, null)]
    [InlineData("G no casting count", null, 0, 0, 1, 50, 0, 0, 0, 1, 0, 1, 50, 1, 2, null, 0.00, 2.00, null)]
    [InlineData("H machining count of zero", 200, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 1, 0.00, null, null, 0.50)]
    [InlineData("I no machining count", 100, 0, 0, 0, null, 0, 0, 0, 0, 1, 0, null, 1, 1, 0.00, null, null, 1.00)]
    [InlineData("A and B", 1250, 10, 7, 3, 300, 4, 6, 3, 2, 2, 20, 296, 7, 33, 1.60, 2.03, 2.36, 2.64)]
    public void The_reviewers_synthetic_cases(string name, int? cast, int casting, int warm, int po, int? gross, int setting, int mr, int mc, int pt, int fi, int cr, int? net, int cram, int plant, double? crPct, double? mrPct, double? cramPct, double? plantPct)
    {
        var rows = new List<(PostedFact Fact, string Stage)>();
        if (name == "A and B") rows.AddRange([Cast(1000), Cast(250, 2), Mc(200), Mc(100, 2)]);
        else { if (cast is int c) rows.Add(Cast(c)); if (gross is int g) rows.Add(Mc(g)); }
        foreach (var (stage, category, n) in new[] { (Stages.Gdc, RejectCategory.Casting, casting), (Stages.Gdc, RejectCategory.WarmUp, warm), (Stages.PostOps, RejectCategory.Casting, po), (Stages.Machining, RejectCategory.Setting, setting),
                     (Stages.Machining, RejectCategory.MR, mr), (Stages.Machining, RejectCategory.CRAM, mc), (Stages.PreTreatment, RejectCategory.CRAM, pt), (Stages.Final, RejectCategory.CRAM, fi) }) if (n > 0) rows.Add(Loss(stage, category, n));
        var stages = rows.ToDictionary(x => x.Fact.SubmissionId, x => x.Stage); var q = PlantRates.Of(rows.Select(x => x.Fact), f => stages[f.SubmissionId]);
        Assert.Equal((cr, cram, plant), ((int)q.Cr, (int)q.Cram, (int)(q.Cr + q.Mr + q.Cram))); Assert.Equal((cast, gross), ((int?)q.Casting, (int?)q.Gross));
        if (net is not null || gross is null) Assert.Equal(net, (int?)q.Machining);
        var made = q.Machining; decimal? P(double? x) => x is double v ? (decimal)v : null;
        Assert.Equal((P(crPct), P(mrPct), P(cramPct), P(plantPct)), (PlantRates.Percent(q.Cr, q.Casting), PlantRates.Percent(q.Mr, made), PlantRates.Percent(q.Cram, made), PlantRates.Percent(q.Cr + q.Mr + q.Cram, q.Casting)));
        var r = Report(rows); (long?, decimal?) Shown(string measure) { var x = Rated(r, measure); return (x.Item1, x.Item3); }
        Assert.Equal(((long?)cr, P(crPct)), Shown("Consolidated CR")); Assert.Equal(((long?)mr, P(mrPct)), Shown("Actual MR"));
        Assert.Equal(((long?)cram, P(cramPct)), Shown("Overall CRAM")); Assert.Equal(((long?)plant, P(plantPct)), Shown("Plant rejection"));
    }

    [Fact]
    public void The_cavity_sheet_keeps_the_plants_column_order_whatever_the_catalogue_has()
    {
        // the register's list has no crack columns and another order; one recorded name has no column on the plant's sheet
        DefectOption O(int id, string stage, string category, string name) => new(id, stage, category, null, name, id, "", "", false, null);
        DefectOption[] list = [O(1, "GDC", "Casting", "Spk Non-Filling"), O(2, "GDC", "Casting", "Bore B/H"), O(3, "MC", "CRAM", "Dent"), O(4, "PT", "CRAM", "SYN-NEW")];
        (PostedFact, string)[] rows = [Cast(100), Named(Loss(Stages.Gdc, RejectCategory.Casting, 5), "Spk Non-Filling"), Named(Loss(Stages.PostOps, RejectCategory.Casting, 2), "Bore B/H"), Loss(Stages.Gdc, RejectCategory.WarmUp, 1),
            Named(Loss(Stages.Final, RejectCategory.CRAM, 3), "DENT"), Named(Loss(Stages.Machining, RejectCategory.CRAM, 1), "Dent"), Named(Loss(Stages.PreTreatment, RejectCategory.CRAM, 4), "SYN-NEW")];
        var g = Xlsx.Read(new MemoryStream(ReportOf(Models, rows, list).Workbook())).Sheet(DieWiseReport.SheetName); int At(string column) => Xlsx.ColIndex(column);
        foreach (var (column, name) in new[] { ("D", "Warm-up shots"), ("E", "Bore B/H"), ("K", "Hub Crack"), ("L", "Spoke Crack"), ("M", "Spk Non-Filling"), ("AE", "Others"), ("AG", "C.I. RING UNCLEAN"), ("BB", "DENT"), ("BN", "Other defects") }) Assert.Equal(name, g.Text(5, At(column)));
        Assert.Equal((1d, 2d, 5d, 8d), (g[6, At("D")], g[6, At("E")], g[6, At("M")], Convert.ToDouble(g[6, At("AF")]))); Assert.Equal((4d, 4d, 8d, 16d), (g[6, At("BB")], g[6, At("BN")], Convert.ToDouble(g[6, At("BO")]), Convert.ToDouble(g[6, At("BP")])));
    }

    [Fact]   // R129: a defect with an export name stood in its own column in the DPR export and under "Other defects" on the cavity sheet
    public void The_cavity_sheet_places_a_defect_under_its_export_name()
    {
        DefectOption O(int id, string stage, string category, string name, string? alias = null) => new(id, stage, category, null, name, id, "", "", false, null, ExportAlias: alias);
        DefectOption[] list = [O(1, "GDC", "Casting", "Bore B/H"), O(2, "PO", "Casting", "SYN bore hole", "Bore B/H"), O(3, "FI", "CRAM", "SYN pin", "PIN DEEP"), O(4, "PT", "CRAM", "SYN dent", "DENT"), O(5, "FI", "CRAM", "SYN dent", "PIN DEEP")];
        (PostedFact, string)[] rows = [Cast(100), Named(Loss(Stages.Gdc, RejectCategory.Casting, 5), "Bore B/H"), Named(Loss(Stages.PostOps, RejectCategory.Casting, 2), "SYN bore hole"), Named(Loss(Stages.Final, RejectCategory.CRAM, 3), "SYN pin"),
            Named(Loss(Stages.Final, RejectCategory.CRAM, 4), "SYN dent")];
        var g = Xlsx.Read(new MemoryStream(ReportOf(Models, rows, list).Workbook())).Sheet(DieWiseReport.SheetName); double At(string column) => Convert.ToDouble(g[6, Xlsx.ColIndex(column)] ?? 0d);
        Assert.Equal(("Bore B/H", "PIN DEEP", "Other defects"), (g.Text(5, Xlsx.ColIndex("E")), g.Text(5, Xlsx.ColIndex("AP")), g.Text(5, Xlsx.ColIndex("BN"))));
        Assert.Equal((7d, 7d, 3d, 4d, 7d, 14d), (At("E"), At("AF"), At("AP"), At("BN"), At("BO"), At("BP")));   // two export names for one name: it is counted with the others
    }
}
