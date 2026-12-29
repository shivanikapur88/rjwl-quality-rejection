using System.Text.Json;

namespace Quality.Core.Register;

internal sealed class SnapshotUnavailableException : Exception;

public sealed record SelectionTrace(string Method, int Machine, int? SuggestedModel, int? SuggestedDie,
    string? Source, DateTimeOffset? Observed, int? Counter, bool UsedCount, bool Changed, string? Proof = null,
    string? RunRef = null, string? PhysicalTool = null, string? MappingRevision = null, string? Origin = null);

// A producer exports a complete, dated snapshot outside the application. No PLC access.
// A row represents a gross shift total for one uninterrupted model run. Never sum counters.
public sealed record ProductionSignal(int MachineId, int ModelId, [property: System.Text.Json.Serialization.JsonRequired] int Actual, DateTimeOffset At,
    string Shift, DateOnly Day, string Source, string Run, string? Cell, int? DieId, string? Customer,
    string? PhysicalTool = null, string? MappingRevision = null, string? Origin = null)
{
    public string? Reference => Origin == null ? null : Run;
    public bool ValidOrigin() => Origin == null
        ? PhysicalTool == null && MappingRevision == null
        : (Source=="GDC" ? Origin is "Monitor" or "V15" : Origin==Source && PhysicalTool==null) &&
          !string.IsNullOrWhiteSpace(MappingRevision) && MappingRevision.Length<=80 &&
          PhysicalTool is not {Length:>80} && Run is {Length:64} && Run.All(char.IsAsciiHexDigit);
}
public sealed record ProductionPreview(string State, ProductionSignal? Signal = null, string? Proof = null, int? ModelOnly = null)
{
    public bool CountRecorded { get; init; }

    private static bool InShift(ProductionSignal row)
    {
        var local=row.At.ToOffset(TimeSpan.FromMinutes(330));
        return DateOnly.FromDateTime(local.DateTime.AddHours(-6))==row.Day &&
            (local.Hour is >=6 and <18 ? "S1" : "S2")==row.Shift;
    }
    public static ProductionPreview Read(string? path, RegisterContext context, int machine, DateTimeOffset now)
    {
        if (!context.Synthetic || string.IsNullOrWhiteSpace(path)) return new("off");
        var shift = context.OpenShift;
        var station = context.Stations.FirstOrDefault(x => x.Code == shift?.StationCode);
        if (shift == null || shift.UserId != context.UserId || shift.ProductionDate != context.Date || shift.HandedOver || shift.EndedAt != null || station == null || station.ShopId != shift.ShopId ||
            station.Stage is not ("GDC" or "MC") || !station.Machines.Any(m => m.Id == machine)
            || ((!context.MachinesAtStart || shift.MachineIds.Count > 0) && !shift.MachineIds.Contains(machine))) return new("scope");
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > 1048576) return new("invalid");
            var rows = JsonSerializer.Deserialize<ProductionSignal[]>(file, new JsonSerializerOptions(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false });
            if (rows == null || rows.Any(x => x == null)) return new("invalid");
            var selected = rows.Where(x => x.MachineId == machine && x.Shift == shift.ShiftCode &&
                x.Day == shift.ProductionDate).ToArray();
            // Multiple allocated cavities can establish the model, never the wheel
            // or a per-cavity output. Require independent, fresh rows for the set.
            if (station.Stage=="GDC" && selected.Length>0)
            {
                var first=selected[0];
                var dies=(context.DailyCells ?? []).Where(c=>c.Day==first.Day && c.MachineId==machine &&
                    c.ModelId==first.ModelId && c.Cell==first.Cell && c.DieId>0).Select(c=>c.DieId).ToHashSet();
                if (dies.Count>1 && selected.Any(x=>x.DieId is int die && dies.Contains(die)))
                {
                    if (selected.Length!=dies.Count || selected.Any(x=>x.DieId is not int die || !dies.Remove(die) ||
                        x.ModelId!=first.ModelId || x.Cell!=first.Cell || x.Run!=first.Run || x.Source!="GDC" ||
                        string.IsNullOrWhiteSpace(x.Run) || x.Run.Length>80 || x.Actual is <0 or >99999 ||
                        x.At>now || now-x.At>TimeSpan.FromMinutes(5) || !InShift(x))) return new("ambiguous");
                    return new("current", ModelOnly:first.ModelId);
                }
            }
            if (selected.Length != 1) return new(selected.Length == 0 ? "missing" : "ambiguous");
            var s = selected[0];
            if (!s.ValidOrigin() || s.Actual is < 0 or > 99999 || s.ModelId <= 0 || s.At > now || string.IsNullOrWhiteSpace(s.Run)
                || s.Run.Length > 80 || (station.Stage=="MC" && (s.DieId!=null || s.Cell!=null)) || (station.Stage == "GDC" ? s.Source != "GDC" : s.Source is not ("LTM" or "VMC")))
                return new("invalid");
            if (!InShift(s)) return new("calendar");
            if (now - s.At > TimeSpan.FromMinutes(5)) return new("stale");
            if (station.Stage == "GDC" && !(context.DailyCells ?? []).Any(c => c.Day == s.Day &&
                c.MachineId == machine && c.Cell == s.Cell && c.ModelId == s.ModelId && c.DieId == s.DieId))
                return new("allocation", s);
            return new("current", s);
        }
        catch (ArgumentOutOfRangeException) { return new("invalid"); }
        catch (JsonException) { return new("invalid"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return new("unavailable"); }
    }
}

