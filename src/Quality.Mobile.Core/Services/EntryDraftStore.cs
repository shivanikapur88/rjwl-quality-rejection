// New (not in the supplied app): keeps an unsaved rejection entry when the session expires while it is being saved,
// so the inspector can sign in again and resume it with the SAME submission id (no duplicate if the first attempt
// was in fact saved). In memory only: closing the app discards it (documented in docs/USER_GUIDE.md).
using Quality.Core.Dtos;

namespace Quality.Mobile.Core.Services;

public sealed record EntryDraft(int UserId, ShopDto Shop, StageDto Stage, MachineDto Machine, int? PhenomenonId,
    string QuantityText, string Remarks, Guid SubmissionId, string Server = "");

public sealed class EntryDraftStore
{
    private EntryDraft? _draft;
    /// <summary>Astra third recheck: the draft is bound to the server it was made on; it is only resumed there.</summary>
    public void Save(EntryDraft draft) => _draft = string.IsNullOrEmpty(draft.Server) ? draft with { Server = CurrentServer() } : draft;
    public void Clear() => _draft = null;

    /// <summary>Returns and removes the draft if it belongs to <paramref name="userId"/>; a draft of another user is discarded.</summary>
    public EntryDraft? Take(int userId)
    {
        var d = _draft;
        if (d is null || d.Server != CurrentServer()) return null;   // another server's draft is kept for it
        _draft = null;
        return d.UserId == userId ? d : null;
    }

    /// <summary>Review fix: returns the draft of <paramref name="userId"/> WITHOUT removing it (a draft of another user is
    /// discarded). The entry form removes it with <see cref="Remove"/> once it has put it back on screen, so a failed
    /// phenomena load (or leaving the form) does not lose it.</summary>
    public EntryDraft? Peek(int userId)
    {
        if (_draft is null || _draft.Server != CurrentServer()) return null;   // kept for its own server, never resumed here
        if (_draft.UserId != userId) _draft = null;
        return _draft;
    }

    /// <summary>Removes <paramref name="draft"/> if it is still the one kept (a newer draft is left alone).</summary>
    public void Remove(EntryDraft draft)
    {
        if (Equals(_draft, draft)) _draft = null;
    }

    // Unknown-outcome saves (timeout, lost answer). History: kept in memory with a 30-minute limit (fifth/sixth reviews);
    // then persisted and settled by asking the server (Astra review). Astra recheck:
    //  * keyed by their OWN submission id (one slot per machine let a late answer of save A replace a newer save B);
    //  * namespaced by server (deployment URL): a pending save is only ever shown, sent or settled on the server it was made for;
    //  * an unresolved save is never purged by age; it stays until the server settles it or the inspector discards it;
    //  * abandoned ("Start a new rejection") ids are remembered, so a late "unknown" cannot revive them;
    //  * the pending record must be stored durably BEFORE the request is sent (SetPending returns false otherwise).
    /// <summary>How many answered/abandoned ids are remembered (newest kept); they only guard against late answers.</summary>
    public const int MaxRemembered = 2000;
    /// <summary>Kept for older callers: there is no time limit any more (see the comment above).</summary>
    public static TimeSpan PendingLifetime => TimeSpan.MaxValue;

    /// <summary>The clock (tests replace it).</summary>
    public Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;
    /// <summary>The current server (normalized base URL). Pending saves of other servers are kept but never used here.</summary>
    public Func<string> CurrentServer { get; set; } = () => "";

    private readonly IPendingSaveStorage? _storage;
    private readonly Dictionary<Guid, PendingSubmission> _pending = new();
    private readonly Dictionary<Guid, DateTimeOffset> _answered = new();    // the server answered (saved or refused)
    private readonly Dictionary<Guid, DateTimeOffset> _abandoned = new();   // the inspector started a new rejection instead

    public EntryDraftStore() : this(null) { }

    public EntryDraftStore(IPendingSaveStorage? storage, Quality.Mobile.Core.Infrastructure.IAppSettings? settings = null)
    {
        _storage = storage;
        if (settings is not null) CurrentServer = () => NormalizeServer(settings.BaseUrl);
        try
        {
            if (_storage?.Load() is { Length: > 0 } json && System.Text.Json.JsonSerializer.Deserialize<Persisted>(json) is { } p)
            {
                // Saved by an older version without a server (Astra second recheck): its origin is UNKNOWN (the inspector may have
                // changed servers while signed out). Kept as "origin unknown": the form asks the server, then the inspector,
                // and only an explicitly confirmed origin is stored (ClaimOrigin) before it can be sent.
                foreach (var x in p.Pending ?? new()) _pending[x.SubmissionId] = p.Version >= FormatVersion ? x : x with { Server = OriginFromOldFormat(x.Server) };
                foreach (var a in p.Answered ?? new()) _answered[a.Id] = a.At;
                foreach (var a in p.Abandoned ?? new()) _abandoned[a.Id] = a.At;
            }
        }
        catch (Exception) { /* unreadable saved state: start empty (never block the app) */ }
    }

