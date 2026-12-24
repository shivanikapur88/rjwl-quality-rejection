using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

// R112: plant replies C6 (PT and FI basis), D10 (Plant Head baseline), A3 (daily allocation deadline) and D11 (received after
// shift close). Synthetic data only.
public class RegisterR112Tests
{
    [Fact]
    public void R114_carry_is_refused_outside_synthetic_review()
    {
        var day = new DateOnly(2036,9,2);
        var clock = new DateTime(2036,9,2,4,15,0,DateTimeKind.Utc);
        var live = new RegisterOptions(null,false,ConfirmedRules:true,AllowPreviousAllocation:true);
        Assert.Contains("AllowPreviousAllocation",live.MonthEndProblem());
        Assert.False(live.CarriesAllocation(day,clock));
        var synthetic = live with { Synthetic=true };
        Assert.True(synthetic.CarriesAllocation(day,clock));
        Assert.False(synthetic.CarriesAllocation(day,clock.AddMinutes(15)));
        Assert.False(synthetic.CarriesAllocation(day,clock.AddHours(-4)));
    }

    static readonly ModelInfo[] Models = [new(1,"SYN-A",true,[new(5,1,"X",true)])];
    static readonly Dictionary<int,string> Machines = new(){{1,"SYN-M1"}};

    static (PostedFact Fact, string Stage) Count(int produced, bool gross = true, string shift = "S1") =>
        (new(Guid.NewGuid(),"Production",1,new(2036,9,1),shift,new(){ MachineId=1, ModelId=1, Produced=produced,
            GrossMachining=gross ? true : null },DateTime.UnixEpoch), Stages.Machining);
    static (PostedFact Fact, string Stage) Loss(string stage, string category, int quantity, int day = 1) =>
        (new(Guid.NewGuid(),"Rejection",1,new(2036,9,day),"S1",new(){ MachineId=stage==Stages.Machining ? 1 : null,
            ModelId=1, DieId=5, Quantity=quantity, Category=category, DetectionStage=stage },DateTime.UnixEpoch), stage);

    static ManagementReport Build(params (PostedFact Fact, string Stage)[] rows)
    {
        var facts = rows.Select(r => r.Fact).ToArray();
        var r = ManagementReport.Build("2036-09","S1+S2",true,DateTime.UnixEpoch,DateTime.UnixEpoch.AddDays(1),
            facts,[],Models,Machines,id=>"SYN-C"+id,[],confirmedRules:true);
        r.ApplyConfirmed(facts,rows.ToDictionary(x=>x.Fact.SubmissionId,x=>x.Stage),Models,Machines,id=>"SYN-C"+id);
        return r;
    }
    static List<object?[]> Counts(ManagementReport r, string stage) =>
        r.Tables.SelectMany(t=>t.Breakdown).Single(t=>t.Name==stage+" | Approved counts").Rows;

    [Theory]
    [InlineData("PT")]
    [InlineData("FI")]
    public void Downstream_rate_uses_machining_actual_excluding_setting(string stage)
    {
        // 200 machined including 4 setting wheels: actual production is 196. Two wheels rejected the next day.
        var report = Build(Count(200), Loss(Stages.Machining,RejectCategory.Setting,4), Loss(Stages.Machining,RejectCategory.MR,6),
            Loss(stage,RejectCategory.Casting,2,day:2));
        var row = report.Tables.Single(t=>t.Name=="Stage performance").Rows.Single(r=>(string)r[0]==stage);
        Assert.Equal(2L,row[1]);
        Assert.Equal(196L,row[2]);
        Assert.Equal(4L,row[3]);   // Sonnet review L7: the setting deducted is shown
        Assert.Equal(1.02m,row[4]);
        // R126: the day they were found on has no count. The figures are the same; the state says so (Astra R125 L1).
        Assert.Equal("No count on some days",row[5]);
        foreach (var dimension in new[]{"Model","Customer"})
        {
            var line = Counts(report,stage).Single(r=>(string)r[0]==dimension);
            Assert.Equal(new object?[]{dimension,dimension=="Model"?"SYN-A":"SYN-C1",2L,196L,1.02m,"MC actual excluding setting","No count on some days"},line);
        }
        // Machine links between stages are still not approved.
        Assert.All(Counts(report,stage).Where(r=>(string)r[0]=="Machine"),r=>Assert.Equal("Mapping pending",r[^1]));
        // The machining MR rate is unchanged: 6 / 196.
        Assert.Equal(3.06m,report.Tables.Single(t=>t.Name=="Stage performance").Rows.Single(r=>(string)r[0]==Stages.Machining)[4]);
    }

