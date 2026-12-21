using Quality.Core.Register;

namespace Quality.Tests.Unit;

/// <summary>R83 (the plant reviewer's review of 14 Dec and the plant's written answers), on SYNTHETIC cases: the Machine Shop's MR and CRAM need the
/// casting date, an unreadable cavity is kept on HOLD, the Start screen asks Quality makers for no machines, and the HOD's correction
/// days after month-end end on the 2nd.</summary>
public sealed class RegisterR83RuleTests
{
    private static RegisterPayload R(string cat, string found, DateOnly? cast = null, int? die = 7) =>
        new() { Category = cat, Quantity = 1, DetectionStage = found, SourceStage = cat == RejectCategory.MR || cat == RejectCategory.Setting ? Stages.Machining : Stages.Gdc, DieId = die, CastingDate = cast };

    [Fact]
    public void R83_plant_workflow_defaults_and_settings_win()
    {
        var plant = new RegisterOptions(null, true, ApprovalLevels: 2);
        var oneLevel = new RegisterOptions(null, true);
        Assert.Equal((true, false), (plant.CastingDateAtMachining, plant.MachinesAtStart));
        Assert.Equal((false, true), (oneLevel.CastingDateAtMachining, oneLevel.MachinesAtStart));
        Assert.True((plant with { MachinesAtStartSetting = true }).MachinesAtStart);
        Assert.False((plant with { CastingDateAtMachiningSetting = false }).CastingDateAtMachining);
    }

