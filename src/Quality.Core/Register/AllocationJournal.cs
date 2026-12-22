using System.Text.Json;

namespace Quality.Core.Register;

// Version zero is the original list. Each later revision replaces exactly one day.
public sealed record AllocationRevision(int Version, DateTime AtUtc, int Actor, DateOnly Day,
    string Reason, int? Restore, DailyCell[] Rows);

public sealed class AllocationJournal : IDisposable
{
    private readonly string path;
    private readonly FileStream lease;
    private readonly object gate = new();
    private volatile AllocationRevision[] history;
    private sealed record Head(int Format, int Version);
    public AllocationRevision Current => history[^1];
    public AllocationRevision[] History => history.ToArray();

    public string? RetiredCellWarning(IEnumerable<string> active)
    {
        var allowed=active.ToHashSet(StringComparer.Ordinal);
        var cells=new SortedSet<string>(StringComparer.Ordinal);
        int affected=0;
        foreach(var revision in history)
        {
            var found=false;
            foreach(var row in revision.Rows)
                if(!allowed.Contains(row.Cell)) { cells.Add(row.Cell); found=true; }
            if(found) affected++;
        }
        return affected==0 ? null :
            $"Check {affected} allocation revision(s) for retired or unknown cells {string.Join(", ",cells)}. Current booking rules still apply.";
    }

    private string Part(int index) => Path.Combine(path+".days",index.ToString("D10",
        System.Globalization.CultureInfo.InvariantCulture)+".json");

