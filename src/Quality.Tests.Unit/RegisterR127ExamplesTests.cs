using System.Globalization;
using System.Text;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R127. One synthetic month as bookings, approvals and corrections, taken through every output: the monthly and the daily management report,
/// both DPR layouts and back. With R127_EXAMPLES_DIR set, the files and the plain bookings are kept, and tools/register/practice/r127_reconcile.py
/// works every figure out again from the bookings, without this code.</summary>
public partial class RegisterR127ExamplesTests
{
    const string Month = "2036-09", Both = "S1+S2";
    static readonly DateTime Baseline = new(2036, 9, 30, 0, 30, 0, DateTimeKind.Utc);
    static readonly DateOnly Reviewed = new(2036, 9, 29);
    static readonly ModelInfo[] Models = [.. Enumerable.Range(1, 4).Select(m => new ModelInfo(m, "DEMO WHEEL " + (char)('A' + m - 1), true, [.. Enumerable.Range(1, 3).Select(d => new DieInfo(m * 10 + d, m, "C" + d, true))]))];
    static readonly Dictionary<int, string> Machines = Enumerable.Range(1, 8).ToDictionary(m => m, m => m <= 4 ? $"DEMO GDC {m:00}" : $"DEMO MC {m - 4:00}");
    static readonly string[] Casting = ["Cold Shot", "Gate Broken", "Hub Crack", "Shrinkage"], Mr = ["CHATTERING", "DENT MR", "M/C STEP", "OVALITY", "WHEEL SLIP"], Cram = ["AIR LEAKAGE", "CASTING CRACK", "POROSITY"];
    static readonly DefectOption[] Catalogue = [.. Options()];

    static IEnumerable<DefectOption> Options()
    {
        int id = 0;
        DefectOption O(string stage, string category, string name, int n, string sheet, string column) => new(++id, stage, category, null, name, n, sheet, column, false, null);
        for (int i = 0; i < Casting.Length; i++) yield return O("GDC", RejectCategory.Casting, Casting[i], i + 1, DprSheets.Gdc, ((char)('F' + i)).ToString());
        yield return O("MC", RejectCategory.Setting, "SETTING", 1, DprSheets.Mr, "E");
        for (int i = 0; i < Mr.Length; i++) yield return O("MC", RejectCategory.MR, Mr[i], i + 2, DprSheets.Mr, ((char)('F' + i)).ToString());
        foreach (var (stage, sheet) in new[] { ("MC", DprSheets.CramMc), ("PT", DprSheets.Pt), ("FI", DprSheets.Fi) })
            for (int i = 0; i < Cram.Length; i++) yield return O(stage, RejectCategory.CRAM, Cram[i], i + 1, sheet, ((char)('E' + i)).ToString());
    }

