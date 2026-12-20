using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR115Tests
{
    [Fact]
    public void Calendar_start_holidays_cell_cutover_and_expiry_are_independent()
    {
        var day=new DateOnly(2036,9,26);
        var start=day.ToDateTime(new TimeOnly(1,30),DateTimeKind.Utc); // 07:00 IST
        var o=new RegisterOptions(null,true,ConfirmedRules:true,AllowPreviousAllocation:true,
            AllocationStart:new(7,0),CarryMissingCells:true,AllocationHolidays:[day.AddDays(-1)]);
        var flow=new MakerFlow([], [new(day.AddDays(-2),"A",1,1,1),new(day.AddDays(-2),"B",2,1,1),new(day,"A",3,1,1)]);
        Assert.Empty(flow.Carried(o,day,start.AddTicks(-1)));
        Assert.Equal("B",Assert.Single(flow.Carried(o,day,start)).Cell);
        Assert.Empty(flow.Carried(o with {CarryMissingCells=false},day,start));
        Assert.Empty(flow.Carried(o with {AllocationHolidays=[]},day,start));
        Assert.Empty(flow.Carried(o with {Synthetic=false},day,start));
        Assert.Equal(3,Assert.Single(flow.Effective(o,day,start.AddHours(3)),x=>x.Day==day).MachineId);
    }

    [Fact]
    public void Journal_preserves_offline_history_after_restart_and_rejects_competing_writes()
    {
        var dir=Directory.CreateTempSubdirectory();
        var path=Path.Combine(dir.FullName,"history.json");
        var day=new DateOnly(2036,9,26);
        var at=day.ToDateTime(new TimeOnly(3,0),DateTimeKind.Utc);
        DailyCell[] rows=[new(day,"A",1,1,1)];
        try
        {
            using (var b=new AllocationJournal(path,rows,at))
            {
                Assert.Throws<IOException>(()=>new AllocationJournal(path,rows,at));
                Assert.Null(b.At(at.AddTicks(-1)));
                Assert.NotNull(b.Publish(0,at.AddMinutes(1),1,day,"update",null,[rows[0] with {MachineId=2}]));
                Assert.Null(b.Publish(0,at.AddMinutes(2),1,day,"stale",null,rows));
                Assert.NotNull(b.Publish(1,at.AddMinutes(2),2,day,"restore",0,rows));
            }
            using var replay=new AllocationJournal(path,rows,at);
            var flow=new MakerFlow([],rows);
            var o=new RegisterOptions(null,true,Allocations:replay);
            Assert.Equal(2,Assert.Single(flow.Effective(o,day,at.AddMinutes(1))).MachineId);
            Assert.Equal(1,Assert.Single(flow.Effective(o,day,at.AddMinutes(2))).MachineId);
            Assert.Equal(2,replay.Current.Actor);
        }
        finally { dir.Delete(true); }
    }
}