    [Fact]
    public void Historical_net_is_not_reduced_by_setting_twice()
    {
        var report = Build(Count(196,gross:false), Loss(Stages.Machining,RejectCategory.Setting,4), Loss(Stages.Final,RejectCategory.CRAM,2));
        var row = report.Tables.Single(t=>t.Name=="Stage performance").Rows.Single(r=>(string)r[0]==Stages.Final);
        Assert.Equal(196L,row[2]);
        Assert.Null(row[3]);   // a net count had nothing deducted
        Assert.Equal(1.02m,row[4]);
    }

    [Fact]
    public void Downstream_flags_missing_zero_mixed_and_excess()
    {
        string Check(params (PostedFact, string)[] rows) =>
            (string)Build(rows).Tables.Single(t=>t.Name=="Stage performance").Rows.Single(r=>(string)r[0]==Stages.PreTreatment)[5]!;
        var loss = Loss(Stages.PreTreatment,RejectCategory.Casting,3);
        Assert.Equal("Missing production",Check(loss));
        Assert.Equal("Rejects at zero",Check(Count(0),loss));
        Assert.Equal("Check deductions",Check(Count(2),loss));
        // Review L4: setting above the machining count leaves no actual production; this is a deduction to check, not a gap.
        Assert.Equal("Check deductions",Check(Count(4),Loss(Stages.Machining,RejectCategory.Setting,6),loss));
        Assert.Equal("Mixed basis",Check(Count(100),Count(50,gross:false,shift:"S2"),loss));
        Assert.Null(Build(Count(100),Count(50,gross:false,shift:"S2"),loss).Tables.Single(t=>t.Name=="Stage performance")
            .Rows.Single(r=>(string)r[0]==Stages.PreTreatment)[4]);
    }

    [Fact]
    public void Plant_head_baseline_is_confirmed_at_production_day_start()
    {
        var report = Build(Count(100));
        var bridge = report.Tables.Single(t=>t.Name=="Plant Head review").Breakdown;
        Assert.Equal(new object?[]{"Confirmed","Start of the production day"},bridge.Single(t=>t.Name=="Reporting baseline").Rows.Single());
        Assert.Contains(bridge,t=>t.Name=="Machining MR • production-day baseline");
        var definitions = report.Tables.Single(t=>t.Name=="Calculation definitions").Rows;
        Assert.Contains(definitions,r=>(string)r[0]=="PT and FI" && (string)r[2]=="MC actual production excluding setting");
        Assert.DoesNotContain(definitions,r=>r.Any(v=>v is string s && s.Contains("pending",StringComparison.OrdinalIgnoreCase) && (string)r[0]=="PT and FI"));
    }

