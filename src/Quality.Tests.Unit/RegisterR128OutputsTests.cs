using System.Text.Json;
using Quality.Core.Analysis;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R128 (W6). One synthetic month, one set of control figures, every output. The controls are written here as numbers: a change that moves any
/// of them in any output fails. The API answers are compared in RegisterR128ReportTests (integration), the printed pages and the recalculated
/// workbooks in tools/register/practice/r127_reconcile.py, over the same bookings.</summary>
public partial class RegisterR127ExamplesTests
{
    // measure, rejects, production, percentage
    static readonly (string Measure, long Rejects, long Production, decimal Percent)[] MonthControls = [
        ("GDC rejection", 597, 26142, 2.28m), ("Post Operations rejection", 68, 26142, 0.26m), ("Consolidated CR", 665, 26142, 2.54m), ("Actual MR", 252, 23796, 1.06m),
        ("Machine Shop CRAM", 100, 23796, 0.42m), ("PT rejection", 50, 23796, 0.21m), ("FI rejection", 52, 23796, 0.22m), ("Overall CRAM", 202, 23796, 0.85m), ("Plant rejection", 1119, 26142, 4.28m)];
    static readonly (string Measure, long Rejects, long Production, decimal Percent)[] DayControls = [
        ("GDC rejection", 21, 1172, 1.79m), ("Post Operations rejection", 4, 1172, 0.34m), ("Consolidated CR", 25, 1172, 2.13m), ("Actual MR", 12, 1088, 1.10m), ("Machine Shop CRAM", 4, 1088, 0.37m), ("PT rejection", 2, 1088, 0.18m), ("FI rejection", 3, 1088, 0.28m), ("Overall CRAM", 9, 1088, 0.83m), ("Plant rejection", 46, 1172, 3.92m)];

    static double? N(Xlsx.Grid g, int row, int column) => g[row, column] as double?;
    static long L(object? v) => Convert.ToInt64(v ?? 0L);
    static AnalysisBundle Analysed(IReadOnlyList<PostedFact> facts) => RegisterAnalysis.Bundle(RegisterDpr.Build(Month, facts, facts.Select(f => f.ProductionDate).ToHashSet(), new HashSet<int> { 1 }, new HashSet<int> { 2 },
        id => id is int m ? Models.Single(x => x.Id == m).ModelName : RegisterDpr.NoModel), ["GDC", "CNC"], "Synthetic register");
    static StoredAnalysisDataset Stored(AnalysisBundle b) => new(Guid.NewGuid(), b, DateTime.UnixEpoch, 1, new Dictionary<string, int>());

