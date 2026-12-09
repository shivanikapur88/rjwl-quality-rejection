using Quality.Core.Register;

namespace Quality.Tests.Unit;

/// <summary>R64 (Astra R63 H1): when decisions recorded before db/23 establish ONE group request of a signer. Synthetic ids only.</summary>
public class RegisterR64HistoricalGroupTests
{
    private static readonly DateTime At = new(2034, 9, 1, 3, 0, 0, DateTimeKind.Utc);
    private static readonly Guid G = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");
    private static string Note(int n, string? own = null) => RegisterService.GroupNote(G, n, own);
    private static List<TaggedDecision> Rows(int count, int declared, Func<int, string?>? note = null, Func<int, DateTime>? at = null, Func<int, int>? by = null, Func<int, string>? decision = null) =>
        Enumerable.Range(0, count).Select(i => new TaggedDecision(Guid.NewGuid(), 1, decision?.Invoke(i) ?? Decisions.Approve, by?.Invoke(i) ?? 7, note is null ? Note(declared) : note(i), at?.Invoke(i) ?? At)).ToList();

    [Fact]
    public void One_request_one_note_one_time_one_signer_establishes_the_group() =>
        Assert.True(RegisterService.EstablishesOneGroup(Rows(2, 2, _ => Note(2, "night check")), 7));

    [Fact]
    public void Two_approvals_whose_full_notes_differ_after_the_count_are_not_one_group() =>
        Assert.False(RegisterService.EstablishesOneGroup(Rows(2, 2, i => Note(2, i == 0 ? "first batch" : "second batch")), 7));

    [Fact]
    public void The_same_note_at_two_times_is_two_requests() =>
        Assert.False(RegisterService.EstablishesOneGroup(Rows(2, 2, at: i => At.AddMilliseconds(i)), 7));

    [Theory]
    [InlineData(2, 3)]   // fewer found than the note names
    [InlineData(3, 2)]   // more found than the note names
    public void The_count_named_must_equal_the_decisions_found(int found, int declared) =>
        Assert.False(RegisterService.EstablishesOneGroup(Rows(found, declared), 7));

    [Fact]
    public void Another_signer_or_another_decision_among_them_is_not_one_group()
    {
        Assert.False(RegisterService.EstablishesOneGroup(Rows(2, 2, by: i => i == 0 ? 7 : 8), 7));
        Assert.False(RegisterService.EstablishesOneGroup(Rows(2, 2, decision: i => i == 0 ? Decisions.Approve : Decisions.Verify), 7));
        Assert.False(RegisterService.EstablishesOneGroup(Rows(2, 2), 8));
    }

    [Fact]
    public void One_entry_twice_is_not_a_group()
    {
        var id = Guid.NewGuid();
        Assert.False(RegisterService.EstablishesOneGroup([new TaggedDecision(id, 1, Decisions.Approve, 7, Note(2), At), new TaggedDecision(id, 2, Decisions.Approve, 7, Note(2), At)], 7));
    }

    [Fact]
    public void The_batch_limit_of_the_time_bounds_a_group()
    {
        Assert.True(RegisterService.EstablishesOneGroup(Rows(RegisterService.GroupMax, RegisterService.GroupMax), 7));
        Assert.False(RegisterService.EstablishesOneGroup(Rows(RegisterService.GroupMax + 1, RegisterService.GroupMax + 1), 7));
    }
}
