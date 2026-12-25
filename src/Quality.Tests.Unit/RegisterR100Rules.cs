using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR100Rules
{
    static PostedFact Count(int n, bool? gross=true) =>
        new(Guid.NewGuid(),"Production",1,new(2036,9,1),"S1",new(){ Produced=n, GrossMachining=gross },DateTime.UnixEpoch);
    static PostedFact Reject(string category,int n) => Count(0) with {
        Kind="Rejection",Payload=new(){Category=category,Quantity=n,DetectionStage="MC"} };
    [Fact]
    public void Gross_is_reduced_once_and_mixed_history_is_not_guessed()
    {
        PostedFact[] rejects=[Reject("MR",6),Reject("Setting",4),Reject("CRAM",3)];
        var rate=RegisterRates.Period([Count(200),..rejects],new HashSet<int>(),new HashSet<int>{1}).Single(x=>x.Name=="MR");
        Assert.Equal(196,rate.Production);
        Assert.Equal(6,rate.Rejects);
        Assert.Equal(3.06m,rate.Rate);
        Assert.Equal(190,rate.Production-rate.Rejects);
        Assert.Equal(196,ProductionRules.Net([Count(196,null)],rejects));
        Assert.Null(ProductionRules.Net([Count(196,null),Count(200)],rejects));
        Assert.Null(ProductionRules.Net([],rejects));
        Assert.Null(ProductionRules.Net([Count(3)],rejects));
    }

    [Fact]
    public void Hold_review_limit_has_two_boundaries()
    {
        var at=DateTime.UnixEpoch;
        var d=new DateOnly(2036,9,5);
        Assert.True(ProductionRules.HoldWindow(at,at.AddDays(1),d,d.AddDays(1)));
        Assert.Equal(("1 missing count", "3 missing counts"), (ProductionRules.MissingCounts(1), ProductionRules.MissingCounts(3)));
        Assert.False(ProductionRules.HoldWindow(at,at.AddDays(1).AddSeconds(1),d,d.AddDays(1)));
        Assert.False(ProductionRules.HoldWindow(at,at.AddHours(1),d,d.AddDays(2)));
        Assert.False(ProductionRules.HoldWindow(at,at.AddSeconds(-1),d,d));
    }

    [Fact]
    public void Missing_historical_cavity_cannot_migrate_to_another_model_or_new_punch()
    {
        var p=new RegisterPayload{ModelId=1,MachineId=1,Category="MR"};
        Assert.Null(RegisterValidation.TraceError(p,p));
        Assert.NotNull(RegisterValidation.TraceError(p));
        Assert.NotNull(RegisterValidation.TraceError(p with {ModelId=2},p));
        Assert.NotNull(RegisterValidation.TraceError(p with {CavityUnreadable=true},p));
    }
}
