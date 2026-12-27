using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R124. Missing, zero and incomplete production, and the production behind PO, PT and FI. Synthetic data only.
/// The expected figures are written out by hand; none comes from the code under test.</summary>
public class RegisterR124Tests
{
    static readonly ModelInfo[] Models = [new(1, "SYN-A", true, [new(11, 1, "1", true), new(12, 1, "2", true)]), new(2, "SYN-B", true, [new(21, 2, "1", true)])];
    static readonly Dictionary<int, string> Machines = new() { { 1, "SYN-M1" }, { 2, "SYN-M2" } };

    static DateOnly Day(int d) => new DateOnly(2036, 9, 1).AddDays(d - 1);
    internal static (PostedFact, string) Mc(int made, int day = 1, string shift = "S1", int? model = 1, int machine = 1) =>
        (new(Guid.NewGuid(), "Production", 2, Day(day), shift, new() { MachineId = machine, ModelId = made == 0 && model == 0 ? null : model, Produced = made, GrossMachining = true }, DateTime.UnixEpoch), Stages.Machining);
    internal static (PostedFact, string) Cast(int made, int day = 1, string shift = "S1", int model = 1, int die = 11, int machine = 1) =>
        (new(Guid.NewGuid(), "Production", 1, Day(day), shift, new() { MachineId = machine, ModelId = model, DieId = die, CastingCell = "SYN-1", Produced = made }, DateTime.UnixEpoch), Stages.Gdc);
    internal static (PostedFact, string) Loss(string stage, string category, int n, int day = 1, string shift = "S1", int model = 1, int die = 11, int machine = 1) =>
        (new(Guid.NewGuid(), "Rejection", stage == Stages.Gdc ? 1 : 2, Day(day), shift, new() { MachineId = stage is Stages.Machining or Stages.Gdc ? machine : null, CastingCell = stage == Stages.Gdc ? "SYN-1" : null,
            ModelId = model, DieId = die, Quantity = n, Category = category, DetectionStage = stage, Defect = "SYN" }, DateTime.UnixEpoch), stage);

    static ManagementReport Build(params (PostedFact Fact, string Stage)[] rows)
    {
        bool Machining(PostedFact f, string s) => s == Stages.Machining;
        var facts = rows.Select(r => r.Fact).ToArray();
        var r = ManagementReport.Build("2036-09", "S1+S2", true, DateTime.UnixEpoch, DateTime.UnixEpoch.AddDays(1),
            rows.Where(x => Machining(x.Fact, x.Stage)).Select(x => x.Fact).ToArray(), [], Models, Machines, id => "SYN-C" + id, [], confirmedRules: true);
        r.ApplyConfirmed(facts, rows.ToDictionary(x => x.Fact.SubmissionId, x => x.Stage), Models, Machines, id => "SYN-C" + id);
        return r;
    }
    static object?[] StageRow(ManagementReport r, string stage) => r.Tables.Single(t => t.Name == "Stage performance").Rows.Single(x => (string)x[0]! == stage);
    static List<object?[]> Table(ManagementReport r, string name) => r.Tables.Concat(r.Tables.SelectMany(t => t.Breakdown)).Single(t => t.Name == name).Rows;
    static object?[] Shifts(ManagementReport r) => r.Tables.Single(t => t.Name == "Shift comparison").Rows.Single(x => (string)x[0]! == "Total");

    [Fact]
    public void The_mandatory_example_holds_in_every_view()
    {
        // 200 gross, 10 rejected in total of which 4 setting: 196 actual, 6 MR, 190 good, 6 / 196 = 3.0612%. CRAM is not MR.
        var r = Build(Mc(200), Loss(Stages.Machining, RejectCategory.Setting, 4), Loss(Stages.Machining, RejectCategory.MR, 6), Loss(Stages.Machining, RejectCategory.CRAM, 5));
        Assert.Equal(new object?[] { "Total", 200L, 4L, 6L, 3.06m, "Recorded" }, Shifts(r));
        Assert.Equal(new object?[] { Stages.Machining, 6L, 196L, 4L, 3.06m, "Recorded" }, StageRow(r, Stages.Machining));
        Assert.Equal(new object?[] { 200L, 10L, 4L, 196L, 6L, 190L, 3.06m }, Table(r, "Machining balance").Single());
        foreach (var dimension in new[] { "Model", "Customer", "Machine" })
            Assert.Equal((6L, 196L, 3.06m), Table(r, "MC | Approved counts").Where(x => (string)x[0]! == dimension).Select(x => ((long)x[2]!, (long)x[3]!, (decimal)x[4]!)).Single());
    }

