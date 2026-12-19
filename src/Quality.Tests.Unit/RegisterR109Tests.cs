using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR109Tests
{
    [System.Runtime.InteropServices.DllImport("libc",EntryPoint="link")]
    private static extern int Link(string original, string alias);
    private static readonly DateTime Start = DateTime.UnixEpoch;
    static Submission Book(int minute, int quantity, bool production=false, Guid? parent=null, int machine=1, int model=1)
    {
        var p = new RegisterPayload { MachineId=machine,ModelId=model,
            Produced=production?quantity:null, GrossMachining=production, DetectionStage=production?null:"MC",
            Category=production?null:"MR",Quantity=production?null:quantity };
        return new() { SubmissionId=Guid.NewGuid(),ProductionDate=new(2036,9,1),ShiftCode="S1",
            Kind=production?"Production":"Rejection",ApprovedAt=Start.AddMinutes(minute),
            Status=SubmissionStatus.Approved,ApprovedBy=9,ApprovedVersion=1,
            Versions=[new(1,p,1,Start,null)],AmendsSubmissionId=parent };
    }
    static ManagementReport Report(params Submission[] all) => ManagementReport.Build("2036-09","S1",true,Start,
        Start.AddDays(1),PostedView.Resolve(all),PostedView.Resolve(all,Start),[],new Dictionary<int,string>(),
        _=>"SYN",all,confirmedRules:true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Excess_survives_a_conflicting_machine_only_zero(bool first)
    {
        var original = Book(1,0,true);
        var version = original.Versions.Single();
        var idle = original with { Versions = [version with { Payload = version.Payload with { ModelId=null } }] };
        Submission[] entries = [idle,Book(2,2,true),Book(3,1),Book(4,1),Book(5,1)];
        var report = Report(first ? entries : entries.Reverse().ToArray());
        const string expected = "Conflicting counts · Check deductions";
        var total = report.Tables.Single(t=>t.Name=="Shift comparison").Rows[0];
        Assert.Equal(150m,total[4]);
        Assert.Equal(expected,total[^1]);
        var checks = report.Tables.Single(t=>t.Name=="Daily reconciliation").Breakdown.Single(b=>b.Name=="Production checks");
        Assert.Equal(expected,Assert.Single(checks.Rows)[^1]);
    }

    [Fact]
    public void Late_originals_and_amendments_reconcile()
    {
        var first=Book(0,1);
        var change=Book(1,2,parent:first.SubmissionId);
        var all=Report(Book(0,200,true),first,change,Book(2,3),Book(3,100,true));
        var parts=all.Tables.Single(t=>t.Name=="Plant Head review").Breakdown;
        Assert.Equal(1.67m,parts[0].Rows[0][3]);
        Assert.Equal(3,parts[1].Rows.Count);
        Assert.Equal(4L,parts[2].Rows.Where(r=>Equals(r[1],"MR")).Sum(r=>(long)r[4]!));
        Assert.Equal(100L,parts[2].Rows.Single(r=>Equals(r[1],"Punched"))[4]);
        Assert.All(parts[^1].Rows,r=>Assert.Equal("Matched",r[^1]));
        var reverse=Book(2,0,parent:change.SubmissionId) with {IsReversal=true};
        var updated=Report(first,change,reverse).Tables.Single(t=>t.Name=="Plant Head review").Breakdown;
        Assert.Equal(-1L,updated[^1].Rows.Single(r=>Equals(r[0],"MR"))[2]);
    }

    [Fact]
    public void Multiple_issues_and_both_models_are_visible()
    {
        var report=Report(Book(0,0,true),Book(1,80,true,model:2),Book(3,1,machine:3));
        var total=report.Tables.Single(t=>t.Name=="Shift comparison").Rows[0][^1]!.ToString()!;
        Assert.Contains("Missing production",total);
        Assert.Contains("Conflicting counts",total);
        var gaps=report.Tables.Single(t=>t.Name=="Daily reconciliation").Breakdown.Single(b=>b.Name=="Production checks");
        Assert.Equal(2,gaps.Rows.Count(r=>Equals("Conflicting counts",r[^1])));
    }

    [Fact]
    public void Directory_is_unavailable_and_independent_copies_use_file_identity()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            Assert.Null(MakerFlow.LoadReference(dir.FullName));
            var path=Path.Combine(dir.FullName,"active.json");
            File.WriteAllText(path,"{\"operations\":[],\"assignments\":[]}");
            var flow=MakerFlow.Load(path)!;
            var link=Path.Combine(dir.FullName,"linked.json");
            if (OperatingSystem.IsLinux()) Assert.Equal(0,Link(path,link));
            if (OperatingSystem.IsLinux())
                Assert.True(flow.SameSource(MakerFlow.Load(link)));
            var other=Path.Combine(dir.FullName,"ACTIVE.json");
            if (!File.Exists(other))
            {
                File.Copy(path,other);
                Assert.False(flow.SameSource(MakerFlow.Load(other)));
            }
        }
        finally { dir.Delete(true); }
    }
}
