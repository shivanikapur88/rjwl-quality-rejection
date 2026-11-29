// New (not in the supplied app): keeps an unsaved rejection entry when the session expires while it is being saved,
// so the inspector can sign in again and resume it with the SAME submission id (no duplicate if the first attempt
// was in fact saved). In memory only: closing the app discards it (documented in docs/USER_GUIDE.md).
using Quality.Core.Dtos;

namespace Quality.Mobile.Core.Services;

/// <param name="Interrupted">Fable review: kept because a Save was interrupted (the form was left, or the sign-in or server
/// changed while it was being checked), not because the session expired.</param>
public sealed record EntryDraft(int UserId, ShopDto Shop, StageDto Stage, MachineDto Machine, int? PhenomenonId,
    string QuantityText, string Remarks, Guid SubmissionId, string Server = "", bool Interrupted = false);

public sealed class EntryDraftStore
{
    // Astra third + fourth recheck: drafts are bound to the server their request was SENT to and resumed only there.
    // Astra eighth recheck: kept per server, inspector and machine (newest last). Looking up one inspector's draft never removes
    // another inspector's: a shared handset may hold interrupted entries of several inspectors.
    private readonly List<EntryDraft> _drafts = new();

    private static bool SameSlot(EntryDraft a, EntryDraft b) => a.Server == b.Server && a.UserId == b.UserId
        && a.Shop.Id == b.Shop.Id && a.Stage.Id == b.Stage.Id && a.Machine.Id == b.Machine.Id;

    public void Save(EntryDraft draft)
    {
        var d = string.IsNullOrEmpty(draft.Server) ? draft with { Server = CurrentServer() } : draft;
        _drafts.RemoveAll(x => SameSlot(x, d));   // one per inspector and machine on a server: the newest
        _drafts.Add(d);
    }

    /// <summary>Fable review: clears <paramref name="userId"/>'s drafts on the CURRENT server only (an inspector's sign-out never
    /// discards another inspector's kept entry on a shared handset).</summary>
    public void Clear(int userId) { var server = CurrentServer(); _drafts.RemoveAll(x => x.Server == server && x.UserId == userId); }

    /// <summary>Fable review: a kept copy is obsolete once its id is sent again or settled.</summary>
    private void RemoveDraftsFor(Guid submissionId) => _drafts.RemoveAll(x => x.SubmissionId == submissionId);

    private EntryDraft? Newest(int userId, Func<EntryDraft, bool>? where = null)
    {
        var server = CurrentServer();
        return _drafts.LastOrDefault(x => x.Server == server && x.UserId == userId && (where is null || where(x)));
    }

    /// <summary>Returns and removes <paramref name="userId"/>'s newest draft on the current server; other inspectors' drafts stay.</summary>
    public EntryDraft? Take(int userId)
    {
        var d = Newest(userId);
        if (d is not null) _drafts.Remove(d);
        return d;
    }

    /// <summary>Review fix: <paramref name="userId"/>'s newest draft on the current server, WITHOUT removing it. The entry form
    /// removes it with <see cref="Remove"/> once it has put it back on screen. Never removes another inspector's draft.</summary>
    public EntryDraft? Peek(int userId) => Newest(userId);

    /// <summary><paramref name="userId"/>'s draft for this shop, stage and machine on the current server, if any.</summary>
    public EntryDraft? Peek(int userId, int shopId, int stageId, int machineId) =>
        Newest(userId, x => x.Shop.Id == shopId && x.Stage.Id == stageId && x.Machine.Id == machineId);

    /// <summary>Removes <paramref name="draft"/> if it is still the one kept (a newer draft is left alone).</summary>
    public void Remove(EntryDraft draft) => _drafts.Remove(draft);

