namespace Quality.Core.Register;

/// <summary>A quantity with the number of bookings it came from (shown side by side: 12 wheels from 3 bookings).</summary>
public sealed record SheetCell(int Qty, int Bookings)
{
    public static readonly SheetCell Zero = new(0, 0);
}

/// <summary>One detail row of a revised rejection sheet: a model and cavity (never a shift: a cavity labelled S1 is not shift S1).
/// Cavity is the die's cavity number, "unreadable" when the maker could not read it, or "not recorded".</summary>
public sealed record SheetRow(string Model, string Cavity, IReadOnlyDictionary<string, SheetCell> Cells, SheetCell Total, SheetCell? WarmUp);

/// <summary>
/// R59: one of the six revised rejection sheets, built from approved bookings. Columns are the booking point's catalogue labels in
/// sheet order (a retired option appears only when an approved booking used it). <paramref name="TotalRule"/> says what the
/// printed Total adds up, exactly as the sheet's own formula: GDC leaves Warm-Up out of Total (Warm-Up has its own column C);
/// Machining MR leaves SETTING out of Total (usage that adds 0, R59 revised); the CRAM sheets and Post Operations add their defects.
/// </summary>
public sealed record SheetView(string Point, string Name, string Stage, IReadOnlyList<string> Columns, string TotalRule, IReadOnlyList<SheetRow> Rows, SheetRow TotalRow,
    bool HasWarmUp, bool HasSetting, bool CastingDayShift);

/// <summary>R59: a rework report line: booking point, operation and phenomenon, operations counted (not wheels) beside the bookings.
/// Dpr: the Detailed Rework Data column it is exported to, or "unmapped" (a new matrix operation with no column yet).</summary>
public sealed record ReworkLine(string Group, string GroupName, string BookingPoint, string Operation, string OperationName, int? OptionNo, string Phenomenon, int? PhenomenonNo,
    int Operations, int Bookings, string Dpr);

/// <summary>R59: one line of the bridge: the sheet's printed figure, the register's headline and the DPR measure it feeds, with
/// what makes them differ (Warm-Up out of the GDC Total; SETTING out of the MR Total and adding 0, R59 revised). Agrees compares the
/// sheet with the register; the DPR figure can differ by rule (setting 0, unmapped rework), and its note says why.</summary>
public sealed record BridgeLine(string Measure, string Printed, int PrintedQty, string Headline, int HeadlineQty, string DprMeasure, int? DprQty, bool Agrees, string Note);

/// <summary>
/// R59: the register's approved bookings laid out as the plant's six revised rejection sheets and the rework matrix, with the bridge
/// from each printed total to the register headline and the DPR measure. Status: "complete" only when nothing in the range is
/// still waiting (verification, approval, a returned booking, an amendment) and every booking found its sheet; "incomplete" names
/// each unresolved item; "unavailable" names the dependency that could not be read. Detail rows come first, totals after.
/// </summary>
public sealed record SheetViews(DateOnly From, DateOnly To, string Status, IReadOnlyList<string> Unresolved, IReadOnlyList<SheetView> Views, IReadOnlyList<ReworkLine> Rework,
    IReadOnlyList<BridgeLine> Bridge, IReadOnlyList<string> Notes, bool Synthetic, SheetChecks? Checks = null)
{
    /// <summary>R60 (Astra R59 M4): "awaiting_reconciliation": the stage sheets agree with the register, but the leak tester and the
    /// Air Leakage bookings differ, or rework operations have no DPR column yet. Quality reconciles them; nothing is filled in.</summary>
    public const string Complete = "complete", Incomplete = "incomplete", Unavailable = "unavailable", AwaitingReconciliation = "awaiting_reconciliation";
    public static SheetViews NotAvailable(DateOnly from, DateOnly to, string what, bool synthetic) =>
        new(from, to, Unavailable, [what], [], [], [], [], synthetic);
}
/// <summary>R60 (Astra R59 M4): the three results the overall status is made of, each on its own.
/// StageSheets: "agree" or "incomplete" (a booking waiting, a source missing, a printed total that differs);
/// Leak: "agree" or "differs" (tester failures against Air Leakage rejections at machining);
/// DprCoverage: "mapped" or "unmapped" (rework operations with no DPR column yet, with their number in UnmappedOperations).</summary>
public sealed record SheetChecks(string StageSheets, string Leak, string DprCoverage, int UnmappedOperations);

public static class RegisterSheetViews
{
    public const string CavityUnreadable = "unreadable", CavityNotRecorded = "not recorded";
    public const string WarmUpColumn = "Warm-Up", SettingColumn = "SETTING", Unmapped = "unmapped";

