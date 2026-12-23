using System.Numerics;
using Quality.Core.Analysis;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R124. An independent calculator for the register's figures. It works on plain bookings (stage, day, shift, machine, model, cavity,
/// quantity, what was corrected or reversed) and on whole numbers only, and shares no rule, rate or rounding with the code under test.
/// Every combination is drawn from a fixed seed, so a failure names a case that can be run again.</summary>
public class RegisterR124OracleTests
{
    const int Cases = 1500, Seed = 124;
    sealed record Booking(string Stage, string What, int Day, string Shift, int Machine, int Model, int Die, int Quantity, int? Corrected, bool Reversed)
    {
        public bool InForce => !Reversed;
        public int Units => Corrected ?? Quantity;
    }
    sealed class Draw(ulong state)   // SplitMix64: the same numbers on every machine and runtime
    {
        public int To(int n) { state += 0x9E3779B97F4A7C15; var z = state; z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9; z = (z ^ (z >> 27)) * 0x94D049BB133111EB; return (int)((z ^ (z >> 31)) % (ulong)n); }
    }

    static readonly ModelInfo[] Models = [new(1, "SYN-A", true, [new(11, 1, "1", true), new(12, 1, "2", true)]), new(2, "SYN-B", true, [new(21, 2, "1", true), new(22, 2, "2", true)]), new(3, "SYN-C", true, [new(31, 3, "1", true)])];
    static readonly Dictionary<int, string> Machines = new() { { 1, "SYN-M1" }, { 2, "SYN-M2" }, { 3, "SYN-M3" } };
    static string Customer(int model) => model == 3 ? "SYN-Y" : "SYN-X";   // two models share a customer
    static readonly int[] Sizes = [0, 1, 2, 4, 5, 10, 99, 100, 196, 200, 333, 1000, 30000, 1_000_000];

    static List<Booking> Case(Draw d)
    {
        var list = new List<Booking>();
        int Die(int model) => model * 10 + 1 + (model == 3 ? 0 : d.To(2));
        for (int n = 2 + d.To(14); n > 0; n--)
        {
            int model = 1 + d.To(3), pick = d.To(10), day = d.To(4) switch { 0 => 1, 1 => 15, 2 => 29, _ => 30 };
            var (stage, what) = pick switch { < 2 => ("GDC", "Made"), < 5 => ("MC", "Made"), 5 => ("MC", "MR"), 6 => ("MC", "Setting"), 7 => ("MC", "CRAM"),
                8 => ("GDC", d.To(2) == 0 ? "Casting" : "WarmUp"), _ => (new[] { "PO", "PT", "FI" }[d.To(3)], "CRAM") };
            int Units() => what == "Made" ? Sizes[d.To(Sizes.Length)] : 1 + d.To(d.To(4) == 0 ? 250 : 6);
            list.Add(new(stage, what, day, d.To(2) == 0 ? "S1" : "S2", 1 + d.To(3), model, Die(model), Units(), d.To(6) == 0 ? Units() : null, d.To(9) == 0));
        }
        return list;
    }

    static DateOnly Date(int d) => new(2036, 9, d);
    static readonly DateTime T0 = new(2036, 10, 1, 0, 0, 0, DateTimeKind.Utc);
    static IEnumerable<Submission> Submissions(IEnumerable<Booking> bookings)
    {
        foreach (var b in bookings)
        {
            var made = b.What == "Made";
            RegisterPayload P(int n) => new()
            {
                MachineId = b.Stage is "GDC" or "MC" ? b.Machine : null, ModelId = b.Model, DieId = b.Stage == "MC" && made ? null : b.Die, CastingCell = b.Stage == "GDC" ? "SYN-1" : null,
                Produced = made ? n : null, GrossMachining = made && b.Stage == "MC" ? true : null, Quantity = made ? null : n, Category = made ? null : b.What,
                DetectionStage = made ? null : b.Stage, Defect = made ? null : "SYN",
            };
            Submission S(Guid id, Guid? amends, bool reversal, int n, int minute) => new()
            {
                SubmissionId = id, Kind = made ? "Production" : "Rejection", StationCode = b.Stage, ShopId = b.Stage == "GDC" ? 1 : 2, ProductionDate = Date(b.Day), ShiftCode = b.Shift, AmendsSubmissionId = amends,
                IsReversal = reversal, Status = SubmissionStatus.Approved, ApprovedVersion = 1, ApprovedAt = T0.AddMinutes(minute), Versions = [new(1, P(n), 1, T0, null)],
            };
            var root = Guid.NewGuid(); yield return S(root, null, false, b.Quantity, 0);
            var last = root;
            if (b.Corrected is int c) { last = Guid.NewGuid(); yield return S(last, root, false, c, 1); }
            if (b.Reversed) yield return S(Guid.NewGuid(), last, true, b.Units, 2);
        }
    }

