using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Dtos;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Fact]
    public async Task R118_supervised_preview_blocks_missing_machine_even_when_all_cells_covered()
    {
        using var dir = new TestFiles118();
        var day = new DateOnly(2036,9,27);
        await using var f = await FloorAsync(day,"R118A",2,true,Trial100());
        f.Clock.Now = DateTimeOffset.Parse("2036-09-27T04:00:00Z");
        var created = await f.Admin.PostAsJsonAsync("/api/admin/machines",
            new CreateMachineRequest(f.Gdc,"SYN-G2-118","SYNTHETIC SYN-G2-118",true));
        var second = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var ops = new[] { "1","2","3A","4","5" }.Select(x=>new MakerOperation(x,"SYN-Op",["SYN-A"])).ToArray();
        var path = dir.File("matrix.json");
        var approved = dir.File("reference.json");
        DailyCell[] rows = [new(day,"SYN-1",f.G1,f.Model,f.Die1), new(day,"SYN-2",f.G1,f.Model,f.Die1)];
        await File.WriteAllTextAsync(path,JsonSerializer.Serialize(new MakerFlow(ops,[rows[0], rows[0] with {Day=day.AddDays(-90)}])));
        File.Copy(path,approved);
        var (app,login) = await SameFloorAsync(f,new Dictionary<string,string?> {
            ["Register:RequireDailyAssignments"]="true", ["Register:MakerFlowPath"]=path,
            ["Register:ApprovedMakerFlowPath"]=approved, ["Register:SupervisedTrial"]="true",
            ["Register:AllocationJournal"]=dir.File("revisions.json") });
        await using var _ = app;
        var reviewer=await login("SupA");
        foreach(var requested in new[]{day,day.AddDays(-90),day.AddDays(-10)})
        {
            var ctx=(await reviewer.GetFromJsonAsync<JsonElement>($"/api/register/context?date={requested:yyyy-MM-dd}")).GetProperty("context");
            var cells=ctx.GetProperty("dailyCells");
            Assert.Equal(requested==day.AddDays(-10)?0:1,cells.GetArrayLength());
            Assert.All(cells.EnumerateArray(),cell=>Assert.Equal(requested,cell.GetProperty("day").Deserialize<DateOnly>()));
            Assert.True(ctx.GetProperty("dailyRequired").GetBoolean());
        }
        const string url="/api/register/allocations";
        var request=new {day,version=0,reason="SYN check",rows,publish=false};
        var preview=await reviewer.PostAsJsonAsync(url,request);
        Assert.Equal(HttpStatusCode.OK,preview.StatusCode);
        var plan=await preview.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array,plan.GetProperty("rosterGaps").ValueKind);
        Assert.True(plan.GetProperty("blocked").GetBoolean());
        Assert.Contains(second,plan.GetProperty("uncovered").EnumerateArray().Select(x=>x.GetInt32()));
        Assert.False(plan.TryGetProperty("preview",out var token) && token.ValueKind==JsonValueKind.String);
        var denied=await reviewer.PostAsJsonAsync(url,request with {publish=true});
        Assert.Equal(HttpStatusCode.Conflict,denied.StatusCode);
        Assert.Equal("allocation_coverage",(await denied.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(0,(await reviewer.GetFromJsonAsync<JsonElement>(url+"?day=2036-09-27")).GetProperty("version").GetInt32());
    }

    private sealed class TestFiles118 : IDisposable
    {
        readonly DirectoryInfo root=Directory.CreateTempSubdirectory();
        public string File(string name)=>Path.Combine(root.FullName,name);
        public void Dispose()=>root.Delete(true);
    }
}
