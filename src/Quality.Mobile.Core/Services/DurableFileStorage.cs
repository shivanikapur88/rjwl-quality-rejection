namespace Quality.Mobile.Core.Services;

/// <summary>
/// Astra third recheck: a text file written durably. A temporary copy is flushed to the storage device (fsync) and then
/// atomically moved over the old file, so a crash leaves the old or the new content, never part of one. Any failure throws,
/// so a caller that must not proceed without a stored copy (the entry form's pending save) is told.
/// </summary>
public class DurableFileStorage(string path) : IPendingSaveStorage
{
    private readonly object _gate = new();

    public virtual string? Load()
    {
        lock (_gate) return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public virtual void Save(string json)
    {
        lock (_gate)
        {
            var tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(json);
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmp, path, overwrite: true);
        }
    }
}
