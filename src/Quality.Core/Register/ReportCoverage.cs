namespace Quality.Core.Register;

public sealed partial record ManagementReport
{
    // Only observed machine/model/shift combinations can be checked. Never infer
    // that an absent machine was idle, or redistribute a reject to another day.
    // A tablet zero has no model or cavity. Index it before filtering a
    // breakdown, without allocating a count or a loss to another group.
    internal static bool IdleRow(PostedFact f) => f.Kind == RegisterKinds.Production &&
        f.Payload is { Produced: 0, ModelId: null, DieId: null, MachineId: > 0 };

    internal static Func<PostedFact,bool> IdleLookup(IEnumerable<PostedFact> source, bool casting = false)
    {
        var zeros = source.Where(IdleRow).Select(f => (f.ProductionDate, f.ShiftCode, f.Payload.MachineId,
            Cell: casting ? f.Payload.CastingCell : null)).ToHashSet();
        return f => zeros.Contains((f.ProductionDate, f.ShiftCode, f.Payload.MachineId,
            casting ? f.Payload.CastingCell : null));
    }

    // A historical zero and a positive count on one machine and shift
    // need reconciliation. Preserve both counts and never move a loss.
    private static bool ConflictingCounts(IEnumerable<PostedFact> facts, Func<PostedFact,bool> idleAt)
    {
        var counts = facts.Where(f => f.Kind == RegisterKinds.Production && f.Payload.MachineId > 0);
        return counts.GroupBy(f => (f.ProductionDate, f.ShiftCode, f.Payload.MachineId))
            .Any(g => g.Any(f => f.Payload.Produced > 0) &&
                (g.Any(f => f.Payload.Produced == 0) || g.Any(idleAt)));
    }

    // Index the whole stage before any cut by customer, model or cavity.
    internal static Func<PostedFact,bool> ConflictLookup(IEnumerable<PostedFact> stage)
    {
        var keys = stage.Where(f => f.Kind == RegisterKinds.Production && f.Payload.MachineId > 0)
            .GroupBy(f => (f.ProductionDate,f.ShiftCode,f.Payload.MachineId))
            .Where(g => g.Any(f => f.Payload.Produced == 0) && g.Any(f => f.Payload.Produced > 0))
            .Select(g => g.Key).ToHashSet();
        return f => keys.Contains((f.ProductionDate,f.ShiftCode,f.Payload.MachineId));
    }

    // R124: machine and shift groups where setting uses the whole gross count while a casting reject was found there. One rule for
    // every table and the workbook. The casting reject only raises the question; it never enters the MR rate.
    internal static Func<PostedFact,bool> ExhaustedLookup(IEnumerable<PostedFact> stage)
    {
        static (DateOnly,int?,int?) Key(PostedFact f) => (f.ProductionDate,f.Payload.MachineId,f.Payload.ModelId);
        var keys = stage.GroupBy(Key).Where(g =>
        {
            var counts = g.Where(f => f.Kind == RegisterKinds.Production).ToArray();
            var setting = g.Where(f => f.Kind == RegisterKinds.Rejection && f.Payload.Category == RejectCategory.Setting).Sum(f => (long)(f.Payload.Quantity ?? 0));
            return setting > 0 && counts.Sum(f => (long)(f.Payload.Produced ?? 0)) == setting &&
                ProductionRules.Classify(counts.Select(f => f.Payload)) == ProductionRules.Basis.Gross &&
                g.Any(f => f.Kind == RegisterKinds.Rejection && f.Payload.DetectionStage == Stages.Machining && f.Payload.Category == RejectCategory.CRAM);
        }).Select(g => g.Key).ToHashSet();
        return f => keys.Contains(Key(f));
    }

    internal static string WithExhaustion(string status, bool exhausted) => !exhausted || status.Contains("Check deductions", StringComparison.Ordinal) ? status :
        status is "Recorded" or "Includes zero" ? "Check deductions" : status + " · Check deductions";

