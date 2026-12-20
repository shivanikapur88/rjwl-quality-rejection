using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Unit;

/// <summary>R74: per-weld booking (each welding operation is its own booking). Rules that need no database. SYNTHETIC values only:
/// the synthetic catalogue's welding code (WELD) and invented phenomena.</summary>
public sealed class RegisterR74RuleTests
{
    private static readonly RegisterOptions Plant = new(null, true, ApprovalLevels: 2);
    private static readonly RegisterOptions OneLevel = new(null, true);
    private static RegisterPayload Matrix(string group, string op, int n) => new() { ReworkStage = group, ReworkOperation = op, BookingPoint = "4", Defect = "Weld fault 1", Operations = n };
    private static RegisterPayload Legacy(string stage, string op, int n) => new() { ReworkStage = stage, ReworkOperation = op, Operations = n };

    /// <summary>Welding is told the same way everywhere: the matrix operation code WELD in groups 1–2 (RCM welding), 3B–4 and 5, or
    /// the earlier stages' "Welding" (GDC + Welding is RCM welding); other rework is not welding.</summary>
    [Fact]
    public void Welding_is_the_matrix_WELD_code_or_the_earlier_Welding_operation()
    {
        foreach (var g in new[] { BookingPoints.G12, BookingPoints.G3B4, BookingPoints.G5 })
            Assert.True(WeldRules.IsWelding(Plant, RegisterKinds.Rework, Matrix(g, "WELD", 1)), g);
        Assert.True(WeldRules.IsWelding(Plant, RegisterKinds.Rework, Legacy(Stages.Gdc, "Welding", 1)));
        Assert.True(RcmRule.IsRcm(Matrix(BookingPoints.G12, "WELD", 1)) && RcmRule.IsRcm(Legacy(Stages.Gdc, "Welding", 1)));
        Assert.False(WeldRules.IsWelding(Plant, RegisterKinds.Rework, Matrix(BookingPoints.G3B4, "MACHINING", 1)));
        Assert.False(WeldRules.IsWelding(Plant, RegisterKinds.Rework, Legacy(Stages.Machining, "Runout", 1)));
        Assert.False(WeldRules.IsWelding(Plant, RegisterKinds.Rejection, Matrix(BookingPoints.G3B4, "WELD", 1)));
        // a matrix group never matches the earlier name, nor an earlier stage the matrix code
        Assert.False(WeldRules.IsWelding(Plant, RegisterKinds.Rework, Matrix(BookingPoints.G3B4, "Welding", 1)));
        Assert.False(WeldRules.IsWelding(Plant, RegisterKinds.Rework, Legacy(Stages.Gdc, "WELD", 1)));
        // the private catalogue names its own codes (Register:WeldingOperations)
        var custom = Plant with { WeldingOperationCodes = ["SYN-WLD"] };
        Assert.True(WeldRules.IsWelding(custom, RegisterKinds.Rework, Matrix(BookingPoints.G5, "SYN-WLD", 1)));
        Assert.False(WeldRules.IsWelding(custom, RegisterKinds.Rework, Matrix(BookingPoints.G5, "WELD", 1)));
    }

    /// <summary>New welding work is one operation; other rework keeps its number; the one-level workflow (and the switch) keeps the
    /// earlier rule.</summary>
    [Fact]
    public void New_welding_work_is_one_operation_and_other_rework_keeps_its_number()
    {
        Assert.True(Plant.OneWeldPerBooking && !OneLevel.OneWeldPerBooking);
        Assert.Null(WeldRules.Check(Plant, RegisterKinds.Rework, Matrix(BookingPoints.G3B4, "WELD", 1)));
        var two = WeldRules.Check(Plant, RegisterKinds.Rework, Matrix(BookingPoints.G3B4, "WELD", 2));
        Assert.Equal((WeldRules.Code, "2"), (two!.Value.Code, two.Value.Arg));
        Assert.Contains("this entry says 2 welding operations", two.Value.Message);
        Assert.NotNull(WeldRules.Check(Plant, RegisterKinds.Rework, Legacy(Stages.Gdc, "Welding", 3)));   // RCM welding too
        Assert.Null(WeldRules.Check(Plant, RegisterKinds.Rework, Matrix(BookingPoints.G3B4, "MACHINING", 4)));
        Assert.Null(WeldRules.Check(Plant, RegisterKinds.Rework, Legacy(Stages.Machining, "Runout", 4)));
        Assert.Null(WeldRules.Check(OneLevel, RegisterKinds.Rework, Matrix(BookingPoints.G3B4, "WELD", 2)));
        Assert.Null(WeldRules.Check(Plant with { OneWeldPerBookingSetting = false }, RegisterKinds.Rework, Matrix(BookingPoints.G3B4, "WELD", 2)));
        Assert.NotNull(WeldRules.Check(OneLevel with { OneWeldPerBookingSetting = true }, RegisterKinds.Rework, Matrix(BookingPoints.G3B4, "WELD", 2)));
    }

    /// <summary>An earlier record of several welds in one booking is never split: corrected, rebooked or amended it keeps its count, or
    /// is corrected to 1; any other count is refused with its own code. A change TO welding is new welding work.</summary>
    [Fact]
    public void An_earlier_several_weld_booking_keeps_its_count_or_becomes_one()
    {
        var old = Matrix(BookingPoints.G3B4, "WELD", 2);
        Assert.True(WeldRules.IsAggregate(Plant, RegisterKinds.Rework, old));
        Assert.False(WeldRules.IsAggregate(Plant, RegisterKinds.Rework, Matrix(BookingPoints.G3B4, "WELD", 1)));
        Assert.Null(WeldRules.Check(Plant, RegisterKinds.Rework, old with { Defect = "Weld fault 2" }, before: old));
        Assert.Null(WeldRules.Check(Plant, RegisterKinds.Rework, old with { Operations = 1 }, before: old));
        var three = WeldRules.Check(Plant, RegisterKinds.Rework, old with { Operations = 3 }, before: old);
        Assert.Equal((WeldRules.AggregateCode, "2"), (three!.Value.Code, three.Value.Arg));
        // another rework corrected to welding of 2: new welding work
        Assert.Equal(WeldRules.Code, WeldRules.Check(Plant, RegisterKinds.Rework, old, before: Matrix(BookingPoints.G3B4, "MACHINING", 2))!.Value.Code);
        // a one-weld booking corrected to 2: new welding work
        Assert.Equal(WeldRules.Code, WeldRules.Check(Plant, RegisterKinds.Rework, old, before: old with { Operations = 1 })!.Value.Code);
    }
}
