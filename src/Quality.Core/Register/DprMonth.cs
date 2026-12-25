namespace Quality.Core.Register;

/// <summary>
/// Stage B3: the month in the shape of the plant's Daily Production Rejection Report (DPR) workbook. Built from the register's
/// approved entries (<see cref="RegisterDpr.Build"/>), or read from the plant's own workbook (<see cref="DprWorkbook.Read"/>), so
/// the two can be reconciled figure by figure (<see cref="DprReconcile"/>) while the sheets and the register run in parallel.
/// The same summary is written as a DPR workbook the morning dashboard's "Upload sheets" reads (<see cref="DprWorkbook.Write"/>)
/// and as the app's analysis dataset (<see cref="RegisterAnalysis.Bundle"/>).
/// A null figure is "nothing recorded", never 0.
/// </summary>
public static class DprSheets
{
    public const string Trends = "Rej. Trends", Gdc = "GDC Stage", Mr = "Machine shop MR", CramMc = "Machine shop CRAM", Pt = "PT", Fi = "FI", Rework = "Detailed Rework Data";
    public static readonly IReadOnlyList<string> Stage = [Gdc, Mr, CramMc, Pt, Fi];
    /// <summary>The DPR stage sheet of a register reject (warm-up and casting at GDC; setting and MR in machining; CRAM where found).</summary>
    public static string? ForReject(string? category, string? detection) => category switch
    {
        RejectCategory.WarmUp or RejectCategory.Casting => Gdc,
        RejectCategory.Setting or RejectCategory.MR => Mr,
        RejectCategory.CRAM => detection switch { Stages.Machining => CramMc, Stages.PreTreatment => Pt, Stages.Final => Fi, _ => null },
        _ => null,
    };
    /// <summary>The DPR sheet of a defect option (db/19 SourceSheet), by register stage and category.</summary>
    public static string ForOption(DefectOption o) => o.SourceSheet;
}

/// <summary>One day of "Rej. Trends". CR = warm-up + casting defects + the "Machine setting" column. R59 revised (plant rule): the
/// register books setting as usage that adds 0, so a day built from the register carries 0 in <see cref="MachineSetting"/> and the
/// usage apart in <see cref="SettingUsage"/>; a plant workbook's column is read as it stands. Machining production is NET.</summary>
public sealed record DprDay(DateOnly Date, long? GdcProduction, int? WarmUp, int? CastingDefects, int? MachineSetting, long? MachiningProduction, int? Mr,
    int? CramMachining, int? CramPt, int? CramFinal, int? CrRecorded = null, int? CramRecorded = null, bool FromSheet = false, int? SettingUsage = null)
{
    /// <summary>CR as the register computes it, or (read from a workbook, <see cref="FromSheet"/>) exactly as "Rej. Trends" records
    /// it: B4 (Astra H1) a blank CR cell stays blank, it is never filled in from the other cells.</summary>
    public int? Cr => FromSheet ? CrRecorded : CrRecorded ?? (GdcProduction is null && WarmUp is null && CastingDefects is null && MachineSetting is null ? null : (WarmUp ?? 0) + (CastingDefects ?? 0) + (MachineSetting ?? 0));
    public int? Cram => FromSheet ? CramRecorded : CramRecorded ?? (CramMachining is null && CramPt is null && CramFinal is null ? null : (CramMachining ?? 0) + (CramPt ?? 0) + (CramFinal ?? 0));
    /// <summary>R127, the new layout: a day without any casting entry has no CR, not a CR of 0.</summary>
    public int? CrBooked => FromSheet || CrRecorded is not null || GdcProduction is not null || WarmUp is not null || CastingDefects is not null ? Cr : null;
    public static DprDay Empty(DateOnly d, bool fromSheet) => new(d, null, null, null, null, null, null, null, null, null, FromSheet: fromSheet);
}

/// <summary>B4 (Astra H1): a check of the plant's workbook that did not pass, or a value that cannot be read. Any control stops the
/// reconciliation from giving an all-clear: a wrong or unreadable sheet is never reported as agreeing with the register.</summary>
public sealed record DprControl(string Kind, string Where, DateOnly? Date, string What, string? Recorded = null, string? Expected = null)
{
    public const string Fails = "Control fails", Unknown = "Unknown value", Ambiguous = "Ambiguous name", Missing = "Missing from the workbook";
    /// <summary>R128: an Excel error or a formula that gives one, a formula that could not be worked out again, and a point that a person must look at.</summary>
    public const string Error = "Excel error", Unverified = "Not verified", Review = "To look at";
}

/// <summary>B4 (Astra H2): the register's state of a day of the month.</summary>
public static class DprDayState
{
    public const string Complete = "Complete", NoEntries = "No entries", Open = "Open in the register", BeforeCutover = "Before cutover", NotReached = "Not reached yet";
    public static bool IsFinal(string s) => s is Complete or NoEntries;
}

/// <summary>B4 (Astra H2): what the reconciliation did with one date of the month. Every date of the month is listed, so a day
/// that is missing on one side is named instead of disappearing from the decision.</summary>
public sealed record ReconDay(DateOnly Date, string Coverage, string RegisterState, bool OnSheet, string? Detail = null)
{
    public const string Compared = "Compared", RegisterOnly = "Register only", SheetOnly = "Sheet only", Neither = "No entries on either side";
}

