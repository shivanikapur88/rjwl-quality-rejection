using Quality.Core.Register;

namespace Quality.Tests.Unit;

public class RegisterR88Tests
{
    [Theory]
    [InlineData("old", 0, 1, 0, 0, 0, 1)]
    [InlineData("new", 1, 0, 1, 0, 0, 0)]
    [InlineData("missing", 0, 0, 0, 0, 1, 0)]
    [InlineData("reversed", 0, 1, 0, 0, 0, 0)]
    public void Results_follow_the_approved_revision(string scenario, int pass, int fail,
        int currentPass, int currentFail, int awaiting, int reconciliation)
    {
        var at = new DateTime(2031,6,10,12,0,0,DateTimeKind.Utc);
        var day = DateOnly.FromDateTime(at);
        var payload = new RegisterPayload { Operations=1, ReworkOperation="WELD" };
        var root = new Submission
        {
            SubmissionId=Guid.NewGuid(), ShopId=7, ProductionDate=day, ShiftCode="S1",
            Kind=RegisterKinds.Rework, Status=SubmissionStatus.Approved, ApprovedAt=at,
            ApprovedVersion=1, Versions=[new(1,payload,1,at,null)]
        };
        var change = root with
        {
            SubmissionId=Guid.NewGuid(), AmendsSubmissionId=root.SubmissionId,
            ApprovedAt=at.AddHours(2), IsReversal=scenario=="reversed",
            Decisions=[new(1,Decisions.Approve,2,at.AddHours(2),null,null,null,Seq:2)]
        };
        var after = scenario=="new";
        var result = new SubmissionDecision(1,after?Decisions.ReworkPass:Decisions.ReworkFail,
            2,at.AddHours(after?3:1),null,null,null,Seq:after?3:1,
            EffectiveId:after?change.SubmissionId:root.SubmissionId,EffectiveVersion:1);
        List<Submission> records = [root with { Decisions=scenario=="missing"?[]:[result] }, change];
        var report = ManagementReport.Build("2031-06","S1",true,at,at.AddHours(4),
            PostedView.Resolve(records),[],[],new Dictionary<int,string>(),_=>null,records);
        var history = report.Tables.Single(t=>t.Name=="Recorded rework decisions");
        var row = Assert.Single(history.Rows);
        Assert.Equal(pass,row[1]);
        Assert.Equal(fail,row[2]);
        Assert.Equal(currentPass,row[4]);
        Assert.Equal(currentFail,row[5]);
        var checks = Assert.Single(history.Breakdown.Single(t=>t.Name=="Rework checks").Rows);
        Assert.Equal(awaiting,checks[1]);
        Assert.Equal(reconciliation,checks[2]);
    }
}
