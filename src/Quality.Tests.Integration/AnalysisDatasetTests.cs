using System.Net;
using System.Net.Http.Json;
using Quality.Core.Analysis;

namespace Quality.Tests.Integration;

/// <summary>
/// Analysis release on SQL Server (db/18): a dataset is published whole, in one transaction under an app lock; concurrent publishers
/// based on the same revision cannot both win; a refused file leaves the current version; zero-row tables keep their metadata;
/// inspectors and supervisors outside the dataset's shops cannot read it. Synthetic data only.
/// </summary>
public sealed class AnalysisDatasetTests(SqlFixture f) : SqlTest(f)
{
    private static AnalysisBundle Bundle(string source, int rework) => new()
    {
        Source = source, PeriodFrom = new(2026, 11, 1), PeriodTo = new(2026, 11, 30), DataThrough = new(2026, 11, 27), ShopCodes = ["GDC", "CNC"],
        Register = [new RegisterDay { Date = new(2026, 11, 27), GdcProduction = 4540, WarmUp = 70, CastingDefects = 64, MachineSetting = 13, CrRegister = 134, MrRegister = 26,
            CramMachining = 3, CramPt = 2, CramFinal = 1 }],   // Astra, PR #13: a day needs a CRAM source too, or it is "Rejection data missing (CRAM)"
        Rework = Enumerable.Range(1, rework).Select(i => new ReworkRow { Date = new(2026, 11, i), Cause = "Welding", Operations = 1 }).ToList(),
    };

    [Fact]
    public async Task Publication_is_whole_atomic_and_refuses_a_stale_or_concurrent_publisher()
    {
        var admin = F.Client(await F.AdminTokenAsync());
        async Task<HttpResponseMessage> Post(AnalysisBundle b, bool dry, Guid? basedOn) => await admin.PostAsJsonAsync("/api/admin/analysis-datasets", new AnalysisPublishRequest(b, dry, basedOn));
        var dry = (await (await Post(Bundle("SYNTHETIC A", 0), true, null)).Content.ReadFromJsonAsync<AnalysisPublishResult>())!;
        var first = (await (await Post(Bundle("SYNTHETIC A", 0), false, dry.CurrentRevision)).Content.ReadFromJsonAsync<AnalysisPublishResult>())!;
        Assert.True(first.Published);
        var info = (await admin.GetFromJsonAsync<AnalysisDatasetInfoDto>("/api/analysis/dataset"))!;
        Assert.Equal((first.Revision!.Value, 0, new DateOnly(2026, 11, 30)), (info.Revision, info.TableRows["rework"], info.PeriodTo));   // zero rows, metadata kept

        // Two editors checked against "first" and publish at the same moment: exactly one wins, the other changes nothing.
        var race = await Task.WhenAll(Post(Bundle("SYNTHETIC B", 3), false, first.Revision), Post(Bundle("SYNTHETIC C", 0), false, first.Revision));
        Assert.Equal(new[] { HttpStatusCode.Conflict, HttpStatusCode.OK }, race.Select(r => r.StatusCode).OrderByDescending(s => (int)s).ToArray());
        var winner = race[0].IsSuccessStatusCode ? "SYNTHETIC B" : "SYNTHETIC C";
        info = (await admin.GetFromJsonAsync<AnalysisDatasetInfoDto>("/api/analysis/dataset"))!;
        Assert.Equal(winner, info.Source);
        Assert.Equal(winner == "SYNTHETIC B" ? 3 : 0, info.TableRows["rework"]);                    // never a mix of the two files
        Assert.Equal(1, await SqlFixture.Scalar<int>(F.MasterCs, "SELECT COUNT(*) FROM qa.AnalysisDatasets WHERE IsCurrent = 1"));

        // A refused file leaves the current version visible.
        var bad = Bundle("SYNTHETIC D", 0) with { Register = [new RegisterDay { Date = new(2026, 12, 2) }] };
        var refused = (await (await Post(bad, false, info.Revision)).Content.ReadFromJsonAsync<AnalysisPublishResult>())!;
        Assert.False(refused.Published); Assert.NotEmpty(refused.Problems);
        Assert.Equal(info.Revision, (await admin.GetFromJsonAsync<AnalysisDatasetInfoDto>("/api/analysis/dataset"))!.Revision);

        // Access: an inspector cannot read analysis; a supervisor needs every shop the dataset covers.
        var (_, iu, ip) = await F.CreateUserAsync("QualityInspector", "GDC", "CNC");
        var insp = F.Client(await F.LoginAsync(iu, ip));
        Assert.Equal(HttpStatusCode.Forbidden, (await insp.GetAsync("/api/analysis/reconciliation?date=2026-11-27")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await insp.PostAsJsonAsync("/api/admin/analysis-datasets", new AnalysisPublishRequest(Bundle("X", 0), false, null))).StatusCode);
        var (_, su, sp) = await F.CreateUserAsync("Supervisor", "GDC");
        Assert.Equal(HttpStatusCode.Forbidden, (await F.Client(await F.LoginAsync(su, sp)).GetAsync("/api/analysis/reconciliation?date=2026-11-27")).StatusCode);
        var (_, s2u, s2p) = await F.CreateUserAsync("Supervisor", "GDC", "CNC");
        var rec = await F.Client(await F.LoginAsync(s2u, s2p)).GetFromJsonAsync<ReconciliationDto>("/api/analysis/reconciliation?date=2026-11-27");
        Assert.Equal("Production day", rec!.DayLabel);
        Assert.Equal(26m, rec.Rows.Single(r => r.Key == "mr").Register);
        Assert.Equal((3m, 2m, 1m), (rec.Rows.Single(r => r.Key == "cram_machining").Register!.Value, rec.Rows.Single(r => r.Key == "cram_pt").Register!.Value, rec.Rows.Single(r => r.Key == "cram_final").Register!.Value));
    }
}
