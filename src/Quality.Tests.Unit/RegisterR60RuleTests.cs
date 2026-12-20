using Quality.Core.Entities;
using Quality.Core.Register;
using Quality.Core.Services;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R60 (Astra's review of R59 revised): rules that need no database. SYNTHETIC values only.</summary>
public sealed class RegisterR60RuleTests
{
    private static readonly RegisterOptions Plant = new(null, true, ApprovalLevels: 2);
    private static RegisterPayload R(string cat, int q, int? die = null) => new() { Category = cat, Quantity = q, DieId = die };

    /// <summary>H5: the older-record exception keeps a quantity and a missing cavity only within the same category.</summary>
    [Fact]
    public void The_older_record_exception_does_not_survive_a_change_of_category()
    {
        var setting = R(RejectCategory.Setting, 3);
        Assert.Equal([PunchRules.OneWheel, PunchRules.CavityNeeded], PunchRules.Check(Plant, RegisterKinds.Rejection, R(RejectCategory.MR, 3), before: setting));
        Assert.Equal([PunchRules.CavityNeeded], PunchRules.Check(Plant, RegisterKinds.Rejection, R(RejectCategory.MR, 1), before: setting));
        Assert.Empty(PunchRules.Check(Plant, RegisterKinds.Rejection, R(RejectCategory.MR, 1, die: 7), before: setting));
        // an older MR record of 3 wheels without a cavity is still corrected as it was
        var olderMr = R(RejectCategory.MR, 3);
        Assert.Empty(PunchRules.Check(Plant, RegisterKinds.Rejection, R(RejectCategory.MR, 3), before: olderMr));
        Assert.Equal([PunchRules.OneWheel], PunchRules.Check(Plant, RegisterKinds.Rejection, R(RejectCategory.MR, 4), before: olderMr));
        Assert.Equal([PunchRules.OneWheel, PunchRules.CavityNeeded], PunchRules.Check(Plant, RegisterKinds.Rejection, R(RejectCategory.CRAM, 3), before: olderMr));
    }

    /// <summary>L1: every configured shift-map key is checked and named.</summary>
    [Fact]
    public void Every_shift_map_key_is_checked_and_named()
    {
        static IReadOnlyList<string> P(params (string K, string V)[] kv) => new ShiftMapOptions(null, kv.ToDictionary(x => x.K, x => x.V, StringComparer.Ordinal)).Problems();
        Assert.Empty(P(("A", "S1"), ("C", "S2")));
        Assert.Equal(["Register:ShiftMap:AA is not one of the historical shifts A, B or C (keys are upper case)."], P(("AA", "S1")));
        Assert.Equal(["Register:ShiftMap:a is not one of the historical shifts A, B or C (keys are upper case)."], P(("a", "S1")));
        Assert.Equal(["Register:ShiftMap:S1 is not one of the historical shifts A, B or C (keys are upper case)."], P(("S1", "S2")));
        Assert.Equal(["Register:ShiftMap:B has no value; give S1 or S2, or remove the key to report B as Unresolved."], P(("B", "")));
        Assert.Equal(["Register:ShiftMap:B = S3 is not a mapping of an old shift to S1 or S2."], P(("B", "S3")));
        Assert.Equal(3, P(("A", "S1"), ("B", " "), ("C", "X"), ("D", "S2")).Count);
    }

    /// <summary>M5: after the cutover the active shifts must be S1 06:00 order 1 and S2 18:00 order 2.</summary>
    [Fact]
    public void The_cutover_requires_exactly_S1_and_S2_in_order()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        var cut = new DateOnly(2034, 6, 1);
        var abc = ShiftCalendar.Default(zone);
        var s1s2 = PlantShifts.Calendar(zone);
        Assert.Null(PlantShifts.CutoverProblem(abc, null, cut));                     // no cutover configured
        Assert.Null(PlantShifts.CutoverProblem(abc, cut, cut.AddDays(-1)));          // before it: A/B/C are right
        Assert.False(PlantShifts.RanEarly(abc, cut, cut.AddDays(-1)));
        Assert.Contains("run db/21", PlantShifts.CutoverProblem(abc, cut, cut)!);   // on the day: refused until db/21 ran
        Assert.Null(PlantShifts.CutoverProblem(s1s2, cut, cut));
        Assert.True(PlantShifts.RanEarly(s1s2, cut, cut.AddDays(-1)));
        // S1/S2 in the wrong order (S2 first) or at other times are not the cutover the plant confirmed
        var swapped = new ShiftCalendar(
        [
            new ShiftDefinition { ShiftCode = "S2", ShiftName = "Shift S2", StartTime = new(18, 0), SortOrder = 1, IsActive = true },
            new ShiftDefinition { ShiftCode = "S1", ShiftName = "Shift S1", StartTime = new(6, 0), SortOrder = 2, IsActive = true },
        ], zone);
        Assert.NotNull(PlantShifts.CutoverProblem(swapped, cut, cut.AddDays(3)));
        var early = new ShiftCalendar(
        [
            new ShiftDefinition { ShiftCode = "S1", ShiftName = "Shift S1", StartTime = new(7, 0), SortOrder = 1, IsActive = true },
            new ShiftDefinition { ShiftCode = "S2", ShiftName = "Shift S2", StartTime = new(18, 0), SortOrder = 2, IsActive = true },
        ], zone);
        Assert.NotNull(PlantShifts.CutoverProblem(early, cut, cut));
    }
}
