using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;
public sealed partial class RegisterTests
{
    [Fact]
    public async Task R133_selection_lifecycle()
    {
        await using var own = new SqlFixture();
        await own.InitializeAsync();
        await using var a = await AssistAsync("Q33", own);
        var signal = a.Mc(200);
        a.Rows(signal);
        var (_, proof, _) = await a.Preview(a.Op, a.F.M1);
        var reader = await a.As("SupA");
        var verified = a.Trace(signal, proof);
        await SqlFixture.Scalar<int>(own.MasterCs,"UPDATE qa.AuditLog SET Timestamp=DATEADD(day,-30,Timestamp) WHERE Action='MACHINE_CREATED'; SELECT 1");
        var hod = await a.As("Pqm");
        var production = Guid.NewGuid();
        var count = Prod(a.F.M1,200,a.F.Model) with { GrossMachining=true };
        Assert.Equal(HttpStatusCode.Created,(await Send(a,count,id:production,kind:"Production")).Status);
        await Approve(a,production);
        async Task<int> Posted()
        {
            var response=await Get(hod,$"/api/register/reports/period?from={a.Day:yyyy-MM-dd}&to={a.Day:yyyy-MM-dd}");
            Assert.Equal(HttpStatusCode.OK,response.Status);
            return Rates(response.Body)["MR"].GetProperty("rejects").GetInt32();
        }
        int expected=0;
        foreach (var method in new[] { "manual", "qr", "repeat", "selection", "qr-signed", "repeat-signed" })
        {
            SelectionTrace? note = method switch
            {
                "manual" => null,
                "qr" or "repeat" => new(method, a.F.M1, null, null, null, null, null, false, false),
                _ => verified with { Method = method.Split('-')[0] }
            };
            var p = a.Reject(note);
            foreach (bool returned in new[] {false,true})
            {
                var id = Guid.NewGuid();
                Assert.Equal(HttpStatusCode.Created,(await Send(a,p,id:id)).Status);
                if (returned)
                    Assert.Equal(HttpStatusCode.OK,(await DecideWhy(reader,id,1,Decisions.Return,ReturnReasons.WrongQuantity,"check")).Status);
                var fix = p with { DieId=a.F.Die2, SelectionTrace=null, Remarks="checked" };
                var url = $"/api/register/submissions/{id}/versions";
                var forged = fix with { SelectionTrace=verified with { Counter=777 } };
                Assert.Equal("machine_observation",(await Post(a.Op,url,new CorrectRequest(1,forged,"wrong"))).Code);
                var r=await Post(a.Op,url,new CorrectRequest(1,fix,"checked"));
                Assert.True(r.Status==HttpStatusCode.OK,r.ToString());
                Assert.DoesNotContain("selectionTrace",r.Body.GetProperty("changesFromPrevious").GetRawText());
                var versions=(await Stored(a,id)).GetProperty("versions");
                Assert.Equal(2,versions.GetArrayLength());
                Assert.DoesNotContain(proof!,versions.GetRawText());
                var latest=versions[1].GetProperty("payload").Deserialize<RegisterPayload>(RegisterPayload.Json)!;
                Assert.Equal(a.F.Die2,latest.DieId);
                Assert.Equal(note?.Source!=null,latest.SelectionTrace?.Changed??false);
            }
            var returnedId=Guid.NewGuid();
            Assert.Equal(HttpStatusCode.Created,(await Send(a,p,id:returnedId)).Status);
            Assert.Equal(HttpStatusCode.OK,(await DecideWhy(reader,returnedId,1,Decisions.Return,ReturnReasons.WrongQuantity,"date")).Status);
            async Task<Res> Rebook(SelectionTrace? second) => await Read(await a.Op.PostAsJsonAsync(
                $"/api/register/submissions/{returnedId}/rebook",new RebookRequest(Guid.NewGuid(),1,"MC-LINE",a.Day.AddDays(-1),
                a.Shift,p with {SelectionTrace=second,CastingDate=a.Day.AddDays(-3),Remarks="day"},"day")));
            Assert.Equal("machine_observation",(await Rebook(verified)).Code);
            var rebook=await Rebook(null);
            Assert.True(rebook.Status==HttpStatusCode.OK,rebook.ToString());
            Assert.Equal(expected,await Posted());
            foreach (bool reversal in new[]{false,true})
            {
                var id=Guid.NewGuid();
                Assert.Equal(HttpStatusCode.Created,(await Send(a,p,id:id)).Status);
                await Approve(a,id);
                expected++;
                Assert.Equal(expected,await Posted());
                var changeId=Guid.NewGuid();
                Task<Res> Change(RegisterPayload body) => Submit(reader,"MC-LINE",a.Day,a.Shift,"Rejection",body,changeId,amends:id,reversal:reversal,reason:"checked");
                Assert.Equal("machine_observation",(await Change(p with {SelectionTrace=verified with {Counter=555}})).Code);
                var body=reversal ? p with {SelectionTrace=note is null?null:note with {Proof=null}} :
                    p with {DieId=a.F.Die2, Remarks="checked",SelectionTrace=null};
                var result=await Change(body);
                Assert.True(result.Status==HttpStatusCode.Created,result.ToString());
                Assert.Equal(HttpStatusCode.OK,(await Change(body)).Status);
                var version=(await Stored(a,changeId)).GetProperty("versions")[0];
                Assert.Null(version.GetProperty("payload").Deserialize<RegisterPayload>(RegisterPayload.Json)!.SelectionTrace);
                Assert.Equal(expected,await Posted());
                Assert.Equal(HttpStatusCode.OK,(await Decide(hod,changeId,1,Decisions.Approve)).Status);
                if (reversal) expected--;
                Assert.Equal(expected,await Posted());
            }
        }
        var list=await Get(reader,$"/api/register/submissions?from={a.Day:yyyy-MM-dd}&to={a.Day:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK,list.Status);
        Assert.DoesNotContain(proof!,list.Body.GetRawText());
        Assert.Equal(0,await SqlFixture.Scalar<int>(own.MasterCs,
            "SELECT COUNT(*) FROM qa.RegisterVersions WHERE Payload LIKE @proof",("@proof","%"+proof+"%")));

        // Pre-R132 versions are immutable. Insert a historical fixture instead
        // of changing any stored payload, and exercise an older client's echo.
        var legacy=Guid.NewGuid();
        var original=a.Reject(verified);
        Assert.Equal(1,await SqlFixture.Scalar<int>(own.MasterCs,"""
            INSERT qa.RegisterSubmissions (SubmissionId,Kind,StationCode,ShopId,ProductionDate,ShiftCode,CreatedBy,CreatedAt,Status,CurrentVersion)
            SELECT @id,N'Rejection',StationCode,ShopId,ProductionDate,ShiftCode,CreatedBy,CreatedAt,N'Submitted',1
            FROM qa.RegisterSubmissions WHERE SubmissionId=@template;
            INSERT qa.RegisterVersions (SubmissionId,VersionNo,Payload,SubmittedBy,SubmittedAt)
            SELECT @id,1,@payload,CreatedBy,CreatedAt FROM qa.RegisterSubmissions WHERE SubmissionId=@template;
            SELECT @@ROWCOUNT;
            """,("@template",production),("@id",legacy),("@payload",JsonSerializer.Serialize(original,RegisterPayload.Json))));
        Assert.DoesNotContain(proof!,(await Stored(a,legacy)).GetRawText());
        await Approve(a,legacy);
        var reversed=await Submit(reader,"MC-LINE",a.Day,a.Shift,"Rejection",original,
            amends:legacy,reversal:true,reason:"legacy");
        Assert.True(reversed.Status==HttpStatusCode.Created,reversed.ToString());
        Assert.DoesNotContain(proof!,reversed.Body.GetRawText());
    }

    [Fact]
    public async Task R133_delayed_signed_reading_and_live_retry()
    {
        await using var own=new SqlFixture();
        await own.InitializeAsync();
        await using var a=await AssistAsync("D33",own);
        var signal=a.Mc(200);
        a.Rows(signal);
        var (_,proof,_)=await a.Preview(a.Op,a.F.M1);
        var trace=a.Trace(signal,proof);
        var count=Prod(a.F.M1,200,a.F.Model) with { GrossMachining=true, SelectionTrace=trace with {UsedCount=true} };
        var id=Guid.NewGuid();
        File.WriteAllText(a.File,"[");
        var retry=await Send(a,count,id:id,kind:"Production");
        Assert.Equal(HttpStatusCode.ServiceUnavailable,retry.Status);
        Assert.Equal("snapshot_unavailable",retry.Code);
        a.Rows(signal);
        Assert.Equal(HttpStatusCode.Created,(await Send(a,count,id:id,kind:"Production")).Status);
        await Approve(a,id);
        var reversalId=Guid.NewGuid();
        var reversal=await Submit(await a.As("SupA"),"MC-LINE",a.Day,a.Shift,"Production",
            count with {SelectionTrace=null},reversalId,amends:id,reversal:true,reason:"duplicate count");
        Assert.True(reversal.Status==HttpStatusCode.Created,reversal.ToString());
        Assert.Equal(HttpStatusCode.OK,(await Decide(await a.As("Pqm"),reversalId,1,Decisions.Approve)).Status);
        a.F.Clock.Now=a.T0.AddSeconds(280);
        var save=a.F.Clock.Now;
        var p=a.Reject(trace);
        foreach(int seconds in new[]{310,400,580,581,700,3600})
        {
            a.F.Clock.Now=a.T0.AddSeconds(seconds);
            if(seconds==581) File.Delete(a.File);
            if(seconds==700) File.WriteAllText(a.File,"[");
            if(seconds==3600) a.Rows(signal with {Run="RUN-2", Actual=1, At=a.F.Clock.Now});
            var r=await Send(a,p,save);
            Assert.True(r.Status==HttpStatusCode.Created,$"{seconds}: {r}");
        }
        var delayedCount=await Send(a,count,save,kind:"Production");
        Assert.True(delayedCount.Status==HttpStatusCode.Created, delayedCount.ToString());
        a.F.Clock.Now=a.T0.AddSeconds(330);
        var stale=a.Reject(trace);
        a.F.Clock.Now=a.T0.AddHours(1);
        Assert.Equal("machine_observation",(await Send(a,stale,a.T0.AddSeconds(330))).Code);
    }

    // Adapted from the independent two-shop fixture.
    [Fact] public async Task R133_05_the_list_of_unclosed_shifts_says_which_shop()
    {
        await using var own = new SqlFixture(); await own.InitializeAsync(); await SqlFixture.RunScripts(own.MasterCs, "21_shifts_s1_s2_TEMPLATE"); var t = new RegisterTests(own);
        var D = new DateOnly(2036, 9, 8); await using var f = await t.FloorAsync(D, "Q05", 2, true, Trial100());
        Assert.Equal(HttpStatusCode.OK, (await Start(f.OpG, "GDC-CAST", D, "S1", f.G1)).Status); Assert.Equal(HttpStatusCode.OK, (await Start(f.OpM, "MC-LINE", D, "S1", f.M1)).Status);
        foreach (var (c, st, m) in new[] { (f.OpG, "GDC-CAST", f.G1), (f.OpM, "MC-LINE", f.M1) })
            await Punch(c, st, D, "S1", RegisterKinds.Rejection, Rej(m, "Casting", st == "GDC-CAST" ? Stages.Gdc : "MC", st == "GDC-CAST" ? Stages.Gdc : "MC", 1, "Bore B/H", model: f.Model, die: f.Die1) with { Category = st == "GDC-CAST" ? "Casting" : RejectCategory.MR, Defect = st == "GDC-CAST" ? "Bore B/H" : "CHATTERING", CastingDate = D, CastingShift = "S1", DetectedLocal = f.Clock.Now.ToOffset(TimeSpan.FromMinutes(330)).ToString("yyyy-MM-dd'T'HH:mm"), DetectionShift = "S1", DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime) });
        var r = (await Get(f.Mgmt, "/api/register/reports/management?month=2036-09&shift=S1%2BS2")).Body;
        var x = r.GetProperty("tables").EnumerateArray().Single(q => q.GetProperty("name").GetString() == "Open review").GetProperty("breakdown").EnumerateArray();
        var u = x.Single(q => q.GetProperty("name").GetString() == "Unclosed shifts with entries").GetProperty("rows"); var ex = x.Single(q => q.GetProperty("name").GetString() == "Exception summary").GetProperty("rows");
        var rows = u.EnumerateArray().Select(q => q.GetRawText()).ToArray(); Assert.Equal(2, rows.Length); Assert.True(rows.Distinct().Count() == rows.Length, string.Join(" / ", rows) + " ; " + ex.GetRawText());
    }
    [Fact]
    public async Task R133_unsourced_count_and_month_end_return()
    {
        await using var own = new SqlFixture();
        await own.InitializeAsync();
        await using var a = await AssistAsync("H33", own);
        var note = new SelectionTrace("repeat",a.F.M1,null,null,null,null,null,false,false);
        var count = Prod(a.F.M1,200,a.F.Model) with { GrossMachining=true, SelectionTrace=note };
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Created,(await Send(a,count,id:id,kind:"Production")).Status);
        var corrected=await Post(a.Op,$"/api/register/submissions/{id}/versions",
            new CorrectRequest(1,count with {Produced=199, SelectionTrace=null},"recount"));
        Assert.True(corrected.Status==HttpStatusCode.OK, corrected.ToString());
        var back=Guid.NewGuid();
        var p=a.Reject(note);
        Assert.Equal(HttpStatusCode.Created,(await Send(a,p,id:back)).Status);
        Assert.Equal(HttpStatusCode.OK,(await DecideWhy(await a.As("SupA"),back,1,Decisions.Return,ReturnReasons.WrongQuantity,"check")).Status);
        a.F.Clock.Now=new DateTimeOffset(2036,10,1,6,0,0,TimeSpan.Zero);
        var fixedByHod=await Post(await a.As("Pqm"),$"/api/register/submissions/{back}/versions",
            new CorrectRequest(1,p with {DieId=a.F.Die2, SelectionTrace=null},"confirmed cavity"));
        Assert.True(fixedByHod.Status==HttpStatusCode.OK,fixedByHod.ToString());
        Assert.Equal(2,(await Stored(a,back)).GetProperty("versions").GetArrayLength());
    }

    [Fact]
    public async Task R133_current_run_and_false_claims()
    {
        await using var own=new SqlFixture();
        await own.InitializeAsync();
        await using var a=await AssistAsync("C33",own);
        var s=a.Mc(200);
        a.Rows(s);
        var (_,proof,_)=await a.Preview(a.Op,a.F.M1);
        var good=a.Trace(s,proof,used:true);
        var now=a.F.Clock.Now=a.T0.AddSeconds(50);
        var p=Prod(a.F.M1,200,a.F.Model) with { GrossMachining=true, SelectionTrace=good };
        a.Rows(s with { Actual=12, Run="RUN-2", At=now.AddSeconds(-2) });
        foreach(var saved in new DateTimeOffset?[]{null,now,now.AddSeconds(-40),now.AddMinutes(3),now.AddMinutes(-10)})
            Assert.Equal("machine_observation",(await Send(a,p,saved,kind:"Production")).Code);
        a.Rows(s);
        foreach(var note in new[]{good with {Proof=null},good with {Counter=201,UsedCount=false},
            good with {Observed=s.At.AddSeconds(1)},good with {Source="LTM"},good with {SuggestedModel=999},
            good with {Proof=proof![..20]+(proof[20]=='A'?'B':'A')+proof[21..]},good with {UsedCount=false}})
        {
            var attempt=p with {SelectionTrace=note};
            if (!note.UsedCount && note.Counter==200) attempt=attempt with {ModelId=a.F.Model+1};
            var r=await Send(a,attempt,kind:"Production");
            Assert.Contains(r.Code,new[]{"invalid_entry","machine_observation"});
        }
        Assert.Equal(0,await SqlFixture.Scalar<int>(own.MasterCs,"SELECT COUNT(*) FROM qa.RegisterSubmissions"));
    }
}
