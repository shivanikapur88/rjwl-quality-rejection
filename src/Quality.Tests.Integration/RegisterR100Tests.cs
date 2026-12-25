using System.Net;
using System.Net.Http.Json;
using Quality.Core.Register;
using Xunit;
namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    private static Dictionary<string,string?> Trial100() => new()
    {
        ["Register:ConfirmedRules"]="true", ["Register:CastingCells"]="SYN-1,SYN-2",
        ["Register:MonthEndLockDays"]="0", ["Register:MonthEndHodDays"]="2",
        ["Register:HistoricalFixture"]="false",
        // R125: the confirmed rules refuse to start with a safeguard switched off, as the older fixtures have it
        ["Register:CastingDateAtMachining"]="true"
    };

    [Fact]
    public async Task R100_final_shift_offline_is_verified_then_approved_once()
    {
        var day = new DateOnly(2036,9,30);
        await using var f = await FloorAsync(day,"R100L",2,true,Trial100());
        f.Clock.Now = DateTimeOffset.Parse("2036-09-30T21:00:00Z");
        var shift = await Start(f.OpM,"MC-LINE",day,"C",f.M1);
        var id = shift.Body.GetProperty("id").GetGuid();
        var saved = f.Clock.Now.AddMinutes(1);
        var p = Rej(f.M1,"MR","MC","MC",1,"CHATTERING",model:f.Model,die:f.Die1) with {
            CastingDate=day,CastingShift="C",DetectedLocal="2036-10-01T02:31",DetectionShift="C",
            DetectionSource="tablet",DeviceCapturedAt=ProductionRules.UtcStamp(saved.UtcDateTime) };
        f.Clock.Now = DateTimeOffset.Parse("2036-10-01T01:00:00Z");
        var key = Guid.NewGuid();
        Task<Res> Send(DateTimeOffset? at) => Submit(f.OpM,"MC-LINE",day,"C","Rejection",p,key,stint:id,queuedAt:at);
        Assert.Equal("month_closed",(await Send(null)).Code);
        var sent = await Send(saved);
        Assert.True(sent.Status==HttpStatusCode.Created,sent.ToString());
        Assert.Equal(HttpStatusCode.OK,(await Send(saved)).Status);
        Assert.Equal(HttpStatusCode.OK,(await Decide(f.SupA,key,1,Decisions.Verify)).Status);
        Assert.Equal(HttpStatusCode.Forbidden,(await Decide(f.SupB,key,1,Decisions.Approve)).Status);
        Assert.Equal(HttpStatusCode.OK,(await Decide(f.Pqm,key,1,Decisions.Approve)).Status);
        f.Clock.Now=f.Clock.Now.AddDays(1);
        Assert.Equal("month_closed",(await Submit(f.OpM,"MC-LINE",day,"C","Rejection",p,stint:id,queuedAt:saved)).Code);
    }

    [Fact]
    public async Task R100_gross_and_cell_are_checked_at_submission()
    {
        var day=new DateOnly(2036,9,15);
        await using var f=await FloorAsync(day,"R100P",2,true,Trial100());
        await Start(f.OpM,"MC-LINE",day,"A",f.M1);
        await Start(f.OpG,"GDC-CAST",day,"A",f.G1);
        var mc=Prod(f.M1,200,f.Model);
        var cast=Prod(f.G1,100,f.Model,f.Die1);
        Assert.Equal("production_stage",(await Submit(f.OpG,"GDC-CAST",day,"A","Production",cast)).Code);
        Assert.Equal("production_stage",(await Submit(f.OpM,"MC-LINE",day,"A","Production",mc)).Code);
        await Punch(f.OpM,"MC-LINE",day,"A","Production",mc with { GrossMachining=true });
        await Punch(f.OpG,"GDC-CAST",day,"A","Production",cast with { CastingCell="SYN-1" });
    }
    [Fact]
    public async Task R100_confirmed_hold_uses_confirmation_time_and_counts_even_without_output()
    {
        var d=new DateOnly(2036,9,14);
        await using var f=await FloorAsync(d,"R100H",2,true,Trial100());
        f.Clock.Now=DateTimeOffset.Parse("2036-09-14T03:40:00Z");
        await Start(f.OpM,"MC-LINE",d,"A",f.M1);
        const string path="/api/register/issues";
        var tag=new {id=Guid.NewGuid(),station="MC-LINE",date=d,shift="A",issue=8,modelId=f.Model,@ref="SYN-H100"};
        var url=path+"/"+tag.id;
        Assert.Equal(HttpStatusCode.OK,(await f.OpM.PostAsJsonAsync(path,tag)).StatusCode);
        f.Clock.Now=DateTimeOffset.Parse("2036-09-14T06:00:00Z");
        Assert.Equal(HttpStatusCode.OK,(await f.SupA.PostAsJsonAsync(url+"/resolve",new {cavity="S1"})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await f.SupA.PostAsJsonAsync(url+"/finish",new {released=true})).StatusCode);
        var lookup=await Post(f.OpM,path+"/confirmation",new {station=tag.station,tag=tag.@ref});
        Assert.Equal(HttpStatusCode.OK,lookup.Status);
        var stamp=lookup.Body.GetProperty("resolved").GetString();
        Assert.Equal(ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime),stamp);
        f.Clock.Now=f.Clock.Now.AddMinutes(20);
        var p=Rej(f.M1,"MR","MC","MC",1,"CHATTERING",model:f.Model,die:f.Die1) with {
            CastingDate=d,CastingShift="A",DetectedLocal="2036-09-14T11:30",DetectionShift="A",
            DetectionSource="hold",DeviceCapturedAt=stamp,HoldTag=tag.@ref };
        Assert.False((await Submit(f.OpM,tag.station,d,"A","Rejection",p with { DeviceCapturedAt="2036-09-14T06:00:01.000Z"})).Status==HttpStatusCode.Created);
        var id=await Punch(f.OpM,tag.station,d,"A","Rejection",p);
        async Task Sign(Guid key) {
            Assert.Equal(HttpStatusCode.OK,(await Decide(f.SupA,key,1,Decisions.Verify)).Status);
            Assert.Equal(HttpStatusCode.OK,(await Decide(f.Pqm,key,1,Decisions.Approve)).Status);
        }
        await Sign(id);
        Assert.Equal(HttpStatusCode.OK,(await f.SupA.PostAsJsonAsync(url+"/finish",new{bookingId=id,effectiveId=id,effectiveVersion=1})).StatusCode);
        async Task<System.Text.Json.JsonElement> Rate(DateOnly to) =>
            Rates((await Get(f.Mgmt,$"/api/register/reports/period?from={d:yyyy-MM-dd}&to={to:yyyy-MM-dd}")).Body)["MR"];
        var daily=await Rate(d);
        // other tests add machines to this shop, so the number is the register's own: the handover counts the same machines another way
        var gaps=(await Get(f.Mgmt,$"/api/register/shifts/handover?shopId={f.Cnc}&productionDate={d:yyyy-MM-dd}&shiftCode=A")).Body.GetProperty("missingCounts").GetInt32(); Assert.True(gaps>1);
        Assert.Contains((await Get(f.Mgmt,$"/api/register/reports/period?from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}")).Body.GetProperty("excluded").EnumerateArray().Select(x => x.GetString()!), x => x.Contains($" CNC: {gaps} missing counts. "));
        Assert.Equal(1,daily.GetProperty("rejects").GetInt32());
        Assert.False(daily.TryGetProperty("rate",out var pct) && pct.ValueKind==System.Text.Json.JsonValueKind.Number);
        f.Clock.Now=f.Clock.Now.AddDays(1);
        await Start(f.OpM,tag.station,d.AddDays(1),"A",f.M1);
        await Sign(await Punch(f.OpM,tag.station,d.AddDays(1),"A","Production",Prod(f.M1,50,f.Model) with {GrossMachining=true}));
        Assert.Equal(2m,(await Rate(d.AddDays(1))).GetProperty("rate").GetDecimal());
    }
}
