// New (not in the supplied app): keeps an unsaved rejection entry when the session expires while it is being saved,
// so the inspector can sign in again and resume it with the SAME submission id (no duplicate if the first attempt
// was in fact saved). In memory only: closing the app discards it (documented in docs/USER_GUIDE.md).
using Quality.Core.Dtos;

namespace Quality.Mobile.Core.Services;

/// <param name="Interrupted">Fable review: kept because a Save was interrupted (the form was left, or the sign-in or server
/// changed while it was being checked), not because the session expired.</param>
/// <param name="Pressed">Astra eleventh recheck: kept because Save entry WAS pressed (a confirmed rejection, part of the guarantee),
/// not a convenience copy of typing. Sign-out keeps it, and it blocks a server change like an unanswered save.</param>
public sealed record EntryDraft(int UserId, ShopDto Shop, StageDto Stage, MachineDto Machine, int? PhenomenonId,
    string QuantityText, string Remarks, Guid SubmissionId, string Server = "", bool Interrupted = false, bool Pressed = false);

public sealed class EntryDraftStore
{
    // Astra third + fourth recheck: drafts are bound to the server their request was SENT to and resumed only there.
    // Astra eighth recheck: kept per server, inspector and machine (newest last). Looking up one inspector's draft never removes
    // another inspector's: a shared handset may hold interrupted entries of several inspectors.
    private readonly List<EntryDraft> _drafts = new();

    // Astra tenth recheck (simulator): one kept copy per inspector, machine, server AND save id. A copy of another entry on the same
    // machine is never overwritten by a later one; the newest is offered first, the older ones after it.
    private static bool SameSlot(EntryDraft a, EntryDraft b) => a.Server == b.Server && a.UserId == b.UserId
        && a.Shop.Id == b.Shop.Id && a.Stage.Id == b.Stage.Id && a.Machine.Id == b.Machine.Id && a.SubmissionId == b.SubmissionId;

    /// <summary>Astra tenth recheck: kept entries are written to the phone (they survive a restart). False if they could not be.</summary>
    public bool Save(EntryDraft draft)
    {
        var d = string.IsNullOrEmpty(draft.Server) ? draft with { Server = CurrentServer() } : draft;
        if (d.PhenomenonId is null && string.IsNullOrWhiteSpace(d.Remarks) && PostedQuantity(d.QuantityText) == "1") return true;   // nothing typed
        // A kept copy under the same id with OTHER details is a different entry (typed over a restored copy): both are kept.
        if (_drafts.Any(x => SameSlot(x, d) && DraftHash(x) != DraftHash(d))) d = d with { SubmissionId = Guid.NewGuid() };
        // The same entry kept again (e.g. a restored copy saved on hand-over) keeps its Save-pressed mark.
        if (_drafts.FirstOrDefault(x => SameSlot(x, d)) is { } same) d = d with { Pressed = d.Pressed || same.Pressed, Interrupted = d.Interrupted || same.Interrupted };
        _drafts.RemoveAll(x => SameSlot(x, d));   // one per inspector and machine on a server: the newest
        _drafts.Add(d);
        return Persist();
    }

    /// <summary>Fable review: clears <paramref name="userId"/>'s drafts on the CURRENT server only (an inspector's sign-out never
    /// discards another inspector's kept entry on a shared handset).
    /// Astra eleventh recheck: a Save-pressed entry is NOT a convenience copy: sign-out keeps it for its owner.</summary>
    public void Clear(int userId) { var server = CurrentServer(); if (_drafts.RemoveAll(x => x.Server == server && x.UserId == userId && !x.Pressed) > 0) Persist(); }

    /// <summary>A kept copy exists under <paramref name="submissionId"/>.</summary>
    public bool HasKept(Guid submissionId) => _drafts.Any(d => d.SubmissionId == submissionId);

    /// <summary>Astra eleventh recheck: the Save-pressed copy of these details moves with the form to its new id (an explicit link,
    /// never inferred from equal details: two identical rejections are two entries).</summary>
    public void MoveKeptCopy(Guid from, Guid to, string payloadHash)
    {
        var moved = false;
        for (var i = 0; i < _drafts.Count; i++)
            if (_drafts[i].SubmissionId == from && DraftHash(_drafts[i]) == payloadHash) { _drafts[i] = _drafts[i] with { SubmissionId = to }; moved = true; }
        if (moved) Persist();
    }

    /// <summary>Fable review: a kept copy is obsolete once its id is sent again or settled.</summary>
    private void RemoveDraftsFor(Guid submissionId, string? hash = null) =>
        _drafts.RemoveAll(x => x.SubmissionId == submissionId && (hash is null || DraftHash(x) == hash));
    private static string DraftHash(EntryDraft d) => Hash(new PendingSubmission(d.UserId, d.Shop.Id, d.Stage.Id, d.Machine.Id, d.SubmissionId, d.PhenomenonId, d.QuantityText, d.Remarks));