// The server protects this evidence. It is bound to the operator, attendance and exact
// observation. A delayed queue is checked against the original observation, never today's run.
public sealed record SignalEvidence(int Owner, Guid Attendance, string Station, ProductionSignal Seen)
{
    public bool Matches(int owner, SubmitRequest request, DateTime utc, string? path)
    {
        var p=request.Payload;
        var a=p.SelectionTrace;
        var s=Seen;
        if (a == null || s == null || !s.ValidOrigin() || a.RunRef!=s.Reference || a.Origin!=s.Origin ||
            a.PhysicalTool!=s.PhysicalTool || a.MappingRevision!=s.MappingRevision || Owner!=owner || Attendance!=request.AttendanceId || Station!=request.StationCode ||
            request.ShiftCode!=s.Shift || request.ProductionDate!=s.Day ||
            a.Observed!=s.At || a.Source!=s.Source || a.Counter!=s.Actual || a.SuggestedModel!=s.ModelId ||
            a.SuggestedDie!=s.DieId || p.MachineId!=s.MachineId || a.Machine!=s.MachineId ||
            a.UsedCount && (p.Produced!=s.Actual || request.Kind!=RegisterKinds.Production)) return false;
        var different=p.ModelId!=s.ModelId || (s.Source=="GDC" && (p.DieId!=s.DieId || p.CastingCell!=s.Cell));
        if (different && (!a.Changed || a.UsedCount) || a.Changed && string.IsNullOrWhiteSpace(p.Remarks)) return false;
        // A client flag never waives validation. A signed historical observation
        // is eligible only if fresh at capture and independently old at receipt.
        var saved=request.SavedAtUtc?.UtcDateTime;
        var seen=s.At.UtcDateTime;
        if (seen>utc || (request.Queued && (saved==null || saved>utc.AddMinutes(2) || saved<seen.AddMinutes(-2)))) return false;
        if (request.Queued && saved>seen.AddMinutes(5)) return false;
        if (request.Queued && utc>seen.AddMinutes(5)) return true;
        if(string.IsNullOrWhiteSpace(path))throw new SnapshotUnavailableException();
        try
        {
            using var f=File.OpenRead(path);
            if(f.Length>1048576)throw new SnapshotUnavailableException();
            var rows=JsonSerializer.Deserialize<ProductionSignal[]>(f,new JsonSerializerOptions(JsonSerializerDefaults.Web){AllowDuplicateProperties=false});
            if(rows==null || rows.Any(x=>x==null))throw new SnapshotUnavailableException();
            var matches=rows.Where(x=>x.Day==s.Day && x.Shift==s.Shift && x.MachineId==s.MachineId).ToArray();
            if(matches.Length==0)return false;
            if(matches.Length!=1)return false;
            var latest=matches[0];
            return latest.At>=s.At && latest.At.UtcDateTime<=utc && latest.Actual>=s.Actual && latest.Actual<=99999 &&
                (latest.Actual==s.Actual || latest.At>s.At) &&
                latest.At.UtcDateTime>=utc.AddMinutes(-5) &&
                (latest with {At=s.At,Actual=s.Actual})==s;
        }
        catch(Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or ArgumentException or NotSupportedException){throw new SnapshotUnavailableException();}
    }
}
