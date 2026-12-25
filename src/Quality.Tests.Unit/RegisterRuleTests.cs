using Quality.Core.Register;

namespace Quality.Tests.Unit;

/// <summary>
/// Shop-floor register (db/19): the plant measurement rules on small hand-worked SYNTHETIC cases, including the round's shift
/// walkthrough (100 cast, 80 machined; 2 warm-up, 1 setting, 1 casting defect, 1 MR, 2 CRAM). R59 revised (plant rule, 7 Dec):
/// setting usage adds 0, so 6/100 = 6.00 %; next day no casting, 20 machined, 1 CRAM = 7/100 = 7.00 %.
/// </summary>
public sealed class RegisterRuleTests
{
    private const int Gdc = 1, Cnc = 2;
    private static readonly DateOnly D1 = new(2026, 9, 1), D2 = new(2026, 9, 2);
    private static int _n;
    private static PostedFact F(string kind, int shop, DateOnly d, RegisterPayload p, string shift = "A") => new(Guid.NewGuid(), kind, shop, d, shift, p, new DateTime(2026, 9, 1, 8, 0, 0, DateTimeKind.Utc).AddMinutes(_n++));
    private static PostedFact Rej(DateOnly d, string cat, int q, int machine = 11) =>
        F(RegisterKinds.Rejection, cat is RejectCategory.MR ? Cnc : Gdc, d, new RegisterPayload { MachineId = machine, Category = cat, Quantity = q, Defect = cat == RejectCategory.MR ? "DENT" : "POROSITY" });
    private static PostedFact Prod(int shop, DateOnly d, int n, int machine, bool? noRejects = null) => F(RegisterKinds.Production, shop, d, new RegisterPayload { MachineId = machine, Produced = n, NoRejectsConfirmed = noRejects });
    private static readonly HashSet<int> Casting = [Gdc], Machining = [Cnc];

    private static List<PostedFact> DayOne() => [
        Prod(Gdc, D1, 100, 11), Prod(Cnc, D1, 80, 21),
        Rej(D1, RejectCategory.WarmUp, 2), Rej(D1, RejectCategory.Setting, 1), Rej(D1, RejectCategory.Casting, 1), Rej(D1, RejectCategory.MR, 1, 21), Rej(D1, RejectCategory.CRAM, 2),
    ];

