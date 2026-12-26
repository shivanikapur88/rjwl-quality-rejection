using System.Net;
using System.Net.Http.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Fact]
    public async Task R107_historical_remarks_do_not_erase_a_later_machine()
    {
        var d = new DateOnly(2036,9,17);
        await using var fl = await FloorAsync(d,"R107A",levels:2,plantPunch:true,
            extra:new Dictionary<string,string?> { ["Register:StageTraceability"]="false" });
        const string station="PO-INSP";
        const string map="/api/register/admin/stations/PO-INSP/machines";
        const string kind=RegisterKinds.Rejection;
        Assert.Equal(HttpStatusCode.NoContent,(await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{fl.OpGId}/stations",new[]{station})).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await Start(fl.OpG,station,d,"A")).Status);
        var payload = new RegisterPayload { Category=RejectCategory.Casting,DetectionStage="PO",SourceStage="GDC",
            Quantity=1,Defect="Post-op fault 1",ModelId=fl.Model,DieId=fl.Die1 };
        var id=await Punch(fl.OpG,station,d,"A",kind,payload);
        Assert.Equal(HttpStatusCode.OK,(await DecideWhy(fl.Pqm,id,1,Decisions.Return,ReturnReasons.WrongQuantity)).Status);
        Assert.Equal(HttpStatusCode.NoContent,(await fl.Admin.PutAsJsonAsync(map,new[]{fl.G1})).StatusCode);
        try
        {
            var (app,As)=await SameFloorAsync(fl,new Dictionary<string,string?> { ["Register:StageTraceability"]="true" });
            await using var api=app;
            var maker=await As("OpG");
            var author=await As("Pqm");
            var other=await F.CreateUserAsync("PlantQualityManager","GDC","CNC");
            using var signer=ClientFor(app,await F.LoginAsync(other.Username,other.Password));
            var correction=await Read(await maker.PostAsJsonAsync($"/api/register/submissions/{id}/versions",
                new CorrectRequest(1,payload with { Remarks="SYN note" },"SYN correction")));
            Assert.True(correction.Status==HttpStatusCode.OK,correction.ToString());
            Assert.Equal(HttpStatusCode.OK,(await Decide(await As("SupA"),id,2,Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK,(await Decide(author,id,2,Decisions.Approve)).Status);
            Task<Res> Amend(RegisterPayload p)=>Submit(author,station,d,"A",kind,p,amends:id,reason:"SYN review");
            var note=await Amend(payload with {Remarks="SYN old note"});
            Assert.True(note.Status==HttpStatusCode.Created,note.ToString());
            var assigned=await Amend(payload with {MachineId=fl.G1});
            Assert.True(assigned.Status==HttpStatusCode.Created,assigned.ToString());
            fl.Clock.Now=fl.Clock.Now.AddMinutes(1);
            Assert.Equal(HttpStatusCode.OK,(await Decide(signer,assigned.Id,1,Decisions.Approve)).Status);
            fl.Clock.Now=fl.Clock.Now.AddMinutes(1);
            var stale=await Decide(signer,note.Id,1,Decisions.Approve);
            Assert.Equal((HttpStatusCode.Conflict,"approval_newer_change"),(stale.Status,stale.Code));
        }
        finally
        {
            try { Assert.Equal(HttpStatusCode.NoContent,(await fl.Admin.PutAsJsonAsync(map,Array.Empty<int>())).StatusCode); }
            finally { await ForgetStationMapAsync(); }
        }
    }
}
