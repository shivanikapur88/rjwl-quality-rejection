using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR90Tests
{
    [Fact]
    public void Cram_only_machine_does_not_change_machining_rate()
    {
        var d=new DateOnly(2031,6,8);
        var now=DateTime.UtcNow;
        var machines=new Dictionary<int,string>{{1,"SYN-A"},{2,"SYN-B"}};
        ModelInfo[] models=[new(1,"SYN-M",true,[new(1,1,"01",true)])];
        var rows=new List<PostedFact>();
        void Add(int machine,string? category,int qty){
         var p=new RegisterPayload {ModelId=1,MachineId=machine,DetectionStage=category==null?null:"MC",
         Category=category,Produced=category==null?qty:null,Quantity=category==null?null:qty,DieId=category==null?null:1};
         rows.Add(new(Guid.NewGuid(),category==null?"Production":"Rejection",1,d,"S1",p,now));
        }
        Add(1,null,100); Add(1,"MR",1);
        foreach(var other in new[]{"control","CRAM"}){
         if(other=="CRAM")Add(2,"CRAM",1);
         var report=ManagementReport.Build("2031-06","S1",true,now.AddDays(-1),now,rows,[],models,machines,_=>"SYN-C",[]);
         report.AddStageRates(rows,rows.ToDictionary(x=>x.SubmissionId,x=>"MC"),models,machines,_=>"SYN-C");
         var top=report.Tables[0].Rows[0];
         var detail=report.Tables.Single(x=>x.Name=="Machine and cavity").Breakdown.Single(x=>x.Name.StartsWith("MC |")).Rows.First(r=>Equals(r[0],"Model"));
         Assert.NotNull(top[4]);
         Assert.Equal(top[4],detail[5]);
        }
    }
}