    /// <summary>W2, cases 1 to 14: made, MR and setting on one machine, and what the month then shows.</summary>
    [Fact]
    public void Every_state_of_a_missing_or_zero_count_is_told_apart()
    {
        var mr = Loss(Stages.Machining, RejectCategory.MR, 1);
        (decimal? Rate, string State) Of(params (PostedFact, string)[] rows) { var x = StageRow(Build(rows), Stages.Machining); return ((decimal?)x[4], (string)x[5]!); }
        Assert.Equal((0m, "Recorded"), Of(Mc(100)));                                                             // 1
        Assert.Equal((null, "Zero production"), Of(Mc(0, model: 0)));                                             // 2
        Assert.Equal((null, "Rejects at zero"), Of(Mc(0, model: 0), mr));                                         // 3
        Assert.Equal((null, "Missing production"), Of(mr));                                                       // 4
        Assert.Empty(Build().Tables.Single(t => t.Name == "Shift comparison").Rows);                              // 5: no entry, no row, no 0%
        Assert.Contains("Conflicting counts", Of(Mc(100), Mc(0, model: 0), mr).State);                            // 6
        Assert.Equal((null, "Check deductions"), Of(Mc(4), Loss(Stages.Machining, RejectCategory.Setting, 4), mr));   // 7: nothing left to rate
        Assert.Equal((null, "Check deductions"), Of(Mc(4), Loss(Stages.Machining, RejectCategory.Setting, 6)));   // 8
        Assert.Equal("Check deductions", Of(Mc(10), Loss(Stages.Machining, RejectCategory.MR, 11)).State);        // 9
        Assert.Equal((null, "Missing production"), Of(Loss(Stages.Machining, RejectCategory.MR, 1, day: 30)));    // 10
        // 11: the reject stays on its own day, although the next day has production
        var next = Build(Mc(100, day: 2), mr);
        Assert.Equal((1m, "Missing production"), ((decimal?)StageRow(next, Stages.Machining)[4], (string)StageRow(next, Stages.Machining)[5]!));
        Assert.Equal(new object?[] { "2036-09-01", null, 0L, 1L, null, "Missing production" }, Table(next, "Daily reconciliation").First());
        Assert.Equal(new object?[] { "2036-09-02", 100L, 0L, 0L, 0m, "Recorded" }, Table(next, "Daily reconciliation").Last());
        Assert.Equal("Missing production", Of(Mc(100, model: 2), mr).State);                                      // 13: another model's count is not borrowed
        Assert.Equal("Missing production", Of(Mc(100, shift: "S2"), mr).State);                                   // 14: nor another shift's
    }

    /// <summary>W2, case 12: a reject on the last day of the month and production on the first day of the next. The month is not completed from the
    /// next one, on the report or in the machining workbook, and the next month does not show the reject.</summary>
    [Fact]
    public void Production_of_the_next_month_never_covers_a_reject_of_this_one()
    {
        var facts = new[] { Loss(Stages.Machining, RejectCategory.MR, 1, day: 30).Item1, Mc(100, day: 31).Item1 };   // 30 September and 1 October
        Assert.Equal(["2036-09-30", "2036-10-01"], facts.Select(f => f.ProductionDate.ToString("yyyy-MM-dd")));
        string?[] Overall(string month)
        {
            var s = Xlsx.Read(new MemoryStream(MachiningReview.Write(month, "S1+S2", facts, Models, new HashSet<int> { 2 }, id => "SYN-C" + id, true, confirmed: true))).Sheet("Machining formula");
            var row = Enumerable.Range(0, s.MaxRow + 1).Single(i => s.Text(i, 0) == "Overall");
            return [s.Text(row, 2), s.Text(row, 5), s.Text(row, 7), s.Text(row, 9)];   // punched, MR, rate, coverage
        }
        Assert.Equal(["", "1", "", "Missing production"], Overall("2036-09"));
        Assert.Equal(["100", "0", "0", "Recorded"], Overall("2036-10"));
    }

    /// <summary>W2, case 13, on the stages that use an earlier stage's production. R123 showed a plain rate here.</summary>
    [Theory]
    [InlineData("PO")]
    [InlineData("PT")]
    [InlineData("FI")]
    public void One_model_never_hides_anothers_missing_production_downstream(string stage)
    {
        (PostedFact, string) Made(int n, int model) => stage == "PO" ? Cast(n, model: model, die: model == 1 ? 11 : 21, machine: model) : Mc(n, model: model, machine: model);
        var lost = Loss(stage, RejectCategory.Casting, 3);
        var hidden = Build(Made(500, 2), lost);
        Assert.Equal("Missing production", StageRow(hidden, stage)[5]);
        Assert.Equal("Rejects at zero", StageRow(Build(Made(500, 2), Made(0, 1), lost), stage)[5]);
        Assert.Equal("Check deductions", StageRow(Build(Made(500, 2), Made(2, 1), lost), stage)[5]);
        Assert.Equal(stage == "PO" ? "Recorded" : "Period comparison", StageRow(Build(Made(500, 2), Made(100, 1), lost), stage)[5]);
        // the booking behind the warning is named
        var id = lost.Item1.SubmissionId.ToString();
        Assert.Contains(Table(hidden, "Downstream source exceptions"), x => (string)x[^1]! == id && (string)x[^2]! == "Missing production");
    }

