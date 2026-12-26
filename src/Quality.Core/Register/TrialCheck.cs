namespace Quality.Core.Register;

public sealed record TrialAssignmentGap(string Station, string Shift);
public sealed record TrialRoster(string Station, string Stage, string Shift, bool Available);

// A diagnostic for the selected day. It cannot activate a profile, approve
// imported data or grant a cover assignment.
public sealed record TrialCheck(DateOnly Day, int Operations, int Choices, int Assignments,
    int MissingCustomers, int InvalidLinks, int UnassignedMachines, string[] Issues)
{
    public TrialRoster[] RosterGaps { get; init; } = [];
    public TrialAssignmentGap[] AssignmentGaps { get; init; } = [];
    public int[] MissingMachineIds { get; init; } = [];
    public bool ChecksPassed => Issues.Length == 0;
    public static TrialCheck Inspect(RegisterOptions options, DateOnly day, IEnumerable<string> shifts,
        IReadOnlyList<ModelInfo> models, Func<int,string?> customer, HashSet<int> casting, HashSet<int> machining,
        IEnumerable<string> stages, IReadOnlyList<TrialRoster>? rosters = null,
        IReadOnlyDictionary<(string Station,string Shift),IReadOnlyList<int>>? castingRosters = null, DateTime? now = null, DailyCell[]? candidate = null)
    {
        var issues = new List<string>();
        if (!options.ConfirmedRules || options.MonthEndProblem()!=null || !options.LeakNoRetest ||
            !options.OneWeldPerBooking || !options.CavityRequired) issues.Add("Check confirmed rules");
        if (!shifts.Order().SequenceEqual(new[]{"S1","S2"})) issues.Add("Check S1 and S2");
        if (!Stages.Detection.All(stages.Contains)) issues.Add("Check the five stations");
        // A stage name alone cannot prove that any of its stations can book.
        var gaps = new List<TrialRoster>();
        foreach (var stage in Stages.Detection)
        {
            var stations = (rosters ?? []).Where(r => r.Stage == stage).GroupBy(r => r.Station).ToList();
            foreach (var shift in new[]{"S1","S2"})
            {
                if (stations.Count == 0) gaps.Add(new("",stage,shift,false));
                foreach (var station in stations)
                    if (!station.Any(r => r.Shift == shift && r.Available))
                        gaps.Add(new(station.Key,stage,shift,false));
            }
        }
        if (gaps.Count > 0) issues.Add("Check machine availability by station and shift");
        var active = models.Where(m=>m.IsActive).ToList();
        int missing = active.Count(m=>string.IsNullOrWhiteSpace(customer(m.Id)));
        if (missing>0 || active.Count==0 || active.Any(m=>!m.Dies.Any(d=>d.IsActive)))
            issues.Add("Check customers and cavities");
        var ops = options.Maker?.Operations ?? [];
        var choices = ops.Sum(o=>o.Causes.Length);
        // Counts from the supplied matrix. A revision needs a fresh comparison.
        foreach(var (point,n,c) in new[]{("1",2,9),("2",3,11),("3A",4,9),("4",4,15),("5",3,12)})
        {
            var group = ops.Where(o=>o.Point==point).ToList();
            if (group.Count!=n || group.Sum(o=>o.Causes.Length)!=c || ops.Length!=16)
            { issues.Add("Check the rework matrix"); break; }
        }
        // The approved copy is maintained independently of the active file.
        // Daily assignments may change without changing the operation list.
        var reference = options.ApprovedMaker?.Operations;
        if (options.Maker?.SameSource(options.ApprovedMaker) == true || reference == null || reference.Length != ops.Length || !ops.Zip(reference).All(pair =>
                pair.Second != null && pair.First.Point == pair.Second.Point && pair.First.Name == pair.Second.Name &&
                pair.Second.Causes != null && pair.First.Causes.SequenceEqual(pair.Second.Causes)))
            issues.Add("Check the approved rework operations and causes");
        // A candidate replaces this day. Never mask a missing machine with yesterday’s list.
        var daily = candidate ?? (now is DateTime at ? options.Maker?.Effective(options, day, at) : options.Maker?.Assignments)?.Where(x=>x.Day==day).ToArray() ?? [];
        var cells = options.CastingCells ?? [];
        var pairs=active.SelectMany(m=>m.Dies.Where(d=>d.IsActive).Select(d=>(m.Id,d.Id))).ToHashSet();
        // A link to a retired cavity does not cover a machine. A combination
        // usable at one station need not be selectable at another.
        var usable = daily.Where(x => cells.Contains(x.Cell) && casting.Contains(x.MachineId) &&
            (pairs.Contains((x.ModelId,x.DieId)) || x.ModelId==0 && x.DieId==0)).ToArray();
        var assigned = usable.Select(x => x.MachineId).ToHashSet();
        int invalid = daily.Length - usable.Length;
        int uncovered = casting.Except(assigned).Count();
        var blocked = new List<TrialAssignmentGap>();
        if (castingRosters != null)
            foreach (var (key, ids) in castingRosters)
                if (ids.Count != 0 && !ids.Any(assigned.Contains))
                    blocked.Add(new(key.Station,key.Shift));
        if (blocked.Count > 0) issues.Add("No usable daily casting assignment for these stations and shifts");
        if (casting.Count==0 || machining.Count==0 || invalid>0) issues.Add("Check machine and model links");
        if (usable.Length==0 || uncovered!=0 || cells.Except(usable.Select(x=>x.Cell)).Any())
            issues.Add("Review daily assignments and idle machines");
        return new(day,ops.Length,choices,daily.Length,missing,invalid,uncovered,issues.ToArray())
            { MissingMachineIds = casting.Except(assigned).Order().ToArray(), RosterGaps = gaps.ToArray(), AssignmentGaps = blocked.ToArray() };
    }
}
