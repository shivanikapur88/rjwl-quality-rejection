using System.Globalization;

namespace Quality.Core.Register;

/// <summary>
/// R127. The official stage-wise figures in the management report: casting, machining, CRAM and the plant total, for the selection and by
/// day, shift, model and customer, and what the approvals since the start of the production day changed. Every quantity and rate comes from
/// <see cref="PlantRates"/>; this file only lays them out. A quantity is never dropped because its production is missing: it stays in the
/// numerator, the rate is withheld where there is no production at all, and the coverage says why.
/// </summary>
public sealed partial record ManagementReport
{
    public const string Calculation = "Stage-wise calculation";
    private const string NoEntries = "No entries";

    // Every gap named in the given states, once and in a fixed order; otherwise the state of the production itself.
    private static string Combined(IEnumerable<string?> states, long rejects, long? production)
    {
        var all = states.Where(s => s != null).ToArray();
        var gaps = Gaps.Append("Mapping pending").Where(g => all.Any(s => s!.Contains(g, StringComparison.Ordinal))).ToList();
        if (rejects > 0 && production == null && !gaps.Any(g => g is "Missing production" or "Mixed basis" or "Check deductions")) gaps.Insert(0, "Missing production");
        if (rejects > 0 && production == 0 && !gaps.Any(g => g is "Rejects at zero" or "Check deductions")) gaps.Add("Rejects at zero");
        if (production > 0 && rejects > production && !gaps.Contains("Check deductions")) gaps.Add("Check deductions");
        // a missing count already says that the day has none
        if (gaps.Contains("Missing production")) gaps.Remove(MissingDay);
        if (gaps.Count > 0) return string.Join(" · ", gaps);
        return production == null ? NoEntries : production == 0 ? "Zero production" : all.Any(s => s!.Contains("Includes zero", StringComparison.Ordinal)) ? "Includes zero" : "Recorded";
    }

    private sealed record PlantContext(IReadOnlyCollection<PostedFact> Facts, Func<PostedFact, string?> Stage, IReadOnlyDictionary<string, string> StageStates,
        Func<PostedFact, bool> Unmapped, Func<PostedFact, bool> MissesDay, Func<PostedFact, bool> CastingConflict, Func<PostedFact, bool> MachiningConflict,
        Func<PostedFact, bool> IdleCasting, Func<RegisterPayload, string> Model, Func<RegisterPayload, string> Machine, Func<int, string?> Customer);

    private static bool OnCasting(PostedFact f) => f.Payload.DetectionStage is Stages.Gdc or Stages.PostOps || f.Payload.Category == RejectCategory.WarmUp;