    /// <param name="facts">approved (posted) bookings of the range</param>
    /// <param name="waiting">what is still unresolved in the range (bookings awaiting verification or approval, returned, amendments),
    /// each a sentence naming it; any makes the views incomplete</param>
    public static SheetViews Build(DateOnly from, DateOnly to, IReadOnlyList<PostedFact> facts, IReadOnlyList<DefectOption> catalogue, IReadOnlyList<ModelInfo> models,
        IReadOnlyList<BookingPoint> points, IReadOnlyList<string> waiting, bool synthetic, DprLayout? layout = null)
    {
        layout ??= DprLayout.FromOptions(catalogue);
        var modelName = models.ToDictionary(m => m.Id, m => m.ModelName);
        var cavity = models.SelectMany(m => m.Dies).ToDictionary(d => d.Id, d => d.CavityNo);
        string Model(RegisterPayload p) => p.ModelId is int id && modelName.TryGetValue(id, out var n) ? n : RegisterDpr.NoModel;
        string Cavity(RegisterPayload p) => p.CavityUnreadable == true ? CavityUnreadable : p.DieId is int d && cavity.TryGetValue(d, out var c) ? c : CavityNotRecorded;
        var unresolved = new List<string>(waiting);
        var notes = new List<string>();
        var rejects = facts.Where(f => f.Kind == RegisterKinds.Rejection).ToList();
        var views = new List<SheetView>();
        var placed = new HashSet<Guid>();
        foreach (var bp in points)
        {
            var mine = rejects.Where(f => BookingPoints.ForReject(points, f.Payload.DetectionStage, f.Payload.Category)?.Code == bp.Code).ToList();
            foreach (var f in mine) placed.Add(f.SubmissionId);
            var warm = bp.Categories.Contains(RejectCategory.WarmUp);
            var setting = bp.Categories.Contains(RejectCategory.Setting);
            var defectCats = bp.Categories.Where(c => c is RejectCategory.Casting or RejectCategory.MR or RejectCategory.CRAM).ToHashSet();
            var used = mine.Where(f => defectCats.Contains(f.Payload.Category!)).Select(f => f.Payload.Defect ?? "").ToHashSet(StringComparer.Ordinal);
            var cols = catalogue.Where(o => o.Stage == bp.Stage && defectCats.Contains(o.Category) && (o.IsActive || used.Contains(o.Name))).OrderBy(o => o.SortOrder).Select(o => o.Name)
                .Distinct(StringComparer.Ordinal).ToList();
            foreach (var u in used.Where(u => !cols.Contains(u)).OrderBy(u => u, StringComparer.Ordinal))
            {
                cols.Add(u);
                notes.Add($"{bp.Name}: \"{(u.Length == 0 ? "(no defect)" : u)}\" is not in the catalogue; shown in its own column.");
            }
            if (setting) cols.Add(SettingColumn);
            string? ColOf(PostedFact f) => f.Payload.Category == RejectCategory.Setting ? SettingColumn : defectCats.Contains(f.Payload.Category!) ? f.Payload.Defect ?? "" : null;
            SheetCell Cell(IEnumerable<PostedFact> x) { var l = x.ToList(); return new SheetCell(l.Sum(f => f.Payload.Quantity ?? 0), l.Select(f => f.SubmissionId).Distinct().Count()); }
            // the printed Total: every defect column, never Warm-Up and (R59 revised, plant rule) never SETTING: setting usage adds 0
            bool InTotal(PostedFact f) => f.Payload.Category is not (RejectCategory.WarmUp or RejectCategory.Setting);
            SheetRow Row(string model, string cav, IReadOnlyList<PostedFact> x) => new(model, cav,
                cols.ToDictionary(c => c, c => Cell(x.Where(f => ColOf(f) == c)), StringComparer.Ordinal),
                Cell(x.Where(InTotal)), warm ? Cell(x.Where(f => f.Payload.Category == RejectCategory.WarmUp)) : null);
            var rows = mine.GroupBy(f => (M: Model(f.Payload), C: Cavity(f.Payload)))
                .OrderBy(g => g.Key.M, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Key.C == CavityUnreadable || g.Key.C == CavityNotRecorded ? 1 : 0).ThenBy(g => g.Key.C, StringComparer.OrdinalIgnoreCase)
                .Select(g => Row(g.Key.M, g.Key.C, g.ToList())).ToList();
            var rule = warm ? "Total = the defect columns; Warm-Up (column C) is not in Total"
                : setting ? "Total = the MR columns; SETTING is usage and adds 0"
                : "Total = the defect columns";
            views.Add(new SheetView(bp.Code, bp.Name, bp.Stage, cols, rule, rows, Row("Total", "", mine), warm, setting, bp.Stage is Stages.PreTreatment or Stages.Final));   // R82 (Sonnet check B): PO records no casting day
        }
        foreach (var f in rejects.Where(f => !placed.Contains(f.SubmissionId)))
            unresolved.Add($"A {f.Payload.Category} reject found at {f.Payload.DetectionStage} on {f.ProductionDate:d MMM} ({f.Payload.Quantity} wheels) has no booking point in the configured table.");

        // the rework report: operations by booking point, operation and phenomenon (matrix), or by the earlier stage and operation
        var reworkFacts = facts.Where(f => f.Kind == RegisterKinds.Rework).ToList();
        var rework = new List<ReworkLine>();
        foreach (var g in reworkFacts.GroupBy(f => (Group: f.Payload.ReworkStage ?? "", Bp: f.Payload.BookingPoint ?? "", Op: f.Payload.ReworkOperation ?? "", Ph: f.Payload.Defect ?? "")))
        {
            var op = catalogue.FirstOrDefault(o => o.Category == "ReworkOperation" && o.Stage == g.Key.Group && o.Operation == g.Key.Op);
            var ph = catalogue.FirstOrDefault(o => o.Category == "ReworkCause" && o.Stage == g.Key.Group && o.Operation == g.Key.Op && o.Name == g.Key.Ph);
            var col = layout.Rework.FirstOrDefault(c => c.Stage == g.Key.Group && c.Operation == g.Key.Op && (c.Cause is null || c.Cause == g.Key.Ph));
            var matrix = BookingPoints.IsReworkGroup(g.Key.Group);
            rework.Add(new ReworkLine(g.Key.Group, BookingPoints.ReworkGroups.FirstOrDefault(r => r.Code == g.Key.Group)?.Name ?? $"{g.Key.Group} (earlier rework)", g.Key.Bp,
                g.Key.Op, op?.Name ?? g.Key.Op, op?.OptionNo, g.Key.Ph, ph?.OptionNo, g.Sum(f => f.Payload.Operations ?? 0), g.Select(f => f.SubmissionId).Distinct().Count(),
                col is not null ? $"{DprSheets.Rework} {Xlsx.ColName(col.Col)}" : matrix ? Unmapped : $"{DprSheets.Rework} (new column)"));
        }
        rework = rework.OrderBy(r => BookingPoints.ReworkGroups.Select(x => x.Code).ToList().IndexOf(r.Group) is var i && i < 0 ? 99 : i).ThenBy(r => r.Group).ThenBy(r => r.OptionNo ?? 999).ThenBy(r => r.Operation)
            .ThenBy(r => r.PhenomenonNo ?? 999).ThenBy(r => r.Phenomenon, StringComparer.Ordinal).ToList();
        foreach (var u in rework.Where(r => r.Dpr == Unmapped))
            notes.Add($"{u.GroupName} · {u.OperationName} · {u.Phenomenon}: {u.Operations} operations have no Detailed Rework Data column yet (unmapped; plant decision). They count in the register.");

        // the bridge: each printed total → the register headline → the DPR measure, computed apart and compared
        int Q(Func<PostedFact, bool> w) => rejects.Where(w).Sum(f => f.Payload.Quantity ?? 0);
        SheetView? V(string stage, string cat) => BookingPoints.ForReject(points, stage, cat) is { } p ? views.FirstOrDefault(v => v.Point == p.Code) : null;
        var gdc = V(Stages.Gdc, RejectCategory.Casting); var po = V(Stages.PostOps, RejectCategory.Casting); var mr = V(Stages.Machining, RejectCategory.MR);
        var cramMc = V(Stages.Machining, RejectCategory.CRAM); var cramPt = V(Stages.PreTreatment, RejectCategory.CRAM); var cramFi = V(Stages.Final, RejectCategory.CRAM);
        int Tot(SheetView? v) => v?.TotalRow.Total.Qty ?? 0;
        var warmUp = gdc?.TotalRow.WarmUp?.Qty ?? 0;
        var settingQ = mr is not null && mr.TotalRow.Cells.TryGetValue(SettingColumn, out var sc) ? sc.Qty : 0;
        var hWarm = Q(f => f.Payload.Category == RejectCategory.WarmUp);
        var hCastGdc = Q(f => f.Payload.Category == RejectCategory.Casting && f.Payload.DetectionStage == Stages.Gdc);
        var hCastPo = Q(f => f.Payload.Category == RejectCategory.Casting && f.Payload.DetectionStage == Stages.PostOps);
        var hSetting = Q(f => f.Payload.Category == RejectCategory.Setting);
        var hMr = Q(f => f.Payload.Category == RejectCategory.MR);
        int hCram(string s) => Q(f => f.Payload.Category == RejectCategory.CRAM && f.Payload.DetectionStage == s);
        // R59 revised (plant rule, 7 Dec): setting usage adds 0 to MR, CR and total rejection; Warm-Up is in total rejection once
        var hCr = hWarm + hCastGdc + hCastPo;
        var hTotal = hCr + hMr + hCram(Stages.Machining) + hCram(Stages.PreTreatment) + hCram(Stages.Final);
        var printedTotal = warmUp + Tot(gdc) + Tot(po) + Tot(mr) + Tot(cramMc) + Tot(cramPt) + Tot(cramFi);
        var rcm = reworkFacts.Where(f => RcmRule.IsRcm(f.Payload)).Sum(f => f.Payload.Operations ?? 0);
        var rwAll = reworkFacts.Sum(f => f.Payload.Operations ?? 0);
        var rwMapped = rework.Where(r => r.Dpr != Unmapped).Sum(r => r.Operations);
        // R59 revised (plant rule, 7 Dec): a leak-test reject is never retested; the failed wheel is one rejection (Air Leakage at
        // machining), never a second wheel. Tester failures (wheels with a FAIL, counted once) are reconciled with those bookings.
        var leakFailed = facts.Where(f => f.Kind == RegisterKinds.LeakTest && f.Payload.LeakResult == "Fail" && !string.IsNullOrWhiteSpace(f.Payload.WheelId))
            .Select(f => f.Payload.WheelId!.Trim().ToUpperInvariant()).Distinct().Count();
        var hAirLeak = Q(f => LeakRule.IsAirLeakage(f.Payload));
        var bridge = new List<BridgeLine>
        {
            new("Warm-Up", "GDC column C (Warm-Up)", warmUp, "Warm-Up (in CR)", hWarm, "Rej. Trends: Warm-up; GDC Stage: Warm-up", hWarm, warmUp == hWarm,
                "Warm-Up is not in the GDC sheet's Total; it is part of CR and shown on its own."),
            new("GDC casting defects", "GDC Total (AE)", Tot(gdc), "Casting defects found at GDC (in CR)", hCastGdc, "GDC Stage defect columns", hCastGdc, Tot(gdc) == hCastGdc,
                "The GDC Total adds the defect columns only (D:AD)."),
            new("Post Operations casting defects", "Post Operations Total (AD)", Tot(po), "Casting defects found at Post Operations (in CR)", hCastPo, "GDC Stage, under each option's DPR heading", hCastPo, Tot(po) == hCastPo,
                "Post Operations has no Warm-Up. Its defects go to the GDC Stage sheet under the DPR heading set in the catalogue (plant decision)."),
            new("Setting usage", "Machining MR column SETTING (H)", settingQ, "Machine setting usage (adds 0)", hSetting, "\"Setting usage\" sheet; Rej. Trends Machine setting and MR SETTING are 0", 0, settingQ == hSetting,
                "An operational count of wheels used to set machines: it adds 0 to MR, CR and total rejection (plant rule)."),
            new("MR", "Machining MR Total (W)", Tot(mr), "MR", hMr, "Rej. Trends: MR", hMr, Tot(mr) == hMr,
                "The MR Total adds the MR defect columns only; SETTING is not in it."),
            new("CR", "Warm-Up + GDC Total + Post Operations Total", warmUp + Tot(gdc) + Tot(po), "CR", hCr, "Rej. Trends: CR", hCr, warmUp + Tot(gdc) + Tot(po) == hCr, "CR = Warm-Up + casting defects (GDC and Post Operations); setting adds 0."),
            new("CRAM at machining", "Machining CRAM Total", Tot(cramMc), "CRAM (machining)", hCram(Stages.Machining), "Machine shop CRAM", hCram(Stages.Machining), Tot(cramMc) == hCram(Stages.Machining), ""),
            new("CRAM at PT", "PT CRAM Total", Tot(cramPt), "CRAM (PT)", hCram(Stages.PreTreatment), "PT", hCram(Stages.PreTreatment), Tot(cramPt) == hCram(Stages.PreTreatment), ""),
            new("CRAM at FI", "FI CRAM Total (AI)", Tot(cramFi), "CRAM (FI)", hCram(Stages.Final), "FI", hCram(Stages.Final), Tot(cramFi) == hCram(Stages.Final), ""),
            new("Total rejection", "Warm-Up + every sheet's Total", printedTotal, "Total rejection approved (wheels, Warm-Up included once)", hTotal, "Rej. Trends: CR + MR + CRAM", hTotal, printedTotal == hTotal,
                $"Each printed Total leaves Warm-Up out ({warmUp} on GDC); the headline adds it once. Setting usage adds 0."),
            new("RCM", "Rework 1–2 operations", rcm, "of which RCM (rework at the casting shop)", rcm, "Detailed Rework Data: RCM columns", null, true,
                "Operations, not wheels; inside total rework once (plant rule), never in a rejection total. The morning dashboard v39 rework total leaves RCM out."),
            new("Rework operations", "Rework report total", rework.Sum(r => r.Operations), "Total rework approved (operations, RCM included)", rwAll, "Detailed Rework Data (mapped columns)", rwMapped, rework.Sum(r => r.Operations) == rwAll,
                rwAll == rwMapped ? "Operations, not wheels: no unique-wheel or first-pass-yield figure is drawn from them." : $"{rwAll - rwMapped} operations are unmapped (no Detailed Rework Data column yet); they stay in the register and are listed in the notes."),
        };
        // the leak line is a reconciliation flag between two records (the tester and the booking), not a gap in the sheets
        var leakLine = new BridgeLine(LeakRule.Measure, "Leak tester failures (wheels, a retest counted once)", leakFailed, "Air Leakage rejections at machining (CRAM, wheels)", hAirLeak,
            "Machine shop CRAM: Air Leakage", hAirLeak, leakFailed == hAirLeak,
            "A wheel that fails the leak test is never retested; it is one rejection, booked as Air Leakage, never as a second wheel. How the tester failure becomes the scrap booking is plant decision 5.");
        foreach (var b in bridge.Where(b => !b.Agrees)) unresolved.Add($"Bridge \"{b.Measure}\": the sheet shows {b.PrintedQty}, the register {b.HeadlineQty}.");
        bridge.Add(leakLine);
        if (!leakLine.Agrees) notes.Add(LeakRule.Flag(leakFailed, hAirLeak));
        // R60 (Astra R59 M4): the stage-sheet arithmetic, the leak reconciliation and the DPR coverage of rework are reported apart. The
        // range is "complete" only when all three agree; with the sheets agreeing but a leak difference or unmapped rework operations
        // still open it is "awaiting_reconciliation" (all four operations stay listed; no scrap booking is made up)
        var unmapped = rwAll - rwMapped;
        var checks = new SheetChecks(unresolved.Count == 0 ? "agree" : "incomplete", leakLine.Agrees ? "agree" : "differs", unmapped == 0 ? "mapped" : "unmapped", unmapped);
        var awaiting = new List<string>();
        if (!leakLine.Agrees) awaiting.Add($"Awaiting Quality reconciliation: leak tester failures {leakFailed}, Air Leakage rejections {hAirLeak}.");
        if (unmapped > 0) awaiting.Add($"Awaiting a DPR column: {unmapped} rework operation(s) are not mapped to the Detailed Rework Data (plant decision 5).");
        var status = unresolved.Count > 0 ? SheetViews.Incomplete : awaiting.Count > 0 ? SheetViews.AwaitingReconciliation : SheetViews.Complete;
        return new SheetViews(from, to, status, [.. unresolved, .. awaiting], views, rework, bridge, notes, synthetic, checks);
    }
}

/// <summary>R59 revised (plant rule, 7 Dec): a leak-test reject is never retested. The tester's failures are reconciled with the Air
/// Leakage rejections booked at machining (CRAM); a difference is flagged by name, never filled in with a second wheel.</summary>
public static class LeakRule
{
    public const string Measure = "Leak test vs Air Leakage", AirLeakage = "AIR LEAKAGE";
    public static bool IsAirLeakage(RegisterPayload p) => p.Category == RejectCategory.CRAM && p.DetectionStage == Stages.Machining
        && string.Equals(p.Defect?.Trim(), AirLeakage, StringComparison.OrdinalIgnoreCase);
    public static string Flag(int failed, int booked) => failed > booked
        ? $"Flag: the leak tester failed {failed} wheel(s) but {booked} Air Leakage rejection(s) are approved at machining: {failed - booked} failure(s) not yet booked as scrap."
        : $"Flag: {booked} Air Leakage rejection(s) are approved at machining but the leak tester recorded {failed} failed wheel(s): {booked - failed} booking(s) with no tester failure in the register.";
}
