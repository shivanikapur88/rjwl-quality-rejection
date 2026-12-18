using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR101Rules
{
    private static readonly DateOnly Day = new(2036,9,15);
    private static RegisterOptions Profile() => new(null,true,ApprovalLevels:2,ConfirmedRules:true,
        MonthEndLockDays:0,MonthEndHodDays:2,CastingCells:["SYN-1","SYN-2"]);
    private static MakerFlow Flow() => new(new[] {"1","2","3A","4","5"}.Select((x,i) =>
        new MakerOperation(x,"SYN-op",["SYN-"+i])).ToArray(),[new(Day,"SYN-1",21,31,41)]);
    private static RegisterPayload Wheel() => new(){BookingPoint="1",ReworkStage="G12",ReworkOperation="1-SYN-op",
        Defect="SYN-0",CastingCell="SYN-1",MachineId=21,ModelId=31,DieId=41,Operations=1,CastingDate=Day,CastingShift="S1"};

    [Fact]
    public void Shared_groups_cannot_offer_the_other_stations_causes()
    {
        var m=Flow();var o=Profile();
        Assert.True(m.Valid(o));
        Assert.False((m with { Operations = [..m.Operations,m.Operations[0]] }).Valid(o));
        Assert.False((m with { Operations = m.Operations.Skip(1).ToArray() }).Valid(o));
        foreach (var stage in Stages.Detection)
        {
            var rows=m.Options(o,stage).ToList();
            var op=Assert.Single(rows,x=>x.Category=="ReworkOperation");
            var cause=Assert.Single(rows,x=>x.Category=="ReworkCause");
            var bp=o.Points.First(x=>x.Stage==stage);
            var p=Wheel() with {BookingPoint=bp.Code,ReworkStage=bp.ReworkGroup,ReworkOperation=op.Operation,Defect=cause.Name,
                MachineId=stage is "GDC" or "MC"?21:null,CastingCell=stage=="GDC"?"SYN-1":null};
            Assert.Null(m.Check(o,stage,"Rework",p,Day,null));
            Assert.NotNull(m.Check(o,stage,"Rework",p with {Defect="SYN-wrong"},Day,null));
            Assert.NotNull(m.Check(o,stage,"Rework",p with {CavityUnreadable=true},Day,null));
            Assert.NotNull(m.Check(o,stage,"Rework",p with {CastingDate=null},Day,null));
        }
        Assert.NotNull(m.Check(o,"GDC","Rework",Wheel() with {ReworkOperation="2-SYN-op"},Day,null));
    }

    [Fact]
    public void Daily_assignments_do_not_cross_days_or_cells()
    {
        var m=Flow();var o=Profile();var p=Wheel();
        foreach (var kind in new[]{"Production","Rejection","Rework"})
        {
            Assert.Null(m.Check(o,"GDC",kind,p,Day,null));
            Assert.NotNull(m.Check(o,"GDC",kind,p,Day.AddDays(1),null));
            foreach(var wrong in new[]{p with {MachineId=22},p with {CastingCell="SYN-2"},p with {DieId=42},p with {ModelId=32}})
                Assert.NotNull(m.Check(o,"GDC",kind,wrong,Day,null));
        }
    }

    [Fact]
    public void A_historical_note_is_not_a_new_untraced_operation()
    {
        var old=new RegisterPayload{BookingPoint="3B",ReworkStage="G3B4",ReworkOperation="SYN-OLD",Defect="SYN-X",Operations=1};
        var note=old with { Remarks="SYN revised" };
        Assert.Null(Flow().Check(Profile(),"MC","Rework",note,Day,old));
        Assert.NotNull(Flow().Check(Profile(),"MC","Rework",note,Day,null));
        Assert.NotNull(Flow().Check(Profile(),"MC","Rework",note with { Operations=2 },Day,old));
        Assert.False(MakerFlow.LegacyNote("Rework",Wheel(),Wheel()));
        var p=Wheel();
        Assert.Null(Flow().Check(Profile(),"GDC","Rejection",p,Day.AddDays(1),p));
        Assert.NotNull(Flow().Check(Profile(),"GDC","Rejection",p,Day.AddDays(1),null));
    }

    [Fact]
    public void Report_keeps_rework_out_of_losses()
    {
        var tables=new[]{"Stage performance","Machine and cavity","Executive summary","Recorded rework decisions",
            "Calculation definitions","Plant Head review"}.Select(x=>new ManagementTable(x,[],[])).ToList();
        var r=new ManagementReport("2036-09","S1",true,"","",tables);
        var f=new PostedFact(Guid.NewGuid(),"Rework",1,Day,"S1",Wheel(),DateTime.UnixEpoch);
        r.ApplyConfirmed([f,f with { SubmissionId=Guid.NewGuid() }],new Dictionary<Guid,string>(),[new(31,"SYN-M",true,[new(41,31,"X",true)])],
            new Dictionary<int,string>{{21,"SYN-machine"}},_=>null);
        var row=Assert.Single(Assert.Single(tables[3].Breakdown).Rows);
        Assert.Equal(2L,row[^1]);Assert.Equal("SYN-M / X",row[5]);
        Assert.DoesNotContain(tables[0].Rows,x=>Convert.ToInt64(x[1])>0);
        Assert.Equal(0L,tables[2].Breakdown[0].Rows[0][4]);
    }
}
