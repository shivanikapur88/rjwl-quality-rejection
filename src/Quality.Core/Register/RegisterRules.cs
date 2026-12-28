namespace Quality.Core.Register;

/// <summary>What each operator action must carry. Errors are plain sentences for the floor.</summary>
public static class RegisterValidation
{
    // Only an existing downstream record can keep an absent machine.
    // Equality includes every field other than the remarks.
    public static bool HistoricalNote(RegisterPayload p, RegisterPayload? before) =>
        before is { MachineId: null, DetectionStage: Stages.PostOps or Stages.PreTreatment or Stages.Final } &&
        (before with { Remarks = p.Remarks }) == p;

    public static string? TraceError(RegisterPayload p, RegisterPayload? before = null) =>
        before != null && before.DetectedLocal != p.DetectedLocal ? "Keep the original detection time when correcting a booking." :
        (p.CavityUnreadable == true || p.DieId is not > 0) &&
        !(before != null && before.DieId == null && p.DieId == null && before.ModelId == p.ModelId &&
          before.Category == p.Category && (p.CavityUnreadable != true || before.CavityUnreadable == true)) ? "Keep the wheel on HOLD until the Section Incharge confirms the cavity." :
        (p.CastingDate == null && (before == null || before.CastingDate != null || before.Category != p.Category)) ||
        (string.IsNullOrWhiteSpace(p.CastingShift) && (before == null || before.CastingShift != null ||
            before.CastingDate != p.CastingDate || before.Category != p.Category)) ? "Give the casting date and shift of the wheel." :
        before == null && string.IsNullOrWhiteSpace(p.DetectedLocal) ? "Choose a detection time in this shift, no later than now." :
        p.MachineId is not > 0 && (!Stages.NoMachine(p.DetectionStage) ||
            before != null && (before.MachineId != null || before.DetectedLocal == null || before.CastingDate == null || before.CastingShift == null)) && !HistoricalNote(p,before) ? "Choose the machine." :
        p.ModelId is not > 0 ? "Choose the model." : null;