    [Fact]
    public void R83_Machine_Shop_MR_and_CRAM_need_the_casting_date_older_records_keep_theirs()
    {
        var plant = new RegisterOptions(null, true, ApprovalLevels: 2);
        var d = new DateOnly(2034, 8, 7);
        Assert.Equal([PunchRules.CastingDateNeeded], PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.MR, Stages.Machining)));
        Assert.Equal([PunchRules.CastingDateNeeded], PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.CRAM, Stages.Machining)));
        Assert.Empty(PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.MR, Stages.Machining, d)));
        // setting usage, and rejects found elsewhere (PT/FI ask date AND shift through their own rule), are not this rule's
        Assert.Empty(PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.Setting, Stages.Machining) with { Quantity = 3 }));
        Assert.Empty(PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.CRAM, Stages.PreTreatment)));
        // an older record of the same category with no casting date keeps it when corrected; one that had it cannot drop it
        Assert.Empty(PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.MR, Stages.Machining), R(RejectCategory.MR, Stages.Machining)));
        Assert.Equal([PunchRules.CastingDateNeeded], PunchRules.Check(plant, RegisterKinds.Rejection, R(RejectCategory.MR, Stages.Machining), R(RejectCategory.MR, Stages.Machining, d)));
        // off: as before
        Assert.Empty(PunchRules.Check(plant with { CastingDateAtMachiningSetting = false }, RegisterKinds.Rejection, R(RejectCategory.MR, Stages.Machining)));
    }

    [Fact]
    public void R83_the_casting_date_is_valid_at_the_Machine_Shop_only_for_MR_and_CRAM_and_never_with_a_shift()
    {
        RegisterPayload P(string cat, DateOnly? cast, string? shift = null) => R(cat, Stages.Machining, cast) with { MachineId = 1, Defect = cat == RejectCategory.Setting ? null : "X", CastingShift = shift };
        var d = new DateOnly(2034, 8, 7);
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rejection, P(RejectCategory.MR, d)));
        Assert.Empty(RegisterValidation.Validate(RegisterKinds.Rejection, P(RejectCategory.CRAM, d)));
        Assert.NotEmpty(RegisterValidation.Validate(RegisterKinds.Rejection, P(RejectCategory.MR, d, "S1")));
        Assert.NotEmpty(RegisterValidation.Validate(RegisterKinds.Rejection, P(RejectCategory.Setting, d) with { Quantity = 2 }));
    }

    [Fact]
    public void R83_an_unreadable_cavity_is_kept_on_HOLD()
    {
        var plant = new RegisterOptions(null, true, ApprovalLevels: 2);
        var p = R(RejectCategory.CRAM, Stages.Final, die: null) with { CavityUnreadable = true };
        Assert.Equal([PunchRules.CavityUnreadable], PunchRules.Check(plant, RegisterKinds.Rejection, p));
        Assert.Contains("Keep it on HOLD", PunchRules.CavityUnreadable);
    }

    [Fact]
    public void R83_month_end_HOD_days_end_on_the_2nd()
    {
        var o = new RegisterOptions(null, true, ApprovalLevels: 2, MonthEndLockDays: 0, MonthEndHodDays: 2);
        Assert.Equal(new DateOnly(2027, 1, 1), o.LockedFrom(new DateOnly(2026, 12, 31)));
        Assert.Equal(new DateOnly(2027, 1, 3), o.FinalFrom(new DateOnly(2026, 12, 1)));
        Assert.Null(new RegisterOptions(null, true, MonthEndLockDays: 0).FinalFrom(new DateOnly(2026, 12, 1)));
    }

    [Fact]
    public void R83f_M1_the_HOLD_rule_stands_on_its_own_for_older_records()
    {
        // Astra R83 M1: an older record without a die (same category) let a correction, rebook or amendment newly declare the cavity
        // unreadable. Now only a record ALREADY booked as unreadable keeps that; any other record is refused with the HOLD rule.
        var plant = new RegisterOptions(null, true, ApprovalLevels: 2) with { CastingDateAtMachiningSetting = false };
        var d = new DateOnly(2034, 8, 7);
        var noDie = R(RejectCategory.MR, Stages.Machining, d, die: null);
        var unread = noDie with { CavityUnreadable = true };
        Assert.Equal([PunchRules.CavityUnreadable], PunchRules.Check(plant, RegisterKinds.Rejection, unread, noDie));            // newly declared
        Assert.Equal([PunchRules.CavityUnreadable], PunchRules.Check(plant, RegisterKinds.Rejection, unread));                   // new punch
        Assert.Empty(PunchRules.Check(plant, RegisterKinds.Rejection, unread, unread));                                         // kept as booked
        Assert.Empty(PunchRules.Check(plant, RegisterKinds.Rejection, noDie, noDie));                                           // missing die kept
        Assert.Equal([PunchRules.CavityUnreadable], PunchRules.Check(plant, RegisterKinds.Rejection, unread with { Category = RejectCategory.CRAM }, unread)); // other category
        // the plant's exception rule (when set) still books it
        Assert.Empty(PunchRules.Check(plant with { UnreadableCavityAllowed = true }, RegisterKinds.Rejection, unread, noDie));
    }

    [Fact]
    public void R83f_L1_a_missing_CRAM_cavity_is_never_offered_tick_unreadable_under_the_HOLD_rule()
    {
        var model = new ModelInfo(1, "SYN-MODEL", true, [new DieInfo(7, 1, "1", true)]);
        var pt = new Station("PT-INSP", 3, "PT", [RegisterKinds.Rejection], true, Stages.PreTreatment);
        var p = new RegisterPayload { Category = RejectCategory.CRAM, Quantity = 1, DetectionStage = Stages.PreTreatment, SourceStage = Stages.Gdc, ModelId = 1 };
        Assert.Equal([RegisterMasterRules.DieNeeded], RegisterMasterRules.Check([model], pt, RegisterKinds.Rejection, p, hold: true));
        Assert.Equal([RegisterMasterRules.DieOrUnreadable], RegisterMasterRules.Check([model], pt, RegisterKinds.Rejection, p));
        // a casting reject at the GDC is not under the HOLD rule: its message is unchanged
        Assert.Equal([RegisterMasterRules.DieOrUnreadable], RegisterMasterRules.Check([model], pt, RegisterKinds.Rejection, p with { Category = RejectCategory.Casting }, hold: true));
    }

    [Fact]
    public void R83f_M4_the_month_end_settings_need_lock_days_of_0_or_more()
    {
        // Astra R83 M4 / Fable L6: lock -1 (which turned the lock off) beside HOD days 2 passed the start-up check
        Assert.NotNull(new RegisterOptions(null, true, MonthEndLockDays: -1, MonthEndHodDays: 2).MonthEndProblem());
        Assert.NotNull(new RegisterOptions(null, true, MonthEndLockDays: -1).MonthEndProblem());
        Assert.NotNull(new RegisterOptions(null, true, MonthEndHodDays: 2).MonthEndProblem());
        Assert.NotNull(new RegisterOptions(null, true, MonthEndLockDays: 3, MonthEndHodDays: 2).MonthEndProblem());
        Assert.NotNull(new RegisterOptions(null, true, MonthEndLockDays: 0, MonthEndHodDays: -1).MonthEndProblem());
        Assert.Null(new RegisterOptions(null, true, MonthEndLockDays: 0, MonthEndHodDays: 2).MonthEndProblem());
        Assert.Null(new RegisterOptions(null, true, MonthEndLockDays: 2).MonthEndProblem());
        Assert.Null(new RegisterOptions(null, true).MonthEndProblem());
    }

    [Fact]
    public void R83f_L10_the_oldest_casting_date_follows_the_plant_workflow_unless_set()
    {
        Assert.Equal(366, new RegisterOptions(null, true, ApprovalLevels: 2).CastingDateMaxAgeDays);
        Assert.Null(new RegisterOptions(null, true).CastingDateMaxAgeDays);
        Assert.Equal(90, new RegisterOptions(null, true, ApprovalLevels: 2, CastingDateMaxAgeSetting: 90).CastingDateMaxAgeDays);
        Assert.Null(new RegisterOptions(null, true, ApprovalLevels: 2, CastingDateMaxAgeSetting: 0).CastingDateMaxAgeDays);
    }
}
