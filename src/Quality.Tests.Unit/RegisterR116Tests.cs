using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR116Tests
{
    [Fact]
    public void Historical_snapshots_migrate_without_losing_days_or_enabling_empty_restores()
    {
        var dir=Directory.CreateTempSubdirectory();
        var path=Path.Combine(dir.FullName,"test.json");
        var day=new DateOnly(2036,10,1);
        var second=day.AddDays(1);
        var t=DateTime.UnixEpoch;
        var a=new DailyCell(day,"A",1,1,1);
        var b=a with {Day=second};
        AllocationRevision[] legacy=[new(0,t,0,default,"Start",null,[]),
            new(1,t.AddMinutes(1),7,day,"first",null,[a]),
            new(2,t.AddMinutes(2),7,second,"second",null,[a,b])];
        try
        {
            File.WriteAllBytes(path,JsonSerializer.SerializeToUtf8Bytes(legacy));
            using (var book=new AllocationJournal(path,[],t))
            {
                Assert.Single(book.Current.Rows);
                Assert.Equal([a],book.RowsAt(t.AddMinutes(1)));
                Assert.Equal([a,b],book.RowsAt(t.AddMinutes(2)));
                Assert.Null(book.Publish(2,t.AddMinutes(3),7,day,"empty",0,[]));
                var options=new RegisterOptions(null,false,Allocations:book,AllocationPublishers:[7],AllocationShopId:8);
                Assert.False(options.CanPublish(7,8));
                options=options with {EnableAllocationPublishing=true};
                Assert.False(options.CanPublish(7,9));
                Assert.False(options.CanPublish(6,8));
                Assert.True(options.CanPublish(7,8));
            }
            Assert.True(File.Exists(path+".r115"));
            var extra=Path.Combine(path+".days","0000000003.json");
            File.Copy(Path.Combine(path+".days","0000000002.json"),extra);
            Assert.Contains("exceeds head",Assert.Throws<InvalidDataException>(()=>new AllocationJournal(path,[],t)).Message);
            Assert.True(File.Exists(extra));
            File.Delete(extra);
            using (var resumed=new AllocationJournal(path,[],t))
            {
                Assert.Equal(2,resumed.Current.Version);
                Assert.NotNull(resumed.Publish(2,t.AddMinutes(3),7,day,"change",null,[a with {MachineId=2}]));
                Assert.Equal(b,AllocationJournal.ForDay(resumed.History,second).Single());
            }
            File.Delete(Path.Combine(path+".days","0000000002.json"));
            Assert.Contains("Missing allocation revision 2",Assert.Throws<InvalidDataException>(()=>new AllocationJournal(path,[],t)).Message);
        }
        finally {dir.Delete(true);}
    }
}