    public static IReadOnlyList<string> Validate(string kind, RegisterPayload p, bool trace = false, RegisterPayload? before = null)
    {
        var e = new List<string>();
        if (p.HoldTag is { } tag && (tag.Length > 80 || tag.Any(char.IsControl))) e.Add("Check the HOLD tag and confirmed cavity with the Section Incharge. Only one matching booking is allowed.");
        void Need(bool ok, string msg) { if (!ok) e.Add(msg); }
        // R128: no text without a limit (the form's own limits). A longer text already stored may stay when another field is corrected.
        Need(!(p.Remarks?.Length > 500) || p.Remarks == before?.Remarks, "Keep the remarks to 500 characters.");
        Need(p.Category is not { Length: > 200 } || p.Category == before?.Category, "Category is limited to 200 characters.");
        Need(p.DetectionStage is not { Length: > 200 } || p.DetectionStage == before?.DetectionStage, "Detection stage is limited to 200 characters.");
        Need(p.SourceStage is not { Length: > 200 } || p.SourceStage == before?.SourceStage, "Source stage is limited to 200 characters.");
        Need(p.Defect is not { Length: > 200 } || p.Defect == before?.Defect, "Defect is limited to 200 characters.");
        Need(p.CastingCell is not { Length: > 200 } || p.CastingCell == before?.CastingCell, "Casting cell is limited to 200 characters.");
        Need(p.ProductionStage is not { Length: > 200 } || p.ProductionStage == before?.ProductionStage, "Production stage is limited to 200 characters.");
        Need(p.WheelId is not { Length: > 200 } || p.WheelId == before?.WheelId, "Wheel ID is limited to 200 characters.");
        Need(p.CastingShift is not { Length: > 200 } || p.CastingShift == before?.CastingShift, "Casting shift is limited to 200 characters.");
        Need(p.LeakResult is not { Length: > 200 } || p.LeakResult == before?.LeakResult, "Leak result is limited to 200 characters.");
        Need(p.ReworkStage is not { Length: > 200 } || p.ReworkStage == before?.ReworkStage, "Rework stage is limited to 200 characters.");
        Need(p.ReworkOperation is not { Length: > 200 } || p.ReworkOperation == before?.ReworkOperation, "Rework operation is limited to 200 characters.");
        Need(p.FromLocation is not { Length: > 200 } || p.FromLocation == before?.FromLocation, "From location is limited to 200 characters.");
        Need(p.ToLocation is not { Length: > 200 } || p.ToLocation == before?.ToLocation, "To location is limited to 200 characters.");
        Need(p.Direction is not { Length: > 200 } || p.Direction == before?.Direction, "Direction is limited to 200 characters.");
        Need(p.WipLocation is not { Length: > 200 } || p.WipLocation == before?.WipLocation, "Wip location is limited to 200 characters.");
        Need(p.WipBoundary is not { Length: > 200 } || p.WipBoundary == before?.WipBoundary, "Wip boundary is limited to 200 characters.");
        Need(p.DeviceCapturedAt is not { Length: > 200 } || p.DeviceCapturedAt == before?.DeviceCapturedAt, "Device captured at is limited to 200 characters.");
        Need(p.DetectionSource is not { Length: > 200 } || p.DetectionSource == before?.DetectionSource, "Detection source is limited to 200 characters.");
        Need(p.DetectionShift is not { Length: > 200 } || p.DetectionShift == before?.DetectionShift, "Detection shift is limited to 200 characters.");
        Need(p.DetectedLocal is not { Length: > 200 } || p.DetectedLocal == before?.DetectedLocal, "Detected local is limited to 200 characters.");
        Need(p.BookingPoint is not { Length: > 200 } || p.BookingPoint == before?.BookingPoint, "Booking point is limited to 200 characters.");
        Need(p.WorkLocation is not { Length: > 200 } || p.WorkLocation == before?.WorkLocation, "Work location is limited to 200 characters.");
        Need(p.SelectionTrace?.Proof is not { Length: > 4096 }, "The machine reading proof is too long.");
        static bool Pos(int? n, int max = 99999) => n is > 0 && n <= max;
        switch (kind)
        {
            case RegisterKinds.Rejection:
                // R55 (plant, 7 Dec): PT and FI book no machine; they may record the casting date and shift instead
                // R59: Post Operations books no machine either
                if (trace && TraceError(p, before) is { } error) e.Add(error);
                var ptFi = Stages.NoMachine(p.DetectionStage);
                Need(p.MachineId is > 0 || ptFi, "Choose the machine.");
                Need(Pos(p.Quantity), "Enter how many parts were rejected (1 or more).");
                // R82 (Sonnet check B): only PT and FI record the casting day and shift; Post Operations books no machine and no casting day
                // R83 (plant, the plant reviewer's review 14 Dec): an MR or CRAM reject at the Machine Shop also records the casting date (no shift)
                Need(trace || p.DetectionStage is Stages.PreTreatment or Stages.Final || (p.CastingShift is null && (p.CastingDate is null
                    || (p.DetectionStage == Stages.Machining && p.Category is RejectCategory.MR or RejectCategory.CRAM))),
                    "The casting date and shift are recorded on rejects found at PT or FI; at the Machine Shop, MR and CRAM rejects record the casting date only.");
                Need(p.CavityUnreadable != true || p.DieId is null, "A cavity that could not be read has no die: clear the cavity or untick \"cavity unreadable\".");
                Need(p.CastingShift is null || (p.CastingShift.Length is > 0 and <= 4 && p.CastingShift.All(char.IsLetterOrDigit)), "Choose the casting shift.");
                Need(p.Category is not null && RejectCategory.All.Contains(p.Category), "Choose the reject category: warm-up, setting, casting defect, MR or CRAM.");
                Need(p.DetectionStage is not null && Stages.Detection.Contains(p.DetectionStage), "Choose where the defect was found.");
                Need(p.SourceStage is not null && Stages.Source.Contains(p.SourceStage), "Choose where the defect was made (casting or machining).");
                // As the DPR sheets keep them: warm-up and casting defects are found and made at casting (GDC Stage); machine
                // setting is punched in machining (the SETTING column of Machine shop MR); from 7 Dec it is usage that adds 0 (R59 revised,
                // before that it was booked once, under CR); MR is made and
                // found in machining; CRAM is a casting defect found after casting (Machine shop CRAM, PT or FI).
                // R59: casting defects are also found at Post Operations (its own list); warm-up only at GDC
                if (p.Category == RejectCategory.WarmUp) Need(p.SourceStage == Stages.Gdc && p.DetectionStage == Stages.Gdc, "Warm-up is booked at GDC only.");
                if (p.Category == RejectCategory.Casting) Need(p.SourceStage == Stages.Gdc && p.DetectionStage is Stages.Gdc or Stages.PostOps, "Casting defects are made at casting and found at GDC or Post Operations.");
                if (p.Category == RejectCategory.Setting) Need(p.DetectionStage == Stages.Machining && p.SourceStage == Stages.Machining, "Machine setting usage is punched in machining (an operational count: it adds 0 to MR, CR and total rejection).");
                if (p.Category == RejectCategory.MR) Need(p.SourceStage == Stages.Machining && p.DetectionStage == Stages.Machining, "An MR reject is made and found in machining.");
                if (p.Category == RejectCategory.CRAM) Need(p.SourceStage == Stages.Gdc && p.DetectionStage is Stages.Machining or Stages.PreTreatment or Stages.Final, "A CRAM reject is a casting defect found after casting (machining, PT or final).");
                if (p.Category is RejectCategory.Casting or RejectCategory.MR or RejectCategory.CRAM) Need(!string.IsNullOrWhiteSpace(p.Defect), "Choose the defect.");
                break;
            case RegisterKinds.Production:
                Need(p.MachineId is > 0, "Choose the machine.");
                Need(p.Produced is >= 0 and <= 99999, "Enter the parts made this shift; enter 0 if the machine made none.");
                break;
            case RegisterKinds.LeakTest:
                Need(!string.IsNullOrWhiteSpace(p.WheelId), "Enter the wheel number.");
                Need(p.CastingDate is not null, "Enter the wheel's casting date.");
                Need(p.LeakResult is "Pass" or "Fail", "Choose Pass or Fail.");
                break;
            case RegisterKinds.Rework:
                // R59: the rework matrix (groups 1–2, 3A, 3B–4, 5): the booking point, the operation and the phenomenon are catalogue
                // choices (checked against the catalogue, RegisterCatalogue.Check). The R55 operations stay valid for the old stages.
                if (BookingPoints.IsReworkGroup(p.ReworkStage))
                {
                    Need(!string.IsNullOrWhiteSpace(p.BookingPoint) && p.BookingPoint.Length <= 8, "Choose the booking point.");
                    Need(!string.IsNullOrWhiteSpace(p.ReworkOperation) && p.ReworkOperation.Length <= 60, "Choose the rework operation.");
                    Need(!string.IsNullOrWhiteSpace(p.Defect), "Choose the phenomenon (what was reworked).");
                }
                else
                {
                    Need(p.ReworkStage is not null && Stages.Rework.Contains(p.ReworkStage), "Choose the stage where the rework was done.");
                    Need(p.ReworkOperation is "Runout" or "Welding" or "Casting" or "BearingBore" or "Paint", "Choose the rework operation.");
                }
                Need(Pos(p.Operations), "Enter how many operations were done (1 or more).");
                Need(p.WorkLocation is null || Stages.WorkLocations.Contains(p.WorkLocation), "Choose where the rework was done.");
                break;
            case RegisterKinds.Transfer:
                Need(p.Direction is "Transfer" or "Return", "Choose transfer or return.");
                Need(p.FromLocation is not null && Stages.Locations.Contains(p.FromLocation) && p.ToLocation is not null && Stages.Locations.Contains(p.ToLocation) && p.FromLocation != p.ToLocation, "Choose two different locations.");
                Need(Pos(p.Quantity), "Enter the quantity moved (1 or more).");
                break;
            case RegisterKinds.WipCount:
                Need(p.WipLocation is Stages.HeatTreatment or Stages.Machining, "Choose HT or machining WIP.");
                Need(p.WipBoundary is null or "Opening" or "Closing", "Choose when the stock was counted.");
                Need(p.CountedQuantity is >= 0 and <= 999999, "Enter the counted quantity; enter 0 if the area is empty.");
                break;
            default: e.Add("Unknown action."); break;
        }
        if (p.SelectionTrace is { } a && (a.Method is not ("qr" or "selection" or "repeat") ||
            a.Source==null && (a.SuggestedModel!=null || a.SuggestedDie!=null || a.Proof!=null || a.Changed || a.RunRef!=null ||
                a.Origin!=null || a.MappingRevision!=null || a.PhysicalTool!=null) ||
            a.Machine != p.MachineId || a.Source is not (null or "GDC" or "LTM" or "VMC" or "SYN-LTM") ||
            a.Counter is < 0 or > 99999 || (a.Observed == null) != (a.Counter == null) ||
            (a.Source == null) != (a.Counter == null) ||
            a.UsedCount && (kind != RegisterKinds.Production || a.Counter == null || a.Counter != p.Produced)))
            e.Add("Check the machine selection again.");
        if (p.Remarks is { Length: > 500 }) e.Add("Remarks are limited to 500 characters.");
        return e;
    }
}

/// <summary>One approved (posted) fact as reports read it: the amended view resolves amendments and reversals first.</summary>
public sealed record PostedFact(Guid SubmissionId, string Kind, int ShopId, DateOnly ProductionDate, string ShiftCode, RegisterPayload Payload, DateTime PostedAt);

