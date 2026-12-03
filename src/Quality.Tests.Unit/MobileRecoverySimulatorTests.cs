using System.Net;
using System.Text.Json;
using Quality.Core.Dtos;
using Quality.Mobile.Core.Infrastructure;
using Quality.Mobile.Core.Services;
using Quality.Mobile.Core.ViewModels;

namespace Quality.Tests.Unit;

/// <summary>
/// Redesign (docs/design/MOBILE_RECOVERY_REDESIGN.md §5): a deterministic simulator drives one shared handset through random
/// interleavings (fixed seeds) of typing, re-typing a copy, typing a genuinely DIFFERENT rejection with identical details (a
/// "twin"), Save, lookup / POST / phenomenon-list answers (answered, lost, failed, refused), truthful or dismissed dialog answers,
/// leaving and returning to forms, inspector changes, server changes, storage read AND write failures and app restarts.
/// Astra fifteenth recheck: a POST can also commit LATE (its answer is lost and the row appears only some steps later, after
/// lookups have said "not found"), and the owner can open Home's "Check or discard these" and discard what it offers, then retype
/// the same wheel or type a genuine twin.
///
/// Astra tenth recheck: every rejection has an IDENTITY that is independent of its details (two genuine rejections can carry the
/// same remarks and quantity), every Save press is recorded on its own (not only once the app records it), the fake server
/// compares the full posted payload, and what the signed-in inspector can SEE is checked. After every step:
///   I1 no rejection (identity) is stored twice;
///   I2 every stored entry is on the server it was entered for, under the inspector who entered it;
///   I3 no alert or Home notice about an entry reaches another inspector;
///   I5 no form on screen shows another inspector's typed details once it has been shown to the current one.
/// After healing (network up, every saved record finished by its owner):
///   I4 every rejection whose Save was pressed is stored, or still kept on the phone, unless the app told the inspector that it
///      could not store it (a failed phone write).
/// </summary>
public sealed partial class MobileViewModelTests
{
    private sealed class SimRow { public Guid Id; public string Tag = ""; public int User; public long EntryId; public int Qty; public string Ident = ""; }

    private sealed class SimRequest
    {
        public string Kind = "";   // "lookup" | "post" | "phen"
        public TaskCompletionSource<HttpResponseMessage> Tcs = new();
        public Guid Id; public string Server = ""; public int User; public string Tag = ""; public int Qty; public EntryFormViewModel? Vm;
        public string? Ident;   // Astra sixteenth recheck: the rejection this POST carries, bound when it is SENT (a late commit keeps it)
    }

    private sealed class SimDialog { public string Title = ""; public string Message = ""; public TaskCompletionSource<bool> Tcs = new(); public EntryFormViewModel? Vm; public Guid? About; }

    private sealed class SimDialogs(Func<EntryFormViewModel?> asker, Func<int?> user, Func<Guid?>? homeAbout = null) : IDialogs
    {
        public readonly List<SimDialog> Open = new();
        public readonly List<(int? User, string Title, string Message)> Alerts = new();
        public Task AlertAsync(string t, string m) { Alerts.Add((user(), t, m)); return Task.CompletedTask; }
        public Task<bool> ConfirmAsync(string t, string m, string a, string c) { var vm = asker(); var d = new SimDialog { Title = t, Message = m, Vm = vm, About = vm?.AskingAbout ?? homeAbout?.Invoke() }; Open.Add(d); return d.Tcs.Task; }
        public Task<string?> PromptAsync(string t, string m, string a, string c, string? p = null, int n = 500) => Task.FromResult<string?>(null);
    }

    private List<string> _simLog = new();

    private static async Task Quiet() { for (var i = 0; i < 3; i++) await Task.Delay(1); }

