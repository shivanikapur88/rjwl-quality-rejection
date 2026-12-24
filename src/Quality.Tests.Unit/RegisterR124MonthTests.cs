using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R124. A full synthetic month through the management report and the machining workbook: 648 machining rejections, long names and reasons,
/// days without a count. Every rejection is in the listings exactly once. With R124_MONTH_DIR set, the files are kept for the printed check
/// (tools/register/practice/r124_month.py).</summary>
public class RegisterR124MonthTests
{
    static readonly ModelInfo[] Models = [.. Enumerable.Range(1, 4).Select(m => new ModelInfo(m, $"SYN-MODEL-{m:00} FRONT WHEEL LONG NAME", true, [.. Enumerable.Range(1, 3).Select(d => new DieInfo(m * 10 + d, m, "S" + d, true))]))];
    static readonly Dictionary<int, string> Machines = Enumerable.Range(1, 6).ToDictionary(m => m, m => $"SYN-MACHINE-{m:00}");
    static readonly string[] Defects = ["BEARING BORE O/S", "CHATTERING", "DIMENSION NG", "WALL THICKNESS NG", "DENT MR", "VALVE HOLE OUT", "M/C STEP", "OVALITY", "WHEEL SLIP"];

    static (List<PostedFact> Facts, Dictionary<Guid, string> Stages) Month()
    {
        var facts = new List<PostedFact>(); var stages = new Dictionary<Guid, string>(); int n = 0;
        void Add(string stage, int day, string shift, string kind, RegisterPayload p)
        {
            var id = new Guid(++n, 124, 0, 0, 0, 0, 0, 0, 0, 0, 1); stages.Add(id, stage);
            facts.Add(new(id, kind, stage == "GDC" ? 1 : 2, new DateOnly(2036, 9, day), shift, p, new DateTime(2036, 9, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(n)));
        }
        for (int day = 1; day <= 30; day++)
            foreach (var shift in new[] { "S1", "S2" })
                for (int machine = 1; machine <= 6; machine++)
                {
                    var model = 1 + (day + machine) % 4; var die = model * 10 + 1 + (day + machine) % 3; var cast = new DateOnly(2036, 9, day).AddDays(-machine);
                    var basic = new RegisterPayload { MachineId = machine, ModelId = model };
                    if (!(day == 17 && machine == 3)) Add("MC", day, shift, RegisterKinds.Production, basic with { Produced = 180 + day + machine, GrossMachining = true });   // day 17: one machine without a count
                    Add("GDC", day, shift, RegisterKinds.Production, basic with { Produced = 90 + day, DieId = die, CastingCell = "SYN-CELL-" + (1 + machine % 2) });
                    if (machine % 2 == 0) Add("MC", day, shift, RegisterKinds.Rejection, basic with { Quantity = 1 + day % 3, DieId = die, Category = RejectCategory.Setting, DetectionStage = "MC" });
                    for (int k = 0; k < (machine <= 3 ? 2 : day % 5 == 0 ? 3 : 1); k++)
                        Add("MC", day, shift, RegisterKinds.Rejection, basic with { Quantity = 1, DieId = die, Category = RejectCategory.MR, DetectionStage = "MC", SourceStage = "MC", Defect = Defects[(day * 7 + machine * 3 + k) % Defects.Length], CastingDate = cast, CastingShift = "S1" });
                }
        // R126: on day 17 model 1 has no machining count. Rejects of it found that day at the later stages are left out of the analysis rate.
        foreach (var stage in new[] { "PT", "FI" })
            Add(stage, 17, "S1", RegisterKinds.Rejection, new RegisterPayload { MachineId = 3, ModelId = 1, DieId = 11, Quantity = 1, Category = RejectCategory.CRAM, DetectionStage = stage, SourceStage = "GDC", Defect = "DENT MR" });
        return (facts, stages);
    }

    [Fact]
    public void A_full_month_lists_every_rejection_once_and_agrees_everywhere()
    {
        var (facts, stages) = Month();
        var machining = facts.Where(f => stages[f.SubmissionId] == "MC").ToArray();
        var mr = machining.Where(f => f.Payload.Category == RejectCategory.MR).ToArray(); Assert.True(mr.Length >= 540, $"{mr.Length} rejections");
        var report = ManagementReport.Build("2036-09", "S1+S2", true, new DateTime(2036, 9, 30, 0, 30, 0, DateTimeKind.Utc), new DateTime(2036, 9, 30, 18, 0, 0, DateTimeKind.Utc), machining, machining, Models, Machines, m => "SYN-CUSTOMER " + (m % 2 == 0 ? "NORTH" : "SOUTH"), [], confirmedRules: true);
        report.AddExceptions([], (0, 0), 0);
        report.ApplyConfirmed(facts, stages, Models, Machines, m => "SYN-CUSTOMER " + (m % 2 == 0 ? "NORTH" : "SOUTH"));
        long gross = machining.Sum(f => (long)(f.Payload.Produced ?? 0)), setting = machining.Where(f => f.Payload.Category == RejectCategory.Setting).Sum(f => (long)f.Payload.Quantity!), lost = mr.Sum(f => (long)f.Payload.Quantity!);
        var rate = Math.Round(100m * lost / (gross - setting), 2, MidpointRounding.AwayFromZero);

        var tables = report.Tables.Concat(report.Tables.SelectMany(t => t.Breakdown)).ToList();
        string Model(int? id) => Models.Single(m => m.Id == id).ModelName;
        var listed = tables.Single(t => t.Name == "MR detail").Rows.Select(r => string.Join("|", r.Take(5)) + "|" + r[6] + "|" + r[5]).Order().ToArray();
        var want = mr.GroupBy(f => string.Join("|", f.ProductionDate.ToString("yyyy-MM-dd"), f.ShiftCode, Machines[f.Payload.MachineId!.Value], Model(f.Payload.ModelId), f.Payload.Defect, f.Payload.CastingDate!.Value.ToString("yyyy-MM-dd")))
            .Select(g => g.Key + "|" + g.Sum(f => f.Payload.Quantity)).Order().ToArray();
        Assert.Equal(want, listed);
        Assert.Equal(new object?[] { "Total", gross, setting, lost, rate }, report.Tables.Single(t => t.Name == "Shift comparison").Rows.Single(r => (string)r[0]! == "Total").Take(5));
        Assert.Equal((gross, setting, lost), tables.Single(t => t.Name == "Daily reconciliation").Rows.Aggregate((0L, 0L, 0L), (a, r) => (a.Item1 + ((long?)r[1] ?? 0), a.Item2 + (long)r[2]!, a.Item3 + (long)r[3]!)));
        Assert.Contains(tables.Single(t => t.Name == "Bookings behind production checks").Rows, r => (string)r[0]! == "2036-09-17");

        // the machining workbook has the same month: cavity by cavity, by customer, and the rate
        var book = MachiningReview.Write("2036-09", "S1+S2", facts, Models, new HashSet<int> { 2 }, m => "SYN-CUSTOMER " + (m % 2 == 0 ? "NORTH" : "SOUTH"), true, confirmed: true);
        var formula = Xlsx.Read(new MemoryStream(book)).Sheet("Machining formula");
        var line = Enumerable.Range(0, formula.MaxRow + 1).Single(i => formula.Text(i, 0) == "Overall");
        Assert.Equal([$"{gross}", $"{lost + setting}", $"{setting}", $"{lost}", $"{gross - setting}", rate.ToString(System.Globalization.CultureInfo.InvariantCulture)], Enumerable.Range(2, 6).Select(c => formula.Text(line, c)));
        if (Environment.GetEnvironmentVariable("R124_MONTH_DIR") is not { Length: > 0 } dir) return;
        File.WriteAllBytes(Path.Combine(dir, "Management-review.xlsx"), report.Workbook()); File.WriteAllBytes(Path.Combine(dir, "Machining-MR.xlsx"), book);
        File.WriteAllText(Path.Combine(dir, "report.json"), JsonSerializer.Serialize(report, JsonSerializerOptions.Web));
    }
}
