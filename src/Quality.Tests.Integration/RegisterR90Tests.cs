using System.Net;
using System.Net.Http.Json;
using Quality.Core.Register;
using Xunit;
namespace Quality.Tests.Integration;
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R90_Astra_Hold_and_time()
    {
        var day = new DateOnly(2036, 9, 9);
        await using var f = await FloorAsync(day, "R90Z", levels:2, plantPunch:true,
           extra:new Dictionary<string,string?>{["Register:StageTraceability"]="true"});
        Assert.Equal(HttpStatusCode.OK,(await Start(f.OpM,"MC-LINE",day,"A",f.M1)).Status);
        var p=Rej(f.M1,"MR","MC","MC",1,"CHATTERING",model:f.Model,die:f.Die1)
            with { DetectedLocal="2036-09-09T06:15", CastingDate=day.AddDays(-1), CastingShift="A" };
        var hold = new { id = Guid.NewGuid(), station = "MC-LINE", date = day, shift = "A", issue = 8,
            modelId = f.Model, @ref = "SYN-R90Z" };
        const string path="/api/register/issues";
        Assert.Equal(HttpStatusCode.OK,(await f.OpM.PostAsJsonAsync(path,hold)).StatusCode);
        var tagged=p with {HoldTag=hold.@ref};
        async Task Refused(RegisterPayload payload, string code = "hold_mismatch")
        {
            var result = await Submit(f.OpM,"MC-LINE",day,"A","Rejection",payload);
            Assert.Equal(code, result.Code);
        }
        await Refused(tagged);
        await Refused(p with {CastingDate=day,CastingShift="B"}, "casting_window");
        await Refused(p with {HoldTag="SYN-UNKNOWN"});
        Assert.Equal(HttpStatusCode.OK,(await f.SupA.PostAsJsonAsync(path+"/"+hold.id+"/resolve", new {cavity="S1"})).StatusCode);
        await Refused(tagged with {DieId=f.Die2});
        var pair = await Task.WhenAll(
            Submit(f.OpM,"MC-LINE",day,"A","Rejection",tagged),
            Submit(f.OpM,"MC-LINE",day,"A","Rejection",tagged with { HoldTag=hold.@ref.ToLowerInvariant() }));
        var win = Assert.Single(pair, r => r.Status == HttpStatusCode.Created);
        Assert.Single(pair, r => r.Code == "hold_mismatch");
        var replay = await Submit(f.OpM,"MC-LINE",day,"A","Rejection",
            win == pair[0] ? tagged : tagged with { HoldTag=hold.@ref.ToLowerInvariant() }, id:win.Id);
        Assert.True(replay.Status is HttpStatusCode.OK or HttpStatusCode.Created, replay.ToString());
        Assert.Equal(win.Id, replay.Id);
    }
    [Fact]
    public async Task R90_Astra_Double()
    {
        var day = new DateOnly(2036, 9, 10);
        await using var f = await FloorAsync(day, "R90Y", levels:2, plantPunch:true,
           extra:new Dictionary<string,string?>{["Register:StageTraceability"]="true"});
        Assert.Equal(HttpStatusCode.OK,(await Start(f.OpM,"MC-LINE",day,"A",f.M1)).Status);
        var p=Rej(f.M1,"MR","MC","MC",1,"CHATTERING",model:f.Model,die:f.Die1)
            with { DetectedLocal="2036-09-10T06:15", CastingDate=day.AddDays(-1), CastingShift="A" };
        var hold = new { id = Guid.NewGuid(), station = "MC-LINE", date = day, shift = "A", issue = 8,
            modelId = f.Model, @ref = "SYN-R90Y" };
        const string path="/api/register/issues";
        Assert.Equal(HttpStatusCode.OK,(await f.OpM.PostAsJsonAsync(path,hold)).StatusCode);
        var tagged=p with {HoldTag=hold.@ref};
        var url=path+"/"+hold.id;
        Assert.Equal(HttpStatusCode.OK,(await f.SupA.PostAsJsonAsync(url+"/resolve", new {cavity="S1"})).StatusCode);
        async Task<Guid> Book()
        {
            var id=await Punch(f.OpM,"MC-LINE",day,"A","Rejection",tagged);
            Assert.Equal(HttpStatusCode.OK,(await Decide(f.SupA,id,1,Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK,(await Decide(f.Pqm,id,1,Decisions.Approve)).Status);
            return id;
        }
        var first=await Book();
        Assert.Single((await f.SupA.GetFromJsonAsync<System.Text.Json.JsonElement[]>(url+"/candidates"))!);
        var second=await Submit(f.OpM,"MC-LINE",day,"A","Rejection",tagged);
        Assert.Equal(HttpStatusCode.Conflict, second.Status);
        Assert.Equal(HttpStatusCode.OK, (await f.SupA.PostAsJsonAsync(url+"/finish",
            new {bookingId=first,effectiveId=first,effectiveVersion=1})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Submit(f.OpM,"MC-LINE",day,"A","Rejection",tagged)).Status);
    }
}
