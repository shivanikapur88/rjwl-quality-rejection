using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR91Tests
{
    [Fact]
    public void Downstream_mapping_does_not_disable_unassigned_casting_machines()
    {
        var cast = new Station("GDC-CAST",1,"Casting",[RegisterKinds.Production],Stage:Stages.Gdc);
        var po = new Station("PO-INSP",1,"Post operations",[RegisterKinds.Production],Stage:Stages.PostOps,MachineIds:[3]);
        Assert.Equal([1,2],StationMachines.AtStation(cast,[cast,po],[1,2,3]));
        Assert.Equal([3],StationMachines.AtStation(po,[cast,po],[1,2,3]));
        Assert.Equal([1,2],StationMachines.Producing(1,[cast,po],[1,2,3]));
    }

    [Fact]
    public void Casting_rate_keeps_all_production_and_ignores_model_named_idle_counts()
    {
        var date = new DateOnly(2031,6,3);
        var now = DateTime.UtcNow;
        PostedFact Row(int machine, int count, string? category = null) =>
            new(Guid.NewGuid(),category == null ? "Production" : "Rejection",1,date,"S1",
                new RegisterPayload { MachineId=machine, ModelId=1, DieId=1, Category=category,
                    Produced=category==null?count:null, Quantity=category==null?null:count,
                    DetectionStage=category==null?null:"GDC" },now);
        PostedFact[] facts=[Row(1,100),Row(1,5,RejectCategory.Casting),Row(1,10,RejectCategory.Setting),Row(2,0)];
        ModelInfo[] models=[new(1,"SYN-M",true,[new(1,1,"01",true)])];
        var machines=new Dictionary<int,string>{{1,"SYN-A"},{2,"SYN-B"}};
        var report=ManagementReport.Build("2031-06","S1",true,now.AddDays(-1),now,facts,[],models,machines,_=>"SYN-C",[]);
        report.AddStageRates(facts,facts.ToDictionary(x=>x.SubmissionId,x=>"GDC"),models,machines,_=>"SYN-C");
        var table=report.Tables.Single(x=>x.Name=="Machine and cavity").Breakdown.Single(x=>x.Name.StartsWith("GDC |"));
        Assert.Equal(4,table.Rows.Count);
        Assert.All(table.Rows,row=>Assert.Equal(5m,row[5]));
    }
}