public static class PostedView
{
    /// <summary>
    /// The facts in force. An approved amendment replaces its target's payload; an approved reversal removes the target.
    /// "asOf" gives the shift-close view (only what was posted by the close); null gives the amended view (everything posted).
    /// </summary>
    public static IReadOnlyList<PostedFact> Resolve(IEnumerable<Submission> all, DateTime? asOf = null) =>
        ResolveStages(all, asOf).Where(f => f.Kind != RegisterKinds.Production || f.Payload.ProductionStage == null).ToList();

    // Keep downstream throughput out of historical casting and machining denominators.
    public static IReadOnlyList<PostedFact> ResolveStages(IEnumerable<Submission> all, DateTime? asOf = null)
    {
        var approved = all.Where(s => s.Status == SubmissionStatus.Approved && s.ApprovedAt is DateTime at && (asOf is null || at <= asOf)).ToList();
        var byId = approved.ToDictionary(s => s.SubmissionId);
        var result = new Dictionary<Guid, PostedFact>();
        foreach (var s in approved.Where(s => s.AmendsSubmissionId is null))
            result[s.SubmissionId] = new PostedFact(s.SubmissionId, s.Kind, s.ShopId, s.ProductionDate, s.ShiftCode, s.ApprovedPayload!, s.ApprovedAt!.Value);
        foreach (var a in approved.Where(s => s.AmendsSubmissionId is not null).OrderBy(s => s.ApprovedAt).ThenBy(s => s.ApprovalSeq))
        {
            var root = a.AmendsSubmissionId!.Value; while (byId.TryGetValue(root, out var t) && t.AmendsSubmissionId is Guid up) root = up;
            if (!result.ContainsKey(root) && !byId.ContainsKey(root)) continue;
            if (a.IsReversal) result.Remove(root);
            else if (byId.TryGetValue(root, out var target)) result[root] = new PostedFact(root, target.Kind, target.ShopId, target.ProductionDate, target.ShiftCode, a.ApprovedPayload!, a.ApprovedAt!.Value);
        }
        return result.Values.OrderBy(f => f.ProductionDate).ThenBy(f => f.ShiftCode).ThenBy(f => f.PostedAt).ToList();
    }
}

/// <summary>A period rate with its working shown: rejects / production, what is counted and what is left out.</summary>
public sealed record PeriodRate(string Name, int Rejects, long? Production, decimal? Rate, string Basis, IReadOnlyList<string> Exclusions)
{
    /// <summary>R124: machining was counted, but more wheels are booked as setting than were counted. The count is not missing.</summary>
    public bool SettingAboveCount { get; init; }
    public string Text => SettingAboveCount ? $"{Name}: {Rejects} rejects · setting above the production count · rate not assessed" : Production is null ? $"{Name}: {Rejects} rejects · production count missing" : Production == 0
        ? $"{Name}: {Rejects} rejects · no production · rate not assessed" : $"{Name}: {Rejects} / {Production} = {Rate:0.00}%";
}

/// <summary>
/// Plant measurement rules. Overall target 5 %. CR = warm-up + casting defects (machine setting is usage that adds 0, plant rule of
/// 7 Dec; before that it counted in CR); MR and CRAM separately.
/// Period rate = Σ rejects / Σ production (never an average of daily rates). Overall and CR are on GDC (casting) production;
/// MR and CRAM on machining production. No-casting convention: rejects found on a day without casting still count in the
/// period's numerator; that day adds 0 to the denominator. A machine-shift whose production count is missing is named and
/// its production left out, never treated as 0.
/// </summary>
public static class RegisterRates
{
    public const decimal OverallTarget = 5.00m;
    public const int WarmUpReferenceShots = 60;

    public static IReadOnlyList<PeriodRate> Period(IReadOnlyList<PostedFact> facts, ISet<int> castingShops, ISet<int> machiningShops, IReadOnlyList<string>? missingCounts = null)
    {
        // R127: the quantities and rates are the plant's one calculation (PlantRates); this is the short form of the same figures.
        var q = PlantRates.Of(facts, f => castingShops.Contains(f.ShopId) ? Stages.Gdc : machiningShops.Contains(f.ShopId) ? Stages.Machining : null);
        var excl = (missingCounts ?? []).ToList();
        // No actual production for a mixed basis too: only a gross count smaller than its setting is named so.
        var over = q.Machining == null && q.MachiningBasis == ProductionRules.Basis.Gross;
        PeriodRate Make(string name, string key, string basis)
        {
            var r = q.Of(key);
            return new(name, checked((int)r.Rejects), r.Production, r.Percent, basis, excl) { SettingAboveCount = over && r.Basis == PlantRates.OnMachining };
        }
        return [
            Make("Overall", PlantRates.PlantRejection, "CR + MR + CRAM over GDC production"),
            Make("CR", PlantRates.ConsolidatedCr, "warm-up + casting defects over GDC production (setting usage adds 0)"),
            Make("MR", PlantRates.ActualMr, "machining rejects over machining production"),
            Make("CRAM", PlantRates.OverallCram, "casting defects found after casting over machining production"),
        ];
    }
}

/// <summary>
/// A reject punched on a machine-shift whose production count is missing has no denominator: warm-up and casting rejects
/// (over GDC production) and MR rejects (over machining production) of such a machine-shift are left out of their rate and
/// named, never counted against other machines' production. CRAM and setting rejects are over the whole shop's production and stay.
/// </summary>
public static class UncountedRejects
{
    public static (IReadOnlyList<PostedFact> Kept, IReadOnlyList<string> Excluded) Exclude(IReadOnlyList<PostedFact> facts, ISet<(int ShopId, int MachineId, DateOnly Date, string Shift)> missing,
        Func<int, int, (string Shop, string? Machine)>? name = null)
    {
        bool Out(PostedFact f) => f.Kind == RegisterKinds.Rejection && f.Payload.MachineId is int m && f.Payload.Category is RejectCategory.WarmUp or RejectCategory.Casting or RejectCategory.MR
            && missing.Contains((f.ShopId, m, f.ProductionDate, f.ShiftCode));
        var excluded = facts.Where(Out).GroupBy(f => (f.ProductionDate, f.ShiftCode, f.ShopId, f.Payload.MachineId!.Value)).OrderBy(g => g.Key)
            .Select(g => (Key: g.Key, Name: name?.Invoke(g.Key.ShopId, g.Key.Value) ?? ("shop " + g.Key.ShopId, null), Qty: g.Sum(f => f.Payload.Quantity ?? 0)))
            .Select(g => $"{g.Key.ProductionDate:d MMM} {g.Key.ShiftCode} {g.Name.Item1} machine {g.Name.Item2 ?? "(unknown code)"}: {g.Qty} rejects without a production count, left out").ToList();
        return (facts.Where(f => !Out(f)).ToList(), excluded);
    }
}