    [Fact]
    public void R128_W6_every_output_gives_the_control_figures()
    {
        var (all, stage) = Bookings(); var facts = PostedView.ResolveStages(all).ToArray(); var seen = new List<string>();
        void Same(string output, IEnumerable<(string Measure, long Rejects, long? Production, decimal? Percent)> shown, (string Measure, long Rejects, long Production, decimal Percent)[] controls)
        {
            var list = shown.ToList(); Assert.NotEmpty(list); seen.Add(output);
            foreach (var x in list) { var c = controls.Single(c => c.Measure == x.Measure); Assert.Equal((output, c.Measure, c.Rejects, (long?)c.Production, (decimal?)c.Percent), (output, x.Measure, x.Rejects, x.Production, x.Percent)); }
        }
        foreach (var (name, day, controls) in new[] { ("month", (DateOnly?)null, MonthControls), ("day", Reviewed, DayControls) })
        {
            var mine = facts.Where(f => day is null || f.ProductionDate == day).ToArray();
            // the calculation, and the register summary (Morning and Period)
            var q = PlantRates.Of(mine, f => stage[f.SubmissionId]);
            Same($"{name}, calculation", q.Rates().Select(r => (r.Measure, r.Rejects, r.Production, r.Percent)), controls);
            string Long(string s) => s switch { "Overall" => "Plant rejection", "CR" => "Consolidated CR", "MR" => "Actual MR", _ => "Overall CRAM" };
            Same($"{name}, register summary", RegisterRates.Period(mine, new HashSet<int> { 1 }, new HashSet<int> { 2 }).Select(r => (Long(r.Name), (long)r.Rejects, r.Production, r.Rate)), controls);

            // the management report on the screen, as it opens and complete, and its workbook
            var report = Report(all, stage, day); var book = Xlsx.Read(new MemoryStream(report.Workbook()));
            foreach (var (view, r) in new[] { ("screen", report.ForScreen()), ("complete", report) })
            {
                Same($"{name}, report {view}", Table(r, ManagementReport.Calculation).Rows.Where(x => controls.Any(c => c.Measure == (string)x[1]!)).Select(x => ((string)x[1]!, L(x[2]), (long?)x[3], (decimal?)x[4])), controls);
                var stages = new Dictionary<string, string> { [Stages.Gdc] = "GDC rejection", [Stages.Machining] = "Actual MR", [Stages.PostOps] = "Post Operations rejection", [Stages.PreTreatment] = "PT rejection", [Stages.Final] = "FI rejection" };
                Same($"{name}, stage performance {view}", Table(r, "Stage performance").Rows.Select(x => (stages[(string)x[0]!], L(x[1]), (long?)x[2], (decimal?)x[4])), controls);
                Same($"{name}, Plant Head adjustments {view}", Table(r, "Official figures: reported and revised").Rows.Where(x => x[5] != null).Select(x => ((string)x[0]!, L(x[3]), (long?)x[5], (decimal?)x[7])), controls);
            }
            var sheet = book.Sheet(ManagementReport.Calculation); var excel = new List<(string, long, long?, decimal?)>();
            for (var row = 6; row < 40; row++) if (sheet.Text(row, 1) is { Length: > 0 } m && controls.Any(c => c.Measure == m) && !excel.Any(x => x.Item1 == m)) excel.Add((m, L(N(sheet, row, 2)), (long?)N(sheet, row, 3), (decimal?)N(sheet, row, 4)));
            Assert.Equal(controls.Length, excel.Count); Same($"{name}, report workbook", excel, controls);

            // by day, shift, model and customer: each grouping adds up to the same quantities, from quantities and never from percentages
            var plant = controls.Single(c => c.Measure == "Plant rejection"); var cast = Table(report, "Casting and plant rejection by group"); var mach = Table(report, "Machining and CRAM by group");
            foreach (var group in new[] { "Day", "Shift", "Day and shift", "Model", "Customer" })
            {
                var a = cast.Rows.Where(x => Equals(x[0], group)).ToArray(); var b = mach.Rows.Where(x => Equals(x[0], group)).ToArray();
                Assert.Equal((name, group, plant.Production, q.WarmUp, q.CastingDefects, q.PostOps, q.Cr, q.Mr, q.Cram, plant.Rejects), (name, group, a.Sum(x => L(x[2])), a.Sum(x => L(x[3])), a.Sum(x => L(x[4])), a.Sum(x => L(x[5])), a.Sum(x => L(x[6])), a.Sum(x => L(x[8])), a.Sum(x => L(x[9])), a.Sum(x => L(x[10]))));
                Assert.Equal((name, group, q.Gross ?? 0, q.Setting, q.Mr, q.McCram, q.Pt, q.Fi), (name, group, b.Sum(x => L(x[2])), b.Sum(x => L(x[3])), b.Sum(x => L(x[5])), b.Sum(x => L(x[7])), b.Sum(x => L(x[8])), b.Sum(x => L(x[9]))));
                seen.Add($"{name}, by {group}");
            }
            // by machine, in casting and in machining, by cavity and by defect
            var cells = Table(report, "GDC rejection by cell and machine"); Assert.Equal((q.Casting, q.Gdc), (cells.Rows.Sum(x => L(x[2])), cells.Rows.Sum(x => L(x[5]))));
            var machines = Table(report, "Rates by machine"); Assert.Equal((q.Gross, q.Setting, q.Mr), (machines.Rows.Sum(x => L(x[1])), machines.Rows.Sum(x => L(x[2])), machines.Rows.Sum(x => L(x[3]))));
            var die = Table(report, ManagementReport.DieWise); Assert.Equal((q.Casting, q.Cr, q.Cram, q.Cr + q.Cram), (die.Rows[^1][2] as long?, L(die.Rows[^1][3]), L(die.Rows[^1][5]), L(die.Rows[^1][6])));
            Assert.Equal(q.Cr + q.Cram, die.Rows.SkipLast(1).Sum(x => L(x[6]))); Assert.Equal(q.Cr + q.Cram, Table(report, "Bookings behind cavity rejection").Rows.Sum(x => L(x[7])));
            Assert.Equal(plant.Rejects, Table(report, "Cavity and plant totals").Rows[^1][1]); Assert.Equal(plant.Rejects, Table(report, "Plant rejection by defect").Rows.Sum(x => L(x[3])));
            var layout = book.Sheet(DieWiseReport.SheetName); var total = Enumerable.Range(DieWiseReport.FirstRow, 60).Single(i => layout.Text(i, 0) == "Total");
            Assert.Equal((q.Casting, q.Cr + q.Cram), ((long?)N(layout, total, 2), L(N(layout, total, DieWiseReport.OverallAt)))); seen.Add($"{name}, by machine, cavity and defect");

            // the analysis: the dashboard card beside its own figure of the days with recorded production
            var set = Stored(Analysed(mine)); var loss = AnalysisCalculator.CastingLoss(set, set.Bundle.PeriodFrom, set.Bundle.PeriodTo);
            Same($"{name}, dashboard card", [("Plant rejection", loss.PlantRejects, loss.PlantProduction, Two(loss.PlantRate)), ("Consolidated CR", loss.Cr, loss.PlantProduction, Two(loss.PlantCrRate))], controls);
            Assert.Equal(plant.Rejects, AnalysisCalculator.ModelDefect(set, set.Bundle.PeriodFrom, set.Bundle.PeriodTo, null, null, "count") is var defects ? defects.TotalRejects + defects.ExcludedWarmUp : 0);
            static decimal? Two(double? v) => v is double d ? Math.Round((decimal)d * 100, 2, MidpointRounding.AwayFromZero) : null;
        }

        // both layouts of the DPR, read back from their files
        var catalogue = DprLayout.FromOptions(Catalogue); var month = RegisterDpr.Build(Month, facts, facts.Select(f => f.ProductionDate).ToHashSet(), new HashSet<int> { 1 }, new HashSet<int> { 2 }, id => id is int m ? Models.Single(x => x.Id == m).ModelName : RegisterDpr.NoModel);
        foreach (var profile in new[] { DprProfile.Earlier, DprProfile.StageWise })
        {
            var (file, _, problems) = DprWorkbook.Write(month, catalogue, "Synthetic example. Not plant figures.", profile: profile); Assert.Empty(problems);
            var back = DprWorkbook.Read(Xlsx.Read(new MemoryStream(file)), catalogue).Days;
            long made = back.Sum(d => d.GdcProduction ?? 0), actual = back.Sum(d => d.MachiningProduction ?? 0), mr = back.Sum(d => (long)(d.Mr ?? 0)), cram = back.Sum(d => (long)(d.CramRecorded ?? (d.CramMachining ?? 0) + (d.CramPt ?? 0) + (d.CramFinal ?? 0)));
            var cr = back.Sum(d => (long)(d.CrRecorded ?? (d.WarmUp ?? 0) + (d.CastingDefects ?? 0)));
            Same($"DPR, {profile.Version}", [("Consolidated CR", cr, made, PlantRates.Percent(cr, made)), ("Actual MR", mr, actual, PlantRates.Percent(mr, actual)), ("Overall CRAM", cram, actual, PlantRates.Percent(cram, actual)),
                ("Plant rejection", cr + mr + cram, made, PlantRates.Percent(cr + mr + cram, made))], MonthControls);
        }
        Assert.Equal(2 * (2 + 6 + 1 + 5 + 1 + 1) + 2, seen.Count);
    }