    internal static string Coverage(IEnumerable<PostedFact> source, Func<PostedFact,bool>? idleAt = null,
        Func<PostedFact,bool>? conflictAt = null)
    {
        var facts = source.ToArray();
        if (facts.Length == 0) return "No entries";
        var basis = ProductionRules.Classify(facts.Where(f => f.Kind == RegisterKinds.Production).Select(f => f.Payload));
        var mixed = basis == ProductionRules.Basis.Mixed;
        idleAt ??= IdleLookup(facts);
        var conflict = conflictAt != null ? facts.Any(conflictAt) : ConflictingCounts(facts, idleAt);
        bool missing = false, excess = false, zeroLoss = false, idle = false;
        foreach (var cell in facts.GroupBy(f => (f.ProductionDate,f.Payload.MachineId,f.Payload.ModelId)))
        {
            // Completeness is checked per shift. A missing source count cannot
            // be turned into production just because a different shift ran.
            foreach (var shift in cell.GroupBy(f => f.ShiftCode))
            {
                if (shift.Any(f => f.Kind == RegisterKinds.Production && f.Payload.Produced.HasValue))
                {
                    if (!shift.Any(f => f.Payload.Produced > 0) && shift.Any(f => f.Payload.Category is RejectCategory.MR or RejectCategory.Setting && f.Payload.Quantity > 0)) zeroLoss = true;
                    continue;
                }
                if (idleAt(shift.First())) zeroLoss = true; else missing = true;
            }
            long? actual = ProductionRules.Net(cell.Where(f => f.Kind == RegisterKinds.Production),cell);
            long lost = cell.Where(f => f.Payload.Category == RejectCategory.MR).Sum(f => (long)(f.Payload.Quantity ?? 0));
            bool setting = cell.Any(f => f.Payload.Category == RejectCategory.Setting && f.Payload.Quantity > 0);
            // An idle marker cannot cancel a positive model count. Check
            // deductions against recorded production even when counts conflict.
            var counts = cell.Where(f => f.Kind == RegisterKinds.Production).ToArray();
            bool positive = counts.Any(f => f.Payload.Produced > 0);
            bool zero = counts.Any(f => f.Payload.Produced == 0) || idleAt(cell.First());
            if (!positive && zero && (lost > 0 || setting)) zeroLoss = true;
            else if (!counts.Any(f => f.Payload.Produced.HasValue)) missing = true;
            else if (actual == null && ProductionRules.Classify(counts.Select(x=>x.Payload)) == ProductionRules.Basis.Mixed) continue;
            else if (actual == null || lost > actual) excess = true;
            else if (actual == 0 && !setting) idle = true;
        }
        if (mixed)
        {
            var other = Issues(false,missing,excess,zeroLoss);
            return (conflict ? "Conflicting counts · " : "") + "Mixed basis" + (other.Length>0 ? " · "+other : "");
        }
        if (conflict || missing || excess || zeroLoss) return Issues(conflict,missing,excess,zeroLoss);
        return basis == ProductionRules.Basis.Idle ? "Zero production" : idle ? "Includes zero" : "Recorded";
    }

    // Check the observed casting combinations before aggregating. Do not
    // apply this same-shift test to downstream losses against casting output.
    private static string WithConflict(string status) => status switch
    {
        "Recorded" or "Includes zero" or "Zero production" or "Period comparison" => "Conflicting counts",
        _ when status.Contains("Conflicting counts",StringComparison.Ordinal) => status,
        _ => "Conflicting counts · " + status
    };

    private static string Issues(bool conflict, bool missing, bool excess, bool zeroLoss) =>
        string.Join(" · ", new[] {
            conflict ? "Conflicting counts" : null, missing ? "Missing production" : null,
            excess ? "Check deductions" : null, zeroLoss ? "Rejects at zero" : null
        }.Where(label => label != null));

