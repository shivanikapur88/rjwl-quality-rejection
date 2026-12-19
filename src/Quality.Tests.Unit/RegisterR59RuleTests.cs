using System.Text.Json;
using System.Text.RegularExpressions;
using Quality.Core.Register;

namespace Quality.Tests.Unit;

/// <summary>
/// R59: the six booking points, the revised rejection sheets and the rework matrix, on SYNTHETIC cases. The catalogue is db/19's
/// generic options with db/22's stage rules applied, plus tools/register/catalogue/catalogue.synthetic.json (invented labels).
/// Numbered A2..A11 where a test is (part of) one of the round's twelve acceptance tests.
/// </summary>
public sealed class RegisterR59RuleTests
{
    private static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "db"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("repository root not found");
    }

    /// <summary>db/19's catalogue rows, db/22's retirements, and the synthetic catalogue as the generator writes it.</summary>
    internal static IReadOnlyList<DefectOption> Catalogue(Func<DefectOption, DefectOption>? edit = null)
    {
        var list = new List<DefectOption>(); var id = 1;
        var db19 = File.ReadAllText(Path.Combine(Root(), "db", "19_upgrade_master_shopfloor_register.sql"));
        var retired = new HashSet<(string, string)> { ("MC", "POROSITY"), ("MC", "OVER DIE COAT"), ("MC", "PAINT PEEL OFF"), ("MC", "OVER DFT"), ("PT", "AIR LEAKAGE"), ("PT", "OVER DIE COAT"),
            ("PT", "PAINT PEEL OFF"), ("PT", "OVER DFT"), ("FI", "AIR LEAKAGE"), ("FI", "RUN OUT") };
        foreach (Match m in Regex.Matches(db19, @"\(N'(\w+)', N'(\w+)', (NULL|N'[^']*'), N'([^']*)', (\d+), N'([^']*)', N'(\w*)', (\d)"))
        {
            var (stage, cat, name) = (m.Groups[1].Value, m.Groups[2].Value, m.Groups[4].Value);
            var op = m.Groups[3].Value == "NULL" ? null : m.Groups[3].Value[2..^1];
            list.Add(new DefectOption(id++, stage, cat, op, name, int.Parse(m.Groups[5].Value), m.Groups[6].Value, m.Groups[7].Value, m.Groups[8].Value == "1", null,
                !(cat == "CRAM" && retired.Contains((stage, name.ToUpperInvariant())))));
        }
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "tools", "register", "catalogue", "catalogue.synthetic.json")));
        var sort = 1000; var no = 1;
        foreach (var o in json.RootElement.GetProperty("postOperations").EnumerateArray())
            list.Add(new DefectOption(id++, "PO", RejectCategory.Casting, null, o.GetProperty("name").GetString()!, sort++, DprSheets.Gdc, "", o.TryGetProperty("remark", out var r) && r.GetBoolean(), null, true,
                o.GetProperty("key").GetString(), no++, o.TryGetProperty("dpr", out var a) ? a.GetString() : null, 59));
        foreach (var g in json.RootElement.GetProperty("rework").EnumerateObject())
        {
            var opNo = 1;
            foreach (var op in g.Value.EnumerateArray())
            {
                var code = op.GetProperty("code").GetString()!;
                list.Add(new DefectOption(id++, g.Name, "ReworkOperation", code, op.GetProperty("name").GetString()!, sort++, DprSheets.Rework, "", false, null, true, op.GetProperty("key").GetString(), opNo++, null, 59));
                var phNo = 1;
                foreach (var ph in op.GetProperty("phenomena").EnumerateArray())
                    list.Add(new DefectOption(id++, g.Name, "ReworkCause", code, ph.GetString()!, sort++, DprSheets.Rework, "", false, null, true, $"{op.GetProperty("key").GetString()}.{phNo}", phNo++, null, 59));
            }
        }
        return edit is null ? list : list.Select(edit).ToList();
    }

    private static Station At(string stage) => new($"{stage}-ST", stage == Stages.Gdc || stage == Stages.PostOps ? 1 : 2, stage, [RegisterKinds.Rejection, RegisterKinds.Rework], true, stage);
    private static readonly IReadOnlyList<BookingPoint> P = BookingPoints.Default;

    [Fact]
    public void A1_booking_point_table_defaults_are_valid_and_a_wrong_table_is_named()
    {
        Assert.Empty(BookingPointRules.Problems(BookingPoints.Default, BookingPoints.DefaultReview));
        Assert.Equal(["1", "2", "3A", "3B", "4", "5"], BookingPoints.Default.Select(p => p.Code));
        Assert.Equal(["GDC+PO", "GDC+PO", "MR+CRAM", "MR+CRAM", "PT+FI", "PT+FI"], BookingPoints.Default.Select(p => p.ReviewGroup));
        Assert.Equal([BookingPoints.G12, BookingPoints.G12, BookingPoints.G3A, BookingPoints.G3B4, BookingPoints.G3B4, BookingPoints.G5], BookingPoints.Default.Select(p => p.ReworkGroup));
        var bad = BookingPoints.Default.Select(p => p.Code == "4" ? p with { Stage = "XX", ReworkGroup = "G9" } : p).Append(BookingPoints.Default[2]).ToList();
        var problems = BookingPointRules.Problems(bad, BookingPoints.DefaultReview);
        Assert.Contains(problems, x => x.Contains("3A is listed 2 times"));
        Assert.Contains(problems, x => x.Contains("stage \"XX\" is not a reject stage"));
        Assert.Contains(problems, x => x.Contains("\"G9\" is not a rework group"));
        Assert.Contains(problems, x => x.Contains("booked at more than one point"));
    }

    [Theory]
    [InlineData(Stages.Gdc, RejectCategory.WarmUp, "1")]
    [InlineData(Stages.Gdc, RejectCategory.Casting, "1")]
    [InlineData(Stages.PostOps, RejectCategory.Casting, "2")]
    [InlineData(Stages.Machining, RejectCategory.MR, "3A")]
    [InlineData(Stages.Machining, RejectCategory.Setting, "3A")]
    [InlineData(Stages.Machining, RejectCategory.CRAM, "3B")]
    [InlineData(Stages.PreTreatment, RejectCategory.CRAM, "4")]
    [InlineData(Stages.Final, RejectCategory.CRAM, "5")]
    [InlineData(Stages.PostOps, RejectCategory.WarmUp, null)]
    [InlineData(Stages.PreTreatment, RejectCategory.MR, null)]
    public void A4_every_reject_has_one_booking_point(string stage, string category, string? point) =>
        Assert.Equal(point, BookingPoints.ForReject(P, stage, category)?.Code);

    [Fact]
    public void A2_warm_up_only_at_GDC_and_Post_Operations_books_casting_defects_without_a_machine()
    {
        var po = new RegisterPayload { Category = RejectCategory.WarmUp, DetectionStage = Stages.PostOps, SourceStage = Stages.Gdc, Quantity = 2 };
        Assert.Contains("Warm-up is booked at GDC only.", RegisterValidation.Validate(RegisterKinds.Rejection, po));
        var cat = Catalogue();
        Assert.Contains("WarmUp is not booked at PO.", RegisterCatalogue.Check(cat, At(Stages.PostOps), RegisterKinds.Rejection, po, P));
        var cast = new RegisterPayload { Category = RejectCategory.Casting, DetectionStage = Stages.PostOps, SourceStage = Stages.Gdc, Quantity = 1, Defect = "Post-op fault 1" };
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rejection, cast));   // no machine at Post Operations
        Assert.Empty(RegisterCatalogue.Check(cat, At(Stages.PostOps), RegisterKinds.Rejection, cast, P));
        // a GDC defect is not on the Post Operations list
        Assert.Contains("Choose the defect from the PO Casting list.", RegisterCatalogue.Check(cat, At(Stages.PostOps), RegisterKinds.Rejection, cast with { Defect = "Pin Deep" }, P));
        // a booking point that does not match the stage and category is refused
        Assert.Contains(RegisterCatalogue.Check(cat, At(Stages.PostOps), RegisterKinds.Rejection, cast with { BookingPoint = "1" }, P), e => e.Contains("booked at booking point 2, not 1"));
    }

    [Theory]
    [InlineData(Stages.Machining, "AIR LEAKAGE", true)]
    [InlineData(Stages.Machining, "RUN OUT", true)]
    [InlineData(Stages.Machining, "POROSITY", false)]
    [InlineData(Stages.Machining, "OVER DIE COAT", false)]
    [InlineData(Stages.Machining, "PAINT PEEL OFF", false)]
    [InlineData(Stages.Machining, "OVER DFT", false)]
    [InlineData(Stages.PreTreatment, "POROSITY", true)]
    [InlineData(Stages.PreTreatment, "RUN OUT", true)]
    [InlineData(Stages.PreTreatment, "AIR LEAKAGE", false)]
    [InlineData(Stages.PreTreatment, "OVER DFT", false)]
    [InlineData(Stages.Final, "POROSITY", true)]
    [InlineData(Stages.Final, "OVER DIE COAT", true)]
    [InlineData(Stages.Final, "PAINT PEEL OFF", true)]
    [InlineData(Stages.Final, "OVER DFT", true)]
    [InlineData(Stages.Final, "AIR LEAKAGE", false)]
    [InlineData(Stages.Final, "RUN OUT", false)]
    public void A5_stage_specific_CRAM_defects_reach_only_their_own_sheet(string stage, string defect, bool allowed)
    {
        var p = new RegisterPayload { Category = RejectCategory.CRAM, DetectionStage = stage, SourceStage = Stages.Gdc, Quantity = 1, Defect = defect, MachineId = stage == Stages.Machining ? 1 : null };
        var errors = RegisterCatalogue.Check(Catalogue(), At(stage), RegisterKinds.Rejection, p, P);
        if (allowed) Assert.Empty(errors);
        else Assert.Contains(errors, e => e.Contains("was retired from the " + stage + " CRAM list"));
    }

    private static RegisterPayload Rw(string point, string group, string op, string ph, int ops = 1) =>
        new() { ReworkStage = group, BookingPoint = point, ReworkOperation = op, Defect = ph, Operations = ops };

    [Fact]
    public void A6_every_allowed_rework_pair_passes_and_one_disallowed_pair_per_group_fails()
    {
        var cat = Catalogue();
        var pairs = 0;
        foreach (var bp in P)
            foreach (var op in cat.Where(o => o.Category == "ReworkOperation" && o.Stage == bp.ReworkGroup))
                foreach (var ph in cat.Where(o => o.Category == "ReworkCause" && o.Stage == bp.ReworkGroup && o.Operation == op.Operation))
                {
                    var p = Rw(bp.Code, bp.ReworkGroup, op.Operation!, ph.Name);
                    Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rework, p));
                    Assert.Empty(RegisterCatalogue.Check(cat, At(bp.Stage), RegisterKinds.Rework, p, P));
                    pairs++;
                }
        // 1 and 2 share 1-2 (8 each), 3A 9, 3B and 4 share 3B-4 (15 each), 5 12
        Assert.Equal(8 + 8 + 9 + 15 + 15 + 12, pairs);
        Assert.Equal(13, cat.Count(o => o.Category == "ReworkOperation" && BookingPoints.IsReworkGroup(o.Stage)));
        Assert.Equal(44, cat.Count(o => o.Category == "ReworkCause" && BookingPoints.IsReworkGroup(o.Stage)));
        // one disallowed pair per group: a phenomenon of another operation of the same group
        Assert.Contains(RegisterCatalogue.Check(cat, At(Stages.Gdc), RegisterKinds.Rework, Rw("1", "G12", "WELD", "Other fault 1"), P), e => e.Contains("is not a phenomenon of Welding"));
        Assert.Contains(RegisterCatalogue.Check(cat, At(Stages.Machining), RegisterKinds.Rework, Rw("3A", "G3A", "ID", "Chatter mark 1"), P), e => e.Contains("is not a phenomenon of ID"));
        Assert.Contains(RegisterCatalogue.Check(cat, At(Stages.PreTreatment), RegisterKinds.Rework, Rw("4", "G3B4", "FILLING", "Grind fault 1"), P), e => e.Contains("is not a phenomenon of Filling"));
        Assert.Contains(RegisterCatalogue.Check(cat, At(Stages.Final), RegisterKinds.Rework, Rw("5", "G5", "CASTING", "Weld fault 1"), P), e => e.Contains("is not a phenomenon of Casting"));
        // an operation of another group, a booking point of another stage, and a group the point does not book
        Assert.Contains(RegisterCatalogue.Check(cat, At(Stages.Gdc), RegisterKinds.Rework, Rw("1", "G12", "CHATTER", "Chatter mark 1"), P), e => e.Contains("not in the G12 matrix"));
        Assert.Contains(RegisterCatalogue.Check(cat, At(Stages.Gdc), RegisterKinds.Rework, Rw("5", "G5", "WELD", "Weld fault 1"), P), e => e.Contains("is not booked at this station"));
        Assert.Contains(RegisterCatalogue.Check(cat, At(Stages.Machining), RegisterKinds.Rework, Rw("3A", "G3B4", "WELD", "Weld fault 1"), P), e => e.Contains("books rework of group G3A, not G3B4"));
        // the maker sees the matrix of the station's booking points only
        var mc = RegisterCatalogue.ForStation(cat, At(Stages.Machining), P).Where(o => o.Category == "ReworkOperation").Select(o => o.Stage).Distinct().Order().ToList();
        Assert.Equal(["G3A", "G3B4"], mc);
        Assert.DoesNotContain(RegisterCatalogue.ForStation(cat, At(Stages.Final), P), o => o.Stage == "G12");
    }

    [Fact]
    public void A7_rework_counts_operations_and_needs_the_booking_point_operation_and_phenomenon()
    {
        var p = Rw("4", "G3B4", "WELD", "Weld fault 2", 2);
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rework, p));
        Assert.Contains("Enter how many operations were done (1 or more).", RegisterValidation.Validate(RegisterKinds.Rework, p with { Operations = 0 }));
        Assert.Contains("Choose the booking point.", RegisterValidation.Validate(RegisterKinds.Rework, p with { BookingPoint = null }));
        Assert.Contains("Choose the phenomenon (what was reworked).", RegisterValidation.Validate(RegisterKinds.Rework, p with { Defect = " " }));
        Assert.Contains("Choose where the rework was done.", RegisterValidation.Validate(RegisterKinds.Rework, p with { WorkLocation = "MOON" }));
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rework, p with { WorkLocation = "RCM" }));   // where it was done is apart from the booking point
        // the earlier rework (REWORK bay) is unchanged
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rework, new RegisterPayload { ReworkStage = Stages.PreTreatment, ReworkOperation = "Welding", Operations = 1 }));
    }

    [Fact]
    public void A9_a_choice_retired_between_save_and_sync_is_named_as_retired()
    {
        var cat = Catalogue(o => o.Stage == "G3B4" && o.Name == "Weld fault 2" ? o with { IsActive = false } : o);
        var errors = RegisterCatalogue.Check(cat, At(Stages.PreTreatment), RegisterKinds.Rework, Rw("4", "G3B4", "WELD", "Weld fault 2"), P);
        Assert.Equal(["\"Weld fault 2\" was retired from the Welding phenomenon list; choose one in use now."], errors);
        var opRetired = Catalogue(o => o.Stage == "G5" && o.Category == "ReworkOperation" && o.Operation == "CASTING" ? o with { IsActive = false } : o);
        Assert.Contains(RegisterCatalogue.Check(opRetired, At(Stages.Final), RegisterKinds.Rework, Rw("5", "G5", "CASTING", "Porosity"), P), e => e.Contains("was retired from the G5 rework list"));
    }

    [Fact]
    public void A3_unreadable_cavity_has_no_die_and_a_die_is_still_needed_otherwise()
    {
        var p = new RegisterPayload { Category = RejectCategory.Casting, DetectionStage = Stages.Gdc, SourceStage = Stages.Gdc, Quantity = 1, Defect = "Pin Deep", MachineId = 1, ModelId = 1, CavityUnreadable = true, DieId = 4 };
        Assert.Contains(RegisterValidation.Validate(RegisterKinds.Rejection, p), e => e.Contains("cavity that could not be read has no die"));
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rejection, p with { DieId = null }));
    }

    // ---- the six sheets, the rework report and the bridge ----

    private static readonly DateOnly D = new(2031, 3, 4);
    private static readonly IReadOnlyList<ModelInfo> Models =
        [new(1, "SYN-M1", true, [new DieInfo(11, 1, "S1", true), new DieInfo(12, 1, "S2", true)]), new(2, "SYN-M2", true, [new DieInfo(21, 2, "1", true)])];
    private static PostedFact F(string kind, RegisterPayload p, string shift = "S1") => new(Guid.NewGuid(), kind, 1, D, shift, p, D.ToDateTime(TimeOnly.MinValue));
    private static PostedFact Rej(string stage, string cat, string? defect, int qty, int? die = 11, string shift = "S1", bool unreadable = false) =>
        F(RegisterKinds.Rejection, new RegisterPayload { DetectionStage = stage, Category = cat, Defect = defect, Quantity = qty, ModelId = die is 21 ? 2 : 1, DieId = unreadable ? null : die, CavityUnreadable = unreadable ? true : null,
            SourceStage = cat is RejectCategory.MR or RejectCategory.Setting ? Stages.Machining : Stages.Gdc }, shift);
    private static SheetViews Views(params PostedFact[] facts) => RegisterSheetViews.Build(D, D, facts, Catalogue(), Models, P, [], true);

    [Fact]
    public void A2_warm_up_3_and_casting_2_print_Total_2_and_CR_5()
    {
        var v = Views(Rej(Stages.Gdc, RejectCategory.WarmUp, null, 3), Rej(Stages.Gdc, RejectCategory.Casting, "Pin Deep", 2));
        var gdc = v.Views.Single(x => x.Point == "1");
        Assert.True(gdc.HasWarmUp);
        Assert.Equal(new SheetCell(2, 1), gdc.TotalRow.Total);
        Assert.Equal(new SheetCell(3, 1), gdc.TotalRow.WarmUp);
        Assert.DoesNotContain(RegisterSheetViews.WarmUpColumn, gdc.Columns);
        Assert.False(v.Views.Single(x => x.Point == "2").HasWarmUp);   // Post Operations: no Warm-Up
        var cr = v.Bridge.Single(b => b.Measure == "CR");
        Assert.Equal((5, 5, true), (cr.PrintedQty, cr.HeadlineQty, cr.Agrees));
        // R59 revised: the printed GDC subtotal is 2; the total-rejection headline adds Warm-Up once: 5. Setting usage would add 0.
        var total = v.Bridge.Single(b => b.Measure == "Total rejection");
        Assert.Equal((5, 5, true), (total.PrintedQty, total.HeadlineQty, total.Agrees));
        var withSetting = Views(Rej(Stages.Gdc, RejectCategory.WarmUp, null, 3), Rej(Stages.Gdc, RejectCategory.Casting, "Pin Deep", 2), Rej(Stages.Machining, RejectCategory.Setting, null, 4));
        Assert.Equal((5, 5), (withSetting.Bridge.Single(b => b.Measure == "Total rejection").HeadlineQty, withSetting.Bridge.Single(b => b.Measure == "CR").HeadlineQty));
        Assert.Equal(SheetViews.Complete, v.Status);
        // detail rows come first, then the Total row
        Assert.Equal(["SYN-M1"], gdc.Rows.Select(r => r.Model));
    }

    [Fact]
    public void A3_cavity_and_shift_are_apart_four_combinations_make_two_cavity_rows()
    {
        var v = Views(Rej(Stages.Gdc, RejectCategory.Casting, "Pin Deep", 1, 11, "S1"), Rej(Stages.Gdc, RejectCategory.Casting, "Pin Deep", 2, 11, "S2"),
            Rej(Stages.Gdc, RejectCategory.Casting, "Pin Deep", 4, 12, "S1"), Rej(Stages.Gdc, RejectCategory.Casting, "Pin Deep", 8, 12, "S2"),
            Rej(Stages.Gdc, RejectCategory.Casting, "Gas Block", 1, null, "S1", unreadable: true));
        var rows = v.Views.Single(x => x.Point == "1").Rows;
        Assert.Equal([("SYN-M1", "S1", 3, 2), ("SYN-M1", "S2", 12, 2), ("SYN-M1", RegisterSheetViews.CavityUnreadable, 1, 1)], rows.Select(r => (r.Model, r.Cavity, r.Total.Qty, r.Total.Bookings)));
        Assert.Equal(16, v.Views.Single(x => x.Point == "1").TotalRow.Total.Qty);
    }

    [Fact]
    public void A8_R59rev_MR_SETTING_is_usage_that_adds_0_to_MR_CR_and_total_rejection()
    {
        var v = Views(Rej(Stages.Machining, RejectCategory.MR, "CHATTERING", 2), Rej(Stages.Machining, RejectCategory.Setting, null, 1),
            Rej(Stages.Machining, RejectCategory.CRAM, "AIR LEAKAGE", 1), Rej(Stages.PreTreatment, RejectCategory.CRAM, "POROSITY", 1), Rej(Stages.Final, RejectCategory.CRAM, "OVER DFT", 1));
        var mr = v.Views.Single(x => x.Point == "3A");
        Assert.True(mr.HasSetting);
        Assert.Equal(RegisterSheetViews.SettingColumn, mr.Columns[^1]);
        Assert.Equal(1, mr.TotalRow.Cells[RegisterSheetViews.SettingColumn].Qty);   // the usage is shown in its column ...
        Assert.Equal(2, mr.TotalRow.Total.Qty);                                       // ... and is not in the MR Total
        Assert.Equal((2, 2, true), v.Bridge.Single(b => b.Measure == "MR") is var b ? (b.PrintedQty, b.HeadlineQty, b.Agrees) : default);
        Assert.Equal(0, v.Bridge.Single(b => b.Measure == "CR").HeadlineQty);
        Assert.Equal((1, 1, 0), v.Bridge.Single(b => b.Measure == "Setting usage") is var s ? (s.PrintedQty, s.HeadlineQty, s.DprQty) : default);
        Assert.Equal(5, v.Bridge.Single(b => b.Measure == "Total rejection").HeadlineQty);   // MR 2 + CRAM 3; setting 0
        Assert.Equal([1, 1, 1], new[] { "3B", "4", "5" }.Select(p => v.Views.Single(x => x.Point == p).TotalRow.Total.Qty));
        Assert.True(v.Views.Single(x => x.Point == "4").CastingDayShift);
        Assert.Equal([false, false, false, true, true], new[] { "1", "2", "3A", "4", "5" }.Select(p => v.Views.Single(x => x.Point == p).CastingDayShift));   // R82: not PO
        Assert.All(v.Bridge.Where(x => x.Measure != LeakRule.Measure), x => Assert.True(x.Agrees, x.Measure));
        // no leak-tester record here: the one Air Leakage booking at 3B is flagged (a note), the sheets stay complete
        Assert.Equal((0, 1, false), v.Bridge.Single(b => b.Measure == LeakRule.Measure) is var l ? (l.PrintedQty, l.HeadlineQty, l.Agrees) : default);
        Assert.Contains(v.Notes, n => n.StartsWith("Flag: 1 Air Leakage", StringComparison.Ordinal));
    }

    [Fact]
    public void R59rev_leak_tester_failures_reconcile_with_Air_Leakage_once_per_wheel()
    {
        // wheel W1 failed, was re-run before the rule and passed (an older record): one failed wheel; W2 passed. One Air Leakage booking.
        var facts = new[]
        {
            F(RegisterKinds.LeakTest, new RegisterPayload { WheelId = "SYN-W1", CastingDate = D, LeakResult = "Fail" }),
            F(RegisterKinds.LeakTest, new RegisterPayload { WheelId = " syn-w1", CastingDate = D, LeakResult = "Pass" }),
            F(RegisterKinds.LeakTest, new RegisterPayload { WheelId = "SYN-W2", CastingDate = D, LeakResult = "Pass" }),
            Rej(Stages.Machining, RejectCategory.CRAM, "Air Leakage", 1),   // the defect name matches case-insensitively
        };
        var v = Views(facts);
        var leak = v.Bridge.Single(b => b.Measure == LeakRule.Measure);
        Assert.Equal((1, 1, true), (leak.PrintedQty, leak.HeadlineQty, leak.Agrees));
        Assert.DoesNotContain(v.Notes, n => n.StartsWith("Flag:", StringComparison.Ordinal));
        Assert.Equal(1, LeakageRules.Summarize(facts).Single().WheelsFailed);   // the retest counts once
        // a second failure with no booking is flagged, never filled in with a wheel
        var v2 = Views([.. facts, F(RegisterKinds.LeakTest, new RegisterPayload { WheelId = "SYN-W3", CastingDate = D, LeakResult = "Fail" })]);
        Assert.Equal((2, 1, false), v2.Bridge.Single(b => b.Measure == LeakRule.Measure) is var l2 ? (l2.PrintedQty, l2.HeadlineQty, l2.Agrees) : default);
        Assert.Contains(v2.Notes, n => n.Contains("1 failure(s) not yet booked as scrap", StringComparison.Ordinal));
        // R60 (Astra R59 M4): the stage sheets are whole, but the range is not called complete while the leak line differs
        Assert.Equal(SheetViews.AwaitingReconciliation, v2.Status);
        Assert.Equal(("agree", "differs"), (v2.Checks!.StageSheets, v2.Checks.Leak));
        Assert.Contains(v2.Unresolved, u => u == "Awaiting Quality reconciliation: leak tester failures 2, Air Leakage rejections 1.");
        Assert.Equal((SheetViews.Complete, "agree"), (v.Status, v.Checks!.Leak));
    }

    [Fact]
    public void A8_worked_example_PT_two_welds_then_FI_accepted_or_scrapped()
    {
        var welds = F(RegisterKinds.Rework, Rw("4", "G3B4", "WELD", "Weld fault 1", 2));
        var accepted = Views(welds);
        Assert.Equal(2, accepted.Rework.Single().Operations);
        Assert.Equal(1, accepted.Rework.Single().Bookings);
        Assert.Equal(0, accepted.Bridge.Single(b => b.Measure == "CRAM at FI").HeadlineQty);
        Assert.Equal(2, accepted.Bridge.Single(b => b.Measure == "Rework operations").HeadlineQty);
        var scrapped = Views(welds, Rej(Stages.Final, RejectCategory.CRAM, "POROSITY", 1));
        Assert.Equal(2, scrapped.Rework.Single().Operations);
        Assert.Equal(1, scrapped.Bridge.Single(b => b.Measure == "CRAM at FI").HeadlineQty);
        Assert.Equal((1, 2), (scrapped.Bridge.Single(b => b.Measure == "Total rejection").HeadlineQty, scrapped.Bridge.Single(b => b.Measure == "Rework operations").HeadlineQty));
        Assert.Equal(0, accepted.Bridge.Single(b => b.Measure == "Total rejection").HeadlineQty);
        // operations are not wheels: the rework report's line is "unmapped" until the plant gives it a DPR column
        Assert.Equal(RegisterSheetViews.Unmapped, scrapped.Rework.Single().Dpr);
        // R60 (Astra R59 M4): unmapped rework keeps the range from being called complete, and says how many operations wait
        Assert.Equal(SheetViews.AwaitingReconciliation, scrapped.Status);
        Assert.Equal(("unmapped", 2), (scrapped.Checks!.DprCoverage, scrapped.Checks.UnmappedOperations));
        Assert.Contains(scrapped.Unresolved, u => u.StartsWith("Awaiting a DPR column: 2 rework operation(s)", StringComparison.Ordinal));
        Assert.Contains(scrapped.Notes, n => n.Contains("no Detailed Rework Data column yet"));
    }

    [Fact]
    public void A11_an_incomplete_range_names_each_unresolved_item()
    {
        var v = RegisterSheetViews.Build(D, D, [Rej(Stages.Final, RejectCategory.CRAM, "POROSITY", 1)], Catalogue(), Models, P, ["2 bookings pending for verification"], true);
        Assert.Equal(SheetViews.Incomplete, v.Status);
        Assert.Equal(["2 bookings pending for verification"], v.Unresolved);
        // a booking that finds no sheet (a table without FI CRAM) is named, never dropped
        var noFi = P.Where(p => p.Code != "5").ToList();
        var w = RegisterSheetViews.Build(D, D, [Rej(Stages.Final, RejectCategory.CRAM, "POROSITY", 1)], Catalogue(), Models, noFi, [], true);
        Assert.Equal(SheetViews.Incomplete, w.Status);
        Assert.Contains(w.Unresolved, u => u.Contains("found at FI") && u.Contains("no booking point"));
        Assert.Equal(SheetViews.Unavailable, SheetViews.NotAvailable(D, D, "The catalogue could not be read: unavailable.", true).Status);
    }

    [Fact]
    public void A10_DPR_layout_v2_uses_PT_and_FI_lists_and_v1_keeps_the_machining_headings()
    {
        var cat = Catalogue(o => o.Stage == Stages.PreTreatment && o.Category == RejectCategory.CRAM && o.Name == "POROSITY" ? o with { Name = "PT-ONLY HEADING" } : o);
        var v2 = DprLayout.FromOptions(cat);
        var v1 = DprLayout.FromOptions(cat, 1);
        Assert.Contains(v2.Stage[DprSheets.Pt], h => h.Heading == "PT-ONLY HEADING");
        Assert.DoesNotContain(v1.Stage[DprSheets.Pt], h => h.Heading == "PT-ONLY HEADING");
        Assert.Equal(v1.Stage[DprSheets.CramMc], v1.Stage[DprSheets.Pt]);
        Assert.Equal((2, 1), (v2.Version, v1.Version));
        // a Post Operations defect is exported under the GDC heading the catalogue gives it; unmapped matrix rework is noted
        Assert.Equal("Pin Deep", v2.Aliases[DprSheets.Gdc]["POST-OP FAULT 1"]);
        var m = new DprMonth("2031-03", [], [new DprStageRow(D, DprSheets.Gdc, "SYN-M1", 10, 0, new Dictionary<string, int> { ["Post-op fault 1"] = 2, ["Pin Deep"] = 1 }, 0)],
            [new DprReworkRow(D, "G3B4", "WELD", "Weld fault 1", 2), new DprReworkRow(D, Stages.PreTreatment, "Welding", null, 1)], []);
        var x = RegisterDpr.ForLayout(m, v2);
        Assert.Equal(3, x.Rows.Single().Defects["Pin Deep"]);
        Assert.Equal([Stages.PreTreatment], x.Rework.Select(r => r.Stage));
        Assert.Contains(x.Notes, n => n.Contains("Unmapped rework") && n.Contains("Welding · Weld fault 1: 2 operations"));
    }

    [Fact]
    public void A10_db22_retires_exactly_the_stage_rule_options()
    {
        var sql = File.ReadAllText(Path.Combine(Root(), "db", "22_upgrade_master_register_r59.sql"));
        foreach (var x in new[] { "(N'MC', N'POROSITY')", "(N'PT', N'AIR LEAKAGE')", "(N'FI', N'RUN OUT')", "(N'FI', N'AIR LEAKAGE')" }) Assert.Contains(x, sql);
        Assert.Contains("N'PO'", sql);
        Assert.DoesNotContain("DELETE", sql, StringComparison.OrdinalIgnoreCase);   // retire, never delete
    }
    /// <summary>R59 revised (plant rules, 7 Dec): one punch is one wheel and MR and CRAM need the cavity under the plant workflow;
    /// setting usage keeps its count; a correction of an older record keeps the quantity and the missing cavity it had; the
    /// one-level workflow keeps the earlier rules.</summary>
    [Fact]
    public void R59rev_punch_rules_one_wheel_and_cavity_with_older_records_kept()
    {
        var plant = new RegisterOptions(null, true, ApprovalLevels: 2);
        var oneLevel = new RegisterOptions(null, true);
        RegisterPayload R(string cat, int q, int? die = null, bool unread = false) => new() { Category = cat, Quantity = q, DieId = die, CavityUnreadable = unread ? true : null };
        Assert.True(plant.OneWheelPerPunch && plant.CavityRequired && !oneLevel.OneWheelPerPunch && !oneLevel.CavityRequired);
        Assert.Equal([PunchRules.OneWheel], PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.Casting, 10)));
        Assert.Empty(PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.Setting, 4)));
        Assert.Empty(PunchRules.Check(plant, RegisterKinds.Rework, new RegisterPayload { Operations = 2 }));
        Assert.Equal([PunchRules.CavityNeeded], PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.MR, 1)));
        Assert.Equal([PunchRules.CavityUnreadable], PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.CRAM, 1, unread: true)));
        Assert.Empty(PunchRules.Check(plant with { UnreadableCavityAllowed = true }, RegisterKinds.Rejection, R(RejectCategory.CRAM, 1, unread: true)));
        Assert.Empty(PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.MR, 1, die: 7)));
        // an older record of 3 wheels with no cavity keeps both when corrected; it cannot be raised to 4
        var old = R(RejectCategory.MR, 3);
        Assert.Empty(PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.MR, 3), old));
        Assert.Equal([PunchRules.OneWheel], PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.MR, 4), old));
        // one level: as before
        Assert.Empty(PunchRules.Check(oneLevel, RegisterKinds.Rejection, R(RejectCategory.MR, 5)));
        // configuration wins over the workflow default
        Assert.False((plant with { OneWheelPerPunchSetting = false }).OneWheelPerPunch);
    }
}
