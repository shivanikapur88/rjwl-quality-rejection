using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

public sealed partial class RegisterTests
{
    // Exercise publish() itself. Never reconstruct preview.json from a C# production signal.
    private static async Task<ProductionSignal[]> PublishR136Async(Assist a)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "tools/register/production_bridge.py")))
            root = root.Parent;
        Assert.NotNull(root);
        const string script = """
            import datetime as dt, sys
            from pathlib import Path
            from bridge_check import fixture
            from production_bridge import publish
            when=dt.datetime.fromisoformat(sys.argv[1])
            gdc,mc,model,die=map(int,sys.argv[2:6])
            doc=fixture(when)
            for section in ('inventory','machines'):
                doc[section]=[row for row in doc[section] if row['source'] in ('Monitor','VMC')]
            for cfg in doc['inventory']:
                casting=cfg['source']=='Monitor'
                cfg.update(machineId=gdc if casting else mc,until=doc['day'])
                cfg['pairs'][0]['modelId']=model
                if casting:
                    cfg['cell']='SYN-1'
                    cfg['pairs'][0]['dieId']=die
            doc['machines'][0]['cell']='SYN-1'
            doc['allocations']=doc['allocations'][:1]
            doc['allocations'][0].update(machineId=gdc,modelId=model,dieId=die,cell='SYN-1')
            publish(doc,Path(sys.argv[6]),when)
            """;
        var folder = Directory.CreateTempSubdirectory("r136-preview-");
        try
        {
            var options = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3",
                ["-B", "-c", script, a.T0.ToString("O", CultureInfo.InvariantCulture),
                 $"{a.F.G1}", $"{a.F.M1}", $"{a.F.Model}", $"{a.F.Die1}", folder.FullName])
            {
                WorkingDirectory = Path.Combine(root.FullName, "tools/register"),
                UseShellExecute = false, RedirectStandardError = true
            };
            using var child = Process.Start(options)!;
            var errors = child.StandardError.ReadToEndAsync();
            await child.WaitForExitAsync();
            Assert.True(child.ExitCode == 0, await errors);
            File.Copy(Path.Combine(folder.FullName, "preview.json"), a.File, overwrite: true);
            var rows = JsonSerializer.Deserialize<ProductionSignal[]>(File.ReadAllBytes(a.File), JsonSerializerOptions.Web)!;
            Assert.Equal(2, rows.Length);
            return rows;
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task R136_P6_real_bridge_file_through_preview_save_correction_approval_and_SQL()
    {
        await using var own = new SqlFixture();
        await own.InitializeAsync();
        await using var a = await AssistAsync("P6", own, twoDies: false);
        var rows = await PublishR136Async(a);
        var supervisor = await a.As("SupA");
        var hod = await a.As("Pqm");
        foreach (var casting in new[] { true, false })
        {
            var maker = casting ? a.Cast : a.Op;
            var station = casting ? "GDC-CAST" : "MC-LINE";
            var machine = casting ? a.F.G1 : a.F.M1;
            var stint = casting ? a.CastStint : a.Stint;
            var signal = Assert.Single(rows, x => x.MachineId == machine);
            Assert.Equal(casting ? "Monitor" : "VMC", signal.Origin);
            Assert.Equal(casting ? "GDC" : "VMC", signal.Source);
            Assert.Equal(casting ? "T-1" : null, signal.PhysicalTool);
            Assert.Equal(casting ? a.F.Die1 : (int?)null, signal.DieId);
            Assert.Equal(a.F.Model, signal.ModelId);
            Assert.Equal("Q1", signal.MappingRevision);
            Assert.Equal(200, signal.Actual);
            Assert.Equal(a.T0, signal.At);
            Assert.Matches("^[A-Fa-f0-9]{64}$", signal.Run);

            var (state, proof, body) = await a.Preview(maker, machine);
            Assert.Equal("current", state);
            Assert.False(string.IsNullOrWhiteSpace(proof));
            Assert.Equal(signal, body.GetProperty("signal").Deserialize<ProductionSignal>(JsonSerializerOptions.Web));
            var trace = a.Trace(signal, proof, used: true) with
            {
                Origin = signal.Origin, MappingRevision = signal.MappingRevision,
                PhysicalTool = signal.PhysicalTool, RunRef = signal.Run
            };
            var count = casting ? Prod(machine, 200, a.F.Model, a.F.Die1) with { CastingCell = "SYN-1" }
                                : Prod(machine, 200, a.F.Model) with { GrossMachining = true };
            Task<Res> Save(Guid number, SelectionTrace evidence) => Submit(maker, station, a.Day, a.Shift,
                "Production", count with { SelectionTrace = evidence }, number, stint: stint);

            async Task Refuse(SelectionTrace evidence)
            {
                var number = Guid.NewGuid();
                var result = await Save(number, evidence);
                Assert.Equal(HttpStatusCode.BadRequest, result.Status);
                Assert.Equal("machine_observation", result.Code);
                Assert.Equal(0, await SqlFixture.Scalar<int>(own.MasterCs,
                    "SELECT COUNT(*) FROM qa.RegisterSubmissions WHERE SubmissionId=@id", ("@id", number)));
            }
            await Refuse(trace with { Source = "LTM" });
            await Refuse(trace with { Origin = casting ? "V15" : "LTM" });
            await Refuse(trace with { MappingRevision = null });
            await Refuse(trace with { RunRef = new string('0', 64) });
            if (casting) await Refuse(trace with { PhysicalTool = "T-2" });

            var now = a.F.Clock.Now;
            try
            {
                a.F.Clock.Now = a.T0.AddMinutes(5).AddSeconds(1);
                var stale = await a.Preview(maker, machine);
                Assert.Equal("stale", stale.State);
                Assert.Null(stale.Proof);
                await Refuse(trace);
            }
            finally { a.F.Clock.Now = now; }

            var id = Guid.NewGuid();
            async Task CheckStored(int version)
            {
                var json = await SqlFixture.Scalar<string>(own.MasterCs,
                    "SELECT Payload FROM qa.RegisterVersions WHERE SubmissionId=@id AND VersionNo=@v",
                    ("@id", id), ("@v", version));
                Assert.DoesNotContain(proof!, json);
                var payload = JsonSerializer.Deserialize<RegisterPayload>(json, RegisterPayload.Json)!;
                Assert.Equal(version == 1 ? 200 : 199, payload.Produced);
                Assert.Equal(signal.DieId, payload.DieId);
                Assert.Equal(trace with { Proof = null, UsedCount = version == 1, Changed = version == 2 },
                    payload.SelectionTrace);
            }
            var saved = await Save(id, trace);
            Assert.True(saved.Status == HttpStatusCode.Created, saved.ToString());
            await CheckStored(1);
            var corrected = await Post(maker, $"/api/register/submissions/{id}/versions",
                new CorrectRequest(1, count with { Produced = 199, Remarks = "Synthetic recount" }, "Synthetic recount"));
            Assert.True(corrected.Status == HttpStatusCode.OK, corrected.ToString());
            await CheckStored(2);
            var verified = await Decide(supervisor, id, 2, Decisions.Verify);
            Assert.True(verified.Status == HttpStatusCode.OK, verified.ToString());
            var approved = await Decide(hod, id, 2, Decisions.Approve);
            Assert.True(approved.Status == HttpStatusCode.OK, approved.ToString());
            Assert.Equal(2, await SqlFixture.Scalar<int>(own.MasterCs,
                "SELECT ApprovedVersion FROM qa.RegisterSubmissions WHERE SubmissionId=@id", ("@id", id)));
            await CheckStored(1);
            await CheckStored(2);
            var approvedPayload = (await Stored(a, id)).GetProperty("approvedPayload")
                .Deserialize<RegisterPayload>(RegisterPayload.Json)!;
            Assert.Equal(trace with { Proof = null, UsedCount = false, Changed = true }, approvedPayload.SelectionTrace);
        }
    }
}