/// <summary>One model row of a stage sheet on one day. Processed = column D (GDC production; "received" in machining, which is
/// net production + setting). Defects are keyed by the sheet's column heading. R59 revised: a row built from the register has
/// Setting 0 (setting adds 0 to rejection) and the wheels used to set machines in <see cref="SettingUsage"/>.</summary>
public sealed record DprStageRow(DateOnly Date, string Sheet, string Model, long? Processed, int WarmUp, IReadOnlyDictionary<string, int> Defects, int Setting)
{
    public int SettingUsage { get; init; }
    /// <summary>R127, Machine shop MR only: the wheels counted with the setting wheels, as the plant's new sheet shows them. Null when there is no
    /// count on one basis. A count of 0 stays 0, also when wheels were used for setting, and a count below the setting wheels stays what was counted.</summary>
    public long? Gross { get; init; }
    /// <summary>R127, GDC Stage and Machine shop MR: why a count that was entered gives no production.</summary>
    public string? Unusable { get; init; }
    /// <summary>R125: of a GDC Stage row's casting defects, those found at Post Operations. The plant's workbook has one sheet for both stages, so
    /// <see cref="Defects"/> keeps the total; this keeps the stage each one was found at.</summary>
    public IReadOnlyDictionary<string, int> PostOps { get; init; } = new Dictionary<string, int>();
    public int Rejected => Defects.Values.Sum() + (Sheet == DprSheets.Gdc ? WarmUp : 0);
}

/// <summary>Rework operations of one day, as Detailed Rework Data keeps them: by stage and operation ("PT Welding",
/// "FI Casting") and, for final casting and paint rework, by cause.</summary>
public sealed record DprReworkRow(DateOnly Date, string Stage, string Operation, string? Cause, int Operations)
{
    public string Key => Cause is null ? $"{Stage} {Operation}" : $"{Stage} {Operation}: {Cause}";
}

public sealed record DprMonth(string Month, IReadOnlyList<DprDay> Days, IReadOnlyList<DprStageRow> Rows, IReadOnlyList<DprReworkRow> Rework, IReadOnlyList<string> Notes)
{
    public DateOnly First => DateOnly.ParseExact(Month + "-01", "yyyy-MM-dd");
    public DateOnly Last => First.AddMonths(1).AddDays(-1);
    /// <summary>Read from a workbook: the checks that did not pass (B4, Astra H1).</summary>
    public IReadOnlyList<DprControl> Controls { get; init; } = [];
    /// <summary>The register side: the state of each date of the month (<see cref="DprDayState"/>; B4, Astra H2).</summary>
    public IReadOnlyDictionary<DateOnly, string> DayStates { get; init; } = new Dictionary<DateOnly, string>();
    /// <summary>The register side: why a date is not final (the open shifts), by date.</summary>
    public IReadOnlyDictionary<DateOnly, string> DayDetail { get; init; } = new Dictionary<DateOnly, string>();
    /// <summary>B4 (Astra H4): rejects booked but left out of the rejection rate on each day (warm-up, casting and MR of a
    /// machine-shift whose production count is missing), the morning screen's rule. 0 or absent: nothing left out.</summary>
    public IReadOnlyDictionary<DateOnly, int> LeftOut { get; init; } = new Dictionary<DateOnly, int>();
    /// <summary>R127, the register side: the month's casting and machining production on the plant's calculation (<see cref="PlantRates"/>). It can differ
    /// from the sum of the days: a day without a sufficient count has no net production, but its setting wheels are still deducted from the month. Null
    /// when the month has no usable count. Not set for a month read from a workbook.</summary>
    public (long? Casting, long? Machining)? Official { get; init; }
    /// <summary>R127, the register side: days with a casting count that has no number (older bookings).</summary>
    public IReadOnlyCollection<DateOnly> CastingWithoutNumber { get; init; } = [];
    /// <summary>The register side: which basis the figures are on (<see cref="RegisterDpr.RateBasis"/> or <see cref="RegisterDpr.BookedBasis"/>).</summary>
    public string Basis { get; init; } = "";
    /// <summary>R127, read from a workbook: the layout it was recognised as (<see cref="DprProfile"/>).</summary>
    public string? Layout { get; init; }
    /// <summary>R128, read from a workbook: its formulas, and what is still open beside the failed checks.</summary>
    public DprChecks Checks { get; init; } = DprChecks.None;
    public string StateOf(DateOnly d) => DayStates.TryGetValue(d, out var s) ? s : Days.Any(x => x.Date == d) ? DprDayState.Complete : DprDayState.NoEntries;
}

/// <summary>Builds the DPR month from the register's approved (posted) facts.</summary>
public static class RegisterDpr
{
    /// <summary>
    /// R59: the register month in the DPR workbook's terms. A defect with an export alias (a Post Operations defect booked on the GDC
    /// Stage sheet under the heading the plant chose) is counted under that heading; rework of the matrix whose operation has no
    /// Detailed Rework Data column is taken out of the workbook's figures and named in the notes as unmapped, with its operations,
    /// so nothing is dropped silently or put in a column the dashboard reads as something else.
    /// </summary>
    public static DprMonth ForLayout(DprMonth m, DprLayout layout)
    {
        static Dictionary<string, int> Renamed(IReadOnlyDictionary<string, int> defects, IReadOnlyDictionary<string, string> a) =>
            defects.GroupBy(kv => a.TryGetValue(DprReconcile.Norm(kv.Key), out var h) ? h : kv.Key).ToDictionary(g => g.Key, g => g.Sum(kv => kv.Value));
        var rows = m.Rows.Select(r => layout.Aliases.TryGetValue(r.Sheet, out var a) && r.Defects.Keys.Any(k => a.ContainsKey(DprReconcile.Norm(k)))
            ? r with { Defects = Renamed(r.Defects, a), PostOps = Renamed(r.PostOps, a) }
            : r).ToList();
        bool Unmapped(DprReworkRow x) => BookingPoints.IsReworkGroup(x.Stage) && !layout.Rework.Any(c => c.Stage == x.Stage && c.Operation == x.Operation);
        var notes = new List<string>(m.Notes);
        foreach (var g in m.Rework.Where(Unmapped).GroupBy(x => (x.Stage, x.Operation, x.Cause)).OrderBy(g => g.Key.Stage).ThenBy(g => g.Key.Operation).ThenBy(g => g.Key.Cause))
        {
            var name = layout.UnmappedRework.TryGetValue((g.Key.Stage, g.Key.Operation), out var n) ? n : g.Key.Operation;
            var ops = g.Sum(x => x.Operations);
            notes.Add($"Unmapped rework (no Detailed Rework Data column yet; plant decision): {BookingPoints.ReworkGroups.FirstOrDefault(r => r.Code == g.Key.Stage)?.Name ?? g.Key.Stage} · {name}{(g.Key.Cause is null ? "" : " · " + g.Key.Cause)}: {ops} operation{(ops == 1 ? "" : "s")} on {string.Join(", ", g.Select(x => x.Date.Day).Distinct().Order())} {m.First:MMM}. Counted in the register, not in this workbook.");
        }
        return m with { Rows = rows, Rework = m.Rework.Where(x => !Unmapped(x)).ToList(), Notes = notes };
    }

