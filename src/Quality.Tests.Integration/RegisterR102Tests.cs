using Quality.Core.Register;
using System.Net;
using System.Text.Json;
using Xunit;
namespace Quality.Tests.Integration;
public sealed partial class RegisterTests
{
 [Fact]
 public async Task R102_StaleNote()
 {
   var d=new DateOnly(2036,9,15);
   await using var f=await FloorAsync(d,"D101A",2,true,Trial100());
   await Start(f.OpM,"MC-LINE",d,"A",f.M1);
   var old=new RegisterPayload{BookingPoint="3A",ReworkStage="G3A",ReworkOperation="CHATTER",Defect="Chatter mark 1",Operations=1};
   var root=await Punch(f.OpM,"MC-LINE",d,"A","Rework",old);
   Assert.Equal(HttpStatusCode.OK,(await Decide(f.SupA,root,1,Decisions.Verify)).Status);
   Assert.Equal(HttpStatusCode.OK,(await Decide(f.Pqm,root,1,Decisions.Approve)).Status);
   var path=Path.GetTempFileName();
   try{
    var opts=Trial100();opts["Register:MakerFlowPath"]=path;
    await File.WriteAllTextAsync(path,JsonSerializer.Serialize(new MakerFlow(new[]{"1","2","3A","4","5"}.Select(x=>new MakerOperation(x,"SYN-Op",["SYN-A"])).ToArray(),[])));
    var (app,As)=await SameFloorAsync(f,opts);
    await using var api=app;
    var author=await As("Pqm");
    var u=await F.CreateUserAsync("PlantQualityManager","GDC","CNC");
    using var signer=ClientFor(app,await F.LoginAsync(u.Username,u.Password));
    Task<Res> Amend(RegisterPayload p)=>Submit(author,"MC-LINE",d,"A","Rework",p,amends:root,reason:"SYN review");
    var fixedRow=await Amend(old with {ReworkOperation="3A-SYN-Op",Defect="SYN-A",CastingDate=d,CastingShift="A",ModelId=f.Model,DieId=f.Die1,MachineId=f.M1});
    Assert.Equal(HttpStatusCode.Created,fixedRow.Status);
    var pending=await Amend(old with {Remarks="SYN old note"});
    Assert.Equal(HttpStatusCode.Created,pending.Status);
    f.Clock.Now=f.Clock.Now.AddMinutes(1);
    Assert.Equal(HttpStatusCode.OK,(await Decide(signer,fixedRow.Id,1,Decisions.Approve)).Status);
    f.Clock.Now=f.Clock.Now.AddMinutes(1);
    var stale=await Decide(signer,pending.Id,1,Decisions.Approve);
    Assert.Equal((HttpStatusCode.Conflict,"approval_rules"),(stale.Status,stale.Code));
   }finally{File.Delete(path);}
 }
 [Fact]
 public async Task R102_AgeOnRebook()
 {
   var d=new DateOnly(2036,9,15);
   var path=Path.GetTempFileName();
   try{
    var opts=Trial100();opts["Register:MakerFlowPath"]=path;
    await File.WriteAllTextAsync(path,JsonSerializer.Serialize(new MakerFlow(new[]{"1","2","3A","4","5"}.Select(x=>new MakerOperation(x,"SYN-Op",["SYN-A"])).ToArray(),[])));
    await using var f=await FloorAsync(d,"D101B",2,true,opts);
    await Start(f.OpM,"MC-LINE",d,"A",f.M1);
    var p=new RegisterPayload{BookingPoint="3A",ReworkStage="G3A",ReworkOperation="3A-SYN-Op",Defect="SYN-A",Operations=1,CastingDate=d.AddDays(-366),CastingShift="A",ModelId=f.Model,DieId=f.Die1,MachineId=f.M1};
    var root=await Punch(f.OpM,"MC-LINE",d,"A","Rework",p);
    Assert.Equal(HttpStatusCode.OK,(await DecideWhy(f.SupA,root,1,Decisions.Return,ReturnReasons.WrongDateShift,"SYN day")).Status);
    f.Clock.Now=f.Clock.Now.AddDays(1);
    var again=await Rebook(f.OpM,root,1,"MC-LINE",d.AddDays(1),"A",p);
    Assert.Equal((HttpStatusCode.BadRequest,"casting_too_old"),(again.Status,again.Code));
   }finally{File.Delete(path);}
 }
}
