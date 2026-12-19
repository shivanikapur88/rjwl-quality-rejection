using System.Net;
using System.Net.Http.Json;
using Quality.Core.Register;
using Xunit;
namespace Quality.Tests.Integration;
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R91_previous_day_hold_can_close_and_its_original_chain_can_be_amended_and_reversed()
    {
        var day = new DateOnly(2036, 9, 11);
        await using var f = await FloorAsync(day, "R91Y", levels:2, plantPunch:true,
           extra:new Dictionary<string,string?>{["Register:StageTraceability"]="true"});
        Assert.Equal(HttpStatusCode.OK,(await Start(f.OpM,"MC-LINE",day,"A",f.M1)).Status);
        var p=Rej(f.M1,"MR","MC","MC",1,"CHATTERING",model:f.Model,die:f.Die1)
            with { DetectedLocal="2036-09-11T06:15", CastingDate=day.AddDays(-1), CastingShift="A" };
        var hold = new { id = Guid.NewGuid(), station = "MC-LINE", date = day.AddDays(-1), shift = "B", issue = 8,
            modelId = f.Model, @ref = "SYN-R91Y" };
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
        Assert.Equal(HttpStatusCode.OK, (await f.SupA.PostAsJsonAsync(url+"/finish",
            new {bookingId=first,effectiveId=first,effectiveVersion=1})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Submit(f.OpM,"MC-LINE",day,"A","Rejection",tagged)).Status);

        // A fresh issue with the same physical tag must have an independent owner and closure.
        var secondHold = hold with { id=Guid.NewGuid(), date=day, shift="A" };
        var secondUrl=path+"/"+secondHold.id;
        Assert.Equal(HttpStatusCode.OK,(await f.OpM.PostAsJsonAsync(path,secondHold)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await f.SupA.PostAsJsonAsync(secondUrl+"/resolve",new {cavity="S1"})).StatusCode);
        var second=await Book();
        Assert.Single((await f.SupA.GetFromJsonAsync<System.Text.Json.JsonElement[]>(secondUrl+"/candidates"))!);
        Assert.Equal(HttpStatusCode.OK,(await f.SupA.PostAsJsonAsync(secondUrl+"/finish",
            new {bookingId=second,effectiveId=second,effectiveVersion=1})).StatusCode);

        var u = await F.CreateUserAsync("PlantQualityManager", "GDC", "CNC");
        using var signer = ClientFor(f.App, await F.LoginAsync(u.Username, u.Password));
        var amendment = await Submit(f.Pqm,"MC-LINE",day,"A","Rejection",tagged with { Remarks = "checked" },amends:first,reason:"review");
        Assert.True(amendment.Status == HttpStatusCode.Created, amendment.ToString());
        Assert.Equal(HttpStatusCode.OK,(await Decide(signer,amendment.Id,1,Decisions.Approve)).Status);
        var reversal = await Submit(f.Pqm,"MC-LINE",day,"A","Rejection",new RegisterPayload(),amends:amendment.Id,reversal:true,reason:"withdraw");
        Assert.True(reversal.Status == HttpStatusCode.Created, reversal.ToString());
        Assert.Equal(HttpStatusCode.OK,(await Decide(signer,reversal.Id,1,Decisions.Approve)).Status);
        Assert.Equal(HttpStatusCode.Conflict,(await Submit(f.OpM,"MC-LINE",day,"A","Rejection",tagged)).Status);
    }

    [Fact]
    public async Task R91_correct_legacy_reject_without_inventing_time_or_shift()
    {
        var day = new DateOnly(2036,9,12);
        await using var f = await FloorAsync(day,"R91L",levels:2,plantPunch:true);
        Assert.Equal(HttpStatusCode.OK,(await Start(f.OpM,"MC-LINE",day,"A",f.M1)).Status);
        var old = Rej(f.M1,"MR","MC","MC",1,"CHATTERING",model:f.Model,die:f.Die1) with {CastingDate=day};
        var id = await Punch(f.OpM,"MC-LINE",day,"A","Rejection",old);
        var (app,login)=await SameFloorAsync(f,new Dictionary<string,string?>{["Register:StageTraceability"]="true"});
        await using var api = app;
        using var op=await login("OpM");
        var fix = await Read(await op.PostAsJsonAsync($"/api/register/submissions/{id}/versions",
            new CorrectRequest(1,old with {Remarks="corrected"}, "review")));
        Assert.True(fix.Status==HttpStatusCode.OK,fix.ToString());
        Assert.Equal(HttpStatusCode.BadRequest,(await Submit(op,"MC-LINE",day,"A","Rejection",old)).Status);
    }
}