    /// <summary>Astra tenth recheck: a kept copy under <paramref name="p"/>'s id holds OTHER details: <paramref name="p"/> must not
    /// be sent under that id (the copy would be lost or refused); the form takes a fresh id.</summary>
    /// <summary>The server stored <paramref name="d"/>'s id with OTHER details (it was typed over a copy whose save was stored): it is
    /// a different entry and is restored under a fresh id instead of being discarded as obsolete.</summary>
    /// Astra eleventh recheck: an answered id whose stored details are NOT known (a payload-mismatch settlement, an older file) is
    /// treated the same way: the copy is kept as its own entry, never discarded on a guess.
    public bool StoredWithOtherDetails(EntryDraft d) => StoredHash(d.SubmissionId) is not { } h || (h.StartsWith('!') ? h[1..] != DraftHash(d) : h != DraftHash(d));

    public bool KeptWithOtherDetails(PendingSubmission p) => _drafts.Any(d => d.SubmissionId == p.SubmissionId && DraftHash(d) != Hash(p));

    private EntryDraft? Newest(int userId, Func<EntryDraft, bool>? where = null)
    {
        var server = CurrentServer();
        return _drafts.LastOrDefault(x => x.Server == server && x.UserId == userId && (where is null || where(x)));
    }

    /// <summary>Returns and removes <paramref name="userId"/>'s newest draft on the current server; other inspectors' drafts stay.</summary>
    public EntryDraft? Take(int userId)
    {
        var d = Newest(userId);
        if (d is not null) { _drafts.Remove(d); Persist(); }
        return d;
    }

    /// <summary>Review fix: <paramref name="userId"/>'s newest draft on the current server, WITHOUT removing it. The entry form
    /// removes it with <see cref="Remove"/> once it has put it back on screen. Never removes another inspector's draft.</summary>
    public EntryDraft? Peek(int userId) => Newest(userId);

    /// <summary><paramref name="userId"/>'s draft for this shop, stage and machine on the current server, if any.</summary>
    public EntryDraft? Peek(int userId, int shopId, int stageId, int machineId) =>
        Newest(userId, x => x.Shop.Id == shopId && x.Stage.Id == stageId && x.Machine.Id == machineId);

    /// <summary>Removes <paramref name="draft"/> if it is still the one kept (a newer draft is left alone).</summary>
    public void Remove(EntryDraft draft) { if (_drafts.Remove(draft)) Persist(); }

    /// <summary>The kept copy under <paramref name="submissionId"/> was explicitly discarded (Clear, "discard form", "use the earlier
    /// save"). Astra eleventh recheck: by its EXACT id only; another entry with equal details is another rejection.</summary>
    public void DropKeptCopy(Guid submissionId, string? payloadHash = null)
    { if (_drafts.RemoveAll(d => d.SubmissionId == submissionId && (payloadHash is null || DraftHash(d) == payloadHash)) > 0) Persist(); }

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
                foreach (var a in p.Answered ?? new()) { _answered.TryAdd(a.Id, a.At); if (a.Hash is { } h) _storedHash.TryAdd(a.Id, h); }
                foreach (var a in p.Abandoned ?? new()) _abandoned.TryAdd(a.Id, a.At);
                _receipts.AddRange(p.Receipts ?? new()); _decisions.AddRange(p.Decisions ?? new()); _notices.AddRange(p.Notices ?? new());
                _watched.AddRange(p.Watched ?? new());
                // Astra twelfth recheck: a file written before the Pressed flag existed (PR #5) cannot say which kept entries had Save
                // pressed (an absent flag reads as false). All of them are treated as pressed until their owner resolves them: they
                // survive sign-out and count for the server-change rule.
                _drafts.AddRange((p.Drafts ?? new()).Select(d => p.DraftFormat >= DraftFormat ? d : d with { Pressed = true }));
                TrimByAge();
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