    // R112 (plant reply A3): the allocation is updated between 09:00 and 10:00 plant time.
    [Theory]
    [InlineData("2036-09-02T00:30:00Z", true)]    // 06:00 IST, start of S1
    [InlineData("2036-09-02T04:29:59Z", true)]    // 09:59:59 IST
    [InlineData("2036-09-02T04:30:00Z", false)]   // 10:00 IST
    [InlineData("2036-09-02T13:00:00Z", false)]   // 18:30 IST, S2
    public void Previous_allocation_counts_until_the_daily_update(string at, bool carried)
    {
        var day = new DateOnly(2036,9,2);
        DailyCell yesterday = new(day.AddDays(-1),"SYN-A",1,1,5), today = new(day,"SYN-A",2,1,5);
        var options = new RegisterOptions(null,true,Enabled:true,ApprovalLevels:2,ConfirmedRules:true,CastingCells:["SYN-A"],
            RequireDailyAssignments:true,AllowPreviousAllocation:true) with { Maker = new MakerFlow([], [yesterday]) };
        var when = DateTime.Parse(at,null,System.Globalization.DateTimeStyles.AdjustToUniversal);
        var p = new RegisterPayload { CastingCell="SYN-A", MachineId=1, ModelId=1, DieId=5, Quantity=1, Category=RejectCategory.Casting };
        var message = options.Maker!.Check(options,Stages.Gdc,RegisterKinds.Rejection,p,day,null,when);
        Assert.Equal(carried, message == null);
        Assert.Equal(carried ? 2 : 1,options.Maker.Effective(options,day,when).Length);
        Assert.NotNull(options.Maker.Check(options with { AllowPreviousAllocation=false },Stages.Gdc,RegisterKinds.Rejection,p,day,null,when));
        options=options with { Maker = new MakerFlow([], [yesterday,today]) };
        Assert.NotNull(options.Maker.Check(options,Stages.Gdc,RegisterKinds.Rejection,p,day,null,when));
        Assert.Null(options.Maker.Check(options,Stages.Gdc,RegisterKinds.Rejection,p with { MachineId=2 },day,null,when));
        Assert.Equal(2, options.Maker.Effective(options,day,when).Length);
        Assert.Contains(options.Maker.Effective(options,day,when), a => a == yesterday);
        // Without the confirmed plant rules nothing is carried.
        Assert.NotNull(options.Maker.Check(options with { ConfirmedRules=false },Stages.Gdc,RegisterKinds.Rejection,p,day,null,when));
    }

    // Sonnet review M-A: the trial readiness check honours the carried allocation at the time it is judged.
    [Fact]
    public void Trial_readiness_counts_the_carried_allocation_until_the_daily_update()
    {
        var day = new DateOnly(2036,9,2);
        var options = new RegisterOptions(null,true,ConfirmedRules:true,AllowPreviousAllocation:true,CastingCells:["A"],
            Maker:new MakerFlow([],[new(day.AddDays(-1),"A",21,1,5)]));
        TrialCheck At(string utc) => TrialCheck.Inspect(options,day,["S1"],[new(1,"SYN-X",true,[new(5,1,"X",true)])],_=>"SYN-C",
            [21],[31],Stages.Detection,castingRosters:new Dictionary<(string,string),IReadOnlyList<int>> { [("SYN-G","S1")]=[21] },
            now:DateTime.Parse(utc,null,System.Globalization.DateTimeStyles.AdjustToUniversal));
        var before = At("2036-09-02T04:10:00Z");   // 09:40 IST
        var after = At("2036-09-02T04:35:00Z");    // 10:05 IST
        Assert.Empty(before.AssignmentGaps);
        Assert.DoesNotContain("Review daily assignments and idle machines", before.Issues);
        Assert.Equal(new TrialAssignmentGap("SYN-G","S1"), Assert.Single(after.AssignmentGaps));
        Assert.Contains("Review daily assignments and idle machines", after.Issues);
    }

    [Fact]
    public void Configured_deadline_moves_the_carry_window()
    {
        var options = new RegisterOptions(null,true,ConfirmedRules:true,AllowPreviousAllocation:true,DailyAssignmentBy:new TimeOnly(9,30));
        var day = new DateOnly(2036,9,2);
        Assert.True(options.CarriesAllocation(day,new DateTime(2036,9,2,3,59,0,DateTimeKind.Utc)));
        Assert.False(options.CarriesAllocation(day,new DateTime(2036,9,2,4,0,0,DateTimeKind.Utc)));
    }

