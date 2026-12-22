using System.IO.Compression;
using System.Xml.Linq;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;
public class RegisterR120Tests
{
    [Theory]
    [InlineData(1,2)]
    [InlineData(2,0)]
    public void Setting_exhaustion_is_traced_without_charging_cram_to_mr(int gross,int issues)
    {
        ModelInfo[] models=[new(1,"SYN-A",true,[new(5,1,"X",true)])];
        Dictionary<int,string> machines=new(){{1,"SYN-M1"}};
        PostedFact Fact(string? category) => new(Guid.NewGuid(),category==null?"Production":"Rejection",1,
            new(2036,9,1),"S1",new(){MachineId=1,ModelId=1,DieId=category==null?null:5,
            Produced=category==null?gross:null,Quantity=category==null?null:1,GrossMachining=category==null?true:null,
            DetectionStage=category==null?null:"MC",Category=category}, DateTime.UnixEpoch);
        PostedFact[] facts=[Fact(null),Fact("Setting"),Fact("CRAM")];
        var report=ManagementReport.Build("2036-09","S1+S2",true,DateTime.UnixEpoch,DateTime.UnixEpoch.AddDays(1),
            facts,[],models,machines,id=>"SYN-C",[],confirmedRules:true);
        report.ApplyConfirmed(facts,facts.ToDictionary(f=>f.SubmissionId,_=>"MC"),models,machines,id=>"SYN-C");
        var tables=report.Tables.Concat(report.Tables.SelectMany(t=>t.Breakdown)).ToArray();
        var rows=tables.Single(t=>t.Name=="Output exceptions").Rows;
        Assert.Equal(issues,rows.Count);
        Assert.All(rows,r=>Assert.Equal("Check deductions",r[^2]));
        var stage=tables.Single(t=>t.Name=="Stage performance").Rows.Single(r=>r[0] is "MC");
        Assert.Equal(0L,Convert.ToInt64(stage[1]));
        Assert.Equal(issues==0?"Recorded":"Check deductions",stage[^1]);
        using var zip=new ZipArchive(new MemoryStream(report.Workbook()));
        using var xml=zip.GetEntry("xl/workbook.xml")!.Open();
        var doc=XDocument.Load(xml);
        Assert.Equal(doc.Descendants().Count(x=>x.Name.LocalName=="sheet"),doc.Descendants().Count(x=>x.Name.LocalName=="definedName" &&
            x.Attribute("name")?.Value=="_xlnm.Print_Titles"));
    }
}
