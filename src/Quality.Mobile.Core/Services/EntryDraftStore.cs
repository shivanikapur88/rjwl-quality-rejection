// New (not in the supplied app): keeps an unsaved rejection entry when the session expires while it is being saved,
// so the inspector can sign in again and resume it with the SAME submission id (no duplicate if the first attempt
// was in fact saved). In memory only: closing the app discards it (documented in docs/USER_GUIDE.md).
using Quality.Core.Dtos;

namespace Quality.Mobile.Core.Services;

public sealed record EntryDraft(int UserId, ShopDto Shop, StageDto Stage, MachineDto Machine, int? PhenomenonId,
    string QuantityText, string Remarks, Guid SubmissionId);

public sealed class EntryDraftStore
{
    private EntryDraft? _draft;
    public void Save(EntryDraft draft) => _draft = draft;
    public void Clear() => _draft = null;

    /// <summary>Returns and removes the draft if it belongs to <paramref name="userId"/>; a draft of another user is discarded.</summary>
    public EntryDraft? Take(int userId)
    {
        var d = _draft; _draft = null;
        return d is not null && d.UserId == userId ? d : null;
    }

    /// <summary>Review fix: returns the draft of <paramref name="userId"/> WITHOUT removing it (a draft of another user is
    /// discarded). The entry form removes it with <see cref="Remove"/> once it has put it back on screen, so a failed
    /// phenomena load (or leaving the form) does not lose it.</summary>
    public EntryDraft? Peek(int userId)
    {
        if (_draft is not null && _draft.UserId != userId) _draft = null;
        return _draft;
    }

    /// <summary>Removes <paramref name="draft"/> if it is still the one kept (a newer draft is left alone).</summary>
    public void Remove(EntryDraft draft)
    {
        if (Equals(_draft, draft)) _draft = null;
    }

    // Unknown-outcome saves (timeout, lost answer). History: kept in memory with a 30-minute limit (fifth/sixth reviews).
    // Astra review: a retry after 31 minutes or after an app restart then got a NEW id and could store the rejection twice.
    // Now: kept per user/shop/stage/machine until SETTLED (the server's answer, or the server confirming whether the id was
    // recorded, see EntryFormViewModel), persisted on the device (survives a restart), purged only after Retention (7 days).
    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);
    /// <summary>Kept for older callers: the pending memory no longer expires after 30 minutes (see <see cref="Retention"/>).</summary>
    public static TimeSpan PendingLifetime => Retention;

    /// <summary>The clock (tests replace it).</summary>
    public Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;

    private readonly IPendingSaveStorage? _storage;
    private readonly Dictionary<(int User, int Shop, int Stage, int Machine), PendingSubmission> _pending = new();
    // Ids the server has answered (saved or refused): a form that adopted such an id keeps it, so a repeat is replayed by the
    // server instead of being stored under a new id; a late "unknown" cannot bring it back as pending (sixth Sonnet review).
    private readonly Dictionary<Guid, DateTimeOffset> _answered = new();

    public EntryDraftStore() : this(null) { }

    public EntryDraftStore(IPendingSaveStorage? storage)
    {
        _storage = storage;
        try
        {
            if (_storage?.Load() is { Length: > 0 } json && System.Text.Json.JsonSerializer.Deserialize<Persisted>(json) is { } p)
            {
                foreach (var x in p.Pending ?? new()) _pending[(x.UserId, x.ShopId, x.StageId, x.MachineId)] = x;
                foreach (var a in p.Answered ?? new()) _answered[a.Id] = a.At;
                Purge();
            }
        }
        catch (Exception) { /* unreadable saved state: start empty (never block the app) */ }
    }

    private sealed record AnsweredId(Guid Id, DateTimeOffset At);
    private sealed record Persisted(List<PendingSubmission>? Pending, List<AnsweredId>? Answered);

    private void Purge()
    {
        foreach (var k in _pending.Where(kv => Now() - kv.Value.SentAt > Retention).Select(kv => kv.Key).ToList()) _pending.Remove(k);
        foreach (var k in _answered.Where(kv => Now() - kv.Value > Retention).Select(kv => kv.Key).ToList()) _answered.Remove(k);
    }

    private void Persist()
    {
        if (_storage is null) return;
        try
        {
            _storage.Save(System.Text.Json.JsonSerializer.Serialize(new Persisted(_pending.Values.ToList(),
                _answered.Select(kv => new AnsweredId(kv.Key, kv.Value)).ToList())));
        }
        catch (Exception) { /* storage full or unavailable: the in-memory copy still protects this app session */ }
    }

    public void SetPending(PendingSubmission pending)
    {
        if (WasAnswered(pending.SubmissionId)) return;   // a late "unknown" must not bring back an id the server has answered
        _pending[(pending.UserId, pending.ShopId, pending.StageId, pending.MachineId)] = pending with { SentAt = Now() };
        Persist();
    }

    /// <summary>The server answered <paramref name="submissionId"/> (saved or refused): no longer pending; remembered as answered.</summary>
    public void SettlePending(Guid submissionId)
    {
        foreach (var k in _pending.Where(kv => kv.Value.SubmissionId == submissionId).Select(kv => kv.Key).ToList()) _pending.Remove(k);
        Purge();
        _answered[submissionId] = Now();
        Persist();
    }

    /// <summary>The inspector chose to start a new rejection on this machine: the earlier unknown save is let go (not marked answered).</summary>
    public void Abandon(Guid submissionId)
    {
        foreach (var k in _pending.Where(kv => kv.Value.SubmissionId == submissionId).Select(kv => kv.Key).ToList()) _pending.Remove(k);
        Persist();
    }

    /// <summary>The server answered this id within <see cref="Retention"/>.</summary>
    public bool WasAnswered(Guid submissionId) =>
        _answered.TryGetValue(submissionId, out var at) && Now() - at <= Retention;

    public void ClearPending() { _pending.Clear(); _answered.Clear(); Persist(); }

    /// <summary>The pending (unsettled) save of this user, shop, stage and machine, with its details; null if none.</summary>
    public PendingSubmission? PendingEntry(int userId, int shopId, int stageId, int machineId)
    {
        var key = (userId, shopId, stageId, machineId);
        if (!_pending.TryGetValue(key, out var p)) return null;
        if (Now() - p.SentAt > Retention) { _pending.Remove(key); Persist(); return null; }
        return p;
    }

    public Guid? PendingFor(int userId, int shopId, int stageId, int machineId) =>
        PendingEntry(userId, shopId, stageId, machineId)?.SubmissionId;
}

/// <summary>Device storage for the unknown-outcome saves (the app uses Preferences). Text in, text out.</summary>
public interface IPendingSaveStorage
{
    string? Load();
    void Save(string json);
}

/// <summary>A save that may have reached the server: its identity, the details sent and when.</summary>
public sealed record PendingSubmission(int UserId, int ShopId, int StageId, int MachineId, Guid SubmissionId,
    int? PhenomenonId = null, string QuantityText = "1", string Remarks = "", DateTimeOffset SentAt = default);