    private void AddPlantSummary(PlantContext x, IReadOnlyCollection<PostedFact>? baseline, IReadOnlyList<Submission> records, DateTime? baselineAt)
    {
        var q = PlantRates.Of(x.Facts, x.Stage);
        string? S(string code) => x.StageStates.GetValueOrDefault(code);
        string[] casting = [Stages.Gdc, Stages.PostOps], cram = [PlantRates.MachiningCram, Stages.PreTreatment, Stages.Final];
        var conflict = x.Facts.Any(f => f.Kind == RegisterKinds.Production && (x.CastingConflict(f) || x.MachiningConflict(f))) ? "Conflicting counts" : null;
        string State(PlantRates.Rate r) => Combined(r.Key switch
        {
            PlantRates.GdcRejection => [S(Stages.Gdc)], PlantRates.PostOperations => [S(Stages.PostOps)], PlantRates.ConsolidatedCr => casting.Select(S),
            PlantRates.ActualMr => [S(Stages.Machining)], PlantRates.OverallCram => cram.Select(S), PlantRates.PlantRejection => x.StageStates.Values.Append(conflict),
            _ => [S(r.Key)],
        }, r.Rejects, r.Production);

        var table = new ManagementTable(Calculation, ["Section", "Measure", "Quantity", "Production", "Rate %", "Calculation", "Coverage"], []);
        Tables.Add(table);
        void Input(string section, string measure, long? n, string how, string? state = null) => table.Rows.Add([section, measure, n, null, null, how, state]);
        void Rated(string section, string key) { var r = q.Of(key); table.Rows.Add([section, r.Measure, r.Rejects, r.Production, r.Percent, r.Calculation, State(r)]); }
        string Made(long? n, ProductionRules.Basis basis) => n switch
        {
            null when basis == ProductionRules.Basis.Mixed => "Mixed basis",
            null when basis == ProductionRules.Basis.Gross => "Check deductions",
            null => "Missing production", 0 => "Zero production", _ => "Recorded"
        };
        // R128 (W7): a total is not "Recorded" while the summary says that some of its counts are missing or in conflict
        static string Counted(string made, string? stage) => made != "Recorded" || stage == null ? made :
            string.Join(" · ", new[] { "Missing production", "Conflicting counts", "Mixed basis", MissingDay }.Where(g => stage.Contains(g, StringComparison.Ordinal))) is { Length: > 0 } gaps ? gaps : made;
        Input("Casting", "Casting production", q.Casting, "Wheels cast", Counted(Made(q.Casting, q.CastingBasis), S(Stages.Gdc)));
        Input("Casting", "Warm-up", q.WarmUp, "Counted once, in GDC rejection");
        Input("Casting", "Casting defects", q.CastingDefects, "Found at GDC");
        Rated("Casting", PlantRates.GdcRejection);
        Rated("Casting", PlantRates.PostOperations);
        Rated("Casting", PlantRates.ConsolidatedCr);
        Input("Machining", "Gross production", q.Gross, "Machined, including setting", q.MachiningBasis == ProductionRules.Basis.Historical ? "Historical net" : null);
        Input("Machining", "Setting", q.Setting, "Deducted once");
        Input("Machining", "Actual production", q.Machining, q.MachiningBasis == ProductionRules.Basis.Historical ? "Recorded without setting" : "Gross − setting", Counted(Made(q.Machining, q.MachiningBasis), S(Stages.Machining)));
        Input("Machining", "MR including setting", q.MrWithSetting, "All machining rejection except CRAM");
        Rated("Machining", PlantRates.ActualMr);
        foreach (var key in cram.Append(PlantRates.OverallCram)) Rated("CRAM", key);
        Rated("Overall", PlantRates.PlantRejection);

        // ---- the four figures that must not be taken for one another
        var awaiting = x.Facts.Where(f => f.Kind == RegisterKinds.Rejection && RejectCategory.CountsAsRejection(f.Payload.Category) && (x.MissesDay(f) || f.Payload.ModelId == null))
            .Sum(f => (long)(f.Payload.Quantity ?? 0));
        // What needs a look before the figures are used. The entries are in the tables of the daily reconciliation.
        void Exception(string measure, long n, string unit, string state) => table.Rows.Add(["Exceptions", measure, n, null, null, unit, n > 0 ? state : "None"]);
        var counts = x.Facts.Where(f => f.Kind == RegisterKinds.Production && f.Payload.ProductionStage == null).ToArray();
        Exception("Rejects without a count that day", awaiting, "Wheels", "Missing production");
        Exception("Zero production counts", counts.Count(f => f.Payload.Produced == 0), "Counts", "Zero production");
        Exception("Conflicting production counts", counts.Count(f => x.CastingConflict(f) || x.MachiningConflict(f)), "Counts", "Conflicting counts");
        Exception("Setting not below gross production", x.Facts.Where(f => f.Kind is RegisterKinds.Production or RegisterKinds.Rejection && !OnCasting(f)).GroupBy(f => (f.ProductionDate, f.ShiftCode, f.Payload.ModelId))
            .Select(g => PlantRates.Of(g, x.Stage)).LongCount(r => r.Setting > 0 && r.Gross is long made && r.Setting >= made), "Day, shift and model", "Check deductions");
        if (baseline != null)
        {
            var was = PlantRates.Of(baseline, x.Stage).Of(PlantRates.PlantRejection); var now = q.Of(PlantRates.PlantRejection);
            table.Rows.Add(["Adjustments", "Plant rejection previously reported", was.Rejects, was.Production, was.Percent, "At the start of the production day", null]);
            table.Rows.Add(["Adjustments", "Approved since then", now.Rejects - was.Rejects, null, null, "Revised less previously reported", null]);
            table.Rows.Add(["Adjustments", "Revised plant rejection", now.Rejects, now.Production, now.Percent, "The figure under Overall", null]);
        }
        table.Detail("Which percentage is which", "Title", "Rejects", "Production", "Rate %", "Calculation").Rows.AddRange([
            ["Official rejection percentage", q.Plant, q.Casting, PlantRates.Percent(q.Plant, q.Casting), "Every approved reject over all casting production"],
            ["Rejection percentage on days with recorded production", q.Plant - awaiting, q.Casting, q.Plant > 0 && q.Plant == awaiting ? null : PlantRates.Percent(q.Plant - awaiting, q.Casting), "Diagnostic only. Leaves out rejects without a count of their model that day."],
            ["Warm-up rejection", q.WarmUp, q.Casting, PlantRates.Percent(q.WarmUp, q.Casting), "Part of the official figure"],
            ["Rejections awaiting production reconciliation", awaiting, null, null, "In the official figure. Listed under Rejects outside the analysis rate."]]);

        // ---- the same figures by day, shift, model and customer. A month is summed from quantities, never averaged from days.
        var cast = table.Detail("Casting and plant rejection by group", "Group", "Name", "Casting production", "Warm-up", "Casting defects", "PO", "Consolidated CR", "CR %",
            "Actual MR", "Overall CRAM", "Plant rejection", "Plant rejection %", "Coverage");
        var mach = table.Detail("Machining and CRAM by group", "Group", "Name", "Gross production", "Setting", "Actual production", "Actual MR", "MR %",
            "Machine Shop CRAM", "PT", "FI", "Overall CRAM", "Overall CRAM %", "Coverage");
        var customer = (PostedFact f) => f.Payload.ModelId is int id ? x.Customer(id) ?? "Unassigned" : "Unassigned";
        var idleRow = (PostedFact f) => IdleRow(f);
        (string Name, Func<PostedFact, (string Label, int? Id)> Key, bool Models)[] groups = [
            ("Day", f => (f.ProductionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), null), false),
            ("Shift", f => (f.ShiftCode, null), false),
            ("Day and shift", f => ($"{f.ProductionDate:yyyy-MM-dd} {f.ShiftCode}", null), false),
            ("Model", f => (x.Model(f.Payload), f.Payload.ModelId), true),
            ("Customer", f => (customer(f), null), true)];
        var counted = x.Facts.Where(f => f.Kind is RegisterKinds.Production or RegisterKinds.Rejection).ToArray();
        foreach (var (name, key, models) in groups)
            foreach (var g in counted.Where(f => !models || !idleRow(f)).GroupBy(key).OrderBy(g => g.Key.Label, StringComparer.Ordinal).ThenBy(g => g.Key.Id))
            {
                var rows = g.ToArray(); var r = PlantRates.Of(rows, x.Stage);
                string? Known(Func<PostedFact, bool> mine) => rows.Any(f => mine(f) && x.MissesDay(f)) ? MissingDay : null;
                var pending = models && rows.Any(x.Unmapped) ? "Mapping pending" : null;
                var c = rows.Any(f => f.Kind == RegisterKinds.Production && x.CastingConflict(f)) ? "Conflicting counts" : null;
                var m = rows.Any(f => f.Kind == RegisterKinds.Production && x.MachiningConflict(f)) ? "Conflicting counts" : null;
                var mixed = r.MachiningBasis == ProductionRules.Basis.Mixed ? "Mixed basis" : r.Setting > 0 && r.Machining == null && r.MachiningBasis == ProductionRules.Basis.Gross ? "Check deductions" : null;
                var later = r.Mr + r.Cram; var net = Combined([m, mixed, pending, Known(f => !OnCasting(f))], later + r.Setting, r.Machining is null ? null : r.Machining + r.Setting);
                var hasCasting = r.Plant > 0 || r.Casting != null; var hasMachining = later > 0 || r.Setting > 0 || r.MachiningBasis != ProductionRules.Basis.Missing;
                if (hasCasting) cast.Rows.Add([name, g.Key.Label, r.Casting, r.WarmUp, r.CastingDefects, r.PostOps, r.Cr, pending == null ? r.Of(PlantRates.ConsolidatedCr).Percent : null,
                    r.Mr, r.Cram, r.Plant, pending == null ? r.Of(PlantRates.PlantRejection).Percent : null, Combined([c, pending, Known(_ => true)], r.Plant, r.Casting)]);
                if (hasMachining) mach.Rows.Add([name, g.Key.Label, r.Gross, r.Setting, r.Machining, r.Mr, pending == null ? r.Of(PlantRates.ActualMr).Percent : null,
                    r.McCram, r.Pt, r.Fi, r.Cram, pending == null ? r.Of(PlantRates.OverallCram).Percent : null, net]);
            }