/// <summary>Production for one machine-shift: the floor's approved count. A later machine feed never adds to it.</summary>
public static class ProductionLedger
{
    public sealed record Resolved(int MachineId, DateOnly Date, string Shift, int? Produced, string Source, string? Conflict);

    /// <summary>floor: approved floor counts; feed: machine-feed counts. One figure per machine-shift: the floor count when it
    /// exists (the feed is shown beside it when it differs), else the feed. Never the sum of both.</summary>
    public static IReadOnlyList<Resolved> Resolve(IEnumerable<(int MachineId, DateOnly Date, string Shift, int Produced)> floor, IEnumerable<(int MachineId, DateOnly Date, string Shift, int Produced)> feed)
    {
        var f = floor.GroupBy(x => (x.MachineId, x.Date, x.Shift)).ToDictionary(g => g.Key, g => g.Last().Produced);
        var m = feed.GroupBy(x => (x.MachineId, x.Date, x.Shift)).ToDictionary(g => g.Key, g => g.Last().Produced);
        return f.Keys.Union(m.Keys).OrderBy(k => k.Date).ThenBy(k => k.Shift).ThenBy(k => k.MachineId).Select(k =>
            f.TryGetValue(k, out var fl)
                ? new Resolved(k.MachineId, k.Date, k.Shift, fl, "floor", m.TryGetValue(k, out var md) && md != fl ? $"machine feed says {md}; the floor count {fl} is used" : null)
                : new Resolved(k.MachineId, k.Date, k.Shift, m[k], "machine feed", null)).ToList();
    }
}

public static class MachineShiftState
{
    public const string Conflict = "Conflicting production and rejection counts";
    public const string RanWithRejects = "Ran with rejects", RanConfirmedZero = "Ran with confirmed zero rejects", ConfirmedZeroProduction = "Confirmed zero production",
        CountMissing = "Production count missing", ZeroRejectsUnconfirmed = "Ran; no rejects punched and none confirmed";
    public static bool IsException(string s) => s is CountMissing or ZeroRejectsUnconfirmed or Conflict;
}

public sealed record MachineShiftRow(int MachineId, string State, long? Produced, int Rejects)
{
    public long Setting { get; init; }
    public long Mr { get; init; }
    public long Cram { get; init; }
    /// <summary>R128 D15: with no approved count, a count that was entered: "awaiting" verification or approval, or "returned".</summary>
    public string? CountWaits { get; init; }
}

public static class MachineShiftRules
{
    /// <summary>Every machine on the historical roster of that shift gets exactly one state.</summary>
    public static IReadOnlyList<MachineShiftRow> Classify(IEnumerable<int> rosterMachineIds, IReadOnlyList<PostedFact> shiftFacts)
    {
        var rows = new List<MachineShiftRow>();
        foreach (var m in rosterMachineIds.Distinct().OrderBy(x => x))
        {
            // a machine that changed die (or model) during the shift has one count per die: the machine's output is their sum
            var prod = shiftFacts.Where(f => f.Kind == RegisterKinds.Production && f.Payload.MachineId == m).ToList();
            // R82 (Fable check H3): setting usage adds 0 to rejection (plant rule, 7 Dec), so a machine with only setting usage has no
            // rejects: it still needs its zero confirmed
            var rejects = shiftFacts.Where(f => f.Kind == RegisterKinds.Rejection && f.Payload.MachineId == m && RejectCategory.CountsAsRejection(f.Payload.Category)).Sum(f => f.Payload.Quantity ?? 0);
            long? produced = prod.Count == 0 ? null : prod.Sum(f => (long)(f.Payload.Produced ?? 0));
            var ran = prod.Where(f => f.Payload.Produced > 0).ToList();
            long Loss(string category) => shiftFacts.Where(f => f.Kind == RegisterKinds.Rejection &&
                f.Payload.MachineId == m && f.Payload.Category == category).Sum(f => (long)(f.Payload.Quantity ?? 0));
            long setting = Loss(RejectCategory.Setting), mr = Loss(RejectCategory.MR);
            var state = produced is null ? MachineShiftState.CountMissing
                : ran.Count > 0 && prod.Any(f => f.Payload.Produced == 0) ? MachineShiftState.Conflict
                : setting > 0 && (produced == 0 || (ProductionRules.Classify(prod.Select(f => f.Payload)) == ProductionRules.Basis.Gross &&
                    setting + mr > produced)) ? MachineShiftState.Conflict
                : rejects > 0 && (rejects > produced.Value || ran.Any(f => f.Payload.NoRejectsConfirmed == true)) ? MachineShiftState.Conflict
                : produced == 0 ? MachineShiftState.ConfirmedZeroProduction
                : rejects > 0 ? MachineShiftState.RanWithRejects
                : ran.All(f => f.Payload.NoRejectsConfirmed == true) ? MachineShiftState.RanConfirmedZero : MachineShiftState.ZeroRejectsUnconfirmed;
            rows.Add(new MachineShiftRow(m, state, produced, rejects)
                { Setting = setting, Mr = mr, Cram = Loss(RejectCategory.CRAM) });
        }
        return rows;
    }
}

/// <summary>Air leakage: each wheel counts ONCE, under its casting date. A wheel that failed any run is a leak reject.</summary>
public static class LeakageRules
{
    public sealed record ByCastingDate(DateOnly CastingDate, int WheelsTested, int WheelsFailed, int Runs, int? WheelsCast)
    {
        public decimal? PerWheelTested => WheelsTested > 0 ? Math.Round(100m * WheelsFailed / WheelsTested, 2, MidpointRounding.AwayFromZero) : null;
        public decimal? PerWheelCast => WheelsCast is > 0 ? Math.Round(100m * WheelsFailed / WheelsCast.Value, 2, MidpointRounding.AwayFromZero) : null;
    }

    public static IReadOnlyList<ByCastingDate> Summarize(IReadOnlyList<PostedFact> facts, IReadOnlyDictionary<DateOnly, int>? castByDate = null)
    {
        var tests = facts.Where(f => f.Kind == RegisterKinds.LeakTest).Select(f => f.Payload).ToList();
        return tests.GroupBy(t => t.CastingDate!.Value).OrderBy(g => g.Key).Select(g =>
        {
            var wheels = g.GroupBy(t => t.WheelId!.Trim().ToUpperInvariant()).ToList();
            return new ByCastingDate(g.Key, wheels.Count, wheels.Count(w => w.Any(t => t.LeakResult == "Fail")), g.Count(), castByDate is not null && castByDate.TryGetValue(g.Key, out var c) ? c : null);
        }).ToList();
    }
}