    public AllocationJournal(string file, DailyCell[] baseline, DateTime now)
    {
        if (!Path.IsPathFullyQualified(file) || Path.GetExtension(file) != ".json")
            throw new InvalidOperationException("Use an absolute private JSON journal path.");
        path = file;
        lease = File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var saved = File.Exists(path) ? File.ReadAllBytes(path) : null;
            if (saved == null && (Directory.Exists(path+".days") || File.Exists(path+".r115")))
                throw new InvalidDataException("Missing allocation head. Preserve all files. For an interrupted first start, verify revision zero against the original input. Otherwise restore the complete backup.");
            using var document = saved == null ? null : JsonDocument.Parse(saved);
            if (document?.RootElement.ValueKind == JsonValueKind.Object)
            {
                var head = document.RootElement.Deserialize<Head>();
                if (head is not { Format: 2, Version: >=0 }) throw new InvalidDataException("Invalid allocation head.");
                CheckParts(head.Version);
                history = Enumerable.Range(0,checked(head.Version+1)).Select(i =>
                {
                    try
                    {
                        var revision=JsonSerializer.Deserialize<AllocationRevision>(File.ReadAllBytes(Part(i)));
                        if (revision?.Rows == null || revision.Rows.Any(row=>row==null))
                            throw new InvalidDataException($"Invalid allocation revision {i}. Restore the complete verified snapshot.");
                        return revision;
                    }
                    catch (JsonException ex)
                    {
                        throw new InvalidDataException($"Unreadable allocation revision {i}. Restore the complete verified snapshot.",ex);
                    }
                }).ToArray();
            }
            else
            {
                // Upgrade the old cumulative format only after verifying unchanged days.
                history = saved == null ? [new(0, now, 0, default, "Initial snapshot", null, baseline.ToArray())]
                    : JsonSerializer.Deserialize<AllocationRevision[]>(saved) ?? [];
                if (history.Any(x=>x?.Rows==null || x.Rows.Any(row=>row==null)))
                    throw new InvalidDataException("Invalid allocation snapshot. Preserve the original and restore a verified backup.");
                for (int i=history.Length-1; i>0; --i)
                {
                    var r = history[i];
                    if (!r.Rows.Where(x=>x.Day!=r.Day).SequenceEqual(history[i-1].Rows.Where(x=>x.Day!=r.Day)))
                        throw new InvalidDataException("Allocation changed outside the recorded date.");
                    history[i] = r with { Rows=r.Rows.Where(x=>x.Day==r.Day).ToArray() };
                }
            }
            if (history.Length==0 || !history[0].Rows.SequenceEqual(baseline))
                throw new InvalidDataException("Allocation baseline mismatch.");
            for (int i=0;i<history.Length;i++)
            {
                var r=history[i];
                if (r.Version!=i || r.Rows==null || (i>0 && (r.AtUtc<=history[i-1].AtUtc || r.Actor<=0 ||
                    r.Day==default || string.IsNullOrWhiteSpace(r.Reason) || r.Rows.Any(x=>x.Day!=r.Day) ||
                    !ValidRestore(r.Restore,r.Day,i-1,r.Rows))))
                    throw new InvalidDataException($"Invalid allocation revision {i}. Check its day, time, actor, reason and restore reference.");
            }
            if (document?.RootElement.ValueKind != JsonValueKind.Object)
            {
                if (saved != null)
                {
                    var backup=path+".r115";
                    if (!File.Exists(backup)) File.Copy(path,backup);
                    if (!File.ReadAllBytes(backup).SequenceEqual(saved))
                        throw new InvalidDataException("Allocation migration backup differs. Preserve both files before retrying.");
                }
                Directory.CreateDirectory(path+".days");
                // A previous conversion may have flushed some parts before replacing the head.
                // Trust only the exact bytes derived from the verified cumulative journal.
                foreach (var existing in Directory.EnumerateFiles(path+".days","*.json"))
                {
                    if (!int.TryParse(Path.GetFileNameWithoutExtension(existing),out var i) ||
                        i < 0 || i >= history.Length || existing != Part(i) ||
                        !File.ReadAllBytes(existing).SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(history[i])))
                        throw new InvalidDataException($"Allocation migration conflict at {Path.GetFileName(existing)}. Preserve the journal, .r115 and .days for reconciliation.");
                }
                foreach (var r in history)
                    if (!File.Exists(Part(r.Version))) Persist(Part(r.Version),r);
                Persist(path,new Head(2,Current.Version));
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            lease.Dispose();
            throw new InvalidDataException("Cannot read or migrate the allocation journal. Verify access and restore the matching head and .days snapshot.",ex);
        }
        catch { lease.Dispose(); throw; }
    }

    private void CheckParts(int version)
    {
        var dir=path+".days";
        if (!Directory.Exists(dir))
            throw new InvalidDataException("Missing allocation .days directory. Restore the matching head and .days snapshot.");
        var seen=new HashSet<int>();
        foreach (var file in Directory.EnumerateFiles(dir,"*.json"))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(file),out var i) || i<0 || file!=Part(i) || !seen.Add(i))
                throw new InvalidDataException("Unexpected allocation revision file. Reconcile the head and .days backup together.");
            if (i>version)
                throw new InvalidDataException($"Allocation revision {i} exceeds head {version}. Reconcile the head and .days backup together.");
        }
        for(int i=0;i<=version;i++)
            if (!seen.Contains(i)) throw new InvalidDataException($"Missing allocation revision {i}. Restore the matching head and .days snapshot.");
    }

    private static void Persist<T>(string file,T value)
    {
        var temp = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream,value);
                stream.Flush(true);
            }
            File.Move(temp,file,value is not AllocationRevision);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static DailyCell[] ForDay(AllocationRevision[] versions, DateOnly day) =>
        versions.LastOrDefault(x=>x.Day==day)?.Rows ?? versions[0].Rows.Where(x=>x.Day==day).ToArray();

    public AllocationRevision? At(DateTime utc) => history.LastOrDefault(r => r.AtUtc <= utc);

    public DailyCell[] RowsAt(DateTime utc)
    {
        var versions=history;
        if (utc<versions[0].AtUtc) return [];
        var latest=new Dictionary<DateOnly,DailyCell[]>();
        foreach (var r in versions.Skip(1))
        {
            if (r.AtUtc>utc) break;
            latest[r.Day]=r.Rows;
        }
        return [..versions[0].Rows.Where(x=>!latest.ContainsKey(x.Day)), ..latest.Values.SelectMany(x=>x)];
    }

    private bool ValidRestore(int? restore,DateOnly day,int current,DailyCell[] rows) =>
        restore is not int v || v>=0 && v<current && (v==0 || history[v].Day==day) &&
        history[v].Rows.Where(x=>x.Day==day).SequenceEqual(rows);

    public AllocationRevision? Publish(int expected, DateTime utc, int actor, DateOnly day,
        string reason, int? restore, DailyCell[] rows)
    {
        lock (gate)
        {
            var old = Current;
            if (old.Version != expected || utc <= old.AtUtc || actor <= 0 || day == default ||
                string.IsNullOrWhiteSpace(reason) || rows.Length==0 || rows.Any(r=>r.Day!=day) ||
                rows.Distinct().Count()!=rows.Length || !ValidRestore(restore,day,expected,rows)) return null;
            var next = new AllocationRevision(old.Version+1,utc,actor,day,reason.Trim(),restore,rows.ToArray());
            AllocationRevision[] written = [..history,next];
            try
            {
                if (JsonSerializer.Deserialize<Head>(File.ReadAllBytes(path)) != new Head(2,old.Version))
                    throw new InvalidDataException("Allocation head changed. Verify the complete snapshot before publishing.");
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("Unreadable allocation head. Restore the matching snapshot.",ex);
            }
            CheckParts(old.Version);
            Persist(Part(next.Version),next);
            Persist(path,new Head(2,next.Version));
            history = written;
            return next;
        }
    }
    public void Dispose() => lease.Dispose();
}