    static (Submission[] All, Dictionary<Guid, string> Stage) Bookings()
    {
        var all = new List<Submission>(); int n = 0;
        Guid Add(string stage, int day, string shift, string kind, RegisterPayload p, bool approved = true, DateTime? at = null, Guid? amends = null, bool reversal = false, string? reason = null)
        {
            var id = new Guid(++n, 127, 0, 0, 0, 0, 0, 0, 0, 0, 1); var date = new DateOnly(2036, 9, day);
            var made = date.ToDateTime(new TimeOnly(4, 0), DateTimeKind.Utc).AddSeconds(n);
            all.Add(new Submission
            {
                SubmissionId = id, Kind = kind, StationCode = stage, ShopId = stage == Stages.Gdc ? 1 : 2, ProductionDate = date, ShiftCode = shift, CreatedAt = made, CreatedBy = 1, AmendsSubmissionId = amends,
                IsReversal = reversal, Reason = reason, Status = approved ? SubmissionStatus.Approved : SubmissionStatus.Submitted, ApprovedVersion = approved ? 1 : null, ApprovedAt = approved ? at ?? made.AddHours(3) : null,
                ApprovedBy = approved ? 9 : null, Versions = [new(1, p, 1, made, null)],
            });
            return id;
        }
        var kept = new Dictionary<string, (Guid Id, RegisterPayload Payload)>();
        for (int day = 1; day <= 29; day++)
        {
            if (day is 7 or 21 or 28) continue;                        // no shift was worked
            foreach (var shift in new[] { "S1", "S2" })
            {
                for (int machine = 1; machine <= 4; machine++)          // casting: cell, machine, model and cavity
                {
                    int model = 1 + (day + machine) % 4, die = model * 10 + 1 + (day + machine) % 3; var at = new RegisterPayload { MachineId = machine, ModelId = model, DieId = die };
                    if (day == 14) { Add(Stages.Gdc, day, shift, RegisterKinds.Production, new() { MachineId = machine, Produced = 0, CastingCell = "CELL " + (1 + machine % 2) }); continue; }   // idle
                    if (!(day == 23 && machine == 2)) Add(Stages.Gdc, day, shift, RegisterKinds.Production, at with { CastingCell = "CELL " + (1 + machine % 2), Produced = 110 + day + 3 * machine });   // day 23: one machine without a count
                    void Lost(string stage, string category, string? defect)
                    {
                        var p = new RegisterPayload { ModelId = model, DieId = die, MachineId = stage == Stages.Gdc ? machine : null, CastingCell = stage == Stages.Gdc ? "CELL " + (1 + machine % 2) : null, Quantity = 1, Category = category,
                            DetectionStage = stage, SourceStage = Stages.Gdc, Defect = defect, CastingDate = new DateOnly(2036, 9, day) };
                        kept[$"{stage}/{category}/{day}"] = (Add(stage, day, shift, RegisterKinds.Rejection, p), p);
                    }
                    Lost(Stages.Gdc, RejectCategory.WarmUp, null);
                    for (int k = 0; k <= (day + machine) % 3; k++) Lost(Stages.Gdc, RejectCategory.Casting, Casting[(day + machine + k) % Casting.Length]);
                    if ((day + machine) % 3 == 0) Lost(Stages.PostOps, RejectCategory.Casting, Casting[day % Casting.Length]);
                }
                for (int machine = 5; machine <= 8; machine++)          // machining: machine and model
                {
                    int model = 1 + (day + machine) % 4, die = model * 10 + 1 + (day + machine - 4) % 3; var at = new RegisterPayload { MachineId = machine, ModelId = model };
                    if (day == 14) { Add(Stages.Machining, day, shift, RegisterKinds.Production, new() { MachineId = machine, Produced = 0, GrossMachining = true }); continue; }
                    if (!(day == 17 && machine == 7)) Add(Stages.Machining, day, shift, RegisterKinds.Production, at with { Produced = day == 25 && machine == 8 ? 0 : 95 + day + 2 * machine, GrossMachining = true });   // day 17: no count; day 25: zero with rejects
                    RegisterPayload Wheel(string stage, string category, string? defect) => at with { DieId = die, MachineId = stage == Stages.Machining ? machine : null, Quantity = 1, Category = category, DetectionStage = stage,
                        SourceStage = category == RejectCategory.CRAM ? Stages.Gdc : Stages.Machining, Defect = defect, CastingDate = new DateOnly(2036, 9, day).AddDays(-1) };
                    void Lost(string stage, string category, string? defect) { var p = Wheel(stage, category, defect); kept[$"{stage}/{category}/{day}"] = (Add(stage, day, shift, RegisterKinds.Rejection, p), p); }
                    Lost(Stages.Machining, RejectCategory.Setting, null);
                    for (int k = 0; k < 1 + (day * machine) % 2; k++) Lost(Stages.Machining, RejectCategory.MR, Mr[(day + machine + k) % Mr.Length]);
                    if ((day + machine) % 2 == 0) Lost(Stages.Machining, RejectCategory.CRAM, Cram[day % Cram.Length]);
                    if ((day + machine) % 4 == 1) Lost(Stages.PreTreatment, RejectCategory.CRAM, Cram[machine % Cram.Length]);
                    if ((day + machine) % 4 == 3) Lost(Stages.Final, RejectCategory.CRAM, Cram[(day + machine) % Cram.Length]);
                }
            }
        }
        // found on a day when nothing was cast or machined
        Add(Stages.Final, 14, "S1", RegisterKinds.Rejection, new() { ModelId = 2, DieId = 21, Quantity = 1, Category = RejectCategory.CRAM, DetectionStage = Stages.Final, SourceStage = Stages.Gdc, Defect = "POROSITY" });
        // approved after the start of the production day on 30 September
        var (mr, wasMr) = kept[$"{Stages.Machining}/{RejectCategory.MR}/29"]; Add(Stages.Machining, 29, "S2", RegisterKinds.Rejection, wasMr with { Defect = "DENT MR" }, at: Baseline.AddHours(2), amends: mr, reason: "Wrong defect selected");
        var (casting, wasCasting) = kept[$"{Stages.Gdc}/{RejectCategory.Casting}/29"]; Add(Stages.Gdc, 29, "S2", RegisterKinds.Rejection, wasCasting, at: Baseline.AddHours(3), amends: casting, reversal: true, reason: "Booked twice");
        Add(Stages.Final, 29, "S2", RegisterKinds.Rejection, new() { ModelId = 1, DieId = 11, Quantity = 1, Category = RejectCategory.CRAM, DetectionStage = Stages.Final, SourceStage = Stages.Gdc, Defect = "CASTING CRACK" }, at: Baseline.AddHours(4));
        // still waiting for approval: in no figure
        for (int i = 0; i < 3; i++) Add(Stages.Machining, 29, "S1", RegisterKinds.Rejection, new() { MachineId = 5, ModelId = 1, DieId = 11, Quantity = 1, Category = RejectCategory.MR, DetectionStage = Stages.Machining, SourceStage = Stages.Machining, Defect = "OVALITY" }, approved: false);
        return ([.. all], all.ToDictionary(s => s.SubmissionId, s => s.StationCode));
    }

