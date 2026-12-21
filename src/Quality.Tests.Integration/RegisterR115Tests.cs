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
            Assert.Equal(HttpStatusCode.Forbidden,(await op.PostAsJsonAsync(url,Body(true,rows))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await qm.PostAsJsonAsync(url,Body(true,[rows[0],rows[0]]))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await qm.PostAsJsonAsync(url,Body(true,[rows[0] with { MachineId=-1 }]))).StatusCode);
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
            Assert.Single(result.GetProperty("rows").EnumerateArray());
        }
        finally { dir.Delete(true); }
    }
}