/// <summary>Rework is counted in OPERATIONS (a wheel welded and then run-out is two operations).</summary>
public static class ReworkRules
{
    /// <summary>Operations by "stage operation" (e.g. "PT Welding", "FI Paint"), as Detailed Rework Data keeps them.</summary>
    public static IReadOnlyDictionary<string, int> Operations(IReadOnlyList<PostedFact> facts) =>
        facts.Where(f => f.Kind == RegisterKinds.Rework).GroupBy(f => $"{f.Payload.ReworkStage} {f.Payload.ReworkOperation}").OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Sum(f => f.Payload.Operations ?? 0));
}

/// <summary>
/// The operator chooses from the stage's own options only (the DPR stage sheet's defect columns); free text is never a defect.
/// A reject is punched at the stage of the station (a PT inspector punches PT's list); "Others" needs a remark.
/// </summary>
/// <summary>R59 revised (plant rules, 7 Dec): what a punch may hold under the plant workflow. An ordinary rejection punch is ONE
/// wheel; rework is counted in operations. With the confirmed rules every rejection, machine setting included, is one wheel, and every rework
/// booking is one operation. Only the earlier profile lets setting usage and rework other than welding keep a quantity. MR and CRAM need the
/// die (cavity). A correction of an older record (<paramref name="before"/>) keeps the quantity and the missing cavity it already had.</summary>
public static class PunchRules
{
    public const string OneWheel = "One punch is one wheel: punch again for each rejected wheel (10 wheels = 10 punches).";
    public const string CavityNeeded = "MR and CRAM rejects need the die (cavity no.). Choose it.";
    // R83 (plant reply, 14 Dec): a wheel whose cavity neither the maker nor the verifier can read is kept on HOLD, never booked as
    // "cavity unreadable"; the Section Incharge confirms the cavity before it is booked (Machine Shop MR and CRAM, PT CRAM, FI CRAM)
    public const string CavityUnreadable = "The cavity cannot be read: do not book this wheel. Keep it on HOLD; the Section Incharge must confirm the cavity before it is booked. Nothing was saved.";
    public const string CastingDateNeeded = "MR and CRAM rejects at the Machine Shop need the wheel's casting date. Enter it.";

    public static IReadOnlyList<string> Check(RegisterOptions o, string kind, RegisterPayload p, RegisterPayload? before = null)
    {
        var e = new List<string>();
        if (o.ConfirmedRules && kind == RegisterKinds.Rework && p.Operations != 1 &&
            !(before?.Operations == p.Operations && before?.ReworkOperation == p.ReworkOperation && before?.ReworkStage == p.ReworkStage))
            e.Add("Book one rework operation at a time.");
        if (kind != RegisterKinds.Rejection) return e;
        // R60 (Astra R59 H5): the rules of the TARGET category apply. An older record keeps what it already had only while it keeps
        // its meaning (the same category): setting usage of 3 wheels corrected to an MR reject is a new ordinary rejection, so it is
        // one wheel with its cavity like any other
        var legacy = before is not null && before.Category == p.Category;
        if (o.OneWheelPerPunch && (o.ConfirmedRules || p.Category != RejectCategory.Setting) && p.Quantity != 1 && !(legacy && before!.Quantity == p.Quantity))
            e.Add(OneWheel);
        // R83 follow-up (Astra R83 M1): the HOLD rule stands on its own. "Cavity unreadable" on an MR or CRAM punch is refused whatever
        // else the punch keeps: an older record's missing die (same category) no longer lets a correction, rebook or amendment newly
        // declare the cavity unreadable. Only an older record that was ALREADY booked as unreadable (before the HOLD rule) keeps that
        // as it is when corrected in the same category, so its other fields can still be put right.
        if (o.CavityRequired && p.Category is RejectCategory.MR or RejectCategory.CRAM && p.DieId is null)
        {
            var keptUnreadable = legacy && before!.DieId is null && before.CavityUnreadable == true;
            if (p.CavityUnreadable == true) { if (!o.UnreadableCavityAllowed && !keptUnreadable) e.Add(CavityUnreadable); }
            else if (!(legacy && before!.DieId is null)) e.Add(CavityNeeded);
        }
        // R83: an older record keeps the missing casting date it already had (same category), as it keeps a missing cavity
        if (o.CastingDateAtMachining && p.DetectionStage == Stages.Machining && p.Category is RejectCategory.MR or RejectCategory.CRAM
            && p.CastingDate is null && !(legacy && before!.CastingDate is null))
            e.Add(CastingDateNeeded);
        return e;
    }
}

/// <summary>R74 (plant rule, per-weld booking): each welding operation is its own booking. The Section Incharge records PASS or FAIL
/// per operation, so the same wheel welded twice is two punches, each with its own result. Welding is the matrix operation codes of
/// <c>Register:WeldingOperations</c> (the synthetic catalogue's <c>WELD</c> in groups 1–2, 3B–4 and 5, RCM welding included) or the
/// earlier stages' "Welding" operation. Other rework keeps its number of operations in the earlier profile only: with the confirmed rules every
/// rework booking is one operation (<see cref="PunchRules"/>). New welding work (a punch, a correction or a
/// rebook to welding, an amendment that books welding) is ONE operation; an earlier record of several welds in one booking keeps
/// its count when it is corrected, rebooked or amended (never split after the fact), and may be corrected to one weld; any other
/// count is refused. On with the plant workflow unless <c>Register:OneWeldPerBooking</c> says otherwise.</summary>
public static class WeldRules
{
    public const string Code = "weld_one_operation", AggregateCode = "weld_aggregate_count";
    public static bool IsWelding(RegisterOptions o, string kind, RegisterPayload? p) =>
        kind == RegisterKinds.Rework && p is not null && (BookingPoints.IsReworkGroup(p.ReworkStage)
            ? p.ReworkOperation is { } op && o.WeldingOps.Contains(op, StringComparer.Ordinal)
            : p.ReworkOperation == "Welding");
    /// <summary>Several welds in one booking, as booked before per-weld booking (kept as booked; shown as such).</summary>
    public static bool IsAggregate(RegisterOptions o, string kind, RegisterPayload? p) => IsWelding(o, kind, p) && p!.Operations is > 1;
    /// <summary>Why this payload may not be stored (null when it may): the refusal's code, sentence and its number (sent as the
    /// refusal's argument, so the screen shows it from its own template). <paramref name="before"/>: the version it replaces (a
    /// correction or rebook) or the posted booking it amends; null for a new punch.</summary>
    public static (string Code, string Message, string Arg)? Check(RegisterOptions o, string kind, RegisterPayload p, RegisterPayload? before = null)
    {
        if (!o.OneWeldPerBooking || !IsWelding(o, kind, p) || p.Operations is not int n || n <= 1) return null;
        if (IsAggregate(o, kind, before) && before!.Operations == n) return null;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return IsAggregate(o, kind, before)
            ? (AggregateCode, $"This booking is an earlier record of {before!.Operations} welding operations in one booking, kept as booked. Its number of operations stays {before.Operations}, or is corrected to 1 if only one weld was done; book any other weld as a new punch. Nothing was saved.", before.Operations!.Value.ToString(inv))
            : (Code, $"Each welding operation is its own booking: this entry says {n} welding operations. Book one weld here, then punch each further weld of the wheel as a new booking, so each gets its own PASS or FAIL. Nothing was saved.", n.ToString(inv));
    }
    /// <summary>R75 (Astra R74 H1): approval of a welding amendment refused because the booking in force changed since it was made:
    /// the amendment's number of operations and the number the booking in force records now.</summary>
    public static string AtApproval(string proposed, string inForce) =>
        $"Nothing was approved: this amendment books {proposed} welding operations, but the booking in force now records {inForce}. An earlier several-weld booking keeps the count in force or is corrected to 1. Return this amendment, or record a new one from the booking in force.";
}

