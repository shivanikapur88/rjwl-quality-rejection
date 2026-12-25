using System.Text.Json;
using Quality.Core.Register;

namespace Quality.Tests.Unit;

/// <summary>
/// R84: the worked shift for the plant (docs/register/WORKED_SHIFT.md). One synthetic S1 shift, one wheel per punch, read from
/// tools/register/worked_shift/shift.synthetic.json, goes through the register's own Machine Shop MR sheet (RegisterSheetViews) and
/// DPR day (RegisterDpr). The figures are checked against the plant's machining formula: A total production, B total rejection
/// (SETTING included), C setting, D = A - C, E = B - C, final rejection % = E / D x 100. All names and figures are synthetic.
/// </summary>
public sealed class RegisterWorkedShiftTests
{
    private sealed record Fixture(JsonElement Root)
    {
        public DateOnly Date => DateOnly.Parse(Root.GetProperty("date").GetString()!);
        public string Shift => Root.GetProperty("shift").GetString()!;
        public int Shop(string station) => Root.GetProperty("shops").GetProperty(station).GetInt32();
        public JsonElement Expected => Root.GetProperty("expected");
    }

    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "tools", "register", "worked_shift", "shift.synthetic.json"))) d = d.Parent;
        return d!.FullName;
    }

    private static Fixture Load() => new(JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "tools", "register", "worked_shift", "shift.synthetic.json"))).RootElement.Clone());

    private static IReadOnlyList<ModelInfo> Models(Fixture fx) => fx.Root.GetProperty("models").EnumerateArray()
        .Select(m => new ModelInfo(m.GetProperty("id").GetInt32(), m.GetProperty("name").GetString()!, true,
            m.GetProperty("dies").EnumerateArray().Select(d => new DieInfo(d.GetProperty("id").GetInt32(), m.GetProperty("id").GetInt32(), d.GetProperty("cavity").GetString()!, true)).ToList()))
        .ToList();

    private static string Stage(string station) => station switch { "GDC" => Stages.Gdc, "MC" => Stages.Machining, "PT" => Stages.PreTreatment, "FI" => Stages.Final, _ => throw new ArgumentException(station) };

    private static IReadOnlyList<PostedFact> Facts(Fixture fx)
    {
        var at = fx.Date.ToDateTime(new TimeOnly(18, 0), DateTimeKind.Utc);
        var facts = new List<PostedFact>();
        var machine = 0;
        foreach (var p in fx.Root.GetProperty("production").EnumerateArray())
            facts.Add(new PostedFact(Guid.NewGuid(), RegisterKinds.Production, fx.Shop(p.GetProperty("station").GetString()!), fx.Date, fx.Shift,
                new RegisterPayload { MachineId = ++machine, DieId = p.TryGetProperty("die", out var cavity) ? cavity.GetInt32() : null, ModelId = p.GetProperty("model").GetInt32(), Produced = p.GetProperty("produced").GetInt32() }, at));
        foreach (var p in fx.Root.GetProperty("punches").EnumerateArray())
        {
            var station = p.GetProperty("station").GetString()!;
            var cat = p.GetProperty("category").GetString()!;
            facts.Add(new PostedFact(Guid.NewGuid(), RegisterKinds.Rejection, fx.Shop(station), fx.Date, fx.Shift, new RegisterPayload
            {
                DetectedLocal = $"{fx.Date:yyyy-MM-dd}T{p.GetProperty("time").GetString()}", Quantity = 1,   // one wheel per punch (plant profile)
                Category = cat,
                DetectionStage = Stage(station),
                SourceStage = cat is RejectCategory.MR or RejectCategory.Setting ? Stages.Machining : Stages.Gdc,
                Defect = cat is RejectCategory.WarmUp or RejectCategory.Setting ? null : p.GetProperty("defect").GetString(),
                ModelId = p.GetProperty("model").GetInt32(),
                DieId = p.GetProperty("die").GetInt32(),
                CastingDate = p.GetProperty("castingDate").ValueKind == JsonValueKind.String ? DateOnly.Parse(p.GetProperty("castingDate").GetString()!) : null,
                CastingShift = p.GetProperty("castingShift").ValueKind == JsonValueKind.String ? p.GetProperty("castingShift").GetString() : null,
            }, at));
        }
        return facts;
    }

    private static string Pct(int e, long d) => (e * 100m / d).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("S1", true)]
    [InlineData("S2", false)]
    [InlineData("S1+S2", true)]
    public void R85_review_splits_shifts_and_shows_both_denominators(string shift, bool hasRows)
    {
        var fx = Load();
        var file = MachiningReview.Write(fx.Date.ToString("yyyy-MM"), shift, Facts(fx), Models(fx),
            new HashSet<int> { fx.Shop("MC") }, id => "SYN-CUSTOMER", true);
        var book = Xlsx.Read(new MemoryStream(file));
        var grid = book.Sheet("Machine shop MR (Stage 3A)");
        Assert.Equal("DENT MR", grid.Text(3, 8));
        Assert.Equal("SETTING", grid.Text(3, 7));
        Assert.Equal(hasRows ? "10" : "0", grid.Text(grid.MaxRow, 22));
        Assert.Equal(hasRows ? "6" : "0", grid.Text(grid.MaxRow, 23));
        var f = book.Sheet("Machining formula");
        var total = Enumerable.Range(0, f.MaxRow + 1).Single(i => f.Text(i, 0) == "Overall");
        Assert.Equal(hasRows ? "3.06" : "", f.Text(total, 7));
        Assert.Equal(hasRows ? "3" : "", f.Text(total, 9));
        if (hasRows) Assert.Equal("3.06", f.Text(total - 1, 7));
    }

    [Theory]
    [InlineData("shift", "", "")]
    [InlineData("date", "", "")]
    [InlineData("complete", "0.08", "0.08")]
    [InlineData("setting", "", "0.08")]
    public void Review_checks_coverage_before_pooling(string variant, string gross, string net)
    {
        var fx = Load();
        var all = Facts(fx);
        var mr = all.First(f => f.Payload.Category == RejectCategory.MR);
        var prod = all.First(f => f.Kind == RegisterKinds.Production && f.ShopId == fx.Shop("MC"));
        var facts = new List<PostedFact> {
            mr with { Payload = mr.Payload with { Quantity = 3 } },
            prod with { Payload = prod.Payload with { Produced = 4000, ModelId = mr.Payload.ModelId },
                ShiftCode = variant == "shift" ? "S2" : "S1",
                ProductionDate = variant == "date" ? fx.Date.AddDays(1) : fx.Date }
        };
        if (variant == "setting")
            facts.Add(mr with { SubmissionId = Guid.NewGuid(), Payload = mr.Payload with { Category = RejectCategory.Setting, Quantity = 3999 } });
        var file = MachiningReview.Write(fx.Date.ToString("yyyy-MM"), "S1+S2", facts, Models(fx),
            new HashSet<int> { fx.Shop("MC") }, _ => "SYN", true);
        var sheet = Xlsx.Read(new MemoryStream(file)).Sheet("Machining formula");
        foreach (int row in new[] { 2, 3, 4 })
        {
            Assert.Equal("3", sheet.Text(row, 5));
            Assert.Equal(gross, sheet.Text(row, 7));
            Assert.Equal(net, sheet.Text(row, 9));
        }
    }

    [Fact]
    public void Worked_shift_MR_sheet_DPR_day_and_machining_formula_agree_with_the_plant_rule()
    {
        var fx = Load();
        Assert.True(fx.Root.GetProperty("synthetic").GetBoolean());
        var models = Models(fx);
        var facts = Facts(fx).Select(f=>f.ShopId==fx.Shop("MC") && f.Kind==RegisterKinds.Production
            ? f with {Payload=f.Payload with {GrossMachining=true}} : f).ToList();
        var views = RegisterSheetViews.Build(fx.Date, fx.Date, facts, RegisterR59RuleTests.Catalogue(), models, BookingPoints.Default, [], true);
        Assert.Equal(SheetViews.Complete, views.Status);

        // the Machine Shop MR sheet, cavity-wise: the register's Total leaves SETTING out (it is E); SETTING sits in its own column (C)
        var mr = views.Views.Single(v => v.Point == "3A");
        Assert.True(mr.HasSetting);
        foreach (var c in fx.Expected.GetProperty("mrCavities").EnumerateArray())
        {
            var row = mr.Rows.Single(r => r.Model == c.GetProperty("model").GetString() && r.Cavity == c.GetProperty("cavity").GetString());
            var setting = row.Cells.TryGetValue(RegisterSheetViews.SettingColumn, out var s) ? s.Qty : 0;
            Assert.Equal((c.GetProperty("B").GetInt32(), c.GetProperty("C").GetInt32(), c.GetProperty("E").GetInt32()), (row.Total.Qty + setting, setting, row.Total.Qty));
        }

        // the DPR day the morning dashboard reads
        string Name(int? id) => models.FirstOrDefault(m => m.Id == id)?.ModelName ?? RegisterDpr.NoModel;
        var month = RegisterDpr.Build(fx.Root.GetProperty("month").GetString()!, facts, new HashSet<DateOnly> { fx.Date }, new HashSet<int> { fx.Shop("GDC") }, new HashSet<int> { fx.Shop("MC") }, Name);
        var day = month.Days.Single();
        var e = fx.Expected.GetProperty("dprDay");
        Assert.Equal(
            (e.GetProperty("gdcProduction").GetInt32(), e.GetProperty("warmUp").GetInt32(), e.GetProperty("castingDefects").GetInt32(), e.GetProperty("machineSetting").GetInt32(), e.GetProperty("cr").GetInt32()),
            (day.GdcProduction!.Value, day.WarmUp!.Value, day.CastingDefects!.Value, day.MachineSetting!.Value, day.Cr!.Value));
        Assert.Equal(
            (e.GetProperty("machiningProduction").GetInt32(), e.GetProperty("mr").GetInt32(), e.GetProperty("settingUsage").GetInt32()),
            (day.MachiningProduction!.Value, day.Mr!.Value, day.SettingUsage!.Value));
        Assert.Equal(
            (e.GetProperty("cramMachining").GetInt32(), e.GetProperty("cramPt").GetInt32(), e.GetProperty("cramFinal").GetInt32(), e.GetProperty("cram").GetInt32()),
            (day.CramMachining!.Value, day.CramPt!.Value, day.CramFinal!.Value, day.Cram!.Value));

        // the plant's formula per model and for the shift, from the register's figures
        var machining = fx.Expected.GetProperty("machining");
        var mrRows = month.Rows.Where(r => r.Sheet == DprSheets.Mr).ToList();
        foreach (var x in machining.EnumerateObject())
        {
            var rows = x.Name == "Shift" ? mrRows : mrRows.Where(r => r.Model == x.Name).ToList();
            var a = rows.Sum(r => (r.Processed ?? 0) + r.SettingUsage);                 // A: Machine Shop production as punched
            var c = rows.Sum(r => r.SettingUsage);                    // C: setting
            var ee = rows.Sum(r => r.Defects.Values.Sum());           // E: the register's MR (setting adds 0)
            var b = ee + c;                                           // B: the plant sheet's Total, SETTING included
            var want = x.Value;
            Assert.Equal((want.GetProperty("A").GetInt32(), want.GetProperty("B").GetInt32(), want.GetProperty("C").GetInt32(), want.GetProperty("D").GetInt32(), want.GetProperty("E").GetInt32()),
                (a, b, c, a - c, b - c));
            Assert.Equal(want.GetProperty("pct").GetString(), Pct(b - c, a - c));             // E / D x 100 (plant rule)
            Assert.Equal(want.GetProperty("pctIfDividedByA").GetString(), Pct(ee, a));      // what E / A would give if A is gross
        }

        if (Environment.GetEnvironmentVariable("REGISTER_WORKED_SHIFT_DIR") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            var observed = new
            {
                synthetic = true,
                mrSheet = mr.Rows.Select(r => new { r.Model, r.Cavity, total = r.Total.Qty, setting = r.Cells.TryGetValue(RegisterSheetViews.SettingColumn, out var s) ? s.Qty : 0,
                    cells = r.Cells.Where(kv => kv.Value.Qty > 0).ToDictionary(kv => kv.Key, kv => kv.Value.Qty) }),
                dprDay = day,
                bridge = views.Bridge.Select(b => new { b.Measure, b.PrintedQty, b.HeadlineQty, b.DprQty, b.Agrees }),
            };
            File.WriteAllText(Path.Combine(folder, "worked_shift_register.json"), JsonSerializer.Serialize(observed, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
    [Fact]
    public void Management_an_approved_shift_and_its_comparison_export()
    {
        var fx = Load();
        var machines = fx.Root.GetProperty("production").EnumerateArray().Select((p,i) =>
            (Name:p.GetProperty("machine").GetString()!,Id:i+1)).ToDictionary(t=>t.Id,t=>t.Name);
        var customers = fx.Root.GetProperty("models").EnumerateArray().ToDictionary(m=>m.GetProperty("id").GetInt32(),m=>m.GetProperty("customer").GetString());
        var punches = fx.Root.GetProperty("punches").EnumerateArray().ToArray();
        var i = 0;
        var rows = Facts(fx).Select(f => {
            if (f.Kind == RegisterKinds.Production) return f;
            var name = punches[i++].GetProperty("machine").GetString();
            return f with { Payload = f.Payload with { MachineId = machines.FirstOrDefault(t=>t.Value==name).Key } };
        }).Where(f=>f.ShopId == fx.Shop("MC")).ToArray();
        var noon = fx.Date.ToDateTime(new TimeOnly(18,0),DateTimeKind.Utc);
        ManagementReport Build(PostedFact[] facts, bool confirmed=false, Submission[]? records=null) => ManagementReport.Build("2031-06","S1",true,noon.Date.AddMinutes(30),noon,
            facts,[],Models(fx),machines,id=>customers.GetValueOrDefault(id),records ?? [],confirmedRules:confirmed);
        var report = Build(rows);
        var totals = report.Tables[0].Rows[0];
        var trend = report.Tables[1].Breakdown.Single(t => t.Name == "Calendar trend");
        Assert.Equal(30, trend.Rows.Count);
        Assert.Single(trend.Rows, r => r[1] != null);
        var perMachine = report.Tables[4].Breakdown.Single(t => t.Name == "Rates by machine");
        Assert.Equal(6L, perMachine.Rows.Sum(r => (long)r[3]!));
        var example = rows.First(f => f.Kind == RegisterKinds.Production);
        var idle = example with { Payload = new RegisterPayload { Produced = 0, MachineId = 999 } };
        var idleReport = Build([..rows, idle]);
        Assert.Equal(totals, idleReport.Tables[0].Rows[0]);
        Assert.Equal(report.Tables[2].Rows.Count, idleReport.Tables[2].Rows.Count);
        var gap = rows.First(f => f.Payload.Category == RejectCategory.MR);
        var differentMachine = Build([..rows, gap with { Payload = gap.Payload with { MachineId = 998 } }]);
        Assert.Null(differentMachine.Tables[0].Rows[0][4]);
        Assert.Null(differentMachine.Tables[6].Rows[0][3]);
        var extra = rows.First(f => f.Payload.Category == RejectCategory.MR) with { ShiftCode = "S2" };
        var partial = Build([..rows, extra]);
        Assert.Null(partial.Tables[0].Rows[0][1]);
        Assert.Null(partial.Tables[0].Rows[0][4]);
        Assert.Null(partial.Tables[6].Rows[0][3]);
        Assert.Equal(new object?[]{"Total",200L,4L,6L,3.06m,3m}, totals);
        Assert.Equal(100m,report.Tables[3].Rows.Last()[3]);
        Assert.Equal(6L,report.Tables[4].Rows.Sum(r=>(long)r[3]!));
        Assert.Equal(6L,report.Tables[6].Rows[1][2]);
        Assert.Equal(new object?[]{"Punched", null, null, 200L}, report.Tables[6].Rows[0]);
        var noCount = Build(rows.Where(f => f.Kind != RegisterKinds.Production).ToArray());
        Assert.Null(noCount.Tables[0].Rows[0][1]);
        Assert.Equal(new object?[]{"Punched", null, null, null}, noCount.Tables[6].Rows[0]);
        var prod = rows.First(f => f.Kind == RegisterKinds.Production);
        var zero = Build([prod with { Payload = prod.Payload with { Produced = 0 } }]);
        Assert.Equal(0L, zero.Tables[6].Rows[0][3]);
        var missing = Build([..rows, rows.First(f=>f.Payload.Category==RejectCategory.MR) with { ProductionDate=fx.Date.AddDays(1) }]);
        Assert.Null(missing.Tables[0].Rows[0][4]);
        Assert.Null(missing.Tables[0].Rows[0][5]);
        report.AddExceptions([], (0, 0), 0);
        // Show a separate synthetic casting example without assigning machining production to a cavity.
        var model = Models(fx).First(m => m.Dies.Count > 0);
        var combined = rows.ToList();
        var stageById = rows.ToDictionary(f => f.SubmissionId, _ => Stages.Machining);
        var roster = new Dictionary<int,string>(machines);
        foreach (var (stage, machine, count) in new[] { ("GDC",900,50), ("PO",901,40), ("PT",902,25), ("FI",903,20) })
        {
            roster[machine] = stage == "GDC" ? "SYN-G1" : $"SYN-{stage}1";
            var sample = new RegisterPayload { MachineId = machine, ModelId = model.Id };
            foreach (var kind in new[] { RegisterKinds.Production, RegisterKinds.Rejection })
            {
                var id = Guid.NewGuid();
                stageById.Add(id, stage);
                var payload = kind == RegisterKinds.Production
                    ? sample with { Produced = count, DieId = stage == "GDC" ? model.Dies.First().Id : null,
                        ProductionStage = stage == "GDC" ? null : stage }
                    : sample with { Quantity = 1, DetectionStage = stage, SourceStage = "GDC", DieId = model.Dies.First().Id,
                        Category = stage is "PT" or "FI" ? RejectCategory.CRAM : RejectCategory.Casting,
                        Defect = "SYN", DetectedLocal = $"{fx.Date:yyyy-MM-dd}T09:30", CastingDate = fx.Date, CastingShift = fx.Shift };
                combined.Add(new PostedFact(id, kind, machine, fx.Date, fx.Shift, payload, noon));
            }
        }
        report.AddStageRates(combined, stageById, Models(fx), roster, id => customers.GetValueOrDefault(id));
        differentMachine.AddExceptions([], (1, 2), 0);
        var exceptions = differentMachine.Tables[7].Breakdown.Single(b => b.Name == "Exception summary");
        Assert.Equal(1, exceptions.Rows[0][1]);
        Assert.Equal(1, exceptions.Rows[4][1]);
        Assert.Equal(2, exceptions.Rows[5][1]);
        var bytes = report.Workbook();
        Assert.True(bytes.Length>1000);
        if (Environment.GetEnvironmentVariable("R87_REPORT_DIR") is string path)
        {
            if (Environment.GetEnvironmentVariable("R100_REVIEW") == "1")
            {
                // R128 (D3): the kit's report shows this very shift, every stage of it, so it agrees with Worked-shift.xlsx and WORKED_SHIFT.md. The invented
                // casting example above only exercises the report; it once replaced the shift's own casting, PT and FI bookings here (50 cast, 22.00%).
                var bays = fx.Root.GetProperty("punches").EnumerateArray().Select(p => p.GetProperty("machine").GetString()!).Except(machines.Values).ToArray();
                var plan = new Dictionary<int,string>(machines); foreach (var bay in bays) plan[900 + plan.Count] = bay;
                var stageOf = new Dictionary<Guid,string>(); i = 0;
                var gross = Facts(fx).Select(f => {
                    var stage = new[] { "GDC", "MC", "PT", "FI" }.Single(x => fx.Shop(x) == f.ShopId); stageOf[f.SubmissionId] = Stage(stage);
                    var place = f.Kind == RegisterKinds.Production ? null : punches[i++].GetProperty("machine").GetString();
                    return f with { Payload = f.Kind == RegisterKinds.Production
                        ? f.Payload with { GrossMachining = stage == "MC" ? true : null, CastingCell = stage == "GDC" ? "SYN-CELL-1" : null }
                        : f.Payload with { CastingCell = stage == "GDC" ? "SYN-CELL-1" : null, MachineId = plan.Single(t => t.Value == place).Key } };
                }).ToList();
                var machined = gross.Where(f => stageOf[f.SubmissionId] == Stages.Machining).ToArray();
                // each booking with its approval, so the Plant Head review lists every movement since the start of the day and nothing is left to check
                report = Build(machined, true, machined.Select(f => new Submission { SubmissionId = f.SubmissionId, Kind = f.Kind, StationCode = "MC", ShopId = f.ShopId, ProductionDate = f.ProductionDate, ShiftCode = f.ShiftCode,
                    CreatedBy = 7, CreatedAt = f.PostedAt.AddMinutes(-30), Status = SubmissionStatus.Approved, ApprovedVersion = 1, ApprovedBy = 9, ApprovedAt = f.PostedAt, Versions = [new(1, f.Payload, 7, f.PostedAt.AddMinutes(-30), null)] }).ToArray());
                report.AddExceptions([], (0,0), 0);
                report.ApplyConfirmed(gross, stageOf, Models(fx), plan, id=>customers.GetValueOrDefault(id));
                // the same figures as the worked shift: 220 cast, 4 casting rejects, 9 machined-side rejects, 13 in all
                var figures = report.Tables.Single(t => t.Name == "Stage-wise calculation").Rows.ToDictionary(r => (string)r[1]!, r => (Convert.ToInt64(r[2]), r[3] is null ? 0 : Convert.ToInt64(r[3])));
                Assert.Equal((4L, 220L), figures["GDC rejection"]); Assert.Equal((4L, 220L), figures["Consolidated CR"]); Assert.Equal((6L, 196L), figures["Actual MR"]);
                Assert.Equal((3L, 196L), figures["Overall CRAM"]); Assert.Equal((13L, 220L), figures["Plant rejection"]);
                Assert.DoesNotContain(report.Tables.Where(t => t.Name is "Stage performance" or "Stage-wise calculation" or "Die-wise rejection").SelectMany(t => t.Rows), r => Equals(r[^1], "Missing production"));
                Assert.All(report.Tables.SelectMany(t => t.Breakdown).Single(b => b.Name == "Movement reconciliation").Rows, r => Assert.Equal("Matched", r[4]));
                bytes=report.Workbook();
            }
            File.WriteAllBytes(Path.Combine(path,"Management-review.xlsx"),bytes);
            File.WriteAllText(Path.Combine(path,"report.json"),JsonSerializer.Serialize(report,JsonSerializerOptions.Web));
        }
    }
}
