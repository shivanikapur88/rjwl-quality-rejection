using Quality.Core.Analysis;
using System.IO.Compression;
using System.Xml.Linq;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

public class RegisterR123Tests
{
    private static XDocument[] Sheets(params ManagementTable[] tables)
    {
        var report=new ManagementReport("2036-09","S1",true,"2036-09-01T00:30:00Z","2036-10-01T00:30:00Z",[..tables]);
        using var zip=new ZipArchive(new MemoryStream(report.Workbook()));
        return zip.Entries.Where(e=>e.FullName.StartsWith("xl/worksheets/sheet")).OrderBy(e=>int.Parse(e.Name[5..^4]))
            .Select(e=>{using var stream=e.Open();return XDocument.Load(stream);}).ToArray();
    }

    private static string Cell(XDocument sheet,string at) =>
        sheet.Descendants().Single(x=>x.Name.LocalName=="c" && (string?)x.Attribute("r")==at).Value;

    private static ManagementTable Long(string name)
    {
        var table=new ManagementTable(name,["Name","Count"],[]);
        for(int i=0;i<30;i++) table.Rows.Add(["SYN",i]);
        return table;
    }

    [Theory]
    [InlineData("Shift comparison","Machine Shop")]
    [InlineData("Machine and cavity","Machine Shop")]
    [InlineData("Recorded rework decisions","Machine Shop")]
    [InlineData("Stage performance","All stages")]
    [InlineData("Calculation definitions","All stages")]
    public void A_main_tab_states_its_shop_or_stages(string name,string scope) =>
        Assert.StartsWith("Scope: "+scope+"    /    ",Cell(Sheets(Long(name))[0],"A4"));

    [Theory]
    [InlineData("Machine and cavity","Casting production","GDC")]
    [InlineData("Machine and cavity","Casting feedback","Machine Shop")]
    [InlineData("Machine and cavity","GDC | Approved counts","GDC")]
    [InlineData("Machine and cavity","MC | Approved counts","MC")]
    [InlineData("Machine and cavity","PO | Approved counts","PO")]
    [InlineData("Machine and cavity","PO | Detection stage • approved counts","PO")]
    [InlineData("Machine and cavity","MC | MR only • gross and net input scenarios","MC")]
    [InlineData("Daily reconciliation","Downstream link review","PO • PT • FI")]
    [InlineData("Daily reconciliation","Output exceptions","GDC • MC")]
    [InlineData("Daily reconciliation","Later positive output in selection","GDC • MC")]
    [InlineData("Open review","Received after shift close","All shops")]
    [InlineData("Open review","All stages by station","All stages")]
    [InlineData("Recorded rework decisions","Approved rework by casting","All stages")]
    [InlineData("Machine defect heatmap","MR detail","Machine Shop")]
    public void A_detail_tab_states_its_own_scope_and_its_parent(string parent,string detail,string scope)
    {
        var main=Long(parent);
        main.Breakdown.Add(Long(detail));
        var sheet=Sheets(main)[1];
        Assert.StartsWith($"Back to {parent}    /    Scope: {scope}    /    ",Cell(sheet,"A4"));
        Assert.Contains(detail,Cell(sheet,"A1"));
    }

    [Fact]
    public void Tables_with_another_scope_on_the_same_tab_are_named()
    {
        var main=new ManagementTable("Machine and cavity",["Name","Count"],[["SYN",1]]);
        foreach(var name in new[]{"Rates by machine","Casting production","PT | Approved counts"})
            main.Detail(name,"Name","Count").Rows.Add(["SYN",1]);
        Assert.StartsWith("Scope: Machine Shop    /    Casting production: GDC    /    Stage tables: PT    /    ",Cell(Sheets(main)[0],"A4"));
    }

    [Fact]
    public void Repeated_table_names_have_distinct_index_labels()
    {
        var main=Long("Machine defect heatmap");
        main.Breakdown.Add(Long("MR wheels by machine"));
        main.Breakdown.Add(Long("MR wheels by machine"));
        main.Breakdown.Add(Long("MR detail"));
        var index=Sheets(main)[^1];
        Assert.Equal(["Machine defect heatmap","MR wheels by machine  •  Part 1 of 2","MR wheels by machine  •  Part 2 of 2","MR detail"],
            Enumerable.Range(7,4).Select(i=>Cell(index,"A"+i)));
        Assert.Equal(["D MR wheels by machine","D MR wheels by machine 2"],Enumerable.Range(8,2).Select(i=>Cell(index,"C"+i)));
    }

    /// <summary>R123. A casting count names its die. "Cavity unreadable" applies to a reject only.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    public void A_casting_count_never_leaves_out_its_die(bool? unreadable)
    {
        ModelInfo[] models = [new(7, "SYN-7", true, [new(70, 7, "1", true)])];
        var gdc = new Station("GDC-CAST", 1, "GDC", [RegisterKinds.Production, RegisterKinds.Rejection], true, Stages.Gdc);
        var p = new RegisterPayload { MachineId = 1, Produced = 40, ModelId = 7, CavityUnreadable = unreadable };
        Assert.Equal([RegisterMasterRules.DieNeeded], RegisterMasterRules.Check(models, gdc, RegisterKinds.Production, p));
        Assert.Empty(RegisterMasterRules.Check(models, gdc, RegisterKinds.Production, p with { DieId = 70, CavityUnreadable = null }));
        Assert.Empty(RegisterMasterRules.Check(models, gdc, RegisterKinds.Rejection,
            new() { MachineId = 1, Category = RejectCategory.Casting, ModelId = 7, CavityUnreadable = true }));
    }

