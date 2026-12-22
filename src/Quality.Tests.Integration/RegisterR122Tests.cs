using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.DataProtection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Fact]
    public async Task R122_restart_requires_original_preview_keys()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var day = new DateOnly(2036,9,26);
            await using var f = await FloorAsync(day,"R122K",2,true,Trial100());
            f.Clock.Now = DateTimeOffset.Parse("2036-09-26T04:00:00Z");
            var ops = new[] { "1","2","3A","4","5" }.Select(x=>new MakerOperation(x,"SYN-Op",["SYN-A"])).ToArray();
            var path = Path.Combine(dir.FullName,"input.json");
            DailyCell[] rows = [new(day,"SYN-1",f.G1,f.Model,f.Die1), new(day,"SYN-2",f.G1,f.Model,f.Die1)];
            await File.WriteAllTextAsync(path,JsonSerializer.Serialize(new MakerFlow(ops,[rows[0]])));
            const string url="/api/register/allocations";
            string? preview=null;
            foreach(var keys in new[]{"original","replacement","original"})
            {
                var (app,As)=await SameFloorAsync(f,new Dictionary<string,string?> {
                    ["Register:AllowPreviousAllocation"]="true",["Register:CarryMissingCells"]="true",
                    ["Register:RequireDailyAssignments"]="true", ["Register:MakerFlowPath"]=path,
                    ["Register:AllocationJournal"]=Path.Combine(dir.FullName,"versions.json") },
                    services=>services.AddDataProtection().SetApplicationName("SYN-R122")
                        .PersistKeysToFileSystem(dir.CreateSubdirectory(keys)));
                await using var host=app;
                var qm=await As("SupA");
                var reply=await qm.PostAsJsonAsync(url,new {day,version=0,reason="SYN-change",
                    rows=new[]{rows[1]},publish=preview!=null,preview});
                if(keys=="replacement")
                {
                    Assert.Equal(HttpStatusCode.Conflict,reply.StatusCode);
                    Assert.Equal("allocation_preview",(await reply.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
                    continue;
                }
                Assert.True(reply.StatusCode==HttpStatusCode.OK,await reply.Content.ReadAsStringAsync());
                if(preview==null)
                {
                    preview=(await reply.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("preview").GetString();
                    Assert.False(string.IsNullOrEmpty(preview));
                }
                else
                    Assert.Equal(1,(await qm.GetFromJsonAsync<JsonElement>(url+"?day=2036-09-26")).GetProperty("version").GetInt32());
            }
        }
        finally { dir.Delete(true); }
    }
}
