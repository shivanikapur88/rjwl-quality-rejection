namespace Quality.Core.Register;

/// <summary>
/// R125. The management report and the defect analysis rate the same rejects by two rules, and both stay as they are:
/// the management report counts every approved reject over the period's production, on the day it was found; the analysis counts a
/// model's rejects only on days with a production count of that model. This puts both beside each other for each stage and model, and
/// names every booking that makes them differ. It never moves a reject to another day. What a day without production means for the
/// plant's own rate, and at the month end, is still the plant's decision.
/// R126 (Astra R125 M2, L1): such a day is said in the same words at all five stages, in the stage's coverage and in the executive
/// summary, with the bookings. It is a warning only: no quantity, production or percentage changes.
/// </summary>
public sealed partial record ManagementReport
{
    private static readonly string[] Gaps = ["Missing production", "Check deductions", "Rejects at zero", "Conflicting counts", "Mixed basis", MissingDay];
    /// <summary>A stage has rejects of a model on a day without a usable production count of that model.</summary>
    internal const string MissingDay = "No count on some days";
    /// <summary>The most bookings the executive summary names. The full list is always in "Rejects outside the analysis rate".</summary>
    public const int MissingDayShown = 20;

    // A state that already says why the day has no usable count is left as it is.
    private static string WithMissingDay(string status) => new[] { "Missing production", "Check deductions", "Rejects at zero", "Mixed basis" }.Any(s => status.Contains(s, StringComparison.Ordinal)) ? status
        : status is "Recorded" or "Period comparison" ? MissingDay : status + " · " + MissingDay;

    /// <summary>The production of each model and day, one quantity each, as the analysis has it. A day whose setting exceeds its count, or whose
    /// counts are on two bases, has none.</summary>
    private static Dictionary<int, Dictionary<DateOnly, long>> DailyProduction(PostedFact[] counts, PostedFact[] setting)
    {
        var used = setting.ToLookup(f => (f.Payload.ModelId, f.ProductionDate));
        return counts.Where(f => f.Payload.ModelId != null).GroupBy(f => f.Payload.ModelId!.Value).ToDictionary(g => g.Key, g => g.GroupBy(f => f.ProductionDate)
            .Select(d => (d.Key, Net: ProductionRules.Net(d, used[(g.Key, d.Key)]))).Where(d => d.Net != null).ToDictionary(d => d.Key, d => d.Net!.Value));
    }

    private void NameMissingDays(ManagementTable left, bool anyReject)
    {
        var all = left.Rows.Where(r => r[6] is not "Warm-up shown apart").OrderBy(r => r[0] as string, StringComparer.Ordinal).ToArray();
        foreach (var completeness in Section("Executive summary").Breakdown.Where(t => t.Name == "Data completeness"))
            completeness.Rows.Insert(3, ["Production on reject days", !anyReject ? "No entries" : all.Length > 0 ? "Incomplete" : "Recorded"]);
        var named = Section("Executive summary").Detail("Rejects on days without a count", [.. left.Columns]);
        named.Rows.AddRange(all.Take(MissingDayShown));
        if (all.Length > MissingDayShown)
            named.Rows.Add([null, null, null, null, null, all.Skip(MissingDayShown).Sum(r => Convert.ToInt64(r[5] ?? 0)),
                $"{all.Length - MissingDayShown} more bookings. See Rejects outside the analysis rate.", null]);
    }
    // R127: one test of which rejects a stage's rate holds. CRAM found at machining is never part of the MR rate.
    private static bool IsAt(PostedFact f, string code) => f.Kind == RegisterKinds.Rejection && (code == PlantRates.MachiningCram ? f.Payload is { DetectionStage: Stages.Machining, Category: RejectCategory.CRAM } :
        f.Payload.DetectionStage == code && (code == Stages.Machining ? f.Payload.Category == RejectCategory.MR : RejectCategory.CountsAsRejection(f.Payload.Category)));
    private static bool IsGap(string s) => Gaps.Append(DieWiseReport.Above).Any(g => s.Contains(g, StringComparison.Ordinal));