    private sealed record RememberedId(Guid Id, DateTimeOffset At, string? Hash = null);
    /// <summary>Format of the saved state. 3 = server with path case kept (Astra third recheck). Older formats: 918600a had no
    /// server; c97df79 stored it with the PATH LOWERCASED (so /Line and /line looked the same).</summary>
    // 4 = (Astra fifth recheck) the server was VERIFIED: written at send time by this version, or confirmed by the inspector.
    // A format-3 file may carry a host assigned by an older migration (918600a -> c97df79 -> fc01691), so it is not trusted.
    private const int FormatVersion = 4;
    private sealed record Persisted(List<PendingSubmission>? Pending, List<RememberedId>? Answered, List<RememberedId>? Abandoned, int Version = 0,
        List<ReceiptRecord>? Receipts = null, List<DifferentDecision>? Decisions = null, List<OwnerNotice>? Notices = null, List<EntryDraft>? Drafts = null,
        int DraftFormat = 0, List<WatchedSave>? Watched = null);
    /// <summary>2 = kept entries carry an explicit Pressed flag (Astra eleventh recheck). Older files: every kept entry is pressed.</summary>
    private const int DraftFormat = 2;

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
                _answered.Select(kv => new RememberedId(kv.Key, kv.Value, _storedHash.GetValueOrDefault(kv.Key))).ToList(),
                _abandoned.Select(kv => new RememberedId(kv.Key, kv.Value)).ToList(), FormatVersion, _receipts, _decisions, _notices, _drafts, DraftFormat, _watched)));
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
        var id = pending.SubmissionId;
        DateTimeOffset? wasAnswered = null, wasAbandoned = null; List<WatchedSave> watches = new();
        if (sending)
        {
            if (_answered.Remove(id, out var a)) wasAnswered = a;
            if (_abandoned.Remove(id, out var b)) wasAbandoned = b;
            watches = _watched.Where(w => w.Save.SubmissionId == id).ToList();
            _watched.RemoveAll(w => w.Save.SubmissionId == id);
        }
        else if (WasAnswered(id) || _abandoned.ContainsKey(id)) return true;
        var server = string.IsNullOrEmpty(pending.Server) ? CurrentServer() : pending.Server;
        var existing = _pending.GetValueOrDefault(id);
        // MaybeDelivered is sticky: once any attempt of this id may have reached the server, nothing un-marks it.
        // Astra sixteenth recheck: sending a WATCHED (discarded, possibly delivered) save again carries that uncertainty into the
        // pending record in the same write, so a refusal of this attempt never lets the id go while the original may still commit.
        _pending[id] = pending with { Server = server, SentAt = existing?.SentAt ?? watches.FirstOrDefault()?.Save.SentAt ?? Now(),
            MaybeDelivered = pending.MaybeDelivered || (existing?.MaybeDelivered ?? false) || watches.Count > 0 };
        if (!Persist())
        {
            if (!sending) return false;   // Astra fourth recheck: an OUTCOME that could not be written stays in memory (stronger
                                          // protection) and is written with the next change; it is never rolled back
            // Astra sixteenth recheck: a failed write restores EVERYTHING this step removed (answered and abandoned marks, the watch),
            // so a later unrelated write cannot make their loss durable.
            if (existing is null) _pending.Remove(id); else _pending[id] = existing;
            if (wasAnswered is { } wa) _answered[id] = wa;
            if (wasAbandoned is { } wb) _abandoned[id] = wb;
            _watched.AddRange(watches);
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
    /// <param name="notice">Astra twelfth recheck: when no visit can show the outcome (the form was left, the sign-in changed or
    /// nobody is signed in), its owner's Home notice, built from whether the entry is still KEPT after this outcome; written in the
    /// same write as the outcome itself.</param>
    public void EndAttempt(PendingSubmission sent, AttemptOutcome outcome, Func<bool, OwnerNotice>? notice = null)
    {
        var id = sent.SubmissionId;
        if (_inFlight.TryGetValue(id, out var n)) { if (n <= 1) _inFlight.Remove(id); else _inFlight[id] = n - 1; }
        OwnerNotice? added = null; var predicted = false;
        if (notice is not null)
        {
            var releases = outcome == AttemptOutcome.Refused && !_inFlight.ContainsKey(id) && _pending.TryGetValue(id, out var r0) && !r0.MaybeDelivered;
            var kept = (outcome != AttemptOutcome.Stored && _pending.ContainsKey(id) && !releases) || outcome == AttemptOutcome.Unknown || HasKept(id);
            added = notice(kept); predicted = kept;
            _notices.Add(added);   // in memory before the outcome's own write (a release persists it together)
        }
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
        if (notice is not null && added is not null)
        {
            // Astra thirteenth recheck: if the release could not be written, the record is still kept: the notice must say so (it is
            // corrected in memory before any later write can store it).
            var keptNow = _pending.ContainsKey(id) || HasKept(id);
            if (keptNow != predicted) { var i = _notices.IndexOf(added); if (i >= 0) _notices[i] = notice(keptNow); }
            Persist();
        }
    }

    /// <summary>The server holds a DIFFERENT entry under <paramref name="sent"/>'s id (payload mismatch): the confirmed details are
    /// kept under <paramref name="newId"/> so they are not lost with the settled id. False if they could not be stored.</summary>
    public bool Rekey(PendingSubmission sent, Guid newId) => SettleAndRekey(sent, newId);

    /// <summary>Astra tenth recheck: the server holds another entry under <paramref name="sent"/>'s id. In ONE write: that id is
    /// settled, and the details the inspector confirmed are kept under <paramref name="newId"/>. If the write fails, nothing changes
    /// (the old id stays pending with the details; Astra twelfth recheck) and false is returned. Nothing is ever settled on the
    /// phone without the confirmed details being kept somewhere.</summary>
    public bool SettleAndRekey(PendingSubmission sent, Guid newId)
    {
        var id = sent.SubmissionId;
        if (_inFlight.TryGetValue(id, out var n)) { if (n <= 1) _inFlight.Remove(id); else _inFlight[id] = n - 1; }
        var old = _pending.TryGetValue(id, out var o) ? o : null;
        _pending[newId] = sent with { SubmissionId = newId, MaybeDelivered = false, Server = old?.Server ?? sent.Server };
        _pending.Remove(id);
        _answered[id] = Now();
        // Astra eleventh recheck: the server's details under the old id are NOT these ("!" marks "stored with other details than");
        // the copy of these details moves to the new id in the same write, so nothing under the old id is restored as a duplicate.
        var hadHash = _storedHash.TryGetValue(id, out var oldHash);
        _storedHash[id] = "!" + Hash(sent);
        var moved = new List<(int I, EntryDraft D)>();
        for (var i = 0; i < _drafts.Count; i++)
            if (_drafts[i].SubmissionId == id && DraftHash(_drafts[i]) == Hash(sent)) { moved.Add((i, _drafts[i])); _drafts[i] = _drafts[i] with { SubmissionId = newId }; }
        if (Persist()) return true;
        // Astra twelfth recheck: a failed write rolls back EVERYTHING in memory (a later unrelated write must never store the old id
        // and the new id side by side: two pending records for one rejection). The old id stays pending with these details, so
        // the next Save or the opening lookup meets the mismatch again and repeats this step. Only when there was no pending record
        // to fall back to are the details kept under the new id.
        if (old is not null)
        {
            _pending[id] = old; _pending.Remove(newId);
            foreach (var (i, d) in moved) if (i < _drafts.Count && _drafts[i].SubmissionId == newId) _drafts[i] = d;
        }
        _answered.Remove(id);
        if (hadHash) _storedHash[id] = oldHash!; else _storedHash.Remove(id);
        return false;
    }

    /// <summary>Astra eleventh recheck: <paramref name="sent"/>'s id is STORED on the server as <paramref name="stored"/> (a POST
    /// receipt, or a lookup whose entry has the same details). In ONE write: no longer pending; answered with the stored details'
    /// fingerprint; its own kept copy (same id and details) removed; the receipt (if wanted) and the owner's notice (if any) kept.
    /// Repeating it for the same id (a second completion, a later lookup) changes nothing else.</summary>
    public bool SettleStored(PendingSubmission sent, EntryDto stored, bool receipt, string? deployment = null, OwnerNotice? notice = null)
    {
        var id = sent.SubmissionId; var h = HashOf(stored);
        if (_inFlight.TryGetValue(id, out var n)) { if (n <= 1) _inFlight.Remove(id); else _inFlight[id] = n - 1; }
        _pending.Remove(id); _watched.RemoveAll(w => w.Save.SubmissionId == id);
        _answered[id] = Now(); _storedHash[id] = h;
        RemoveDraftsFor(id, h);
        if (receipt) AddReceipt(sent, stored, deployment);
        if (notice is not null) _notices.Add(notice);
        return Persist();
    }

    /// <summary>The fingerprint of an entry as the SERVER holds it (compared like a replay: integer quantity, trimmed remarks).</summary>
    public static string HashOf(EntryDto e) => string.Join("|", e.InspectorId, e.ShopId, e.StageId, e.MachineId, e.PhenomenonId,
        e.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture), PostedRemarks(e.Remarks));

    /// <summary>The server answered <paramref name="submissionId"/> (saved or refused): no longer pending; remembered as answered.</summary>
    public void SettlePending(Guid submissionId)
    {
        string? settledHash = null;
        if (_pending.TryGetValue(submissionId, out var settled)) _storedHash[submissionId] = settledHash = Hash(settled);
        _pending.Remove(submissionId); _watched.RemoveAll(w => w.Save.SubmissionId == submissionId);
        RemoveDraftsFor(submissionId, settledHash);   // only the copy of what was stored (Astra tenth recheck)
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
        // Astra seventeenth recheck: a claim on a DISCARDED (watched) origin-unknown save is kept on the watch as well.
        if (!_pending.ContainsKey(submissionId) && _watched.FindIndex(w => w.Save.SubmissionId == submissionId) is var wi and >= 0)
        {
            var w = _watched[wi];
            if (w.Save.Server != UnknownOrigin) return true;
            _watched[wi] = w with { Save = w.Save with { Server = server } };
            if (Persist()) return true;
            _watched[wi] = w; return false;
        }
        if (!_pending.TryGetValue(submissionId, out var p) || p.Server != UnknownOrigin) return true;
        _pending[submissionId] = p with { Server = server };
        if (Persist()) return true;
        _pending[submissionId] = p;
        return false;
    }

    /// <summary>The owner discarded the unsettled save <paramref name="submissionId"/> (Home): it leaves the work queue and a late
    /// "unknown" cannot bring it back.
    /// Astra fifteenth recheck: a "not found" lookup is only the answer AT THAT MOMENT; a delayed request can still commit afterwards.
    /// The discarded save is therefore watched for <see cref="ReceiptWindow"/>: a later entry with exactly its details (same owner,
    /// machine and server) is asked about before it is sent, and "the same rejection" sends it under the DISCARDED id (the server
    /// then replays the row it may have stored instead of adding a second one).</summary>
    public void Abandon(Guid submissionId)
    {
        if (_pending.Remove(submissionId, out var p))
        {
            _watched.RemoveAll(w => w.Save.SubmissionId == submissionId);
            _watched.Add(new WatchedSave(p with { MaybeDelivered = true }, Now()));
        }
        _abandoned[submissionId] = Now();
        Persist();
    }

    // Astra fifteenth recheck: discarded saves whose delivery was uncertain (see Abandon). Not part of the work queue or of the
    // server-change rule; only consulted by BeginSend for an entry with the same details.
    private readonly List<WatchedSave> _watched = new();

    /// <summary>The discarded uncertain save watched under <paramref name="submissionId"/>, if any.</summary>
    public PendingSubmission? WatchedSave(Guid submissionId) => _watched.LastOrDefault(w => w.Save.SubmissionId == submissionId)?.Save;

    /// <summary>A discarded uncertain save under <paramref name="submissionId"/> is still watched.</summary>
    public bool IsWatched(Guid submissionId) => _watched.Any(w => w.Save.SubmissionId == submissionId);

    /// <summary>The watch on <paramref name="submissionId"/> ends (its id was sent again, settled, or the server holds other details
    /// under it, so these details were never stored).</summary>
    public void Unwatch(Guid submissionId) { if (_watched.RemoveAll(w => w.Save.SubmissionId == submissionId) > 0) Persist(); }

    /// <summary>For diagnostics and tests.</summary>
    public IReadOnlyList<WatchedSave> AllWatched => _watched.ToList();

    /// <summary>The server answered this id (and it is still remembered).</summary>
    public bool WasAnswered(Guid submissionId) => _answered.ContainsKey(submissionId);

    /// <summary>This id is an unsettled save (on any server).</summary>
    public bool IsPending(Guid submissionId) { TryLoad(); return _pending.ContainsKey(submissionId); }

    /// <summary>Only for a full reset (tests). A server change no longer clears pending saves: they stay with their server.</summary>
    public void ClearPending() { _pending.Clear(); _answered.Clear(); _abandoned.Clear(); _watched.Clear(); Persist(); }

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
        // Simulator seed 1188: a Save-pressed entry kept on this phone under ANOTHER id with exactly these details is a confirmed
        // rejection still to be sent. This entry may be a second wheel or the same one typed again: the inspector is asked (as for an
        // earlier save), never merged or doubled silently.
        var server = string.IsNullOrEmpty(sent.Server) ? CurrentServer() : sent.Server;
        if (_drafts.FirstOrDefault(d => d.Pressed && d.SubmissionId != sent.SubmissionId && d.UserId == sent.UserId && d.Machine.Id == sent.MachineId
                && d.Server == server && DraftHash(d) == hash && !Decided(d.SubmissionId)) is { } kept)
        {
            other = new PendingSubmission(kept.UserId, kept.Shop.Id, kept.Stage.Id, kept.Machine.Id, kept.SubmissionId, kept.PhenomenonId, kept.QuantityText, kept.Remarks, Server: kept.Server);
            return BeginSendResult.OtherPending;
        }
        // Astra fifteenth recheck: a save its owner discarded after a "not found" lookup may still have been stored by a delayed
        // request. An entry with exactly its details is asked about first (same rejection: sent under the discarded id).
        if (_watched.LastOrDefault(w => w.Save.SubmissionId != sent.SubmissionId && w.Save.UserId == sent.UserId && w.Save.MachineId == sent.MachineId
                && (w.Save.Server == server || (w.Save.Server == UnknownOrigin && !(w.Save.DeclinedServers?.Contains(server) ?? false)))   // Astra sixteenth recheck
                && Hash(w.Save with { Server = "" }) == hash && !Decided(w.Save.SubmissionId)) is { } watched)
        {
            other = watched.Save;
            return BeginSendResult.OtherPending;
        }
        receipt = FindReceipt(sent, hash);
        if (receipt is not null) return BeginSendResult.OtherReceipt;
        // The kept copy of THIS entry (its exact id; a copy kept under an earlier id was moved with the form, MoveKeptCopy) is
        // superseded by the recorded save: removed in the SAME write, and put back if that write fails. Astra eleventh recheck:
        // never by equal details (two identical rejections are two entries).
        var copies = _drafts.Where(d => d.SubmissionId == sent.SubmissionId && DraftHash(d) == hash).ToList();
        foreach (var c in copies) _drafts.Remove(c);
        if (!SetPending(sent)) { _drafts.AddRange(copies); return BeginSendResult.Blocked; }
        return BeginSendResult.Recorded;
    }

    /// <summary>The inspector said the origin-unknown save <paramref name="submissionId"/> was NOT made on <paramref name="server"/>:
    /// it is kept (for its own server) and no longer offered here. Kept in memory even if it cannot be written (it only stops
    /// asking; the save itself is untouched). False if it could not be written.</summary>
    public bool DeclineOrigin(Guid submissionId, string server)
    {
        // Astra seventeenth recheck: a DISCARDED (watched) origin-unknown save keeps the exclusion too, so a later matching entry on that
        // server is not asked about it again (also after a restart).
        if (!_pending.ContainsKey(submissionId) && _watched.FindIndex(w => w.Save.SubmissionId == submissionId) is var wi and >= 0)
        {
            var w = _watched[wi];
            if (w.Save.Server != UnknownOrigin || (w.Save.DeclinedServers?.Contains(server) ?? false)) return true;
            _watched[wi] = w with { Save = w.Save with { DeclinedServers = [.. w.Save.DeclinedServers ?? [], server] } };
            if (Persist()) return true;
            _watched[wi] = w; return false;
        }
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
        // Astra tenth recheck: an origin-unknown save (older app version) that has not been declined for this server may belong to it.
        // Astra eleventh recheck: a Save-pressed entry kept on the phone (not yet recorded for sending) counts too.
        return _pending.Values.Count(p => p.Server == server || (p.Server == UnknownOrigin && !(p.DeclinedServers?.Contains(server) ?? false)))
            + _drafts.Count(d => d.Pressed && d.Server == server && !_pending.ContainsKey(d.SubmissionId));
    }

    public Guid? PendingFor(int userId, int shopId, int stageId, int machineId) =>
        PendingEntry(userId, shopId, stageId, machineId)?.SubmissionId;

    // ---------- Redesign (Track 1): records that outlive the form that made them ----------
    private readonly List<ReceiptRecord> _receipts = new();
    private readonly List<DifferentDecision> _decisions = new();
    private readonly List<OwnerNotice> _notices = new();
    /// <summary>How long a receipt found by lookup protects other copies of the same details.</summary>
    public static readonly TimeSpan ReceiptWindow = TimeSpan.FromDays(14);

    /// <summary>The details that identify "the same rejection" for the copy check (owner, place and what was typed).</summary>
    public static string Hash(PendingSubmission p) =>
        string.Join("|", p.UserId, p.ShopId, p.StageId, p.MachineId, p.PhenomenonId, PostedQuantity(p.QuantityText), PostedRemarks(p.Remarks));

    /// <summary>Astra tenth recheck: the details are compared exactly as the SERVER compares a replay (RejectionEntryService.Replay):
    /// the integer posted ("03" is 3) and the trimmed remarks, case-sensitive, empty as none.</summary>
    public static string PostedQuantity(string? text) =>
        int.TryParse((text ?? "").Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var q) ? q.ToString(System.Globalization.CultureInfo.InvariantCulture) : (text ?? "").Trim();
    public static string PostedRemarks(string? remarks) => string.IsNullOrWhiteSpace(remarks) ? "" : remarks.Trim();

    private void Trim()
    {
        // Astra eleventh recheck: receipts are NOT aged out while the app runs (a form open since before the window may hold a copy
        // that only the receipt protects); age is applied when the app starts (TrimByAge), when no form can be open.
        // Astra twelfth recheck: nor by COUNT while the app runs (an open copy may rely on the oldest receipt); both limits are
        // applied at start-up (TrimByAge), and a receipt that a kept entry or unsettled save still needs is never dropped.
        if (_decisions.Count > MaxRemembered) _decisions.RemoveRange(0, _decisions.Count - MaxRemembered);
        if (_notices.Count > 200) _notices.RemoveRange(0, _notices.Count - 200);
    }

    private void TrimByAge()
    {
        var now = Now();
        // Astra tenth recheck: a receipt is kept while a copy could still use it: for the window, and beyond it while its owner
        // still has an unsettled save or a kept entry on that machine and server.
        // Astra thirteenth recheck: a receipt stays until it is acknowledged (its confirmation was seen and left, see
        // AcknowledgeReceipt) or it is older than the window. The count limit no longer drops a receipt inside the window (a restart
        // with only an unread Home notice must not expose a copy). Beyond the window a receipt is kept only for an EXACT copy still
        // on the phone (same owner, machine, server and details), not for any save on that machine.
        bool Needed(ReceiptRecord x) =>
            _pending.Values.Any(p => p.UserId == x.OwnerUserId && p.MachineId == x.MachineId && (p.Server == x.Deployment || p.Server == UnknownOrigin) && Matches(x, p))
            || _drafts.Any(d => d.UserId == x.OwnerUserId && d.Machine.Id == x.MachineId && d.Server == x.Deployment
                && Matches(x, new PendingSubmission(d.UserId, d.Shop.Id, d.Stage.Id, d.Machine.Id, d.SubmissionId, d.PhenomenonId, d.QuantityText, d.Remarks)));
        _receipts.RemoveAll(x => now - x.At > ReceiptWindow && !Needed(x));
        // Astra seventeenth recheck: watches are trimmed by AGE only. A count limit dropped the oldest watches inside the 14-day window,
        // so a matching re-entry could be posted unasked while its original might still commit.
        _watched.RemoveAll(w => now - w.At > ReceiptWindow);
    }

    /// <summary>The save <paramref name="saved"/> is on the server as entry <paramref name="entryId"/>, learnt after its answer was
    /// lost. Any other copy of the same details is asked about before it is sent.</summary>
    /// <param name="deployment">The server the lookup or request was SENT to (Astra tenth recheck: not the server current when the
    /// answer arrives); used when the save itself does not name its server (origin unknown).</param>
    public void RecordReceipt(PendingSubmission saved, long entryId, string phenomenonName, int quantity, string? deployment = null)
    {
        var dep = string.IsNullOrEmpty(saved.Server) || saved.Server == UnknownOrigin ? (deployment ?? CurrentServer()) : saved.Server;
        _receipts.RemoveAll(x => x.SubmissionId == saved.SubmissionId);
        _receipts.Add(new ReceiptRecord(dep, saved.UserId, saved.ShopId, saved.StageId, saved.MachineId, Hash(saved), saved.SubmissionId, entryId, phenomenonName, quantity, Now(), 2));
        Persist();   // in memory either way; the copy check works for this session even if the write fails
    }

    /// <summary>Astra twelfth recheck: every successful save records its receipt WITH its settlement, before the confirmation page
    /// opens (a process death in between would otherwise let a re-entry duplicate it). Once that page is actually on screen for
    /// the same visit, the inspector has seen "saved", and an ordinary receipt is dropped again (a later identical entry is a new
    /// wheel and is not questioned). Receipts that protect an uncertain or contested save stay.</summary>
    public void AcknowledgeReceipt(Guid submissionId)
    {
        // Astra fourteenth recheck: checked AT acknowledgement time. A re-entry of the same details that was Save-pressed and kept
        // (or recorded for sending) while the confirmation was on screen still depends on this receipt: it stays until that copy is
        // resolved, so the copy is asked about again instead of posting a second row.
        if (_receipts.FirstOrDefault(x => x.SubmissionId == submissionId) is not { } r) return;
        // Astra fifteenth recheck: only a copy on the receipt's OWN server depends on it (ids of shops and machines repeat across
        // deployments; a kept entry on another server is never asked about through this receipt).
        var depends = _pending.Values.Any(p => p.SubmissionId != submissionId && p.UserId == r.OwnerUserId && p.MachineId == r.MachineId
                && (p.Server == r.Deployment || p.Server == UnknownOrigin) && Matches(r, p))
            || _drafts.Any(d => d.SubmissionId != submissionId && d.UserId == r.OwnerUserId && d.Machine.Id == r.MachineId && d.Server == r.Deployment
                && Matches(r, new PendingSubmission(d.UserId, d.Shop.Id, d.Stage.Id, d.Machine.Id, d.SubmissionId, d.PhenomenonId, d.QuantityText, d.Remarks)));
        if (depends) return;
        _receipts.Remove(r); Persist();
    }

    /// <summary>Astra fourteenth recheck: the owner discards one kept entry from Home (by its own id and fingerprint).</summary>
    public void DiscardKept(EntryDraft d) => DropKeptCopy(d.SubmissionId, DraftHash(d));

    /// <summary>A receipt for <paramref name="saved"/>'s id holding the details the SERVER returned (Astra eleventh recheck).</summary>
    public void RecordReceipt(PendingSubmission saved, EntryDto stored, string? deployment = null) { AddReceipt(saved, stored, deployment); Persist(); }

    private void AddReceipt(PendingSubmission saved, EntryDto stored, string? deployment)
    {
        var dep = string.IsNullOrEmpty(saved.Server) || saved.Server == UnknownOrigin ? (deployment ?? CurrentServer()) : saved.Server;
        _receipts.RemoveAll(x => x.SubmissionId == saved.SubmissionId);
        _receipts.Add(new ReceiptRecord(dep, stored.InspectorId, stored.ShopId, stored.StageId, stored.MachineId, HashOf(stored), saved.SubmissionId,
            stored.Id, stored.PhenomenonName, stored.Quantity, Now(), 2));
    }

    /// <summary>Astra eleventh recheck: a receipt written by PR #4 kept the quantity as typed and the remarks lower-cased; the
    /// original case cannot be rebuilt, so it matches a probe with the same integer quantity and the same remarks IGNORING case
    /// (it may ask once too often, never once too few).</summary>
    private static bool Matches(ReceiptRecord x, PendingSubmission p) => x.V >= 2 ? x.PayloadHash == Hash(p) : LegacyMatch(x.PayloadHash, p);

    private static bool LegacyMatch(string legacyHash, PendingSubmission probe)
    {
        var a = legacyHash.Split('|', 7); var b = Hash(probe).Split('|', 7);
        return a.Length == 7 && b.Length == 7 && a[..5].SequenceEqual(b[..5]) && PostedQuantity(a[5]) == b[5]
            && string.Equals(a[6], b[6], StringComparison.OrdinalIgnoreCase);
    }

    private ReceiptRecord? FindReceipt(PendingSubmission probe, string hash)
    {
        var dep = string.IsNullOrEmpty(probe.Server) ? CurrentServer() : probe.Server;
        return _receipts.LastOrDefault(x => x.Deployment == dep && (x.V >= 2 ? x.PayloadHash == hash : LegacyMatch(x.PayloadHash, probe))
            && x.SubmissionId != probe.SubmissionId && !IsDecided(probe.SubmissionId, hash, "r:" + x.EntryId));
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
    /// <summary>Simulator seed 2022 (S21): the details the server holds under <paramref name="id"/>, when known ("!" + hash: other details
    /// than that hash); null when the id is not known to be stored.</summary>
    public string? StoredDetails(Guid id) => WasAnswered(id) || _receipts.Any(r => r.SubmissionId == id) ? StoredHash(id) : null;
    private string? StoredHash(Guid id) => _storedHash.TryGetValue(id, out var h) ? h
        : _receipts.FirstOrDefault(r => r.SubmissionId == id)?.PayloadHash;
    /// <summary>Simulator: another form (or visit) has seen this save while it was unsettled. Its receipt is then remembered even
    /// when the answer was certain, so a copy typed from it on that other form is asked about instead of being sent again.
    /// In memory only: after a restart a reopened form settles the save by lookup, which records the receipt anyway.</summary>
    public void Contest(Guid submissionId) => _contested.Add(submissionId);
    public bool WasContested(Guid submissionId) => _contested.Contains(submissionId);

    /// <summary>A request with this id is on its way now.</summary>
    public bool IsInFlight(Guid submissionId) => _inFlight.ContainsKey(submissionId);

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
    /// <summary>All owner notices not yet shown (diagnostics and tests).</summary>
    public IReadOnlyList<OwnerNotice> AllNotices => _notices.ToList();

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
/// <param name="V">Astra eleventh recheck: how <paramref name="PayloadHash"/> was made. 0 = PR #4 (quantity as typed, remarks
/// lower-cased); 2 = as the server compares (integer quantity, trimmed case-sensitive remarks).</param>
public sealed record ReceiptRecord(string Deployment, int OwnerUserId, int ShopId, int StageId, int MachineId, string PayloadHash, Guid SubmissionId,
    long EntryId, string PhenomenonName, int Quantity, DateTimeOffset At, int V = 0);

/// <summary>Redesign: the inspector said the entry <paramref name="FormId"/> with these details is a DIFFERENT rejection from
/// <paramref name="OtherKey"/> ("p:" pending id, "r:" receipt entry id). Durable; a change of details needs a new decision.</summary>
public sealed record DifferentDecision(Guid FormId, string PayloadHash, string OtherKey, DateTimeOffset At);

/// <summary>Astra fifteenth recheck: an uncertain save its owner discarded at <paramref name="At"/>, watched for a later identical entry.</summary>
public sealed record WatchedSave(PendingSubmission Save, DateTimeOffset At);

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
