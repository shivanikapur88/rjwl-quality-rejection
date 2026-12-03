using System.Reflection;
using System.Text.Json;
using Quality.Core.Abstractions;
using Quality.Core.Analysis;
using Quality.Core.Common;
using Quality.Core.Entities;
using Quality.Core.Services;

namespace Quality.Tests.Unit;

/// <summary>
/// Analysis release (pilot). Two kinds of checks: (1) the synthetic November-style fixture against the values its generator computed
/// by its own arithmetic (expected.json), and (2) small hand-calculated cases for each rule. Synthetic data only.
/// </summary>
public sealed class AnalysisReleaseTests
{
    private static readonly string Dir = Path.Combine(AppContext.BaseDirectory, "Fixtures", "analysis");
    private static AnalysisBundle Bundle() => AnalysisJson.Deserialize(File.ReadAllText(Path.Combine(Dir, "synthetic-bundle.json")));
    private static JsonElement Expected() => JsonDocument.Parse(File.ReadAllText(Path.Combine(Dir, "expected.json"))).RootElement;
    private static StoredAnalysisDataset Ds(AnalysisBundle b) => new(Guid.NewGuid(), b, new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc), 1, AnalysisValidator.TableRows(b));
    private static DateOnly D(int d) => new(2026, 11, d);
    private static int I(JsonElement e, string p) => e.GetProperty(p).GetInt32();

    [Fact]
    public void The_synthetic_fixture_is_a_valid_bundle()
    {
        Assert.Empty(AnalysisValidator.Validate(Bundle()));
    }

    // ---------------- Daily reconciliation ----------------
    [Fact]
    public void Reference_day_27_compares_register_with_stage_sheets_and_explains_the_MR_difference()
    {
        var e = Expected().GetProperty("day27");
        var r = AnalysisCalculator.Reconciliation(Ds(Bundle()), D(27), "B");
        Assert.Equal("Normal", r.DayStatus);
        var gdc = r.Rows.Single(x => x.Key == "gdc");
        Assert.Equal(I(e, "gdc"), gdc.Register); Assert.Equal(I(e, "gdc_calc"), gdc.Calculated); Assert.Equal("Matched", gdc.Status);
        var mr = r.Rows.Single(x => x.Key == "mr");
        Assert.Equal(I(e, "mr_reg"), mr.Register); Assert.Equal(I(e, "mr_calc"), mr.Calculated);
        Assert.Equal(I(e, "mr_calc") - I(e, "mr_reg"), mr.Difference);                       // calculated − register
        Assert.Equal("Differs", mr.Status);
        Assert.Equal(I(e, "mr_calc"), mr.Contributors.Sum(c => c.Quantity));                   // the rows behind the calculated value
        Assert.All(mr.Contributors, c => { Assert.Equal("Machining Stage", c.Sheet); Assert.Equal(D(27), c.Date); Assert.NotNull(c.Model); });
        var cr = r.Rows.Single(x => x.Key == "cr");
        Assert.Equal(I(e, "cr_reg"), cr.Register); Assert.Equal(I(e, "cr_calc"), cr.Calculated);
        Assert.Contains("rule adds", cr.Explanation);                                            // exact-match rule: setting added
        Assert.Contains("shift B applies only to live app", r.ShiftNote);                   // a daily total is never a shift total
    }

    [Fact]
    public void A_confirmed_no_casting_day_shows_No_casting_and_its_rejects_reach_the_month()
    {
        var e = Expected();
        var ds = Ds(Bundle());
        foreach (var d in new[] { 10, 15, 22 })
        {
            var r = AnalysisCalculator.Reconciliation(ds, D(d), null);
            Assert.Equal("NoCasting", r.DayStatus);
            var overall = r.Rows.Single(x => x.Key == "overall");
            Assert.Equal("No casting", overall.Status); Assert.Equal(0m, overall.Register); Assert.Null(overall.Calculated);
            var day = r.Period.Days.Single(x => x.Date == D(d));
            Assert.Equal("neutral", day.Tone); Assert.Equal(I(e.GetProperty("day" + d), "rejects"), day.Rejects);
        }
        var p = AnalysisCalculator.Period(Bundle(), D(1), D(30));
        var ep = e.GetProperty("period");
        Assert.Equal(I(ep, "noCastingRejects"), p.NoCastingRejects);
        Assert.Equal(I(ep, "numerator"), p.CastingRejects + p.MachiningRejects + p.Cram);      // includes the no-casting days' rejects
        Assert.Equal(I(ep, "denominator"), p.GdcProduction);
        Assert.Equal(ep.GetProperty("overall").GetDouble(), p.OverallRate!.Value, 10);         // Σ ÷ Σ, not an average of daily %
        Assert.Equal(I(ep, "missingCountRejects"), p.MissingCountRejects);                     // a missing GDC count is not a zero
        Assert.Equal([D(5)], p.MissingCountDays);
        Assert.Equal(ep.GetProperty("awaiting").EnumerateArray().Select(x => DateOnly.Parse(x.GetString()!)).ToList(), p.AwaitingRegister);
        Assert.Equal("missing", p.Days.Single(x => x.Date == D(29)).Tone);                     // a missing upload is not a no-casting day
    }

    [Fact]
    public void Awaiting_register_and_missing_production_count_are_named()
    {
        var ds = Ds(Bundle());
        var aw = AnalysisCalculator.Reconciliation(ds, D(29), null);
        Assert.Equal("AwaitingRegister", aw.DayStatus);
        Assert.All(aw.Rows, r => Assert.Equal("Awaiting register", r.Status));
        var miss = AnalysisCalculator.Reconciliation(ds, D(5), null);
        Assert.Equal("MissingProductionCount", miss.DayStatus);
        Assert.Equal("Missing production count", miss.Rows.Single(x => x.Key == "overall").Status);
        Assert.DoesNotContain(miss.Rows, r => r.Status == "Matched" && (r.Register is null || r.Calculated is null));
    }

    [Fact]
    public void Only_one_source_gives_No_independent_comparison_available()
    {
        var b = Small() with { Volumes = [] };
        var r = AnalysisCalculator.Reconciliation(Ds(b), D(2), null);
        Assert.Equal("No independent comparison available", r.Rows.Single(x => x.Key == "gdc").Status);
        Assert.Null(r.Rows.Single(x => x.Key == "gdc").Difference);
    }

    // ---------------- Casting loss ----------------
    [Fact]
    public void Casting_loss_adds_up_to_CR_with_the_exact_match_rule()
    {
        var e = Expected().GetProperty("castingLoss");
        var c = AnalysisCalculator.CastingLoss(Ds(Bundle()), D(1), D(30));
        Assert.Equal(I(e, "warm"), c.WarmUp); Assert.Equal(I(e, "cdef"), c.CastingDefects); Assert.Equal(I(e, "setting"), c.Setting);
        Assert.Equal(I(e, "cr"), c.Cr); Assert.Equal(I(e, "settingAdded"), c.SettingAdded); Assert.Equal(I(e, "unresolvedDays"), c.UnresolvedDays);
        Assert.Equal(I(e, "daysOverWarmUp"), c.DaysOverWarmUpTarget);
        var d20 = c.Days.Single(d => d.Date == D(20));
        Assert.Equal("Unresolved", d20.Rule); Assert.Equal(I(Expected().GetProperty("day20"), "cr_reg"), d20.Cr);   // original value shown
        Assert.Equal("AlreadyIncluded", c.Days.Single(d => d.Date == D(3)).Rule);
        Assert.Equal("SettingAdded", c.Days.Single(d => d.Date == D(14)).Rule);
        var nc = c.Days.Single(d => d.Date == D(15));
        Assert.True(nc.NoCasting); Assert.Null(nc.WarmUpShare);                                // undefined on a no-casting day
        var d27 = c.Days.Single(d => d.Date == D(27));
        Assert.Equal(70.0 / 4540, d27.WarmUpShare!.Value, 10);                                  // that day's GDC production
        Assert.True(d27.OverWarmUpTarget);
    }

    [Theory]
    [InlineData(30, 30, "SettingAdded", 34)]      // register = warm-up + defects → setting added
    [InlineData(34, 34, "AlreadyIncluded", 34)]   // register = base + setting → kept
    [InlineData(31, 31, "Unresolved", 31)]        // anything else → unresolved, original shown
    public void Exact_match_rule_for_historical_register_days(int register, int _, string rule, int cr)
    {
        var b = Small() with { Register = [new RegisterDay { Date = D(2), GdcProduction = 500, WarmUp = 10, CastingDefects = 20, MachineSetting = 4, CrRegister = register }], StageDefects = [] };
        var p = AnalysisCalculator.CrFor(b, b.Register[0]);
        Assert.Equal(rule, p.Rule); Assert.Equal(cr, p.Cr); Assert.Equal(register, p.Register);
    }

    // ---------------- Model & Defect ----------------
    [Fact]
    public void Share_of_rejects_and_rejection_rate_are_different_measures()
    {
        // 20 air-leakage rejects among 100 rejects = 20% share; 2,000 machining pieces → 1% per machining piece.
        var b = Small() with
        {
            StageDefects =
            [
                new StageDefectRow { Date = D(2), Model = "SPL FR LW", Stage = "PT", Defect = "Air leakage", DefectClass = "Cram", Quantity = 20, Sheet = "PT Stage" },
                new StageDefectRow { Date = D(2), Model = "SPL FR LW", Stage = "MACHINING", Defect = "Bearing bore oversize", DefectClass = "MachiningDefect", Quantity = 80, Sheet = "Machining Stage" },
            ],
            Volumes = [new VolumeRow { Date = D(2), Model = "SPL FR LW", Basis = "MachiningProcessed", Quantity = 2000, Sheet = "Model-wise production" }],
        };
        var r = AnalysisCalculator.ModelDefect(Ds(b), D(1), D(30), null, null, "count");
        var leak = r.Rows.Single(x => x.Defect == "Air leakage");
        Assert.Equal(0.20, leak.ShareOfRejects, 10);
        Assert.Equal(0.01, leak.Rate!.Value, 10);
        Assert.Equal(2000, leak.Denominator);
        Assert.Contains("not a PT inspection rate", leak.RateLabel);                            // no PT-tested quantity in the source
        Assert.Contains(r.Header.Missing, m => m.Contains("PT inspection rate is unavailable"));
        Assert.Equal("Machining stage", r.Rows.Single(x => x.Defect == "Bearing bore oversize").StageLabel);
        Assert.Null(leak.ConfirmedCause);                                                       // found-at stage, no cause claimed
    }

    [Fact]
    public void Casting_defects_come_from_GDC_Stage_not_the_old_Bore_BH_heading()
    {
        var e = Expected().GetProperty("boreSummary");
        var r = AnalysisCalculator.ModelDefect(Ds(Bundle()), D(1), D(30), "GDC", null, "count");
        Assert.Equal(I(e, "gdcStage"), r.Rows.Where(x => x.Defect == "Bore B/H").Sum(x => x.Rejected));
        var check = Assert.Single(r.SummaryChecks);
        Assert.Equal(I(e, "summary"), check.SummaryQuantity); Assert.Equal(I(e, "gdcStage"), check.GdcStageQuantity);
        Assert.NotEqual(check.SummaryQuantity, check.GdcStageQuantity);
        Assert.True(check.EqualsWarmUp);
    }

    [Fact]
    public void A_low_volume_row_stays_visible_and_a_missing_denominator_never_ranks_as_zero()
    {
        var r = AnalysisCalculator.ModelDefect(Ds(Bundle()), D(1), D(30), null, null, "rate");
        var cq = r.Rows.Single(x => x.Model == "CQ-7");
        Assert.Equal(1, cq.Rejected); Assert.Equal(2, cq.Denominator); Assert.Equal(0.5, cq.Rate!.Value, 10); Assert.True(cq.LowVolume);
        Assert.Equal(cq, r.Rows[0]);                                                            // highest rate, numerator and denominator beside it
        var b = Small() with
        {
            StageDefects = [new StageDefectRow { Date = D(2), Model = "NO-VOL", Stage = "GDC", Defect = "Cold Shot", DefectClass = "CastingDefect", Quantity = 9, Sheet = "GDC Stage" },
                            new StageDefectRow { Date = D(2), Model = "AX-14", Stage = "GDC", Defect = "Cold Shot", DefectClass = "CastingDefect", Quantity = 1, Sheet = "GDC Stage" }],
            Volumes = [new VolumeRow { Date = D(2), Model = "AX-14", Basis = "Cast", Quantity = 1000, Sheet = "Model-wise production" }],
        };
        var r2 = AnalysisCalculator.ModelDefect(Ds(b), D(1), D(30), null, null, "rate");
        Assert.Equal("AX-14", r2.Rows[0].Model);
        Assert.Null(r2.Rows[1].Rate); Assert.NotNull(r2.Rows[1].RateUnavailable);              // shown, but not as 0%
    }

    [Fact]
    public void Selecting_a_model_keeps_dates_and_stage_and_shows_its_defects_only()
    {
        var e = Expected().GetProperty("modelDefect");
        var r = AnalysisCalculator.ModelDefect(Ds(Bundle()), D(1), D(30), "MACHINING", "AX-14", "count");
        Assert.All(r.Rows, x => { Assert.Equal("AX-14", x.Model); Assert.Equal("MACHINING", x.Stage); });
        var bb = r.Rows.Single(x => x.Defect == "Bearing bore oversize");
        Assert.Equal(I(e, "bearingBoreAX14"), bb.Rejected); Assert.Equal(I(e, "machAX14"), bb.Denominator);
        Assert.Equal(D(1), r.Header.From); Assert.Equal(D(30), r.Header.To);
        var spl = AnalysisCalculator.ModelDefect(Ds(Bundle()), D(1), D(30), "PT", "SPL FR LW", "count");
        Assert.Equal(I(e, "splAirLeakFR"), spl.Rows.Single(x => x.Defect == "Air leakage").Rejected);
    }

    // ---------------- Air leakage ----------------
    [Fact]
    public void Leak_cohort_uses_matching_numerator_and_denominator_and_keeps_October_cast_out()
    {
        var e = Expected().GetProperty("leakFR");
        var r = AnalysisCalculator.AirLeakage(Ds(Bundle()), "SPL FR LW", null, null);
        Assert.Equal(DateOnly.Parse(e.GetProperty("lastTest").GetString()!), r.LastTestDate);
        Assert.Equal(I(e, "cohortFailures"), r.CohortFailures);
        Assert.Equal(I(e, "testPeriodFailures"), r.TestPeriod.Failures);                        // test activity includes October-cast wheels
        Assert.Equal(I(e, "octoberCast"), r.TestPeriod.CastBeforePeriod);
        Assert.Equal(r.TestPeriod.Failures - r.TestPeriod.CastBeforePeriod, r.CohortFailures);   // …which never enter the November cohort
        Assert.Contains("Known failures per 100 wheels cast", r.MeasureLabel); Assert.Contains("tests through 23 Nov", r.MeasureLabel);
        foreach (var die in new[] { "S1", "S2", "S4" })
        {
            var x = e.GetProperty("dies").GetProperty(die); var row = r.Dies.Single(d => d.Die == die);
            Assert.Equal(I(x, "failures"), row.FailuresCohort); Assert.Equal(I(x, "cast"), row.CastCohort);
            Assert.Equal(x.GetProperty("per100").GetDouble(), Math.Round(row.Per100!.Value, 4), 4);
        }
        Assert.Null(r.LeakTestRate); Assert.Contains("unavailable", r.LeakTestRateNote);        // no tested count in the source
    }

    [Fact]
    public void A_tracker_can_balance_and_still_be_wrong()
    {
        var e = Expected().GetProperty("leakFR");
        var r = AnalysisCalculator.AirLeakage(Ds(Bundle()), "SPL FR LW", null, null);
        Assert.False(r.Reconciliation.Verified);
        var mm = r.Reconciliation.Mismatches.Where(m => m.Model == "SPL FR LW").ToList();
        Assert.Equal(2, mm.Count);
        foreach (var x in e.GetProperty("mismatches").EnumerateArray())
        {
            var m = mm.Single(m => m.CastingDate == DateOnly.Parse(x.GetProperty("castingDate").GetString()!));
            Assert.Equal("S3", m.Die); Assert.Equal(I(x, "consolidate"), m.Consolidate); Assert.Equal(I(x, "daily"), m.Daily);
        }
        Assert.Contains(r.Reconciliation.DieTotalsBalancedButDatesDiffer, s => s.Contains("die S3"));
        var sup = Assert.Single(r.Reconciliation.Suppressed);
        Assert.Equal(["M-01", "M-02"], sup.Machines);
        Assert.Equal([D(6), D(13)], sup.Dates);
        Assert.Equal("Suppressed: tracker conflict", r.Dies.Single(d => d.Die == "S3").Attribution);
        Assert.All(r.Dies.Where(d => d.Die != "S3"), d => Assert.Equal("Recorded", d.Attribution));    // unaffected dies stay available
        Assert.Contains(r.Machines, m => m.Kind == "suppressed" && m.Dies.SequenceEqual(["S3"]));
        Assert.DoesNotContain(r.Machines.Where(m => m.Kind == "machine"), m => m.Dies.Contains("S3"));
        // The other model is unaffected.
        var rr = AnalysisCalculator.AirLeakage(Ds(Bundle()), "SPL RR LW", null, null);
        Assert.DoesNotContain(rr.Machines, m => m.Kind == "suppressed");
    }

    [Fact]
    public void Same_machine_on_both_dates_keeps_the_attribution()
    {
        var t = new LeakTracker
        {
            Models = ["M"],
            Daily = [new LeakDailyRow { TestDate = D(5), Model = "M", Die = "S1", CastingDate = D(2), Failures = 2 }],
            Consolidate = [new LeakConsolidateRow { Model = "M", Die = "S1", CastingDate = D(3), Failures = 2 }],
            DieMachine = [new DieMachineRow { Model = "M", Die = "S1", Date = D(2), Machine = "M-07" }, new DieMachineRow { Model = "M", Die = "S1", Date = D(3), Machine = "M-07" }],
        };
        var rec = AnalysisCalculator.Reconcile(t);
        Assert.Equal(2, rec.Mismatches.Count); Assert.Empty(rec.Suppressed); Assert.False(rec.Verified);
    }

    [Fact]
    public void Coverage_separates_tested_clean_days_unrecorded_days_and_casting_dates_awaiting_tests()
    {
        var r = AnalysisCalculator.AirLeakage(Ds(Bundle()), "SPL FR LW", null, null);
        Assert.Equal("NotRun", r.TestDays.Single(d => d.Date == D(8)).Status);
        Assert.Equal("RunNoFailures", r.TestDays.Single(d => d.Date == D(11)).Status);
        Assert.Equal("NoRecord", r.TestDays.Single(d => d.Date == D(16)).Status);
        Assert.Equal("AfterLastTest", r.TestDays.Single(d => d.Date == D(24)).Status);
        Assert.All(r.CastingDates.Where(d => d.Date > D(23) && d.Cast > 0), d => { Assert.Equal("AwaitingTests", d.Status); Assert.Null(d.Per100); });
        Assert.All(r.CastingDates.Where(d => d.Date > D(23).AddDays(-r.ProvisionalDays) && d.Date <= D(23) && d.Cast > 0), d => Assert.Equal("Provisional", d.Status));
        Assert.Equal("NoCasting", r.CastingDates.Single(d => d.Date == D(15)).Status);
        Assert.True(r.Lag.KnownFailures > 0); Assert.NotNull(r.Lag.P90Days);
    }

    [Fact]
    public void Unknown_machine_stays_visible_and_both_wheels_cast_counts_are_kept()
    {
        var e = Expected();
        var rr = AnalysisCalculator.AirLeakage(Ds(Bundle()), "SPL RR LW", null, null);
        Assert.Equal(I(e.GetProperty("leakRR"), "unknownMachineFailures"), rr.Machines.Single(m => m.Machine == "Unknown machine").Failures);
        Assert.Equal(rr.Attribution.CohortFailures, rr.Attribution.Assigned + rr.Attribution.UnknownMachine + rr.Attribution.Suppressed);
        var fr = AnalysisCalculator.AirLeakage(Ds(Bundle()), "SPL FR LW", null, null);
        var cmp = fr.CastComparison.Single(c => c.Model == "SPL FR LW");
        Assert.Equal(I(e.GetProperty("leakFR"), "castByDie"), cmp.ByDie); Assert.Equal(I(e.GetProperty("leakFR"), "castByDate"), cmp.ByDate);
        Assert.Equal(cmp.ByDate - cmp.ByDie, cmp.Difference); Assert.NotEqual(0, cmp.Difference);
    }

    [Fact]
    public void A_cohort_that_is_not_the_die_matrix_period_shows_counts_only()
    {
        var r = AnalysisCalculator.AirLeakage(Ds(Bundle()), "SPL FR LW", D(1), D(14));
        Assert.All(r.Dies, d => { Assert.Null(d.Per100); Assert.Contains("not the selected cohort", d.CastNote); });
    }

    // ---------------- Rework and WIP ----------------
    [Fact]
    public void Rework_counts_operations_and_a_single_operation_shows_in_total_and_cause()
    {
        var e = Expected().GetProperty("rework");
        var r = AnalysisCalculator.Rework(Ds(Bundle()), D(1), D(30), null);
        Assert.Equal(I(e, "total"), r.TotalOperations);
        Assert.Equal(1, r.Causes.Single(c => c.Cause == "Polish").Operations);
        Assert.Equal(I(e, "welding"), r.Causes.Single(c => c.Cause == "Welding").Operations);
        Assert.Equal(I(e, "noModel"), r.OperationsWithoutModel);
        Assert.False(r.Measures.Single(m => m.Name == "Unique wheels reworked").Available);
        Assert.False(r.Measures.Single(m => m.Name == "Recovery yield").Available);
        Assert.Contains("Pending", r.Measures.Single(m => m.Name == "Recovery yield").Detail);
        Assert.Equal(100.0 * r.TotalOperations / r.MachiningPieces!.Value, r.OperationsPer100!.Value, 10);
        var one = AnalysisCalculator.Rework(Ds(Small() with { Rework = [new ReworkRow { Date = D(2), Model = "AX-14", Cause = "Welding", Operations = 1 }] }), D(1), D(30), null);
        Assert.Equal(1, one.TotalOperations); Assert.Equal(1, Assert.Single(one.Causes).Operations);
    }

    [Fact]
    public void Wip_explains_machining_from_opening_stock_and_shows_unexplained_differences()
    {
        var e = Expected().GetProperty("wip");
        var w = AnalysisCalculator.Wip(Ds(Bundle()), D(1), D(30), null);
        var nc = w.Stock.Single(s => s.Model == "AX-14" && s.Date == D(10));
        Assert.Equal(0, nc.Cast); Assert.Contains("machining drew", nc.Note);
        var bz = w.Stock.Single(s => s.Model == "BZ-22" && s.Date == D(12));
        Assert.Equal(I(e.GetProperty("BZ-22|12"), "unexplained"), bz.Unexplained); Assert.Equal(I(e.GetProperty("BZ-22|12"), "calc"), bz.ClosingCalculated);
        Assert.Equal("provisional", bz.Status);
        Assert.True(w.LateAvailable); Assert.All(w.Late, l => Assert.StartsWith("Not linked", l.Link));
        // Each view works without the other.
        var noWip = AnalysisCalculator.Wip(Ds(Bundle() with { Wip = [] }), D(1), D(30), null);
        Assert.False(noWip.StockAvailable); Assert.True(noWip.LateAvailable); Assert.NotEmpty(noWip.Late);
        Assert.Contains(noWip.Header.Missing, m => m.Contains("Casting WIP"));
        var noLate = AnalysisCalculator.Wip(Ds(Bundle() with { StageDefects = [] }), D(1), D(30), null);
        Assert.True(noLate.StockAvailable); Assert.False(noLate.LateAvailable);
    }

    // ---------------- Validation, publication and access ----------------
    [Fact]
    public async Task A_refused_bundle_leaves_the_last_complete_version_and_zero_row_tables_keep_their_metadata()
    {
        var (svc, store) = Service(admin: true);
        var empty = Small() with { Rework = [] };                                             // a table with zero rows
        var ok = await svc.PublishAsync(Admin, new AnalysisPublishRequest(empty, DryRun: false));
        Assert.True(ok.Value!.Published); Assert.Equal(0, ok.Value.TableRows["rework"]);
        var info = (await svc.InfoAsync(Admin)).Value!;
        Assert.Equal(ok.Value.Revision, info.Revision); Assert.Equal(0, info.TableRows["rework"]); Assert.Equal(D(1), info.PeriodFrom);
        var bad = Small() with { Register = [new RegisterDay { Date = D(2), GdcProduction = -1 }] };
        var refused = await svc.PublishAsync(Admin, new AnalysisPublishRequest(bad, DryRun: false, BasedOnRevision: ok.Value.Revision));
        Assert.False(refused.Value!.Published); Assert.NotEmpty(refused.Value.Problems);
        Assert.Equal(ok.Value.Revision, (await store.GetCurrentAsync(AnalysisService.Kind))!.Revision);
    }

    [Fact]
    public async Task A_stale_publisher_cannot_replace_a_newer_dataset_and_a_new_period_needs_confirmation()
    {
        var (svc, store) = Service(admin: true);
        var first = (await svc.PublishAsync(Admin, new AnalysisPublishRequest(Small(), DryRun: false))).Value!.Revision;
        // Editors A and B both checked against "first". B publishes; A's delayed publish is refused (B's rework table is not replaced).
        var b = (await svc.PublishAsync(Admin, new AnalysisPublishRequest(Small() with { Rework = [new ReworkRow { Date = D(2), Cause = "Welding", Operations = 3 }] }, DryRun: false, BasedOnRevision: first))).Value!;
        var a = await svc.PublishAsync(Admin, new AnalysisPublishRequest(Small() with { Rework = [] }, DryRun: false, BasedOnRevision: first));
        Assert.Equal("revision_changed", a.Error!.Code);
        Assert.Single((await store.GetCurrentAsync(AnalysisService.Kind))!.Bundle.Rework);
        var dec = Small() with { PeriodFrom = new DateOnly(2026, 12, 1), PeriodTo = new DateOnly(2026, 12, 31), DataThrough = new DateOnly(2026, 12, 2), Register = [], StageDefects = [], Volumes = [] };
        var refused = await svc.PublishAsync(Admin, new AnalysisPublishRequest(dec, DryRun: false, BasedOnRevision: b.Revision));
        Assert.Equal("period_changed", refused.Error!.Code);
        var confirmed = await svc.PublishAsync(Admin, new AnalysisPublishRequest(dec, DryRun: false, BasedOnRevision: b.Revision, ConfirmPeriodChange: true));
        Assert.True(confirmed.Value!.Published);
    }

    [Fact]
    public async Task Inspectors_and_supervisors_outside_the_dataset_shops_cannot_read_analysis()
    {
        var (svc, _) = Service(admin: true, supervisorShops: [1, 2, 3, 4]);
        await svc.PublishAsync(Admin, new AnalysisPublishRequest(Small(), DryRun: false));
        var inspector = new CurrentUser(7, "I7", RoleNames.QualityInspector);
        Assert.Equal(ErrorKind.Forbidden, (await svc.ReconciliationAsync(inspector, D(2), null)).Error!.Kind);
        Assert.Equal(ErrorKind.Forbidden, (await svc.ModelDefectAsync(inspector, null, null, null, null, null)).Error!.Kind);
        Assert.Equal(ErrorKind.Forbidden, (await svc.PublishAsync(inspector, new AnalysisPublishRequest(Small(), DryRun: false))).Error!.Kind);
        var sup = new CurrentUser(8, "S8", RoleNames.Supervisor);
        Assert.True((await svc.ReconciliationAsync(sup, D(2), null)).IsSuccess);
        var (svc2, _) = Service(admin: true, supervisorShops: [1, 2]);                         // not assigned to PRE and FINAL
        await svc2.PublishAsync(Admin, new AnalysisPublishRequest(Small(), DryRun: false));
        var denied = await svc2.ReconciliationAsync(sup, D(2), null);
        Assert.Equal(ErrorKind.Forbidden, denied.Error!.Kind); Assert.Contains("PRE", denied.Error.Message);
        Assert.Equal(ErrorKind.Forbidden, (await svc.PublishAsync(sup, new AnalysisPublishRequest(Small(), DryRun: false))).Error!.Kind);
    }

    // ---------------- Fable check ----------------
    [Fact]
    public void The_leak_headline_leaves_out_wheels_cast_after_the_last_test_and_works_for_any_cohort()
    {
        var e = Expected().GetProperty("leakFR");
        var r = AnalysisCalculator.AirLeakage(Ds(Bundle()), "SPL FR LW", null, null);
        Assert.Equal(I(e, "castByDateToLastTest"), r.CohortCast);                                 // wheels cast 1–23 Nov, by casting date
        Assert.Equal(100.0 * I(e, "cohortFailures") / I(e, "castByDateToLastTest"), r.CohortPer100!.Value, 10);
        Assert.Equal(D(23), r.RateCastTo); Assert.Contains("test evidence 1 Nov–23 Nov", r.MeasureLabel);
        Assert.Equal(e.GetProperty("untestedShareOfDieCast").GetDouble(), r.UntestedShareOfDieCast, 10);
        Assert.Contains("without test evidence (understated)", r.Dies[0].CastNote);
        var narrow = AnalysisCalculator.AirLeakage(Ds(Bundle()), "SPL FR LW", D(1), D(19));
        Assert.NotNull(narrow.CohortPer100);                                                      // a narrower cohort still has a model rate
        Assert.All(narrow.Dies, d => Assert.Null(d.Per100));                                      // …but no die rate (matrix period differs)
    }

    [Fact]
    public void A_die_drill_down_shows_that_die_s_casting_dates_and_machines_only()
    {
        var e = Expected().GetProperty("leakFR").GetProperty("dies").GetProperty("S3");
        var r = AnalysisCalculator.AirLeakage(Ds(Bundle()), "SPL FR LW", null, null, "S3");
        Assert.Equal("S3", r.Die); Assert.Equal(6, r.AllDies.Count);
        Assert.Equal(I(e, "failures"), r.CastingDates.Sum(d => d.Failures));
        Assert.All(r.CastingDates, d => Assert.Null(d.Per100));                                    // no per-die per-date cast count
        Assert.Equal(I(e, "cast"), r.CohortCast); Assert.Equal(Math.Round(I(e, "failures") * 100.0 / I(e, "cast"), 4), Math.Round(r.CohortPer100!.Value, 4));
        Assert.All(r.Machines, m => Assert.Equal("suppressed", m.Kind));                           // S3's attribution is withheld
        Assert.Equal("S3", Assert.Single(r.Dies).Die);
    }

    [Fact]
    public void Casting_loss_states_the_unresolved_adjustment_and_the_CR_in_the_rate()
    {
        var e = Expected().GetProperty("castingLoss");
        var c = AnalysisCalculator.CastingLoss(Ds(Bundle()), D(1), D(30));
        Assert.Equal(I(e, "unresolvedAdjustment"), c.UnresolvedAdjustment);
        Assert.Equal(c.Cr, c.WarmUp + c.CastingDefects + c.Setting + c.UnresolvedAdjustment);
        Assert.Equal(I(e, "crInRate"), c.CrInRate); Assert.Equal([D(5)], c.MissingCountDays);
        Assert.Equal((double)c.CrInRate / c.GdcProduction, c.CrRate!.Value, 10);
    }

    [Fact]
    public void A_stage_filter_never_shows_a_false_zero_rate_for_another_stage()
    {
        var r = AnalysisCalculator.ModelDefect(Ds(Bundle()), D(1), D(30), "PT", null, "count");
        Assert.All(r.Models, m => Assert.Null(m.GdcRate));
        var g = AnalysisCalculator.ModelDefect(Ds(Bundle()), D(1), D(30), "GDC", null, "count");
        Assert.All(g.Models, m => Assert.Null(m.LaterPerMachiningPiece));
    }

    [Fact]
    public void Null_tables_and_unknown_shops_are_listed_problems_never_server_errors()
    {
        var b = Small() with { Rework = null!, Leak = new LeakTracker { Models = null! } };
        var p = AnalysisValidator.Validate(b);
        Assert.Contains(p, x => x.Table == "rework"); Assert.Contains(p, x => x.Table == "leak.models");
        Assert.Equal(0, AnalysisValidator.TableRows(b)["rework"]);
        Assert.Contains(AnalysisValidator.Validate(Small() with { Register = [new RegisterDay { Date = D(20) }] }), x => x.Message.Contains("after dataThrough"));
    }

    [Fact]
    public async Task Publishing_refuses_an_unknown_shop_code_and_an_unknown_model_or_die_is_an_error()
    {
        var (svc, _) = Service(admin: true);
        var r = await svc.PublishAsync(Admin, new AnalysisPublishRequest(Small() with { ShopCodes = ["GDC", "CNCX"] }, DryRun: false));
        Assert.False(r.Value!.Published); Assert.Contains(r.Value.Problems, x => x.Message.Contains("CNCX"));
        await svc.PublishAsync(Admin, new AnalysisPublishRequest(Bundle(), DryRun: false));
        Assert.Equal("model_unknown", (await svc.AirLeakageAsync(Admin, "SPL XX", null, null)).Error!.Code);
        Assert.Equal("die_unknown", (await svc.AirLeakageAsync(Admin, "SPL FR LW", null, null, "S99")).Error!.Code);
        Assert.Equal("S2", (await svc.AirLeakageAsync(Admin, "SPL FR LW", null, null, "s2")).Value!.Die);
    }

    // ---------------- Astra review of PR #13 ----------------
    [Fact]
    public void CRAM_found_at_machining_counts_with_PT_and_final()
    {
        // Astra: three machining + two PT + one final CRAM must give six CRAM, with MR unchanged.
        StageDefectRow Cram(string stage, int q) => new() { Date = D(2), Model = "AX-14", Stage = stage, Defect = "Blow hole", DefectClass = "Cram", Quantity = q, Sheet = stage + " sheet" };
        var b = Small() with
        {
            Register = [new RegisterDay { Date = D(2), GdcProduction = 500, WarmUp = 10, CastingDefects = 20, MachineSetting = 4, CrRegister = 34, MrRegister = 6 }],
            StageDefects = [.. Small().StageDefects, Cram("MACHINING", 3), Cram("PT", 2), Cram("FINAL", 1)],
        };
        Assert.Empty(AnalysisValidator.Validate(b));
        var p = AnalysisCalculator.Period(b, D(1), D(30));
        Assert.Equal(6, p.Cram); Assert.Equal(6, p.MachiningRejects);
        var r = AnalysisCalculator.Reconciliation(Ds(b), D(2), null);
        var cm = r.Rows.Single(x => x.Key == "cram_machining");
        Assert.Equal(3m, cm.Calculated); Assert.Equal("Machine shop CRAM sheet", cm.CalculatedSource);
        Assert.Contains(AnalysisValidator.Validate(b with { StageDefects = [Cram("GDC", 1)] }), x => x.Message.Contains("after casting"));
        var e = Expected().GetProperty("period");
        Assert.Equal(I(e, "numerator"), AnalysisCalculator.Period(Bundle(), D(1), D(30)) is var pp ? (int)(pp.CastingRejects + pp.MachiningRejects + pp.Cram) : 0);   // fixture includes machining CRAM
    }

    [Fact]
    public void A_day_without_rejection_data_is_never_a_green_zero()
    {
        // Astra: 100 GDC pieces, no rejection quantities and empty stage sheets.
        var b = Small() with { Register = [new RegisterDay { Date = D(2), GdcProduction = 100 }], StageDefects = [] };
        var p = AnalysisCalculator.Period(b, D(1), D(30));
        var day = p.Days.Single(x => x.Date == D(2));
        Assert.Equal("MissingRejectionData", day.Status); Assert.Null(day.DisplayRate); Assert.Equal("missing", day.Tone);
        Assert.Null(p.OverallRate); Assert.Equal([D(2)], p.MissingRejectionDays); Assert.Equal(100, p.MissingRejectionDaysGdc);
        var r = AnalysisCalculator.Reconciliation(Ds(b), D(2), null);
        Assert.Equal("MissingRejectionData", r.DayStatus); Assert.Contains("CR, MR, CRAM", r.DayLabel);
        var overall = r.Rows.Single(x => x.Key == "overall");
        Assert.Equal("Rejection data missing", overall.Status); Assert.Null(overall.Calculated);
        var loss = AnalysisCalculator.CastingLoss(Ds(b), D(1), D(30));
        Assert.Null(loss.OverallRate); Assert.Equal([D(2)], loss.MissingRejectionDays);
    }

    private static AnalysisBundle LeakSmall(LeakTracker t) => Small() with { Leak = t };

    [Fact]
    public void A_die_never_borrows_the_model_s_tested_count()
    {
        // Astra: 100 model wheels tested, 2 failures on D1 and 8 on D2: the model 10/100; D1 has no tested count.
        var t = new LeakTracker
        {
            Models = ["M"],
            Daily = [new LeakDailyRow { TestDate = D(3), Model = "M", Die = "D1", CastingDate = D(2), Failures = 2 }, new LeakDailyRow { TestDate = D(3), Model = "M", Die = "D2", CastingDate = D(2), Failures = 8 }],
            CastByDate = [new LeakCastByDateRow { Model = "M", CastingDate = D(2), Cast = 20 }],
            CastByDie = [new LeakCastByDieRow { Model = "M", Die = "D1", Cast = 10, From = D(1), To = D(30) }, new LeakCastByDieRow { Model = "M", Die = "D2", Cast = 10, From = D(1), To = D(30) }],
            Tested = [new LeakTestedRow { Model = "M", CastingFrom = D(1), CastingTo = D(30), Tested = 100, TestedThrough = D(30) }],
        };
        var model = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t)), "M", null, null);
        Assert.Equal(0.10, model.LeakTestRate!.Value, 10);
        var d1 = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t)), "M", null, null, "D1");
        Assert.Null(d1.LeakTestRate); Assert.Contains("not the die", d1.LeakTestRateNote);
        Assert.Equal(20.0, d1.CohortPer100!.Value, 10);                                         // 2 known failures per 10 wheels cast: valid
    }

    [Fact]
    public void Without_test_evidence_there_is_no_rate_and_no_date_shows_as_tested()
    {
        // Astra: 100 wheels cast, no test records: no headline rate (not 0 per 100).
        var none = new LeakTracker { Models = ["M"], CastByDate = [new LeakCastByDateRow { Model = "M", CastingDate = D(2), Cast = 100 }] };
        var r = AnalysisCalculator.AirLeakage(Ds(LeakSmall(none)), "M", null, null);
        Assert.Null(r.CohortPer100); Assert.Null(r.CohortCast); Assert.Contains("no test evidence", r.MeasureLabel);
        Assert.Equal("AwaitingTests", r.CastingDates.Single(x => x.Date == D(2)).Status);
        // Astra: an unrelated LATER failure must not make an older casting date "Tested".
        var later = new LeakTracker
        {
            Models = ["M"],
            CastByDate = [new LeakCastByDateRow { Model = "M", CastingDate = D(2), Cast = 100 }, new LeakCastByDateRow { Model = "M", CastingDate = D(20), Cast = 100 }],
            Daily = [new LeakDailyRow { TestDate = D(22), Model = "M", Die = "S1", CastingDate = D(20), Failures = 1 }],
        };
        var r2 = AnalysisCalculator.AirLeakage(Ds(LeakSmall(later)), "M", null, null);
        Assert.Equal("NoTestEvidence", r2.CastingDates.Single(x => x.Date == D(2)).Status);
        Assert.Null(r2.CastingDates.Single(x => x.Date == D(2)).Per100);
        Assert.Equal(100, r2.CohortCast);                                                       // only the evidenced date is in the headline
        // A recorded test run inside the window is evidence for a clean cohort.
        var run = later with { TestDays = [new LeakTestDayRow { TestDate = D(3), Status = "Run" }] };
        Assert.NotEqual("NoTestEvidence", AnalysisCalculator.AirLeakage(Ds(LeakSmall(run)), "M", null, null).CastingDates.Single(x => x.Date == D(2)).Status);
    }

    [Fact]
    public void A_partial_denominator_covers_only_its_own_dates()
    {
        // Astra: one PT reject on day 1 and four on day 2; ten wheels tested on day 1 only → 1/10, four excluded (not 5/10).
        var b = Small() with
        {
            StageDefects = [new StageDefectRow { Date = D(1), Model = "M", Stage = "PT", Defect = "Air leakage", DefectClass = "Cram", Quantity = 1, Sheet = "PT" },
                            new StageDefectRow { Date = D(2), Model = "M", Stage = "PT", Defect = "Air leakage", DefectClass = "Cram", Quantity = 4, Sheet = "PT" }],
            Volumes = [new VolumeRow { Date = D(1), Model = "M", Basis = "PtTested", Quantity = 10, Sheet = "PT" }],
        };
        var row = AnalysisCalculator.ModelDefect(Ds(b), D(1), D(30), null, null, "rate").Rows.Single();
        Assert.Equal(0.10, row.Rate!.Value, 10); Assert.Equal(1, row.RateNumerator); Assert.Equal(4, row.ExcludedFromRate); Assert.Equal(5, row.Rejected);
    }

    [Fact]
    public void Rework_never_divides_by_zero_and_counts_every_attempt_of_a_recovered_wheel()
    {
        var zero = Small() with { Rework = [new ReworkRow { Date = D(2), Cause = "Welding", Operations = 0, Recovered = true }] };
        Assert.Contains(AnalysisValidator.Validate(zero), x => x.Table == "rework" && x.Message.Contains("at least 1"));
        var y = AnalysisCalculator.Rework(Ds(zero), D(1), D(30), null);                          // even if it got through: no 500
        Assert.False(y.Measures.Single(m => m.Name == "Recovery yield").Available);
        var w = Small() with { Rework = [new ReworkRow { Date = D(2), Cause = "Welding", Operations = 1, WheelId = "W1", Recovered = false, Minutes = 15, Attempt = 1 },
                                         new ReworkRow { Date = D(3), Cause = "Welding", Operations = 1, WheelId = "W1", Recovered = true, Minutes = 5, Attempt = 2 }] };
        var m = AnalysisCalculator.Rework(Ds(w), D(1), D(30), null).Measures.Single(x => x.Name == "Minutes per recovered wheel");
        Assert.True(m.Available); Assert.Equal(20.0, m.Value!.Value, 10);
        var gap = w with { Rework = [w.Rework[0] with { Minutes = null }, w.Rework[1]] };
        Assert.False(AnalysisCalculator.Rework(Ds(gap), D(1), D(30), null).Measures.Single(x => x.Name == "Minutes per recovered wheel").Available);
    }

    [Fact]
    public void Wip_with_an_unrecorded_adjustment_is_never_a_verified_match()
    {
        // Astra: opening 10, cast 0, transferred 3, adjustment null, reported 7.
        var b = Small() with { Wip = [new WipRow { Date = D(2), Model = "AX-14", Opening = 10, Cast = 0, Transferred = 3, Adjustments = null, ClosingReported = 7 }] };
        var s = AnalysisCalculator.Wip(Ds(b), D(1), D(30), null).Stock.Single();
        Assert.True(s.AdjustmentAssumed); Assert.DoesNotContain("Movements reconcile", s.Note); Assert.Contains("no adjustment", s.Note);
        var z = b with { Wip = [b.Wip[0] with { Adjustments = 0 }] };
        Assert.Contains("Movements reconcile", AnalysisCalculator.Wip(Ds(z), D(1), D(30), null).Stock.Single().Note);
    }

    // ---------------- Fable check r3 ----------------
    [Fact]
    public void A_die_without_test_evidence_has_no_rate()
    {
        var t = new LeakTracker
        {
            Models = ["M"],
            CastByDate = [new LeakCastByDateRow { Model = "M", CastingDate = D(1), Cast = 25 }, new LeakCastByDateRow { Model = "M", CastingDate = D(2), Cast = 25 }],
            CastByDie = [new LeakCastByDieRow { Model = "M", Die = "D1", Cast = 50, From = D(1), To = D(30) }],
            Daily = [new LeakDailyRow { TestDate = D(20), Model = "M", Die = "D1", CastingDate = new DateOnly(2026, 10, 28), Failures = 1 }],
        };
        var r = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t)), "M", null, null);
        Assert.Null(r.CohortPer100); Assert.Null(Assert.Single(r.Dies).Per100); Assert.Contains("No test evidence", r.Dies[0].CastNote);
        Assert.Null(r.AllDiesPer100);
        var d = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t)), "M", null, null, "D1");
        Assert.Null(d.CohortPer100);
    }

    [Fact]
    public void The_dies_have_a_model_reference_on_their_own_basis()
    {
        var e = Expected().GetProperty("leakFR");
        var r = AnalysisCalculator.AirLeakage(Ds(Bundle()), "SPL FR LW", null, null);
        Assert.Equal(I(e, "castByDie"), r.AllDiesCast);
        Assert.Equal(100.0 * I(e, "cohortFailures") / I(e, "castByDie"), r.AllDiesPer100!.Value, 10);
    }

    [Fact]
    public void Casting_loss_leaves_a_day_without_CR_data_out_of_the_CR_rate()
    {
        // Fable: a register day with a GDC count but no CR source must not enter the CR rate as CR 0.
        var b = Small() with { Register = [.. Small().Register, new RegisterDay { Date = D(3), GdcProduction = 500, MrRegister = 5, CramPt = 0 }] };
        var c = AnalysisCalculator.CastingLoss(Ds(b), D(1), D(30));
        Assert.Equal(34.0 / 500, c.CrRate!.Value, 10);                                         // 2 Nov only
        Assert.Null(c.Days.Single(x => x.Date == D(3)).WarmUpShare);
    }

    [Fact]
    public void A_no_casting_day_without_rejection_data_is_named_missing_and_CR_is_built_from_the_sheets()
    {
        var b = Small() with { Register = [new RegisterDay { Date = D(2), GdcProduction = 0, NoCastingConfirmed = true }], StageDefects = [] };
        var r = AnalysisCalculator.Reconciliation(Ds(b), D(2), null);
        Assert.Equal("MissingRejectionData", r.DayStatus);
        Assert.Equal("Rejection data missing", r.Rows.Single(x => x.Key == "overall").Status);
        var nc = AnalysisCalculator.Reconciliation(Ds(Bundle()), D(10), null);                  // fixture no-casting day: sheets cover it with no rows
        Assert.Equal(0m, nc.Rows.Single(x => x.Key == "cr").Calculated); Assert.Equal("Matched", nc.Rows.Single(x => x.Key == "cr").Status);
    }

    [Fact]
    public void Rework_repeats_are_per_wheel_and_cause_and_minutes_ignore_the_cause_filter()
    {
        var w = Small() with { Rework = [
            new ReworkRow { Date = D(2), Cause = "Welding", Operations = 1, WheelId = "W1", Recovered = false, Minutes = 15 },
            new ReworkRow { Date = D(3), Cause = "Runout", Operations = 1, WheelId = "W1", Recovered = true, Minutes = 5 },
            new ReworkRow { Date = D(3), Cause = "Runout", Operations = 0, WheelId = "W9" }] };
        var all = AnalysisCalculator.Rework(Ds(w), D(1), D(30), null).Measures;
        Assert.Equal(1.0, all.Single(m => m.Name == "Unique wheels reworked").Value!.Value);      // the zero-operation row is not a wheel reworked
        Assert.Equal(0.0, all.Single(m => m.Name == "Repeat attempts").Value!.Value);            // welding then runout: two causes, not a repeat
        var run = AnalysisCalculator.Rework(Ds(w), D(1), D(30), "Runout").Measures.Single(m => m.Name == "Minutes per recovered wheel");
        Assert.Equal(20.0, run.Value!.Value, 10);
    }

    [Fact]
    public void Model_totals_flag_low_volume()
    {
        var cq = AnalysisCalculator.ModelDefect(Ds(Bundle()), D(1), D(30), null, null, "count").Models.Single(m => m.Model == "CQ-7");
        Assert.True(cq.GdcLowVolume);
    }

    // ---------------- Astra review of PR #14 ----------------
    private static StageDefectRow Sd(int d, string stage, string cls, int q, string model = "M") => new() { Date = D(d), Model = model, Stage = stage, Defect = cls + " defect", DefectClass = cls, Quantity = q, Sheet = stage + " sheet" };

    [Fact]
    public void Each_CRAM_stage_needs_its_own_source_before_a_day_enters_a_rate()
    {
        // H1: GDC 100, CR and MR 0, PT CRAM 0, machining and final CRAM absent with no sheets → no 0%, left out of the period.
        var b = Small() with { StageDefects = [], Volumes = [], Register = [
            new RegisterDay { Date = D(1), GdcProduction = 100, WarmUp = 0, CastingDefects = 0, MachineSetting = 0, CrRegister = 0, MrRegister = 0, CramPt = 0 },
            new RegisterDay { Date = D(2), GdcProduction = 100, WarmUp = 2, CastingDefects = 0, MachineSetting = 0, CrRegister = 2, MrRegister = 1, CramMachining = 1, CramPt = 0, CramFinal = 0 }] };
        var r = AnalysisCalculator.Reconciliation(Ds(b), D(1), null);
        Assert.Equal("MissingRejectionData", r.DayStatus); Assert.Contains("CRAM machining, final", r.DayLabel);
        var overall = r.Rows.Single(x => x.Key == "overall");
        Assert.Null(overall.Register); Assert.Null(overall.Calculated); Assert.Equal("Rejection data missing", overall.Status);
        Assert.Equal(0.04, r.Period.OverallRate!.Value, 10);                                    // 4 ÷ 100 on the complete day, not 2%
        Assert.Contains(D(1), r.Period.MissingRejectionDays);
        Assert.Equal(0.04, AnalysisCalculator.CastingLoss(Ds(b), D(1), D(30)).OverallRate!.Value, 10);
        // Two sheets of different stages never cover each other's gap: machining to 1 Nov, final from 3 Nov → 2 Nov lacks both.
        var split = b with { Register = [b.Register[0] with { Date = D(2) }], StageDefects = [Sd(1, "MACHINING", "Cram", 1), Sd(3, "FINAL", "Cram", 1)] };
        Assert.Equal(["CRAM machining, final"], AnalysisCalculator.MissingRejectionData(split, split.Register[0]));
    }

    [Fact]
    public void Casting_loss_and_reconciliation_resolve_each_CR_part_once()
    {
        // H2: GDC Stage covers 1–3 Nov with no rows on 2 Nov: its recorded zero is used on both screens; the register's 8 is the comparison.
        var b = Small() with { Volumes = [], StageDefects = [Sd(1, "GDC", "CastingDefect", 3), Sd(3, "GDC", "CastingDefect", 2)],
            Register = [new RegisterDay { Date = D(2), GdcProduction = 100, WarmUp = 0, CastingDefects = 8, MachineSetting = 0, MrRegister = 0, CramMachining = 0, CramPt = 0, CramFinal = 0 }] };
        var loss = AnalysisCalculator.CastingLoss(Ds(b), D(1), D(30)).Days.Single(d => d.Date == D(2));
        Assert.Equal((0, 0), (loss.CastingDefects!.Value, loss.Cr!.Value));
        var r = AnalysisCalculator.Reconciliation(Ds(b), D(2), null);
        var defects = r.Rows.Single(x => x.Key == "castingdefects");
        Assert.Equal((8m, 0m, "Differs"), (defects.Register!.Value, defects.Calculated!.Value, defects.Status));
        Assert.Equal(0L, r.Period.CastingRejects);
        Assert.Null(r.Rows.Single(x => x.Key == "cr").Calculated);                              // no warm-up or setting sheet: no independent CR (never 0 + 0)
        // All three parts in the register, no sheets: CR is known (3 + 5 + 2 = 10), not "missing".
        var parts = Small() with { StageDefects = [], Register = [new RegisterDay { Date = D(2), GdcProduction = 100, WarmUp = 3, CastingDefects = 5, MachineSetting = 2, MrRegister = 0, CramMachining = 0, CramPt = 0, CramFinal = 0 }] };
        var f = AnalysisCalculator.Resolve(parts, parts.Register[0]);
        Assert.Equal(10, f.Cr); Assert.Empty(f.Missing);
        // Only a CR total: CR is the register's, and the warm-up share stays unknown (never 0%).
        var total = Small() with { StageDefects = [], Register = [new RegisterDay { Date = D(2), GdcProduction = 500, CrRegister = 34, MrRegister = 0, CramMachining = 0, CramPt = 0, CramFinal = 0 }] };
        var c = AnalysisCalculator.CastingLoss(Ds(total), D(1), D(30));
        var day = c.Days.Single();
        Assert.Equal((34, "RegisterTotal"), (day.Cr!.Value, day.Rule)); Assert.Null(day.WarmUp); Assert.Null(day.WarmUpShare);
        Assert.Contains(D(2), c.PartsUnknownDays!);
    }

    [Fact]
    public void Not_run_is_never_test_evidence_and_the_window_is_the_measured_lag()
    {
        // H3: a zero-failure daily row and a NotRun record for the model and date: no evidence, no rate (model or die).
        var t = new LeakTracker
        {
            Models = ["M"], CastByDate = [new LeakCastByDateRow { Model = "M", CastingDate = D(2), Cast = 100 }],
            CastByDie = [new LeakCastByDieRow { Model = "M", Die = "D1", Cast = 100, From = D(1), To = D(30) }],
            Daily = [new LeakDailyRow { TestDate = D(3), Model = "M", Die = "D1", CastingDate = D(2), Failures = 0 }],
            TestDays = [new LeakTestDayRow { TestDate = D(3), Model = "M", Status = "NotRun" }],
        };
        var r = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t)), "M", null, null);
        Assert.Null(r.CohortPer100); Assert.Null(Assert.Single(r.Dies).Per100);
        Assert.DoesNotContain(r.CastingDates, x => x.Status is "Covered" or "Provisional");
        // Measured 90% lag of 0 days: a same-day failure on 3 Nov is not evidence for 2 Nov.
        var t2 = new LeakTracker
        {
            Models = ["M"], CastByDate = [new LeakCastByDateRow { Model = "M", CastingDate = D(2), Cast = 100 }, new LeakCastByDateRow { Model = "M", CastingDate = D(3), Cast = 100 }],
            Daily = [new LeakDailyRow { TestDate = D(3), Model = "M", Die = "D1", CastingDate = D(3), Failures = 1 }],
        };
        var r2 = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t2)), "M", null, null);
        Assert.Equal(0, r2.Lag.P90Days); Assert.Equal(0, r2.ProvisionalDays);
        Assert.Equal("NoTestEvidence", r2.CastingDates.Single(x => x.Date == D(2)).Status);
        Assert.Equal(100, r2.CohortCast);                                                        // 3 Nov only
        // A log that says "not run" on a date with a recorded failure is flagged, not trusted.
        var r3 = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t2 with { TestDays = [new LeakTestDayRow { TestDate = D(3), Model = "M", Status = "NotRun" }] })), "M", null, null);
        Assert.Contains(r3.Header.Missing, m => m.Contains("contradicts"));
        Assert.Equal("Conflict", r3.TestDays.Single(x => x.Date == D(3)).Status);
    }

    [Fact]
    public void The_all_dies_reference_compares_the_same_population()
    {
        // H4: D1 one failure on 100 cast; D2 nine failures with no die-matrix count → reference 1 per 100 on D1 only, labelled partial.
        var t = new LeakTracker
        {
            Models = ["M"], CastByDate = [new LeakCastByDateRow { Model = "M", CastingDate = D(2), Cast = 200 }],
            CastByDie = [new LeakCastByDieRow { Model = "M", Die = "D1", Cast = 100, From = D(1), To = D(30) }],
            Daily = [new LeakDailyRow { TestDate = D(3), Model = "M", Die = "D1", CastingDate = D(2), Failures = 1 }, new LeakDailyRow { TestDate = D(3), Model = "M", Die = "D2", CastingDate = D(2), Failures = 9 }],
        };
        var r = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t)), "M", null, null);
        Assert.Equal(1.0, r.Dies.Single(d => d.Die == "D1").Per100!.Value, 10); Assert.Null(r.Dies.Single(d => d.Die == "D2").Per100);
        Assert.Equal(1.0, r.AllDiesPer100!.Value, 10); Assert.Equal((1, 100), (r.AllDiesFailures!.Value, r.AllDiesCast!.Value));
        Assert.False(r.AllDiesComplete); Assert.Equal(["D2"], r.AllDiesMissing!);
    }

    [Fact]
    public void A_rate_needs_dates_both_sources_cover()
    {
        // M5: 10 PT-tested on 1 Nov; four PT rejects on 2 Nov, PT sheet covers 2 Nov only → no comparable dates, not 0 ÷ 10.
        var b = Small() with { StageDefects = [Sd(2, "PT", "Cram", 4)], Volumes = [new VolumeRow { Date = D(1), Model = "M", Basis = "PtTested", Quantity = 10, Sheet = "PT" }] };
        var row = AnalysisCalculator.ModelDefect(Ds(b), D(1), D(30), null, null, "rate").Rows.Single();
        Assert.Null(row.Rate); Assert.Null(row.Denominator); Assert.Contains("No comparable dates", row.RateUnavailable);
    }

    [Fact]
    public void Rework_rates_use_one_complete_denominator_and_count_every_operation_and_attempt()
    {
        // M6: register 100 + 200 machining pieces, model-wise only on day 1, three operations over both days → 1 per 100 (not 3).
        var b = Small() with
        {
            Register = [new RegisterDay { Date = D(1), GdcProduction = 100, MachiningProduction = 100 }, new RegisterDay { Date = D(2), GdcProduction = 100, MachiningProduction = 200 }],
            Volumes = [new VolumeRow { Date = D(1), Model = "M", Basis = "MachiningProcessed", Quantity = 100, Sheet = "MW" }],
            Rework = [new ReworkRow { Date = D(1), Cause = "Welding", Operations = 1 }, new ReworkRow { Date = D(2), Cause = "Welding", Operations = 2 }],
        };
        var r = AnalysisCalculator.Rework(Ds(b), D(1), D(30), null);
        Assert.Equal(1.0, r.OperationsPer100!.Value, 10); Assert.Equal(300L, r.MachiningPieces); Assert.Equal(0, r.OperationsExcluded);
        // One identified wheel with two welding operations in one row is a repeat.
        var two = Small() with { Rework = [new ReworkRow { Date = D(2), Cause = "Welding", Operations = 2, WheelId = "W1" }] };
        Assert.Equal(1.0, AnalysisCalculator.Rework(Ds(two), D(1), D(30), null).Measures.Single(m => m.Name == "Repeat attempts").Value!.Value);
        // Selecting only the recovery date still counts the wheel's earlier 15-minute attempt: 20 minutes, not 5.
        var w = Small() with { Rework = [new ReworkRow { Date = D(2), Cause = "Welding", Operations = 1, WheelId = "W1", Recovered = false, Minutes = 15 },
                                         new ReworkRow { Date = D(3), Cause = "Welding", Operations = 1, WheelId = "W1", Recovered = true, Minutes = 5 }] };
        Assert.Equal(20.0, AnalysisCalculator.Rework(Ds(w), D(3), D(3), null).Measures.Single(m => m.Name == "Minutes per recovered wheel").Value!.Value, 10);
    }

    [Fact]
    public void An_unconfirmed_zero_is_not_a_production_day()
    {
        // M7: GDC 0, not confirmed as no casting, 2 rejects → own status, no "÷ 0", left out of the period (4 ÷ 100 = 4%, not 6%).
        var b = Small() with { StageDefects = [], Volumes = [], Register = [
            new RegisterDay { Date = D(1), GdcProduction = 0, NoCastingConfirmed = false, WarmUp = 0, CastingDefects = 2, MachineSetting = 0, MrRegister = 0, CramMachining = 0, CramPt = 0, CramFinal = 0 },
            new RegisterDay { Date = D(2), GdcProduction = 100, WarmUp = 4, CastingDefects = 0, MachineSetting = 0, MrRegister = 0, CramMachining = 0, CramPt = 0, CramFinal = 0 }] };
        var r = AnalysisCalculator.Reconciliation(Ds(b), D(1), null);
        Assert.Equal("UnconfirmedZero", r.DayStatus);
        var overall = r.Rows.Single(x => x.Key == "overall");
        Assert.DoesNotContain("÷ 0", overall.Explanation); Assert.Null(overall.Register); Assert.Null(overall.Calculated);
        Assert.Equal(0.04, r.Period.OverallRate!.Value, 10);
        Assert.Equal([D(1)], r.Period.UnconfirmedZeroDays!); Assert.Equal(2, r.Period.UnconfirmedZeroRejects);
        Assert.Equal(0.04, AnalysisCalculator.CastingLoss(Ds(b), D(1), D(30)).CrRate!.Value, 10);
    }

    // ---------------- Fable check r4 ----------------
    [Fact]
    public void A_model_whose_rejects_all_fall_on_dates_without_a_count_has_no_rate()
    {
        // M1: cast counts on 1–5 Nov, model M's 10 GDC rejects on 10 and 12 Nov; another model stretches the sheet over 1–12 Nov.
        var b = Small() with { StageDefects = [Sd(1, "GDC", "CastingDefect", 1, "N"), Sd(10, "GDC", "CastingDefect", 4), Sd(12, "GDC", "CastingDefect", 6)],
            Volumes = [.. Enumerable.Range(1, 5).Select(d => new VolumeRow { Date = D(d), Model = "M", Basis = "Cast", Quantity = 100, Sheet = "MW" })] };
        var md = AnalysisCalculator.ModelDefect(Ds(b), D(1), D(30), null, "M", "rate");
        var row = md.Rows.Single(); Assert.Null(row.Rate); Assert.Contains("dates without", row.RateUnavailable);
        Assert.Null(md.Models.Single(m => m.Model == "M").GdcRate);
    }

    [Fact]
    public void Each_sheet_is_one_stage_and_class_in_Model_and_Defect_too()
    {
        // M2: Machining Stage rows on 1 and 10 Nov, Machine shop CRAM rows on 20 and 25 Nov, 100 machining pieces a day.
        var b = Small() with { StageDefects = [Sd(1, "MACHINING", "MachiningDefect", 2), Sd(10, "MACHINING", "MachiningDefect", 4), Sd(20, "MACHINING", "Cram", 1), Sd(25, "MACHINING", "Cram", 1)],
            Volumes = [.. Enumerable.Range(1, 30).Select(d => new VolumeRow { Date = D(d), Model = "M", Basis = "MachiningProcessed", Quantity = 100, Sheet = "MW" })] };
        var rows = AnalysisCalculator.ModelDefect(Ds(b), D(1), D(30), null, "M", "rate").Rows;
        Assert.Equal(1000L, rows.Single(r => r.Defect == "MachiningDefect defect").Denominator);   // 1–10 Nov, not 1–25
        Assert.Equal(600L, rows.Single(r => r.Defect == "Cram defect").Denominator);              // 20–25 Nov
        // Under a stage filter the Models table uses that stage's sheets only, like the rows.
        var m = AnalysisCalculator.ModelDefect(Ds(b), D(1), D(30), "MACHINING", null, "rate").Models.Single(x => x.Model == "M");
        Assert.Null(m.LaterPerMachiningPiece); Assert.Equal("no comparable dates", m.LaterRateNote); Assert.Equal("not in this filter", m.GdcRateNote);                                                     // the two sheets share no date: no rate, never a mixed one
    }

    [Fact]
    public void Die_rates_are_withheld_when_most_of_the_cohort_has_no_test_evidence()
    {
        // M3: runs recorded on 1 and 10 Nov only, no failures, 100 cast a day on 1–10 Nov.
        var t = new LeakTracker
        {
            Models = ["M"], CastByDate = [.. Enumerable.Range(1, 10).Select(d => new LeakCastByDateRow { Model = "M", CastingDate = D(d), Cast = 100 })],
            CastByDie = [new LeakCastByDieRow { Model = "M", Die = "A", Cast = 1000, From = D(1), To = D(10) }],
            TestDays = [new LeakTestDayRow { TestDate = D(1), Status = "Run" }, new LeakTestDayRow { TestDate = D(10), Status = "Run" }],
        };
        var r = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t)), "M", D(1), D(10));
        Assert.True(r.UntestedShareOfDieCast >= 0.5);
        Assert.Null(r.Dies.Single().Per100); Assert.Contains("without test evidence", r.Dies.Single().CastNote); Assert.Null(r.AllDiesPer100);
        // Failures on a casting date without a cast-by-date count are named beside the headline.
        var ncr = new LeakTracker
        {
            Models = ["M"], CastByDate = [new LeakCastByDateRow { Model = "M", CastingDate = D(1), Cast = 400 }],
            Daily = [new LeakDailyRow { TestDate = D(2), Model = "M", Die = "A", CastingDate = D(1), Failures = 1 }, new LeakDailyRow { TestDate = D(3), Model = "M", Die = "A", CastingDate = D(2), Failures = 6 }],
        };
        var r2 = AnalysisCalculator.AirLeakage(Ds(LeakSmall(ncr)), "M", null, null);
        Assert.Equal((1, 6), (r2.CohortFailures, r2.FailuresNotInRate));
    }

    [Fact]
    public void A_die_view_uses_the_model_s_lag_and_test_days()
    {
        // M4: die A fails the same day, die B six days later: the die A view keeps the model's window and test days.
        var t = new LeakTracker
        {
            Models = ["M"], CastByDate = [.. Enumerable.Range(1, 12).Select(d => new LeakCastByDateRow { Model = "M", CastingDate = D(d), Cast = 100 })],
            Daily = [new LeakDailyRow { TestDate = D(3), Model = "M", Die = "A", CastingDate = D(3), Failures = 1 }, new LeakDailyRow { TestDate = D(12), Model = "M", Die = "B", CastingDate = D(6), Failures = 9 }],
        };
        var model = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t)), "M", D(1), D(12));
        var dieA = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t)), "M", D(1), D(12), "A");
        Assert.Equal(model.ProvisionalDays, dieA.ProvisionalDays);
        Assert.Equal(model.CastingDates.Select(x => x.Status), dieA.CastingDates.Select(x => x.Status));
        Assert.Equal("RunNoFailures", dieA.TestDays.Single(x => x.Date == D(12)).Status);          // another die's failure shows the test ran
    }

    [Fact]
    public void Rework_denominator_never_depends_on_the_cause_filter_or_on_machining_after_the_sheet_ends()
    {
        // M5: 10 operations on 1 Nov (welding); model-wise count only that day; register 100 a day on 1–10 Nov; rework sheet 1–10 Nov.
        var b = Small() with
        {
            Register = [.. Enumerable.Range(1, 12).Select(d => new RegisterDay { Date = D(d), GdcProduction = 100, MachiningProduction = 100 })],
            Volumes = [new VolumeRow { Date = D(1), Model = "M", Basis = "MachiningProcessed", Quantity = 100, Sheet = "MW" }],
            Rework = [new ReworkRow { Date = D(1), Cause = "Welding", Operations = 10 }, new ReworkRow { Date = D(10), Cause = "Runout", Operations = 5 }],
        };
        var all = AnalysisCalculator.Rework(Ds(b), D(1), D(12), null);
        Assert.Equal(1000L, all.MachiningPieces); Assert.Equal(1.5, all.OperationsPer100!.Value, 10);  // register 1–10 Nov (the sheet's dates), not 1–12
        var welding = AnalysisCalculator.Rework(Ds(b), D(1), D(12), "Welding");
        Assert.Equal(1000L, welding.MachiningPieces); Assert.Equal(1.0, welding.OperationsPer100!.Value, 10);
        var none = AnalysisCalculator.Rework(Ds(b), D(11), D(12), null);                         // dates after the rework sheet: say so
        Assert.Null(none.OperationsPer100); Assert.Equal("No rework records in these dates", none.MachiningPiecesSource);
    }

    [Fact]
    public void Test_log_scopes_dies_and_class_placement_are_consistent()
    {
        // L5: a model's own NotRun over an all-models Run is an override (no evidence), not a conflict.
        var t = new LeakTracker
        {
            Models = ["M"], CastByDate = [new LeakCastByDateRow { Model = "M", CastingDate = D(2), Cast = 100 }],
            TestDays = [new LeakTestDayRow { TestDate = D(3), Status = "Run" }, new LeakTestDayRow { TestDate = D(3), Model = "M", Status = "NotRun" }],
        };
        var r = AnalysisCalculator.AirLeakage(Ds(LeakSmall(t)), "M", null, null);
        Assert.NotEqual("Conflict", r.TestDays.Single(x => x.Date == D(3)).Status); Assert.DoesNotContain(r.Header.Missing, m => m.Contains("contradicts")); Assert.Null(r.CohortPer100);
        // L6: "a " in the matrix and "A" in the daily sheet are one die.
        var d = new LeakTracker
        {
            Models = ["M"], CastByDate = [new LeakCastByDateRow { Model = "M", CastingDate = D(2), Cast = 100 }],
            CastByDie = [new LeakCastByDieRow { Model = "M", Die = "a ", Cast = 100, From = D(1), To = D(30) }],
            Daily = [new LeakDailyRow { TestDate = D(3), Model = "M", Die = "A", CastingDate = D(2), Failures = 2 }],
        };
        var rd = AnalysisCalculator.AirLeakage(Ds(LeakSmall(d)), "M", null, null);
        Assert.Single(rd.AllDies); Assert.True(rd.AllDiesComplete);
        // L4: machining defects outside MACHINING, warm-up outside GDC and a twice-recorded test date are refused.
        var bad = Small() with { StageDefects = [Sd(2, "PT", "MachiningDefect", 1), Sd(2, "FINAL", "WarmUp", 1)],
            Leak = new LeakTracker { TestDays = [new LeakTestDayRow { TestDate = D(3), Status = "Run" }, new LeakTestDayRow { TestDate = D(3), Status = "NotRun" }] } };
        var problems = AnalysisValidator.Validate(bad);
        Assert.Contains(problems, x => x.Message.Contains("Machining Stage sheet")); Assert.Contains(problems, x => x.Message.Contains("Warm-up is read"));
        Assert.Contains(problems, x => x.Table == "leak.testDays" && x.Message.Contains("twice"));
    }

    // ---------------- helpers ----------------
    private static readonly CurrentUser Admin = new(1, "A1", RoleNames.Administrator);

    private static AnalysisBundle Small() => new()
    {
        Source = "SYNTHETIC unit fixture", PeriodFrom = D(1), PeriodTo = D(30), DataThrough = D(3), ShopCodes = ["GDC", "CNC", "PRE", "FINAL"],
        Register = [new RegisterDay { Date = D(2), GdcProduction = 500, WarmUp = 10, CastingDefects = 20, MachineSetting = 4, CrRegister = 34, MachiningProduction = 400, MrRegister = 6, CramMachining = 0, CramPt = 1, CramFinal = 1 }],
        StageDefects = [new StageDefectRow { Date = D(2), Model = "AX-14", Stage = "GDC", Defect = "Cold Shot", DefectClass = "CastingDefect", Quantity = 20, Sheet = "GDC Stage" }],
        Volumes = [new VolumeRow { Date = D(2), Model = "AX-14", Basis = "Cast", Quantity = 500, Sheet = "Model-wise production" }],
    };

    private static (AnalysisService Svc, MemoryAnalysisStore Store) Service(bool admin, int[]? supervisorShops = null)
    {
        var store = new MemoryAnalysisStore();
        var master = DispatchProxy.Create<IMasterData, MasterProxy>(); ((MasterProxy)(object)master).SupervisorShops = supervisorShops ?? [1, 2, 3, 4];
        return (new AnalysisService(store, new ShopAccessGuard(master), TimeProvider.System), store);
    }

    /// <summary>The two IMasterData calls the shop guard makes; anything else is not used by the analysis service.</summary>
    public class MasterProxy : DispatchProxy
    {
        public int[] SupervisorShops = [];
        private static readonly IReadOnlyList<Shop> Shops = [new Shop { Id = 1, ShopCode = "GDC", IsActive = true }, new Shop { Id = 2, ShopCode = "CNC", IsActive = true },
            new Shop { Id = 3, ShopCode = "PRE", IsActive = true }, new Shop { Id = 4, ShopCode = "FINAL", IsActive = true }];
        protected override object? Invoke(MethodInfo? m, object?[]? args) => m!.Name switch
        {
            nameof(IMasterData.GetAllShopsAsync) => Task.FromResult(Shops),
            nameof(IMasterData.GetUserShopIdsAsync) => Task.FromResult<IReadOnlyList<int>>(SupervisorShops),
            _ => throw new NotSupportedException(m.Name),
        };
    }

    public sealed class MemoryAnalysisStore : IAnalysisDatasetStore
    {
        private StoredAnalysisDataset? _current;
        public Task<StoredAnalysisDataset?> GetCurrentAsync(string kind, CancellationToken ct = default) => Task.FromResult(_current);
        public Task<(PublishConflict Conflict, StoredAnalysisDataset? Current)> PublishAsync(string kind, StoredAnalysisDataset next, Guid? basedOn, bool confirmPeriodChange, CancellationToken ct = default)
        {
            if (_current?.Revision != basedOn) return Task.FromResult((PublishConflict.RevisionChanged, _current));
            if (_current is not null && !confirmPeriodChange && (_current.Bundle.PeriodFrom != next.Bundle.PeriodFrom || _current.Bundle.PeriodTo != next.Bundle.PeriodTo))
                return Task.FromResult((PublishConflict.PeriodChanged, _current));
            _current = next; return Task.FromResult<(PublishConflict, StoredAnalysisDataset?)>((PublishConflict.None, next));
        }
    }
}