    /// <summary>All kept drafts (all servers and inspectors), for diagnostics and tests.</summary>
    public IReadOnlyList<EntryDraft> AllDrafts => _drafts.ToList();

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
        TryLoad();
    }

    // Astra fourth recheck: a file that exists but cannot be read (or parsed) is NOT an empty store: nothing is sent and the
    // file is never overwritten until it has been read (retried on every attempt to send).
    private bool _loaded;
    /// <summary>The saved unanswered saves could not be read yet (sending is blocked until they can).</summary>
    public bool LoadFailed => !_loaded;

    /// <summary>Tries to read the saved state now (if not yet read). False while it cannot be read.</summary>
    public bool TryRead() => TryLoad();

    private bool TryLoad()
    {
        if (_loaded) return true;
        if (_storage is null) return _loaded = true;
        try
        {
            var json = _storage.Load();
            if (json is { Length: > 0 })
            {
                var p = System.Text.Json.JsonSerializer.Deserialize<Persisted>(json) ?? throw new InvalidDataException("empty state");
                foreach (var x in p.Pending ?? new())
                {
                    // Older formats (918600a: no server; c97df79: path lowercased, host possibly assigned during migration):
                    // the origin is UNKNOWN (Astra fourth recheck: even a host-only address). Every save loaded after a
                    // restart MAY have been delivered: its attempt's outcome is not known any more.
                    var server = p.Version >= FormatVersion ? x.Server : UnknownOrigin;
                    if (!_pending.ContainsKey(x.SubmissionId)) _pending[x.SubmissionId] = x with { Server = server, MaybeDelivered = true };
                }
                foreach (var a in p.Answered ?? new()) _answered.TryAdd(a.Id, a.At);
                foreach (var a in p.Abandoned ?? new()) _abandoned.TryAdd(a.Id, a.At);
                _receipts.AddRange(p.Receipts ?? new()); _decisions.AddRange(p.Decisions ?? new()); _notices.AddRange(p.Notices ?? new());
            }
            return _loaded = true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>Server of a pending save written by an older version (no server recorded): to be confirmed.</summary>
    public const string UnknownOrigin = "?";

    /// <summary>One comparison rule with Settings (Astra second recheck): scheme and host are case-insensitive, the PATH is not
    /// (https://h/Line and https://h/line are different deployments); only a trailing slash is ignored.</summary>

    public static string NormalizeServer(string? url)
    {
        var t = (url ?? "").Trim();
        return Uri.TryCreate(t, UriKind.Absolute, out var u) ? u.GetLeftPart(UriPartial.Authority).ToLowerInvariant() + u.AbsolutePath.TrimEnd('/') : t.TrimEnd('/');
    }

    private sealed record RememberedId(Guid Id, DateTimeOffset At);
    /// <summary>Format of the saved state. 3 = server with path case kept (Astra third recheck). Older formats: 918600a had no
    /// server; c97df79 stored it with the PATH LOWERCASED (so /Line and /line looked the same).</summary>
    // 4 = (Astra fifth recheck) the server was VERIFIED: written at send time by this version, or confirmed by the inspector.
    // A format-3 file may carry a host assigned by an older migration (918600a -> c97df79 -> fc01691), so it is not trusted.
    private const int FormatVersion = 4;
    private sealed record Persisted(List<PendingSubmission>? Pending, List<RememberedId>? Answered, List<RememberedId>? Abandoned, int Version = 0,
        List<ReceiptRecord>? Receipts = null, List<DifferentDecision>? Decisions = null, List<OwnerNotice>? Notices = null);

    private static void Cap(Dictionary<Guid, DateTimeOffset> d)
    {
        if (d.Count <= MaxRemembered) return;
        foreach (var k in d.OrderBy(kv => kv.Value).Take(d.Count - MaxRemembered).Select(kv => kv.Key).ToList()) d.Remove(k);
    }

    /// <summary>Writes the state to the device. False if it could not be stored (then nothing may be sent).</summary>
    private bool Persist()
    {
        if (_storage is null) return true;
        if (!_loaded) return false;   // never overwrite a file that could not be read
        try
        {
            Cap(_answered); Cap(_abandoned); Trim();
            _storage.Save(System.Text.Json.JsonSerializer.Serialize(new Persisted(_pending.Values.ToList(),
                _answered.Select(kv => new RememberedId(kv.Key, kv.Value)).ToList(),
                _abandoned.Select(kv => new RememberedId(kv.Key, kv.Value)).ToList(), FormatVersion, _receipts, _decisions, _notices)));
            return true;
        }
        catch (Exception) { return false; }   // the state in memory is kept; the next change writes everything again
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
        if (sending && !TryLoad()) return false;   // saved state unreadable: nothing may be sent
        if (sending) { _answered.Remove(pending.SubmissionId); _abandoned.Remove(pending.SubmissionId); }
        else if (WasAnswered(pending.SubmissionId) || _abandoned.ContainsKey(pending.SubmissionId)) return true;
        var server = string.IsNullOrEmpty(pending.Server) ? CurrentServer() : pending.Server;
        var existing = _pending.GetValueOrDefault(pending.SubmissionId);
        // MaybeDelivered is sticky: once any attempt of this id may have reached the server, nothing un-marks it.
        _pending[pending.SubmissionId] = pending with { Server = server, SentAt = existing?.SentAt ?? Now(),
            MaybeDelivered = pending.MaybeDelivered || (existing?.MaybeDelivered ?? false) };
        if (!Persist())
        {
            if (!sending) return false;   // Astra fourth recheck: an OUTCOME that could not be written stays in memory (stronger
                                          // protection) and is written with the next change; it is never rolled back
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
            case AttemptOutcome.Stored:
                SettlePending(id);
                break;
            case AttemptOutcome.Unknown:
                SetPending(sent with { MaybeDelivered = true }, sending: false);
                break;
            case AttemptOutcome.Refused:
                // The entry endpoint refused these details for good (validation, inactive phenomenon or machine): they can never be
                // stored as they are, so a first attempt is let go (the form shows why). An earlier attempt that may have been
                // delivered keeps the record (Astra fourth recheck).
                if (!_inFlight.ContainsKey(id) && _pending.TryGetValue(id, out var p) && !p.MaybeDelivered) Release(id);
                break;
            default:
                // Redesign (simulator): an attempt that certainly stored nothing (503, 429, 401, a retryable 409, certificate) does
                // NOT forget the record. The guarantee starts at Save: the confirmed rejection stays on the phone until the server
                // has it or its owner explicitly discards it.
                break;
        }
    }

    /// <summary>The server holds a DIFFERENT entry under <paramref name="sent"/>'s id (payload mismatch): the confirmed details are
    /// kept under <paramref name="newId"/> so they are not lost with the settled id. False if they could not be stored.</summary>
    public bool Rekey(PendingSubmission sent, Guid newId)
    {
        _pending[newId] = sent with { SubmissionId = newId, MaybeDelivered = false };
        if (Persist()) return true;
        _pending.Remove(newId);
        return false;
    }

    /// <summary>The server answered <paramref name="submissionId"/> (saved or refused): no longer pending; remembered as answered.</summary>
    public void SettlePending(Guid submissionId)
    {
        if (_pending.TryGetValue(submissionId, out var settled)) _storedHash[submissionId] = Hash(settled);
        _pending.Remove(submissionId);
        RemoveDraftsFor(submissionId);
        _answered[submissionId] = Now();
        Persist();   // a failed write keeps the old file (the id stays pending there: safe, it is settled by lookup later)
    }

    /// <summary>The request certainly did not reach the entry endpoint (certificate, 401/403/429 on this attempt with no earlier
    /// unknown attempt): forgotten as pending WITHOUT an "answered" mark, so a later send of the same id is recorded again.</summary>
    private void Release(Guid submissionId)
    {
        if (_pending.TryGetValue(submissionId, out var p) && !p.MaybeDelivered)
        {
            _pending.Remove(submissionId);
            if (!Persist()) _pending[submissionId] = p;   // could not be written: keep protecting it
        }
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
    public bool IsPending(Guid submissionId) { TryLoad(); return _pending.ContainsKey(submissionId); }

    /// <summary>Only for a full reset (tests). A server change no longer clears pending saves: they stay with their server.</summary>
    public void ClearPending() { _pending.Clear(); _answered.Clear(); _abandoned.Clear(); Persist(); }

    /// <summary>The newest unsettled save of this user, shop, stage and machine ON THE CURRENT SERVER; null if none.</summary>
    public PendingSubmission? PendingEntry(int userId, int shopId, int stageId, int machineId)
    {
        TryLoad();   // retried: a file that could not be read at start may be readable now
        return Find(userId, shopId, stageId, machineId, null);
    }

    // This server's own saves first; an origin-unknown one (older version) is offered for confirmation only when there is none,
    // and not on a server the inspector already said it does not belong to (Astra sixth recheck).
    private PendingSubmission? Find(int userId, int shopId, int stageId, int machineId, Func<Guid, bool>? skip)
    {
        var server = CurrentServer();
        var mine = _pending.Values.Where(p => p.UserId == userId && p.ShopId == shopId && p.StageId == stageId && p.MachineId == machineId
            && (skip is null || !skip(p.SubmissionId))).ToList();
        return mine.Where(p => p.Server == server).OrderByDescending(p => p.SentAt).FirstOrDefault()
            ?? mine.Where(p => p.Server == UnknownOrigin && !(p.DeclinedServers?.Contains(server) ?? false)).OrderByDescending(p => p.SentAt).FirstOrDefault();
    }

    /// <summary>
    /// Astra sixth recheck: ONE step that checks for another unsettled save of the same machine and records the outgoing save.
    /// A read failure stops this press of Save (nothing is sent); nothing can load between the check and the record.
    /// </summary>
    /// <param name="distinct">Pending ids the inspector said are a different rejection from the one on the form.</param>
    public BeginSendResult BeginSend(PendingSubmission sent, IReadOnlySet<Guid> distinct, out PendingSubmission? other) =>
        BeginSend(sent, out other, out _, distinct);

    /// <summary>Redesign: as above, and a receipt of the same details found by an earlier lookup (the rejection the server
    /// already has) is returned as <paramref name="receipt"/> unless the inspector said this entry is a different rejection.
    /// "Different" decisions are durable and bound to this entry's id AND details (<see cref="AddDecision"/>).</summary>
    public BeginSendResult BeginSend(PendingSubmission sent, out PendingSubmission? other, out ReceiptRecord? receipt, IReadOnlySet<Guid>? distinct = null)
    {
        other = null; receipt = null;
        if (!TryLoad()) return BeginSendResult.Blocked;
        var hash = Hash(sent);
        bool Decided(Guid id) => (distinct?.Contains(id) ?? false) || IsDecided(sent.SubmissionId, hash, "p:" + id);
        // Fable review: the outgoing id itself is an unsettled save bound to ANOTHER server (or to an unconfirmed origin): it is
        // never overwritten or re-bound by this send. It is returned as the other save; the form moves to a fresh id.
        // Redesign: the form's own unsettled save with DIFFERENT details means the inspector typed another rejection over it; the
        // earlier one is never overwritten (it may not be on the server): it is returned as the other save and the form moves on.
        if (_pending.TryGetValue(sent.SubmissionId, out var own) && (own.Server != (string.IsNullOrEmpty(sent.Server) ? CurrentServer() : sent.Server)
            || Hash(own with { Server = "" }) != Hash(sent with { Server = "" })))
        {
            other = own;
            return BeginSendResult.OtherPending;
        }
        // Simulator: the id is already STORED with other details (another form that had shown the save kept its id). It is never
        // reused for these details (the server would refuse them, and a later lookup would count them as stored): fresh id.
        if (!_pending.ContainsKey(sent.SubmissionId) && StoredHash(sent.SubmissionId) is { } was && was != hash)
        {
            other = sent;
            return BeginSendResult.OtherPending;
        }
        other = Find(sent.UserId, sent.ShopId, sent.StageId, sent.MachineId, id => id == sent.SubmissionId || Decided(id));
        if (other is not null) return BeginSendResult.OtherPending;
        receipt = FindReceipt(sent, hash);
        if (receipt is not null) return BeginSendResult.OtherReceipt;
        if (!SetPending(sent)) return BeginSendResult.Blocked;
        RemoveDraftsFor(sent.SubmissionId);   // a kept copy of this entry is now superseded by the recorded save
        return BeginSendResult.Recorded;
    }

    /// <summary>The inspector said the origin-unknown save <paramref name="submissionId"/> was NOT made on <paramref name="server"/>:
    /// it is kept (for its own server) and no longer offered here. Kept in memory even if it cannot be written (it only stops
    /// asking; the save itself is untouched). False if it could not be written.</summary>
    public bool DeclineOrigin(Guid submissionId, string server)
    {
        if (!_pending.TryGetValue(submissionId, out var p) || p.Server != UnknownOrigin) return true;
        if (p.DeclinedServers?.Contains(server) ?? false) return true;
        _pending[submissionId] = p with { DeclinedServers = [.. p.DeclinedServers ?? [], server] };
        return Persist();
    }

    /// <summary>Fable review: how many unsettled saves (and kept entries) <paramref name="userId"/> has on the current server, for
    /// the Home screen: a save that never reached the server is otherwise only offered on its own machine.</summary>
    public (int Saves, int Kept) UnsettledFor(int userId)
    {
        TryLoad();
        var server = CurrentServer();
        var saves = _pending.Values.Count(p => p.UserId == userId && (p.Server == server
            || (p.Server == UnknownOrigin && !(p.DeclinedServers?.Contains(server) ?? false))));
        var kept = _drafts.Count(d => d.Server == server && d.UserId == userId);
        return (saves, kept);
    }

    /// <summary>Redesign §3.6: saves of ANY inspector on the current server that it has not confirmed yet; null when the saved
    /// state cannot be read (then nobody can tell, and the server must not be changed without an administrator).</summary>
    public int? UnresolvedOnCurrentServer()
    {
        if (!TryLoad()) return null;
        var server = CurrentServer();
        return _pending.Values.Count(p => p.Server == server);
    }

    public Guid? PendingFor(int userId, int shopId, int stageId, int machineId) =>
        PendingEntry(userId, shopId, stageId, machineId)?.SubmissionId;

    // ---------- Redesign (Track 1): records that outlive the form that made them ----------
    private readonly List<ReceiptRecord> _receipts = new();
    private readonly List<DifferentDecision> _decisions = new();
    private readonly List<OwnerNotice> _notices = new();
    /// <summary>How long a receipt found by lookup protects other copies of the same details.</summary>
    public static readonly TimeSpan ReceiptWindow = TimeSpan.FromHours(24);

    /// <summary>The details that identify "the same rejection" for the copy check (owner, place and what was typed).</summary>
    public static string Hash(PendingSubmission p) =>
        string.Join("|", p.UserId, p.ShopId, p.StageId, p.MachineId, p.PhenomenonId, (p.QuantityText ?? "").Trim(), (p.Remarks ?? "").Trim().ToLowerInvariant());

    private void Trim()
    {
        var now = Now();
        _receipts.RemoveAll(x => now - x.At > ReceiptWindow);
        if (_decisions.Count > MaxRemembered) _decisions.RemoveRange(0, _decisions.Count - MaxRemembered);
        if (_notices.Count > 200) _notices.RemoveRange(0, _notices.Count - 200);
    }

    /// <summary>The save <paramref name="saved"/> is on the server as entry <paramref name="entryId"/>, learnt after its answer was
    /// lost. Any other copy of the same details is asked about before it is sent.</summary>
    public void RecordReceipt(PendingSubmission saved, long entryId, string phenomenonName, int quantity)
    {
        var dep = string.IsNullOrEmpty(saved.Server) || saved.Server == UnknownOrigin ? CurrentServer() : saved.Server;
        _receipts.RemoveAll(x => x.SubmissionId == saved.SubmissionId);
        _receipts.Add(new ReceiptRecord(dep, saved.UserId, saved.ShopId, saved.StageId, saved.MachineId, Hash(saved), saved.SubmissionId, entryId, phenomenonName, quantity, Now()));
        Persist();   // in memory either way; the copy check works for this session even if the write fails
    }

    private ReceiptRecord? FindReceipt(PendingSubmission probe, string hash)
    {
        var dep = string.IsNullOrEmpty(probe.Server) ? CurrentServer() : probe.Server; var now = Now();
        return _receipts.LastOrDefault(x => x.Deployment == dep && x.PayloadHash == hash && x.SubmissionId != probe.SubmissionId && now - x.At <= ReceiptWindow
            && !IsDecided(probe.SubmissionId, hash, "r:" + x.EntryId));
    }

    /// <summary>The inspector said the entry <paramref name="formId"/> with exactly these details is a different rejection.</summary>
    public void AddDecision(Guid formId, PendingSubmission details, string otherKey)
    {
        _decisions.Add(new DifferentDecision(formId, Hash(details with { SubmissionId = formId }), otherKey, Now()));
        Persist();
    }

    public bool IsDecided(Guid formId, string hash, string otherKey) => _decisions.Any(d => d.FormId == formId && d.PayloadHash == hash && d.OtherKey == otherKey);

    /// <summary>This id had an attempt that may have reached the server (its answer was lost at some point).</summary>
    private readonly HashSet<Guid> _contested = new();
    /// <summary>The details each id settled in this run was stored with (receipts keep them across a restart).</summary>
    private readonly Dictionary<Guid, string> _storedHash = new();
    private string? StoredHash(Guid id) => _storedHash.TryGetValue(id, out var h) ? h
        : _receipts.FirstOrDefault(r => r.SubmissionId == id)?.PayloadHash;
    /// <summary>Simulator: another form (or visit) has seen this save while it was unsettled. Its receipt is then remembered even
    /// when the answer was certain, so a copy typed from it on that other form is asked about instead of being sent again.
    /// In memory only: after a restart a reopened form settles the save by lookup, which records the receipt anyway.</summary>
    public void Contest(Guid submissionId) => _contested.Add(submissionId);
    public bool WasContested(Guid submissionId) => _contested.Contains(submissionId);

    public bool WasUncertain(Guid submissionId) => _pending.TryGetValue(submissionId, out var p) && p.MaybeDelivered;

    /// <summary>Keeps <paramref name="text"/> for <paramref name="ownerUserId"/> only (shown on their Home, never to another inspector).</summary>
    public void AddNotice(int ownerUserId, string text, string? deployment = null)
    {
        _notices.Add(new OwnerNotice(deployment ?? CurrentServer(), ownerUserId, text, Now()));
        Persist();
    }

    /// <summary>Returns and removes <paramref name="ownerUserId"/>'s notices on the current server.</summary>
    public IReadOnlyList<OwnerNotice> TakeNotices(int ownerUserId)
    {
        var dep = CurrentServer(); var mine = _notices.Where(n => n.OwnerUserId == ownerUserId && n.Deployment == dep).ToList();
        if (mine.Count > 0) { _notices.RemoveAll(mine.Contains); Persist(); }
        return mine;
    }

    /// <summary>Receipts found by lookup that still protect other copies, for diagnostics and tests.</summary>
    public IReadOnlyList<ReceiptRecord> AllReceipts => _receipts.ToList();

    /// <summary>All unsettled saves (all servers), for diagnostics and tests.</summary>
    public IReadOnlyList<PendingSubmission> AllPending => _pending.Values.ToList();
}

/// <summary>Stored: the server has the entry (saved or replayed, or "payload mismatch": an entry with this id exists).
/// Unknown: the attempt may have reached the server. NotStored: this attempt certainly did not store it (not delivered, or
/// refused by the entry endpoint, retryable or not); another attempt of the same id still may have (Astra fourth recheck).</summary>
public enum AttemptOutcome { Stored, Unknown, NotStored, Refused }

/// <summary>Recorded: may be sent. Blocked: the saved state could not be read or written; nothing may be sent. OtherPending:
/// another unsettled save of this machine must be settled with the inspector first (nothing was recorded). OtherReceipt: the
/// server already has a rejection with exactly these details, found by a lookup after a lost answer (asked about first).</summary>
public enum BeginSendResult { Recorded, Blocked, OtherPending, OtherReceipt }

/// <summary>Redesign: a rejection the server has, learnt by a lookup after a lost answer. Kept for a day so that any other copy
/// of it on this phone (another form, a kept draft, a refused entry edited back) is asked about instead of sent.</summary>
public sealed record ReceiptRecord(string Deployment, int OwnerUserId, int ShopId, int StageId, int MachineId, string PayloadHash, Guid SubmissionId,
    long EntryId, string PhenomenonName, int Quantity, DateTimeOffset At);

/// <summary>Redesign: the inspector said the entry <paramref name="FormId"/> with these details is a DIFFERENT rejection from
/// <paramref name="OtherKey"/> ("p:" pending id, "r:" receipt entry id). Durable; a change of details needs a new decision.</summary>
public sealed record DifferentDecision(Guid FormId, string PayloadHash, string OtherKey, DateTimeOffset At);

/// <summary>Redesign: an outcome to show only to the inspector who made the save (e.g. a receipt that arrived after a hand-over).</summary>
public sealed record OwnerNotice(string Deployment, int OwnerUserId, string Text, DateTimeOffset At);

/// <summary>Device storage for the unknown-outcome saves (the app uses Preferences). Text in, text out.</summary>
public interface IPendingSaveStorage
{
    string? Load();
    void Save(string json);
}

/// <summary>A save that may have reached the server: its identity, the details sent and when.</summary>
public sealed record PendingSubmission(int UserId, int ShopId, int StageId, int MachineId, Guid SubmissionId,
    int? PhenomenonId = null, string QuantityText = "1", string Remarks = "", DateTimeOffset SentAt = default, string Server = "",
    bool MaybeDelivered = false, string[]? DeclinedServers = null);
