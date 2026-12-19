using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR107Tests
{
    static readonly DateOnly Day = new(2036,9,1);
    static PostedFact Entry(int count, string? category = null) => new(Guid.NewGuid(),
        category == null ? "Production" : "Rejection", 1, Day, "S1", new() {
            MachineId=1, ModelId=count==0 ? null : 1, Category=category,
            Produced=category==null ? count : null, Quantity=category!=null ? count : null,
            GrossMachining=category==null, DetectionStage=category==null ? null : "MC",
            NoRejectsConfirmed=category==null && count>0 }, DateTime.UnixEpoch);

    [Theory]
    [InlineData(0,0,MachineShiftState.ConfirmedZeroProduction)]
    [InlineData(0,1,MachineShiftState.Conflict)]
    [InlineData(200,1,MachineShiftState.RanConfirmedZero)]
    public void Setting_is_separate_from_rejects(int gross,int setting,string state)
    {
        List<PostedFact> facts=[Entry(gross)];
        if(setting>0) facts.Add(Entry(setting,"Setting"));
        var row=Assert.Single(MachineShiftRules.Classify([1],facts));
        Assert.Equal(state,row.State);
        Assert.Equal(setting,row.Setting);
        Assert.Equal(0,row.Rejects);
    }

    [Theory]
    [InlineData(0,1,"Rejects at zero")]
    [InlineData(1,1,"Check deductions")]
    [InlineData(1,0,"Recorded")]
    public void Coverage_distinguishes_consumed_counts(int count,int mr,string expected)
    {
        List<PostedFact> rows=[Entry(count),Entry(1,"Setting")];
        if(mr>0) rows.Add(Entry(mr,"MR"));
        var report=ManagementReport.Build("2036-09","S1",true,DateTime.UnixEpoch,DateTime.UnixEpoch.AddDays(1),
            rows,[],[],new Dictionary<int,string>(),_=>"SYN-C",[],confirmedRules:true);
        Assert.Equal(expected, report.Tables.Single(t=>t.Name=="Executive summary").Rows[0][^1]);
    }

    [Fact]
    public void Idle_and_running_on_the_same_machine_need_review()
    {
        var idle = Entry(0);
        var ran = Entry(200);
        string State(PostedFact other) => ManagementReport.Build("2036-09","All",true,DateTime.UnixEpoch,
            DateTime.UnixEpoch.AddDays(1),[ran,other],[],[],new Dictionary<int,string>(),_=>"SYN-C",[],
            confirmedRules:true).Tables.Single(t=>t.Name=="Executive summary").Rows[0][^1]!.ToString()!;
        Assert.Equal("Includes zero",State(idle with {ShiftCode="S2"}));
        Assert.Equal("Includes zero",State(idle with {Payload=idle.Payload with {MachineId=2}}));
        Assert.Equal("Conflicting counts",State(idle));
        Assert.Equal("Conflicting counts",State(idle with {Payload=idle.Payload with {ModelId=1}}));
        var row = Assert.Single(MachineShiftRules.Classify([1],[ran,idle]));
        Assert.Equal(MachineShiftState.Conflict,row.State);
        Assert.Equal(200L,row.Produced);
    }

    [Fact]
    public void Approval_is_independent()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var active=Path.Combine(dir.FullName,"active.json");
            File.WriteAllText(active,"{\"operations\":[],\"assignments\":[]}");
            var other=Path.Combine(dir.FullName,"reference.json");
            Assert.Null(MakerFlow.LoadReference(other));
            Assert.Throws<FileNotFoundException>(()=>MakerFlow.Load(other));
            File.Copy(active,other);
            var flow=MakerFlow.Load(active)!;
            Assert.True(flow.SameSource(MakerFlow.Load(Path.Combine(dir.FullName,".","active.json"))));
            Assert.False(flow.SameSource(MakerFlow.Load(other)));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Daily_trial_requires_a_matching_day_and_respects_idle_counts()
    {
        var options=new RegisterOptions(null,true,ConfirmedRules:true,CastingCells:["SYN-A"],RequireDailyAssignments:true);
        var p=new RegisterPayload{CastingCell="SYN-A",MachineId=1,ModelId=2,DieId=3,Produced=40};
        string? Check(DailyCell[] rows,RegisterPayload value)=>new MakerFlow([],rows).Check(options,"GDC","Production",value,Day,null);
        DailyCell cell=new(Day,"SYN-A",1,2,3);
        Assert.NotNull(Check([],p));
        Assert.NotNull(Check([cell with {Day=Day.AddDays(-1)}],p));
        Assert.NotNull(Check([cell],p with {DieId=4}));
        Assert.Null(Check([cell],p));
        Assert.Null(Check([cell],p with {Produced=0,ModelId=null,DieId=null}));
    }

    [Fact]
    public void One_movement_links_two_changes_and_reversal()
    {
        DateTime start=DateTime.UnixEpoch;
        Submission Change(int n) => new() { SubmissionId=Guid.NewGuid(),AmendsSubmissionId=Guid.NewGuid(),
            ProductionDate=Day,ShiftCode="S1",Kind="Rejection",Reason="SYN-"+n,ApprovedBy=7,
            ApprovedAt=start.AddMinutes(n),Status=SubmissionStatus.Approved,IsReversal=n==3 };
        var report=ManagementReport.Build("2036-09","S1",true,start,start.AddDays(1),
            [Entry(200),Entry(4,"Setting"),Entry(6,"MR")],[Entry(100),Entry(3,"MR")],
            [],new Dictionary<int,string>(),_=>"SYN-C",[Change(0),Change(1),Change(2),Change(3)],confirmedRules:true);
        var detail=report.Tables.Single(t=>t.Name=="Plant Head review").Breakdown;
        var rate=Assert.Single(detail[0].Rows);
        Assert.Equal(3m,rate[1]);
        Assert.Equal(3.06m,rate[3]);
        Assert.Equal(3,detail[1].Rows.Count);
        Assert.Equal("SYN-3",detail[1].Rows[2][4]);
    }
}