    /// <summary>R124. What is wrong with one model's own production against its rejects at a later stage; null when nothing is.</summary>
    private static string? ModelGap(IReadOnlyCollection<PostedFact> counts, long? total, long lost, bool deducts)
    {
        if (counts.Count == 0) return lost > 0 ? "Missing production" : null;
        var basis = ProductionRules.Classify(counts.Select(f => f.Payload));
        if (basis == ProductionRules.Basis.Mixed) return "Mixed basis";
        if (total == null) return deducts && basis == ProductionRules.Basis.Gross ? "Check deductions" : "Missing production";
        return lost == 0 || total >= lost ? null : total == 0 && basis == ProductionRules.Basis.Idle ? "Rejects at zero" : "Check deductions";
    }

    // Add to a later stage's own state each model that has no usable production of its own, and the known gaps of the production used.
    private static string WithSourceGaps(string status, IEnumerable<PostedFact> group, bool deducts, string source)
    {
        var models = group.GroupBy(f => f.Payload.ModelId).Where(g => g.Key != null).Select(g =>
        {
            var counts = g.Where(f => f.Kind == RegisterKinds.Production).ToArray();
            var setting = g.Where(f => f.Payload.Category == RejectCategory.Setting).ToArray();
            var lost = g.Where(f => f.Kind == RegisterKinds.Rejection && f.Payload.Category != RejectCategory.Setting).Sum(f => (long)(f.Payload.Quantity ?? 0));
            return ModelGap(counts, ProductionRules.Net(counts, deducts ? setting : []), lost, deducts) ??
                (counts.Length == 0 && deducts && setting.Any(f => f.Payload.Quantity > 0) ? "Missing production" : null);
        });
        var states = models.Append(source).Append(status).Where(s => s != null).ToArray();
        bool Any(string label) => states.Any(s => s!.Contains(label, StringComparison.Ordinal));
        var issues = Issues(false, Any("Missing production"), Any("Check deductions"), Any("Rejects at zero"));
        return issues.Length == 0 ? status : issues;
    }

    private static string CastingCoverage(IEnumerable<PostedFact> rows, bool cavity, Func<PostedFact,bool> idleAt)
    {
        bool conflict = ConflictingCounts(rows, idleAt), missing = false;
        bool excess = false, zeroLoss = false, idle = false, positive = false;
        foreach (var cell in rows.GroupBy(f => (f.ProductionDate, f.Payload.CastingCell,
                     f.Payload.MachineId, f.Payload.ModelId, f.Payload.DieId)))
        {
            var counts = cell.Where(f => f.Kind == RegisterKinds.Production).ToArray();
            foreach (var shift in cell.GroupBy(f => f.ShiftCode))
            {
                if (shift.Any(f => f.Kind == RegisterKinds.Production && f.Payload.Produced.HasValue)) continue;
                if (idleAt(shift.First())) zeroLoss = true; else missing = true;
            }
            if (counts.Length == 0 && idleAt(cell.First())) { zeroLoss = true; continue; }
            if (counts.Length == 0 || counts.Any(f => f.Payload.Produced == null)) { missing = true; continue; }
            long output = counts.Sum(f => (long)(f.Payload.Produced ?? 0));
            long losses = cell.Where(f => f.Kind == RegisterKinds.Rejection).Sum(f => (long)(f.Payload.Quantity ?? 0));
            if (output == 0) { idle = true; zeroLoss |= losses > 0; }
            else { positive = true; excess |= losses > output; }
        }
        if (conflict || missing || excess || zeroLoss) return Issues(conflict,missing,excess,zeroLoss);
        return !positive ? "Zero production" :
            idle ? "Includes zero" : cavity ? "Period comparison" : "Recorded";
    }

    private static string InputBasis(IEnumerable<PostedFact> rows) =>
        ProductionRules.Classify(rows.Where(f => f.Kind == RegisterKinds.Production).Select(f => f.Payload)) switch
        {
            ProductionRules.Basis.Gross => "Gross input",
            ProductionRules.Basis.Historical => "Historical net",
            ProductionRules.Basis.Mixed => "Mixed basis",
            ProductionRules.Basis.Idle => "Zero production",
            _ => "Missing production"
        };
}