    [Fact]
    public void R128_W6_the_figure_of_the_days_with_production_differs_by_thirteen_wheels_and_each_is_named()
    {
        var (all, stage) = Bookings(); var r = Report(all, stage, null);
        var titles = Table(r, "Which percentage is which").Rows;
        Assert.Equal(new object?[] { "Official rejection percentage", 1119L, 26142L, 4.28m }, titles[0].Take(4)); Assert.Equal(new object?[] { "Rejection percentage on days with recorded production", 1106L, 26142L, 4.23m }, titles[1].Take(4));
        Assert.Equal(13L, titles[3][1]);
        // the thirteen are the bookings listed with that reason, each with its own day and its own number
        var listed = Table(r, "Rejects outside the analysis rate").Rows.Where(x => !Equals(x[6], "Warm-up shown apart")).ToArray();
        Assert.Equal(13, listed.Sum(x => L(x[5]))); Assert.Equal(13, listed.Select(x => x[7]).Distinct().Count());
        foreach (var x in listed) { var s = all.Single(s => s.SubmissionId.ToString() == (string)x[7]!); Assert.Equal((s.ProductionDate.ToString("yyyy-MM-dd"), s.ShiftCode), ((string)x[0]!, (string)x[1]!)); }
        Assert.Equal(listed.Select(x => x[7]).Order(), Table(r, "Rejects on days without a count").Rows.Select(x => x[7]).Order());
        // and the comparison says "different days" only where such a booking exists or the production differs, not for warm-up alone
        foreach (var x in Table(r, "Rate comparison").Rows)
        {
            var apart = Table(r, "Rejects outside the analysis rate").Rows.Where(l => Equals(l[2], x[0]) && ((string)l[3]!).StartsWith(x[1] + " /")).ToArray();
            Assert.Equal((L(x[8]), L(x[9])), (apart.Sum(l => L(l[5])), (long)apart.Where(l => !Equals(l[6], "Warm-up shown apart")).Select(l => l[0]).Distinct().Count()));
            Assert.Equal(!Equals(x[3], x[6]) || apart.Any(l => !Equals(l[6], "Warm-up shown apart")) ? "Different days" : apart.Length > 0 ? "Warm-up shown apart" : "Matched", x[10]);
        }
    }