    /// <summary>Server of a pending save written by an older version (no server recorded): to be confirmed.</summary>
    public const string UnknownOrigin = "?";

    /// <summary>One comparison rule with Settings (Astra second recheck): scheme and host are case-insensitive, the PATH is not
    /// (https://h/Line and https://h/line are different deployments); only a trailing slash is ignored.</summary>
    /// <summary>Server of a record from an older format: none recorded, or a path whose case was lost (Astra third recheck),
    /// gives "unknown origin" (confirmed by the server or the inspector before use). A host-only server is unambiguous.</summary>
    private static string OriginFromOldFormat(string? server) =>
        string.IsNullOrEmpty(server) || !Uri.TryCreate(server, UriKind.Absolute, out var u) || u.AbsolutePath.Trim('/').Length > 0 ? UnknownOrigin : server;

    public static string NormalizeServer(string? url)
    {
        var t = (url ?? "").Trim();
        return Uri.TryCreate(t, UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority).ToLowerInvariant() + u.AbsolutePath.TrimEnd('/') : t.TrimEnd('/');
    }

    private sealed record RememberedId(Guid Id, DateTimeOffset At);
    /// <summary>Format of the saved state. 3 = server with path case kept (Astra third recheck). Older formats: 918600a had no
    /// server; c97df79 stored it with the PATH LOWERCASED (so /Line and /line looked the same).</summary>
    private const int FormatVersion = 3;
    private sealed record Persisted(List<PendingSubmission>? Pending, List<RememberedId>? Answered, List<RememberedId>? Abandoned, int Version = 0);

    private static void Cap(Dictionary<Guid, DateTimeOffset> d)
    {
        if (d.Count <= MaxRemembered) return;
        foreach (var k in d.OrderBy(kv => kv.Value).Take(d.Count - MaxRemembered).Select(kv => kv.Key).ToList()) d.Remove(k);
    }