    static AnalysisBundle Month(string sheet, string stage) => new()
    {
        Source = "Synthetic register", PeriodFrom = new(2031, 3, 1), PeriodTo = new(2031, 3, 31), DataThrough = new(2031, 3, 31), ShopCodes = ["CNC", "GDC"],
        Register = Enumerable.Range(1, 31).Select(d => new RegisterDay
        {
            Date = new(2031, 3, d), GdcProduction = 100, WarmUp = 0, CastingDefects = 0, MachineSetting = 0, CrRegister = 0, MachiningProduction = 100, MrRegister = 1,
            CramMachining = 0, CramPt = d == 31 ? null : d == 15 ? 1 : 0, CramFinal = 0, Sheet = sheet,
        }).ToList(),
        StageDefects = Enumerable.Range(1, 31).Select(d => new StageDefectRow { Date = new(2031, 3, d), Model = "SYN-1", Stage = AnalysisStages.Machining, Defect = "Dent", DefectClass = DefectClasses.MachiningDefect, Quantity = 1, Sheet = stage })
            .Append(new StageDefectRow { Date = new(2031, 3, 15), Model = "SYN-1", Stage = AnalysisStages.Pt, Defect = "Peel", DefectClass = DefectClasses.Cram, Quantity = 1, Sheet = stage }).ToList(),
        Volumes = Enumerable.Range(1, 31).Select(d => new VolumeRow { Date = new(2031, 3, d), Model = "SYN-1", Basis = VolumeBases.MachiningProcessed, Quantity = 100, Sheet = stage }).ToList(),
    };

    /// <summary>R123. A month published from the register records every day, so one PT reject is a rate over the recorded days
    /// (day 31 has no PT figure and stays out). An uploaded workbook keeps its own rule: only the days its sheet spans.</summary>
    [Fact]
    public void One_reject_in_a_register_month_is_a_rate_over_the_recorded_days()
    {
        static ModelDefectDto Read(AnalysisBundle b) => AnalysisCalculator.ModelDefect(new StoredAnalysisDataset(Guid.Empty, b, default, 1, new Dictionary<string, int>()), new(2031, 3, 1), new(2031, 3, 31), null, null, "rate");
        var register = Read(Month(RegisterAnalysis.RegisterSheet, RegisterAnalysis.Stage));
        var peel = register.Rows.Single(r => r.Defect == "Peel");
        Assert.Equal((3000L, 1d / 3000), (peel.Denominator, peel.Rate));
        Assert.Equal(3100L, register.Rows.Single(r => r.Defect == "Dent").Denominator);
        var workbook = Read(Month("Daily", "Stage sheet"));
        Assert.Equal(100L, workbook.Rows.Single(r => r.Defect == "Peel").Denominator);
    }

    /// <summary>R123. The report adds the HOLDs before the confirmed sections, so the rule is passed in; an open HOLD older than a day says so.</summary>
    [Fact]
    public void An_open_hold_older_than_a_day_shows_its_review_age()
    {
        DateTime now = new(2031, 6, 3, 10, 0, 0, DateTimeKind.Utc);
        ManagementReport Build() => ManagementReport.Build("2031-06", "S1+S2", true, now.AddHours(-6), now, [], [], [], new Dictionary<int, string>(), _ => null, [], through: new(2031, 6, 3));
        ReportHold[] holds = [new(new(2031, 6, 1), "S1", "SYN", now.AddHours(-30), null, null, null, null, null), new(new(2031, 6, 3), "S1", "SYN", now.AddHours(-2), null, null, null, null, null)];
        string[] States(bool confirmed)
        {
            var r = Build(); r.AddHolds(holds, now, new Dictionary<Guid, IReadOnlyList<Submission>>(), confirmed);
            return r.Tables.Single(t => t.Name == "HOLD and ageing").Rows.Select(x => (string)x[3]!).ToArray();
        }
        Assert.Equal(["Review age", "Open"], States(true));
        Assert.Equal(["Open", "Open"], States(false));
    }

    [Fact]
    public void A_character_excel_cannot_store_does_not_stop_the_workbook()
    {
        // in the body: a test attribute cannot hold half of a surrogate pair
        foreach (var (text, shown) in new[] { ("Recount\u000Bdone", "Recount\uFFFDdone"), ("half \uD83D pair", "half \uFFFD pair"),
            ("whole \uD83D\uDE00 pair\u0001", "whole \uD83D\uDE00 pair\uFFFD"), ("गिनती\tline\nnext", "गिनती\tline\nnext") })
            foreach (var shared in new[] { false, true })
                Assert.Equal(shown, Xlsx.Read(new MemoryStream(Xlsx.Write([new Xlsx.SheetBuilder("Synthetic").Set(0, 0, text)], shared))).Sheet("Synthetic")[0, 0]);
    }
}