    // The worked example of the formulas: 200 machined, 10 booked at machining of which 4 are setting.
    [Fact]
    public void R128_W6_setting_is_deducted_once_in_every_output()
    {
        var (all, stage) = Small(P(Stages.Machining, 200), R(Stages.Machining, RejectCategory.Setting, 4), R(Stages.Machining, RejectCategory.MR, 6)); var r = Report(all, stage, null); var facts = PostedView.ResolveStages(all).ToArray();
        object?[] Row(string m) => Table(r, ManagementReport.Calculation).Rows.Single(x => Equals(x[1], m));
        Assert.Equal([200L, 4L, 196L, 10L, 6L], new[] { "Gross production", "Setting", "Actual production", "MR including setting", "Actual MR" }.Select(m => L(Row(m)[2]))); Assert.Equal(3.06m, Row("Actual MR")[4]);
        Assert.Equal(new object?[] { 200L, 10L, 4L, 196L, 6L, 190L, 3.06m }, Table(r, "Machining balance").Rows[0]);
        Assert.Equal((6, 196L, 3.06m), RegisterRates.Period(facts, new HashSet<int> { 1 }, new HashSet<int> { 2 }).Where(x => x.Name == "MR").Select(x => (x.Rejects, x.Production!.Value, x.Rate!.Value)).Single());
        var day = Analysed(facts).Register.Single(); Assert.Equal((196, 6), (day.MachiningProduction, day.MrRegister));
    }