    [Fact]
    public async Task Random_interleavings_on_a_shared_handset_keep_every_rejection_exactly_once_on_its_server_and_owner()
    {
        var runs = int.TryParse(Environment.GetEnvironmentVariable("RJ_SIM_RUNS"), out var n) ? n : 60;
        var failures = new List<string>();
        var first = int.TryParse(Environment.GetEnvironmentVariable("RJ_SIM_FIRST"), out var f0) ? f0 : 1;   // replay one seed
        for (var seed = first; seed < first + runs && failures.Count == 0; seed++)
        {
            // A seed that stops making progress (an await nothing ever completes) is a failure of its own, not a stalled run.
            if (Environment.GetEnvironmentVariable("RJ_SIM_PROGRESS") is { Length: > 0 } progress) File.AppendAllText(progress, $"{seed} {DateTime.UtcNow:HH:mm:ss.fff}\n");
            var run = RunSimulationAsync(seed, steps: 40);
            var f = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)) == run ? await run
                : "hung (no progress for 30 s) | " + string.Join(", ", _simLog.TakeLast(Environment.GetEnvironmentVariable("RJ_SIM_VERBOSE") == "1" ? 999 : 24));
            if (f is not null) failures.Add($"seed {seed}: {f}");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private async Task<string?> RunSimulationAsync(int seed, int steps)
    {
        var rnd = new Random(seed);
        // Astra fifteenth recheck: every third seed focuses on delayed commits and Home's discard (the other seeds keep the general mix).
        var focus = seed % 3 == 0;
        if (focus) steps = Math.Max(steps, 100);   // the chain (late POST, Home check, discard, retype, late commit) needs room
        var servers = new[] { "https://plant-a.example", "https://plant-b.example" };
        var users = new[] { 42, 4 };
        var rows = servers.ToDictionary(s => s, _ => new List<SimRow>());
        long nextEntry = 1;
        var server = servers[0]; _apiSettings.BaseUrl = server;
        var storage = new CountingStorage();
        EntryDraftStore drafts = new(storage) { CurrentServer = () => server };
        var requests = new List<SimRequest>();
        var lateCommits = new List<SimRequest>();   // POSTs that reached the server but commit only later
        int statLate = 0, statHome = 0, statWatched = 0, statWatchedAsk = 0;   // RJ_SIM_STATS: how often the fifteenth-recheck paths ran
        var forms = new List<EntryFormViewModel>();
        var shown = new HashSet<EntryFormViewModel>();
        var seenBy = new Dictionary<EntryFormViewModel, int>();   // the inspector a form has been shown to since the last sign-in
        EntryFormViewModel? asker = null;
        HomeViewModel? homeVm = null; Task? homeTask = null;   // Home with its resolve flow on screen
        var dialogs = new SimDialogs(() => asker, () => _session.User?.UserId, () => asker is null ? homeVm?.AskingAbout : null);
        var counter = 0;
        // Identity of each rejection (independent of its details), the form it is on, and what was pressed.
        var intended = new Dictionary<string, (int User, string Server)>();
        var formIdent = new Dictionary<EntryFormViewModel, string>();
        var pressIdent = new Dictionary<EntryFormViewModel, string>();
        var formState = new Dictionary<EntryFormViewModel, string>();
        var originalOfTag = new Dictionary<string, string>();       // tag text -> identity of the rejection that first carried it
        var idOf = new Dictionary<Guid, string>();                  // submission id -> identity
        var confirmed = new HashSet<string>();                      // identities whose Save was pressed
        var exempt = new HashSet<string>();                         // the app said it could not store them (failed phone write)
        var ownerDiscarded = new HashSet<string>();                 // the owner discarded them from Home
        var storeMsg = new HashSet<string>();   // identities whose LATEST press was answered "could not store", captured at that moment
        var pendingIds = new HashSet<Guid>();
        var snaps = new List<(Guid Id, string Remarks, string? Ident)>();
        var tagOfIdent = new Dictionary<string, string>();
        string TagText(string ident) => tagOfIdent.GetValueOrDefault(ident, "");
        var log = new List<string>(); _simLog = log;
        var heal = false;
        var seenPending = new HashSet<string>(); var seenKept = new HashSet<string>();
        var verbose = Environment.GetEnvironmentVariable("RJ_SIM_VERBOSE") == "1";

        static string? TagOf(string? remarks) => remarks is { Length: > 0 } && remarks.StartsWith("T") ? remarks : null;
        static int? OwnerOfTag(string? tag) { if (tag is null) return null; var i = tag.IndexOf("-u", StringComparison.Ordinal); var j = tag.LastIndexOf('-'); return i > 0 && j > i && int.TryParse(tag[(i + 2)..j], out var u) ? u : null; }
        SimRow? RowByEntry(long id) => rows.Values.SelectMany(r => r).FirstOrDefault(r => r.EntryId == id);
        // The rejection a form SHOWS: what was typed on it, unless the app has since put another one there (a restored kept copy
        // or an earlier save): then the record it came from.
        string? IdentOfForm(EntryFormViewModel? vm)
        {
            if (vm is null || TagOf(vm.Remarks) is not { } tag) return null;
            if (formIdent.TryGetValue(vm, out var i) && TagText(i) == tag) return i;
            return idOf.TryGetValue(vm.SubmissionId, out var j) && TagText(j) == tag ? j : IdentOfRecordWithTag(tag);
        }

        _http.Respond = r =>
        {
            var path = r.RequestUri!.AbsolutePath;
            if (path.EndsWith("/phenomena"))
            {
                if (heal || rnd.Next(4) != 0) return Task.FromResult(Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }));
                var p = new SimRequest { Kind = "phen", Server = server, Vm = asker };   // a slow phenomenon list
                requests.Add(p); return p.Tcs.Task;
            }
            // Astra eleventh recheck: the server and inspector come from the request itself (its address and bearer token).
            var reqServer = r.RequestUri.GetLeftPart(UriPartial.Authority);
            var tok = r.Headers.Authorization?.Parameter ?? ""; var reqUser = tok.StartsWith("tok") && int.TryParse(tok[3..], out var tu) ? tu : 0;
            if (path.Contains("/by-submission/"))
            {
                var q = new SimRequest { Kind = "lookup", Id = Guid.Parse(path[(path.LastIndexOf('/') + 1)..]), Server = reqServer, User = reqUser, Vm = asker };
                requests.Add(q); return q.Tcs.Task;
            }
            if (r.Method == HttpMethod.Post && path == "/api/rejection-entries")
            {
                // The real client sends to the address configured AT SEND TIME with the token of the current sign-in.
                var body = JsonDocument.Parse(r.Content!.ReadAsStringAsync().Result).RootElement;
                var q = new SimRequest { Kind = "post", Id = body.GetProperty("submissionId").GetGuid(), Server = reqServer, User = reqUser,
                    Tag = body.TryGetProperty("remarks", out var rm) && rm.ValueKind == JsonValueKind.String ? rm.GetString()! : "", Qty = body.GetProperty("quantity").GetInt32(), Vm = asker };
                q.Ident = forms.FirstOrDefault(f => f.SubmissionId == q.Id && pressIdent.ContainsKey(f) && TagText(pressIdent[f]) == q.Tag) is { } pf0 ? pressIdent[pf0]
                    : idOf.TryGetValue(q.Id, out var known0) && TagText(known0) == q.Tag ? known0 : null;
                requests.Add(q); return q.Tcs.Task;
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        };

        EntryDto Dto(SimRow row) => Saved(row.Id) with { Id = row.EntryId, Remarks = row.Tag, Quantity = row.Qty, InspectorId = row.User };

        void Store(SimRequest q)
        {
            var list = rows[q.Server];
            if (list.Any(x => x.Id == q.Id)) return;
            var ident = q.Ident ?? (idOf.TryGetValue(q.Id, out var i) ? i : originalOfTag.GetValueOrDefault(q.Tag, "?" + q.Tag));
            list.Add(new SimRow { Id = q.Id, Tag = q.Tag, User = q.User, EntryId = nextEntry++, Qty = q.Qty, Ident = ident });
        }