/// <summary>Model and die on an entry: casting production (when it ran), warm-up, casting and CRAM rejects carry the model and
/// the die (cavity) that cast the wheel; machining production, MR and setting carry the model. The die must be the model's.</summary>
public static class RegisterMasterRules
{
    public const string DieNeeded = "Choose the die (cavity no.) that cast the wheel.";
    public const string DieOrUnreadable = "Choose the die (cavity no.) that cast the wheel, or tick \"cavity unreadable\".";

    /// <param name="hold">R83 follow-up (Astra R83 L1): the plant's HOLD rule is in force (cavity required, no unreadable exception):
    /// a CRAM reject without its die is never offered "tick cavity unreadable" as the way out.</param>
    public static IReadOnlyList<string> Check(IReadOnlyList<ModelInfo> models, Station station, string kind, RegisterPayload p, bool hold = false)
    {
        var e = new List<string>();
        bool needModel, needDie;
        switch (kind)
        {
            case RegisterKinds.Production:
                needModel = p.Produced > 0; needDie = needModel && station.Stage == Stages.Gdc; break;
            case RegisterKinds.Rejection:
                needModel = true; needDie = p.Category is RejectCategory.WarmUp or RejectCategory.Casting or RejectCategory.CRAM; break;
            default:
                needModel = false; needDie = false; break;
        }
        if (!needModel && p.ModelId is null && p.DieId is null) return e;
        var model = models.FirstOrDefault(m => m.Id == p.ModelId);
        if (model is null) { e.Add(needModel ? "Choose the model." : "Unknown model."); return e; }
        if (!model.IsActive) e.Add("This model is no longer in production.");
        if (p.DieId is int d)
        {
            var die = model.Dies.FirstOrDefault(x => x.Id == d);
            if (die is null) e.Add("This die (cavity) is not one of the model's.");
            else if (!die.IsActive) e.Add("This die (cavity) is retired.");
        }
        // R123: only a reject may have an unreadable cavity. A casting count always names its die.
        else if (needDie && kind == RegisterKinds.Production) e.Add(DieNeeded);
        else if (needDie && p.CavityUnreadable != true) e.Add(hold && p.Category is RejectCategory.MR or RejectCategory.CRAM ? DieNeeded : DieOrUnreadable);
        return e;
    }
}

public static class RegisterCatalogue
{
    /// <summary>The register stage of a station whose rejects are stage-bound (GDC, PO, MC, PT, FI); null otherwise.</summary>
    public static string? RejectStage(Station s) => Stages.Detection.Contains(s.Stage) ? s.Stage : null;

    /// <summary>The options a station's operator sees: for each category, the active options in sheet order. R59: a booking-point
    /// station also sees the rework matrix of its booking points' rework groups; a REWORK station keeps the R55 operations.</summary>
    public static IReadOnlyList<DefectOption> ForStation(IReadOnlyList<DefectOption> all, Station s, IReadOnlyList<BookingPoint>? points = null)
    {
        if (!s.Kinds.Contains(RegisterKinds.Rejection) && !s.Kinds.Contains(RegisterKinds.Rework)) return [];
        if (s.Stage == "REWORK") return all.Where(d => d.IsActive && d.Category is "ReworkOperation" or "ReworkCause" && !BookingPoints.IsReworkGroup(d.Stage)).OrderBy(d => d.SortOrder).ToList();
        var groups = s.Kinds.Contains(RegisterKinds.Rework) ? BookingPoints.ReworkGroupsAt(points ?? BookingPoints.Default, s.Stage) : new HashSet<string>();
        return all.Where(d => d.IsActive && (d.Category is "ReworkOperation" or "ReworkCause" ? groups.Contains(d.Stage) : d.Stage == s.Stage && s.Kinds.Contains(RegisterKinds.Rejection)))
            .OrderBy(d => d.SortOrder).ToList();
    }