    static string Customer(int model) => model % 2 == 0 ? "DEMO CUSTOMER NORTH" : "DEMO CUSTOMER SOUTH";
    static ManagementReport Report(Submission[] all, Dictionary<Guid, string> stage, DateOnly? day)
    {
        var chosen = all.Where(s => day is null || s.ProductionDate == day).ToArray(); var mc = chosen.Where(s => s.ShopId == 2).ToArray();
        var earlier = PostedView.Resolve(all.Where(s => s.ShopId == 2 && s.ProductionDate < day)).Where(f => f.Kind is RegisterKinds.Production or RegisterKinds.Rejection).ToArray();
        var r = ManagementReport.Build(Month, Both, true, Baseline, Baseline.AddHours(6), PostedView.Resolve(mc), PostedView.Resolve(mc, Baseline), Models, Machines, Customer, mc, [], null, earlier, day ?? new DateOnly(2036, 9, 29), true, day);
        r.AddExceptions(mc, (0, 0), 0);
        r.ApplyConfirmed(PostedView.ResolveStages(chosen), stage, Models, Machines, Customer, PostedView.ResolveStages(chosen, Baseline), chosen, Baseline, Catalogue);
        return r;
    }
    static ManagementTable Table(ManagementReport r, string name) => r.Tables.SelectMany(t => t.Breakdown.Prepend(t)).Single(t => t.Name == name);

    [Fact]
    public void The_daily_report_holds_one_day_and_its_month_to_date_equals_the_month()
    {
        var (all, stage) = Bookings(); var month = Report(all, stage, null); var day = Report(all, stage, Reviewed); var one = PlantRates.Of(PostedView.ResolveStages(all).Where(f => f.ProductionDate == Reviewed), f => stage[f.SubmissionId]);
        Assert.Null(month.Day); Assert.Equal("2036-09-29", day.Day);
        foreach (var rate in one.Rates())
            Assert.Equal((rate.Measure, rate.Rejects, rate.Production, rate.Percent), Table(day, ManagementReport.Calculation).Rows.Where(x => Equals(x[1], rate.Measure)).Select(x => ((string)x[1]!, (long)x[2]!, (long?)x[3], (decimal?)x[4])).Single());
        // only this day in every table that lists days
        foreach (var t in day.Tables.SelectMany(t => t.Breakdown.Prepend(t)).Where(t => t.Columns[0] == "Day")) Assert.All(t.Rows, r => Assert.Equal("2036-09-29", r[0]));
        Assert.Equal("2036-09-29", Assert.Single(Table(day, "Calendar trend").Rows)[0]); Assert.Equal(30, Table(month, "Calendar trend").Rows.Count);
        // the month to date is the month's own figure, not the day's
        object?[] ToDate(ManagementReport r) => Table(r, "Period trends").Rows.Single(x => Equals(x[0], "Month to date"));
        Assert.Equal(ToDate(month), ToDate(day)); Assert.NotEqual(ToDate(day).Skip(1), Table(day, "Shift comparison").Rows[0].Skip(1));
        // the approvals since the baseline all concern this day, so both reports state the same movement in quantity
        object?[] Moved(ManagementReport r) => Table(r, "Official figures: reported and revised").Rows.Single(x => Equals(x[0], "Plant rejection"));
        Assert.Equal(0L, Moved(day)[2]); Assert.Equal(Moved(month)[2], Moved(day)[2]);
        Assert.Equal(3, Table(day, "Effect of each approval on the official rate").Rows.Count);
        // every heading names the day
        var book = Xlsx.Read(new MemoryStream(day.Workbook())); Assert.Contains("2036-09-29", book.Sheet(ManagementReport.Calculation).Text(0, 0));
    }

