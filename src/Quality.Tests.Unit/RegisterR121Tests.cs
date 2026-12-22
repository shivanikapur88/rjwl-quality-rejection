using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR121Tests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Resume_only_identical_parts(int completed)
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var path=Path.Combine(dir.FullName,"alloc.json");
            var t=DateTime.UnixEpoch;
            var day=new DateOnly(2036,10,1);
            var a=new DailyCell(day,"SYN-A",1,2,3);
            var b=a with {Day=day.AddDays(1)};
            AllocationRevision[] revisions=[new(0,t,0,default,"Initial snapshot",null,[]),
                new(1,t.AddMinutes(1),1,day,"first",null,[a]),
                new(2,t.AddMinutes(2),1,b.Day,"second",null,[a,b])];
            var bytes=JsonSerializer.SerializeToUtf8Bytes(revisions);
            File.WriteAllBytes(path,bytes);
            Directory.CreateDirectory(path+".days");
            string Part(int i)=>Path.Combine(path+".days",$"{i:D10}.json");
            for(int i=0;i<completed;i++)
                File.WriteAllBytes(Part(i),JsonSerializer.SerializeToUtf8Bytes(i==2 ? revisions[i] with {Rows=[b]} : revisions[i]));
            using(var j=new AllocationJournal(path,[],t))
                Assert.Equal([a,b],j.RowsAt(t.AddMinutes(3)));
            Assert.Equal(bytes,File.ReadAllBytes(path+".r115"));
            File.WriteAllBytes(path,bytes);
            File.WriteAllText(Part(1),"conflict");
            Assert.Contains("0000000001.json",Assert.Throws<InvalidDataException>(()=>new AllocationJournal(path,[],t)).Message);
            Assert.Equal("conflict",File.ReadAllText(Part(1)));
            Assert.Equal(bytes,File.ReadAllBytes(path));
        }
        finally {dir.Delete(true);}
    }

    [Fact]
    public void Month_has_continuous_filterable_main_and_detail_tables()
    {
        var main=new ManagementTable("Machine defect heatmap",["Machine","Model","MR","Total"],[]);
        var detail=main.Detail("MR detail","Machine","Model","Quantity");
        for(int i=0;i<540;i++)
        {
            main.Rows.Add(["SYN-M",i,1,1]);
            detail.Rows.Add(["SYN-M",i,1]);
        }
        var report=new ManagementReport("2036-09","S1",true,"2036-09-01T00:30:00Z","2036-10-01T00:30:00Z",[main]);
        using var zip=new ZipArchive(new MemoryStream(report.Workbook()));
        XDocument Read(string name) {using var stream=zip.GetEntry("xl/"+name+".xml")!.Open();return XDocument.Load(stream);}
        var titles=Read("workbook").Descendants().Where(e=>e.Name.LocalName=="definedName" && e.Attribute("name")?.Value=="_xlnm.Print_Titles").ToList();
        Assert.Equal(3,titles.Count);
        Assert.All(titles,t=>Assert.EndsWith("$1:$6",t.Value));
        for(int i=1;i<=2;i++)
        {
            var sheet=Read("worksheets/sheet"+i);
            Assert.DoesNotContain(sheet.Descendants(),e=>e.Name.LocalName=="rowBreaks");
            Assert.Equal(546,sheet.Descendants().Count(e=>e.Name.LocalName=="row"));
            Assert.Equal(i==1?"A6:D546":"A6:C546",sheet.Descendants().Single(e=>e.Name.LocalName=="autoFilter").Attribute("ref")?.Value);
        }
    }
}
