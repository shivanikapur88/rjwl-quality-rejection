using System.IO.Compression;
using System.Xml.Linq;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR122Tests
{
    [Fact]
    public void Unexpected_head_cannot_be_overwritten()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var path=Path.Combine(dir.FullName,"alloc.json");
            using var journal=new AllocationJournal(path,[],DateTime.UnixEpoch);
            File.WriteAllText(path,"{}");
            var day=new DateOnly(2036,9,1);
            Assert.Throws<InvalidDataException>(()=>journal.Publish(0,DateTime.UnixEpoch.AddDays(1),1,day,"test",null,[new(day,"SYN",1,2,3)]));
            Assert.Equal("{}",File.ReadAllText(path));
            Assert.Equal(0,journal.Current.Version);
        }
        finally {dir.Delete(true);}
    }

    [Fact]
    public void Summarise_retired_cells_once_and_preserve_first_start_evidence()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var path=Path.Combine(dir.FullName,"alloc.json");
            var day=new DateOnly(2036,9,1);
            DailyCell[] rows=[new(day,"SYN-A",1,2,3)];
            using(var journal=new AllocationJournal(path,rows,DateTime.UnixEpoch))
            {
                Assert.Null(journal.RetiredCellWarning(["SYN-A"]));
                Assert.NotNull(journal.Publish(0,DateTime.UnixEpoch.AddDays(1),1,day,"test",null,
                    [rows[0],new(day,"SYN-B",1,2,3)]));
                Assert.Equal("Check 2 allocation revision(s) for retired or unknown cells SYN-A, SYN-B. Current booking rules still apply.",
                    journal.RetiredCellWarning([]));
            }
            File.Delete(path);
            File.Delete(Path.Combine(path+".days","0000000001.json"));
            var file=Path.Combine(path+".days","0000000000.json");
            var bytes=File.ReadAllBytes(file);
            Assert.Contains("interrupted first start",Assert.Throws<InvalidDataException>(()=>new AllocationJournal(path,rows,DateTime.UnixEpoch)).Message);
            Assert.Equal(bytes,File.ReadAllBytes(file));
        }
        finally {dir.Delete(true);}
    }

    [Fact]
    public void Totals_do_not_move_when_sorting()
    {
        var a=new ManagementTable("Shift comparison",["Shift","Quantity"],[["Total",3],["S1",1],["S2",2]]);
        var b=new ManagementTable("Customer and model",["Customer","Model"],[["SYN","SYN-M"],["SYN","Subtotal"]]);
        using var zip=new ZipArchive(new MemoryStream(new ManagementReport("2036-09","S1",true,"2036-09-01T00:30:00Z","2036-10-01T00:30:00Z",[a,b]).Workbook()));
        string Sheet(int n) { using var reader=new StreamReader(zip.GetEntry($"xl/worksheets/sheet{n}.xml")!.Open());return reader.ReadToEnd(); }
        Assert.DoesNotContain("autoFilter",Sheet(1));
        Assert.Contains("A6:B7",Sheet(2));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("invalid")]
    [InlineData("null")]
    [InlineData("unexpected")]
    public void Journal_refuses_incomplete_snapshots_without_replacing_them(string mode)
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var path=Path.Combine(dir.FullName,"alloc.json");
            using(var created=new AllocationJournal(path,[],DateTime.UnixEpoch)) { }
            var head=File.ReadAllBytes(path);
            var rev=Path.Combine(path+".days","0000000000.json");
            var original=File.ReadAllBytes(rev);
            if(mode=="missing") Directory.Move(path+".days",path+".saved");
            else if(mode=="unexpected") File.Copy(rev,rev+".json");
            else File.WriteAllText(rev,mode);
            Assert.Throws<InvalidDataException>(()=>new AllocationJournal(path,[],DateTime.UnixEpoch));
            Assert.Equal(head,File.ReadAllBytes(path));
            if(mode=="missing") Directory.Move(path+".saved",path+".days");
            else if(mode=="unexpected") File.Delete(rev+".json");
            else File.WriteAllBytes(rev,original);
            using var restored=new AllocationJournal(path,[],DateTime.UnixEpoch);
            Assert.Equal(0,restored.Current.Version);
        }
        finally {dir.Delete(true);}
    }

    [Fact]
    public void Named_details_link_back_and_list_each_stage_without_truncating_reasons()
    {
        var main=new ManagementTable("Stage performance",["Reason","Count"],[]);
        var reason=new string('W',490)+" SYN-END";
        main.Rows.Add([reason,1]);
        foreach(var stage in new[]{"PO","PT","FI"})
            main.Detail(stage+" | Approved counts","Machine","Count").Rows.Add(["SYN",1]);
        for(int i=0;i<30;i++) main.Rows.Add(["SYN",i]);
        var report=new ManagementReport("2036-09","S1",true,"2036-09-01T00:30:00Z","2036-10-01T00:30:00Z",[main]);
        using var zip=new ZipArchive(new MemoryStream(report.Workbook()));
        XDocument Sheet(int n) {using var stream=zip.GetEntry($"xl/worksheets/sheet{n}.xml")!.Open();return XDocument.Load(stream);}
        var first=Sheet(1);
        Assert.True((double)first.Descendants().Single(x=>x.Name.LocalName=="row" && (string?)x.Attribute("r")=="7").Attribute("ht")!>100);
        var detail=Sheet(2).ToString();
        Assert.Contains("PO • PT • FI",detail);
        Assert.Contains("'Stage performance'!A1",detail);
        Assert.Contains("'Report index'!A1",detail);
        Assert.Contains("'D PO - Approved counts'!A1",Sheet(3).ToString());
    }
}
