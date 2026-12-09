using Quality.Core.Entities;
using Quality.Core.Register;
using Quality.Core.Services;

namespace Quality.Tests.Unit;

/// <summary>R65: Astra's review of R64 (synthetic ids and shifts only).</summary>
public class RegisterR65Tests
{
    private static readonly DateTime At = new(2034, 10, 1, 3, 0, 0, DateTimeKind.Utc);
    private static readonly Guid G = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");
    private static string N => G.ToString("N");
    private static List<TaggedDecision> Rows(int count, string note) =>
        Enumerable.Range(0, count).Select(_ => new TaggedDecision(Guid.NewGuid(), 1, Decisions.Approve, 7, note, At)).ToList();

    /// <summary>M2: only the note exactly as GroupNote writes it establishes a group (the count without leading zeros, "entry" for one
    /// and "entries" otherwise, the group's own note trimmed after ": ").</summary>
    [Theory]
    [InlineData(1, "Group {0} (1 entry)", true)]
    [InlineData(2, "Group {0} (2 entries)", true)]
    [InlineData(2, "Group {0} (2 entries): night check", true)]
    [InlineData(2, "Group {0} (02 entries)", false)]
    [InlineData(1, "Group {0} (01 entry)", false)]
    [InlineData(1, "Group {0} (1 entries)", false)]
    [InlineData(2, "Group {0} (2 entry)", false)]
    [InlineData(2, "Group {0} (2 entries):  night check", false)]
    [InlineData(2, "Group {0} (2 entries): night check ", false)]
    [InlineData(2, "Group {0} (2 entries):", false)]
    [InlineData(2, "Group {0} (2 entries) night check", false)]
    [InlineData(2, "Group {0} (+2 entries)", false)]
    public void Only_the_writers_exact_note_grammar_establishes_a_group(int count, string form, bool establishes)
    {
        var note = string.Format(System.Globalization.CultureInfo.InvariantCulture, form, N);
        Assert.Equal(establishes, RegisterService.EstablishesOneGroup(Rows(count, note), 7));
        if (establishes) Assert.Equal(note, RegisterService.GroupNote(G, count, note.Contains(": ", StringComparison.Ordinal) ? note[(note.IndexOf(": ", StringComparison.Ordinal) + 2)..] : null));
    }

    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private static readonly DateOnly Cutover = new(2034, 11, 1);
    private static readonly DateTime CutUtc = new(2034, 11, 1, 0, 30, 0, DateTimeKind.Utc);

    /// <summary>M4: the calendar snapshot is current for a date only when it is the table as it stands (not the default, not an older
    /// copy kept after a failed read) and, for a date on or after the S1/S2 cutover, read after the cutover started.</summary>
    [Fact]
    public void A_calendar_snapshot_is_current_only_when_fresh_and_read_after_the_cutover_for_later_days()
    {
        var table = new ShiftCalendar(ShiftCalendar.Default(Zone).Shifts, Zone, ShiftCalendar.DefaultHistoricalCodes, Cutover);
        Assert.True(table.WithFreshness(false, CutUtc.AddMinutes(1), CutUtc).IsCurrentFor(Cutover));
        Assert.True(table.WithFreshness(false, CutUtc.AddMinutes(-1), CutUtc).IsCurrentFor(Cutover.AddDays(-1)));   // a day before the cutover
        Assert.False(table.WithFreshness(false, CutUtc.AddMinutes(-1), CutUtc).IsCurrentFor(Cutover));               // read before it began
        Assert.False(table.WithFreshness(false, null, CutUtc).IsCurrentFor(Cutover));                              // read time unknown
        Assert.False(table.WithFreshness(true, CutUtc.AddMinutes(1), CutUtc).IsCurrentFor(Cutover.AddDays(-1)));   // an older copy kept after a failed read
        Assert.False(new ShiftCalendar(ShiftCalendar.Default(Zone).Shifts, Zone) { IsFallback = true }.IsCurrentFor(Cutover.AddDays(-1)));
        // no cutover configured: a fresh read is current for any day
        Assert.True(ShiftCalendar.Default(Zone).WithFreshness(false, At, null).IsCurrentFor(Cutover.AddDays(30)));
        // the snapshot is a copy: the calendar it came from is unchanged
        var stale = table.WithFreshness(true, At, CutUtc);
        Assert.True(stale.IsStale);
        Assert.False(table.IsStale);
        Assert.Equal(table.ShiftWindow(Cutover, "B"), stale.ShiftWindow(Cutover, "B"));
    }

    /// <summary>M4: a shift with no hours of its own in the calendar (an unknown code) has no authoritative window.</summary>
    [Fact]
    public void A_named_shift_without_hours_of_its_own_has_no_window()
    {
        var cal = new ShiftCalendar(new[]
        {
            new ShiftDefinition { ShiftCode = "S1", ShiftName = "S1", StartTime = new(6, 0), SortOrder = 1 },
            new ShiftDefinition { ShiftCode = "S2", ShiftName = "S2", StartTime = new(18, 0), SortOrder = 2 },
        }, Zone);
        Assert.True(cal.HasWindow("S1", Cutover));
        Assert.False(cal.HasWindow("ZZ", Cutover));
    }
}