    // ---- small months: one entry list, each entry its own day, shift, model, cavity and machine
    static (string Stage, string Kind, RegisterPayload Payload, int Day, string Shift) P(string stage, int? n, int day = 1, string shift = "S1", int? model = 1, int? die = 11, int machine = 0) =>
        (stage, RegisterKinds.Production, new() { MachineId = machine > 0 ? machine : stage == Stages.Gdc ? 1 : 5, ModelId = model, DieId = stage == Stages.Gdc ? die : null, CastingCell = stage == Stages.Gdc ? "CELL 1" : null, Produced = n, GrossMachining = stage == Stages.Machining ? true : null }, day, shift);
    static (string Stage, string Kind, RegisterPayload Payload, int Day, string Shift) R(string stage, string category, int n, int day = 1, string shift = "S1", int? model = 1, int? die = 11, int machine = 0) =>
        (stage, RegisterKinds.Rejection, new() { MachineId = machine > 0 ? machine : stage == Stages.Gdc ? 1 : stage == Stages.Machining ? 5 : null, ModelId = model, DieId = die, CastingCell = stage == Stages.Gdc ? "CELL 1" : null, Quantity = n, Category = category, DetectionStage = stage, Defect = category == RejectCategory.WarmUp ? null : "SYN" }, day, shift);
    static (Submission[] All, Dictionary<Guid, string> Stage) Small(params (string Stage, string Kind, RegisterPayload Payload, int Day, string Shift)[] entries)
    {
        var all = entries.Select((e, i) => New(i + 1, e.Stage, e.Kind, e.Payload, e.Day, e.Shift)).ToArray(); return (all, all.ToDictionary(s => s.SubmissionId, s => s.StationCode));
    }
    static Submission New(int n, string stage, string kind, RegisterPayload p, int day, string shift, string status = SubmissionStatus.Approved, DateTime? at = null, Guid? amends = null, bool reversal = false)
    {
        var made = new DateTime(2036, 9, day, 4, 0, n % 60, DateTimeKind.Utc); var ok = status == SubmissionStatus.Approved;
        return new() { SubmissionId = new Guid(n, 128, 0, 0, 0, 0, 0, 0, 0, 0, 1), Kind = kind, StationCode = stage, ShopId = stage == Stages.Gdc ? 1 : 2, ProductionDate = new(2036, 9, day), ShiftCode = shift, CreatedAt = made, CreatedBy = 1, AmendsSubmissionId = amends, IsReversal = reversal,
            Reason = amends == null ? null : "synthetic", Status = status, ApprovedVersion = ok ? 1 : null, ApprovedAt = ok ? at ?? made.AddHours(3) : null, ApprovedBy = ok ? 9 : null, Versions = [new(1, p, 1, made, null)] };
    }

