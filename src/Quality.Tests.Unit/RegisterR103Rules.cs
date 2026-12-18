using Quality.Core.Register;

namespace Quality.Tests.Unit;

public class RegisterR103Rules
{
    static readonly DateOnly Day = new(2036,9,1);
    static PostedFact Fact(string shift, RegisterPayload p) =>
        new(Guid.NewGuid(),p.Category == null ? "Production" : "Rejection",1,Day,shift,
            p with { MachineId=1 },DateTime.UnixEpoch);

    [Theory]
    [InlineData(true,"S1",true)]
    [InlineData(true,"S2",false)]
    [InlineData(false,"S1",false)]
    [InlineData(false,"S2",true)]
    public void Idle_other_basis_preserves_every_report(bool gross, string running, bool named)
    {
        var facts = new List<PostedFact> {
            Fact(running,new(){ ModelId=1, Produced=gross?200:196, GrossMachining=gross?true:null }),
            Fact(running=="S1"?"S2":"S1",new(){ ModelId=named?1:null,Produced=0,GrossMachining=gross?null:true })
        };
        for (var i=0;i<10;i++)
            facts.Add(Fact(running,new(){ ModelId=1, Quantity=1, Category=i<4?"Setting":"MR",
                DetectionStage="MC", Defect=i<4?null:"DENT" }));
        ModelInfo[] models=[new(1,"SYN-X",true,[])];
        Dictionary<int,string> machines=new(){{1,"SYN-M1"}};
        var report=ManagementReport.Build("2036-09","S1+S2",true,DateTime.UnixEpoch,DateTime.UnixEpoch.AddDays(1),
            facts,[],models,machines,_=>"SYN-C",[],confirmedRules:true);
        report.ApplyConfirmed(facts,facts.ToDictionary(f=>f.SubmissionId,_=>"MC"),models,machines,_=>"SYN-C");
        object?[] Row(string name)=>report.Tables.Concat(report.Tables.SelectMany(t=>t.Breakdown))
            .Single(t=>t.Name==name).Rows.Single();
        var balance=Row("Machining balance");
        if(gross) Assert.Equal(200L,balance[0]); else Assert.Null(balance[0]);
        Assert.Equal(196L,balance[3]);
        Assert.Equal(190L,balance[5]);
        Assert.Equal(3.06m,balance[6]);
        Assert.Equal(3.06m,Row("Machine defect heatmap")[4]);
        Assert.Equal(3.06m,Row("Rates by machine")[4]);
        Assert.Equal("Matched",Row("DPR reconciliation")[6]);
    }

    [Fact]
    public void Aggregate_remains_exact_beyond_Int32()
    {
        var facts=Enumerable.Range(1,21476).Select(i=>Fact("S1",new(){Produced=99999,ModelId=i,GrossMachining=true})).ToList();
        const long total=21476L*99999;
        Assert.Equal(total,ProductionRules.Net(facts,[]));
        Assert.Equal(total,RegisterRates.Period(facts,new HashSet<int>(),new HashSet<int>{1}).Single(r=>r.Name=="MR").Production);
        var month=RegisterDpr.Build("2036-09",facts,new HashSet<DateOnly>{Day},new HashSet<int>(),new HashSet<int>{1},_=>"SYN");
        Assert.Equal(total,month.Days.Single().MachiningProduction);
        Assert.False(RegisterAnalysis.FitsAnalysis(month));
        Assert.Null(ProductionRules.Net(facts.Append(Fact("S2",new(){Produced=1})),[]));
        Assert.Equal(0L,ProductionRules.Net([Fact("S1",new(){Produced=0})],[]));
    }
}
