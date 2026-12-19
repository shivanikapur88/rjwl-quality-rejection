using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public sealed class RegisterR104Rules
{
    private static readonly DateOnly Day = new(2036,9,1);
    private static PostedFact Fact(int? made=null, string shift="S1", int model=1, string? category=null,
        string defect="DENT", bool gross=true) =>
        new(Guid.NewGuid(),category==null?"Production":"Rejection",1,Day,shift,new(){
            ModelId=model, MachineId=1, Produced=made, GrossMachining=made!=null&&gross?true:null,
            Defect=category=="MR"?defect:null, DetectionStage=category==null?null:"MC",
            Quantity=category==null?null:1,Category=category},DateTime.UnixEpoch);
    private static List<PostedFact> Sample(int made=200,bool gross=true) =>
        [Fact(made,gross:gross), ..Enumerable.Range(0,10).Select(i=>Fact(category:i<4?"Setting":"MR"))];
    private static Dictionary<string,List<object?[]>> Report(List<PostedFact> facts)
    {
        ModelInfo[] models=[new(1,"SYN-X",true,[]),new(2,"SYN-Y",true,[])];
        Dictionary<int,string> machines=new(){{1,"SYN-M1"}};
        var report=ManagementReport.Build("2036-09","S1+S2",true,DateTime.UnixEpoch,DateTime.UnixEpoch.AddDays(1),
            facts,[],models,machines,_=>"SYN-C",[],confirmedRules:true);
        report.ApplyConfirmed(facts,facts.ToDictionary(x=>x.SubmissionId,_=>"MC"),models,machines,_=>"SYN-C");
        var tables=report.Tables.Concat(report.Tables.SelectMany(t=>t.Breakdown)).ToList();
        foreach(var t in tables) Assert.All(t.Rows,x=>Assert.Equal(t.Columns.Length,x.Length));
        return tables.GroupBy(t=>t.Name).ToDictionary(g=>g.Key,g=>g.SelectMany(t=>t.Rows).ToList());
    }

    [Theory]
    [InlineData("S2",1,false,"MR","Missing production")]
    [InlineData("S1",2,false,"MR","Missing production")]
    [InlineData("S2",1,true,"MR","Rejects at zero")]
    [InlineData("S2",1,false,"Setting","Missing production")]
    public void Aggregates_distinguish_missing_and_zero(string shift,int model,bool zero,string category,string check)
    {
        var a=Sample();
        a.Add(Fact(shift:shift,model:model,category:category));
        if(zero) a.Add(Fact(0,shift,model));
        var report=Report(a);
        foreach(var table in new[]{"Machine defect heatmap","DPR reconciliation","Production checks","Rates by machine"})
            Assert.Equal(check,Assert.Single(report[table])[^1]);
        Assert.Equal(check,report["Executive summary"][0][^1]);
        Assert.Equal(check,report["Stage performance"].Single(r=>r[0] is "MC")[^1]);
        Assert.Equal(category=="MR"?7L:6L,report["Machining balance"][0][4]);
    }

    [Fact]
    public void Excess_retains_every_reject_and_flags_deductions()
    {
        var r=Report(Sample(5));
        Assert.Equal(600m,r["Executive summary"][0][4]);
        Assert.Null(r["Machining balance"][0][5]);
        Assert.Equal("Check deductions",r["DPR reconciliation"][0][6]);
    }

    [Theory]
    [InlineData("Net input")]
    [InlineData("Cavity rate")]
    [InlineData("Gross input")]
    [InlineData("Production basis")]
    public void Catalogue_text_is_data(string name)
    {
        var a=Sample();a.Add(Fact(category:"MR",defect:name));
        var report=Report(a);
        foreach(var section in new[]{"Top five MR defects","Defect Pareto"})
        {
            Assert.Contains(report[section],r=>Equals(r[0],name)&&Equals(r[1],1L));
            Assert.Equal(7L,report[section].Sum(r=>(long)r[1]!));
        }
    }

    [Fact]
    public void Baseline_and_current_inputs_are_independent()
    {
        var r=Report(Sample(196,false));
        Assert.Equal("Historical net",r["Rate movement"][0][0]);
        Assert.Equal(3.06m,r["Rate movement"][0][2]);
        Assert.Equal("Missing production",r["Comparison inputs"][0][1]);
        Assert.Equal("Historical net",r["Comparison inputs"][1][1]);
    }

    [Fact]
    public void Trial_check_requires_data_without_changing_legacy_configuration()
    {
        RegisterOptions o=new(null,true,ApprovalLevels:2,ConfirmedRules:true,MonthEndLockDays:0,
            MonthEndHodDays:2,CastingCells:["SYN-1"]);
        TrialCheck Check(RegisterOptions profile,string? customer="SYN-C") => TrialCheck.Inspect(profile,Day,["S1","S2"],
            [new(1,"SYN-X",true,[new(5,1,"X",true)])],_=>customer,[21],[31],Stages.Detection,
            Stages.Detection.SelectMany(stage => new[]{"S1","S2"}.Select(s => new TrialRoster(stage,stage,s,true))).ToArray());
        Assert.False(Check(o).ChecksPassed);
        var points=new[]{("1",2,9),("2",3,11),("3A",4,9),("4",4,15),("5",3,12)};
        var ops=points.SelectMany(t=>Enumerable.Range(0,t.Item2).Select(i=>new MakerOperation(t.Item1,"SYN-"+i,
            Enumerable.Range(0,i==0?t.Item3-t.Item2+1:1).Select(j=>"SYN-"+j).ToArray()))).ToArray();
        RegisterOptions With(int id,DateOnly d)=>o with{ApprovedMaker=new MakerFlow(ops,[]),Maker=new MakerFlow(ops,[new(d,"SYN-1",id,1,5)])};
        var good = With(21,Day);
        Assert.True(Check(good).ChecksPassed);
        Assert.False(Check(good with { ApprovedMaker=null }).ChecksPassed);
        foreach (var changed in new[]{ops[0] with { Name="OTHER" }, ops[0] with { Causes=ops[0].Causes.Reverse().ToArray() }})
            Assert.False(Check(good with { Maker=good.Maker! with { Operations=[changed,..ops.Skip(1)] } }).ChecksPassed);
        foreach(var stage in new[]{"PO","PT","FI"})
        {
            var availability=Stages.Detection.SelectMany(x=>new[]{"S1","S2"}.Select(sh=>
                new TrialRoster(x,x,sh,x!=stage || sh=="S1"))).Append(new("OTHER",stage,"S2",true))
                .Append(new("OTHER",stage,"S1",true)).ToArray();
            var review=TrialCheck.Inspect(With(21,Day),Day,["S1","S2"],
                [new(1,"SYN-X",true,[new(5,1,"X",true)])],_=>"SYN-C",[21],[31],Stages.Detection,availability);
            Assert.False(review.ChecksPassed);
            Assert.Equal(new TrialRoster(stage,stage,"S2",false), Assert.Single(review.RosterGaps));
        }
        Assert.Equal(1,Check(With(22,Day)).InvalidLinks);
        Assert.Equal(1,Check(With(21,Day.AddDays(-1))).UnassignedMachines);
        Assert.Equal(1,Check(With(21,Day),null).MissingCustomers);
    }
}
