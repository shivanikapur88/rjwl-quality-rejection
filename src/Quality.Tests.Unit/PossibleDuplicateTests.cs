using Quality.Core.Entities;
using Quality.Core.Services;

namespace Quality.Tests.Unit;

/// <summary>Mobile redesign §4: the observation-mode list of entries that may be one rejection saved twice.</summary>
public sealed class PossibleDuplicateTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 6, 0, 0, DateTimeKind.Utc);
    private static long _id;

    private static QualityRejectionEntry E(int minutes, int inspector = 42, int machine = 5, int phenomenon = 9, int qty = 2, int shop = 1, bool reversed = false) => new()
    {
        Id = ++_id, SubmissionId = Guid.NewGuid(), ShopId = shop, InspectorId = inspector, MachineId = machine, RejectionPhenomenonId = phenomenon,
        Quantity = qty, ServerCreatedAt = T0.AddMinutes(minutes), ReversedAt = reversed ? T0 : null, ReversedByCorrectionId = reversed ? 1 : null,
    };

    [Fact]
    public void Two_matching_entries_within_ten_minutes_are_listed_once_oldest_first()
    {
        var a = E(0); var b = E(9);
        var pair = Assert.Single(ReportService.FindPossibleDuplicates(new[] { b, a }));
        Assert.Equal((a.Id, b.Id, 540), (pair.First.Id, pair.Second.Id, pair.SecondsApart));
    }

    [Fact]
    public void Exactly_ten_minutes_apart_is_inside_the_window_and_just_over_is_not()
    {
        Assert.Single(ReportService.FindPossibleDuplicates(new[] { E(0), E(10) }));
        var late = E(0); late.ServerCreatedAt = late.ServerCreatedAt.AddSeconds(-1);
        Assert.Empty(ReportService.FindPossibleDuplicates(new[] { late, E(10) }));
    }

    [Theory]
    [InlineData("inspector")]
    [InlineData("machine")]
    [InlineData("phenomenon")]
    [InlineData("quantity")]
    [InlineData("shop")]
    public void Any_difference_in_inspector_machine_phenomenon_quantity_or_shop_is_not_a_match(string field)
    {
        var b = field switch
        {
            "inspector" => E(1, inspector: 4), "machine" => E(1, machine: 6), "phenomenon" => E(1, phenomenon: 10),
            "quantity" => E(1, qty: 3), _ => E(1, shop: 2),
        };
        Assert.Empty(ReportService.FindPossibleDuplicates(new[] { E(0), b }));
    }

    [Fact]
    public void Reversed_entries_are_left_out_and_a_run_of_three_gives_two_pairs()
    {
        Assert.Empty(ReportService.FindPossibleDuplicates(new[] { E(0), E(2, reversed: true) }));
        Assert.Equal(2, ReportService.FindPossibleDuplicates(new[] { E(0), E(4), E(8) }).Count());
    }

    [Fact]
    public void A_correction_replacement_takes_no_part_in_a_pair()
    {
        var replacement = E(0); replacement.CorrectsEntryId = 9001;          // written by an approved correction, not by a Save
        Assert.Empty(ReportService.FindPossibleDuplicates(new[] { replacement, E(2) }));
    }
}