    public const string NoModel = "(no model)";
    /// <summary>The figures the rejection rate uses (rejects of a machine-shift with no production count left out), as the morning
    /// screen: the DPR export and the analysis dataset. Booked: every approved reject, as the plant's sheets book them (reconciliation).</summary>
    public const string RateBasis = "Rate basis (as the morning screen)", BookedBasis = "Booked (every approved entry)";

    /// <param name="facts">posted facts of the month (the amended view)</param>
    /// <param name="included">the days to export (shifts closed); every other day with entries is named in the notes</param>
    public static DprMonth Build(string month, IReadOnlyList<PostedFact> facts, ISet<DateOnly> included, ISet<int> castingShops, ISet<int> machiningShops,
        Func<int?, string> modelName, IReadOnlyDictionary<DateOnly, string>? omitted = null)
    {
        var first = DateOnly.ParseExact(month + "-01", "yyyy-MM-dd"); var last = first.AddMonths(1).AddDays(-1);
        var inMonth = facts.Where(f => f.ProductionDate >= first && f.ProductionDate <= last).ToList();
        var notes = new List<string>();
        foreach (var (d, why) in (omitted ?? new Dictionary<DateOnly, string>()).OrderBy(x => x.Key)) notes.Add($"{d:d MMM yyyy} left out: {why}");
        var days = new List<DprDay>(); var rows = new List<DprStageRow>(); var rework = new List<DprReworkRow>();
        foreach (var date in inMonth.Select(f => f.ProductionDate).Distinct().OrderBy(d => d))
        {
            if (!included.Contains(date)) continue;
            var day = inMonth.Where(f => f.ProductionDate == date).ToList();
            var gdcProd = day.Where(f => f.Kind == RegisterKinds.Production && castingShops.Contains(f.ShopId)).ToList();
            var mcProd = day.Where(f => f.Kind == RegisterKinds.Production && machiningShops.Contains(f.ShopId)).ToList();
            var rej = day.Where(f => f.Kind == RegisterKinds.Rejection).ToList();
            int Sum(IEnumerable<PostedFact> x) => x.Sum(f => f.Payload.Quantity ?? 0);
            // R127: a count without a number is missing, never zero (as the management report)
            static long? Cast(List<PostedFact> x) => x.Count > 0 && x.All(f => f.Payload.Produced != null) ? x.Sum(f => (long)f.Payload.Produced!.Value) : null;
            IEnumerable<PostedFact> Cat(string c, string? det = null) => rej.Where(f => f.Payload.Category == c && (det is null || f.Payload.DetectionStage == det));
            bool gdcAny = gdcProd.Count > 0 || Cat(RejectCategory.WarmUp).Any() || Cat(RejectCategory.Casting).Any();
            bool mcAny = mcProd.Count > 0 || Cat(RejectCategory.MR).Any() || Cat(RejectCategory.Setting).Any() || Cat(RejectCategory.CRAM, Stages.Machining).Any();
            bool ptAny = Cat(RejectCategory.CRAM, Stages.PreTreatment).Any(), fiAny = Cat(RejectCategory.CRAM, Stages.Final).Any();
            days.Add(new DprDay(date,
                Cast(gdcProd),
                gdcAny ? Sum(Cat(RejectCategory.WarmUp)) : null,
                gdcAny ? Sum(Cat(RejectCategory.Casting)) : null,
                mcAny ? 0 : null,   // R59 revised: setting adds 0 to rejection (its usage is SettingUsage below)
                ProductionRules.Net(mcProd, rej),
                mcAny ? Sum(Cat(RejectCategory.MR)) : null,
                mcAny ? Sum(Cat(RejectCategory.CRAM, Stages.Machining)) : null,
                mcAny || ptAny ? Sum(Cat(RejectCategory.CRAM, Stages.PreTreatment)) : null,
                mcAny || ptAny || fiAny ? Sum(Cat(RejectCategory.CRAM, Stages.Final)) : null,
                SettingUsage: mcAny ? Sum(Cat(RejectCategory.Setting)) : null));

            // stage-sheet rows: one per model and sheet
            var keys = new HashSet<(string Sheet, string Model)>();
            foreach (var f in gdcProd) keys.Add((DprSheets.Gdc, modelName(f.Payload.ModelId)));
            foreach (var f in mcProd) { keys.Add((DprSheets.Mr, modelName(f.Payload.ModelId))); keys.Add((DprSheets.CramMc, modelName(f.Payload.ModelId))); }
            foreach (var f in rej) if (DprSheets.ForReject(f.Payload.Category, f.Payload.DetectionStage) is string s) keys.Add((s, modelName(f.Payload.ModelId)));
            static string Others(List<RegisterPayload> x) => x.Sum(p => (long)(p.Produced ?? 0)) is > 0 and var n ? $" (the others are {n} together)" : "";
            foreach (var (sheet, model) in keys.OrderBy(k => DprSheets.Stage.ToList().IndexOf(k.Sheet)).ThenBy(k => k.Model, StringComparer.OrdinalIgnoreCase))
            {
                bool Mine(PostedFact f) => modelName(f.Payload.ModelId) == model;
                var mine = rej.Where(f => Mine(f) && DprSheets.ForReject(f.Payload.Category, f.Payload.DetectionStage) == sheet).ToList();
                var defects = mine.Where(f => f.Payload.Category is RejectCategory.Casting or RejectCategory.MR or RejectCategory.CRAM)
                    .GroupBy(f => f.Payload.Defect ?? "").ToDictionary(g => g.Key, g => g.Sum(f => f.Payload.Quantity ?? 0));
                var warm = sheet == DprSheets.Gdc ? mine.Where(f => f.Payload.Category == RejectCategory.WarmUp).Sum(f => f.Payload.Quantity ?? 0) : 0;
                var usage = sheet == DprSheets.Mr ? mine.Where(f => f.Payload.Category == RejectCategory.Setting).Sum(f => f.Payload.Quantity ?? 0) : 0;
                long? processed = sheet switch
                {
                    DprSheets.Gdc => Cast(gdcProd.Where(Mine).ToList()),
                    // "received" in machining: net production (R59 revised: setting adds 0, so the SETTING column is 0 and
                    // net = received - 0; the setting usage is reported apart)
                    DprSheets.Mr or DprSheets.CramMc => ProductionRules.Net(mcProd.Where(Mine), rej.Where(Mine)),
                    _ => null,
                };
                var later = sheet == DprSheets.Gdc ? mine.Where(f => f.Payload.Category == RejectCategory.Casting && f.Payload.DetectionStage == Stages.PostOps)
                    .GroupBy(f => f.Payload.Defect ?? "").ToDictionary(g => g.Key, g => g.Sum(f => f.Payload.Quantity ?? 0)) : [];
                var counts = sheet == DprSheets.Mr ? mcProd.Where(Mine).Select(f => f.Payload).ToList() : []; var basis = ProductionRules.Classify(counts); var counted = counts.Sum(p => (long)(p.Produced ?? 0));
                rows.Add(new DprStageRow(date, sheet, model, processed, warm, defects, 0) { SettingUsage = usage, PostOps = later,
                    Gross = basis switch { ProductionRules.Basis.Gross => counted, ProductionRules.Basis.Idle => 0, ProductionRules.Basis.Historical => counted + usage, _ => null },
                    Unusable = basis == ProductionRules.Basis.Mixed ? $"counts with and without setting wheels on one day ({counted} together)" : basis == ProductionRules.Basis.Missing && counts.Count > 0 ? "a machining count without a number" + Others(counts)
                        : sheet == DprSheets.Gdc && gdcProd.Where(Mine).Select(f => f.Payload).ToList() is { Count: > 0 } casts && casts.Any(p => p.Produced is null) ? "a casting count without a number" + Others(casts)
                        : basis == ProductionRules.Basis.Gross && processed is null ? $"more setting wheels ({usage}) than wheels counted ({counted})" : null });
                // R124: the day's total deducts every setting wheel. A model whose own row cannot carry its setting makes the rows differ from the day.
                if (usage > 0 && processed is null && days[^1].MachiningProduction != null && ProductionRules.Classify(mcProd.Select(f => f.Payload)) == ProductionRules.Basis.Gross)   // older counts are without setting: nothing is deducted
                    notes.Add($"{date:d MMM yyyy} · {model}: {usage} setting wheels have no sufficient machining count of this model. The day's production deducts them; the model rows do not add up to the day.");
            }
            foreach (var f in day.Where(f => f.Kind == RegisterKinds.Rework))
                rework.Add(new DprReworkRow(date, f.Payload.ReworkStage ?? "", f.Payload.ReworkOperation ?? "", string.IsNullOrWhiteSpace(f.Payload.Defect) ? null : f.Payload.Defect, f.Payload.Operations ?? 0));
        }
        // R125: one sheet of the plant's workbook holds both stages; say how much of it was found after casting
        if (rows.Sum(r => (long)r.PostOps.Values.Sum()) is > 0 and var found)
            notes.Add($"GDC Stage: {found} of the {rows.Where(r => r.Sheet == DprSheets.Gdc).Sum(r => (long)r.Defects.Values.Sum())} casting defects were found at Post Operations. The analysis shows them as Post Operations.");
        if (rows.Any(r => r.Model == NoModel)) notes.Add("Some entries name no model; they are on rows called \"(no model)\".");
        rework = rework.GroupBy(r => (r.Date, r.Stage, r.Operation, r.Cause)).Select(g => g.First() with { Operations = g.Sum(x => x.Operations) }).OrderBy(r => r.Date).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();
        // the default day states (the service gives the exact ones): exported days complete, left-out days open, others no entries
        var states = new Dictionary<DateOnly, string>();
        for (var d = first; d <= last; d = d.AddDays(1))
            states[d] = days.Any(x => x.Date == d) ? DprDayState.Complete : omitted?.ContainsKey(d) == true ? DprDayState.Open : DprDayState.NoEntries;
        var exported = inMonth.Where(f => included.Contains(f.ProductionDate)).ToList();
        var whole = PlantRates.Of(exported, f => castingShops.Contains(f.ShopId) ? Stages.Gdc : machiningShops.Contains(f.ShopId) ? Stages.Machining : null);
        return new DprMonth(month, days, rows, rework, notes) { Official = (whole.Casting, whole.Machining),
            CastingWithoutNumber = exported.Where(f => f.Kind == RegisterKinds.Production && castingShops.Contains(f.ShopId) && f.Payload.Produced is null).Select(f => f.ProductionDate).ToHashSet(),
            DayStates = states, DayDetail = omitted ?? new Dictionary<DateOnly, string>() };
    }
}

