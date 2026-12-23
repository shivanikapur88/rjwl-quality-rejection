namespace Quality.Core.Register;

/// <summary>
/// R125. The management report and the defect analysis rate the same rejects by two rules, and both stay as they are:
/// the management report counts every approved reject over the period's production, on the day it was found; the analysis counts a
/// model's rejects only on days with a production count of that model. This puts both beside each other for each stage and model, and
/// names every booking that makes them differ. It never moves a reject to another day. What a day without production means for the
/// plant's own rate, and at the month end, is still the plant's decision.
/// </summary>
public sealed partial record ManagementReport
{
    private static readonly string[] Gaps = ["Missing production", "Check deductions", "Rejects at zero", "Conflicting counts", "Mixed basis"];
    private static bool IsGap(string s) => Gaps.Any(g => s.Contains(g, StringComparison.Ordinal));

    // Earlier periods and the baseline have their own state. They say nothing about the selected month.
    private bool ShowsGap() => Tables.SelectMany(t => t.Breakdown.Prepend(t))
        .Where(t => t.Name is not ("Period trends" or "Executive summary" or "Comparison inputs"))
        .Any(t => t.Columns.Select((c, i) => (c, i)).Where(x => x.c is "Coverage" or "Check")
            .Any(x => t.Rows.Any(r => r[x.i] is string s && IsGap(s))));

    private static string Completeness(IReadOnlyCollection<string> states) =>
        states.Any(s => s.Contains("Missing production", StringComparison.Ordinal)) ? "Incomplete" : states.Any(IsGap) ? "Review required" : "Recorded";

    private static void CompareRates(ManagementTable target, IReadOnlyCollection<PostedFact> facts, PostedFact[] casting, PostedFact[] machining,
        PostedFact[] setup, Func<RegisterPayload, string> model, Func<RegisterPayload, string> cavity)
    {
        var table = target.Detail("Rate comparison", "Stage", "Model", "Rejects", "Production", "Rate %", "Rejects on counted days",
            "Production on those days", "Counted-day rate %", "Rejects left out", "Days left out", "Comparison");
        var left = target.Detail("Rejects outside the analysis rate", "Day", "Shift", "Stage", "Model / cavity", "Category", "Quantity", "Reason", "Booking");
        static long Sum(IEnumerable<PostedFact> rows) => rows.Sum(f => (long)(f.Payload.Quantity ?? 0));
        static decimal? Percent(long n, long? d) => d > 0 ? Math.Round(100m * n / d.Value, 2, MidpointRounding.AwayFromZero) : null;
        // The analysis has one quantity for each model and day. A day whose setting exceeds its count has none.
        static Dictionary<int, Dictionary<DateOnly, long>> Daily(PostedFact[] counts, PostedFact[] setting)
        {
            var used = setting.ToLookup(f => (f.Payload.ModelId, f.ProductionDate));
            return counts.Where(f => f.Payload.ModelId != null).GroupBy(f => f.Payload.ModelId!.Value).ToDictionary(g => g.Key, g => g.GroupBy(f => f.ProductionDate)
                .Select(d => (d.Key, Net: ProductionRules.Net(d, used[(g.Key, d.Key)]))).Where(d => d.Net != null).ToDictionary(d => d.Key, d => d.Net!.Value));
        }
        var cast = Daily(casting, []); var machined = Daily(machining, setup);
        var castAll = casting.ToLookup(f => f.Payload.ModelId); var machinedAll = machining.ToLookup(f => f.Payload.ModelId); var setAll = setup.ToLookup(f => f.Payload.ModelId);
        foreach (var code in new[] { Stages.Gdc, Stages.Machining, Stages.PostOps, Stages.PreTreatment, Stages.Final })
        {
            bool onCasting = code is Stages.Gdc or Stages.PostOps;
            foreach (var g in facts.Where(f => f.Kind == RegisterKinds.Rejection && f.Payload.DetectionStage == code && f.Payload.ModelId != null &&
                (code == Stages.Machining ? f.Payload.Category == RejectCategory.MR : RejectCategory.CountsAsRejection(f.Payload.Category)))
                .GroupBy(f => f.Payload.ModelId!.Value).OrderBy(g => model(g.First().Payload), StringComparer.Ordinal).ThenBy(g => g.Key))
            {
                var days = (onCasting ? cast : machined).GetValueOrDefault(g.Key) ?? [];
                var all = (onCasting ? castAll : machinedAll)[g.Key].ToArray();
                var total = ProductionRules.Net(all, onCasting ? [] : setAll[g.Key]);
                bool WarmUp(PostedFact f) => f.Payload.Category == RejectCategory.WarmUp;
                var apart = g.Where(f => WarmUp(f) || !days.ContainsKey(f.ProductionDate)).OrderBy(f => f.ProductionDate).ThenBy(f => f.ShiftCode, StringComparer.Ordinal).ThenBy(f => f.SubmissionId).ToArray();
                long lost = Sum(g), without = Sum(apart), counted = lost - without; long? made = days.Count == 0 ? null : days.Values.Sum();
                // As the analysis: when every reject is on a day without a count there is no rate, never 0%.
                table.Rows.Add([code, model(g.First().Payload), lost, total, Percent(lost, total), counted, made, counted == 0 && without > 0 ? null : Percent(counted, made),
                    without, apart.Select(f => f.ProductionDate).Distinct().Count(), without == 0 && total == made ? "Matched" : "Different days"]);
                foreach (var f in apart)
                    left.Rows.Add([f.ProductionDate.ToString("yyyy-MM-dd"), f.ShiftCode, code, cavity(f.Payload), f.Payload.Category, f.Payload.Quantity,
                        WarmUp(f) ? "Warm-up shown apart" : "No count that day", f.SubmissionId.ToString()]);
            }
        }
    }
}