    /// <summary>R55 (plant, 7 Dec): a reject found at PT or FI books no machine and may carry the casting date and shift; a
    /// reject found in machining still needs its machine and never carries a casting date.</summary>
    [Fact]
    public void R55_PT_and_FI_rejects_book_casting_date_and_shift_instead_of_a_machine()
    {
        RegisterPayload Cram(string found, int? machine = null, DateOnly? cast = null, string? shift = null) => new()
        { MachineId = machine, Quantity = 1, Category = RejectCategory.CRAM, DetectionStage = found, SourceStage = Stages.Gdc, Defect = "D", CastingDate = cast, CastingShift = shift };
        var cast = new DateOnly(2031, 6, 1);
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rejection, Cram(Stages.PreTreatment, cast: cast, shift: "S2")));
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rejection, Cram(Stages.Final, cast: cast, shift: "S1")));
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rejection, Cram(Stages.Final)));   // the server accepts it; the two-level screen asks for both
        Assert.Contains("Choose the machine.", RegisterValidation.Validate(RegisterKinds.Rejection, Cram(Stages.Machining)));
        // R83 (plant, 14 Dec): a Machine Shop CRAM records the casting date, but never a casting shift
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rejection, Cram(Stages.Machining, machine: 1, cast: cast)));
        Assert.Contains("The casting date and shift are recorded on rejects found at PT or FI; at the Machine Shop, MR and CRAM rejects record the casting date only.",
            RegisterValidation.Validate(RegisterKinds.Rejection, Cram(Stages.Machining, machine: 1, cast: cast, shift: "S1")));
        // R82 (Sonnet check B): Post Operations books no machine and no casting day (booking point 2), as the tablet shows it
        var po = new RegisterPayload { Quantity = 1, Category = RejectCategory.Casting, DetectionStage = Stages.PostOps, SourceStage = Stages.Gdc, Defect = "D" };
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rejection, po));
        Assert.Contains("The casting date and shift are recorded on rejects found at PT or FI; at the Machine Shop, MR and CRAM rejects record the casting date only.",
            RegisterValidation.Validate(RegisterKinds.Rejection, po with { CastingDate = cast, CastingShift = "S1" }));
        Assert.Contains("Choose the casting shift.", RegisterValidation.Validate(RegisterKinds.Rejection, Cram(Stages.Final, cast: cast, shift: "S 1")));
        // a null field is not written, so an entry saved before R55 keeps the same payload hash (and approval signature)
        Assert.DoesNotContain("castingShift", Cram(Stages.Machining, machine: 1).ToJson());
    }

    [Fact]
    public void Walkthrough_day_one_is_6_percent_with_CR_MR_CRAM_split_and_setting_adding_0()
    {
        var r = RegisterRates.Period(DayOne(), Casting, Machining).ToDictionary(x => x.Name);
        Assert.Equal((3, 100, 3.00m), (r["CR"].Rejects, r["CR"].Production!.Value, r["CR"].Rate!.Value));   // 2 warm-up + 1 casting; setting 0
        Assert.Equal((1, 80), (r["MR"].Rejects, r["MR"].Production!.Value));
        Assert.Equal((2, 80), (r["CRAM"].Rejects, r["CRAM"].Production!.Value));
        Assert.Equal((6, 100, 6.00m), (r["Overall"].Rejects, r["Overall"].Production!.Value, r["Overall"].Rate!.Value));
        Assert.Equal("Overall: 6 / 100 = 6.00%", r["Overall"].Text);
    }

    [Fact]
    public void Walkthrough_day_two_without_casting_keeps_its_CRAM_in_the_period_7_percent()
    {
        var facts = DayOne(); facts.AddRange([Prod(Gdc, D2, 0, 11), Prod(Cnc, D2, 20, 21), Rej(D2, RejectCategory.CRAM, 1)]);
        var r = RegisterRates.Period(facts, Casting, Machining).ToDictionary(x => x.Name);
        Assert.Equal((7, 100, 7.00m), (r["Overall"].Rejects, r["Overall"].Production!.Value, r["Overall"].Rate!.Value));   // Σ rejects / Σ production
        Assert.Equal((3, 100), (r["CRAM"].Rejects, r["CRAM"].Production!.Value));
        // the day alone: no casting, so its Overall rate is not assessed (never 0.00 % and never infinite)
        var day2 = RegisterRates.Period(facts.Where(f => f.ProductionDate == D2).ToList(), Casting, Machining).First(x => x.Name == "Overall");
        Assert.Null(day2.Rate); Assert.Equal("Overall: 1 rejects · no production · rate not assessed", day2.Text);
    }

    [Fact]
    public void Missing_production_is_never_zero_and_exclusions_are_listed()
    {
        var r = RegisterRates.Period([Rej(D1, RejectCategory.Casting, 3)], Casting, Machining, ["1 Sep A GDC: 1 machine count missing, left out"]).First(x => x.Name == "CR");
        Assert.Null(r.Production); Assert.Null(r.Rate);
        Assert.Contains("production count missing", r.Text);
        Assert.Single(r.Exclusions);
    }

    [Fact]
    public void Machine_shift_states_cover_the_four_cases_and_the_unconfirmed_zero()
    {
        List<PostedFact> facts = [Prod(Gdc, D1, 50, 1), Rej(D1, RejectCategory.Casting, 2, 1), Prod(Gdc, D1, 40, 2, noRejects: true), Prod(Gdc, D1, 0, 3), Prod(Gdc, D1, 30, 5)];
        var rows = MachineShiftRules.Classify([1, 2, 3, 4, 5], facts).ToDictionary(x => x.MachineId, x => x.State);
        var conflicts = MachineShiftRules.Classify([2, 3], [..facts,
            Rej(D1, RejectCategory.Casting, 1, 2), Rej(D1, RejectCategory.Casting, 1, 3)]);
        Assert.All(conflicts, r => Assert.Equal(MachineShiftState.Conflict, r.State));
        Assert.Equal(MachineShiftState.RanWithRejects, rows[1]);
        Assert.Equal(MachineShiftState.RanConfirmedZero, rows[2]);
        Assert.Equal(MachineShiftState.ConfirmedZeroProduction, rows[3]);
        Assert.Equal(MachineShiftState.CountMissing, rows[4]);
        Assert.Equal(MachineShiftState.ZeroRejectsUnconfirmed, rows[5]);
        Assert.True(MachineShiftState.IsException(rows[4]) && MachineShiftState.IsException(rows[5]) && !MachineShiftState.IsException(rows[3]));
    }

    [Fact]
    public void Production_floor_count_wins_and_a_later_machine_feed_never_adds()
    {
        var r = ProductionLedger.Resolve([(7, D1, "A", 100)], [(7, D1, "A", 104), (8, D1, "A", 60)]);
        Assert.Equal(2, r.Count);
        var m7 = r.Single(x => x.MachineId == 7);
        Assert.Equal((100, "floor"), (m7.Produced!.Value, m7.Source));
        Assert.Equal("machine feed says 104; the floor count 100 is used", m7.Conflict);
        Assert.Equal((60, "machine feed"), (r.Single(x => x.MachineId == 8).Produced!.Value, r.Single(x => x.MachineId == 8).Source));
    }

    [Fact]
    public void Leakage_counts_each_wheel_once_by_casting_date_per_wheel_tested_and_cast()
    {
        var c1 = new DateOnly(2026, 8, 31);
        List<PostedFact> t = [
            F(RegisterKinds.LeakTest, Cnc, D1, new RegisterPayload { WheelId = "W-1", CastingDate = c1, LeakResult = "Fail" }),
            F(RegisterKinds.LeakTest, Cnc, D1, new RegisterPayload { WheelId = "w-1 ", CastingDate = c1, LeakResult = "Pass" }),   // the same wheel retested after rework
            F(RegisterKinds.LeakTest, Cnc, D1, new RegisterPayload { WheelId = "W-2", CastingDate = c1, LeakResult = "Pass" }),
            F(RegisterKinds.LeakTest, Cnc, D1, new RegisterPayload { WheelId = "W-3", CastingDate = D1, LeakResult = "Pass" }),
        ];
        var s = LeakageRules.Summarize(t, new Dictionary<DateOnly, int> { [c1] = 100 });
        var aug = s.Single(x => x.CastingDate == c1);
        Assert.Equal((2, 1, 3), (aug.WheelsTested, aug.WheelsFailed, aug.Runs));
        Assert.Equal(50.00m, aug.PerWheelTested); Assert.Equal(1.00m, aug.PerWheelCast);
        Assert.Null(s.Single(x => x.CastingDate == D1).PerWheelCast);   // no casting count given: not assessed
    }

    [Fact]
    public void Rework_counts_operations_not_wheels()
    {
        var ops = ReworkRules.Operations([
            F(RegisterKinds.Rework, Cnc, D1, new RegisterPayload { ReworkStage = "PT", ReworkOperation = "Welding", Operations = 1, Remarks = "wheel 9" }),
            F(RegisterKinds.Rework, Cnc, D1, new RegisterPayload { ReworkStage = "PT", ReworkOperation = "Runout", Operations = 1, Remarks = "wheel 9" }),
        ]);
        Assert.Equal(2, ops.Values.Sum());
        Assert.Equal(1, ops["PT Welding"]); Assert.Equal(1, ops["PT Runout"]);
    }

    [Fact]
    public void Die_comparison_shows_exposure_marks_under_2000_provisional_and_excludes_MR()
    {
        var rows = DieRules.Compare([("D-A", 2500, 50, 25, 999), ("D-B", 400, 4, 0, 0)]);
        var a = rows.Single(r => r.Die == "D-A");
        Assert.Equal((2500, 75, 3.00m, false), (a.WheelsCast, a.CastingOriginRejects, a.Rate!.Value, a.Provisional));   // MR 999 not counted
        Assert.True(rows.Single(r => r.Die == "D-B").Provisional);
    }

    [Fact]
    public void Wip_count_is_a_snapshot_and_movements_stay_separate()
    {
        List<PostedFact> mv = [
            F(RegisterKinds.Transfer, Gdc, D1, new RegisterPayload { Direction = "Transfer", FromLocation = "GDC", ToLocation = "HT", Quantity = 100 }),
            F(RegisterKinds.Transfer, Gdc, D1, new RegisterPayload { Direction = "Transfer", FromLocation = "HT", ToLocation = "MC", Quantity = 70 }),
            F(RegisterKinds.Transfer, Gdc, D1, new RegisterPayload { Direction = "Return", FromLocation = "MC", ToLocation = "HT", Quantity = 5 }),
        ];
        var ht = WipRules.Reconcile("HT", 20, mv, 52);
        Assert.Equal((20, 100, 70, 5, 52, -3), (ht.Opening!.Value, ht.Receipts, ht.Issues, ht.Returns, ht.Closing!.Value, ht.Adjustment!.Value));
        PostedFact Count(string? boundary, int qty) => F(RegisterKinds.WipCount, Gdc, D1,
            new RegisterPayload { WipLocation = "HT", WipBoundary = boundary, CountedQuantity = qty });
        var facts = mv.Concat([Count("Opening", 20), Count(null, 80), Count("Closing", 52)]).ToList();
        var report = WipRules.ForPeriod(facts, D1, D1).First(r => r.Figures.Location == "HT");
        Assert.Equal((55, 52, -3), (report.ExpectedClosing, report.Figures.Closing, report.Figures.Adjustment));
        var ambiguous = WipRules.ForPeriod([..facts, Count("Closing", 53)], D1, D1)[0];
        Assert.Equal(2, ambiguous.ClosingCounts);
        Assert.Null(ambiguous.Figures.Adjustment);
        var noOpening = WipRules.ForPeriod(facts, D1.AddDays(-1), D1)[0];
        Assert.Null(noOpening.ExpectedClosing);
        Assert.Null(noOpening.Figures.Adjustment);
        Assert.Contains("an adjustment for the plant to explain", ht.Note);
        Assert.Null(WipRules.Reconcile("HT", null, mv, 52).Adjustment);
    }

    [Fact]
    public void Amended_view_differs_from_shift_close_view_and_reversal_removes()
    {
        var t0 = new DateTime(2026, 9, 1, 14, 0, 0, DateTimeKind.Utc);
        Submission S(Guid id, RegisterPayload p, DateTime at, Guid? amends = null, bool rev = false) => new()
        {
            SubmissionId = id, Kind = RegisterKinds.Rejection, ShopId = Gdc, ProductionDate = D1, ShiftCode = "A", Status = SubmissionStatus.Approved, CurrentVersion = 1, ApprovedVersion = 1, ApprovedAt = at,
            AmendsSubmissionId = amends, IsReversal = rev, Versions = [new SubmissionVersion(1, p, 1, at, null)],
        };
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var orig = S(a, new RegisterPayload { MachineId = 1, Category = RejectCategory.Casting, Quantity = 3, Defect = "X" }, t0);
        var other = S(b, new RegisterPayload { MachineId = 1, Category = RejectCategory.Casting, Quantity = 1, Defect = "Y" }, t0);
        var amend = S(Guid.NewGuid(), new RegisterPayload { MachineId = 1, Category = RejectCategory.Casting, Quantity = 2, Defect = "X" }, t0.AddHours(20), a);
        var reverse = S(Guid.NewGuid(), new RegisterPayload(), t0.AddHours(21), b, rev: true);
        var all = new[] { orig, other, amend, reverse };
        var atClose = PostedView.Resolve(all, t0.AddHours(1));
        var amended = PostedView.Resolve(all);
        Assert.Equal(4, atClose.Sum(f => f.Payload.Quantity));
        Assert.Equal(2, amended.Sum(f => f.Payload.Quantity));
        Assert.Single(amended);
        Assert.Equal(a, amended[0].SubmissionId);   // the amendment is booked under the original fact
    }

    [Theory]
    [InlineData(RejectCategory.Setting, "GDC", "GDC", false)]  // setting is punched in machining (MR sheet's SETTING column)
    [InlineData(RejectCategory.Setting, "MC", "MC", true)]     // ... and booked once, under CR
    [InlineData(RejectCategory.WarmUp, "GDC", "GDC", true)]
    [InlineData(RejectCategory.Casting, "MC", "GDC", false)]   // a casting defect found later is CRAM
    [InlineData(RejectCategory.CRAM, "FI", "GDC", true)]
    [InlineData(RejectCategory.CRAM, "LEAK", "GDC", false)]    // leak failures are leak tests, not punched rejects
    [InlineData(RejectCategory.CRAM, "GDC", "GDC", false)]    // CRAM is found AFTER casting
    [InlineData(RejectCategory.CRAM, "PT", "GDC", true)]
    [InlineData(RejectCategory.MR, "MC", "GDC", false)]       // MR is made in machining
    [InlineData(RejectCategory.MR, "MC", "MC", true)]
    public void Detection_stage_and_source_are_kept_apart_and_checked(string cat, string found, string made, bool ok)
    {
        var e = RegisterValidation.Validate(RegisterKinds.Rejection, new RegisterPayload { MachineId = 1, Quantity = 1, Category = cat, DetectionStage = found, SourceStage = made, Defect = "D" });
        Assert.Equal(ok, e.Count == 0);
    }

    [Fact]
    public void Blank_production_is_refused_and_zero_is_accepted()
    {
        Assert.NotEmpty(RegisterValidation.Validate(RegisterKinds.Production, new RegisterPayload { MachineId = 1 }));
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Production, new RegisterPayload { MachineId = 1, Produced = 0 }));
    }

    [Fact]
    public void Diff_and_signature_name_the_exact_version()
    {
        var v1 = new RegisterPayload { MachineId = 1, Quantity = 3, Category = RejectCategory.Casting };
        var v2 = v1 with { Quantity = 2 };
        var d = Assert.Single(RegisterPayload.Diff(v1, v2));
        Assert.Equal(("quantity", "3", "2"), (d.Field, d.Before, d.After));
        var id = Guid.NewGuid(); var at = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.NotEqual(ApprovalSignature.Compute(id, 1, v1, 5, at), ApprovalSignature.Compute(id, 2, v2, 5, at));
        Assert.Equal(64, ApprovalSignature.Compute(id, 1, v1, 5, at).Length);
    }

    [Theory]
    [InlineData("QualityInspector", RegisterRoles.Operator)]
    [InlineData("Supervisor", RegisterRoles.QualityManager)]
    [InlineData("PlantQualityManager", RegisterRoles.PlantQualityManager)]
    [InlineData("Management", RegisterRoles.Management)]
    [InlineData("Administrator", RegisterRoles.None)]
    public void Existing_roles_map_to_register_roles(string account, string register) => Assert.Equal(register, RegisterRoleMap.For(account));

    // ---- the punch lists (db/19 qa.RegisterDefects; a small excerpt here, the full seed is checked in the integration tests) ----
    private static readonly IReadOnlyList<DefectOption> Cat =
    [
        new(1, "GDC", "Casting", null, "Cold Shot", 1, "GDC Stage", "N", false, null),
        new(2, "GDC", "Casting", null, "Others", 2, "GDC Stage", "AD", true, null),
        new(3, "MC", "MR", null, "CHATTERING", 3, "Machine shop MR", "F", false, null),
        new(4, "MC", "Setting", null, "SETTING", 4, "Machine shop MR", "J", false, null),
        new(5, "MC", "CRAM", null, "POROSITY", 5, "Machine shop CRAM", "Y", false, null),
        new(6, "PT", "CRAM", null, "POROSITY", 6, "PT", "Y", false, null),
        new(7, "MC", "MR", null, "VMC OUT", 7, "Machine shop MR", "W", false, null, IsActive: false),
        new(8, "PT", "ReworkOperation", "Runout", "Runout", 8, "Detailed Rework Data", "L", false, null),
        new(9, "FI", "ReworkOperation", "Paint", "Paint Rework", 9, "Detailed Rework Data", "AA", false, null),
        new(10, "FI", "ReworkCause", "Paint", "Hanger touch", 10, "Detailed Rework Data", "AG", false, null),
    ];
    private static readonly Station Gdc_ = new("GDC-CAST", Gdc, "GDC", [RegisterKinds.Rejection], true, "GDC"), Mc_ = new("MC-LINE", Cnc, "MC", [RegisterKinds.Rejection], true, "MC"),
        Pt_ = new("PT-INSP", 3, "PT", [RegisterKinds.Rejection], true, "PT"), Rw_ = new("REWORK", Cnc, "RW", [RegisterKinds.Rework], true, "REWORK");
    private static RegisterPayload R(string cat, string found, string made, string? defect, string? remarks = null) =>
        new() { MachineId = 1, Quantity = 1, Category = cat, DetectionStage = found, SourceStage = made, Defect = defect, Remarks = remarks };

    [Fact]
    public void Each_station_offers_its_own_sheet_list_in_sheet_order_and_hides_retired_options()
    {
        Assert.Equal(["Cold Shot", "Others"], RegisterCatalogue.ForStation(Cat, Gdc_).Select(d => d.Name));
        Assert.Equal(["CHATTERING", "SETTING", "POROSITY"], RegisterCatalogue.ForStation(Cat, Mc_).Select(d => d.Name));   // VMC OUT retired
        Assert.Equal(["POROSITY"], RegisterCatalogue.ForStation(Cat, Pt_).Select(d => d.Name));
        Assert.Equal(["Runout", "Paint Rework", "Hanger touch"], RegisterCatalogue.ForStation(Cat, Rw_).Select(d => d.Name));
    }

    [Theory]
    [InlineData("GDC", RejectCategory.Casting, "GDC", "GDC", "Cold Shot", null, true)]
    [InlineData("GDC", RejectCategory.Casting, "GDC", "GDC", "Porosity at rim", null, false)]   // free text is never a defect
    [InlineData("GDC", RejectCategory.Casting, "GDC", "GDC", "CHATTERING", null, false)]        // another stage's defect
    [InlineData("GDC", RejectCategory.Casting, "GDC", "GDC", "Others", null, false)]            // "Others" needs a remark
    [InlineData("GDC", RejectCategory.Casting, "GDC", "GDC", "Others", "flow line", true)]
    [InlineData("GDC", RejectCategory.WarmUp, "GDC", "GDC", null, null, true)]
    [InlineData("MC", RejectCategory.Setting, "MC", "MC", null, null, true)]
    [InlineData("MC", RejectCategory.MR, "MC", "MC", "VMC OUT", null, false)]                   // retired option
    [InlineData("MC", RejectCategory.CRAM, "MC", "GDC", "POROSITY", null, true)]
    [InlineData("MC", RejectCategory.CRAM, "PT", "GDC", "POROSITY", null, false)]               // PT's list belongs to the PT station
    [InlineData("PT", RejectCategory.CRAM, "PT", "GDC", "POROSITY", null, true)]
    public void A_reject_is_one_of_its_stations_listed_defects(string station, string cat, string found, string made, string? defect, string? remarks, bool ok)
    {
        var s = station switch { "GDC" => Gdc_, "MC" => Mc_, _ => Pt_ };
        Assert.Equal(ok, RegisterCatalogue.Check(Cat, s, RegisterKinds.Rejection, R(cat, found, made, defect, remarks)).Count == 0);
    }

    [Theory]
    [InlineData("PT", "Runout", null, true)]
    [InlineData("GDC", "Runout", null, false)]          // runout is PT rework in Detailed Rework Data
    [InlineData("FI", "Paint", "Hanger touch", true)]
    [InlineData("FI", "Paint", null, false)]            // paint rework names its cause
    [InlineData("PT", "Runout", "Hanger touch", false)]
    public void Rework_is_a_listed_operation_of_its_stage_with_its_cause(string stage, string op, string? cause, bool ok) =>
        Assert.Equal(ok, RegisterCatalogue.Check(Cat, Rw_, RegisterKinds.Rework, new RegisterPayload { ReworkStage = stage, ReworkOperation = op, Operations = 1, Defect = cause }).Count == 0);

    [Fact]
    public void Rejects_on_a_machine_shift_without_a_count_are_left_out_of_CR_and_MR_and_named()
    {
        var facts = DayOne();   // machine 11 (GDC) has its count; add 3 casting rejects on machine 12, whose count is missing
        facts.Add(Rej(D1, RejectCategory.Casting, 3, 12));
        var (kept, excluded) = UncountedRejects.Exclude(facts, new HashSet<(int, int, DateOnly, string)> { (Gdc, 12, D1, "A") }, (_, _) => ("GDC", "SYN-7"));
        var r = RegisterRates.Period(kept, Casting, Machining, excluded).ToDictionary(x => x.Name);
        Assert.Equal((6, 100, 6.00m), (r["Overall"].Rejects, r["Overall"].Production!.Value, r["Overall"].Rate!.Value));   // not 9/100 (setting adds 0)
        Assert.EndsWith(" A GDC machine SYN-7: 3 rejects without a production count, left out", Assert.Single(excluded));   // R129: its code, not its number in the database
    }

    [Fact]
    public void A_machine_that_changed_die_counts_the_sum_of_its_per_die_counts()
    {
        List<PostedFact> facts = [
            F(RegisterKinds.Production, Gdc, D1, new RegisterPayload { MachineId = 1, Produced = 40, ModelId = 7, DieId = 70, NoRejectsConfirmed = true }),
            F(RegisterKinds.Production, Gdc, D1, new RegisterPayload { MachineId = 1, Produced = 25, ModelId = 7, DieId = 71, NoRejectsConfirmed = true }),
            F(RegisterKinds.Production, Gdc, D1, new RegisterPayload { MachineId = 2, Produced = 30, ModelId = 7, DieId = 70, NoRejectsConfirmed = true }),
            F(RegisterKinds.Production, Gdc, D1, new RegisterPayload { MachineId = 2, Produced = 10, ModelId = 7, DieId = 71 }),   // one die unconfirmed
        ];
        var rows = MachineShiftRules.Classify([1, 2], facts).ToDictionary(r => r.MachineId);
        Assert.Equal((65, MachineShiftState.RanConfirmedZero), (rows[1].Produced!.Value, rows[1].State));
        Assert.Equal((40, MachineShiftState.ZeroRejectsUnconfirmed), (rows[2].Produced!.Value, rows[2].State));
    }

    [Fact]
    public void Die_figures_take_casting_production_and_casting_origin_rejects_only()
    {
        List<PostedFact> facts = [
            F(RegisterKinds.Production, Gdc, D1, new RegisterPayload { MachineId = 1, Produced = 100, ModelId = 7, DieId = 70 }),
            F(RegisterKinds.Production, Cnc, D1, new RegisterPayload { MachineId = 21, Produced = 80, ModelId = 7, DieId = 70 }),   // machining count: not wheels cast
            Rej(D1, RejectCategory.WarmUp, 2) with { Payload = new RegisterPayload { MachineId = 1, Category = RejectCategory.WarmUp, Quantity = 2, DieId = 70 } },
            Rej(D1, RejectCategory.CRAM, 3) with { Payload = new RegisterPayload { MachineId = 21, Category = RejectCategory.CRAM, Quantity = 3, DieId = 70 } },
            Rej(D1, RejectCategory.MR, 4) with { Payload = new RegisterPayload { MachineId = 21, Category = RejectCategory.MR, Quantity = 4, DieId = 70 } },     // not the die's
        ];
        var row = Assert.Single(DieRules.FromFacts(facts, new HashSet<int> { Gdc }, id => $"M S{id - 69}"));
        Assert.Equal(("M S1", 100, 5, 5.00m, true), (row.Die, row.WheelsCast, row.CastingOriginRejects, row.Rate!.Value, row.Provisional));
    }

    /// <summary>R82 (Fable check H3): setting usage adds 0 to rejection (plant rule, 7 Dec), so a machine with only setting usage has
    /// no rejects: it is not "ran with rejects" and its zero still has to be confirmed.</summary>
    [Theory]
    [InlineData(4, 5, false, MachineShiftState.Conflict)]
    [InlineData(5, 5, false, MachineShiftState.RanWithRejects)]
    [InlineData(5, 1, true, MachineShiftState.Conflict)]
    [InlineData(5, 0, true, MachineShiftState.ZeroRejectsUnconfirmed)]
    public void R93_machine_counts_reconcile_across_runs(int made, int rejected, bool tick, string expected)
    {
        List<PostedFact> facts = [Prod(Gdc, D1, made - 1, 1, noRejects: tick), Prod(Gdc, D1, 1, 1)];
        if (rejected > 0) facts.Add(Rej(D1, RejectCategory.Casting, rejected, 1));
        var row = Assert.Single(MachineShiftRules.Classify([1], facts));
        Assert.Equal(expected, row.State);
        Assert.Equal(expected != MachineShiftState.RanWithRejects, MachineShiftState.IsException(row.State));
    }

    [Fact]
    public void Setting_usage_alone_is_not_rejects_in_the_machine_state()
    {
        List<PostedFact> facts = [Prod(Cnc, D1, 60, 21), Rej(D1, RejectCategory.Setting, 4, 21), Prod(Cnc, D1, 50, 22, noRejects: true), Rej(D1, RejectCategory.Setting, 2, 22),
            Prod(Cnc, D1, 40, 23), Rej(D1, RejectCategory.Setting, 1, 23), Rej(D1, RejectCategory.MR, 3, 23)];
        var rows = MachineShiftRules.Classify([21, 22, 23], facts).ToDictionary(r => r.MachineId);
        Assert.Equal((MachineShiftState.ZeroRejectsUnconfirmed, 0), (rows[21].State, rows[21].Rejects));
        Assert.Equal((MachineShiftState.RanConfirmedZero, 0), (rows[22].State, rows[22].Rejects));
        Assert.Equal((MachineShiftState.RanWithRejects, 3), (rows[23].State, rows[23].Rejects));
    }

    /// <summary>R82 (Fable check H1): die rates are read on the rate basis, as PeriodReportAsync now does: a reject of a machine-shift
    /// with no production count leaves the die's numerator (it is listed as left out), so the die is not ranked on wheels it never cast.</summary>
    [Fact]
    public void Die_rates_leave_out_rejects_of_a_machine_shift_with_no_count()
    {
        RegisterPayload R(int machine, string cat, int q) => new() { MachineId = machine, Category = cat, Quantity = q, DieId = 70 };
        List<PostedFact> facts = [
            F(RegisterKinds.Production, Gdc, D1, new RegisterPayload { MachineId = 1, Produced = 100, ModelId = 7, DieId = 70 }),
            F(RegisterKinds.Rejection, Gdc, D1, R(1, RejectCategory.Casting, 2)),
            F(RegisterKinds.Rejection, Gdc, D1, R(2, RejectCategory.Casting, 6)),   // machine 2 has no count this shift
        ];
        var (kept, excluded) = UncountedRejects.Exclude(facts, new HashSet<(int, int, DateOnly, string)> { (Gdc, 2, D1, "A") });
        Assert.Single(excluded);
        Assert.Equal((8, 8.00m), (DieRules.FromFacts(facts, Casting, _ => "D").Single().CastingOriginRejects, DieRules.FromFacts(facts, Casting, _ => "D").Single().Rate!.Value));
        var row = DieRules.FromFacts(kept, Casting, _ => "D").Single();
        Assert.Equal((100, 2, 2.00m), (row.WheelsCast, row.CastingOriginRejects, row.Rate!.Value));
    }

    private static readonly IReadOnlyList<ModelInfo> Models = [new(7, "SYN-A", true, [new(70, 7, "S1", true), new(71, 7, "S2", false)]), new(8, "SYN-B", true, [new(80, 8, "S1", true)]), new(9, "SYN-OLD", false, [])];

    [Theory]
    [InlineData(RegisterKinds.Production, null, 0, null, null, true)]      // an idle machine: a confirmed 0 needs no model
    [InlineData(RegisterKinds.Production, null, 40, 7, 70, true)]
    [InlineData(RegisterKinds.Production, null, 40, 7, null, false)]       // casting production names its die
    [InlineData(RegisterKinds.Production, null, 40, 7, 80, false)]         // another model's die
    [InlineData(RegisterKinds.Production, null, 40, 7, 71, false)]         // retired die
    [InlineData(RegisterKinds.Production, null, 40, 9, null, false)]       // model no longer in production
    [InlineData(RegisterKinds.Rejection, RejectCategory.Casting, 0, 7, 70, true)]
    [InlineData(RegisterKinds.Rejection, RejectCategory.Casting, 0, null, null, false)]
    public void Casting_entries_name_a_live_die_of_their_model(string kind, string? cat, int produced, int? model, int? die, bool ok)
    {
        var p = new RegisterPayload { MachineId = 1, Produced = kind == RegisterKinds.Production ? produced : null, Category = cat, ModelId = model, DieId = die };
        Assert.Equal(ok, RegisterMasterRules.Check(Models, new Station("GDC-CAST", Gdc, "GDC", [kind], true, "GDC"), kind, p).Count == 0);
    }

    [Theory]
    [InlineData(RejectCategory.MR, 8, null, true)]        // MR names the model; it is not the die's
    [InlineData(RejectCategory.MR, null, null, false)]
    [InlineData(RejectCategory.CRAM, 8, null, false)]     // CRAM is traced to the die that cast it
    [InlineData(RejectCategory.CRAM, 8, 80, true)]
    public void Machining_rejects_name_the_model_and_CRAM_names_its_die(string cat, int? model, int? die, bool ok) =>
        Assert.Equal(ok, RegisterMasterRules.Check(Models, new Station("MC-LINE", Cnc, "MC", [RegisterKinds.Rejection], true, "MC"), RegisterKinds.Rejection,
            new RegisterPayload { MachineId = 21, Category = cat, ModelId = model, DieId = die }).Count == 0);

    // ---------- several machines per station: casting machines, machining machines and leak testers ----------
    private static readonly Station GdcCast = new("GDC-CAST", Gdc, "Cast", [RegisterKinds.Rejection, RegisterKinds.Production], true, "GDC", [11, 12, 13]);
    private static readonly Station McLine = new("MC-LINE", Cnc, "MC", [RegisterKinds.Rejection, RegisterKinds.Production], true, "MC", [21, 22]);
    private static readonly Station Leak = new("LEAK", Cnc, "Leak", [RegisterKinds.LeakTest], true, "LEAK", [31, 32]);
    private static readonly Station McWip = new("MC-WIP", Cnc, "WIP", [RegisterKinds.WipCount], true, "MC");
    private static readonly IReadOnlyList<Station> Mapped = [GdcCast, McLine, Leak, McWip];

    [Fact]
    public void Each_station_offers_only_its_own_machines_in_service()
    {
        IReadOnlyList<int> cnc = [21, 22, 31, 32, 99];   // 99: in service but not mapped to any station
        Assert.Equal([21, 22], StationMachines.AtStation(McLine, Mapped, cnc));
        Assert.Equal([31, 32], StationMachines.AtStation(Leak, Mapped, cnc));
        Assert.Empty(StationMachines.AtStation(McWip, Mapped, cnc));
        Assert.Equal([31], StationMachines.AtStation(Leak, Mapped, [21, 22, 31]));   // leak tester 32 retired that day
    }

    [Fact]
    public void Only_machines_at_a_production_station_are_expected_to_have_a_count()
    {
        Assert.Equal([21, 22], StationMachines.Producing(Cnc, Mapped, [21, 22, 31, 32, 99]));   // leak testers and unmapped 99 excluded
        Assert.Equal([11, 12, 13], StationMachines.Producing(Gdc, Mapped, [11, 12, 13]));
        // the leak testers never show as "count missing" at handover
        var states = MachineShiftRules.Classify(StationMachines.Producing(Cnc, Mapped, [21, 22, 31, 32]), [Prod(Cnc, D1, 50, 21, noRejects: true), Prod(Cnc, D1, 40, 22, noRejects: true)]);
        Assert.All(states, s => Assert.NotEqual(MachineShiftState.CountMissing, s.State));
        Assert.Equal(2, states.Count);
    }

    [Fact]
    public void A_shop_with_nothing_mapped_keeps_every_machine_at_every_station()
    {
        var unmapped = new Station("PT-INSP", 3, "PT", [RegisterKinds.Rejection], true, "PT");
        Assert.Equal([41, 42], StationMachines.AtStation(unmapped, [unmapped], [41, 42]));
        Assert.Equal([41, 42], StationMachines.Producing(3, [unmapped], [41, 42]));
    }

    /// <summary>B3 (Astra M1): the map as it stood in a past window; a machine's first placement reaches back to before set-up.</summary>
    [Fact]
    public void Station_map_history_gives_each_window_the_stations_it_had()
    {
        var setUp = new DateTime(2031, 4, 7, 9, 0, 0, DateTimeKind.Utc);        // plant set-up maps the machines
        var moved = new DateTime(2031, 4, 9, 3, 0, 0, DateTimeKind.Utc);        // 32 moves from LEAK to MC-LINE during day 9 shift A
        StationMapChange C(int m, string? st, string? prev, DateTime at) => new(m, st, prev, at, 1, at);
        IReadOnlyList<StationMapChange> changes = [C(21, "MC-LINE", null, setUp), C(22, "MC-LINE", null, setUp), C(31, "LEAK", null, setUp), C(32, "LEAK", null, setUp), C(32, "MC-LINE", "LEAK", moved)];
        var now = new List<Station> { McLine with { MachineIds = [21, 22, 32] }, Leak with { MachineIds = [31] }, McWip };
        IReadOnlyList<int> roster = [21, 22, 31, 32];
        (DateTime, DateTime) Day(int d) => (new DateTime(2031, 4, d, 0, 30, 0, DateTimeKind.Utc), new DateTime(2031, 4, d + 1, 0, 30, 0, DateTimeKind.Utc));

        var (f1, t1) = Day(1);                                                      // a week before set-up: the first placement reaches back
        var before = StationMachines.During(now, changes, f1, t1);
        Assert.Equal([21, 22], StationMachines.Producing(Cnc, before, roster));    // leak testers are never "count missing"
        Assert.Equal([31, 32], StationMachines.AtStation(before.Single(s => s.Code == "LEAK"), before, roster));
        var (f8, t8) = Day(8);
        Assert.Equal([21, 22], StationMachines.Producing(Cnc, StationMachines.During(now, changes, f8, t8), roster));
        var (f9, t9) = Day(9);                                                      // moved mid-day: at both stations that day
        var day9 = StationMachines.During(now, changes, f9, t9);
        Assert.Equal([31, 32], StationMachines.AtStation(day9.Single(s => s.Code == "LEAK"), day9, roster));
        Assert.Equal([21, 22, 32], StationMachines.AtStation(day9.Single(s => s.Code == "MC-LINE"), day9, roster));
        var (f10, t10) = Day(10);
        var day10 = StationMachines.During(now, changes, f10, t10);
        Assert.Equal([31], StationMachines.AtStation(day10.Single(s => s.Code == "LEAK"), day10, roster));
        Assert.Equal([21, 22, 32], StationMachines.Producing(Cnc, day10, roster));
        Assert.Same(now, StationMachines.During(now, [], f1, t1));                 // no history: today's map
    }

    [Theory]
    [InlineData(RegisterKinds.Production, true)]
    [InlineData(RegisterKinds.Rejection, true)]
    [InlineData(RegisterKinds.LeakTest, true)]
    [InlineData(RegisterKinds.Transfer, false)]
    [InlineData(RegisterKinds.WipCount, false)]
    [InlineData(RegisterKinds.Rework, false)]
    public void Production_rejects_and_leak_tests_name_their_machine(string kind, bool needs) => Assert.Equal(needs, StationMachines.NeedsMachine(kind));

    [Fact]
    public void A_machine_added_or_retired_during_a_day_is_in_service_that_day()
    {
        var day = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
        var h = Quality.Core.Services.MachineHistory.Build(new[]
        {
            new Quality.Core.Abstractions.MachineStatusEvent(1, Quality.Core.Common.AuditActions.MachineCreated, day.AddHours(19), null, "{\"IsActive\":true}"),
            new Quality.Core.Abstractions.MachineStatusEvent(2, Quality.Core.Common.AuditActions.MachineDeactivated, day.AddHours(21), "{\"IsActive\":true}", "{\"IsActive\":false}"),
        });
        Assert.False(h[1].ActiveAt(day.AddHours(12)));                     // added in the evening: not yet there at noon
        Assert.True(h[1].ActiveDuring(day, day.AddDays(1)));               // but in service that day
        Assert.False(h[1].ActiveDuring(day.AddDays(-1), day));             // and not the day before
        Assert.True(h[2].ActiveDuring(day, day.AddDays(1)));               // retired in the evening: still in service that day
        Assert.False(h[2].ActiveDuring(day.AddDays(1), day.AddDays(2)));   // and gone the next day
    }
}