    // Earlier periods and the baseline have their own state. They say nothing about the selected month.
    private bool ShowsGap(bool decided) => Tables.SelectMany(t => t.Breakdown.Prepend(t))
        .Where(t => t.Name is not ("Period trends" or "Executive summary" or "Comparison inputs"))
        .Any(t => t.Columns.Select((c, i) => (c, i)).Where(x => x.c is "Coverage" or "Check")
            .Any(x => t.Rows.Any(r => r[x.i] is string s && IsGap(s)))) || Unbalanced(decided);

    // R128 (W7): a check that the report makes on itself and that does not come out is an exception too: the summary is not Clear beside it.
    // Without the bookings and their approvals (decided is false) there is no movement to list.
    private bool Unbalanced(bool decided) => Everything.Where(t => t.Name is "DPR reconciliation" || decided && t.Name is "Movement reconciliation" or "Official adjustment check")
        .Any(t => t.Rows.Any(r => r[^1] is "Review" or "Review required"));

    private static string Completeness(IReadOnlyCollection<string> states) =>
        states.Any(s => s.Contains("Missing production", StringComparison.Ordinal)) ? "Incomplete" : states.Any(IsGap) ? "Review required" : "Recorded";

    private static ManagementTable CompareRates(ManagementTable target, IReadOnlyCollection<PostedFact> facts, PostedFact[] casting, PostedFact[] machining,
        PostedFact[] setup, Dictionary<int, Dictionary<DateOnly, long>> cast, Dictionary<int, Dictionary<DateOnly, long>> machined, Func<RegisterPayload, string> model, Func<RegisterPayload, string> cavity)
    {
        var table = target.Detail("Rate comparison", "Stage", "Model", "Rejects", "Production", "Rate %", "Rejects on counted days",
            "Production on those days", "Counted-day rate %", "Rejects left out", "Days left out", "Comparison");
        var left = target.Detail("Rejects outside the analysis rate", "Day", "Shift", "Stage", "Model / cavity", "Category", "Quantity", "Reason", "Booking");
        static long Sum(IEnumerable<PostedFact> rows) => rows.Sum(f => (long)(f.Payload.Quantity ?? 0));
        static decimal? Percent(long n, long? d) => PlantRates.Percent(n, d);
        var castAll = casting.ToLookup(f => f.Payload.ModelId); var machinedAll = machining.ToLookup(f => f.Payload.ModelId); var setAll = setup.ToLookup(f => f.Payload.ModelId);
        foreach (var code in new[] { Stages.Gdc, Stages.Machining, PlantRates.MachiningCram, Stages.PostOps, Stages.PreTreatment, Stages.Final })
        {
            bool onCasting = code is Stages.Gdc or Stages.PostOps;
            foreach (var g in facts.Where(f => f.Payload.ModelId != null && IsAt(f, code))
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
                    without, apart.Where(f => !days.ContainsKey(f.ProductionDate)).Select(f => f.ProductionDate).Distinct().Count(),
                    // R128 (W7): warm-up is shown apart by rule. That alone is no difference in days, and nothing to follow up.
                    total != made || apart.Any(f => !days.ContainsKey(f.ProductionDate)) ? "Different days" : without == 0 ? "Matched" : "Warm-up shown apart"]);
                foreach (var f in apart)
                    left.Rows.Add([f.ProductionDate.ToString("yyyy-MM-dd"), f.ShiftCode, code, cavity(f.Payload), f.Payload.Category, f.Payload.Quantity,
                        WarmUp(f) && days.ContainsKey(f.ProductionDate) ? "Warm-up shown apart" : all.Any(m => m.ProductionDate == f.ProductionDate) ? "No usable count that day" : "No count that day", f.SubmissionId.ToString()]);
            }
        }
        return left;
    }
}