    /// <summary>The same rule on Save, correction and rebook: every choice must be an ACTIVE catalogue row of the booking's stage (or
    /// rework group). R59: a retired choice is named as retired, so the person correcting it knows why it must change; the stored
    /// booking keeps it.</summary>
    public static IReadOnlyList<string> Check(IReadOnlyList<DefectOption> all, Station station, string kind, RegisterPayload p, IReadOnlyList<BookingPoint>? points = null)
    {
        points ??= BookingPoints.Default;
        var e = new List<string>();
        var active = all.Where(d => d.IsActive).ToList();
        string Retired(string what, string? name) => $"\"{name}\" was retired from the {what} list; choose one in use now.";
        if (kind == RegisterKinds.Rejection)
        {
            var stage = RejectStage(station);
            if (stage is null) { e.Add("Rejects are not punched at this station."); return e; }
            if (p.DetectionStage != stage) e.Add($"At this station rejects are found at {stage}; choose a {stage} defect.");
            var bp = BookingPoints.ForReject(points, p.DetectionStage, p.Category);
            if (p.Category is not null && bp is null) e.Add($"{p.Category} is not booked at {p.DetectionStage}.");
            else if (p.BookingPoint is not null && bp is not null && p.BookingPoint != bp.Code) e.Add($"A {p.Category} reject at {p.DetectionStage} is booked at booking point {bp.Code}, not {p.BookingPoint}.");
            if (p.Category is RejectCategory.Casting or RejectCategory.MR or RejectCategory.CRAM)
            {
                var opt = active.FirstOrDefault(d => d.Stage == p.DetectionStage && d.Category == p.Category && d.Name == p.Defect);
                if (opt is null) e.Add(all.Any(d => d.Stage == p.DetectionStage && d.Category == p.Category && d.Name == p.Defect) ? Retired($"{p.DetectionStage} {p.Category}", p.Defect) : $"Choose the defect from the {p.DetectionStage} {p.Category} list.");
                else if (opt.RequiresRemark && string.IsNullOrWhiteSpace(p.Remarks)) e.Add("Say what the defect was in the remarks (\"Others\").");
            }
            else if (p.Category == RejectCategory.Setting && !active.Any(d => d.Stage == p.DetectionStage && d.Category == RejectCategory.Setting))
                e.Add("Machine setting is not punched at this stage.");
            else if (p.Category is RejectCategory.WarmUp or RejectCategory.Setting && !string.IsNullOrWhiteSpace(p.Defect))
                e.Add("Warm-up and setting rejects have no defect name.");
        }
        else if (kind == RegisterKinds.Rework && BookingPoints.IsReworkGroup(p.ReworkStage))
        {
            // R59: booking point -> its rework group -> operation -> phenomenon, all from the catalogue
            var bp = points.FirstOrDefault(x => x.Code == p.BookingPoint);
            if (bp is null) { e.Add("Choose the booking point."); return e; }
            if (bp.Stage != station.Stage) e.Add($"Booking point {bp.Code} ({bp.Name}) is not booked at this station.");
            if (bp.ReworkGroup != p.ReworkStage) e.Add($"Booking point {bp.Code} books rework of group {bp.ReworkGroup}, not {p.ReworkStage}.");
            var op = active.FirstOrDefault(d => d.Category == "ReworkOperation" && d.Stage == p.ReworkStage && d.Operation == p.ReworkOperation);
            if (op is null) { e.Add(all.Any(d => d.Category == "ReworkOperation" && d.Stage == p.ReworkStage && d.Operation == p.ReworkOperation) ? Retired($"{p.ReworkStage} rework", p.ReworkOperation) : $"This rework operation is not in the {p.ReworkStage} matrix."); return e; }
            var ph = active.FirstOrDefault(d => d.Category == "ReworkCause" && d.Stage == p.ReworkStage && d.Operation == p.ReworkOperation && d.Name == p.Defect);
            if (ph is null) e.Add(all.Any(d => d.Category == "ReworkCause" && d.Stage == p.ReworkStage && d.Operation == p.ReworkOperation && d.Name == p.Defect) ? Retired($"{op.Name} phenomenon", p.Defect) : $"\"{p.Defect}\" is not a phenomenon of {op.Name} in the {p.ReworkStage} matrix.");
            else if (ph.RequiresRemark && string.IsNullOrWhiteSpace(p.Remarks)) e.Add("Say what it was in the remarks (\"Others\").");
        }
        else if (kind == RegisterKinds.Rework)
        {
            if (!active.Any(d => d.Category == "ReworkOperation" && d.Stage == p.ReworkStage && d.Operation == p.ReworkOperation))
                e.Add($"{p.ReworkOperation} rework is not done at {p.ReworkStage}.");
            var causes = active.Where(d => d.Category == "ReworkCause" && d.Stage == p.ReworkStage && d.Operation == p.ReworkOperation).ToList();
            if (causes.Count > 0)
            {
                var c = causes.FirstOrDefault(d => d.Name == p.Defect);
                if (c is null) e.Add("Choose the rework cause from the list.");
                else if (c.RequiresRemark && string.IsNullOrWhiteSpace(p.Remarks)) e.Add("Say what the cause was in the remarks (\"Other\").");
            }
            else if (!string.IsNullOrWhiteSpace(p.Defect)) e.Add("This rework operation has no cause to choose.");
        }
        return e;
    }
}

/// <summary>Die comparison: every rate is shown with its exposure (wheels cast); under the threshold it is provisional. MR is
/// excluded (made in machining, not by the die).</summary>
public static class DieRules
{
    public const int ProvisionalExposure = 2000;   // provisional threshold, pending plant sign-off
    /// <param name="WheelsCast">R128 (D7): null when the die has no count, or one without a number. Never shown as 0.</param>
    public sealed record DieRow(string Die, long? WheelsCast, int CastingOriginRejects, decimal? Rate, bool Provisional);
    /// <summary>Die figures from posted register facts: wheels cast (casting production on the die), and the die's
    /// casting-origin rejects: warm-up and casting defects at GDC plus CRAM found later. MR and setting are not the die's.</summary>
    public static IReadOnlyList<DieRow> FromFacts(IReadOnlyList<PostedFact> facts, IReadOnlySet<int> castingShops, Func<int, string> dieName)
    {
        var withDie = facts.Where(f => f.Payload.DieId is int).ToList();
        return Compare(withDie.GroupBy(f => f.Payload.DieId!.Value).Select(g => (
            dieName(g.Key),
            Cast(g.Where(f => f.Kind == RegisterKinds.Production && f.Payload.ProductionStage == null && castingShops.Contains(f.ShopId)).ToArray()),
            g.Where(f => f.Kind == RegisterKinds.Rejection && f.Payload.Category is RejectCategory.WarmUp or RejectCategory.Casting).Sum(f => f.Payload.Quantity ?? 0),
            g.Where(f => f.Kind == RegisterKinds.Rejection && f.Payload.Category == RejectCategory.CRAM).Sum(f => f.Payload.Quantity ?? 0),
            0)));
        static long? Cast(PostedFact[] counts) => counts.Length == 0 || counts.Any(f => f.Payload.Produced is null) ? null : counts.Sum(f => (long)f.Payload.Produced!.Value);
    }

    public static IReadOnlyList<DieRow> Compare(IEnumerable<(string Die, long? Cast, int Cr, int Cram, int Mr)> dies) =>
        dies.Select(d => new DieRow(d.Die, d.Cast, d.Cr + d.Cram, d.Cast > 0 ? Math.Round(100m * (d.Cr + d.Cram) / d.Cast.Value, 2, MidpointRounding.AwayFromZero) : null, !(d.Cast >= ProvisionalExposure)))
            .OrderByDescending(r => r.Provisional ? -1 : r.Rate ?? -1).ToList();
}

/// <summary>WIP: a count is a snapshot, never a movement. Opening, receipts, issues, returns, adjustments and closing are kept apart.</summary>
public static class WipRules
{
    public sealed record WipLine(string Location, int? Opening, int Receipts, int Issues, int Returns, int? Closing, int? Adjustment, string Note);

    public sealed record PeriodStock(WipLine Figures, int OpeningCounts, int ClosingCounts)
    {
        public int? ExpectedClosing => Figures.Opening + Figures.Receipts + Figures.Returns - Figures.Issues;
    }

