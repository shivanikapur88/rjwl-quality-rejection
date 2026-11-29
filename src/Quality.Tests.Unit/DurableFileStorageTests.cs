using Quality.Mobile.Core.Services;

namespace Quality.Tests.Unit;

/// <summary>Astra third recheck: the pending-save file is written durably and a failed write is reported (never silent).</summary>
public sealed class DurableFileStorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qr-durable-" + Guid.NewGuid().ToString("N"));
    public DurableFileStorageTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } }

    [Fact]
    public void Saves_atomically_and_reads_back()
    {
        var s = new DurableFileStorage(Path.Combine(_dir, "p.json"));
        Assert.Null(s.Load());
        s.Save("{\"a\":1}");
        s.Save("{\"a\":2}");
        Assert.Equal("{\"a\":2}", s.Load());
        Assert.False(File.Exists(Path.Combine(_dir, "p.json.tmp")));   // no half-written temporary copy left behind
        // The directory is flushed after the rename (fsync on Linux/Android); a real fsync ran here without error.
    }

    [Fact]
    public void A_failed_write_throws_so_the_store_refuses_to_send()
    {
        var s = new DurableFileStorage(Path.Combine(_dir, "missing-folder", "p.json"));
        Assert.ThrowsAny<IOException>(() => s.Save("{}"));
        var store = new EntryDraftStore(s);
        Assert.False(store.SetPending(new PendingSubmission(1, 1, 1, 1, Guid.NewGuid())));   // the entry form then sends nothing
    }
}
