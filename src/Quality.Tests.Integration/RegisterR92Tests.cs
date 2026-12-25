using System.Net;
using System.Net.Http.Json;
using Quality.Core.Register;
using Xunit;
namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task R92_detection_is_required_and_immutable_in_both_profiles(bool trace)
    {
        var day = new DateOnly(2036, 9, 11);
        await using var f = await FloorAsync(day, trace ? "R92T" : "R92L", levels:2, plantPunch:true,
            extra:new Dictionary<string,string?> { ["Register:StageTraceability"]=trace.ToString(), ["Register:HistoricalFixture"]="false" });
        Assert.Equal(HttpStatusCode.OK,(await Start(f.OpM,"MC-LINE",day,"A",f.M1)).Status);
        var p=Rej(f.M1,"MR","MC","MC",1,"CHATTERING",model:f.Model,die:f.Die1)
            with { CastingDate=day.AddDays(-1), CastingShift=trace ? "A" : null };
        async Task<Res> Send(RegisterPayload payload) => await Submit(f.OpM,"MC-LINE",day,"A","Rejection",payload);
        Assert.Equal(HttpStatusCode.BadRequest,(await Send(p)).Status);
        p=p with { DetectedLocal="2036-09-11T06:15" };
        Assert.Equal("detection_capture",(await Send(p)).Code);
        p=p with { DetectionSource="tablet", DetectionShift="A", DeviceCapturedAt="2036-09-11T00:45:10.120Z" };
        Assert.Equal("detection_capture",(await Send(p with { DetectedLocal="2036-09-11T06:16" })).Code);
        Assert.Equal("detection_capture",(await Send(p)).Code); // 15 minutes stale on a direct send
        var id = Guid.NewGuid();
        var queued = new SubmitRequest(id,"Rejection","MC-LINE",day,"A",p,App:RegisterApp.Current,Queued:true);
        async Task<HttpStatusCode> Retry() => (await f.OpM.PostAsJsonAsync("/api/register/submissions",queued)).StatusCode;
        Assert.Equal(HttpStatusCode.Created,await Retry());
        Assert.Equal(HttpStatusCode.OK,await Retry());
        Assert.Equal(HttpStatusCode.OK,(await DecideWhy(f.SupA,id,1,Decisions.Return,ReturnReasons.WrongDateShift,"Check")).Status);
        var moved=p with { DeviceCapturedAt="2036-09-11T00:45:11.120Z" };
        Assert.Equal("detection_locked",(await Rebook(f.OpM,id,1,"MC-LINE",day.AddDays(-1),"A",moved)).Code);
        var original = Guid.NewGuid();
        var next = Guid.NewGuid();
        var another = queued with { SubmissionId=original };
        Assert.Equal(HttpStatusCode.Created,(await f.OpM.PostAsJsonAsync("/api/register/submissions",another)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await DecideWhy(f.SupA,original,1,Decisions.Return,ReturnReasons.WrongDateShift,"Check")).Status);
        f.Clock.Now = f.Clock.Now.AddHours(8);   // R128: shift B has begun
        var rebook = await Rebook(f.OpM,original,1,"MC-LINE",day,"B",p,next);
        Assert.True(rebook.Status == HttpStatusCode.Created || rebook.Status == HttpStatusCode.OK, rebook.ToString());
        Assert.Equal(HttpStatusCode.OK,(await Read(await f.OpM.PostAsJsonAsync($"/api/register/submissions/{next}/versions",
            new CorrectRequest(1,p with { Remarks="corrected after shift move" },"review")))).Status);
        async Task<Res> CorrectTime(RegisterPayload x) => await Read(await f.OpM.PostAsJsonAsync($"/api/register/submissions/{id}/versions",new CorrectRequest(1,x,"review")));
        Assert.Equal("detection_locked",(await CorrectTime(moved)).Code);
        Assert.Equal(HttpStatusCode.OK,(await CorrectTime(p with { Remarks="checked" })).Status);
        Assert.Equal(HttpStatusCode.OK,(await Decide(f.SupA,id,2,Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.OK,(await Decide(f.Pqm,id,2,Decisions.Approve)).Status);
        Assert.Equal("detection_locked",(await Submit(f.Pqm,"MC-LINE",day,"A","Rejection",moved,amends:id,reason:"check")).Code);
    }
}
