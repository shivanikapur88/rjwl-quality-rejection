using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Fact]
    public async Task R115_section_upload_preview_publish_replay_and_rollback()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var day = new DateOnly(2036,9,26);
            await using var f = await FloorAsync(day,"R115A",2,true,Trial100());
            f.Clock.Now = DateTimeOffset.Parse("2036-09-26T04:00:00Z");
            var ops = new[] { "1","2","3A","4","5" }.Select(x=>new MakerOperation(x,"SYN-Op",["SYN-A"])).ToArray();
            var path = Path.Combine(dir.FullName,"input.json");
            DailyCell[] rows = [new(day,"SYN-1",f.G1,f.Model,f.Die1), new(day,"SYN-2",f.G1,f.Model,f.Die1)];
            await File.WriteAllTextAsync(path,JsonSerializer.Serialize(new MakerFlow(ops,[rows[0]])));
            var (app,As) = await SameFloorAsync(f,new Dictionary<string,string?> {
                ["Register:RequireDailyAssignments"]="true", ["Register:MakerFlowPath"]=path,
                ["Register:AllocationJournal"]=Path.Combine(dir.FullName,"versions.json"),
                ["Register:AllowPreviousAllocation"]="true",["Register:CarryMissingCells"]="true" });
            await using var _ = app;
            var qm = await As("SupA");
            var op = await As("OpG");
            const string url = "/api/register/allocations";
            const string get = url+"?day=2036-09-26";
            object Body(bool publish, DailyCell[] list, int version=0,int? restore=null,string? preview=null) =>
                new { day,version,reason="SYN-change",rows=list,restore,publish,preview };
            Assert.Equal(HttpStatusCode.Forbidden,(await op.GetAsync(get)).StatusCode);
            // R125: the state of the list is visible before any change. A cell or a machine without a row is named; the day after has none
            var state=await qm.GetFromJsonAsync<JsonElement>(get);
            Assert.Equal(["SYN-2"],state.GetProperty("missing").EnumerateArray().Select(x=>x.GetString()!));
            Assert.DoesNotContain(f.G1,state.GetProperty("uncovered").EnumerateArray().Select(x=>x.GetInt32()));
            var tomorrow=await qm.GetFromJsonAsync<JsonElement>(url+"?day=2036-09-27");
            Assert.Empty(tomorrow.GetProperty("rows").EnumerateArray()); Assert.Equal(2,tomorrow.GetProperty("missing").GetArrayLength());
            Assert.Contains(f.G1,tomorrow.GetProperty("uncovered").EnumerateArray().Select(x=>x.GetInt32()));
            Assert.Equal(HttpStatusCode.Forbidden,(await op.PostAsJsonAsync(url,Body(true,rows))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await qm.PostAsJsonAsync(url,Body(true,[rows[0],rows[0]]))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await qm.PostAsJsonAsync(url,Body(true,[rows[0] with { MachineId=-1 }]))).StatusCode);
            async Task Reject(object body,string code,HttpStatusCode status=HttpStatusCode.BadRequest)
            {
                var response=await qm.PostAsJsonAsync(url,body);
                Assert.Equal(status,response.StatusCode);
                var error=await response.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal("allocation_"+code,error.GetProperty("code").GetString());
                Assert.False(error.TryGetProperty("preview",out var unused));
            }
            await Reject(Body(false,rows,1),"stale",HttpStatusCode.Conflict);
            await Reject(new { day=day.AddDays(1),version=0,reason="test",rows },"day");
            await Reject(new { day,version=0,reason=" ",rows },"reason");
            await Reject(Body(false,[]),"rows");
            await Reject(Body(false,[],0,0),"restore");
            await Reject(Body(false,[rows[0],rows[0]]),"duplicate");
            await Reject(Body(false,[rows[1] with {MachineId=-1}]),"reference");
            await Reject(Body(true,[rows[1]],preview:"invalid"),"preview",HttpStatusCode.Conflict);
            var unchanged = await qm.PostAsJsonAsync(url, Body(false,[rows[0]]));
            Assert.Equal(HttpStatusCode.Conflict,unchanged.StatusCode);
            var refusal = await unchanged.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("allocation_unchanged",refusal.GetProperty("code").GetString());
            Assert.False(refusal.TryGetProperty("preview",out var unusedPreview));
            var preview = await qm.PostAsJsonAsync(url,Body(false,[rows[1]]));
            Assert.Equal(HttpStatusCode.OK,preview.StatusCode);
            var plan=await preview.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2,plan.GetProperty("total").GetInt32());
            Assert.Equal(0,(await qm.GetFromJsonAsync<JsonElement>(get)).GetProperty("version").GetInt32());
            var token=plan.GetProperty("preview").GetString();
            Assert.Equal(HttpStatusCode.Conflict,(await qm.PostAsJsonAsync(url,Body(true,[rows[1]]))).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await qm.PostAsJsonAsync(url,Body(true,rows,preview:token))).StatusCode);
            Assert.Equal(HttpStatusCode.OK,(await qm.PostAsJsonAsync(url,Body(true,[rows[1]],preview:token))).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await qm.PostAsJsonAsync(url,Body(true,rows))).StatusCode);
            f.Clock.Now=f.Clock.Now.AddSeconds(1);
            var undo=await qm.PostAsJsonAsync(url,Body(false,[],1,0));
            var restoreToken=(await undo.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("preview").GetString();
            Assert.Equal(HttpStatusCode.OK,(await qm.PostAsJsonAsync(url,Body(true,[],1,0,restoreToken))).StatusCode);
            var result=await qm.GetFromJsonAsync<JsonElement>(get);
            Assert.Equal(3,result.GetProperty("history").GetArrayLength());
            Assert.Equal([(2,0,1),(1,1,0),(0,1,0)],result.GetProperty("history").EnumerateArray().Select(x=>
                (x.GetProperty("version").GetInt32(),x.GetProperty("added").GetInt32(),x.GetProperty("removed").GetInt32())));
            Assert.Single(result.GetProperty("rows").EnumerateArray());
            f.Clock.Now=f.Clock.Now.AddSeconds(1);
            var retry=await qm.PostAsJsonAsync(url,Body(false,rows,2));
            var ticket=(await retry.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("preview").GetString();
            var stray=Path.Combine(dir.FullName,"versions.json.days","0000000003.json");
            await File.WriteAllTextAsync(stray,"preserve");
            await Reject(Body(true,rows,2,preview:ticket),"recovery",HttpStatusCode.Conflict);
            Assert.Equal("preserve",await File.ReadAllTextAsync(stray));
            Assert.Equal(2,(await qm.GetFromJsonAsync<JsonElement>(get)).GetProperty("version").GetInt32());
        }
        finally { dir.Delete(true); }
    }
}
