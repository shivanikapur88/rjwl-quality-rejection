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
    }

    private sealed class SimDialog { public string Title = ""; public string Message = ""; public TaskCompletionSource<bool> Tcs = new(); public EntryFormViewModel? Vm; }

    private sealed class SimDialogs(Func<EntryFormViewModel?> asker, Func<int?> user) : IDialogs
    {
        public readonly List<SimDialog> Open = new();
        public readonly List<(int? User, string Title, string Message)> Alerts = new();
        public Task AlertAsync(string t, string m) { Alerts.Add((user(), t, m)); return Task.CompletedTask; }
        public Task<bool> ConfirmAsync(string t, string m, string a, string c) { var d = new SimDialog { Title = t, Message = m, Vm = asker() }; Open.Add(d); return d.Tcs.Task; }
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
        var servers = new[] { "https://plant-a.example", "https://plant-b.example" };
        var users = new[] { 42, 4 };
        var rows = servers.ToDictionary(s => s, _ => new List<SimRow>());
        long nextEntry = 1;
        var server = servers[0];
        var storage = new CountingStorage();
        EntryDraftStore drafts = new(storage) { CurrentServer = () => server };
        var requests = new List<SimRequest>();
        var forms = new List<EntryFormViewModel>();
        var shown = new HashSet<EntryFormViewModel>();
        var seenBy = new Dictionary<EntryFormViewModel, int>();   // the inspector a form has been shown to since the last sign-in
        EntryFormViewModel? asker = null;
        var dialogs = new SimDialogs(() => asker, () => _session.User?.UserId);
        var counter = 0;
        // Identity of each rejection (independent of its details), the form it is on, and what was pressed.
        var intended = new Dictionary<string, (int User, string Server)>();
        var formIdent = new Dictionary<EntryFormViewModel, string>();
        var pressIdent = new Dictionary<EntryFormViewModel, string>();
        var originalOfTag = new Dictionary<string, string>();       // tag text -> identity of the rejection that first carried it
        var idOf = new Dictionary<Guid, string>();                  // submission id -> identity
        var confirmed = new HashSet<string>();                      // identities whose Save was pressed
        var exempt = new HashSet<string>();                         // the app said it could not store them (failed phone write)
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
            if (path.Contains("/by-submission/"))
            {
                var q = new SimRequest { Kind = "lookup", Id = Guid.Parse(path[(path.LastIndexOf('/') + 1)..]), Server = server, Vm = asker };
                requests.Add(q); return q.Tcs.Task;
            }
            if (r.Method == HttpMethod.Post && path == "/api/rejection-entries")
            {
                // The real client sends to the address configured AT SEND TIME with the token of the current sign-in: so does this.
                var body = JsonDocument.Parse(r.Content!.ReadAsStringAsync().Result).RootElement;
                var q = new SimRequest { Kind = "post", Id = body.GetProperty("submissionId").GetGuid(), Server = server, User = _session.User?.UserId ?? 0,
                    Tag = body.TryGetProperty("remarks", out var rm) && rm.ValueKind == JsonValueKind.String ? rm.GetString()! : "", Qty = body.GetProperty("quantity").GetInt32(), Vm = asker };
                requests.Add(q); return q.Tcs.Task;
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        };

        EntryDto Dto(SimRow row) => Saved(row.Id) with { Id = row.EntryId, Remarks = row.Tag, Quantity = row.Qty, InspectorId = row.User };

        void Store(SimRequest q)
        {
            var list = rows[q.Server];
            if (list.Any(x => x.Id == q.Id)) return;
            var ident = idOf.TryGetValue(q.Id, out var i) ? i : originalOfTag.GetValueOrDefault(q.Tag, "?" + q.Tag);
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
                var row = rows[q.Server].FirstOrDefault(x => x.Id == q.Id);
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
                case "fail": q.Tcs.TrySetResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)); break;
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
            var mine = IdentOfForm(d.Vm);
            string? theirs = null;
            var h = d.Message.IndexOf("entry #", StringComparison.Ordinal);
            if (h >= 0) { var digits = new string(d.Message[(h + 7)..].TakeWhile(char.IsDigit).ToArray()); if (long.TryParse(digits, out var id)) theirs = RowByEntry(id)?.Ident; }
            if (theirs is null) { var q = d.Message.IndexOf('"'); if (q >= 0) { var e = d.Message.IndexOf('"', q + 1); if (e > q) theirs = IdentOfRecordWithTag(d.Message[(q + 1)..e]); } }
            var same = mine is not null && mine == theirs;
            return d.Title switch
            {
                "Earlier save on this machine" or "Earlier save was recorded" or "Already recorded" => !same,   // "Different: save it"?
                "Use the earlier save?" or "Discard this form?" => same,
                _ => false,
            };
        }

        void Answer(SimDialog d, bool dismiss) { dialogs.Open.Remove(d); asker = d.Vm; d.Tcs.TrySetResult(!dismiss && Truth(d)); }

        void MapIds()
        {
            // Each new submission id on the phone belongs to the rejection on the form that holds it (pressed, or typed for a kept
            // copy); a re-keyed save inherits the identity of the record with the same details.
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
            MapIds();
            foreach (var vm in forms)
                if (vm.ErrorMessage is { } em && (em.Contains("could not store this entry safely") || em.Contains("could not be stored on the phone")) && IdentOfForm(vm) is { } x)
                    exempt.Add(x);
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
            var kd = drafts.AllDrafts.Select(d => $"{d.Remarks}/{d.UserId}").ToHashSet();
            foreach (var x in kd.Except(seenKept)) log.Add("+kept " + x); foreach (var x in seenKept.Except(kd)) log.Add("-kept " + x);
            seenKept = kd;
            foreach (var p in drafts.AllPending) if (idOf.TryGetValue(p.SubmissionId, out var i) && intended.ContainsKey(i)) confirmed.Add(i);
            return null;
        }

        void Snapshot() { snaps.Clear(); foreach (var f in forms) snaps.Add((f.SubmissionId, f.Remarks, IdentOfForm(f))); }
        var navSeen = _nav.Calls.Count;
        async Task FollowNavigation()
        {
            // A save confirmed on its own visit opens the confirmation page; the inspector then comes back to the form ("Record
            // another"), which the app clears. The fake navigator only records the call, so the sim plays that step.
            while (navSeen < _nav.Calls.Count)
            {
                var (route, args) = _nav.Calls[navSeen++];
                if (route != "confirmation" || args?["entry"] is not EntryDto e) continue;
                var vm = forms.FirstOrDefault(f => f.SubmissionId == e.SubmissionId && shown.Contains(f));
                if (vm is null) continue;
                vm.OnDisappearing(); shown.Remove(vm); await Quiet();
                _ = Appear(vm); await Quiet(); log.Add("confirmation, back to the form");   // its opening check may wait for a later step
            }
        }

        async Task Appear(EntryFormViewModel vm) { asker = vm; shown.Add(vm); if (_session.User?.UserId is int u) seenBy[vm] = u; await vm.OnAppearingAsync(); }

        async Task Open(int user)
        {
            // Only the top form of the navigation stack is on screen: opening another one hides the current one.
            foreach (var f in forms.Where(shown.Contains).ToList()) { f.OnDisappearing(); shown.Remove(f); }
            if (forms.Count >= 2) { forms[0].OnDisappearing(); shown.Remove(forms[0]); forms.RemoveAt(0); }
            var vm = new EntryFormViewModel(_api, _nav, _session, drafts, dialogs); asker = vm; forms.Add(vm); shown.Add(vm);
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
            var me = _session.User?.UserId ?? users[0];
            var pick = rnd.Next(100);
            // The inspector can only type into, save or leave the form on screen (a hidden form may still finish its own work).
            var onScreen = forms.Where(shown.Contains).ToList();
            var form = onScreen.Count > 0 ? onScreen[rnd.Next(onScreen.Count)] : null;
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
                    .Where(c => TagOf(c.Tag) is not null && intended.ContainsKey(c.Ident)).Distinct().ToList();
                if (copies.Count > 0) { var c = copies[rnd.Next(copies.Count)]; Type(form, c.Ident, c.Tag, rnd.Next(3) == 0 ? "0" + c.Qty : c.Qty, "copy"); }
            }
            else if (pick < 20 && form is not null && form.CanEdit && form.Phenomena.Count > 0)
            {
                // A TWIN: a genuinely different rejection with exactly the details of one already stored (nothing of it still pending).
                var twins = rows[server].Where(r => r.User == me && TagOf(r.Tag) is not null && !drafts.AllPending.Any(p => p.Remarks == r.Tag) && !drafts.AllDrafts.Any(k => k.Remarks == r.Tag)).ToList();
                if (twins.Count > 0)
                {
                    var r0 = twins[rnd.Next(twins.Count)]; var ident = $"R{++counter}";
                    intended[ident] = (me, server); tagOfIdent[ident] = r0.Tag;
                    Type(form, ident, r0.Tag, r0.Qty.ToString(), "twin");
                }
            }
            else if (pick < 34 && form is not null)
            {
                // A Save press is recorded on its own (it must not depend on the app having recorded it).
                if (form.CanEdit && form.CanSubmit && IdentOfForm(form) is { } pi && intended[pi].User == me) { confirmed.Add(pi); pressIdent[form] = pi; }
                asker = form; _ = form.SubmitAsync(); log.Add("save");
            }
            else if (pick < 58 && requests.Count > 0)
            {
                var q = requests[rnd.Next(requests.Count)];
                var outcome = q.Kind is "lookup" or "phen" ? (rnd.Next(4) == 0 ? "fail" : "ok") : new[] { "ok", "ok", "lost", "fail", "refused" }[rnd.Next(5)];
                log.Add($"{q.Kind} {outcome}"); Resolve(q, outcome);
            }
            else if (pick < 72 && dialogs.Open.Count > 0) { var d = dialogs.Open[rnd.Next(dialogs.Open.Count)]; var dismiss = rnd.Next(6) == 0; log.Add($"dialog {d.Title}{(dismiss ? " dismissed" : "")}"); Answer(d, dismiss); }
            else if (pick < 78 && form is not null) { form.OnDisappearing(); shown.Remove(form); await Quiet(); _ = Appear(form); log.Add("leave+return"); }
            else if (pick < 84)
            {
                // Hand-over: usually through the sign-in screen (forms leave and may come back); sometimes directly (defensive path).
                var u = users[rnd.Next(users.Length)]; var viaScreen = rnd.Next(4) != 0;
                if (viaScreen) foreach (var fm in forms) { fm.OnDisappearing(); shown.Remove(fm); }
                await SignInAs(u); seenBy.Clear();
                if (viaScreen && form is not null) _ = Appear(form);
                log.Add($"sign in {u}{(viaScreen ? "" : " (form stayed)")}");
            }
            else if (pick < 87) { server = servers[rnd.Next(servers.Length)]; log.Add($"server {server[8..15]}"); }
            else if (pick < 91) { await Open(me); log.Add("open form"); }
            else if (pick < 94) { storage.FailSaves = 1; log.Add("next phone write fails"); }
            else if (pick < 97)
            {
                // Process kill: forms and open requests die; a request in flight may or may not have reached the server.
                foreach (var q in requests.ToList()) { if (q.Kind == "post" && rnd.Next(2) == 0) Store(q); requests.Remove(q); }
                dialogs.Open.Clear(); forms.Clear(); shown.Clear(); seenBy.Clear();
                if (rnd.Next(3) == 0) storage.FailLoads = 1;
                storage.FailSaves = 0;
                drafts = new EntryDraftStore(storage) { CurrentServer = () => server };
                log.Add("restart"); await Open(me);
            }
            await Quiet(); await FollowNavigation();
            var bad = Check(); if (bad is not null) return bad + " | " + string.Join(", ", log.TakeLast(verbose ? 999 : 24));
        }

        // Healing: network up, every dialog answered truthfully, each saved record finished by its owner on its server.
        heal = true; storage.FailSaves = 0;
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
            server = srv; await SignInAs(owner); seenBy.Clear();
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
            var kept = drafts.AllPending.Any(p => idOf.GetValueOrDefault(p.SubmissionId) == i) || drafts.AllDrafts.Any(d => idOf.GetValueOrDefault(d.SubmissionId) == i)
                || drafts.AllDrafts.Any(d => d.Remarks == TagText(i));
            if (!stored && !kept) return $"I4 lost {i} ({TagText(i)}) | " + string.Join(", ", log.TakeLast(verbose ? 999 : 24));
        }
        return heal ? null : "did not heal";
    }
}
