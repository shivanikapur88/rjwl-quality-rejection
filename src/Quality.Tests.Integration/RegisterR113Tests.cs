using System.Net;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;
namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Fact]
    public async Task R113_Incomplete_trial_blocks_a_new_rebook_but_not_its_receipt()
    {
        // R114: keep both days independent of the R112 closure of MC shift A on September 16.
        var d = new DateOnly(2036,9,23);
        var path = Path.GetTempFileName();
        var reference = Path.GetTempFileName();
        try
        {
            var options = Trial100();
            options["Register:MakerFlowPath"] = path;
            var ops = new[] {"1","2","3A","4","5"}.Select(x=>new MakerOperation(x,"SYN-Op",["SYN-A"])).ToArray();
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new MakerFlow(ops,[])));
            File.Copy(path,reference,true);
            await using var f = await FloorAsync(d,"R113B",2,true,options);
            await Start(f.OpM,"MC-LINE",d,"A",f.M1);
            var p = new RegisterPayload { BookingPoint="3A", ReworkStage="G3A", ReworkOperation="3A-SYN-Op",
                Defect="SYN-A", Operations=1, CastingDate=d, CastingShift="A", ModelId=f.Model, DieId=f.Die1, MachineId=f.M1 };
            var root = await Punch(f.OpM,"MC-LINE",d,"A","Rework",p);
            Assert.Equal(HttpStatusCode.OK,(await DecideWhy(f.SupA,root,1,Decisions.Return,ReturnReasons.WrongDateShift,"SYN day")).Status);
            f.Clock.Now=f.Clock.Now.AddDays(1);
            var (trial,login) = await SameFloorAsync(f,new Dictionary<string,string?> {
                ["Register:SupervisedTrial"]="true",["Register:RequireDailyAssignments"]="true",
                ["Register:ApprovedMakerFlowPath"]=reference });
            await using var app = trial;
            var op = await login("OpM");
            var id = Guid.NewGuid();
            Task<Res> Send(HttpClient c) => Rebook(c,root,1,"MC-LINE",d.AddDays(1),"A",p,id);
            var refused = await Send(op);
            Assert.Equal((HttpStatusCode.Conflict,"trial_not_ready"),(refused.Status,refused.Code));
            var accepted = await Send(f.OpM);
            Assert.True(accepted.Status == HttpStatusCode.OK,accepted.ToString());
            Assert.Equal(HttpStatusCode.OK,(await Send(op)).Status);
        }
        finally { File.Delete(path); File.Delete(reference); }
    }
}
