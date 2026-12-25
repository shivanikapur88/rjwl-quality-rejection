using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Diagnostics;
using Quality.Core.Dtos;
using System.Text.Json;
using System.Net;
using System.Net.Http.Json;
using Quality.Core.Register;
using Xunit;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
namespace Quality.Tests.Integration;
public sealed partial class RegisterTests
{
 private sealed class Observe85<T>(Action<T> action):IObserver<T>
 {
   public void OnNext(T value)=>action(value);
   public void OnCompleted(){}
   public void OnError(Exception error){}
 }
 [Fact]
 public async Task R85_monthly_review_checks_role_and_filter()
 {
  await using var fl=await FloorAsync(new DateOnly(2035,9,12),"R85E",levels:2,plantPunch:true);
  const string path="/api/register/export/machining-review?month=2035-09&shift=";
  Assert.Equal(HttpStatusCode.Forbidden,(await fl.OpM.GetAsync(path+"S1")).StatusCode);
  Assert.Equal(HttpStatusCode.BadRequest,(await fl.Pqm.GetAsync(path+"A")).StatusCode);
  var file=await fl.Pqm.GetAsync(path+"S1%2BS2");
  Assert.Equal(HttpStatusCode.OK,file.StatusCode);
  var book=Xlsx.Read(await file.Content.ReadAsStreamAsync());
  Assert.Equal("S1+S2",book.Sheet("Machine shop MR (Stage 3A)").Text(1,1));
 }
 // Pause the reversal immediately before its update. A competing child must wait for the chain.
 [Fact] public async Task R85_concurrent_reversal()
 {
  var d=new DateOnly(2034,10,20);
  await using var fl=await FloorAsync(d,"Z84",levels:2,plantPunch:false);
  Assert.Equal(HttpStatusCode.OK,(await Start(fl.OpM,"MC-LINE",d,"A",fl.M1)).Status);
  var p=Rej(fl.M1,RejectCategory.CRAM,"MC","GDC",1,"AIR LEAKAGE",model:fl.Model) with {CavityUnreadable=true,CastingDate=d};
  var root=await Punch(fl.OpM,"MC-LINE",d,"A",RegisterKinds.Rejection,p);
  Assert.Equal(HttpStatusCode.OK,(await Decide(fl.SupA,root,1,Decisions.Verify)).Status);
  Assert.Equal(HttpStatusCode.OK,(await Decide(fl.Pqm,root,1,Decisions.Approve)).Status);
  var (app,As)=await SameFloorAsync(fl,new Dictionary<string,string?>{["Register:CavityRequired"]="true",["Register:UnreadableCavityAllowed"]="false",["Register:CastingDateAtMachining"]="true"});
  await using var api=app;
  var author=await As("Pqm");
  var u=await F.CreateUserAsync("PlantQualityManager","GDC","CNC");
  using var signer=ClientFor(app,await F.LoginAsync(u.Username,u.Password));
  Task<Res> Amend(Guid id, RegisterPayload q)=>Submit(author,"MC-LINE",d,"A",RegisterKinds.Rejection,q,amends:id,reason:"review");
  var first=await Amend(root,p with {Remarks="keep"});
  Assert.Equal(HttpStatusCode.Created,first.Status);
  fl.Clock.Now=fl.Clock.Now.AddMinutes(1);
  Assert.Equal(HttpStatusCode.OK,(await Decide(signer,first.Id,1,Decisions.Approve)).Status);
  var child=await Amend(first.Id,p with {Remarks="nested"});
  Assert.Equal(HttpStatusCode.Created,child.Status);
  var g=await Read(await signer.PostAsJsonAsync("/api/register/decisions/group",
    new GroupDecideRequest(Guid.NewGuid(),Decisions.Approve,[new GroupItem(child.Id,1)],null)));
  Assert.Equal("group_amendment",g.Code);
  var reverse=await Submit(author,"MC-LINE",d,"A",RegisterKinds.Rejection,new RegisterPayload(),amends:first.Id,reversal:true,reason:"reverse");
  Assert.Equal(HttpStatusCode.Created,reverse.Status);
  fl.Clock.Now=fl.Clock.Now.AddMinutes(1);
  using var release=new ManualResetEventSlim();
  using var second=new ManualResetEventSlim();
  var firstUpdate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  var childUpdate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
  IDisposable? hook=null;
  using var listeners=DiagnosticListener.AllListeners.Subscribe(new Observe85<DiagnosticListener>(l=>{
    if(l.Name=="Microsoft.EntityFrameworkCore") hook=l.Subscribe(new Observe85<KeyValuePair<string,object?>>(v=>{
     if(v.Value is CommandEventData e && v.Key.EndsWith("CommandExecuting") && e.Command.CommandText.Contains("UPDATE") && e.Command.CommandText.Contains("ApprovedVersion")){
       var ids=e.Command.Parameters.Cast<System.Data.Common.DbParameter>().Select(x=>x.Value).OfType<Guid>().ToArray();
       if(ids.Contains(reverse.Id)){firstUpdate.TrySetResult(); release.Wait(15000);}
       if(ids.Contains(child.Id)){childUpdate.TrySetResult();second.Wait(15000);}
     }
    }));
  }));
  try{
    var rev=Task.Run(()=>Decide(signer,reverse.Id,1,Decisions.Approve));
    await firstUpdate.Task.WaitAsync(TimeSpan.FromSeconds(12));
    fl.Clock.Now=fl.Clock.Now.AddMinutes(1);
    var pending=Task.Run(()=>Decide(signer,child.Id,1,Decisions.Approve));
    await Task.WhenAny(childUpdate.Task,Task.Delay(4000));
    release.Set();
    Assert.Equal(HttpStatusCode.OK,(await rev).Status);
    second.Set();
    var late=await pending;
    // R128 (D1): the refusal now says what happened (the booking was cancelled since), and it waited for the reversal before it was judged
    Assert.False(childUpdate.Task.IsCompleted);
    Assert.True(late.Code=="approval_reversed_since",$"Child passed rules before reversal committed = {childUpdate.Task.IsCompleted}, then committed after reversal with {late.Status} {late.Code}");
  }finally{release.Set();second.Set();hook?.Dispose();}
 }
}