    /// <summary>One model's setting above its own count must not be taken from another model's production.</summary>
    [Theory]
    [InlineData("PT")]
    [InlineData("FI")]
    public void Setting_above_one_models_count_is_flagged_in_the_downstream_total(string stage)
    {
        var r = Build(Mc(100, model: 2), Mc(4, model: 1), Loss(Stages.Machining, RejectCategory.Setting, 10), Loss(stage, RejectCategory.CRAM, 1, model: 2, die: 21));
        Assert.Equal("Check deductions", StageRow(r, stage)[5]);
        Assert.Equal("Period comparison", Table(r, stage + " | Approved counts").Single(x => (string)x[0]! == "Model" && (string)x[1]! == "SYN-B")[^1]);
    }

    /// <summary>PT and FI are rated on machining production. A machining shift with rejects and no count leaves that production short.</summary>
    [Theory]
    [InlineData("PT")]
    [InlineData("FI")]
    public void A_known_gap_in_machining_production_is_said_on_the_stages_that_use_it(string stage)
    {
        var gap = Loss(Stages.Machining, RejectCategory.MR, 1, shift: "S2");
        var r = Build(Mc(100), gap, Loss(stage, RejectCategory.CRAM, 1));
        Assert.Equal(new object?[] { stage, 1L, 100L, 0L, 1m, "Missing production" }, StageRow(r, stage));
        Assert.Contains(Table(r, "Bookings behind production checks"), x => (string)x[^1]! == gap.Item1.SubmissionId.ToString());
    }

    [Fact]
    public void Every_production_check_names_all_its_bookings()
    {
        var rows = new[] { Mc(100), Mc(0, model: 0), Loss(Stages.Machining, RejectCategory.MR, 2), Mc(50, day: 3), Loss(Stages.Machining, RejectCategory.MR, 60, day: 3), Mc(10, day: 4) };
        var r = Build(rows);
        var named = Table(r, "Bookings behind production checks").Select(x => (string)x[^1]!).ToList();
        Assert.Equal(rows.Take(5).Select(x => x.Item1.SubmissionId.ToString()).Order(), named.Order());   // day 4 is in order and is not listed
        Assert.Equal(named.Count, named.Distinct().Count());
    }

    [Theory]
    [InlineData("PT", 1, 0.51)]
    [InlineData("PT", 2, 1.02)]
    [InlineData("FI", 6, 3.06)]
    public void PT_and_FI_use_machining_less_setting_and_never_less_MR(string stage, int rejected, double expected)
    {
        var r = Build(Mc(200), Loss(Stages.Machining, RejectCategory.Setting, 4), Loss(Stages.Machining, RejectCategory.MR, 6), Loss(stage, RejectCategory.Casting, rejected));
        Assert.Equal((196L, (decimal)expected), ((long)StageRow(r, stage)[2]!, (decimal)StageRow(r, stage)[4]!));
    }

    /// <summary>Two models can use the same cavity number: a casting count and its rejects stay with their own model.</summary>
    [Fact]
    public void A_shared_cavity_number_is_never_mixed_between_models()
    {
        var r = Build(Cast(100, model: 1, die: 11), Cast(400, model: 2, die: 21), Loss(Stages.Final, RejectCategory.CRAM, 2, model: 1, die: 11), Loss(Stages.Final, RejectCategory.CRAM, 2, model: 1, die: 12));
        var rows = Table(r, "FI | Approved counts").Where(x => (string)x[0]! == "Cavity").ToDictionary(x => (string)x[1]!);
        Assert.Equal((100L, 2m), ((long)rows["SYN-A / 1"][3]!, (decimal)rows["SYN-A / 1"][4]!));
        Assert.Equal((null, "Missing production"), (rows["SYN-A / 2"][4], (string)rows["SYN-A / 2"][^1]!));   // never cast: no rate
        Assert.Equal((400L, 0L), ((long)rows["SYN-B / 1"][3]!, (long)rows["SYN-B / 1"][2]!));
    }