    // R112 (plant reply D11): management sees which rejections of a closed shift reached the server after it was closed.
    [Fact]
    public void Received_after_close_lists_late_root_rejections_in_plant_time()
    {
        var day = new DateOnly(2036,9,16);
        var closed = new DateTime(2036,9,16,5,0,0,DateTimeKind.Utc);
        Submission S(string kind, DateTime at, string status = SubmissionStatus.Submitted, Guid? amends = null, string shift = "S1", int shop = 3) => new()
        {
            SubmissionId = Guid.NewGuid(), Kind = kind, ShopId = shop, ProductionDate = day, ShiftCode = shift, StationCode = "MC-SYN",
            Status = status, CreatedAt = at, AmendsSubmissionId = amends, CurrentVersion = 1,
            Versions = [new SubmissionVersion(1, new RegisterPayload { Quantity = 1 }, 1, at, null)],
        };
        var later = S(RegisterKinds.Rejection, closed.AddHours(2), SubmissionStatus.Approved);
        var first = S(RegisterKinds.Rejection, closed.AddMinutes(1));
        var rows = RegisterSheetsService.ReceivedAfterClose([
            later, first,
            S(RegisterKinds.Rejection, closed.AddMinutes(-1)),                         // before the close
            S(RegisterKinds.Rejection, closed),                                         // at the close
            S(RegisterKinds.Production, closed.AddHours(1)),                            // not a rejection
            S(RegisterKinds.Rejection, closed.AddHours(1), SubmissionStatus.Voided),    // voided
            S(RegisterKinds.Rejection, closed.AddHours(1), amends: first.SubmissionId), // a correction
            S(RegisterKinds.Rejection, closed.AddHours(1), shift: "S2"),                // another shift
            S(RegisterKinds.Rejection, closed.AddHours(1), shop: 4),                    // another shop
        ], 3, day, "S1", closed, "Machine Shop").ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal(["2036-09-16","S1","Machine Shop","MC-SYN","2036-09-16 10:31",SubmissionStatus.Submitted,first.SubmissionId.ToString()], rows[0]);
        Assert.Equal("2036-09-16 12:30", rows[1][4]);
        Assert.Equal(SubmissionStatus.Approved, rows[1][5]);
    }

    // R112 second review M-C: a late rejection at a GDC station is listed for management beside the Machine Shop's, and only
    // for shop-shifts whose close is final.
    [Fact]
    public async Task Received_after_close_lists_every_shop_with_a_final_close()
    {
        var day = new DateOnly(2036,9,16);
        var closed = new DateTime(2036,9,16,5,0,0,DateTimeKind.Utc);
        Submission S(int shop, string station, DateTime at, string shift = "S1", string kind = RegisterKinds.Rejection) => new()
        {
            SubmissionId = Guid.NewGuid(), Kind = kind, ShopId = shop, ProductionDate = day, ShiftCode = shift, StationCode = station,
            Status = SubmissionStatus.Submitted, CreatedAt = at, CurrentVersion = 1,
            Versions = [new SubmissionVersion(1, new RegisterPayload { Quantity = 1 }, 1, at, null)],
        };
        var gdc = S(1, "GDC-SYN", closed.AddMinutes(20));
        var mc = S(3, "MC-SYN", closed.AddMinutes(10));
        var closes = new Dictionary<(int, string), ShiftClose>
        {
            [(1, "S1")] = new(1, day, "S1", ShiftCloseStatus.Closed, 7, closed, null, null, null, 1),
            [(3, "S1")] = new(3, day, "S1", ShiftCloseStatus.Closed, 7, closed, null, null, null, 1),
            [(1, "S2")] = new(1, day, "S2", ShiftCloseStatus.Open, null, null, null, null, null, 1),  // reopened: not final
        };
        var asked = new List<(int, string)>();
        var rows = await RegisterSheetsService.ReceivedAfterCloseAllShops([
                gdc, mc,
                S(1, "GDC-SYN", closed.AddMinutes(-5)),                              // before the close
                S(1, "GDC-SYN", closed.AddHours(1), shift: "S2"),                    // its shift is open again
                S(2, "PT-SYN", closed.AddHours(1)),                                  // a shop with no close record
                S(1, "GDC-SYN", closed.AddHours(1), kind: RegisterKinds.Production), // not a rejection
            ],
            (shop, d, shift) => { asked.Add((shop, shift)); return Task.FromResult(closes.GetValueOrDefault((shop, shift))); },
            id => id == 1 ? "GDC Shop" : id == 3 ? "Machine Shop" : $"Shop {id}");
        Assert.Equal(2, rows.Count);
        Assert.Equal(["2036-09-16","S1","GDC Shop","GDC-SYN","2036-09-16 10:50",SubmissionStatus.Submitted,gdc.SubmissionId.ToString()], rows[0]);
        Assert.Equal(["Machine Shop","MC-SYN"], rows[1][2..4]);
        Assert.Equal([(1,"S1"),(2,"S1"),(3,"S1"),(1,"S2")], asked);   // one close read per shop-shift with a late candidate
    }
}