/// <summary>One compared figure. Status: Agree, Differs, "Register only" (the sheet has nothing there), "Sheet only" (the
/// register has nothing there).</summary>
public sealed record ReconLine(string Level, DateOnly? Date, string Figure, long? Register, long? Sheet, string Status)
{
    public long? Difference => Register is long r && Sheet is long s ? r - s : null;
}

public sealed record ReconSummary(string Month, int Compared, int Agree, int Differ, int RegisterOnly, int SheetOnly, IReadOnlyList<DateOnly> DaysCompared,
    IReadOnlyList<DateOnly> DaysWithDifferences, IReadOnlyList<ReconLine> Lines, IReadOnlyList<string> Notes)
{
    /// <summary>B4 (Astra H1): the workbook's controls that failed and the names that are ambiguous. Any one blocks the all-clear.</summary>
    public IReadOnlyList<DprControl> Controls { get; init; } = [];
    /// <summary>R128: the formulas of the workbook, and what is still open beside the failed checks.</summary>
    public DprChecks Checks { get; init; } = DprChecks.None;
    /// <summary>R128: the layout the workbook was read as.</summary>
    public string? Layout { get; init; }
    /// <summary>R128: one of <see cref="DprOutcome"/>, with its title and what was checked. "Agrees" alone is said only when it is clean.</summary>
    public string Outcome => DprOutcome.Of(this);
    public string OutcomeTitle => DprOutcome.Title(Outcome);
    public string OutcomeMeaning => DprOutcome.Meaning(Outcome);
    public bool Clean => AllAgree && DprOutcome.IsClean(Outcome);
    /// <summary>B4 (Astra H2): every date of the month and what was done with it.</summary>
    public IReadOnlyList<ReconDay> Coverage { get; init; } = [];
    /// <summary>B5 (Astra H5): dates before the register's cutover: the workbook alone holds them. A month with any is never complete.</summary>
    public IReadOnlyList<DateOnly> WorkbookOnlyDays => Coverage.Where(c => c.RegisterState == DprDayState.BeforeCutover && c.Coverage != NotSelected).Select(c => c.Date).ToList();
    /// <summary>B6 (Astra M3): dates left out of this run by the person who ran it. Kept apart from the workbook-only dates: a date not
    /// selected may have nothing on the workbook either.</summary>
    public IReadOnlyList<DateOnly> NotSelectedDays => Coverage.Where(c => c.Coverage == NotSelected).Select(c => c.Date).ToList();
    public const string NotSelected = "Not selected";
    /// <summary>The dates the register covers (from cutover, selected): the dates this run can speak for.</summary>
    public IReadOnlyList<DateOnly> CoveredDays => Coverage.Where(c => c.RegisterState != DprDayState.BeforeCutover && c.Coverage != NotSelected).Select(c => c.Date).ToList();
    /// <summary>Every covered date is final in the register (closed, not worked or no entries); none still open or to come.</summary>
    public bool PeriodComplete => CoveredDays.Count > 0 && DaysNotFinal.Count == 0;
    /// <summary>The whole month: every date covered by the register, selected and final. Only then is the run a complete monthly reconciliation.</summary>
    public bool MonthComplete => Coverage.Count > 0 && PeriodComplete && WorkbookOnlyDays.Count == 0 && NotSelectedDays.Count == 0;
    public IReadOnlyList<DateOnly> DaysNotFinal => Coverage.Where(c => c.RegisterState is DprDayState.Open or DprDayState.NotReached && c.Coverage != NotSelected).Select(c => c.Date).ToList();
    public int Problems => Differ + RegisterOnly + SheetOnly;
    public bool AllAgree => Problems == 0 && Controls.Count == 0 && Compared > 0;
    /// <summary>B6 (Astra M3): "Period" when the covered dates run unbroken from cutover to the month end with every date selected;
    /// "Selected" when the person chose dates, so the headline names only them.</summary>
    public string CoveredKind => NotSelectedDays.Count > 0 || !Contiguous(CoveredDays) ? "Selected" : "Period";
    /// <summary>The covered dates as contiguous ranges: "2–31 May", or "1 and 31 May", or "1–3, 9 and 31 May".</summary>
    public string CoveredPeriod => Ranges(CoveredDays);
    /// <summary>The headline's own words: "Register-covered period reconciled (2–31 May)" or "2 selected dates reconciled (1 and 31 May)".</summary>
    public string CoveredHeadline => CoveredKind == "Period" ? $"Register-covered period reconciled ({CoveredPeriod})"
        : $"{CoveredDays.Count} selected date{(CoveredDays.Count == 1 ? "" : "s")} reconciled ({CoveredPeriod})";
    private static bool Contiguous(IReadOnlyList<DateOnly> d) => d.Count > 0 && d[^1].DayNumber - d[0].DayNumber == d.Count - 1;
    internal static string Span(DateOnly a, DateOnly b)
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        return a == b ? b.ToString("d MMM", ci) : a.Month == b.Month ? $"{a.Day}–{b.ToString("d MMM", ci)}" : $"{a.ToString("d MMM", ci)}–{b.ToString("d MMM", ci)}";
    }
    /// <summary>Sorted dates of one month as ranges, the month named once at the end: "1–3, 9 and 31 May".</summary>
    public static string Ranges(IReadOnlyList<DateOnly> days)
    {
        if (days.Count == 0) return "";
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var d = days.OrderBy(x => x).ToList();
        var parts = new List<(DateOnly A, DateOnly B)>();
        foreach (var x in d)
            if (parts.Count > 0 && parts[^1].B.DayNumber + 1 == x.DayNumber) parts[^1] = (parts[^1].A, x); else parts.Add((x, x));
        if (d[0].Month != d[^1].Month || d[0].Year != d[^1].Year)
            return string.Join(", ", parts.Select(p => Span(p.A, p.B)));
        var txt = parts.Select(p => p.A == p.B ? p.A.Day.ToString(ci) : $"{p.A.Day}–{p.B.Day}").ToList();
        var body = txt.Count == 1 ? txt[0] : string.Join(", ", txt.Take(txt.Count - 1)) + " and " + txt[^1];
        return body + " " + d[^1].ToString("MMM", ci);
    }
    /// <summary>The decision. "Monthly reconciliation complete" only when every date of the month is covered by the register, selected,
    /// final and accounted for; the covered headline when the covered dates are all final but some dates were not compared (before
    /// cutover, or not selected); otherwise "Interim".</summary>
    /// <summary>B7 (Astra M4): the covered dates are final and neither side records a figure on them, and no workbook check failed:
    /// there is nothing to compare, which is neither agreement nor disagreement.</summary>
    public bool NothingToCompare => PeriodComplete && Compared == 0 && Problems == 0 && Controls.Count == 0;
    private string Said => AllAgree ? Clean ? "agrees" : $"the figures agree, {DprOutcome.Title(Outcome).ToLowerInvariant()}" : NothingToCompare ? "no figures to compare" : "does not agree";
    public string Status => MonthComplete ? $"Monthly reconciliation complete: {Said}"
        : PeriodComplete ? $"{CoveredHeadline}: {Said}; monthly reconciliation incomplete"
        : "Interim: monthly reconciliation incomplete";
    public string Verdict
    {
        get
        {
            string S(int n) => n == 1 ? "" : "s";
            var head = NothingToCompare ? $"No figures to compare: neither the register nor the sheets record a figure on the {(CoveredDays.Count == 1 ? "covered date" : "covered dates")} ({CoveredPeriod})."
                : Compared == 0 && Controls.Count == 0 ? "Nothing compared: no date is final in the register and on the sheets."
                : AllAgree ? $"The register and the sheets agree on all {Compared} figures compared."
                : string.Join(" ", new[]
                {
                    Problems > 0 ? $"{Problems} of {Compared} figures do not agree, on {DaysWithDifferences.Count} day{S(DaysWithDifferences.Count)}." : null,
                    Controls.Count > 0 ? $"{Controls.Count} workbook check{S(Controls.Count)} failed or could not be read; the sheets get no all-clear." : null,
                }.Where(x => x is not null));
            var notFinal = DaysNotFinal; var wbOnly = WorkbookOnlyDays; var notSel = NotSelectedDays;
            var tail = notFinal.Count > 0
                ? $" Interim result: monthly reconciliation incomplete, {notFinal.Count} date{S(notFinal.Count)} not final in the register ({Dates(notFinal)})."
                : (wbOnly.Count > 0 || notSel.Count > 0) && PeriodComplete ? $" {CoveredHeadline}; the month is not complete."
                : Coverage.Count > 0 ? " Every date of the month is accounted for." : "";
            if (wbOnly.Count > 0) tail += $" Before the register's cutover, workbook only, not compared: {Dates(wbOnly)} ({wbOnly.Count} date{S(wbOnly.Count)}).";
            if (notSel.Count > 0) tail += $" Not selected for this run, not compared: {Ranges(notSel)} ({notSel.Count} date{S(notSel.Count)}).";
            var open = Clean || Checks.Open.Count == 0 ? "" : $" {OutcomeTitle}: {Checks.Open.Count} point{S(Checks.Open.Count)} of the workbook {(Checks.Open.Count == 1 ? "is" : "are")} open.";
            return head + open + tail;
        }
    }
    internal static string Dates(IReadOnlyList<DateOnly> d) => d.Count <= 8 ? string.Join(", ", d.Select(x => x.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture)))
        : string.Join(", ", d.Take(6).Select(x => x.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture))) + $" and {d.Count - 6} more";
}