    /// <summary>n / d as hundredths of a percent, half away from zero, in whole numbers.</summary>
    static decimal? Percent(long n, long? d) => d is not > 0 ? null : (decimal)((new BigInteger(n) * 20000 + d.Value) / (2 * new BigInteger(d.Value))) / 100m;

    sealed record Line(long Lost, long? Made, decimal? Rate);
    static Line Expected(IReadOnlyCollection<Booking> all, string stage, Func<Booking, bool> mine, bool cavity)
    {
        var use = all.Where(b => b.InForce && mine(b)).ToList();
        long lost = use.Where(b => b.Stage == stage && b.What != "Made" && (stage == "MC" ? b.What == "MR" : b.What != "Setting")).Sum(b => (long)b.Units);
        bool casting = cavity || stage is "GDC" or "PO";
        var counts = use.Where(b => b.What == "Made" && b.Stage == (casting ? "GDC" : "MC")).ToList();
        if (counts.Count == 0) return new(lost, null, null);
        long made = counts.Sum(b => (long)b.Units);
        if (!casting && made > 0) made -= use.Where(b => b.Stage == "MC" && b.What == "Setting").Sum(b => (long)b.Units);
        return made < 0 ? new(lost, null, null) : new(lost, made, Percent(lost, made));
    }

    [Fact]
    public void Fifteen_hundred_combinations_agree_with_an_independent_calculation()
    {
        var draw = new Draw(Seed);
        int figures = 0, corrected = 0, reversed = 0, unavailable = 0, days = 0;
        for (int n = 0; n < Cases; n++)
        {
            var bookings = Case(draw); var use = bookings.Where(b => b.InForce).ToList();
            corrected += bookings.Count(b => b.Corrected != null); reversed += bookings.Count(b => b.Reversed);
            var submissions = Submissions(bookings).ToList(); var stage = submissions.ToDictionary(s => s.SubmissionId, s => s.StationCode);
            var facts = PostedView.Resolve(submissions);
            var machining = facts.Where(f => stage[f.SubmissionId] == "MC").ToArray();
            var report = ManagementReport.Build("2036-09", "S1+S2", true, T0, T0.AddDays(1), machining, [], Models, Machines, m => Customer(m), [], confirmedRules: true);
            report.ApplyConfirmed(facts, stage, Models, Machines, m => Customer(m));
            void Same(Line want, object? lost, object? made, object? rate, string where)
            {
                figures++; if (want.Rate == null) unavailable++;
                Assert.True((want.Lost, want.Made, want.Rate) == ((long)lost!, (long?)made, (decimal?)rate), $"case {n}, {where}: expected {want}, shown {lost} / {made} = {rate}");
            }
            foreach (var row in report.Tables.Single(t => t.Name == "Stage performance").Rows) Same(Expected(use, (string)row[0]!, _ => true, false), row[1], row[2], row[4], $"{row[0]} total");
            foreach (var code in new[] { "GDC", "MC", "PO", "PT", "FI" })
                foreach (var row in report.Tables.SelectMany(t => t.Breakdown).Single(t => t.Name == code + " | Approved counts").Rows)
                {
                    var (group, name) = ((string)row[0]!, (string)row[1]!);
                    if (group == "Machine" && code is not ("GDC" or "MC")) { Assert.Null(row[4]); continue; }   // the machine link is an open plant decision
                    bool Mine(Booking b) => group switch
                    {
                        "Model" => Models.Single(m => m.Id == b.Model).ModelName == name, "Customer" => Customer(b.Model) == name, "Machine" => Machines[b.Machine] == name,
                        "Cavity" => $"{Models.Single(m => m.Id == b.Model).ModelName} / {b.Die % 10}" == name, _ => true
                    };
                    Same(Expected(use, code, Mine, group == "Cavity"), row[2], row[3], row[4], $"{code} {group} {name}");
                }
            // shift, day and month: summed quantities, never an average of rates
            foreach (var row in report.Tables.Single(t => t.Name == "Shift comparison").Rows) Mc(row, b => row[0] is "Total" || b.Shift == (string)row[0]!, $"shift {row[0]}");
            foreach (var row in report.Tables.Single(t => t.Name == "Daily reconciliation").Rows) { days++; Mc(row, b => Date(b.Day).ToString("yyyy-MM-dd") == (string)row[0]!, $"day {row[0]}"); }
            void Mc(object?[] row, Func<Booking, bool> mine, string where)
            {
                var some = use.Where(b => b.Stage == "MC" && mine(b)).ToList();
                var counts = some.Where(b => b.What == "Made").ToList();
                Assert.True((counts.Count == 0 ? null : counts.Sum(b => (long)b.Units)) == (long?)row[1], $"case {n}, {where}: gross {row[1]}");
                Assert.True(some.Where(b => b.What == "Setting").Sum(b => (long)b.Units) == (long)row[2]!, $"case {n}, {where}: setting {row[2]}");
                var want = Expected(use, "MC", mine, false); figures++;
                Assert.True((want.Lost, want.Rate) == ((long)row[3]!, (decimal?)row[4]), $"case {n}, {where}: expected {want}, shown {row[3]} = {row[4]}");
            }
            // the DPR day: casting, CR, net machining, MR, CRAM by the stage that found it
            foreach (var d in RegisterDpr.Build("2036-09", facts, Enumerable.Range(1, 30).Select(Date).ToHashSet(), new HashSet<int> { 1 }, new HashSet<int> { 2 }, id => Models.Single(m => m.Id == id).ModelName).Days)
            {
                var day = use.Where(b => Date(b.Day) == d.Date).ToList(); long Sum(string s, params string[] what) => day.Where(b => b.Stage == s && what.Contains(b.What)).Sum(b => (long)b.Units);
                Assert.Equal((Expected(use, "GDC", b => Date(b.Day) == d.Date, false).Made, Sum("GDC", "Casting") + Sum("GDC", "WarmUp")), (d.GdcProduction, (long)(d.Cr ?? 0)));
                Assert.Equal((Expected(use, "MC", b => Date(b.Day) == d.Date, false).Made, Sum("MC", "MR"), Sum("MC", "Setting")), (d.MachiningProduction, (long)(d.Mr ?? 0), (long)(d.SettingUsage ?? 0)));
                Assert.Equal((Sum("MC", "CRAM"), Sum("PT", "CRAM"), Sum("FI", "CRAM")), ((long)(d.CramMachining ?? 0), (long)(d.CramPt ?? 0), (long)(d.CramFinal ?? 0)));
            }
        }
        // the draw really holds what it is meant to hold
        Assert.True(figures > 50_000 && days > 2_000 && corrected > 1_000 && reversed > 1_000 && unavailable > 5_000, $"{figures} figures, {days} days, {corrected} corrected, {reversed} reversed, {unavailable} unavailable");
    }

