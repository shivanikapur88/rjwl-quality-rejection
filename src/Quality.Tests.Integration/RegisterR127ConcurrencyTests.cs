using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R127: eighteen situations in which several people use the register at the same moment, each with READ_COMMITTED_SNAPSHOT on and off.
/// People start together from one gate, or act at a named point inside the other person's request; no case depends on a chosen delay.
/// Every answer is counted: a success, a refusal the plant's rules ask for, or a technical refusal (never expected). Afterwards the
/// stored records are checked by independent SQL. QR_RACE_OUT = a folder keeps the figures. Synthetic entries only.
/// </summary>
public sealed partial class RegisterTests
{
    private sealed class Evidence(int number, string name, params string[] expected)
    {
        private readonly ConcurrentBag<(string Who, int Status, string Code, double Ms)> _all = [];
        public string Final = ""; public int Rounds;

        public async Task<Res> Run(string who, Func<Task<Res>> work)
        {
            var clock = Stopwatch.StartNew(); var r = await work();
            _all.Add((who, (int)r.Status, (int)r.Status < 300 ? "" : r.Code ?? "", clock.Elapsed.TotalMilliseconds)); return r;
        }

        /// <summary>Everybody waits at one gate and is let go together.</summary>
        public async Task<Res[]> Together(params (string Who, Func<Task<Res>> Work)[] people)
        {
            Rounds++; var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); using var ready = new CountdownEvent(people.Length);
            var all = people.Select(p => Task.Run(async () => { ready.Signal(); await gate.Task; return await Run(p.Who, p.Work); })).ToArray();
            Assert.True(ready.Wait(TimeSpan.FromSeconds(20))); gate.SetResult(); return await Task.WhenAll(all);
        }

