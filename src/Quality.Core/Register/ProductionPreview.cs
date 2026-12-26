using System.Text.Json;

namespace Quality.Core.Register;

public sealed record SelectionTrace(string Method, int Machine, int? SuggestedModel, int? SuggestedDie,
    string? Source, DateTimeOffset? Observed, int? Counter, bool UsedCount, bool Changed, string? Proof = null);

// A producer exports a complete, dated snapshot outside the application. No PLC access.
// A row represents a gross shift total for one uninterrupted model run. Never sum counters.
public sealed record ProductionSignal(int MachineId, int ModelId, [property: System.Text.Json.Serialization.JsonRequired] int Actual, DateTimeOffset At,
    string Shift, DateOnly Day, string Source, string Run, string? Cell, int? DieId, string? Customer);
public sealed record ProductionPreview(string State, ProductionSignal? Signal = null, string? Proof = null)
{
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
            if (selected.Length != 1) return new(selected.Length == 0 ? "missing" : "ambiguous");
            var s = selected[0];
            if (s.Actual is < 0 or > 99999 || s.ModelId <= 0 || s.At > now || string.IsNullOrWhiteSpace(s.Run)
                || s.Run.Length > 80 || (station.Stage=="MC" && (s.DieId!=null || s.Cell!=null)) || (station.Stage == "GDC" ? s.Source != "GDC" : s.Source is not ("LTM" or "VMC")))
                return new("invalid");
            var local = s.At.ToOffset(TimeSpan.FromMinutes(330));
            if (DateOnly.FromDateTime(local.DateTime.AddHours(-6)) != s.Day ||
                (local.Hour is >= 6 and < 18 ? "S1" : "S2") != s.Shift) return new("calendar");
            if (now - s.At > TimeSpan.FromMinutes(5)) return new("stale");
            if (station.Stage == "GDC" && !(context.DailyCells ?? []).Any(c => c.Day == s.Day &&
                c.MachineId == machine && c.Cell == s.Cell && c.ModelId == s.ModelId && c.DieId == s.DieId))
                return new("allocation", s);
            return new("current", s);
        }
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
        if (a == null || s == null || Owner!=owner || Attendance!=request.AttendanceId || Station!=request.StationCode ||
            request.ShiftCode!=s.Shift || request.ProductionDate!=s.Day ||
            a.Observed!=s.At || a.Source!=s.Source || a.Counter!=s.Actual || a.SuggestedModel!=s.ModelId ||
            a.SuggestedDie!=s.DieId || p.MachineId!=s.MachineId || a.Machine!=s.MachineId ||
            a.UsedCount && (p.Produced!=s.Actual || request.Kind!=RegisterKinds.Production)) return false;
        var different=p.ModelId!=s.ModelId || (s.Source=="GDC" && (p.DieId!=s.DieId || p.CastingCell!=s.Cell));
        if (different && (!a.Changed || a.UsedCount) || a.Changed && string.IsNullOrWhiteSpace(p.Remarks)) return false;
        var at=request.Queued ? request.SavedAtUtc?.UtcDateTime : utc;
        if (at==null || at>utc.AddMinutes(1) || at<s.At.UtcDateTime || at>s.At.UtcDateTime.AddMinutes(5))return false;
        if(request.Queued)return true;
        if(string.IsNullOrWhiteSpace(path))return false;
        try
        {
            using var f=File.OpenRead(path);
            if(f.Length>1048576)return false;
            var rows=JsonSerializer.Deserialize<ProductionSignal[]>(f,new JsonSerializerOptions(JsonSerializerDefaults.Web){AllowDuplicateProperties=false});
            if(rows==null || rows.Any(x=>x==null))return false;
            var matches=rows.Where(x=>x.Day==s.Day && x.Shift==s.Shift && x.MachineId==s.MachineId).ToArray();
            if(matches.Length!=1)return false;
            var latest=matches[0];
            return latest.At>=s.At && latest.At.UtcDateTime<=utc && latest.Actual>=s.Actual && latest.Actual<=99999 &&
                (request.Kind!=RegisterKinds.Production || latest.Actual==s.Actual) &&
                (latest with {At=s.At,Actual=s.Actual})==s;
        }
        catch(Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return false;}
    }
}
