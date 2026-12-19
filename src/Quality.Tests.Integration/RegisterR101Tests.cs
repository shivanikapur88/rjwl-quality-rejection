using Quality.Core.Register;
using System.Text.Json;
using System.Net;
using Xunit;

namespace Quality.Tests.Integration;
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R101_maker_rework_is_stage_bound_and_preserves_the_cast()
    {
        var path = Path.GetTempFileName();
        try
        {
            var o = Trial100();
            o["Register:MakerFlowPath"] = path;
            var flow = new MakerFlow(new[]{"1","2","3A","4","5"}.Select(point =>
                new MakerOperation(point,"SYN-Op",["SYN-A","SYN-B"])).ToArray(),[]);
            await File.WriteAllTextAsync(path,JsonSerializer.Serialize(flow));
            var day = new DateOnly(2036,9,15);
            await using var f = await FloorAsync(day,"R101",2,true,o);
            await Start(f.OpM,"MC-LINE",day,"A",f.M1);
            var x = new RegisterPayload { BookingPoint="3A", ReworkStage="G3A", ReworkOperation="3A-SYN-Op",
                Operations=1, Defect="SYN-A", ModelId=f.Model, DieId=f.Die1, MachineId=f.M1, CastingDate=day, CastingShift="A" };
            foreach (var p in new[]{x with { CastingShift=null },x with { CastingDate=day.AddDays(-367) },
                x with { MachineId=null },x with { DieId=null },x with { CastingCell="SYN-1" },
                x with { Operations=2 }, x with { Defect="SYN-Z" },x with { CastingShift="B" },
                x with { ReworkOperation="4-SYN-Op",BookingPoint="3B",ReworkStage="G3B4" }})
                Assert.Equal(HttpStatusCode.BadRequest,(await Submit(f.OpM,"MC-LINE",day,"A","Rework",p)).Status);
            var r = await Punch(f.OpM,"MC-LINE",day,"A","Rework",x);
            var v = (await Get(f.OpM,$"/api/register/submissions/{r}")).Body.GetProperty("submission").GetProperty("versions")[0].GetProperty("payload");
            Assert.Equal("A",v.GetProperty("castingShift").GetString());
            Assert.Equal(f.Die1,v.GetProperty("dieId").GetInt32());
            Assert.Equal(f.M1,v.GetProperty("machineId").GetInt32());
        }
        finally { File.Delete(path); }
    }
}
