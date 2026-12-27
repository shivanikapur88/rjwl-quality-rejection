using Quality.Core.Register;
namespace Quality.Tests.Unit;
public class R132OpeningTests
{
    [Fact]
    public void R132_opening_rework_shows_the_operations_of_a_real_booking()
    {
        var id = Guid.NewGuid(); var at = new DateTime(2036,9,20,1,0,0,DateTimeKind.Utc); var final = new DateTime(2036,10,3,0,30,0,DateTimeKind.Utc);
        // the payload exactly as the tablet writes a rework booking: operations, never a quantity
        var p = new RegisterPayload { MachineId=1, BookingPoint="3A", ReworkStage="G3A", ReworkOperation="3A-SYN-Op", Operations=1, Defect="SYN-A", ModelId=1, DieId=1, CastingDate=new DateOnly(2036,9,19), CastingShift="S1" };
        var original = new Submission { SubmissionId=id, ShopId=1, StationCode="SYN", ProductionDate=new DateOnly(2036,9,20), ShiftCode="S1", Kind=RegisterKinds.Rework, CurrentVersion=1, ApprovedVersion=1, ApprovedAt=at, Status=SubmissionStatus.Approved,
            Versions=[new(1,p,1,at,null)], Decisions=[new(1,Decisions.Approve,3,at,null,null,null,Seq:1)] };
        var next=ManagementReport.Build("2036-10","S1+S2",true,final,final.AddDays(1),[],[],[new(1, "SYN-A", true, [new(1, 1, "1", true)])],new Dictionary<int,string>{{1,"SYN-M1"}},_=>null,[],confirmedRules:true,openingRework:[original],openingUtc:final);
        var row=Assert.Single(next.Tables.Concat(next.Tables.SelectMany(t => t.Breakdown)).Single(t => t.Name == "Opening rework for physical verification").Rows);
        Assert.Equal(1,row[3]);
    }
}
