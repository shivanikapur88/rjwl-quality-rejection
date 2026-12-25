using System.Text.Json.Serialization;

namespace Quality.Core.Register;

/// <summary>
/// R128 (W10 C). A month of 20,000 bookings gave a report of 12 MB, nearly all of it booking lists that the screen draws only when asked.
/// <see cref="ForScreen"/> gives the same report with the number of rows of such a list instead of its rows. The complete report stays the
/// answer without that request, and Excel and the complete print are always made from it. <see cref="Stamp"/> says whether two answers were
/// made from the same bookings, so a list is never shown beside figures of another moment.
/// </summary>
public sealed partial record ManagementReport
{
    /// <summary>A booking list longer than this is sent when it is asked for.</summary>
    public const int ListShown = 300;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Stamp { get; private set; }

    /// <summary>The bookings the report was made from: their number, versions and states, whatever their order.</summary>
    public void StampFrom(IEnumerable<Submission> records)
    {
        ulong sum = 0; long n = 0;
        foreach (var s in records)
        {
            var h = 14695981039346656037UL;
            void Mix(ReadOnlySpan<byte> bytes) { foreach (var b in bytes) h = (h ^ b) * 1099511628211UL; }
            Mix(s.SubmissionId.ToByteArray()); Mix(BitConverter.GetBytes(s.CurrentVersion)); Mix(BitConverter.GetBytes(s.ApprovedVersion ?? 0)); Mix(System.Text.Encoding.ASCII.GetBytes(s.Status));
            sum += h; n++;
        }
        Stamp = FormattableString.Invariant($"{n}-{sum:x16}");
    }

    /// <summary>The report as the screen opens it. The first table of a section is always complete, and so is "MR detail", which the machine filter adds up.</summary>
    public ManagementReport ForScreen()
    {
        var tables = new List<ManagementTable>(Tables.Count);
        foreach (var t in Tables)
        {
            var copy = new ManagementTable(t.Name, t.Columns, t.Rows);
            copy.Breakdown.AddRange(t.Breakdown.Select(x => x.Rows.Count <= ListShown || x.Name == "MR detail" ? x : new ManagementTable(x.Name, x.Columns, []) { OmittedRows = x.Rows.Count }));
            tables.Add(copy);
        }
        return this with { Tables = tables };
    }

    private static readonly System.Globalization.CultureInfo Plain = System.Globalization.CultureInfo.InvariantCulture;
    /// <summary>R128 (D9): every time in the report is plant time, as the production day is.</summary>
    internal static string PlantTime(DateTime utc) => utc.AddMinutes(330).ToString("yyyy-MM-dd HH:mm:ss", Plain);

    private static bool IsPerson(string column) => column is "Authorised by" or "Requested by" or "Approved by";
    private IEnumerable<ManagementTable> Everything => Tables.SelectMany(t => t.Breakdown.Prepend(t));
    /// <summary>The user numbers still in the report, for one read of their names.</summary>
    public IReadOnlySet<int> People() => Everything.SelectMany(t => t.Columns.Select((c, i) => (c, i)).Where(x => IsPerson(x.c)).SelectMany(x => t.Rows.Select(r => r[x.i]).OfType<int>())).ToHashSet();
    /// <summary>R128 (D9): a decision is shown with the person's name, never with a user number alone. Two people of one name are told apart by their code.</summary>
    public void NamePeople(IReadOnlyDictionary<int, (string Name, string? Code)> people)
    {
        var same = people.Values.GroupBy(p => p.Name.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var shown = people.Where(p => !string.IsNullOrWhiteSpace(p.Value.Name))
            .ToDictionary(p => p.Key, p => p.Value.Name.Trim() + (same.Contains(p.Value.Name.Trim()) && !string.IsNullOrWhiteSpace(p.Value.Code) ? $" ({p.Value.Code.Trim()})" : ""));
        foreach (var t in Everything)
            for (var i = 0; i < t.Columns.Length; i++)
                if (IsPerson(t.Columns[i])) foreach (var r in t.Rows) if (r[i] is int id) r[i] = shown.GetValueOrDefault(id, $"User {id.ToString(Plain)}");
    }
}
