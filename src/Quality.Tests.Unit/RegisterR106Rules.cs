using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR106Rules
{
    private static PostedFact Fact(string stage,int machine,int? output,string? loss=null,string shift="S1",string cell="A") =>
        new(Guid.NewGuid(), loss==null?"Production":"Rejection",1,new(2036,9,1),shift,new(){
            MachineId=machine, ModelId=output==0?null:1, DieId=output==0||stage=="MC"&&loss==null?null:5,
            CastingCell=stage=="GDC"?cell:null, DetectionStage=loss==null?null:stage,
            Produced=output,GrossMachining=stage=="MC"&&loss==null?true:null,
            Category=loss,Quantity=loss==null?null:1,Defect=loss==null?null:"SYN"},DateTime.UnixEpoch);

    private static ManagementTable[] Build(string stage,params PostedFact[] facts)
    {
        ModelInfo[] models=[new(1,"SYN-A",true,[new(5,1,"X",true)])];
        Dictionary<int,string> machines=new(){{1,"M1"},{2,"M2"}};
        var r=ManagementReport.Build("2036-09","S1+S2",true,DateTime.UnixEpoch,DateTime.UnixEpoch.AddDays(1),
            stage=="MC"?facts:[],[],models,machines,_=>"SYN-C",[],confirmedRules:true);
        r.ApplyConfirmed(facts,facts.ToDictionary(f=>f.SubmissionId,_=>stage),models,machines,_=>"SYN-C");
        return r.Tables.Concat(r.Tables.SelectMany(t=>t.Breakdown)).ToArray();
    }

    [Theory]
    [InlineData("MC","Setting")]
    [InlineData("MC","MR")]
    [InlineData("GDC","Casting")]
    public void Idle_machine_with_loss_is_neither_missing_nor_unmapped(string stage,string loss)
    {
        var active=Fact(stage,1,200);
        var idle=Fact(stage,2,0);
        var reject=Fact(stage,2,null,loss);
        var tables=Build(stage,active,idle,reject);
        var rows=tables.Single(t=>t.Name==stage+" | Approved counts").Rows;
        Assert.DoesNotContain(tables.SelectMany(t=>t.Rows),r=>r.LastOrDefault() is "Mapping pending");
        foreach(var dim in new[]{"Customer","Model"})
            Assert.Equal("Rejects at zero",Assert.Single(rows,r=>r[0]?.ToString()==dim)[^1]);
        Assert.Equal("Rejects at zero",rows.Single(r=>r[0] is "Machine" && r[1] is "M2")[^1]);
        if(stage=="MC"){
            Assert.Equal("Rejects at zero",Assert.Single(tables.Single(t=>t.Name=="Production checks").Rows)[^1]);
            Assert.Equal("Rejects at zero",Assert.Single(tables.Single(t=>t.Name=="DPR reconciliation").Rows)[^1]);
        }
        string? Flag(params PostedFact[] input)=>Build(stage,input).Single(t=>t.Name=="Stage performance").Rows.Single(r=>r[0]?.ToString()==stage)[^1]?.ToString();
        Assert.Equal("Rejects at zero",Flag(active,idle,reject));
        Assert.Equal("Missing production",Flag(active,reject));
        Assert.Equal("Missing production",Flag(active,idle,Fact(stage,2,null,loss,"S2")));
        Assert.Equal("Missing production",Flag(active,idle,reject with {ProductionDate=reject.ProductionDate.AddDays(1)}));
        if(stage=="GDC")Assert.Equal("Missing production",Flag(active,idle,Fact(stage,2,null,loss,cell:"B")));
        if(loss=="Setting"){
            Assert.Equal("Rejects at zero",Flag(active,idle with{Payload=idle.Payload with{ModelId=1}},reject));
            Assert.Equal("Recorded",Flag(Fact(stage,2,1),reject));
        }
    }

    [Theory]
    [InlineData("PO")]
    [InlineData("PT")]
    [InlineData("FI")]
    public void Only_unchanged_history_can_omit_machine(string stage)
    {
        var old=new RegisterPayload { DetectionStage=stage, SourceStage="GDC", Category=stage=="PO"?"Casting":"CRAM",
            Quantity=1,ModelId=1,DieId=5,Defect="SYN" };
        var note=old with {Remarks="SYN note"};
        Assert.Empty(RegisterValidation.Validate("Rejection",note,true,old));
        Assert.NotEmpty(RegisterValidation.Validate("Rejection",note,true));
        Assert.NotEmpty(RegisterValidation.Validate("Rejection",note with{Defect="OTHER"},true,old));
        Assert.NotEmpty(RegisterValidation.Validate("Rejection",note,true,old with {MachineId=1}));
    }
}
