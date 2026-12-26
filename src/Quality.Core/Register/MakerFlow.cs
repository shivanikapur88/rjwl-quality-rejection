using System.Text.Json;

namespace Quality.Core.Register;

// The matrix is private configuration. Stable operation keys include the booking point.
// Historical groups remain unchanged for reporting and rework decision history.
public sealed record MakerOperation(string Point, string Name, string[] Causes)
{
    public string Code => Point + "-" + Name;
}
public sealed record DailyCell(DateOnly Day, string Cell, int MachineId, int ModelId, int DieId);
public sealed record MakerFlow(MakerOperation[] Operations, DailyCell[] Assignments)
{
    [System.Text.Json.Serialization.JsonIgnore]
    private MakerFileIdentity? Identity { get; init; }
    private string? SourcePath { get; init; }

    // A missing independent reference fails trial readiness, not ordinary
    // registration. Malformed configuration and active-file errors still fail fast.
    public static MakerFlow? LoadReference(string? path)
    {
        try { return Load(path); }
        catch (UnauthorizedAccessException) { return null; }
        catch (IOException) { return null; }
    }

    public static MakerFlow? Load(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var full = Path.GetFullPath(path);
        var resolved = Path.GetPathRoot(full)!;
        foreach (var part in full[resolved.Length..].Split(Path.DirectorySeparatorChar))
        {
            var next = Path.Combine(resolved, part);
            FileSystemInfo info = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
            resolved = info.ResolveLinkTarget(true)?.FullName ?? next;
        }
        using var input = File.OpenRead(resolved);
        using var reader = new StreamReader(input);
        var data = JsonSerializer.Deserialize<MakerFlow>(reader.ReadToEnd(), new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidDataException("Empty maker matrix.");
        return data with { SourcePath = resolved, Identity = MakerFileIdentity.Read(input.SafeFileHandle) };
    }

    public bool SameSource(MakerFlow? other) => ReferenceEquals(this, other) ||
        Identity.HasValue && Identity == other?.Identity ||
        SourcePath != null && (string.Equals(SourcePath, other?.SourcePath, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) ||
            (other?.SourcePath != null && (OperatingSystem.IsLinux() || OperatingSystem.IsWindows()) && (Identity == null || other.Identity == null)));


    public bool Valid(RegisterOptions o)
    {
        static bool Bad(string s) => string.IsNullOrWhiteSpace(s) || s != s.Trim() || s.Any(char.IsControl);
        if (!o.ConfirmedRules || Operations is not { Length: > 0 } || Assignments == null ||
            Operations.Any(x => x == null || Bad(x.Point) || Bad(x.Name) || x.Code.Length > 60 ||
                !o.Points.Any(p => p.Code == x.Point) || x.Causes is not { Length: > 0 } ||
                x.Causes.Any(c => Bad(c) || c.Length > 120) ||
                x.Causes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != x.Causes.Length)) return false;
        return Operations.Select(x => x.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Operations.Length &&
            Stages.Detection.All(stage => Operations.Any(x => o.Points.Any(p => p.Stage == stage && p.Code == x.Point))) &&
            Assignments.All(x => x != null && x.Day != default && o.CastingCells?.Contains(x.Cell) == true &&
                x.MachineId > 0 && (x.ModelId > 0 && x.DieId > 0 || x.ModelId == 0 && x.DieId == 0)) && Assignments.Distinct().Count() == Assignments.Length &&
            Assignments.GroupBy(a => (a.Day,a.MachineId)).All(g => g.Count()==1 || g.All(a=>a.ModelId>0));
    }

    public IEnumerable<DefectOption> Options(RegisterOptions o, string stage)
    {
        int id = 0;
        foreach (var x in Operations)
        {
            var bp = o.Points.Single(b => b.Code == x.Point);
            int number = Operations.Where(a => a.Point == x.Point).TakeWhile(a => a != x).Count() + 1;
            for (int j = 0; j <= x.Causes.Length; ++j)
            {
                --id;
                if (bp.Stage != stage) continue;
                yield return new DefectOption(id, bp.ReworkGroup, j == 0 ? "ReworkOperation" : "ReworkCause",
                    x.Code, j == 0 ? x.Name : x.Causes[j-1], -id, "Maker workflow", "", false, null,
                    OptionNo: j == 0 ? number : j);
            }
        }
    }

    // No invented casting data when annotating an earlier operation. Changing its
    // point, quantity or any trace field requires the current workflow.
    public static bool LegacyNote(string kind, RegisterPayload p, RegisterPayload? before) =>
        kind == RegisterKinds.Rework && before is { CastingDate: null, CastingShift: null, CastingCell: null,
            MachineId: null, ModelId: null, DieId: null } && (before with { Remarks = p.Remarks }) == p;

    private DailyCell[] Snapshot(RegisterOptions o, DateTime utc) =>
        o.Allocations == null ? Assignments : o.Allocations.RowsAt(utc);

    // Only explicitly designated non-working dates may be skipped. A missing working
    // day is never treated as a holiday. No partial fallback unless explicitly enabled.
    public DailyCell[] Carried(RegisterOptions o, DateOnly day, DateTime utc)
    {
        if (!o.CarriesAllocation(day,utc)) return [];
        var rows = Snapshot(o,utc);
        var published = rows.Where(a=>a.Day==day).Select(a=>a.Cell).ToHashSet();
        if (published.Count != 0 && !o.CarryMissingCells) return [];
        var source = day.AddDays(-1);
        while (o.AllocationHolidays?.Contains(source)==true && source>DateOnly.MinValue) source=source.AddDays(-1);
        return rows.Where(a=>a.Day==source && !published.Contains(a.Cell)).Select(a=>a with { Day=day }).ToArray();
    }

    public DailyCell[] Effective(RegisterOptions o, DateOnly day, DateTime utc) =>
        [..Snapshot(o,utc), ..Carried(o,day,utc)];

    public string? Check(RegisterOptions o, string stage, string kind, RegisterPayload p, DateOnly day, RegisterPayload? before, DateTime? at = null)
    {
        if (LegacyNote(kind, p, before)) return null;
        if (kind == RegisterKinds.Rework)
        {
            if (!Operations.Any(x => x.Point == p.BookingPoint && x.Code == p.ReworkOperation &&
                x.Causes.Contains(p.Defect) && o.Points.Any(b => b.Code == x.Point && b.Stage == stage && b.ReworkGroup == p.ReworkStage)))
                return "Choose the rework operation.";
            if (p.CastingDate == null || string.IsNullOrWhiteSpace(p.CastingShift)) return "Give the casting date and shift of the wheel.";
            if (p.ModelId is not > 0) return "Choose the model.";
            if (p.DieId is not > 0 || p.CavityUnreadable == true) return RegisterMasterRules.DieNeeded;
            if (stage is Stages.Gdc or Stages.Machining ? p.MachineId is not > 0 : p.MachineId != null)
                return "Check the machine for this rework stage.";
            if (p.WorkLocation != null && p.WorkLocation != stage) return "Check the rework location.";
        }
        if (stage != Stages.Gdc || kind is not (RegisterKinds.Rejection or RegisterKinds.Rework or RegisterKinds.Production))
            return p.CastingCell == null ? null : "Check the casting cell.";
        if (before != null && p.CastingCell == before.CastingCell && p.MachineId == before.MachineId &&
            p.ModelId == before.ModelId && p.DieId == before.DieId && kind != RegisterKinds.Rework) return null;
        if (p.CastingCell == null || o.CastingCells?.Contains(p.CastingCell) != true) return "Check the casting cell.";
        var allocation = at is DateTime written ? Effective(o, day, written) : Assignments;
        if ((o.RequireDailyAssignments || o.Allocations != null || !o.Synthetic || Assignments.Length > 0) && !allocation.Any(a => a.Day == day && a.Cell == p.CastingCell &&
            a.MachineId == p.MachineId && (kind == RegisterKinds.Production && p.Produced == 0 ||
            a.ModelId == p.ModelId && a.DieId == p.DieId))) return "Check the daily cell, machine, model and cavity combination.";
        return null;
    }
}
