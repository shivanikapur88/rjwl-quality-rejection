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
        // Astra fifth recheck: File.Exists answers false for a file it cannot SEE (e.g. a folder without access), which would
        // turn an unreadable store into an empty one. The file is opened directly: only "not found" means "no saved state";
        // access and I/O errors propagate (the store then blocks sending and never overwrites the file).
        lock (_gate)
        {
            try { return File.ReadAllText(path); }
            catch (FileNotFoundException) { return null; }
        }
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
            SyncDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        }
    }

    // Astra fourth recheck: on Linux/Android a rename is only durable once the DIRECTORY is flushed too (fsync(2)); otherwise
    // power loss can bring back the old file although the new content was flushed. A failure is reported like any other.
    private static void SyncDirectory(string dir)
    {
        if (OperatingSystem.IsWindows()) return;   // NTFS renames are journaled; the app does not run on Windows
        var fd = Native.open(dir, 0 /* O_RDONLY */);
        if (fd < 0) throw new IOException($"Could not open {dir} to flush it (errno {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}).");
        try
        {
            if (Native.fsync(fd) != 0) throw new IOException($"Could not flush {dir} (errno {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}).");
        }
        finally { Native.close(fd); }
    }

    private static class Native
    {
        [System.Runtime.InteropServices.DllImport("libc", SetLastError = true)] public static extern int open([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string path, int flags);
        [System.Runtime.InteropServices.DllImport("libc", SetLastError = true)] public static extern int fsync(int fd);
        [System.Runtime.InteropServices.DllImport("libc", SetLastError = true)] public static extern int close(int fd);
    }
}
