using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    [Fact]
    public async Task R89_trace_fields_and_section_incharge()
    {
        var day = new DateOnly(2036,8,12);
        await using var fl = await FloorAsync(day,"R89HL",levels:2,plantPunch:true,
            extra: new Dictionary<string,string?> { ["Register:StageTraceability"] = "true" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", day, "A", fl.M1)).Status);
        var p = Rej(fl.M1,RejectCategory.MR,"MC","MC",1,"CHATTERING",model:fl.Model,die:fl.Die1)
            with { DetectedLocal = "2036-08-12T06:15", CastingShift = "A", CastingDate = day.AddDays(-1) };
        foreach (var bad in new[] { p with { DetectedLocal = null }, p with { DetectedLocal = "2036-08-12T18:15" },
            p with { DieId = null, CavityUnreadable = true }, p with { CastingShift = null }, p with { CastingDate = null } })
            Assert.Equal(HttpStatusCode.BadRequest, (await Submit(fl.OpM,"MC-LINE",day,"A",RegisterKinds.Rejection,bad)).Status);
        await Punch(fl.OpM,"MC-LINE",day,"A",RegisterKinds.Rejection,p);
        const string path = "/api/register/issues";
        var hold = new { id = Guid.NewGuid(), station = "MC-LINE", date = day, shift = "A", issue = 8,
            modelId = fl.Model, @ref = "SYN-R89HL" };
        Assert.Equal(HttpStatusCode.OK,(await fl.OpM.PostAsJsonAsync(path,hold)).StatusCode);
        var url = path + "/" + hold.id + "/resolve";
        Assert.Equal(HttpStatusCode.Forbidden,(await fl.Pqm.PostAsJsonAsync(url,new { cavity = "S1" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await fl.SupA.PostAsJsonAsync(url,new { cavity = "S1" })).StatusCode);
    }

    [Fact]
    public async Task R89_post_operations_production_is_not_casting_output()
    {
        var day = new DateOnly(2036,8,14);
        await using var fl = await FloorAsync(day,"R89PO",levels:2,plantPunch:true,
            extra: new Dictionary<string,string?> { ["Register:StageTraceability"] = "true" });
        const string path = "/api/register/admin/stations/PO-INSP/machines";
        Assert.Equal(HttpStatusCode.NoContent,(await fl.Admin.PutAsJsonAsync($"/api/register/admin/users/{fl.OpGId}/stations",new[]{"PO-INSP"})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await fl.Admin.PutAsJsonAsync(path,new[]{fl.G1})).StatusCode);
        try
        {
            Assert.Equal(HttpStatusCode.OK,(await Start(fl.OpG,"PO-INSP",day,"A")).Status);
            var count = new RegisterPayload { ModelId = fl.Model, Produced = 20, MachineId = fl.G1, ProductionStage = "PO" };
            foreach (var bad in new[] { count with { DieId = fl.Die1 }, count with { ProductionStage = null }, count with { ModelId = null } })
                Assert.Equal(HttpStatusCode.BadRequest,(await Submit(fl.OpG,"PO-INSP",day,"A","Production",bad)).Status);
            var id = await Punch(fl.OpG,"PO-INSP",day,"A","Production",count);
            Assert.Equal(HttpStatusCode.OK,(await Decide(fl.SupA,id,1,Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK,(await Decide(fl.Pqm,id,1,Decisions.Approve)).Status);
            using var scope = fl.App.Services.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IRegisterStore>();
            var all = await store.ListAsync(new RegisterQuery(null,day,day,"A",null,null,0));
            Assert.DoesNotContain(PostedView.Resolve(all),f=>f.SubmissionId==id);
            Assert.Contains(PostedView.ResolveStages(all),f=>f.SubmissionId==id && f.Payload.Produced==20);
        }
        finally
        {
            try { Assert.Equal(HttpStatusCode.NoContent,(await fl.Admin.PutAsJsonAsync(path,Array.Empty<int>())).StatusCode); }
            finally { await ForgetStationMapAsync(); }
        }
    }
}
