using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR111Tests
{
    static PostedFact Fact(string stage, int model, int? output, string shift="S1", string? category=null) =>
        new(Guid.NewGuid(),output.HasValue?"Production":"Rejection",1,new(2036,9,1),shift,new(){
            MachineId=1, ModelId=model, DieId=stage=="GDC" || output==null ? model+4 : null,
            CastingCell=stage=="GDC"?"SYN-A":null, Quantity=output==null ? 1 : null,
            Category=category,DetectionStage=output==null?stage:null,
            Produced=output,GrossMachining=stage=="MC" && output.HasValue?true:null},DateTime.UnixEpoch);
    static ManagementReport Build(string stage,params PostedFact[] facts)
    {
        ModelInfo[] models=[new(1,"SYN-A",true,[new(5,1,"X",true)]),new(2,"SYN-B",true,[new(6,2,"Y",true)])];
        Dictionary<int,string> machines=new(){{1,"SYN-M1"}};
        var r=ManagementReport.Build("2036-09","S1+S2",true,DateTime.UnixEpoch,DateTime.UnixEpoch.AddDays(1),
            stage=="MC"?facts:[],[],models,machines,id=>"SYN-C"+id,[],confirmedRules:true);
        r.ApplyConfirmed(facts,facts.ToDictionary(f=>f.SubmissionId,_=>stage),models,machines,id=>"SYN-C"+id);
        return r;
    }
    [Theory]
    [InlineData(0,1,2,"Rejects at zero")]
    [InlineData(1,1,2,"Check deductions")]
    [InlineData(2,2,1,"Check deductions")]
    [InlineData(2,1,2,"Check deductions")]
    [InlineData(3,1,2,null)]
    [InlineData(1,1,0,null)]
    public void R119_trace_gross_exhaustion(int gross,int setting,int mr,string? reason)
    {
        var facts = new[]{Fact("MC",1,gross)}.Concat(Enumerable.Range(0,setting+mr)
            .Select(i=>Fact("MC",1,null,category:i<setting?"Setting":"MR"))).ToArray();
        var tables=Build("MC",facts).Tables.SelectMany(t=>t.Breakdown);
        var rows=tables.Single(t=>t.Name=="Output exceptions").Rows;
        if(reason==null){Assert.Empty(rows);return;}
        Assert.Equal(setting+mr,rows.Count);
        foreach(var f in facts.Skip(1)) Assert.Single(rows.Where(r=>Equals(r[^1],f.SubmissionId.ToString())));
        Assert.All(rows,r=>Assert.Equal(reason,r[^2]));
        if(gross==setting) Assert.Null(tables.Single(t=>t.Name=="Machining balance").Rows.Single()[6]);
    }

    [Theory]
    [InlineData("MC","MR")]
    [InlineData("GDC","Casting")]
    public void R118_trace_local_overrun_without_including_unrelated_output(string stage,string category)
    {
        var a=Fact(stage,1,null,category:category);
        var b=Fact(stage,1,null,category:category);
        var rows=new List<PostedFact>{a,b,Fact(stage,1,stage=="MC"?2:1),Fact(stage,2,200)};
        if(stage=="MC") {
            rows.Add(Fact(stage,1,null,category:"Setting"));
            rows.Add(Fact(stage,1,null,category:"CRAM"));
        }
        var detail=Build(stage,rows.ToArray()).Tables.SelectMany(t=>t.Breakdown).Single(t=>t.Name=="Output exceptions").Rows;
        Assert.Equal(stage=="MC"?3:2,detail.Count);
        Assert.All(detail,r=>Assert.Equal("Check deductions",r[^2]));
        Assert.Contains(detail,r=>a.SubmissionId.ToString()==r[^1]?.ToString());
        Assert.DoesNotContain(detail,r=>r[6]?.ToString()=="CRAM");
    }
    [Theory]
    [InlineData("MC","S1",true)]
    [InlineData("GDC","S1",true)]
    [InlineData("MC","S2",false)]
    [InlineData("GDC","S2",false)]
    public void Conflict_is_checked_before_breakdown(string stage,string shift,bool conflict)
    {
        var report=Build(stage,Fact(stage,1,200),Fact(stage,2,0,shift));
        var rows=report.Tables.SelectMany(t=>t.Breakdown).Single(t=>t.Name==stage+" | Approved counts").Rows;
        Assert.Equal(stage=="MC"?5:7,rows.Count);
        if(stage=="MC")
        {
            var clients=report.Tables.Single(t=>t.Name=="Customer and model").Rows;
            Assert.Equal(4,clients.Count);
            Assert.All(clients,row=>Assert.Equal(conflict,row.Last()!.ToString()!.Contains("Conflicting counts")));
        }
        Assert.All(rows,row=>Assert.Equal(conflict,row.Last()!.ToString()!.Contains("Conflicting counts")));
    }
    [Theory]
    [InlineData("GDC","Casting")]
    [InlineData("MC","MR")]
    [InlineData("MC","CRAM")]
    [InlineData("MC","Setting")]
    public void Exception_list_keeps_booking_and_shift_without_moving_losses(string stage,string category)
    {
        var loss=Fact(stage,1,null,category:category);
        var later=Fact(stage,1,200,"S2");
        foreach(var n in new[]{-1,0,100})
        {
            var report=Build(stage,n<0?[loss,later]:[loss,later,Fact(stage,1,n)]);
            var rows=report.Tables.SelectMany(t=>t.Breakdown).Single(t=>t.Name=="Output exceptions").Rows;
            if(n>0) { Assert.Empty(rows);continue; }
            var row=Assert.Single(rows);
            Assert.Equal("S1",row[1]);
            Assert.Equal(stage=="GDC"?"SYN-A":null,row[3]);
            Assert.Equal(loss.SubmissionId.ToString(),row[^1]);
            Assert.Equal(n==0?"Rejects at zero":"Missing production",row[^2]);
            Assert.True(report.Workbook().Length>1000);
        }
    }
    [Fact]
    public void Mixed_basis_does_not_hide_a_machine_conflict()
    {
        var old=Fact("MC",2,60,"S2");
        old=old with {Payload=old.Payload with {GrossMachining=null}};
        var report=Build("MC",Fact("MC",1,200),Fact("MC",2,0),old);
        var total=report.Tables.Single(t=>t.Name=="Shift comparison").Rows.Single(r=>Equals("Total",r[0]));
        Assert.Contains("Mixed basis",total.Last()!.ToString());
        Assert.Contains("Conflicting counts",total.Last()!.ToString());
    }
    [Fact]
    public void Trial_cannot_silently_fall_back_to_legacy()
    {
        var options=new RegisterOptions(null,true,Enabled:true,ApprovalLevels:2,ConfirmedRules:true,
            OneWheelPerPunchSetting:true,CavityRequiredSetting:true,MonthEndLockDays:0,MonthEndHodDays:2,CastingCells:["SYN-A"]);
        Assert.Null(options.MonthEndProblem());
        Assert.Contains("SupervisedTrial",(options with {SupervisedTrial=true}).MonthEndProblem());
    }

    [Fact]
    public void R116_later_output_does_not_change_loss_date_or_infer_machine_links()
    {
        var loss=Fact("MC",1,null,category:"MR");
        var count=Fact("MC",1,20) with { ProductionDate=new(2036,9,3) };
        var wrong=Fact("MC",2,20) with { ProductionDate=new(2036,9,2) };
        var report=Build("MC",loss,count,wrong);
        var row=Assert.Single(report.Tables.SelectMany(x=>x.Breakdown).Single(x=>x.Name=="Later positive output in selection").Rows);
        Assert.Equal("2036-09-01",row[0]);
        Assert.Equal("2036-09-03",row[5]);
        var pt=Build("PT",Fact("PT",1,null,category:"CRAM"));
        var link=Assert.Single(pt.Tables.SelectMany(x=>x.Breakdown).Single(x=>x.Name=="Downstream link review").Rows);
        Assert.Equal("Mapping pending",link[^1]);
        Assert.Equal("MC",link[2]);
    }

    [Fact]
    public void R117_excess_setting_exposes_each_booking_without_creating_a_rate()
    {
        var facts=new[]{Fact("MC",1,1),Fact("MC",1,null,category:"Setting"),
            Fact("MC",1,null,category:"MR"),Fact("MC",1,null,category:"Setting")};
        var report=Build("MC",facts);
        var detail=report.Tables.SelectMany(t=>t.Breakdown);
        var rows=detail.Single(t=>t.Name=="Output exceptions").Rows;
        Assert.Equal(3,rows.Count);
        Assert.All(rows,r=>{ Assert.Equal(1L,r[8]); Assert.Equal(2L,r[9]); Assert.Equal("Check deductions",r[^2]); });
        foreach(var f in facts.Skip(1)) Assert.Single(rows.Where(r=>Equals(r[^1],f.SubmissionId.ToString())));
        Assert.Null(detail.Single(t=>t.Name=="Machining balance").Rows.Single()[6]);
        Assert.Equal(3,detail.Single(t=>t.Name=="Later positive output in selection").Rows.Count);
        Assert.True(report.Workbook().Length>1000);
    }
}