    /// <summary>The published month against the same bookings: each PT and FI defect is rated on the model's machining less setting, over the days
    /// that model was machined, and the days left out are the days without a count. A lost count is never a deduction of rejects.</summary>
    [Fact]
    public void Published_PT_and_FI_rates_agree_with_an_independent_calculation()
    {
        var draw = new Draw(Seed + 1); int rated = 0, leftOut = 0, none = 0;
        for (int n = 0; n < 1200; n++)
        {
            var bookings = Case(draw).Concat(Case(draw)).ToList(); var use = bookings.Where(b => b.InForce).ToList();
            var facts = PostedView.Resolve(Submissions(bookings)); if (facts.Count == 0) continue;
            var month = RegisterDpr.Build("2036-09", facts, Enumerable.Range(1, 30).Select(Date).ToHashSet(), new HashSet<int> { 1 }, new HashSet<int> { 2 }, id => Models.Single(m => m.Id == id).ModelName);
            var bundle = RegisterAnalysis.Bundle(month, ["CNC", "GDC"], "Synthetic register");
            var rows = AnalysisCalculator.ModelDefect(new StoredAnalysisDataset(Guid.Empty, bundle, default, 1, new Dictionary<string, int>()), Date(1), Date(30), null, null, "rate").Rows;
            foreach (var row in rows.Where(r => r.Stage is AnalysisStages.Pt or AnalysisStages.Final))
            {
                var code = row.Stage == AnalysisStages.Pt ? "PT" : "FI"; var model = Models.Single(m => m.ModelName == row.Model).Id;
                long made = 0, lost = 0, missed = 0;
                foreach (var day in Enumerable.Range(1, 30))
                {
                    var actual = Expected(use, "MC", b => b.Model == model && b.Day == day, false).Made;
                    var found = use.Where(b => b.Stage == code && b.Model == model && b.Day == day && b.What == "CRAM").Sum(b => (long)b.Units);
                    if (actual == null) { missed += found; continue; }
                    made += actual.Value; lost += found;
                }
                bool rate = made > 0 && lost > 0;
                Assert.True(rate == row.Rate.HasValue, $"case {n} {code} {row.Model}: {lost} / {made}, shown {row.Rate}");
                if (!rate) { none++; continue; }
                Assert.Equal((made, lost, missed), (row.Denominator ?? -1, (long)row.RateNumerator, (long)row.ExcludedFromRate)); Assert.Equal((double)lost / made, row.Rate!.Value, 12);
                rated++; if (missed > 0) leftOut++;
            }
        }
        Assert.True(rated > 200 && leftOut > 20 && none > 100, $"{rated} rated, {leftOut} with rejects left out, {none} without a rate");
    }
}