        void Resolve(SimRequest q, string outcome)
        {
            requests.Remove(q); asker = q.Vm;
            if (q.Kind == "phen")
            {
                q.Tcs.TrySetResult(outcome == "fail" ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Json(HttpStatusCode.OK, new List<PhenomenonDto> { Phen }));
                return;
            }
            if (q.Kind == "lookup")
            {
                // As the real service: an inspector finds only their OWN entries (Astra twelfth recheck).
                var row = rows[q.Server].FirstOrDefault(x => x.Id == q.Id && x.User == q.User);
                if (outcome == "fail") q.Tcs.TrySetResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                else q.Tcs.TrySetResult(row is null ? Problem(HttpStatusCode.NotFound, "entry_not_found", "No entry.") : Json(HttpStatusCode.OK, Dto(row)));
                return;
            }
            var existing = rows[q.Server].FirstOrDefault(x => x.Id == q.Id);
            switch (outcome)
            {
                case "ok":
                    // Full payload comparison, as the server's replay check: remarks and the integer quantity.
                    if (existing is not null && (existing.Tag != q.Tag || existing.Qty != q.Qty)) { q.Tcs.TrySetResult(Problem(HttpStatusCode.Conflict, "submission_payload_mismatch", "Mismatch.")); break; }
                    Store(q); var stored = rows[q.Server].First(x => x.Id == q.Id);
                    q.Tcs.TrySetResult(Json(existing is null ? HttpStatusCode.Created : HttpStatusCode.OK, new CreateEntryResult(Dto(stored), existing is not null)));
                    break;
                case "lost": if (existing is null) Store(q); q.Tcs.TrySetException(new TaskCanceledException("answer lost")); break;
                case "late": if (existing is null) lateCommits.Add(q); q.Tcs.TrySetException(new TaskCanceledException("answer lost")); break;
                case "fail": q.Tcs.TrySetResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)); break;
                // Astra thirteenth recheck: session expiry (the token of the request) and a certificate failure are interleaved too.
                case "expired": q.Tcs.TrySetResult(Problem(HttpStatusCode.Unauthorized, "token_expired", "Expired.")); break;
                case "cert": q.Tcs.TrySetException(new HttpRequestException("ssl", new System.Security.Authentication.AuthenticationException("untrusted"))); break;
                default: q.Tcs.TrySetResult(new HttpResponseMessage((HttpStatusCode)429)); break;   // refused: not stored
            }
        }

        string? IdentOfRecordWithTag(string tag)
        {
            // The pending record (or kept copy) of the current inspector carrying these details.
            var me = _session.User?.UserId;
            foreach (var p in drafts.AllPending.Where(p => p.UserId == me && p.Remarks == tag)) if (idOf.TryGetValue(p.SubmissionId, out var i)) return i;
            return originalOfTag.GetValueOrDefault(tag);
        }

        bool Truth(SimDialog d)
        {
            // The inspector answers truthfully: is the rejection on the asking form the same one as the rejection asked about?
            if (d.Title == "Sign out") return true;
            // Astra fifteenth recheck: Home's resolve questions are the owner's free choice; a discarded rejection is exempt from I4
            // (the owner chose to drop it) until it is pressed again.
            if (d.Title is "Not found yet" or "Not found on this server" or "Recorded with other details" or "Kept entry")
            {
                var discard = rnd.Next(2) == 0;
                var q0 = d.Message.IndexOf('"'); var e0 = q0 >= 0 ? d.Message.IndexOf('"', q0 + 1) : -1;
                // Astra sixteenth recheck: only the record the question is about (Home says which) is exempt, never its twins; a later
                // Save press of it makes it count again.
                if (discard && d.About is Guid gid && idOf.TryGetValue(gid, out var gone)) { exempt.Add(gone); ownerDiscarded.Add(gone); }
                return discard;
            }
            var mine = IdentOfForm(d.Vm);
            string? theirs = d.About is Guid ab ? (idOf.TryGetValue(ab, out var ai) ? ai : rows.Values.SelectMany(x => x).FirstOrDefault(x => x.Id == ab)?.Ident) : null;
            var h = theirs is null ? d.Message.IndexOf("entry #", StringComparison.Ordinal) : -1;
            if (h >= 0) { var digits = new string(d.Message[(h + 7)..].TakeWhile(char.IsDigit).ToArray()); if (long.TryParse(digits, out var id)) theirs = RowByEntry(id)?.Ident; }
            if (theirs is null && d.About is null) { var q = d.Message.IndexOf('"'); if (q >= 0) { var e = d.Message.IndexOf('"', q + 1); if (e > q) theirs = IdentOfRecordWithTag(d.Message[(q + 1)..e]); } }
            var same = mine is not null && mine == theirs;
            return d.Title switch
            {
                "Earlier save on this machine" or "Earlier save was recorded" or "Already recorded" => !same,   // "Different: save it"?
                "Use the earlier save?" or "Discard this form?" => same,
                _ => false,
            };
        }

        void Answer(SimDialog d, bool dismiss) { if (d.About is Guid wa && drafts.IsWatched(wa)) statWatchedAsk++; dialogs.Open.Remove(d); asker = d.Vm; var answer = !dismiss && Truth(d); if (verbose) log.Add($"answer {d.Title}={answer}{(heal ? " (heal)" : "")}"); d.Tcs.TrySetResult(answer); }

        void MapIds()
        {
            // Each new submission id on the phone belongs to the rejection on the form that holds it (pressed, or typed for a kept
            // copy); a re-keyed save inherits the identity of the record with the same details.
            // An id first mapped as a kept copy that was never pressed, and now pressed on a form for another rejection with the
            // same details (the inspector edited away from the restored copy and typed them again), belongs to the pressed one.
            // Likewise an id that becomes pending AGAIN (its earlier save was refused and let go) for another pressed rejection.
            foreach (var p in drafts.AllPending.Where(p => idOf.TryGetValue(p.SubmissionId, out var was) && (!confirmed.Contains(was) || !pendingIds.Contains(p.SubmissionId))))
                if (forms.FirstOrDefault(f => f.SubmissionId == p.SubmissionId && pressIdent.ContainsKey(f) && TagText(pressIdent[f]) == p.Remarks && confirmed.Contains(pressIdent[f])) is { } pf)
                    idOf[p.SubmissionId] = pressIdent[pf];
            // The same for a kept entry: an unpressed kept copy whose id was then Save-pressed on a form for another rejection with these
            // details (the press writes its copy over it, same id and details) now belongs to the pressed one (simulator seed 1030).
            foreach (var k in drafts.AllDrafts.Where(k => k.Pressed && idOf.TryGetValue(k.SubmissionId, out var was) && !confirmed.Contains(was)))
                if (forms.FirstOrDefault(f => f.SubmissionId == k.SubmissionId && pressIdent.ContainsKey(f) && TagText(pressIdent[f]) == k.Remarks && confirmed.Contains(pressIdent[f])) is { } kf)
                    idOf[k.SubmissionId] = pressIdent[kf];
            foreach (var p in drafts.AllPending.Where(p => !idOf.ContainsKey(p.SubmissionId)))
            {
                var vm = forms.FirstOrDefault(f => f.SubmissionId == p.SubmissionId && pressIdent.ContainsKey(f) && TagText(pressIdent[f]) == p.Remarks);
                idOf[p.SubmissionId] = vm is not null ? pressIdent[vm]
                    : drafts.AllPending.Where(o => o.SubmissionId != p.SubmissionId && o.Remarks == p.Remarks && idOf.ContainsKey(o.SubmissionId)).Select(o => idOf[o.SubmissionId]).FirstOrDefault()
                      ?? idOf.Where(kv => rows.Values.SelectMany(r => r).All(x => x.Id != kv.Key)).Select(kv => kv.Value).FirstOrDefault(v => intended.ContainsKey(v) && v.Length > 0 && p.Remarks == TagText(v))
                      ?? originalOfTag.GetValueOrDefault(p.Remarks, "?" + p.Remarks);
            }
            foreach (var k in drafts.AllDrafts.Where(k => !idOf.ContainsKey(k.SubmissionId)))
            {
                // A kept copy is what a form showed under that id: now, or just before this step (a hand-over clears the form in
                // the same step that keeps its copy).
                var vm = forms.FirstOrDefault(f => f.SubmissionId == k.SubmissionId && f.Remarks == k.Remarks);
                var snap = snaps.FirstOrDefault(x => x.Id == k.SubmissionId && x.Remarks == k.Remarks && x.Ident is not null);
                idOf[k.SubmissionId] = (vm is not null ? IdentOfForm(vm) : null) ?? snap.Ident ?? IdentOfRecordWithTag(k.Remarks) ?? originalOfTag.GetValueOrDefault(k.Remarks, "?" + k.Remarks);
            }
        }

        string? Check()
        {
            MapIds(); pendingIds = drafts.AllPending.Select(p => p.SubmissionId).ToHashSet();
            // A failed phone write exempts a rejection only when the app NEWLY tells the inspector so (after its latest Save press).
            // (Each time the message is SET, even to the same text as before: Save clears it first.)
            foreach (var x in storeMsg) exempt.Add(x);
            storeMsg.Clear();
            foreach (var g in rows.Values.SelectMany(r => r).GroupBy(r => r.Ident)) if (g.Count() > 1) return $"I1 duplicate {g.Key} ({g.First().Tag}) x{g.Count()}";
            foreach (var (srv, list) in rows) foreach (var row in list)
                if (intended.TryGetValue(row.Ident, out var want) && (want.Server != srv || want.User != row.User)) return $"I2 {row.Ident} ({row.Tag}) stored on {srv} by {row.User}";
            foreach (var (user, title, msg) in dialogs.Alerts)
            {
                var h = msg.IndexOf("Entry #", StringComparison.Ordinal); if (h < 0) continue;
                var digits = new string(msg[(h + 7)..].TakeWhile(char.IsDigit).ToArray());
                if (long.TryParse(digits, out var id) && RowByEntry(id) is { } row && row.User != user) return $"I3 alert for {row.Tag} shown to {user}";
            }
            foreach (var nt in drafts.AllNotices)
            {
                var h = nt.Text.IndexOf("Entry #", StringComparison.Ordinal); if (h < 0) continue;
                var digits = new string(nt.Text[(h + 7)..].TakeWhile(char.IsDigit).ToArray());
                if (long.TryParse(digits, out var id) && RowByEntry(id) is { } row && row.User != nt.OwnerUserId) return $"I3 notice for {row.Tag} kept for {nt.OwnerUserId}";
            }
            var cur = _session.User?.UserId;
            foreach (var vm in shown)
                if (cur is int u && seenBy.TryGetValue(vm, out var su) && su == u && OwnerOfTag(TagOf(vm.Remarks)) is int o && o != u)
                    return $"I5 a form on screen shows {vm.Remarks} to inspector {u}";
            var now = drafts.AllPending.Select(p => $"{p.Remarks}/{p.UserId}/{(p.Server.Length > 15 ? p.Server[8..15] : p.Server)}/{p.SubmissionId.ToString()[..4]}").ToHashSet();
            foreach (var x in now.Except(seenPending)) log.Add("+pend " + x); foreach (var x in seenPending.Except(now)) log.Add("-pend " + x);
            seenPending = now;
            if (verbose)
                foreach (var f in forms)
                {
                    var st = $"{f.SubmissionId.ToString()[..4]} [{f.Remarks} q{f.QuantityText}] edit={f.CanEdit}";
                    if (formState.GetValueOrDefault(f) != st) { log.Add($"form#{f.GetHashCode() % 1000} {st}"); formState[f] = st; }
                }
            var kd = drafts.AllDrafts.Select(d => $"{d.Remarks}/{d.UserId}" + (verbose ? $"/{d.SubmissionId.ToString()[..4]}{(d.Pressed ? "/P" : "")}" : "")).ToHashSet();
            foreach (var x in kd.Except(seenKept)) log.Add("+kept " + x); foreach (var x in seenKept.Except(kd)) log.Add("-kept " + x);
            seenKept = kd;
            foreach (var p in drafts.AllPending) if (idOf.TryGetValue(p.SubmissionId, out var i) && intended.ContainsKey(i)) confirmed.Add(i);
            return null;
        }

        void Snapshot() { snaps.Clear(); foreach (var f in forms) snaps.Add((f.SubmissionId, f.Remarks, IdentOfForm(f))); }
        var navSeen = _nav.Calls.Count; TaskCompletionSource? held = null; var heldFailed = false;
        var pages = new List<(ConfirmationViewModel Page, EntryFormViewModel Form)>();
        async Task LeavePage((ConfirmationViewModel Page, EntryFormViewModel Form) x, bool home)
        {
            pages.Remove(x);
            // The page's own navigation can fail like any other (the injected "next page fails to open"): the inspector is still
            // somewhere, so the step goes on (the acknowledgement, if any, happened before the navigation).
            // A tap starts the page's navigation; the inspector does not wait for it (it may be held by a slow page).
            static async Task Tap(Func<Task> f) { try { await f(); } catch (InvalidOperationException) { } }
            if (home) { _ = Tap(() => x.Page.HomeCommand.ExecuteAsync()); await Quiet(); log.Add("confirmation: Home"); return; }   // the form stays hidden
            _ = Tap(() => x.Page.RecordAnotherCommand.ExecuteAsync());
            await Quiet();
            if (forms.Contains(x.Form)) { _ = Appear(x.Form); await Quiet(); }
            log.Add("confirmation: record another");
        }
        async Task FollowNavigation()
        {
            // A save confirmed on its own visit opens the confirmation page; the inspector then comes back to the form ("Record
            // another"), which the app clears. The fake navigator only records the call, so the sim plays that step.
            while (navSeen < _nav.Calls.Count)
            {
                if (navSeen == _nav.HeldCall && held is { Task.IsCompleted: false }) break;   // still opening
                if (navSeen == _nav.HeldCall && heldFailed) { navSeen++; continue; }          // it never opened
                if (navSeen > _nav.HeldCall && _nav.HeldCall >= 0 && held is { Task.IsCompleted: true }) { held = null; _nav.HeldCall = -1; }
                var (route, args) = _nav.Calls[navSeen++];
                if (route != "confirmation" || args?["entry"] is not EntryDto e) continue;
                var vm = forms.FirstOrDefault(f => f.SubmissionId == e.SubmissionId && shown.Contains(f));
                if (vm is null) continue;
                vm.OnDisappearing(); shown.Remove(vm); await Quiet();
                // Astra thirteenth recheck: the confirmation PAGE is modelled: it is bound to the sign-in that saved, and the inspector
                // leaves it with "Record another", the action that acknowledges its receipt (a page for another sign-in shows nothing).
                // Astra fourteenth recheck: the page STAYS on screen for some steps (other forms may keep copies, the inspector may change)
                // before its owner taps Record another or Home in a later step.
                var page = new ConfirmationViewModel(_nav, _session, drafts); await page.OnNavigatedToAsync(args); await page.OnAppearingAsync();
                pages.Add((page, vm)); log.Add(page.EntryNumber != "" ? "confirmation on screen" : "confirmation for another sign-in");
            }
        }

        async Task Appear(EntryFormViewModel vm) { homeVm?.OnDisappearing(); homeVm = null; asker = vm; shown.Add(vm); if (_session.User?.UserId is int u) seenBy[vm] = u; await vm.OnAppearingAsync(); }

        async Task Open(int user)
        {
            // Only the top form of the navigation stack is on screen: opening another one hides the current one.
            homeVm?.OnDisappearing(); homeVm = null;
            foreach (var f in forms.Where(shown.Contains).ToList()) { f.OnDisappearing(); shown.Remove(f); }
            if (forms.Count >= 2) { forms[0].OnDisappearing(); shown.Remove(forms[0]); forms.RemoveAt(0); }
            var vm = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs); asker = vm; forms.Add(vm); shown.Add(vm);
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(EntryFormViewModel.ErrorMessage) && vm.ErrorMessage is { } m
                    && (m.Contains("could not store this entry safely") || m.Contains("could not be stored on the phone"))
                    && pressIdent.TryGetValue(vm, out var pressed) && IdentOfForm(vm) == pressed) storeMsg.Add(pressed);
            };
            if (_session.User?.UserId is int u) seenBy[vm] = u;
            _ = vm.OnNavigatedToAsync(new Dictionary<string, object> { ["shop"] = Shop, ["stage"] = Stage, ["machine"] = Machine });
            await Quiet();
        }

        void Type(EntryFormViewModel form, string ident, string tag, string qty, string what)
        {
            asker = form; form.SelectedPhenomenon = form.Phenomena[0]; form.QuantityText = qty; form.Remarks = tag;
            if (form.Remarks == tag) formIdent[form] = ident;   // a read-only form ignores typing
            log.Add($"{what} {tag} q{qty}");
        }

        await SignInAs(users[0]);
        await Open(users[0]);
        for (var step = 0; step < steps; step++)
        {
            Snapshot();
            // Home's check has finished: the inspector goes back to the form they were on.
            if (homeVm is not null && homeTask is { IsCompleted: true } && !storage.Frozen)
            {
                homeVm.OnDisappearing(); homeVm = null; log.Add("back from home");
                if (forms.Count > 0) { _ = Appear(forms[^1]); await Quiet(); }
            }
            var me = _session.User?.UserId ?? users[0];
            var pick = rnd.Next(100);
            // Once the phone's storage has frozen, the app is dead: the next thing that happens is the restart (no inspector action
            // can happen in a dead app, so nothing it "did" after the freeze may be counted as pressed).
            // Focus seeds are calmer: two thirds of the disruptive steps (hand-over, server change, failures, kills) become typing or Save.
            if (focus && pick >= 78 && rnd.Next(3) != 0) pick = rnd.Next(34);
            if (storage.Frozen) pick = 96;
            // Astra fifteenth recheck: steer toward the delayed-commit discard path. With an uncertain save of this inspector on the
            // phone, Home's check is opened more often; with a discarded (watched) save, the wheel is re-entered more often.
            else if (pick >= 34 && homeVm is null && drafts.AllPending.Any(p => p.UserId == me && p.Server == server && p.MaybeDelivered && !drafts.IsInFlight(p.SubmissionId)) && rnd.Next(focus ? 2 : 5) == 0) pick = 56;
            else if (pick >= 20 && drafts.AllWatched.Any(w => w.Save.UserId == me && w.Save.Server == server) && rnd.Next(focus ? 2 : 4) == 0) pick = 12;
            else if (focus && pick >= 20 && lateCommits.Count > 0 && rnd.Next(6) == 0) pick = 54;
            // A confirmation on screen is left (Record another or Home) in some later step, not at once.
            if (!storage.Frozen && pages.Count > 0 && rnd.Next(4) == 0)
            {
                await LeavePage(pages[rnd.Next(pages.Count)], rnd.Next(4) == 0); await Quiet(); await FollowNavigation();
                var badPage = Check(); if (badPage is not null) return badPage + " | " + string.Join(", ", log.TakeLast(verbose ? 999 : 24));
                continue;
            }
            // The inspector can only type into, save or leave the form on screen (a hidden form may still finish its own work).
            var onScreen = forms.Where(shown.Contains).ToList();
            var form = onScreen.Count > 0 ? onScreen[rnd.Next(onScreen.Count)] : null;
            // Focus seeds: a form showing a re-entered discarded save is saved more often (the step that meets the watch).
            if (focus && pick >= 34 && form is not null && form.CanSubmit && drafts.AllWatched.Any(w => w.Save.Remarks == form.Remarks && w.Save.UserId == me) && rnd.Next(2) == 0) pick = 25;
            if (pick < 12 && form is not null && form.CanEdit && form.Phenomena.Count > 0)
            {
                var ident = $"R{++counter}"; var tag = $"T{counter}-u{me}-{(server == servers[0] ? "A" : "B")}";
                intended[ident] = (me, server); originalOfTag[tag] = ident; tagOfIdent[ident] = tag;
                Type(form, ident, tag, (1 + rnd.Next(3)).ToString(), "type");
            }
            else if (pick < 17 && form is not null && form.CanEdit && form.Phenomena.Count > 0)
            {
                // A copy of a rejection whose save is uncertain or found by lookup (the cases the app must catch); "03" for 3 sometimes.
                var copies = drafts.AllPending.Where(p => p.UserId == me && p.Server == server && idOf.ContainsKey(p.SubmissionId)).Select(p => (Ident: idOf[p.SubmissionId], Tag: p.Remarks, Qty: EntryDraftStore.PostedQuantity(p.QuantityText)))
                    .Concat(rows[server].Where(r => r.User == me && drafts.AllReceipts.Any(x => x.EntryId == r.EntryId)).Select(r => (r.Ident, r.Tag, Qty: r.Qty.ToString())))
                    .Concat(drafts.AllWatched.Where(w => w.Save.UserId == me && w.Save.Server == server && idOf.ContainsKey(w.Save.SubmissionId)).Select(w => (Ident: idOf[w.Save.SubmissionId], Tag: w.Save.Remarks, Qty: EntryDraftStore.PostedQuantity(w.Save.QuantityText))))
                    .Where(c => TagOf(c.Tag) is not null && intended.ContainsKey(c.Ident)).Distinct().ToList();
                // Astra fifteenth recheck: a save discarded from Home is the copy most worth retyping (the owner re-enters the wheel).
                var discardedCopies = copies.Where(c => drafts.AllWatched.Any(w => w.Save.UserId == me && idOf.GetValueOrDefault(w.Save.SubmissionId) == c.Ident)).ToList();
                if (discardedCopies.Count > 0 && rnd.Next(2) == 0) copies = discardedCopies;
                // A copy typed onto a form that already shows exactly those details changes nothing on screen: indistinguishable, not
                // generated (as for twins; simulator seed 777).
                copies = copies.Where(c => !(form.Remarks == c.Tag && EntryDraftStore.PostedQuantity(form.QuantityText) == c.Qty && IdentOfForm(form) != c.Ident)).ToList();
                if (copies.Count > 0) { var c = copies[rnd.Next(copies.Count)]; Type(form, c.Ident, c.Tag, rnd.Next(3) == 0 ? "0" + c.Qty : c.Qty, "copy"); }
            }
            else if (pick < 20 && form is not null && form.CanEdit && form.Phenomena.Count > 0)
            {
                // A TWIN: a genuinely different rejection with exactly the details of another of mine, stored, pending or kept
                // (Astra eleventh recheck: also while the original is still unresolved on the phone).
                var twins = rows[server].Where(r => r.User == me && TagOf(r.Tag) is not null).Select(r => (r.Tag, Qty: r.Qty.ToString()))
                    .Concat(drafts.AllPending.Where(p => p.UserId == me && p.Server == server && TagOf(p.Remarks) is not null).Select(p => (Tag: p.Remarks, Qty: EntryDraftStore.PostedQuantity(p.QuantityText))))
                    .Concat(drafts.AllDrafts.Where(k => k.UserId == me && k.Server == server && TagOf(k.Remarks) is not null).Select(k => (Tag: k.Remarks, Qty: EntryDraftStore.PostedQuantity(k.QuantityText))))
                    .Concat(drafts.AllWatched.Where(w => w.Save.UserId == me && w.Save.Server == server && TagOf(w.Save.Remarks) is not null).Select(w => (Tag: w.Save.Remarks, Qty: EntryDraftStore.PostedQuantity(w.Save.QuantityText))))
                    .Distinct().ToList();
                // A twin typed onto a form that already shows exactly those details would be indistinguishable from it: not generated.
                twins = twins.Where(t => !(form.Remarks == t.Tag && EntryDraftStore.PostedQuantity(form.QuantityText) == t.Qty)).ToList();
                // A form that still holds a save which MAY have reached the server takes a genuinely new wheel through "Start a new
                // rejection" (the app's explicit control); typing a twin straight over it is treated as a retry by design.
                // Astra twelfth recheck: only while that save MAY have been delivered (lost answer); a save merely on its way is not
                // excluded (edit away and back during the attempt, then a definite refusal, must not merge the twin). If such an
                // attempt then becomes uncertain, the inspector of a twin uses "Start a new rejection" before Save (below).
                if (drafts.AllPending.Any(p => p.SubmissionId == form.SubmissionId && p.MaybeDelivered)) twins.Clear();
                if (twins.Count > 0)
                {
                    var r0 = twins[rnd.Next(twins.Count)]; var ident = $"R{++counter}";
                    intended[ident] = (me, server); tagOfIdent[ident] = r0.Tag;
                    Type(form, ident, r0.Tag, r0.Qty, "twin");
                }
            }
            else if (pick < 34 && form is not null)
            {
                // A Save press is recorded on its own (it must not depend on the app having recorded it).
                // A different rejection on a form that still carries an uncertain earlier save: the inspector follows the app and taps
                // "Start a new rejection" first, then types it again (the app's explicit control for a genuine twin).
                if (form.CanStartNew && form.CanEdit && formIdent.TryGetValue(form, out var fi) && TagText(fi) == form.Remarks
                    && idOf.TryGetValue(form.SubmissionId, out var held0) && held0 != fi)
                {
                    var (ft, fq) = (form.Remarks, form.QuantityText); asker = form; _ = form.StartNewAsync(); await Quiet();
                    if (dialogs.Open.FirstOrDefault(x => x.Vm == form && x.Title.StartsWith("Start a new")) is { } sd) { dialogs.Open.Remove(sd); sd.Tcs.TrySetResult(true); }
                    await Quiet(); Type(form, fi, ft, fq, "start new, retype");
                }
                if (form.CanEdit && form.CanSubmit && IdentOfForm(form) is { } pi && intended[pi].User == me)
                {
                    confirmed.Add(pi); pressIdent[form] = pi; exempt.Remove(pi); ownerDiscarded.Remove(pi);
                    // An id whose rejection the owner discarded from Home, and that nothing on the phone holds any more, now carries the
                    // rejection pressed on this form (simulator seeds 672 and 1992: the form kept the never-sent id).
                    if (idOf.TryGetValue(form.SubmissionId, out var was0) && was0 != pi && ownerDiscarded.Contains(was0)
                        && !drafts.AllPending.Any(p => p.SubmissionId == form.SubmissionId) && !drafts.AllDrafts.Any(d => d.SubmissionId == form.SubmissionId)
                        && !drafts.IsWatched(form.SubmissionId) && !requests.Any(r => r.Id == form.SubmissionId) && !lateCommits.Any(r => r.Id == form.SubmissionId))
                        idOf[form.SubmissionId] = pi;
                }
                asker = form; _ = form.SubmitAsync(); log.Add(verbose ? $"save {form.SubmissionId.ToString()[..4]} {form.Remarks} press={pressIdent.GetValueOrDefault(form)}" : "save");
            }
            else if (pick >= 54 && pick < 56 && lateCommits.Count > 0)
            {
                var q = lateCommits[rnd.Next(lateCommits.Count)]; lateCommits.Remove(q); Store(q); log.Add($"late commit {q.Tag}"); statLate++;
            }
            else if (pick >= 56 && pick < 58 && _session.User is not null && homeVm is null)
            {
                // The owner goes Home and taps "Check or discard these" (forms are hidden while Home is on screen).
                foreach (var fm in forms.Where(shown.Contains).ToList()) { fm.OnDisappearing(); shown.Remove(fm); }
                homeVm = new HomeViewModel(_api, _nav, _session, drafts, dialogs); asker = null;
                homeTask = homeVm.ResolveAsync(); log.Add("home: check or discard"); statHome++;
            }
            else if (pick < 58 && requests.Count > 0)
            {
                var q = requests[rnd.Next(requests.Count)];
                var outcome = q.Kind is "lookup" or "phen" ? (rnd.Next(4) == 0 ? "fail" : "ok") : focus && rnd.Next(3) == 0 ? "late" : new[] { "ok", "ok", "ok", "lost", "lost", "late", "late", "late", "fail", "fail", "refused", "refused", "expired", "cert" }[rnd.Next(14)];
                log.Add($"{q.Kind} {outcome}"); Resolve(q, outcome);
            }
            else if (pick < 72 && dialogs.Open.Count > 0) { var d = dialogs.Open[rnd.Next(dialogs.Open.Count)]; var dismiss = rnd.Next(6) == 0; log.Add($"dialog {d.Title}{(dismiss ? " dismissed" : "")}"); Answer(d, dismiss); }
            else if (pick < 78 && form is not null) { form.OnDisappearing(); shown.Remove(form); await Quiet(); _ = Appear(form); log.Add("leave+return"); }
            else if (pick < 84)
            {
                // Hand-over: usually through the sign-in screen (forms leave and may come back); sometimes directly (defensive path).
                var u = users[rnd.Next(users.Length)]; var viaScreen = rnd.Next(4) != 0;
                if (viaScreen) { foreach (var fm in forms) { fm.OnDisappearing(); shown.Remove(fm); } homeVm?.OnDisappearing(); homeVm = null; }
                await SignInAs(u); seenBy.Clear();
                if (viaScreen && form is not null) _ = Appear(form);
                log.Add($"sign in {u}{(viaScreen ? "" : " (form stayed)")}");
            }
            else if (pick < 87) { server = servers[rnd.Next(servers.Length)]; _apiSettings.BaseUrl = server; log.Add($"server {server[8..15]}"); }
            else if (pick < 91) { await Open(me); log.Add("open form"); }
            else if (pick < 92) { storage.FailSaves = 1; log.Add("next phone write fails"); }
            else if (pick < 93) { storage.FreezeAfter = rnd.Next(1, 3); log.Add($"the app dies after {storage.FreezeAfter} more writes"); }
            else if (pick < 94)
            {
                // Sign-out through Settings (its prompt is answered by a dialog step); a Save-pressed entry must survive it.
                var st = new SettingsViewModel(_api, new Settings { BaseUrl = server }, _session, _nav, dialogs, drafts); asker = forms.FirstOrDefault(shown.Contains);
                _ = st.LogoutAsync(); log.Add("sign out asked");
            }
            else if (pick < 95) { _nav.FailNext = true; log.Add("the next page fails to open"); }
            else if (pick == 97 && held is null) { held = new TaskCompletionSource(); heldFailed = false; _nav.HoldNext = held; log.Add("the next page opens slowly"); }
            else if (pick >= 98 && held is { Task.IsCompleted: false } && _nav.HoldNext is null)
            {
                // The confirmation page that was opening finishes opening, or fails (Astra twelfth recheck).
                heldFailed = rnd.Next(3) == 0; if (heldFailed) held.SetException(new InvalidOperationException("navigation failed")); else held.SetResult();
                log.Add(heldFailed ? "the slow page fails" : "the slow page opens");
            }
            else if (pick < 97 || storage.Frozen)
            {
                // Process kill: forms and open requests die; a request in flight may or may not have reached the server.
                foreach (var q in requests.ToList()) { if (q.Kind == "post" && rnd.Next(2) == 0) Store(q); requests.Remove(q); }
                dialogs.Open.Clear(); forms.Clear(); shown.Clear(); seenBy.Clear(); homeVm = null;
                if (rnd.Next(3) == 0) storage.FailLoads = 1;
                storage.FailSaves = 0; storage.FreezeAfter = -1;
                drafts = new EntryDraftStore(storage) { CurrentServer = () => server };
                held = null; _nav.HoldNext = null; _nav.HeldCall = -1; navSeen = _nav.Calls.Count;   // a page still opening died with the app
                pages.Clear();                                                                         // and pages on screen too
                log.Add("restart"); await Open(me);
            }
            await Quiet(); await FollowNavigation();
            if (_session.User is null && !storage.Frozen)
            {
                foreach (var fm in forms) { fm.OnDisappearing(); shown.Remove(fm); }
                var u = users[rnd.Next(users.Length)]; await SignInAs(u); seenBy.Clear(); log.Add($"signed out; sign in {u}");
                if (forms.Count > 0) { _ = Appear(forms[^1]); await Quiet(); }
            }
            var bad = Check(); if (bad is not null) return bad + " | " + string.Join(", ", log.TakeLast(verbose ? 999 : 24));
            statWatched = Math.Max(statWatched, drafts.AllWatched.Count);
        }
        if (Environment.GetEnvironmentVariable("RJ_SIM_DUMP") is { Length: > 0 } dumpFile) File.AppendAllText(dumpFile, $"seed {seed}: " + string.Join(", ", log) + "\n");
        if (Environment.GetEnvironmentVariable("RJ_SIM_STATS") is { Length: > 0 } statsFile)
            File.AppendAllText(statsFile, $"{seed} late={statLate} home={statHome} watched={statWatched} watchedAsked={statWatchedAsk}\n");

        // Healing: network up, every dialog answered truthfully, each saved record finished by its owner on its server.
        heal = true; storage.FailSaves = 0; storage.FreezeAfter = -1; _nav.FailNext = false; _nav.HoldNext = null;
        drafts.TryRead();   // the owner opens Home, which reads the saved state again if the start-up read failed (seed 2073)
        if (held is { Task.IsCompleted: false }) held.SetResult();
        foreach (var q in lateCommits.ToList()) Store(q); lateCommits.Clear();   // every delayed request has committed by now
        homeVm?.OnDisappearing(); homeVm = null;
        foreach (var x in pages.ToList()) await LeavePage(x, home: false);
        for (var round = 0; round < 25; round++)
        {
            for (var k = 0; k < 20 && (requests.Count > 0 || dialogs.Open.Count > 0); k++)
            {
                foreach (var q in requests.ToList()) Resolve(q, "ok");
                foreach (var d in dialogs.Open.ToList()) Answer(d, dismiss: false);
                await Quiet();
            }
            var next = drafts.AllPending.FirstOrDefault(p => p.Server != EntryDraftStore.UnknownOrigin);
            var kept = drafts.AllDrafts.FirstOrDefault();
            if (next is null && kept is null) break;
            var (owner, srv) = next is not null ? (next.UserId, next.Server) : (kept!.UserId, kept.Server);
            server = srv; _apiSettings.BaseUrl = server; await SignInAs(owner); seenBy.Clear();
            if (verbose) log.Add($"heal: owner {owner} finishes {(next is not null ? "pending " + next.Remarks + " " + next.SubmissionId.ToString()[..4] : "kept " + kept!.Remarks + " " + kept.SubmissionId.ToString()[..4])}");
            forms.Clear(); shown.Clear(); await Open(owner);
            var vm = forms[^1];
            for (var k = 0; k < 20 && (requests.Count > 0 || dialogs.Open.Count > 0); k++)
            {
                foreach (var q in requests.ToList()) Resolve(q, "ok");
                foreach (var d in dialogs.Open.ToList()) Answer(d, dismiss: false);
                await Quiet();
            }
            if (vm.HasSelection)
            {
                // The owner finishes what the form shows: it is the rejection kept on the phone for that save.
                var id = idOf.GetValueOrDefault(vm.SubmissionId) ?? IdentOfRecordWithTag(vm.Remarks) ?? originalOfTag.GetValueOrDefault(vm.Remarks);
                if (id is not null) { formIdent[vm] = id; pressIdent[vm] = id; }
                asker = vm; _ = vm.SubmitAsync(); await Quiet();
            }
            var bad = Check(); if (bad is not null) return "heal: " + bad + " | " + string.Join(", ", log.TakeLast(verbose ? 999 : 24));
        }
        MapIds();
        foreach (var i in confirmed)
        {
            if (exempt.Contains(i)) continue;
            var stored = rows.Values.SelectMany(r => r).Any(r => r.Ident == i);
            var kept = drafts.AllPending.Any(p => idOf.GetValueOrDefault(p.SubmissionId) == i) || drafts.AllDrafts.Any(d => idOf.GetValueOrDefault(d.SubmissionId) == i);
            if (!stored && !kept) return $"I4 lost {i} ({TagText(i)}) | " + string.Join(", ", log.TakeLast(verbose ? 999 : 24)) + (verbose ? " || STATE "
                + string.Join("; ", drafts.AllPending.Select(p => $"pend {p.SubmissionId.ToString()[..4]} {p.Remarks} q{p.QuantityText} ={idOf.GetValueOrDefault(p.SubmissionId)}"))
                + "; " + string.Join("; ", drafts.AllDrafts.Select(d => $"kept {d.SubmissionId.ToString()[..4]} {d.Remarks} q{d.QuantityText} p{d.Pressed} ={idOf.GetValueOrDefault(d.SubmissionId)}"))
                + "; " + string.Join("; ", rows.Values.SelectMany(r => r).Select(r => $"row {r.Id.ToString()[..4]} {r.Tag} ={r.Ident}"))
                + "; ids " + string.Join(" ", idOf.Select(kv => kv.Key.ToString()[..4] + "=" + kv.Value)) : "");
        }
        return heal ? null : "did not heal";
    }
}
