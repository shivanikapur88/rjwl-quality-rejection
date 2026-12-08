using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Quality.Core.Register;
using Xunit;

namespace Quality.Tests.Integration;

/// <summary>
/// R59 revised (plant answers of 7 Dec, brief of 8 Dec): the counting and punching rules end to end through the API, with the
/// plant workflow (two levels) and its punch rules on. SYNTHETIC data only.
/// </summary>
public sealed partial class RegisterTests
{
    /// <summary>Every entry of the day in the shop: the Section Incharge verifies what is submitted, then the HOD approves.</summary>
    private static async Task VerifyThenApproveAll(HttpClient verifier, HttpClient hod, int shopId, DateOnly d, string shift)
    {
        foreach (var (who, status, decision) in new[] { (verifier, SubmissionStatus.Submitted, Decisions.Verify), (hod, SubmissionStatus.Verified, Decisions.Approve) })
        {
            var list = await Get(who, $"/api/register/submissions?shopId={shopId}&from={d:yyyy-MM-dd}&to={d:yyyy-MM-dd}&shift={shift}&status={status}");
            Assert.Equal(HttpStatusCode.OK, list.Status);
            foreach (var v in list.Body.EnumerateArray())
            {
                var s = v.GetProperty("submission");
                var r = await Decide(who, s.GetProperty("submissionId").GetGuid(), s.GetProperty("currentVersion").GetInt32(), decision);
                Assert.True(r.Status == HttpStatusCode.OK, r.ToString());
            }
        }
    }

    [Fact]
    public async Task R59rev_one_punch_is_one_wheel_and_MR_and_CRAM_need_the_cavity()
    {
        var D = new DateOnly(2034, 3, 2);
        await using var fl = await FloorAsync(D, "R59R1", levels: 2, plantPunch: true);
        var ctx = (await Get(fl.OpM, $"/api/register/context?date={D:yyyy-MM-dd}")).Body.GetProperty("context");
        Assert.Equal((true, true, false), (ctx.GetProperty("oneWheelPerPunch").GetBoolean(), ctx.GetProperty("cavityRequired").GetBoolean(), ctx.GetProperty("unreadableCavityAllowed").GetBoolean()));
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);

