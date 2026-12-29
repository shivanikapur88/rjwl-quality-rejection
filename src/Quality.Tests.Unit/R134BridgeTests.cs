using System.Text.Json;
using Quality.Core.Register;

namespace Quality.Tests.Unit;

public class R134BridgeTests
{
    [Fact]
    public void Source_tool_assignment_and_run_must_survive_delivery_unchanged()
    {
        var at=DateTimeOffset.Parse("2031-01-02T02:00:00+05:30");
        var day=new DateOnly(2031,1,1);
        var id=Guid.NewGuid();
        var original=new ProductionSignal(1,2,40,at,"S2",day,"GDC",new string('a',64),"A",3,null,"D","R1","Monitor");
        var evidence=new SignalEvidence(1,id,"GDC",original);
        var audit=new SelectionTrace("selection",1,2,3,"GDC",at,40,true,false,null,original.Run,"D","R1","Monitor");
        var p=new RegisterPayload { MachineId=1,ModelId=2,DieId=3,CastingCell="A",Produced=40,SelectionTrace=audit };
        Assert.Equal(p,RegisterPayload.FromJson(p.ToJson()));
        var entry=new SubmitRequest(Guid.NewGuid(),"Production","GDC",day,"S2",p,AttendanceId:id,SavedAtUtc:at.AddSeconds(20));
        var path=Path.GetTempFileName();
        try
        {
            void Save(ProductionSignal s) => File.WriteAllText(path,JsonSerializer.Serialize(new[]{s}));
            Save(original with { Actual=41, At=at.AddSeconds(10) });
            bool Match(SubmitRequest r) => evidence.Matches(1,r,at.AddMinutes(1).UtcDateTime,path);
            Assert.True(Match(entry));
            foreach(var fake in new[]{audit with { PhysicalTool=null }, audit with { Origin="V15" },
                audit with { MappingRevision="R2" },audit with { RunRef=null }})
                Assert.False(Match(entry with { Payload=p with { SelectionTrace=fake } }));
            Save(original with { PhysicalTool="D2" });
            Assert.False(Match(entry));
            Save(original with { MappingRevision="R2" });
            Assert.False(Match(entry));
            Assert.True(evidence.Matches(1,entry with {Queued=true},at.AddHours(1).UtcDateTime,path));
            Assert.False(evidence.Matches(1,entry with {Queued=true,SavedAtUtc=at.AddMinutes(6)},at.AddHours(1).UtcDateTime,path));
            Assert.False((original with {Source="VMC"}).ValidOrigin());
        }
        finally { File.Delete(path); }
    }
}