    [Fact]
    public void One_set_of_bookings_gives_the_same_figures_in_every_output()
    {
        var (all, stage) = Bookings(); var facts = PostedView.ResolveStages(all).ToArray();
        var layout = DprLayout.FromOptions(Catalogue);
        var dpr = RegisterDpr.Build(Month, facts, facts.Select(f => f.ProductionDate).ToHashSet(), new HashSet<int> { 1 }, new HashSet<int> { 2 }, id => id is int m ? Models.Single(x => x.Id == m).ModelName : RegisterDpr.NoModel);
        var files = new Dictionary<string, byte[]>
        {
            ["Monthly-Management-Report.xlsx"] = Named(Report(all, stage, null)).Workbook(), ["Daily-Management-Report.xlsx"] = Named(Report(all, stage, Reviewed)).Workbook(),
            ["DPR-new-layout.xlsx"] = Written(DprProfile.StageWise), ["DPR-earlier-layout.xlsx"] = Written(DprProfile.Earlier),
        };
        byte[] Written(DprProfile p) { var (file, _, problems) = DprWorkbook.Write(dpr, layout, "Synthetic example. Not plant figures.", profile: p); Assert.Empty(problems); return file; }
        // a count without a number is missing in the DPR too, never zero
        var blank = facts.Select(f => f.Kind == RegisterKinds.Production && f.ShopId == 1 && f.ProductionDate.Day == 1 ? f with { Payload = f.Payload with { Produced = f.Payload.MachineId == 1 ? null : f.Payload.Produced } } : f).ToArray();
        Assert.Null(RegisterDpr.Build(Month, blank, facts.Select(f => f.ProductionDate).ToHashSet(), new HashSet<int> { 1 }, new HashSet<int> { 2 }, _ => "X").Days[0].GdcProduction);
        // both layouts read back as the same month as the bookings give
        foreach (var name in new[] { "DPR-new-layout.xlsx", "DPR-earlier-layout.xlsx" })
        {
            var back = DprWorkbook.Read(Xlsx.Read(new MemoryStream(files[name])), layout); var compared = DprReconcile.Compare(dpr, back);
            Assert.True(compared.Differ == 0 && compared.RegisterOnly == 0 && compared.SheetOnly == 0 && compared.Agree > 300, $"{name}: {compared.Agree} agree, {compared.Differ} differ, {compared.RegisterOnly} only here, {compared.SheetOnly} only there: {string.Join("; ", compared.Lines.Where(l => l.Status != "Agree").Take(5))}");
        }
        var whole = PlantRates.Of(facts, f => stage[f.SubmissionId]);
        Assert.Equal((whole.Gdc + whole.PostOps, whole.Mr, whole.Cram), (dpr.Days.Sum(d => (d.WarmUp ?? 0L) + (d.CastingDefects ?? 0)), dpr.Days.Sum(d => (long)(d.Mr ?? 0)), dpr.Days.Sum(d => (long)(d.CramMachining ?? 0) + (d.CramPt ?? 0) + (d.CramFinal ?? 0))));
        if (Environment.GetEnvironmentVariable("R127_EXAMPLES_DIR") is not { Length: > 0 } dir) return;
        foreach (var (name, bytes) in files) File.WriteAllBytes(Path.Combine(dir, name), bytes);
        File.WriteAllText(Path.Combine(dir, "monthly.json"), JsonSerializer.Serialize(Named(Report(all, stage, null)), JsonSerializerOptions.Web));
        File.WriteAllText(Path.Combine(dir, "daily.json"), JsonSerializer.Serialize(Named(Report(all, stage, Reviewed)), JsonSerializerOptions.Web));
        // the bookings as they were entered: the second calculation applies the corrections itself
        var text = new StringBuilder("booking,day,shift,stage,kind,category,machine,model,cavity,defect,quantity,produced,status,approved_utc,corrects,removes\n");
        foreach (var s in all)
        {
            var p = s.Versions[0].Payload;
            text.AppendJoin(',', s.SubmissionId, s.ProductionDate.ToString("yyyy-MM-dd"), s.ShiftCode, s.StationCode, s.Kind, p.Category, p.MachineId is int m ? Machines[m] : "", p.ModelId is int id ? Models[id - 1].ModelName : "",
                p.DieId is int d ? "C" + d % 10 : "", p.Defect, p.Quantity, p.Produced, s.Status, s.ApprovedAt?.ToString("s", CultureInfo.InvariantCulture), s.AmendsSubmissionId, s.IsReversal ? "yes" : "").Append('\n');
        }
        File.WriteAllText(Path.Combine(dir, "bookings.csv"), text.ToString());
    }
}
