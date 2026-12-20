using System.Text.Json;

namespace Quality.Core.Register;

// Single isolated API instance. One immutable snapshot per publication, including rollback.
// The exclusive lease prevents a second writer from serving a different in-memory history.
public sealed record AllocationRevision(int Version, DateTime AtUtc, int Actor, DateOnly Day,
    string Reason, int? Restore, DailyCell[] Rows);

public sealed class AllocationJournal : IDisposable
{
    private readonly string path;
    private readonly FileStream lease;
    private readonly object gate = new();
    private volatile AllocationRevision[] history;
    public AllocationRevision Current => history[^1];
    public AllocationRevision[] History => history.ToArray();

    public AllocationJournal(string file, DailyCell[] baseline, DateTime now)
    {
        if (!Path.IsPathFullyQualified(file) || Path.GetExtension(file) != ".json")
            throw new InvalidOperationException("Use an absolute private JSON journal path.");
        path = file;
        lease = File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (!File.Exists(path))
            {
                history = [new(0, now, 0, default, "Initial snapshot", null, baseline.ToArray())];
                Persist(history);
            }
            else
            {
                history = JsonSerializer.Deserialize<AllocationRevision[]>(File.ReadAllBytes(path)) ?? [];
                if (history.Length == 0 || history.Where((r,i) => r.Version != i || r.Rows == null ||
                    i > 0 && r.AtUtc <= history[i-1].AtUtc).Any() || !history[0].Rows.SequenceEqual(baseline))
                    throw new InvalidDataException("Allocation history or baseline mismatch.");
            }
        }
        catch { lease.Dispose(); throw; }
    }

    private void Persist(AllocationRevision[] value)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream,value);
                stream.Flush(true);
            }
            File.Move(temp,path,true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public AllocationRevision? At(DateTime utc) => history.LastOrDefault(r => r.AtUtc <= utc);

    // A restore copies only the selected production day. All other dates stay unchanged.
    public AllocationRevision? Publish(int expected, DateTime utc, int actor, DateOnly day,
        string reason, int? restore, DailyCell[] rows)
    {
        lock (gate)
        {
            var old = Current;
            if (old.Version != expected || utc <= old.AtUtc || actor <= 0 || day == default ||
                string.IsNullOrWhiteSpace(reason) || rows.Length == 0 && restore == null || rows.Any(r=>r.Day!=day) ||
                rows.Distinct().Count()!=rows.Length || restore is int v && (v<0 || v>=old.Version ||
                    !history[v].Rows.Where(r=>r.Day==day).SequenceEqual(rows))) return null;
            if (restore is int index && index!=0 && history[index].Day!=day) return null;
            var next = new AllocationRevision(old.Version+1,utc,actor,day,reason.Trim(),restore,
                old.Rows.Where(r=>r.Day!=day).Concat(rows).ToArray());
            AllocationRevision[] written = [..history,next];
            Persist(written);
            history = written;
            return next;
        }
    }
    public void Dispose() => lease.Dispose();
}