        var cells = table.Detail("GDC rejection by cell and machine", "Cell", "Machine", "Casting production", "Warm-up", "Casting defects", "GDC rejection", "GDC rejection %", "Coverage");
        foreach (var g in counted.Where(f => f.Kind == RegisterKinds.Production ? x.Stage(f) == Stages.Gdc && f.Payload.ProductionStage == null : OnCasting(f) && f.Payload.DetectionStage != Stages.PostOps)
            .GroupBy(f => (f.Payload.CastingCell, f.Payload.MachineId)).OrderBy(g => g.Key.CastingCell, StringComparer.Ordinal).ThenBy(g => x.Machine(g.First().Payload), StringComparer.Ordinal))
        {
            var r = PlantRates.Of(g, x.Stage); var state = CastingCoverage(g, false, x.IdleCasting);
            cells.Rows.Add([g.Key.CastingCell ?? "Historical", x.Machine(g.First().Payload), r.Casting, r.WarmUp, r.CastingDefects, r.Gdc, r.Of(PlantRates.GdcRejection).Percent, g.Any(x.CastingConflict) ? WithConflict(state) : state]);
        }

        var defects = table.Detail("Plant rejection by defect", "Stage", "Category", "Defect", "Rejects", "Share of plant rejection %");
        foreach (var g in counted.Where(f => f.Kind == RegisterKinds.Rejection && RejectCategory.CountsAsRejection(f.Payload.Category))
            .GroupBy(f => (f.Payload.DetectionStage, f.Payload.Category, Defect: f.Payload.Category == RejectCategory.WarmUp ? "Warm-up" : f.Payload.Defect ?? "Not recorded"))
            .Select(g => (g.Key, Units: g.Sum(f => (long)(f.Payload.Quantity ?? 0)))).OrderBy(g => Array.IndexOf(StageOrder, g.Key.DetectionStage)).ThenByDescending(g => g.Units).ThenBy(g => g.Key.Defect, StringComparer.Ordinal))
            defects.Rows.Add([g.Key.DetectionStage, g.Key.Category, g.Key.Defect, g.Units, PlantRates.Percent(g.Units, q.Plant)]);

