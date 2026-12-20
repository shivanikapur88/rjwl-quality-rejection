using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public sealed class RegisterR105Rules
{
    static PostedFact Fact(int? count, int machine=1, int cavity=1, string shift="S1",string stage="GDC",string cell="A") =>
        new(Guid.NewGuid(),count==null?"Rejection":"Production",1,new(2036,9,1),shift,new(){
            ModelId=1,MachineId=machine,DieId=stage=="GDC"?cavity:null,CastingCell=stage=="GDC"?cell:null,
            Quantity=count==null?1:null,Produced=count,DetectionStage=count==null?stage:null,
            Category=count!=null?null:stage=="GDC"?"Casting":"MR",Defect=count==null?"SYN":null},DateTime.UnixEpoch);
    static IEnumerable<ManagementTable> Report(string stage,params PostedFact[] a)
    {
        ModelInfo[] models=[new(1,"SYN-Unknown-X",true,[new(1,1,"X",true),new(2,1,"Y",true)])];
        Dictionary<int,string> machines=new(){{1,"M1"},{2,"M2"}};
        var r=ManagementReport.Build("2036-09","S1+S2",true,DateTime.UnixEpoch,DateTime.UnixEpoch.AddDays(1),
            stage=="MC"?a:[],[],models,machines,_=>"SYN-C",[],confirmedRules:true);
        r.ApplyConfirmed(a,a.ToDictionary(f=>f.SubmissionId,_=>stage),models,machines,_=>"SYN-C");
        return r.Tables.Concat(r.Tables.SelectMany(t=>t.Breakdown));
    }
    [Theory]
    [InlineData(2,1,"S1","A",false)]
    [InlineData(1,2,"S1","A",false)]
    [InlineData(1,1,"S2","A",false)]
    [InlineData(1,1,"S1","B",false)]
    [InlineData(2,1,"S1","B",true)]
    public void Casting_coverage_rolls_up(int machine,int die,string shift,string cell,bool zero)
    {
        var a=new List<PostedFact>{Fact(100),Fact(null,machine,die,shift,cell:cell)};
        if(zero)a.Add(Fact(0,machine,die,shift,cell:cell));
        var tables=Report("GDC",a.ToArray()).ToArray();
        var expected=zero?"Rejects at zero":"Missing production";
        var total=tables.Single(t=>t.Name=="Stage performance").Rows.Single(r=>r[0] is "GDC");
        Assert.Equal(expected,total[^1]);
        Assert.Equal(1m,total[4]);
        foreach(var row in tables.Single(t=>t.Name=="GDC | Approved counts").Rows.Where(r=>r[0] is "Customer" or "Model"))
        {
            Assert.Equal(expected,row[^1]);
            Assert.Equal(1m,row[4]);
        }
    }
    [Fact]
    public void Net_label_and_valid_model_with_placeholder_word()
    {
        var rows=Report("MC",Fact(196,stage:"MC"),Fact(null,stage:"MC")).Single(t=>t.Name=="MC | Approved counts").Rows;
        var model=rows.Single(r=>r[0] is "Model");
        Assert.Equal("Historical net",model[5]);
        Assert.Equal(0.51m,model[4]);
    }
}