    public static readonly string[] Cases = ["in order", "warm-up only apart", "casting count missing", "machining count missing", "confirmed zero", "setting above gross", "gross equals setting", "two counts", "conflicting casting counts", "conflicting machining counts",
        "reject without production", "production next shift", "production next day", "month end", "unknown model", "unknown cavity", "unknown machine"];
    static (string Stage, string Kind, RegisterPayload Payload, int Day, string Shift)[] Case(string name)
    {
        (string, string, RegisterPayload, int, string)[] good = [P(Stages.Gdc, 500), P(Stages.Machining, 300), R(Stages.Gdc, RejectCategory.Casting, 5), R(Stages.Machining, RejectCategory.Setting, 4), R(Stages.Machining, RejectCategory.MR, 6), R(Stages.Final, RejectCategory.CRAM, 2)];
        return name switch
        {
            "in order" => good,
            "warm-up only apart" => [.. good, R(Stages.Gdc, RejectCategory.WarmUp, 3)],
            "casting count missing" => [.. good, P(Stages.Gdc, null, 2), R(Stages.Gdc, RejectCategory.Casting, 1, 2)],
            "machining count missing" => [.. good, P(Stages.Machining, null, 2), R(Stages.Machining, RejectCategory.MR, 1, 2)],
            "confirmed zero" => [.. good, P(Stages.Machining, 0, 2), R(Stages.Machining, RejectCategory.MR, 1, 2)],
            "setting above gross" => [.. good, P(Stages.Machining, 3, 2), R(Stages.Machining, RejectCategory.Setting, 5, 2)],
            "gross equals setting" => [.. good, P(Stages.Machining, 5, 2), R(Stages.Machining, RejectCategory.Setting, 5, 2), R(Stages.Machining, RejectCategory.MR, 1, 2)],
            "two counts" => [.. good, P(Stages.Machining, 100), P(Stages.Gdc, 50)],
            "conflicting casting counts" => [.. good, P(Stages.Gdc, 0, die: 12)],
            "conflicting machining counts" => [.. good, P(Stages.Machining, 0, model: 2)],
            "reject without production" => [.. good, R(Stages.Machining, RejectCategory.MR, 1, 2)],
            "production next shift" => [.. good, R(Stages.Gdc, RejectCategory.Casting, 1, 2, "S1"), P(Stages.Gdc, 80, 2, "S2")],
            "production next day" => [.. good, R(Stages.Gdc, RejectCategory.Casting, 1, 2), P(Stages.Gdc, 80, 3)],
            "month end" => [.. good, R(Stages.Machining, RejectCategory.MR, 1, 30, "S2")],
            "unknown model" => [.. good, R(Stages.Final, RejectCategory.CRAM, 1, model: 77)],
            "unknown cavity" => [.. good, R(Stages.Gdc, RejectCategory.Casting, 1, die: 77)],
            "unknown machine" => [.. good, P(Stages.Machining, 40, machine: 77), R(Stages.Machining, RejectCategory.MR, 1, machine: 77)],
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    // W6 boundary cases and W7: no reject is ever lost, no gap gives 0%, nothing moves to another day, and one word is used for one state in every table.
    [Fact]
    public void R128_W7_the_summary_the_tables_and_the_workbook_agree_in_every_case()
    {
        foreach (var name in Cases)
        {
            var entries = Case(name); var (all, stage) = Small(entries); var facts = PostedView.ResolveStages(all).ToArray(); var r = Report(all, stage, null);
            string State(string check) => (string)Table(r, "Data completeness").Rows.Single(x => Equals(x[0], check))[1]!;
            object?[] Row(string m) => Table(r, ManagementReport.Calculation).Rows.Single(x => Equals(x[1], m));
            long Booked(params string[] c) => entries.Where(e => e.Kind == RegisterKinds.Rejection && c.Contains(e.Payload.Category)).Sum(e => (long)e.Payload.Quantity!);
            var plant = Booked(RejectCategory.WarmUp, RejectCategory.Casting, RejectCategory.MR, RejectCategory.CRAM);
            Assert.Equal((name, plant), (name, L(Row("Plant rejection")[2]))); Assert.Equal((name, Booked(RejectCategory.MR)), (name, L(Row("Actual MR")[2])));   // CRAM is never in it
            // each reject on the day it was found, in the day groups and in the analysis alike
            foreach (var day in entries.Where(e => e.Kind == RegisterKinds.Rejection && RejectCategory.CountsAsRejection(e.Payload.Category)).GroupBy(e => e.Day))
            {
                var label = $"2036-09-{day.Key:00}";
                Assert.Equal((name, label, day.Sum(e => (long)e.Payload.Quantity!)), (name, label, L(Table(r, "Casting and plant rejection by group").Rows.Single(x => Equals(x[0], "Day") && Equals(x[1], label))[10])));
            }
            // no usable count: no rate, never 0%
            foreach (var x in Table(r, ManagementReport.Calculation).Rows.Where(x => x[3] is null or 0L && x[0] is "Casting" or "Machining" or "CRAM" or "Overall")) Assert.Null(x[4]);

            var gaps = new[] { "Missing production", "Check deductions", "Rejects at zero", "Conflicting counts", "Mixed basis", "No count on some days", "Rejects above casting", "Mapping pending" };
            var words = r.Tables.SelectMany(t => t.Breakdown.Prepend(t)).Where(t => t.Name is not ("Period trends" or "Executive summary" or "Comparison inputs" or "Data completeness" or "Downstream link review"))
                .SelectMany(t => t.Columns.Select((c, i) => (c, i)).Where(x => x.c is "Coverage" or "Check").SelectMany(x => t.Rows.Where(row => !row.Contains("Machine link pending")).Select(row => (t.Name, Word: row[x.i] as string ?? "")))).Where(x => gaps.Any(x.Word.Contains)).ToArray();
            var ordered = name is "in order" or "warm-up only apart" or "two counts";
            Assert.True(ordered == (words.Length == 0), $"{name}: {string.Join("; ", words.Take(4))}");
            Assert.Equal((name, ordered ? "Clear" : "Review required"), (name, State("Exceptions")));
            // a production total is not "Recorded" while the summary calls the same production incomplete, and only a missing count is called so
            foreach (var (total, check) in new[] { ("Casting production", "Casting production"), ("Actual production", "Production") })
                { if (State(check) == "Incomplete") Assert.True((string?)Row(total)[6] != "Recorded", $"{name}: {total}"); }
            Assert.Equal((name, words.Any(w => w.Name == "Production checks" && w.Word.Contains("Missing production"))), (name, State("Production") == "Incomplete"));
            // two counts that contradict each other are called so by the cavity table too
            var conflict = name == "conflicting casting counts";
            Assert.Equal((name, conflict, conflict), (name, Table(r, "Stage performance").Rows.Any(x => Equals(x[0], Stages.Gdc) && ((string)x[5]!).Contains("Conflicting counts")), Table(r, ManagementReport.DieWise).Rows.Any(x => ((string)x[8]!).Contains("Conflicting counts"))));
            // the workbook says the same words
            var book = Xlsx.Read(new MemoryStream(r.Workbook())); var text = book.SheetNames.Where(s => s is "Executive summary" || s.StartsWith("D ")).Select(book.Sheet).SelectMany(s => Enumerable.Range(0, 60).Select(i => (s.Text(i, 0), s.Text(i, 1)))).ToHashSet();
            foreach (var x in Table(r, "Data completeness").Rows) Assert.Contains(((string)x[0]!, (string)x[1]!), text);
        }
    }

    // W6: late approval, correction, removal, returned booking and corrected production. Each decision replaces the value before it, once.
    [Fact]
    public void R128_W6_later_decisions_replace_the_earlier_value_in_every_output()
    {
        var gdc = New(1, Stages.Gdc, RegisterKinds.Production, P(Stages.Gdc, 1000).Payload, 1, "S1"); var mr = New(2, Stages.Machining, RegisterKinds.Rejection, R(Stages.Machining, RejectCategory.MR, 10).Payload, 1, "S1"); var mc = New(3, Stages.Machining, RegisterKinds.Production, P(Stages.Machining, 500).Payload, 1, "S1");
        var lost = New(4, Stages.Gdc, RegisterKinds.Rejection, R(Stages.Gdc, RejectCategory.Casting, 7).Payload, 1, "S1"); Submission[] basis = [gdc, mr, mc, lost];
        Submission[] all = [.. basis, New(5, Stages.Machining, RegisterKinds.Rejection, mr.Versions[0].Payload with { Quantity = 4 }, 1, "S1", at: Baseline.AddHours(1), amends: mr.SubmissionId),   // 10 becomes 4
            New(6, Stages.Gdc, RegisterKinds.Rejection, lost.Versions[0].Payload, 1, "S1", at: Baseline.AddHours(2), amends: lost.SubmissionId, reversal: true),                                                   // 7 becomes 0
            New(7, Stages.Machining, RegisterKinds.Production, mc.Versions[0].Payload with { Produced = 400 }, 1, "S1", at: Baseline.AddHours(3), amends: mc.SubmissionId),                                        // 500 becomes 400
            New(8, Stages.Final, RegisterKinds.Rejection, R(Stages.Final, RejectCategory.CRAM, 3).Payload, 1, "S1", at: Baseline.AddHours(4)),                                                                    // approved late
            New(9, Stages.Machining, RegisterKinds.Rejection, R(Stages.Machining, RejectCategory.MR, 50).Payload, 1, "S1", SubmissionStatus.Returned)];                                                            // in no figure
        var stage = all.ToDictionary(s => s.SubmissionId, s => s.StationCode); var facts = PostedView.ResolveStages(all).ToArray(); var r = Report(all, stage, null);
        var q = PlantRates.Of(facts, f => stage[f.SubmissionId]); Assert.Equal((1000L, 400L, 0L, 4L, 3L, 7L), (q.Casting, q.Machining, q.Cr, q.Mr, q.Cram, q.Plant));
        var moved = Table(r, "Official figures: reported and revised").Rows.ToDictionary(x => (string)x[0]!);
        Assert.Equal(new object?[] { 17L, -10L, 7L, 1000L, 1000L, 1.70m, 0.70m }, moved["Plant rejection"].Skip(1).Take(7)); Assert.Equal(new object?[] { 10L, -6L, 4L, 500L, 400L, 2.00m, 1.00m }, moved["Actual MR"].Skip(1).Take(7));
        // each decision: before and after, the rate it moved, the original booking
        var steps = Table(r, "Effect of each approval on the official rate").Rows;
        Assert.Equal([(10L, 4L, -6L, 2.00m, 0.80m), (7L, 0L, -7L, 0.70m, 0.00m), (500L, 400L, -100L, 0.80m, 1.00m), (0L, 3L, 3L, 0.00m, 0.75m)], steps.Select(x => (L(x[5]), L(x[6]), L(x[7]), (decimal)x[9]!, (decimal)x[10]!)));
        Assert.Equal([(1.70m, 1.10m), (1.10m, 0.40m), (0.40m, 0.40m), (0.40m, 0.70m)], steps.Select(x => ((decimal)x[11]!, (decimal)x[12]!)));
        Assert.Equal([mr.SubmissionId, lost.SubmissionId, mc.SubmissionId, all[7].SubmissionId], steps.Select(x => Guid.Parse((string)x[15]!)));
        Assert.Equal("Matched", Table(r, "Official adjustment check").Rows[0][1]);
        Assert.Equal((7L, 1000L), AnalysisCalculator.CastingLoss(Stored(Analysed(facts)), new(2036, 9, 1), new(2036, 9, 1)) is var card ? (card.PlantRejects, card.PlantProduction) : default);
        // a rework result, whenever it is given, changes no rate
        var rework = New(20, Stages.Machining, RegisterKinds.Rework, new() { ModelId = 1, DieId = 11, ReworkStage = "MC", ReworkOperation = "SYN", Operations = 5 }, 1, "S1") with { Decisions = [new(1, Decisions.ReworkFail, 1, Baseline.AddDays(40), "synthetic", null, null)] };
        Submission[] more = [.. all, rework]; stage[rework.SubmissionId] = Stages.Machining;
        Assert.Equal(q, PlantRates.Of(PostedView.ResolveStages(more), f => stage[f.SubmissionId]));
        Assert.Equal(JsonSerializer.Serialize(Table(r, ManagementReport.Calculation).Rows), JsonSerializer.Serialize(Table(Report(more, stage, null), ManagementReport.Calculation).Rows));
    }
}