        // Quantities that are not in any figure above yet. A correction is listed with its own state; its original stays counted until it is approved.
        var waiting = table.Detail("Quantities by approval status", "Stage", "Kind", "State", "Bookings", "Quantity");
        var settled = RegisterService.Settled(records);
        foreach (var g in records.Where(s => s.Kind is RegisterKinds.Production or RegisterKinds.Rejection && s.Status is SubmissionStatus.Submitted or SubmissionStatus.Verified or SubmissionStatus.Returned && !settled.Contains(s.SubmissionId))
            .GroupBy(s => (Stage: s.Current.DetectionStage ?? (s.Kind == RegisterKinds.Production ? "Production" : "Unknown"), Kind: s.Kind + (s.IsReversal ? " reversal" : s.AmendsSubmissionId != null ? " amendment" : ""), s.Status))
            .OrderBy(g => g.Key.Stage, StringComparer.Ordinal).ThenBy(g => g.Key.Kind, StringComparer.Ordinal).ThenBy(g => g.Key.Status, StringComparer.Ordinal))
            waiting.Rows.Add([g.Key.Stage, g.Key.Kind, g.Key.Status, g.Count(), g.Sum(s => (long)(s.Current.Quantity ?? s.Current.Produced ?? 0))]);

        if (baseline != null && baselineAt is DateTime at) AddPlantAdjustments(x, q, baseline, records, at);
    }

    private static readonly string?[] StageOrder = [Stages.Gdc, Stages.PostOps, Stages.Machining, Stages.PreTreatment, Stages.Final];

    /// <summary>What the approvals since the start of the production day did to the official figures. Both sides use the same definitions. Approvals
    /// are replayed in their own order, each replacing the value its booking had, so one booking is never counted twice.</summary>
    private void AddPlantAdjustments(PlantContext x, PlantRates.Quantities revised, IReadOnlyCollection<PostedFact> baseline, IReadOnlyList<Submission> records, DateTime at)
    {
        static string? Points(decimal? a, decimal? b) => a is decimal p && b is decimal q ? (q - p).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) : null;
        var bridge = Section("Plant Head review");
        var before = PlantRates.Of(baseline, x.Stage);
        var compare = bridge.Detail("Official figures: reported and revised", "Measure", "Previously reported", "Adjustment", "Revised", "Previous production", "Revised production", "Previous %", "Revised %", "Change (pp)");
        void Plain(string name, long? a, long? b) => compare.Rows.Add([name, a, b - a, b, null, null, null, null, null]);
        Plain("Casting production", before.Casting, revised.Casting);
        Plain("Warm-up", before.WarmUp, revised.WarmUp);
        Plain("Setting", before.Setting, revised.Setting);
        Plain("Actual machining production", before.Machining, revised.Machining);
        foreach (var (a, b) in before.Rates().Zip(revised.Rates()))
            compare.Rows.Add([a.Measure, a.Rejects, b.Rejects - a.Rejects, b.Rejects, a.Production, b.Production, a.Percent, b.Percent, Points(a.Percent, b.Percent)]);

        var list = bridge.Detail("Effect of each approval on the official rate", "Approved IST", "Day / shift", "Stage", "Category", "Action", "Before", "After", "Change",
            "Affected rate", "Rate before %", "Rate after %", "Plant rate before %", "Plant rate after %", "Reason", "Authorised by", "Booking");
        var byId = records.ToDictionary(s => s.SubmissionId);
        var state = baseline.ToDictionary(f => f.SubmissionId);
        var tally = new PlantRates.Tally();
        foreach (var f in baseline) tally.Add(f, x.Stage(f));
        bool incomplete = false; var was = tally.Result();
        static long? Value(PostedFact? f) => f == null ? null : f.Kind == RegisterKinds.Production ? f.Payload.Produced : f.Payload.Quantity;
        foreach (var a in records.Where(s => s.Status == SubmissionStatus.Approved && s.ApprovedAt > at && s.Kind is RegisterKinds.Production or RegisterKinds.Rejection)
            .OrderBy(s => s.ApprovedAt).ThenBy(s => s.ApprovalSeq))
        {
            var root = a; int depth = 0;
            while (root.AmendsSubmissionId is Guid up && byId.TryGetValue(up, out var parent) && depth++ < records.Count) root = parent;
            if (root.AmendsSubmissionId != null || !a.IsReversal && a.ApprovedPayload == null) { incomplete = true; continue; }
            state.TryGetValue(root.SubmissionId, out var old);
            var next = a.IsReversal ? null : new PostedFact(root.SubmissionId, root.Kind, root.ShopId, root.ProductionDate, root.ShiftCode, a.ApprovedPayload!, a.ApprovedAt!.Value);
            if (old != null) tally.Add(old, x.Stage(old), -1);
            if (next != null) { tally.Add(next, x.Stage(next)); state[root.SubmissionId] = next; } else state.Remove(root.SubmissionId);
            var now = tally.Result();
            var shown = (next ?? old)?.Payload ?? root.ApprovedPayload ?? new RegisterPayload();
            var earlier = was; was = now;   // R128: the state before an approval is the state after the one before it
            if (shown.ProductionStage != null) continue;
            var stage = root.Kind == RegisterKinds.Production ? next != null || old != null ? x.Stage((next ?? old)!) : null : shown.DetectionStage;
            var key = root.Kind == RegisterKinds.Production ? stage == Stages.Gdc ? PlantRates.ConsolidatedCr : PlantRates.ActualMr :
                shown.Category is RejectCategory.WarmUp or RejectCategory.Casting ? PlantRates.ConsolidatedCr : shown.Category == RejectCategory.CRAM ? PlantRates.OverallCram : PlantRates.ActualMr;
            list.Rows.Add([PlantTime(a.ApprovedAt!.Value), $"{root.ProductionDate:yyyy-MM-dd} / {root.ShiftCode}", stage,
                root.Kind == RegisterKinds.Production ? "Production" : shown.Category, a.IsReversal ? "Reversal" : a.AmendsSubmissionId != null ? "Amendment" : "Late approval",
                Value(old), Value(next), (Value(next) ?? 0) - (Value(old) ?? 0), now.Of(key).Measure, earlier.Of(key).Percent, now.Of(key).Percent,
                earlier.Of(PlantRates.PlantRejection).Percent, now.Of(PlantRates.PlantRejection).Percent, a.Reason, a.ApprovedBy, root.SubmissionId.ToString("D")]);   // R128 (W7): the original booking; the decision is in the list above
        }
        bridge.Detail("Official adjustment check", "Check", "State").Rows.Add(["Reported figures and listed approvals give the revised figures", !incomplete && tally.Result() == revised ? "Matched" : "Review required"]);
    }
}