    /// <summary>Writes the state to the device. False if it could not be stored (then nothing may be sent).</summary>
    private bool Persist()
    {
        if (_storage is null) return true;
        try
        {
            Cap(_answered); Cap(_abandoned);
            _storage.Save(System.Text.Json.JsonSerializer.Serialize(new Persisted(_pending.Values.ToList(),
                _answered.Select(kv => new RememberedId(kv.Key, kv.Value)).ToList(),
                _abandoned.Select(kv => new RememberedId(kv.Key, kv.Value)).ToList(), FormatVersion)));
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// Records a save that may reach the server. Returns false if it could not be stored durably; the caller must then NOT
    /// send it (after a restart the id would be lost and a retry could duplicate the entry). An id the server has already
    /// answered, or that the inspector abandoned, is not brought back (late "unknown" answers). Returns true then.
    /// </summary>
    /// <param name="sending">true: the request is about to be SENT (always recorded; it clears an "answered" mark of the same id,
    /// because a new delivery of it may now happen; Astra second recheck). false: a late "unknown" after the request, which must
    /// not bring back an id the server answered or the inspector abandoned.</param>
    public bool SetPending(PendingSubmission pending, bool sending = true)
    {
        if (sending) { _answered.Remove(pending.SubmissionId); _abandoned.Remove(pending.SubmissionId); }
        else if (WasAnswered(pending.SubmissionId) || _abandoned.ContainsKey(pending.SubmissionId)) return true;
        var server = string.IsNullOrEmpty(pending.Server) ? CurrentServer() : pending.Server;
        var existing = _pending.GetValueOrDefault(pending.SubmissionId);
        // MaybeDelivered is sticky: once any attempt of this id may have reached the server, nothing un-marks it.
        _pending[pending.SubmissionId] = pending with { Server = server, SentAt = existing?.SentAt ?? Now(),
            MaybeDelivered = pending.MaybeDelivered || (existing?.MaybeDelivered ?? false) };
        if (!Persist())
        {
            if (existing is null) _pending.Remove(pending.SubmissionId); else _pending[pending.SubmissionId] = existing;
            return false;
        }
        if (sending) _inFlight[pending.SubmissionId] = _inFlight.GetValueOrDefault(pending.SubmissionId) + 1;
        return true;
    }

    // Astra third recheck: attempts of one id can overlap (a reopened form retries while the first request is still open).
    // A failed attempt may only let the id go when NO other attempt is still open and none may have been delivered.
    private readonly Dictionary<Guid, int> _inFlight = new();

    /// <summary>One attempt of <paramref name="sent"/> ended. Answered by the entry endpoint: settled. Unknown: kept, marked
    /// "may have been delivered" (persisted). Certainly not delivered: let go only if no other attempt is open and no
    /// attempt may have been delivered.</summary>
    public void EndAttempt(PendingSubmission sent, AttemptOutcome outcome)
    {
        var id = sent.SubmissionId;
        if (_inFlight.TryGetValue(id, out var n)) { if (n <= 1) _inFlight.Remove(id); else _inFlight[id] = n - 1; }
        switch (outcome)
        {
            case AttemptOutcome.Answered:
                SettlePending(id);
                break;
            case AttemptOutcome.Unknown:
                SetPending(sent with { MaybeDelivered = true }, sending: false);
                break;
            default:
                if (!_inFlight.ContainsKey(id) && _pending.TryGetValue(id, out var p) && !p.MaybeDelivered) Release(id);
                break;
        }
    }

    /// <summary>The server answered <paramref name="submissionId"/> (saved or refused): no longer pending; remembered as answered.</summary>
    public void SettlePending(Guid submissionId)
    {
        _pending.Remove(submissionId);
        _answered[submissionId] = Now();
        Persist();
    }

    /// <summary>The request certainly did not reach the entry endpoint (certificate, 401/403/429 on this attempt with no earlier
    /// unknown attempt): forgotten as pending WITHOUT an "answered" mark, so a later send of the same id is recorded again.</summary>
    private void Release(Guid submissionId)
    {
        if (_pending.Remove(submissionId)) Persist();
    }

    /// <summary>The inspector confirmed that an origin-unknown save belongs to <paramref name="server"/>. False if it could not be
    /// stored (then it must not be sent).</summary>
    public bool ClaimOrigin(Guid submissionId, string server)
    {
        if (!_pending.TryGetValue(submissionId, out var p) || p.Server != UnknownOrigin) return true;
        _pending[submissionId] = p with { Server = server };
        if (Persist()) return true;
        _pending[submissionId] = p;
        return false;
    }

    /// <summary>The inspector chose to start a new rejection: the earlier unknown save is let go and cannot come back.</summary>
    public void Abandon(Guid submissionId)
    {
        _pending.Remove(submissionId);
        _abandoned[submissionId] = Now();
        Persist();
    }

    /// <summary>The server answered this id (and it is still remembered).</summary>
    public bool WasAnswered(Guid submissionId) => _answered.ContainsKey(submissionId);

    /// <summary>This id is an unsettled save (on any server).</summary>
    public bool IsPending(Guid submissionId) => _pending.ContainsKey(submissionId);

    /// <summary>Only for a full reset (tests). A server change no longer clears pending saves: they stay with their server.</summary>
    public void ClearPending() { _pending.Clear(); _answered.Clear(); _abandoned.Clear(); Persist(); }

    /// <summary>The newest unsettled save of this user, shop, stage and machine ON THE CURRENT SERVER; null if none.</summary>
    public PendingSubmission? PendingEntry(int userId, int shopId, int stageId, int machineId)
    {
        var server = CurrentServer();
        // This server's own saves first; an origin-unknown one (older version) is offered for confirmation only when there is none.
        var mine = _pending.Values.Where(p => p.UserId == userId && p.ShopId == shopId && p.StageId == stageId && p.MachineId == machineId).ToList();
        return mine.Where(p => p.Server == server).OrderByDescending(p => p.SentAt).FirstOrDefault()
            ?? mine.Where(p => p.Server == UnknownOrigin).OrderByDescending(p => p.SentAt).FirstOrDefault();
    }

    public Guid? PendingFor(int userId, int shopId, int stageId, int machineId) =>
        PendingEntry(userId, shopId, stageId, machineId)?.SubmissionId;

    /// <summary>All unsettled saves (all servers), for diagnostics and tests.</summary>
    public IReadOnlyList<PendingSubmission> AllPending => _pending.Values.ToList();
}

public enum AttemptOutcome { Answered, Unknown, NotDelivered }

/// <summary>Device storage for the unknown-outcome saves (the app uses Preferences). Text in, text out.</summary>
public interface IPendingSaveStorage
{
    string? Load();
    void Save(string json);
}

/// <summary>A save that may have reached the server: its identity, the details sent and when.</summary>
public sealed record PendingSubmission(int UserId, int ShopId, int StageId, int MachineId, Guid SubmissionId,
    int? PhenomenonId = null, string QuantityText = "1", string Remarks = "", DateTimeOffset SentAt = default, string Server = "",
    bool MaybeDelivered = false);