        public void Done(string mode, int deadlocks)
        {
            var ms = _all.Select(x => x.Ms).Order().ToArray(); double At(double q) => ms.Length == 0 ? 0 : ms[Math.Min(ms.Length - 1, (int)Math.Ceiling(q * ms.Length) - 1)];
            var ok = _all.Count(x => x.Status < 300); var rule = _all.Count(x => x.Status is >= 400 and < 500 && expected.Contains(x.Code));
            var odd = _all.Where(x => x.Status >= 300 && !(x.Status is >= 400 and < 500 && expected.Contains(x.Code))).GroupBy(x => $"{x.Who}: {x.Status} {x.Code}").Select(g => $"{g.Count()} x {g.Key}").ToArray();
            if (Environment.GetEnvironmentVariable("QR_RACE_OUT") is { Length: > 0 } to)
                File.WriteAllText(Path.Combine(to, $"{number:D2}-{mode}.json"), JsonSerializer.Serialize(new { number, name, snapshot = mode, rounds = Rounds, attempts = _all.Count, successful = ok, businessRefusals = rule, unexpected = odd.Length == 0 ? 0 : _all.Count - ok - rule,
                    refusals = _all.Where(x => x.Status >= 300).GroupBy(x => x.Code).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()), deadlocks, averageMs = Math.Round(ms.DefaultIfEmpty().Average(), 1), p95Ms = Math.Round(At(.95), 1), longestMs = Math.Round(At(1), 1), final = Final }));
            Assert.True(odd.Length == 0, $"{number}. {name}: {string.Join("; ", odd)}"); Assert.Equal((number, 0), (number, deadlocks));
        }
    }

    /// <summary>One database, one floor, and the count of deadlocks this database's requests met.</summary>
    private sealed class Race(RegisterTests t, Floor f, DateOnly d, string mode)
    {
        public Floor F => f; public DateOnly D => d; public string Mode => mode;
        private Task<int> Sql(string sql, params (string, object)[] p) => SqlFixture.Scalar<int>(t.F.MasterCs, sql, p);
        public async Task Case(int number, string name, string[] expected, Func<Evidence, Task> work)
        {
            // the server names the database in every deadlock report; only this test's own database counts
            const string dead = "SELECT COUNT(*) FROM (SELECT CAST(t.target_data AS xml) x FROM sys.dm_xe_session_targets t JOIN sys.dm_xe_sessions s ON s.address = t.event_session_address WHERE s.name = N'system_health' AND t.target_name = N'ring_buffer') r CROSS APPLY r.x.nodes('//event[@name=\"xml_deadlock_report\"]') e(n) WHERE CAST(e.n.query('.') AS nvarchar(max)) LIKE N'%' + DB_NAME() + N'%'";
            // R128: that report is written some seconds after the deadlock itself (up to two minutes), so its number alone could still say 0.
            // The server's own counter moves at once; when it moved, the report is waited for before the case is judged.
            const string total = "SELECT CAST(MAX(cntr_value) AS int) FROM sys.dm_os_performance_counters WHERE counter_name LIKE N'Number of Deadlocks/sec%' AND instance_name LIKE N'[_]Total%'";
            var (before, met) = (await Sql(dead), await Sql(total)); var e = new Evidence(number, name, expected);
            await work(e); await AuditAsync(number); var clock = Stopwatch.StartNew(); var now = await Sql(dead);
            if (await Sql(total) > met) while (now == before && clock.Elapsed < TimeSpan.FromSeconds(130)) { await Task.Delay(1000, TestContext.Current.CancellationToken); now = await Sql(dead); }
            e.Done(mode, now - before);
        }

        /// <summary>Until every one of the others has finished or stands in a queue of the server: no fixed wait.</summary>
        public async Task Blocked(params Task[] others)
        {
            for (var i = 0; i < 400; i++)
            {
                var left = others.Count(o => !o.IsCompleted); if (left == 0) return;
                if (await SqlFixture.Scalar<int>(t.F.MasterCs, "SELECT COUNT(DISTINCT request_session_id) FROM sys.dm_tran_locks WHERE request_status IN (N'WAIT', N'CONVERT') AND resource_database_id = DB_ID()") >= left) return;
                await Task.Delay(10);
            }
        }

        /// <summary>The others act while the decision has made its checks and is about to be written.</summary>
        public async Task<Res> AtWrite(Evidence e, string who, Func<Task<Res>> decide, List<Task<Res>> answers, params (string Who, Func<Task<Res>> Work)[] others)
        {
            e.Rounds++; var hook = f.App.Services.GetRequiredService<RegisterReadHook>();
            hook.BeforeDecisionWrite = async () => { hook.BeforeDecisionWrite = null; var now = others.Select(o => Task.Run(() => e.Run(o.Who, o.Work))).ToArray(); answers.AddRange(now); await Blocked(now); };
            try { var r = await e.Run(who, decide); Assert.Equal(others.Length, answers.Count); await Task.WhenAll(answers); return r; } finally { hook.BeforeDecisionWrite = null; }
        }

        /// <summary>The record against itself, whatever just happened: versions, statuses, signatures, HOLD links and the figures reported.</summary>
        private async Task AuditAsync(int number)
        {
            foreach (var (what, sql) in new[]
            {
                ("a version is missing", "SELECT COUNT(*) FROM qa.RegisterSubmissions s WHERE s.CurrentVersion <> (SELECT COUNT(*) FROM qa.RegisterVersions v WHERE v.SubmissionId = s.SubmissionId)"),
                ("approved without exactly one signature", "SELECT COUNT(*) FROM qa.RegisterSubmissions s WHERE s.Status = N'Approved' AND 1 <> (SELECT COUNT(*) FROM qa.RegisterDecisions x WHERE x.SubmissionId = s.SubmissionId AND x.Decision = N'Approve' AND x.VersionNo = s.ApprovedVersion AND x.DecidedBy = s.ApprovedBy AND x.Signature = s.Signature)"),
                ("a signature without its approval", "SELECT COUNT(*) FROM qa.RegisterDecisions x JOIN qa.RegisterSubmissions s ON s.SubmissionId = x.SubmissionId WHERE x.Decision = N'Approve' AND s.Status <> N'Approved'"),
                ("verified without a verification", "SELECT COUNT(*) FROM qa.RegisterSubmissions s WHERE s.Status = N'Verified' AND NOT EXISTS (SELECT 1 FROM qa.RegisterDecisions x WHERE x.SubmissionId = s.SubmissionId AND x.Decision = N'Verify' AND x.VersionNo = s.CurrentVersion)"),
                ("one version decided twice the same way", "SELECT COUNT(*) FROM (SELECT 1 n FROM qa.RegisterDecisions GROUP BY SubmissionId, VersionNo, Decision HAVING COUNT(*) > 1) z"),
                ("two results for one rework", "SELECT COUNT(*) FROM (SELECT 1 n FROM qa.RegisterDecisions WHERE Decision LIKE N'Rework%' GROUP BY SubmissionId, VersionNo HAVING COUNT(*) > 1) z"),
                ("a closed HOLD without its rejection", "SELECT COUNT(*) FROM qa.RegisterIssue i WHERE i.FinishedAt IS NOT NULL AND NOT EXISTS (SELECT 1 FROM qa.RegisterSubmissions s WHERE s.SubmissionId = i.BookingId AND s.Kind = N'Rejection' AND s.Status = N'Approved')"),
                ("a HOLD left open after its rejection was approved", "SELECT COUNT(*) FROM qa.RegisterIssue i JOIN qa.RegisterVersions v ON v.VersionNo = 1 AND UPPER(JSON_VALUE(v.Payload, '$.holdTag')) = UPPER(i.Ref) JOIN qa.RegisterSubmissions s ON s.SubmissionId = v.SubmissionId AND s.AmendsSubmissionId IS NULL AND s.Status = N'Approved' WHERE i.Issue = 8 AND i.FinishedAt IS NULL"),
                ("two first bookings of one HOLD", "SELECT COUNT(*) FROM (SELECT 1 n FROM qa.RegisterSubmissions s JOIN qa.RegisterVersions v ON v.SubmissionId = s.SubmissionId AND v.VersionNo = 1 WHERE s.AmendsSubmissionId IS NULL AND JSON_VALUE(v.Payload, '$.holdTag') IS NOT NULL GROUP BY UPPER(JSON_VALUE(v.Payload, '$.holdTag')) HAVING COUNT(*) > 1) z"),
                ("a HOLD closed without one audit line", "SELECT COUNT(*) FROM qa.RegisterIssue i WHERE i.FinishedAt IS NOT NULL AND 1 <> (SELECT COUNT(*) FROM qa.AuditLog a WHERE a.EntityId = CONVERT(nvarchar(36), i.Id) AND a.Action IN (N'REGISTER_HOLD_CLOSED_ON_APPROVAL', N'REGISTER_HOLD_FINISHED'))"),
            }) Assert.Equal((number, what, 0), (number, what, await Sql(sql)));
            // the figure in force, worked out here from the stored rows alone: the latest approved entry of each chain, nothing for a reversal
            var own = await Sql("""
                WITH chain AS (SELECT SubmissionId, SubmissionId root FROM qa.RegisterSubmissions WHERE AmendsSubmissionId IS NULL AND Kind = N'Rejection'
                    UNION ALL SELECT s.SubmissionId, c.root FROM qa.RegisterSubmissions s JOIN chain c ON s.AmendsSubmissionId = c.SubmissionId),
                last AS (SELECT c.root, s.IsReversal, v.Payload, ROW_NUMBER() OVER (PARTITION BY c.root ORDER BY x.Id DESC) n FROM chain c JOIN qa.RegisterSubmissions s ON s.SubmissionId = c.SubmissionId AND s.Status = N'Approved' AND s.ProductionDate = @d
                    JOIN qa.RegisterDecisions x ON x.SubmissionId = s.SubmissionId AND x.Decision = N'Approve' JOIN qa.RegisterVersions v ON v.SubmissionId = s.SubmissionId AND v.VersionNo = s.ApprovedVersion)
                SELECT COALESCE(SUM(CASE WHEN IsReversal = 1 THEN 0 ELSE CAST(JSON_VALUE(Payload, '$.quantity') AS int) END), 0) FROM last WHERE n = 1
                """, ("@d", d.ToDateTime(TimeOnly.MinValue)));
            var shown = Figures(await Get(f.Pqm, $"/api/register/reports/morning?date={d:yyyy-MM-dd}")).GetProperty("rejectedApproved").GetInt32();
            Assert.Equal((number, "rejections in force", own), (number, "rejections in force", shown));
        }
    }

    private static readonly string[] Decided = ["already_decided", "decided_meanwhile", "stale_version", "not_verified", "group_refused", "group_changed"];

    private async Task Races(bool snapshot, string tag, DateOnly d, Func<RegisterTests, Race, Task> work, IDictionary<string, string?>? extra = null, string? script = null)
    {
        await using var own = new SqlFixture { Rcsi = snapshot }; await own.InitializeAsync(); if (script is not null) await SqlFixture.RunScripts(own.MasterCs, script);
        Assert.Equal(snapshot, await SqlFixture.Scalar<bool>(own.MasterCs, "SELECT is_read_committed_snapshot_on FROM sys.databases WHERE database_id = DB_ID()"));
        var t = new RegisterTests(own); await using var f = await t.FloorAsync(d, tag, 2, true, extra ?? Trial100());
        f.Clock.Now = new DateTimeOffset(d.ToDateTime(new TimeOnly(6, 0)), TimeSpan.Zero); await work(t, new Race(t, f, d, snapshot ? "on" : "off"));
    }

    private static RegisterPayload FailOf(Floor f, DateOnly d, string wheel, string result = "Fail") => new() { MachineId = f.M1, WheelId = wheel, CastingDate = d.AddDays(-1), LeakResult = result };
    private static RegisterPayload MrOf(Floor f, DateOnly d) => Rej(f.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: f.Model, die: f.Die1) with { CastingDate = d, CastingShift = "A",
        DetectedLocal = $"{d:yyyy-MM-dd}T11:30", DetectionShift = "A", DetectionSource = "tablet", DeviceCapturedAt = ProductionRules.UtcStamp(f.Clock.Now.UtcDateTime) };

    /// <summary>A wheel on HOLD, confirmed by the Quality Manager, and the rejection that belongs to it.</summary>
    private static async Task<(Guid Hold, RegisterPayload Reject)> HeldAsync(Floor f, DateOnly d, string tag)
    {
        var hold = Guid.NewGuid(); const string path = "/api/register/issues";
        Is(HttpStatusCode.OK, null, await Post(f.OpM, path, new { id = hold, station = "MC-LINE", date = d, shift = "A", issue = 8, modelId = f.Model, @ref = tag }), "hold");
        Is(HttpStatusCode.OK, null, await Post(f.SupA, $"{path}/{hold}/resolve", new { cavity = "S1" }), "confirm");
        var at = (await Post(f.OpM, path + "/confirmation", new { station = "MC-LINE", tag })).Body.GetProperty("resolved").GetString();
        return (hold, MrOf(f, d) with { DetectionSource = "hold", DeviceCapturedAt = at, HoldTag = tag });
    }

    /// <summary>One entry sent twice at the same moment: both copies are told that it is stored, or both are refused.</summary>
    private static void SameAnswer(Res a, Res b) => Assert.True((int)a.Status < 300 == (int)b.Status < 300, $"one entry, two answers: {a} / {b}");

    // 1-9: one wheel, one HOLD, and a decision beside people who save
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R127_W10_wheels_holds_and_decisions_beside_people_saving(bool snapshot) => Races(snapshot, "R127A", new(2036, 11, 5), async (t, r) =>
    {
        var (f, d) = (r.F, r.D); Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start");
        var two = await t.MakerAsync(f, d, "MC-LINE"); var three = await t.MakerAsync(f, d, "MC-LINE"); HttpClient[] tests = [await t.MakerAsync(f, d, "LEAK"), await t.MakerAsync(f, d, "LEAK"), await t.MakerAsync(f, d, "LEAK")];
        var rework = R76Fault(f.Model, 1); var n = 0;
        Func<Task<Res>> Save(HttpClient who, string kind, RegisterPayload p, Guid? id = null) => () => Submit(who, kind == RegisterKinds.LeakTest ? "LEAK" : "MC-LINE", d, "A", kind, p, id: id);
        Task<int> Wheels(string w) => SqlFixture.Scalar<int>(t.F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions s JOIN qa.RegisterVersions v ON v.SubmissionId = s.SubmissionId AND v.VersionNo = s.CurrentVersion WHERE s.AmendsSubmissionId IS NULL AND JSON_VALUE(v.Payload, '$.wheelId') = @w", ("@w", w));

        await r.Case(1, "Several makers save the same wheel", ["leak_retest", "leak_duplicate"], async e =>
        {
            for (var k = 0; k < 8; k++)
            {
                var w = $"SYN-127-1{k:D2}"; var once = Guid.NewGuid();
                var a = await e.Together(("maker 1", Save(tests[0], RegisterKinds.LeakTest, FailOf(f, d, w), once)), ("maker 1 presses twice", Save(tests[0], RegisterKinds.LeakTest, FailOf(f, d, w), once)), ("maker 2", Save(tests[1], RegisterKinds.LeakTest, FailOf(f, d, w))), ("maker 3", Save(tests[2], RegisterKinds.LeakTest, FailOf(f, d, w))));
                Assert.Equal((1, 1), (a.Count(x => x.Status == HttpStatusCode.Created), await Wheels(w))); SameAnswer(a[0], a[1]);
            }
            // forced: one entry is stored while a second copy of it stands at the wheel's lock
            var twice = Guid.NewGuid(); var hook = f.App.Services.GetRequiredService<RegisterReadHook>(); Task<Res>? copy = null; e.Rounds++;
            hook.BeforeWheelLock = async () => { hook.BeforeWheelLock = null; copy = Task.Run(() => e.Run("second copy", Save(tests[0], RegisterKinds.LeakTest, FailOf(f, d, "SYN-127-1T"), twice))); await r.Blocked(copy); };
            Is(HttpStatusCode.Created, null, await e.Run("first copy", Save(tests[0], RegisterKinds.LeakTest, FailOf(f, d, "SYN-127-1T"), twice)), "first copy"); Is(HttpStatusCode.OK, null, await copy!, "second copy");
            e.Final = "9 wheels, 9 records";
        });
        await r.Case(2, "Several makers claim the same HOLD", ["hold_mismatch"], async e =>
        {
            for (var k = 0; k < 6; k++)
            {
                var (_, p) = await HeldAsync(f, d, $"SYN-127-2{k:D2}"); var once = Guid.NewGuid();
                var a = await e.Together(("maker 1", Save(f.OpM, RegisterKinds.Rejection, p, once)), ("maker 1 presses twice", Save(f.OpM, RegisterKinds.Rejection, p, once)), ("maker 2", Save(two, RegisterKinds.Rejection, p with { HoldTag = p.HoldTag!.ToLowerInvariant() })), ("maker 3", Save(three, RegisterKinds.Rejection, p)));
                Assert.Equal(1, a.Count(x => x.Status == HttpStatusCode.Created)); SameAnswer(a[0], a[1]);
            }
            e.Final = "6 HOLDs, one rejection each";
        });
        await r.Case(3, "Two Quality Managers confirm one HOLD", [""], async e =>
        {
            for (var k = 0; k < 8; k++)
            {
                var hold = Guid.NewGuid(); const string path = "/api/register/issues";
                Is(HttpStatusCode.OK, null, await Post(f.OpM, path, new { id = hold, station = "MC-LINE", date = d, shift = "A", issue = 8, modelId = f.Model, @ref = $"SYN-127-3{k:D2}" }), "hold");
                var a = await e.Together(("manager 1", () => Post(f.SupA, $"{path}/{hold}/resolve", new { cavity = "S1" })), ("manager 2", () => Post(f.SupB, $"{path}/{hold}/resolve", new { cavity = "S2" })));
                Assert.Equal(1, a.Count(x => x.Status == HttpStatusCode.OK)); Assert.Equal(HttpStatusCode.Conflict, a.Single(x => x.Status != HttpStatusCode.OK).Status);
                Assert.Equal(a[0].Status == HttpStatusCode.OK ? "S1" : "S2", await SqlFixture.Scalar<string>(t.F.MasterCs, "SELECT Cavity FROM qa.RegisterIssue WHERE Id = @id", ("@id", hold)));
            }
            e.Final = "8 HOLDs, one cavity each";
        });

        // the approver is at the last step when four people save: a rework, a rejection, a leak test, and whatever touches the same record
        async Task Beside(int number, string name, string[] expected, int rounds, Func<Task<(Func<Task<Res>> Decide, (string, Func<Task<Res>>)? Rival, Action<Res[]>? Check)>> prepare, string final) => await r.Case(number, name, expected, async e =>
        {
            for (var k = 0; k < rounds; k++)
            {
                var (decide, rival, check) = await prepare(); var answers = new List<Task<Res>>();
                (string, Func<Task<Res>>)[] people = [("saves a rework", Save(f.OpM, RegisterKinds.Rework, rework)), ("saves a rejection", Save(two, RegisterKinds.Rejection, MrOf(f, d))), ("saves a leak test", Save(tests[0], RegisterKinds.LeakTest, FailOf(f, d, $"SYN-127-X{n++:D4}"))), .. rival is { } x ? new[] { x } : []];
                Is(HttpStatusCode.OK, null, await r.AtWrite(e, "approver", decide, answers, people), name);
                var got = answers.Select(a => a.Result).ToArray(); Assert.All(got.Take(3), a => Is(HttpStatusCode.Created, null, a, name)); check?.Invoke(got);
            }
            e.Final = final;
        });
        await Beside(4, "Approving a changed leak test while makers save", ["leak_retest"], 5, async () =>
        {
            string a = $"SYN-127-4A{n++:D3}", b = $"SYN-127-4B{n++:D3}"; var change = await Change(f.SupA, "LEAK", d, RegisterKinds.LeakTest, FailOf(f, d, b), await t.Posted(f, tests[0], "LEAK", d, RegisterKinds.LeakTest, FailOf(f, d, a)));
            return (() => Decide(f.Pqm, change, 1, Decisions.Approve), ("tests the same wheel again", Save(tests[1], RegisterKinds.LeakTest, FailOf(f, d, b, "Pass"))), x => Is(HttpStatusCode.BadRequest, "leak_retest", x[3], "no retest"));
        }, "5 changes in force; no wheel tested again after its FAIL");
        await Beside(5, "Approving a changed HOLD rejection while makers save", ["hold_mismatch"], 5, async () =>
        {
            var (_, p) = await HeldAsync(f, d, $"SYN-127-5{n++:D3}"); var change = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rejection, p with { Remarks = "checked" }, await t.Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, p));
            return (() => Decide(f.Pqm, change, 1, Decisions.Approve), ("books the same HOLD", Save(three, RegisterKinds.Rejection, p)), x => Is(HttpStatusCode.Conflict, "hold_mismatch", x[3], "second booking"));
        }, "5 HOLDs closed, one rejection each");
        await Beside(6, "Approving a changed rework while makers save", [], 5, async () =>
        {
            var change = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rework, rework with { Remarks = "checked" }, await t.Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rework, rework));
            return (() => Decide(f.Pqm, change, 1, Decisions.Approve), null, null);
        }, "5 changes in force");
        foreach (var (number, word) in new[] { (7, Decisions.ReworkPass), (8, Decisions.ReworkFail) })
            await Beside(number, $"Recording {(number == 7 ? "PASS" : "FAIL")} while makers save", [], 5, async () =>
            {
                var booked = await t.Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rework, rework); return (() => Result(f.SupA, booked, word, null), null, null);
            }, "5 results");
        await r.Case(9, "PASS and FAIL recorded at the same moment", ["outcome_recorded"], async e =>
        {
            for (var k = 0; k < 8; k++)
            {
                var booked = await t.Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rework, rework);
                var a = await e.Together(("PASS", () => Result(f.SupA, booked, Decisions.ReworkPass, null)), ("FAIL", () => Result(f.SupB, booked, Decisions.ReworkFail, null)));
                Assert.Equal(1, a.Count(x => x.Status == HttpStatusCode.OK));
                Assert.Equal(a[0].Status == HttpStatusCode.OK ? Decisions.ReworkPass : Decisions.ReworkFail, await SqlFixture.Scalar<string>(t.F.MasterCs, "SELECT MAX(Decision) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision LIKE N'Rework%'", ("@id", booked)));
            }
            e.Final = "8 rework bookings, one result each";
        });
    });

    // 10-15 and 17: selections, two approvers, a reversal, HOLD closure and a repeated request
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R127_W10_selections_approvers_reversals_and_repeats(bool snapshot) => Races(snapshot, "R127B", new(2036, 11, 10), async (t, r) =>
    {
        var (f, d) = (r.F, r.D); Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var two = await t.MakerAsync(f, d, "MC-LINE"); var tester = await t.MakerAsync(f, d, "LEAK");
        var u = await t.F.CreateUserAsync("PlantQualityManager", "GDC", "CNC"); var hod2 = t.ClientFor(f.App, await t.F.LoginAsync(u.Username, u.Password)); var rework = R76Fault(f.Model, 1); var n = 0;
        Func<Task<Res>> Group(HttpClient who, string word, IEnumerable<Guid> ids) { var id = Guid.NewGuid(); return () => Post(who, "/api/register/decisions/group", new GroupDecideRequest(id, word, ids.Select(x => new GroupItem(x, 1)).ToList(), null)); }
        async Task<Guid[]> Five(bool verified) { var ids = new Guid[5]; for (var i = 0; i < 5; i++) { ids[i] = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, MrOf(f, d)); if (verified) Is(HttpStatusCode.OK, null, await Decide(f.SupA, ids[i], 1, Decisions.Verify), "verify"); } return ids; }
        Task<int> Approvals(Guid id) => t.Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision = N'Approve'", id);

        foreach (var (number, word) in new[] { (10, Decisions.Verify), (11, Decisions.Approve) })
            await r.Case(number, $"{(number == 10 ? "Verifying" : "Approving")} a selection while makers save", [], async e =>
            {
                for (var k = 0; k < 6; k++)
                {
                    var ids = await Five(number == 11);
                    var a = await e.Together(("selection", Group(number == 10 ? f.SupA : f.Pqm, word, ids)), ("saves a rejection", () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, MrOf(f, d))), ("saves a rework", () => Submit(two, "MC-LINE", d, "A", RegisterKinds.Rework, rework)),
                        ("saves a leak test", () => Submit(tester, "LEAK", d, "A", RegisterKinds.LeakTest, FailOf(f, d, $"SYN-127-G{n++:D3}"))));
                    Assert.All(a, x => Assert.True((int)x.Status < 300, x.ToString()));
                }
                e.Final = "30 entries decided, 18 entries saved";
            });
        await r.Case(12, "One entry approved alone and in a selection", Decided, async e =>
        {
            int whole = 0, alone = 0;
            for (var k = 0; k < 8; k++)
            {
                var ids = await Five(true); var group = Group(f.Pqm, Decisions.Approve, ids); Res[] a; var answers = new List<Task<Res>>();
                if (k % 2 == 0) a = await e.Together(("selection", group), ("alone", () => Decide(hod2, ids[2], 1, Decisions.Approve)));
                else { var one = await r.AtWrite(e, "alone", () => Decide(hod2, ids[2], 1, Decisions.Approve), answers, ("selection", group)); a = [answers[0].Result, one]; }
                // a selection is decided whole or not at all, and the entry carries one signature either way
                var signed = new int[5]; for (var i = 0; i < 5; i++) signed[i] = await Approvals(ids[i]); Assert.Equal(1, signed[2]); var rest = signed.Where((_, i) => i != 2).Distinct().Single();
                Assert.Equal(a[0].Status == HttpStatusCode.OK ? 1 : 0, rest); if (rest == 1) whole++; else alone++; Assert.True(a.Any(x => x.Status == HttpStatusCode.OK));
            }
            e.Final = $"8 times one signature; selection first {whole}, alone first {alone}";
        });
        await r.Case(13, "A reversal approved while a change is approved", ["approval_reversed_since"], async e =>
        {
            int back = 0, kept = 0;
            for (var k = 0; k < 6; k++)
            {
                var root = await t.Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Rejection, MrOf(f, d)); var change = await Change(f.SupA, "MC-LINE", d, RegisterKinds.Rejection, MrOf(f, d) with { Remarks = "checked" }, root); var undo = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Rejection, new(), root, true);
                var (first, second) = k % 2 == 0 ? (change, undo) : (undo, change); var answers = new List<Task<Res>>();
                Is(HttpStatusCode.OK, null, await r.AtWrite(e, "first approver", () => Decide(f.Pqm, first, 1, Decisions.Approve), answers, ("second approver", () => Decide(hod2, second, 1, Decisions.Approve))), "first");
                if (first == undo)
                {
                    Is(HttpStatusCode.Conflict, "approval_reversed_since", answers[0].Result, "stale change");
                    Assert.Equal(0, await Approvals(change));
                    kept++;
                }
                else
                {
                    Is(HttpStatusCode.OK, null, answers[0].Result, "reversal after change");
                    Assert.Equal(1, await Approvals(change));
                    back++;
                }
                Assert.Equal(1, await Approvals(undo));
            }
            e.Final = $"6 reversals; change approved first {back}, stale change refused {kept}";
        });
        await r.Case(14, "The final approval given twice", Decided, async e =>
        {
            for (var k = 0; k < 8; k++)
            {
                var id = (await Five(true))[0]; var a = await e.Together(("approver 1", () => Decide(f.Pqm, id, 1, Decisions.Approve)), ("approver 1 presses twice", () => Decide(f.Pqm, id, 1, Decisions.Approve)), ("approver 2", () => Decide(hod2, id, 1, Decisions.Approve)));
                Assert.Equal((1, 1), (a.Count(x => x.Status == HttpStatusCode.OK), await Approvals(id)));
            }
            e.Final = "8 entries, one signature each";
        });
        await r.Case(15, "A HOLD closed by approval while others close or book it", [.. Decided, "hold_mismatch", ""], async e =>
        {
            for (var k = 0; k < 8; k++)
            {
                var (hold, p) = await HeldAsync(f, d, $"SYN-127-F{k:D2}"); var booked = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, p); Is(HttpStatusCode.OK, null, await Decide(f.SupA, booked, 1, Decisions.Verify), "verify");
                var a = await e.Together(("approver 1", () => Decide(f.Pqm, booked, 1, Decisions.Approve)), ("approver 2", () => Decide(hod2, booked, 1, Decisions.Approve)), ("closes by hand", () => Post(f.SupA, $"/api/register/issues/{hold}/finish", new { bookingId = booked, effectiveId = booked, effectiveVersion = 1 })),
                    ("books it again", () => Submit(two, "MC-LINE", d, "A", RegisterKinds.Rejection, p)));
                Assert.Equal(1, a.Take(2).Count(x => x.Status == HttpStatusCode.OK)); Assert.NotEqual(HttpStatusCode.Created, a[3].Status);
                Assert.Equal(1, await t.Count("SELECT COUNT(*) FROM qa.RegisterIssue WHERE Id = @id AND FinishedAt IS NOT NULL", hold));
            }
            e.Final = "8 HOLDs closed once, one rejection each";
        });
        await r.Case(17, "A rebooking sent again after the answer was lost", ["rebook_differs", "rebooked_elsewhere", "already_rebooked", "not_rebookable", "decided_meanwhile"], async e =>
        {
            for (var k = 0; k < 6; k++)
            {
                var old = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rework, rework); Is(HttpStatusCode.OK, null, await DecideWhy(f.SupA, old, 1, Decisions.Return, ReturnReasons.WrongDateShift, "SYN shift"), "return"); var id = Guid.NewGuid();
                Func<Task<Res>> Again(Guid to) => () => Rebook(f.OpM, old, 1, "MC-LINE", d.AddDays(-1), "A", rework, to);
                var a = await e.Together(("first copy", Again(id)), ("second copy", Again(id)), ("third copy", Again(id)), ("another number", Again(Guid.NewGuid()))); Assert.Contains(a, x => x.Status == HttpStatusCode.OK);
                var to = await SqlFixture.Scalar<Guid>(t.F.MasterCs, "SELECT DuplicateOf FROM qa.RegisterDecisions WHERE SubmissionId = @id AND Decision = N'Void'", ("@id", old));
                Is(HttpStatusCode.OK, null, await e.Run("later copy", Again(to)), "later copy"); Assert.Equal(1, await t.Count("SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE Reason LIKE N'Rebooked from entry ' + CONVERT(nvarchar(36), @id) + N'%'", old));
            }
            e.Final = "6 rebookings, one new entry each";
        });
    });

    // 16: the month becomes final while each kind of request stands in a queue
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R127_W10_the_month_becomes_final_while_a_request_waits(bool snapshot) => Races(snapshot, "R127C", new(2036, 8, 30), async (t, r) =>
    {
        var (f, d) = (r.F, r.D); DateTimeOffset open = f.Clock.Now, late = new(2036, 9, 3, 9, 0, 0, TimeSpan.Zero); var rework = R76Fault(f.Model, 1);
        Is(HttpStatusCode.OK, null, await Start(f.OpM, "MC-LINE", d, "A", f.M1), "start"); var tester = await t.MakerAsync(f, d, "LEAK"); var shift = $"qr-register-shift:{f.Cnc}:{d:yyyy-MM-dd}:A";
        await r.Case(16, "The month becomes final while a request waits for a lock", ["month_final", "month_closed"], async e =>
        {
            // somebody else holds what the request needs; the clock passes the end of the HOD's two days; then the other lets go
            async Task Wait(string what, string resource, Func<Task<Res>> send, Func<Task<int>> stored)
            {
                f.Clock.Now = open; e.Rounds++; var before = await stored(); await using var other = new SqlConnection(t.F.MasterCs); await other.OpenAsync(TestContext.Current.CancellationToken);
                await SqlFixture.Exec(other, $"BEGIN TRANSACTION; EXEC sys.sp_getapplock @Resource = N'{resource}', @LockMode = N'Exclusive', @LockOwner = N'Transaction';");
                var waiting = Task.Run(() => e.Run(what, send)); await r.Blocked(waiting); Assert.False(waiting.IsCompleted, what + " did not wait"); f.Clock.Now = late;
                await SqlFixture.Exec(other, "COMMIT;"); var got = await waiting; Assert.True(got.Status == HttpStatusCode.Forbidden && got.Code is "month_final" or "month_closed", $"{what}: {got}"); Assert.Equal((what, before), (what, await stored())); f.Clock.Now = open;
            }
            Func<Task<int>> Decisions1(Guid id) => () => t.Count("SELECT COUNT(*) FROM qa.RegisterDecisions WHERE SubmissionId = @id", id); Func<Task<int>> All = () => SqlFixture.Scalar<int>(t.F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterVersions");
            foreach (var (what, station, kind, booked, changed) in new (string, string, string, RegisterPayload, RegisterPayload)[] { ("changed rework", "MC-LINE", RegisterKinds.Rework, rework, rework with { Remarks = "checked" }), ("changed rejection", "MC-LINE", RegisterKinds.Rejection, MrOf(f, d), MrOf(f, d) with { Remarks = "checked" }),
                ("changed leak test", "LEAK", RegisterKinds.LeakTest, FailOf(f, d, "SYN-127-MA"), FailOf(f, d, "SYN-127-MB")) })
                foreach (var undo in new[] { false, true })
                {
                    var p = kind == RegisterKinds.LeakTest && undo ? FailOf(f, d, "SYN-127-MC") : booked; var root = await t.Posted(f, station == "LEAK" ? tester : f.OpM, station, d, kind, p); var id = await Change(f.SupB, station, d, kind, changed, root, undo);
                    await Wait((undo ? "reversal, " : "") + what, RegisterService.ChainKey(root), () => Decide(f.Pqm, id, 1, Decisions.Approve), Decisions1(id));
                }
            var count = await t.Posted(f, f.OpM, "MC-LINE", d, RegisterKinds.Production, Prod(f.M1, 200, f.Model) with { GrossMachining = true }); var more = await Change(f.SupB, "MC-LINE", d, RegisterKinds.Production, Prod(f.M1, 210, f.Model) with { GrossMachining = true }, count);
            await Wait("changed production", shift, () => Decide(f.Pqm, more, 1, Decisions.Approve), Decisions1(more));
            await Wait("new rework", shift, () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rework, rework), All);
            await Wait("new rejection", shift, () => Submit(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rejection, MrOf(f, d)), All);
            await Wait("new leak test", shift, () => Submit(tester, "LEAK", d, "A", RegisterKinds.LeakTest, FailOf(f, d, "SYN-127-MD")), All);
            await Wait("the HOD's own change", shift, () => Submit(f.Pqm, "MC-LINE", d, "A", RegisterKinds.Production, Prod(f.M1, 220, f.Model) with { GrossMachining = true }, amends: count, reason: "SYN late"), All);
            var fix = await Punch(f.OpM, "MC-LINE", d, "A", RegisterKinds.Rework, rework);
            await Wait("a correction", shift, async () => await Read(await f.OpM.PostAsJsonAsync($"/api/register/submissions/{fix}/versions", new CorrectRequest(1, R76Fault(f.Model, 2), "SYN fault"))), All);
            Is(HttpStatusCode.OK, null, await DecideWhy(f.SupA, fix, 1, Decisions.Return, ReturnReasons.WrongDateShift, "SYN day"), "return");
            await Wait("a rebooking", $"qr-register-shift:{f.Cnc}:{d.AddDays(-1):yyyy-MM-dd}:A", () => Rebook(f.OpM, fix, 1, "MC-LINE", d.AddDays(-1), "A", rework, Guid.NewGuid()), All);
            e.Final = $"{e.Rounds} requests refused, nothing stored";
        });
    }, new Dictionary<string, string?>(Trial100()) { ["Register:MonthEndLockDays"] = "0", ["Register:MonthEndHodDays"] = "2" });

    // 18: an entry kept on the tablet arrives after the shift was closed
    [Theory] [InlineData(true)] [InlineData(false)]
    public Task R127_W10_a_kept_entry_arrives_after_the_shift_was_closed(bool snapshot) => Races(snapshot, "R127D", new(2036, 9, 15), async (t, r) =>
    {
        var (f, d) = (r.F, r.D); DateTimeOffset At(string utc) => DateTimeOffset.Parse("2036-09-15T" + utc + ":00Z", System.Globalization.CultureInfo.InvariantCulture); f.Clock.Now = At("12:00");
        RegisterPayload Of(DateTimeOffset at) => MrOf(f, d) with { CastingShift = "S1", DetectionShift = "S1", DetectedLocal = at.UtcDateTime.AddMinutes(330).ToString("yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture), DeviceCapturedAt = ProductionRules.UtcStamp(at.UtcDateTime) };
        var stint = (await Start(f.OpM, "MC-LINE", d, "S1", f.M1)).Body.GetProperty("id").GetGuid(); await Punch(f.OpM, "MC-LINE", d, "S1", RegisterKinds.Production, Prod(f.M1, 100, f.Model) with { GrossMachining = true }); await Punch(f.OpM, "MC-LINE", d, "S1", RegisterKinds.Rejection, Of(f.Clock.Now));
        await ReviewAndZeroAsync(f, f.OpM, "MC-LINE", f.Cnc, d, "S1", true); f.Clock.Now = At("12:35"); Is(HttpStatusCode.OK, null, await t.Close(f.OpM, f.Cnc, d, "S1", stint: stint), "maker's close");
        f.Clock.Now = At("12:40"); var close = await t.Close(f.Pqm, f.Cnc, d, "S1"); Assert.True(close.Body.GetProperty("status").GetString() == ShiftCloseStatus.Closed, close.ToString()); f.Clock.Now = At("14:30");
        await r.Case(18, "A kept entry arrives after the shift was closed", ["detection_time"], async e =>
        {
            for (var k = 0; k < 8; k++)
            {
                var saved = At("12:10").AddMinutes(k); var id = Guid.NewGuid(); Func<Task<Res>> Send(DateTimeOffset at, Guid key, bool kept = true) => () => Submit(f.OpM, "MC-LINE", d, "S1", RegisterKinds.Rejection, Of(at), key, stint: stint, queuedAt: kept ? at : null);
                var a = await e.Together(("kept entry", Send(saved, id)), ("kept entry, sent again", Send(saved, id)), ("kept entry, third copy", Send(saved, id)), ("not kept: a new entry now", Send(f.Clock.Now, Guid.NewGuid(), false)), ("kept after the close", Send(At("12:41"), Guid.NewGuid())));
                Assert.Equal(1, a.Count(x => x.Status == HttpStatusCode.Created)); Assert.All(a.Take(3), x => Assert.True((int)x.Status < 300, x.ToString())); Assert.All(a.Skip(3), x => Assert.True((int)x.Status >= 400, x.ToString()));
            }
            Assert.Equal(9, await SqlFixture.Scalar<int>(t.F.MasterCs, "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE Kind = N'Rejection' AND ShiftCode = N'S1'"));
            Assert.Equal(ShiftCloseStatus.Closed, await SqlFixture.Scalar<string>(t.F.MasterCs, "SELECT MAX(Status) FROM qa.ShiftCloses WHERE ShopId = @s", ("@s", f.Cnc))); e.Final = "8 entries stored once on their own shift; the shift stays closed";
        });
    }, script: "21_shifts_s1_s2_TEMPLATE");
}