    public static IReadOnlyList<PeriodStock> ForPeriod(IReadOnlyList<PostedFact> facts, DateOnly from, DateOnly to)
    {
        var period = facts.Where(f => f.ProductionDate >= from && f.ProductionDate <= to).ToList();
        var rows = new List<PeriodStock>();
        foreach (var location in new[] { Stages.HeatTreatment, Stages.Machining })
        {
            var counts = period.Where(f => f.Kind == RegisterKinds.WipCount && f.Payload.WipLocation == location).ToList();
            var opening = counts.Where(f => f.ProductionDate == from && f.Payload.WipBoundary == "Opening").ToList();
            var closing = counts.Where(f => f.ProductionDate == to && f.Payload.WipBoundary == "Closing").ToList();
            var figures = Reconcile(location, opening.Count == 1 ? opening[0].Payload.CountedQuantity : null,
                period, closing.Count == 1 ? closing[0].Payload.CountedQuantity : null);
            rows.Add(new PeriodStock(figures, opening.Count, closing.Count));
        }
        return rows;
    }

    public static WipLine Reconcile(string location, int? openingCount, IReadOnlyList<PostedFact> movements, int? closingCount)
    {
        var mv = movements.Where(f => f.Kind == RegisterKinds.Transfer).Select(f => f.Payload).ToList();
        int receipts = mv.Where(p => p.ToLocation == location && p.Direction == "Transfer").Sum(p => p.Quantity ?? 0);
        int returns = mv.Where(p => p.ToLocation == location && p.Direction == "Return").Sum(p => p.Quantity ?? 0);
        int issues = mv.Where(p => p.FromLocation == location).Sum(p => p.Quantity ?? 0);
        int? expected = openingCount is int o ? o + receipts + returns - issues : null;
        int? adj = expected is int e && closingCount is int c ? c - e : null;
        var note = openingCount is null ? "opening count missing: no adjustment can be worked out"
            : closingCount is null ? "closing count missing" : adj == 0 ? "counts agree with movements" : $"count differs from movements by {adj:+#;-#;0}: an adjustment for the plant to explain";
        return new WipLine(location, openingCount, receipts, issues, returns, closingCount, adj, note);
    }
}

/// <summary>
/// Which machines work at a station, and which are expected to have a production count. A plant has several GDC casting
/// machines, several machining machines and several leak-testing machines; the administrator maps each machine to the one
/// station where it works (db/19 qa.RegisterStationMachines). Once any machine of a shop is mapped, the mapping decides:
/// a station offers only its own machines, and only machines at a station that records Production are expected to have a
/// count (a leak tester is never "count missing"). A shop with nothing mapped keeps the earlier rule: every machine of the
/// shop is at each of its stations and is expected to have a count.
/// </summary>
public static class StationMachines
{
    // Mapping an inspection station must not switch off the primary shop roster.
    // Retain the strict mapped mode once a primary station is explicitly mapped.
    private static bool PrimaryMapped(IReadOnlyList<Station> all, int shopId) =>
        all.Any(s => s.ShopId == shopId && !Stages.NoMachine(s.Stage) && s.Machines.Count > 0);

    private static IReadOnlyList<int> Unassigned(IReadOnlyList<Station> all, int shopId, IReadOnlyList<int> roster) =>
        roster.Except(all.Where(s => s.ShopId == shopId && Stages.NoMachine(s.Stage)).SelectMany(s => s.Machines)).ToList();

    public static IReadOnlyList<int> AtStation(Station station, IReadOnlyList<Station> all, IReadOnlyList<int> shopRoster)
    {
        if (station.Machines.Count > 0 || PrimaryMapped(all, station.ShopId))
            return shopRoster.Where(station.Machines.Contains).ToList();
        return Unassigned(all, station.ShopId, shopRoster);
    }

    public static IReadOnlyList<int> Producing(int shopId, IReadOnlyList<Station> all, IReadOnlyList<int> shopRoster)
    {
        if (!PrimaryMapped(all, shopId)) return Unassigned(all, shopId, shopRoster);
        var producing = all.Where(s => s.ShopId == shopId && !Stages.NoMachine(s.Stage) &&
            s.Kinds.Contains(RegisterKinds.Production)).SelectMany(s => s.Machines).ToHashSet();
        return shopRoster.Where(producing.Contains).ToList();
    }

    /// <summary>A station with machines mapped needs the machine on every entry that names one: production, rejects and leak tests
    /// (the leak tester that ran the test).</summary>
    public static bool NeedsMachine(string kind) => kind is RegisterKinds.Production or RegisterKinds.Rejection or RegisterKinds.LeakTest;

    /// <summary>B3 (Astra M1): the stations as they stood during [fromUtc, toUtc). A machine belongs to every station it was at
    /// for any part of the window: today's map, unwound through the recorded changes. A machine moved mid-shift is at both
    /// stations for that shift (either operator may punch it), and moving it today leaves yesterday's stations as they were.
    /// A machine's first placement (from no station) reaches back: before it, the machine was at that station.</summary>
    public static IReadOnlyList<Station> During(IReadOnlyList<Station> current, IReadOnlyList<StationMapChange> changes, DateTime fromUtc, DateTime toUtc)
    {
        if (changes.Count == 0) return current;
        var now = current.SelectMany(s => s.Machines.Select(m => (m, s.Code))).GroupBy(x => x.m).ToDictionary(g => g.Key, g => (string?)g.First().Code);
        var add = new Dictionary<string, HashSet<int>>(); var remove = new Dictionary<string, HashSet<int>>();
        foreach (var g in changes.GroupBy(c => c.MachineId))
        {
            var list = g.OrderBy(c => c.EffectiveFrom).ThenBy(c => c.ChangedAt).ToList();
            // The station at the window's start: the last change at or before it; with none, what the first change replaced.
            // A machine's FIRST placement (it was at no station before) is where it has always worked: plant set-up maps the
            // machines once, on the day the register starts, and the days before that keep the same stations (B3 trial finding:
            // otherwise every shift before set-up day sees an unmapped shop and counts leak testers as "count missing").
            var atStart = list.LastOrDefault(c => c.EffectiveFrom <= fromUtc) is { } last ? last.StationCode
                : list[0].PreviousStation ?? list[0].StationCode;
            var during = new HashSet<string?> { atStart };
            foreach (var c in list.Where(c => c.EffectiveFrom > fromUtc && c.EffectiveFrom < toUtc)) during.Add(c.StationCode);
            var cur = now.GetValueOrDefault(g.Key);
            foreach (var st in during.OfType<string>()) if (st != cur) (add.TryGetValue(st, out var a) ? a : add[st] = []).Add(g.Key);
            if (cur is not null && !during.Contains(cur)) (remove.TryGetValue(cur, out var r) ? r : remove[cur] = []).Add(g.Key);
        }
        return current.Select(s =>
        {
            var ids = s.Machines.Where(m => !(remove.TryGetValue(s.Code, out var r) && r.Contains(m))).Concat(add.TryGetValue(s.Code, out var a) ? a : []).Distinct().OrderBy(x => x).ToList();
            return s with { MachineIds = ids };
        }).ToList();
    }
}