    // R124: the previous day's allocation, minute by minute in plant time. No tablet clock is used; the server's time is.
    [Theory]
    [InlineData(null, "2036-03-01T06:00", true)]    // the production day begins
    [InlineData(null, "2036-03-01T08:59", true)]
    [InlineData(null, "2036-03-01T09:00", true)]    // the daily update window
    [InlineData(null, "2036-03-01T09:59", true)]
    [InlineData(null, "2036-03-01T10:00", false)]   // the cut-off itself
    [InlineData(null, "2036-03-01T18:00", false)]   // S2
    [InlineData(null, "2036-03-02T00:10", false)]   // S2 after midnight: still the 1st of March, past its cut-off
    [InlineData("09:00", "2036-03-01T08:59", true)]
    [InlineData("09:00", "2036-03-01T09:00", false)]
    public void The_previous_allocation_ends_at_the_cut_off_in_plant_time(string? by, string plant, bool carries)
    {
        var options = new RegisterOptions(null, true, ConfirmedRules: true, AllowPreviousAllocation: true, AllocationStart: new TimeOnly(6, 0), DailyAssignmentBy: by == null ? null : TimeOnly.Parse(by, System.Globalization.CultureInfo.InvariantCulture));
        var utc = DateTime.SpecifyKind(DateTime.Parse(plant, System.Globalization.CultureInfo.InvariantCulture).AddMinutes(-330), DateTimeKind.Utc);
        Assert.Equal(carries, options.CarriesAllocation(new DateOnly(2036, 3, 1), utc));
        Assert.False((options with { AllowPreviousAllocation = false }).CarriesAllocation(new DateOnly(2036, 3, 1), utc));   // the plant profile: never
        Assert.False((options with { Synthetic = false }).CarriesAllocation(new DateOnly(2036, 3, 1), utc));
    }

    [Fact]
    public void R130_Check_the_day_without_hiding_an_absent_shift()
    {
        var r=Build(Mc(20),Mc(80,shift:"S2"),Loss("MC","MR",25),Loss("MC","MR",5,shift:"S2"));
        Assert.Empty(Table(r,"Output exceptions"));
        var row=StageRow(r,"MC");
        Assert.Equal(30m,row[4]);
        Assert.DoesNotContain("Check deductions",row[5]?.ToString() ?? "");
        var absent=Build(Mc(20),Loss("MC","MR",1,shift:"S2"));
        Assert.Contains("Missing production",StageRow(absent,"MC")[5]?.ToString() ?? "");
    }

    [Fact]
    public void R132_Cram_excess_keeps_missing_production_visible()
    {
        var r=Build(Mc(2),Loss("MC","MR",1,machine:2),Loss("PT","CRAM",3));
        Assert.Contains("Missing production", Assert.Single(Table(r,"Daily CRAM excess"))[5]?.ToString() ?? "");
    }

    [Fact]
    public void R130_Cram_above_day_net_keeps_each_source_booking()
    {
        var r=Build(Mc(100),Loss("MC","Setting",5),Loss("PT","CRAM",49),Loss("FI","CRAM",49));
        var excess=Table(r,"Daily CRAM excess");
        Assert.Equal(2,excess.Count);
        Assert.Equal(2,excess.Select(row=>row[^1]).Distinct().Count());
        Assert.All(excess,row=>Assert.Equal(3L,Convert.ToInt64(row[4])));
        Assert.Empty(Table(r,"Downstream link review"));
    }

    [Fact]
    public void R130_Final_rework_remains_open_in_original_period_and_resolves_in_next()
    {
        var id = Guid.NewGuid(); var at = new DateTime(2036,9,20,1,0,0,DateTimeKind.Utc);
        var final = new DateTime(2036,10,3,0,30,0,DateTimeKind.Utc);
        var original = new Submission { SubmissionId=id, ShopId=1, StationCode="SYN",
            ProductionDate=Day(20), ShiftCode="S1", Kind=RegisterKinds.Rework, CurrentVersion=1,
            ApprovedVersion=1, ApprovedAt=at, Status=SubmissionStatus.Approved,
            Versions=[new(1,new RegisterPayload {Quantity=1},1,at,null)],
            Decisions=[new(1,Decisions.Approve,3,at,null,null,null,Seq:1),
            new(1,Decisions.ReworkFail,2,final,null,null,null,Seq:2,EffectiveId:id,EffectiveVersion:1)] };
        var prior=ManagementReport.Build("2036-09","S1+S2",true,at,final.AddDays(1),[],[],Models,Machines,_=>null,[original],confirmedRules:true);
        Assert.Equal(0,Table(prior,"Recorded rework decisions").Single()[2]);
        Assert.Equal(1,Table(prior,"Rework checks").Single()[1]);
        var next=ManagementReport.Build("2036-10","S1+S2",true,final,final.AddDays(1),[],[],Models,Machines,_=>null,[],
            confirmedRules:true,openingRework:[original],openingUtc:final);
        var entry=Assert.Single(Table(next,"Opening rework for physical verification"));
        Assert.Equal(1,entry[3]); Assert.Equal(1,entry[5]); Assert.Equal(0,entry[6]);
    }
}