/// <summary>
/// Register against the plant's sheets, for the days both cover: the "Rej. Trends" figures day by day, the stage sheets'
/// totals day by day (casting defects, CRAM where found), each model's production and rejects by sheet and day, each defect's
/// month total by sheet and model, and rework operations by day. Model and defect names are compared ignoring case, spaces and
/// quotes, as the dashboard reads them.
/// </summary>
public static class DprReconcile
{
    public static string Norm(string s) => string.Join(' ', s.Replace("'", "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    /// <summary>B4 (Astra M1): names on ONE side that differ but compare as the same (case, spaces, quotes: "AB" and "A'B") are
    /// ambiguous; their figures would be added together. Each such group is a control.</summary>
    public static IReadOnlyList<DprControl> Collisions(DprMonth m, string side)
    {
        var found = new List<DprControl>();
        void Check(string what, IEnumerable<string> names)
        {
            foreach (var g in names.Distinct(StringComparer.Ordinal).GroupBy(Norm).Where(g => g.Count() > 1).OrderBy(g => g.Key, StringComparer.Ordinal))
                found.Add(new DprControl(DprControl.Ambiguous, side, null, $"{what} names {string.Join(" and ", g.Select(x => $"\"{x}\""))} read as the same name; their figures would be added together. Make the names differ by more than case, spaces or quotes."));
        }
        foreach (var sh in DprSheets.Stage)
        {
            var rows = m.Rows.Where(r => r.Sheet == sh).ToList();
            Check($"{sh}: model", rows.Select(r => r.Model));
            Check($"{sh}: defect", rows.SelectMany(r => r.Defects.Keys));
        }
        Check("Rework", m.Rework.Select(r => r.Key));
        return found;
    }

    public static ReconSummary Compare(DprMonth register, DprMonth sheet, ISet<DateOnly>? onlyDays = null)
    {
        var notes = new List<string>();
        var controls = new List<DprControl>(sheet.Controls);
        controls.AddRange(Collisions(sheet, "Workbook"));
        controls.AddRange(Collisions(register, "Register"));
        if (register.Month != sheet.Month) controls.Add(new DprControl(DprControl.Fails, "Workbook", null, $"The workbook is for {sheet.Month}; the register month is {register.Month}.", sheet.Month, register.Month));
        var regDays = register.Days.ToDictionary(d => d.Date); var sheetDays = sheet.Days.ToDictionary(d => d.Date);
        // B4 (Astra H2): every date of the month, with the register's state and whether the workbook has it
        var coverage = new List<ReconDay>(); var days = new List<DateOnly>(); var noEntries = new HashSet<DateOnly>();
        for (var d = register.First; d <= register.Last; d = d.AddDays(1))
        {
            var state = register.StateOf(d);
            var onSheet = sheetDays.ContainsKey(d) || sheet.Rows.Any(r => r.Date == d) || sheet.Rework.Any(r => r.Date == d);
            var detail = register.DayDetail.TryGetValue(d, out var why) ? why : null;
            if (onlyDays is not null && !onlyDays.Contains(d)) { coverage.Add(new ReconDay(d, ReconSummary.NotSelected, state, onSheet, detail)); continue; }
            var cov = state switch
            {
                DprDayState.Complete => onSheet ? ReconDay.Compared : ReconDay.RegisterOnly,
                DprDayState.NoEntries => onSheet ? ReconDay.SheetOnly : ReconDay.Neither,
                _ => state,
            };
            if (state == DprDayState.NoEntries) noEntries.Add(d);
            if (cov is ReconDay.Compared or ReconDay.RegisterOnly or ReconDay.SheetOnly) days.Add(d);
            coverage.Add(new ReconDay(d, cov, state, onSheet, detail));
        }
        foreach (var c in coverage.Where(c => c.Coverage == ReconDay.RegisterOnly)) notes.Add($"{c.Date:d MMM}: final in the register with entries, but the workbook has nothing for it; its figures are compared against blanks.");
        foreach (var c in coverage.Where(c => c.Coverage == ReconDay.SheetOnly)) notes.Add($"{c.Date:d MMM}: the workbook has figures; the register has no entries for this final day.");
        foreach (var c in coverage.Where(c => c.RegisterState == DprDayState.Open && c.OnSheet)) notes.Add($"{c.Date:d MMM}: in the workbook, not compared: open in the register ({c.Detail ?? "shifts not final"}).");
        notes.AddRange(sheet.Notes.Select(n => "Workbook: " + n));
        var set = days.ToHashSet(); var lines = new List<ReconLine>();
        void Add(string level, DateOnly? date, string figure, long? r, long? s)
        {
            if (r is null && s is null) return;
            // a day with no register entries (every shift final): a 0 on the sheet is nothing booked on either side
            if (r is null && s == 0 && date is DateOnly dd && noEntries.Contains(dd)) return;
            var status = r is null ? "Sheet only" : s is null ? "Register only" : r == s ? "Agree" : "Differs";
            // a recorded 0 against an empty cell is not a difference worth naming in the stage sheets (an empty count cell is nothing booked)
            if (level != "Day" && ((r ?? 0) == 0 && (s ?? 0) == 0)) return;
            lines.Add(new ReconLine(level, date, figure, r, s, status));
        }
        foreach (var d in days)
        {
            var a = regDays.TryGetValue(d, out var ra0) ? ra0 : DprDay.Empty(d, false); var b = sheetDays.TryGetValue(d, out var rb0) ? rb0 : DprDay.Empty(d, true);
            Add("Day", d, "GDC production", a.GdcProduction, b.GdcProduction);
            // R127: the plant's formula shows 0 on a day without any casting entry; the register has nothing there
            int? Cast(int? s) => sheet.Layout == DprProfile.StageWise.Version && a.CrBooked is null && s == 0 ? null : s;
            Add("Day", d, "Warm-up", a.WarmUp, Cast(b.WarmUp));
            Add("Day", d, "Machine setting", a.MachineSetting, b.MachineSetting);
            if (sheet.Layout == DprProfile.StageWise.Version)   // R127: the new layout states these two apart
            {
                Add("Day", d, "Setting wheels", a.SettingUsage, b.SettingUsage);
                long? Later(DprMonth m) => m.Rows.Where(x => x.Date == d && x.Sheet == DprSheets.Gdc).ToList() is { Count: > 0 } mine ? mine.Sum(x => (long)x.PostOps.Values.Sum()) : null;
                Add("Day", d, "Post Operations rejects", Later(register), Later(sheet));
            }
            Add("Day", d, "CR (warm-up + casting defects + setting)", sheet.Layout == DprProfile.StageWise.Version ? a.CrBooked : a.Cr, Cast(b.Cr));
            Add("Day", d, "Machining production (net of setting)", a.MachiningProduction, b.MachiningProduction);
            Add("Day", d, "MR", a.Mr, b.Mr);
            Add("Day", d, "CRAM (machining + PT + final)", a.Cram, b.Cram);
            int? Tot(DprMonth m, string sh, Func<DprStageRow, int> f) => m.Rows.Where(r => r.Date == d && r.Sheet == sh && (r.Processed is not null || r.Rejected > 0 || r.Setting > 0 || r.SettingUsage > 0)).ToList() is { Count: > 0 } x ? x.Sum(f) : null;   // a row with nothing on it is no entry, on either side
            Add("Day", d, "Casting defects (GDC Stage)", Tot(register, DprSheets.Gdc, r => r.Defects.Values.Sum()), Tot(sheet, DprSheets.Gdc, r => r.Defects.Values.Sum()));
            Add("Day", d, "CRAM found at machining (Machine shop CRAM)", Tot(register, DprSheets.CramMc, r => r.Rejected), Tot(sheet, DprSheets.CramMc, r => r.Rejected));
            Add("Day", d, "CRAM found at PT", Tot(register, DprSheets.Pt, r => r.Rejected), Tot(sheet, DprSheets.Pt, r => r.Rejected));
            Add("Day", d, "CRAM found at final (FI)", Tot(register, DprSheets.Fi, r => r.Rejected), Tot(sheet, DprSheets.Fi, r => r.Rejected));
        }
        // each model by sheet and day: production (column D) and rejects
        var modelKeys = register.Rows.Concat(sheet.Rows).Where(r => set.Contains(r.Date)).Select(r => (r.Date, r.Sheet, M: Norm(r.Model))).Distinct()
            .OrderBy(k => k.Date).ThenBy(k => DprSheets.Stage.ToList().IndexOf(k.Sheet)).ThenBy(k => k.M, StringComparer.Ordinal).ToList();
        foreach (var (date, sh, m) in modelKeys)
        {
            DprStageRow[] Of(DprMonth x) => x.Rows.Where(r => r.Date == date && r.Sheet == sh && Norm(r.Model) == m).ToArray();
            var ra = Of(register); var rb = Of(sheet);
            long? P(DprStageRow[] x) => x.Length == 0 || x.All(r => r.Processed is null) ? null : x.Sum(r => r.Processed ?? 0);
            int? R(DprStageRow[] x) => x.Length == 0 ? null : x.Sum(r => r.Rejected);
            if (sh is DprSheets.Gdc or DprSheets.Mr or DprSheets.CramMc) Add("Model", date, $"{sh} · {m} · {(sh == DprSheets.Gdc ? "production" : "received")}", P(ra), P(rb));
            Add("Model", date, $"{sh} · {m} · rejects{(sh == DprSheets.Gdc ? " (with warm-up)" : "")}", R(ra), R(rb));
            if (sh == DprSheets.Mr) Add("Model", date, $"{sh} · {m} · setting", ra.Length == 0 ? null : ra.Sum(r => r.Setting), rb.Length == 0 ? null : rb.Sum(r => r.Setting));
        }
        // each defect's total over the compared days, by sheet and model
        var defKeys = register.Rows.Concat(sheet.Rows).Where(r => set.Contains(r.Date)).SelectMany(r => r.Defects.Keys.Select(k => (r.Sheet, M: Norm(r.Model), D: Norm(k)))).Distinct()
            .OrderBy(k => DprSheets.Stage.ToList().IndexOf(k.Sheet)).ThenBy(k => k.M, StringComparer.Ordinal).ThenBy(k => k.D, StringComparer.Ordinal).ToList();
        foreach (var (sh, m, dn) in defKeys)
        {
            int? Q(DprMonth x)
            {
                var v = x.Rows.Where(r => set.Contains(r.Date) && r.Sheet == sh && Norm(r.Model) == m).SelectMany(r => r.Defects.Where(kv => Norm(kv.Key) == dn)).Select(kv => kv.Value).ToList();
                return v.Count == 0 ? null : v.Sum();
            }
            Add("Defect", null, $"{sh} · {m} · {dn}", Q(register), Q(sheet));
        }
        // rework operations by day and operation (and cause)
        var rwKeys = register.Rework.Concat(sheet.Rework).Where(r => set.Contains(r.Date)).Select(r => (r.Date, K: Norm(r.Key))).Distinct().OrderBy(k => k.Date).ThenBy(k => k.K, StringComparer.Ordinal).ToList();
        foreach (var (date, k) in rwKeys)
        {
            int? O(DprMonth x) => x.Rework.Where(r => r.Date == date && Norm(r.Key) == k).ToList() is { Count: > 0 } v ? v.Sum(r => r.Operations) : null;
            Add("Rework", date, "Rework operations · " + k, O(register), O(sheet));
        }
        // names matched across the two sides although spelt differently (case, spaces, quotes): named, so nobody is surprised
        var spelt = register.Rows.Select(r => r.Model).Concat(register.Rows.SelectMany(r => r.Defects.Keys)).Distinct(StringComparer.Ordinal).GroupBy(Norm).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var n in sheet.Rows.Select(r => r.Model).Concat(sheet.Rows.SelectMany(r => r.Defects.Keys)).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal))
            if (spelt.TryGetValue(Norm(n), out var reg) && !reg.Contains(n)) notes.Add($"\"{n}\" in the workbook is matched with \"{reg[0]}\" in the register (case, spaces or quotes differ).");
        var bad = lines.Where(l => l.Status != "Agree").ToList();
        var badDays = bad.Where(l => l.Date is not null).Select(l => l.Date!.Value).Distinct().OrderBy(d => d).ToList();
        return new ReconSummary(sheet.Month, lines.Count, lines.Count(l => l.Status == "Agree"), lines.Count(l => l.Status == "Differs"), lines.Count(l => l.Status == "Register only"),
            lines.Count(l => l.Status == "Sheet only"), days, badDays, lines, notes) { Controls = controls, Coverage = coverage, Checks = sheet.Checks, Layout = sheet.Layout };
    }
}
