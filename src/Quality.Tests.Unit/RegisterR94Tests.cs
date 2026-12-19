using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public sealed class RegisterR94Tests
{
    static readonly DateOnly Day = new(2031,6,3);
    static readonly DateTime Now = Day.ToDateTime(new TimeOnly(10,0), DateTimeKind.Utc);
    static PostedFact Fact(int n, bool reject = false, string shift = "S1", string name = "SYN") =>
        new(Guid.NewGuid(),reject ? RegisterKinds.Rejection : RegisterKinds.Production,1,Day,shift,
            new RegisterPayload { ModelId=1, MachineId=1, Produced=reject ? null : n, Quantity=reject ? n : null,
                DetectionStage=reject ? Stages.Machining : null, Category=reject ? RejectCategory.MR : null,
                Defect=reject ? name : null }, Now);
    static ManagementReport Build(params PostedFact[] facts) => ManagementReport.Build("2031-06","S1+S2",true,
        Now.AddHours(-6),Now,facts,[],[],new Dictionary<int,string>(),_ => null,[],through:Day);
    static ManagementTable Section(ManagementReport r,string name) => r.Tables.Single(t=>t.Name==name);

    [Fact]
    public void Shift_rates_are_weighted_and_gaps_do_not_become_zero()
    {
        var r=Build(Fact(10),Fact(1,true),Fact(90,false,"S2"),Fact(3,true,"S2"));
        Assert.Equal(4m,Section(r,"Executive summary").Rows[0][4]);
        Assert.Null(Section(r,"Period trends").Rows[1][4]);
        Assert.Equal(18,r.Tables.Count);
        var missing=Build(Fact(10),Fact(1,true,"S2"));
        Assert.Null(Section(missing,"Machine defect heatmap").Rows[0][4]);
        Assert.Null(Section(missing,"Period trends").Rows[2][5]);
    }

    [Fact]
    public void All_defects_are_accounted_for_including_ties_and_sparse_machines()
    {
        var r=Build(Fact(200),Fact(80,true),Fact(10,true,name:"B"),Fact(10,true,name:"A"));
        var rows=Section(r,"Defect Pareto").Rows;
        Assert.Equal("Yes",rows[0][4]);
        Assert.Equal("No",rows[1][4]);
        Assert.Equal("A",rows[1][0]);
        Assert.Equal(100m,rows[2][3]);
        Assert.Equal(40m,Section(r,"Machine defect heatmap").Rows[0][4]);
        Assert.Equal(100L,Section(r,"DPR reconciliation").Rows[0][1]);
    }

    [Fact]
    public void Hold_age_stops_at_closure_and_a_changed_link_is_flagged()
    {
        var r=Build();
        var id=Guid.NewGuid();
        r.AddHolds([new(Day,"S1","SYN",Now.AddHours(-8),Now.AddHours(-7),Now.AddHours(-6),id,id,1)],
            Now,new Dictionary<Guid,IReadOnlyList<Submission>>());
        r.AddExceptions([], (0,0),0);
        var row=Section(r,"HOLD and ageing").Rows.Single();
        Assert.Equal(2,row[4]);
        Assert.Equal(1,row[5]);
        Assert.Equal("Review required",row[6]);
        Assert.Equal("Review required",Section(r,"Executive summary").Breakdown.Last().Rows[1][1]);
    }

    [Fact]
    public void Large_shift_retains_every_booking_in_the_machine_matrix()
    {
        var facts=Enumerable.Range(0,10000).Select(i=>Fact(1,true,name:"D"+(i%25))).ToList();
        facts.Add(Fact(20000));
        var r=Build(facts.ToArray());
        var sections=Section(r,"Machine defect heatmap").Breakdown;
        Assert.Equal(10000L,sections.Single(t=>t.Name=="MR detail").Rows.Sum(row=>(long)row[5]!));
        var grid=sections.Where(t=>t.Name=="MR wheels by machine").ToList();
        Assert.Equal(5,grid.Count);
        Assert.Equal(10000L,grid.SelectMany(g=>g.Rows).SelectMany(row=>row.Skip(1)).Cast<long>().Sum());
        Assert.Equal(50m,Section(r,"Executive summary").Rows[0][4]);
    }
}