        // ten wheels are ten punches: a punch of 2 is refused; one of 1 is booked
        var two = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 2, "CHATTERING", model: fl.Model, die: fl.Die1));
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_entry"), (two.Status, two.Code));
        Assert.Contains(PunchRules.OneWheel, Title(two));
        // MR needs the cavity: none, or an unreadable one, is refused (the screen keeps the draft for Quality)
        var none = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model));
        Assert.Contains(PunchRules.CavityNeeded, Title(none));
        var unread = Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model) with { CavityUnreadable = true };
        Assert.Contains(PunchRules.CavityUnreadable, Title(await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, unread)));
        var cramNoDie = await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.CRAM, "MC", "GDC", 1, "AIR LEAKAGE", model: fl.Model));
        Assert.Equal(HttpStatusCode.BadRequest, cramNoDie.Status);
        var mr = await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model, die: fl.Die1));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.CRAM, "MC", "GDC", 1, "AIR LEAKAGE", model: fl.Model, die: fl.Die2));
        // machine-setting usage is an operational count: it keeps its quantity
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.Setting, "MC", "MC", 3, model: fl.Model));
        // a correction cannot turn one punch into several wheels, nor drop the cavity
        var toTwo = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{mr}/versions", new CorrectRequest(1, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 2, "CHATTERING", model: fl.Model, die: fl.Die1), "recount")));
        Assert.Contains(PunchRules.OneWheel, Title(toTwo));
        var noCav = await Read(await fl.OpM.PostAsJsonAsync($"/api/register/submissions/{mr}/versions", new CorrectRequest(1, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model), "die")));
        Assert.Contains(PunchRules.CavityNeeded, Title(noCav));
    }

    [Fact]
    public async Task R59rev_an_unreadable_cavity_is_booked_once_the_plant_sets_its_exception_rule()
    {
        var D = new DateOnly(2034, 3, 3);
        await using var fl = await FloorAsync(D, "R59R2", levels: 2, plantPunch: true, extra: new Dictionary<string, string?> { ["Register:UnreadableCavityAllowed"] = "true" });
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        var unread = Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model) with { CavityUnreadable = true };
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, unread);
        // never a cavity left blank without saying so
        Assert.Contains(PunchRules.CavityNeeded, Title(await Submit(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.MR, "MC", "MC", 1, "CHATTERING", model: fl.Model))));
    }

    /// <summary>The morning headline under the plant's counting rules: total rejection in wheels with Warm-Up once and setting at 0;
    /// total rework in operations with RCM once ("of which RCM"); pending as bookings split by who must act.</summary>
    [Fact]
    public async Task R59rev_the_headline_counts_Warm_Up_once_setting_zero_and_RCM_inside_total_rework()
    {
        var D = new DateOnly(2034, 3, 4);
        await using var fl = await FloorAsync(D, "R59R3", levels: 2, plantPunch: true);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpG, "GDC-CAST", D, "A", fl.G1)).Status);
        Assert.Equal(HttpStatusCode.OK, (await Start(fl.OpM, "MC-LINE", D, "A", fl.M1)).Status);
        foreach (var _ in Enumerable.Range(0, 3)) await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.WarmUp, "GDC", "GDC", 1, model: fl.Model, die: fl.Die1));
        foreach (var _ in Enumerable.Range(0, 2)) await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rejection, Rej(fl.G1, RejectCategory.Casting, "GDC", "GDC", 1, "Cold Shot", model: fl.Model, die: fl.Die1));
        await Punch(fl.OpG, "GDC-CAST", D, "A", RegisterKinds.Rework, Matrix("G12", "1", "WELD", "Weld fault 1", 2, fl.Model, Stages.Gdc));   // RCM: 2 operations
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rejection, Rej(fl.M1, RejectCategory.Setting, "MC", "MC", 4, model: fl.Model));
        await Punch(fl.OpM, "MC-LINE", D, "A", RegisterKinds.Rework, Matrix("G3B4", "3B", "WELD", "Weld fault 1", 1, fl.Model, Stages.Machining));

        var before = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("figures");
        Assert.Equal((0, 5, 8, 0), (before.GetProperty("rejectedApproved").GetInt32(), before.GetProperty("rejectedAwaitingSignOff").GetInt32(),   // 3 Warm-Up + 2 casting; setting 0
            before.GetProperty("awaitingVerification").GetInt32(), before.GetProperty("awaitingApproval").GetInt32()));                         // eight bookings to verify

        await VerifyThenApproveAll(fl.SupA, fl.Pqm, fl.Gdc, D, "A");
        await VerifyThenApproveAll(fl.SupA, fl.Pqm, fl.Cnc, D, "A");
        var f = (await Get(fl.Mgmt, $"/api/register/reports/morning?date={D:yyyy-MM-dd}")).Body.GetProperty("figures");
        Assert.Equal((5, 3, 4), (f.GetProperty("rejectedApproved").GetInt32(), f.GetProperty("warmUpApproved").GetInt32(), f.GetProperty("settingApproved").GetInt32()));
        Assert.Equal((3, 2), (f.GetProperty("reworkOperationsApproved").GetInt32(), f.GetProperty("rcmOperationsApproved").GetInt32()));
        Assert.Equal((0, 0, 0), (f.GetProperty("awaitingVerification").GetInt32(), f.GetProperty("awaitingApproval").GetInt32(), f.GetProperty("adjustmentsAwaitingApproval").GetInt32()));

        // the sheet bridge: GDC printed subtotal 2 beside the headline 5; setting usage 4 adds 0; RCM once inside total rework
        var views = (await Get(fl.Pqm, $"/api/register/sheets/views?from={D:yyyy-MM-dd}&to={D:yyyy-MM-dd}")).Body;
        var bridge = views.GetProperty("bridge").EnumerateArray().ToDictionary(b => b.GetProperty("measure").GetString()!);
        Assert.Equal((2, 2), (bridge["GDC casting defects"].GetProperty("printedQty").GetInt32(), bridge["GDC casting defects"].GetProperty("headlineQty").GetInt32()));
        Assert.Equal((5, 5), (bridge["Total rejection"].GetProperty("printedQty").GetInt32(), bridge["Total rejection"].GetProperty("headlineQty").GetInt32()));
        Assert.Equal((4, 0), (bridge["Setting usage"].GetProperty("headlineQty").GetInt32(), bridge["Setting usage"].GetProperty("dprQty").GetInt32()));
        Assert.Equal(3, bridge["Rework operations"].GetProperty("headlineQty").GetInt32());
        Assert.Equal(2, bridge["RCM"].GetProperty("headlineQty").GetInt32());
        Assert.All(bridge.Values, b => Assert.True(b.GetProperty("agrees").GetBoolean(), b.GetProperty("measure").GetString()));
    }

    /// <summary>The CRAM lists the plant confirmed: Machining Air Leakage and Run Out; PT Porosity and Run Out; FI Porosity, Over Die
    /// Coat, Paint Peel Off and Over DFT (each stage's other post-casting options retired, never deleted).</summary>
    [Fact]
    public async Task R59rev_the_stage_specific_CRAM_options_are_the_confirmed_lists()
    {
        var D = new DateOnly(2034, 3, 5);
        await using var fl = await FloorAsync(D, "R59R4", levels: 2, plantPunch: true);
        var cat = (await Get(fl.Pqm, "/api/register/catalogue")).Body;   // a reviewer reads every stage's list
        string[] Specific = ["AIR LEAKAGE", "RUN OUT", "POROSITY", "OVER DIE COAT", "PAINT PEEL OFF", "OVER DFT"];
        string[] At(string station) => cat.GetProperty(station).EnumerateArray()
            .Where(o => o.GetProperty("category").GetString() == RejectCategory.CRAM && Specific.Contains(o.GetProperty("name").GetString()!.ToUpperInvariant()))
            .Select(o => o.GetProperty("name").GetString()!.ToUpperInvariant()).Order().ToArray();
        Assert.Equal(["AIR LEAKAGE", "RUN OUT"], At("MC-LINE"));
        Assert.Equal(["POROSITY", "RUN OUT"], At("PT-INSP"));
        Assert.Equal(["OVER DFT", "OVER DIE COAT", "PAINT PEEL OFF", "POROSITY"], At("FI-INSP"));
    }
}
