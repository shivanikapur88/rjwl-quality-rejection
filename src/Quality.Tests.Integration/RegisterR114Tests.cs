using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Fact]
    public async Task R114_rebook_waiting_across_carry_expiry_does_not_void_or_insert()
    {
        // Reserve both days. R112 closes the shared shop on 19 September.
        var d = new DateOnly(2036,10,11);
        await using var f = await FloorAsync(d, "R114A", 2, true, Trial100());
        await Start(f.OpG,"GDC-CAST",d,"A",f.G1);
        var p = Prod(f.G1,40,f.Model,f.Die1) with { CastingCell = "SYN-1" };
        var root = await Punch(f.OpG,"GDC-CAST",d,"A","Production",p);
        Assert.Equal(HttpStatusCode.OK,(await DecideWhy(f.SupA,root,1,Decisions.Return,ReturnReasons.WrongDateShift,"SYN day")).Status);
        var path = Path.GetTempFileName();
        try
        {
            var ops = new[] {"1","2","3A","4","5"}.Select(x=>new MakerOperation(x,"SYN-Op",["SYN-A"])).ToArray();
            await File.WriteAllTextAsync(path,JsonSerializer.Serialize(new MakerFlow(ops,[new(d,"SYN-1",f.G1,f.Model,f.Die1)])));
            var (trial, login) = await SameFloorAsync(f,new Dictionary<string,string?> {
                ["Register:MakerFlowPath"]=path, ["Register:AllowPreviousAllocation"]="true" });
            await using var app = trial;
            var op = await login("OpG");
            var hook = app.Services.GetRequiredService<RegisterReadHook>();
            var id = Guid.NewGuid();
            Task<Res> Send() => Rebook(op,root,1,"GDC-CAST",d.AddDays(1),"A",p,id);
            var before = DateTimeOffset.Parse("2036-10-12T04:29:59Z");
            f.Clock.Now = before;
            var ran = false;
            hook.RebookBeforeLock = () => { ran=true; f.Clock.Now=before.AddSeconds(2); return Task.CompletedTask; };
            Res result;
            try { result = await Send(); } finally { hook.RebookBeforeLock=null; }
            Assert.True(ran,result.ToString());
            Assert.Equal((HttpStatusCode.BadRequest,"maker_workflow"),(result.Status,result.Code));
            using var scope = app.Services.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IRegisterStore>();
            Assert.Null(await store.GetAsync(id));
            Assert.Equal(SubmissionStatus.Returned,(await store.GetAsync(root))!.Status);
        }
        finally { File.Delete(path); }
    }
}
