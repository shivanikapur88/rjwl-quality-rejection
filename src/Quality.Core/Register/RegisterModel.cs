using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Quality.Core.Register;

/// <summary>
/// Paperless shop-floor register (db/19). A shop-floor fact (a rejection, a production count, a leak test, a rework operation,
/// a transfer or return, a WIP count) is punched by an operator as a SUBMISSION with a durable id chosen on the device. A
/// Quality Manager ratifies and approves one exact version of it, returns it for correction, or voids it as a duplicate. An
/// approved submission is POSTED and never edited: a later change is a linked amendment or reversal, itself approved.
/// </summary>
public static class RegisterKinds
{
    public const string Rejection = "Rejection", Production = "Production", LeakTest = "LeakTest", Rework = "Rework", Transfer = "Transfer", WipCount = "WipCount";
    public static readonly IReadOnlyList<string> All = [Rejection, Production, LeakTest, Rework, Transfer, WipCount];
}

/// <summary>Register roles. Existing accounts keep their role and id; the mapping is in <see cref="RegisterRoleMap"/>.</summary>
public static class RegisterRoles
{
    public const string Operator = "Operator", QualityManager = "QualityManager", PlantQualityManager = "PlantQualityManager", Management = "Management", None = "None";
}

/// <summary>
/// Existing role -> register role. QualityInspector punches as an Operator (station-filtered); Supervisor ratifies as a Quality
/// Manager for the shops assigned to them, under their own name; PlantQualityManager (new, db/19) covers every shop, resolves,
/// approves amendments and reopens closed shifts; Management (new, db/19) reads reports only. Administrator manages accounts
/// and masters and has no register rights (separation of duties).
/// </summary>
public static class RegisterRoleMap
{
    public const string PlantQualityManagerRoleName = Common.RoleNames.PlantQualityManager, ManagementRoleName = Common.RoleNames.Management;
    public static string For(string accountRole) => accountRole switch
    {
        Common.RoleNames.QualityInspector => RegisterRoles.Operator,
        Common.RoleNames.Supervisor => RegisterRoles.QualityManager,
        PlantQualityManagerRoleName => RegisterRoles.PlantQualityManager,
        ManagementRoleName => RegisterRoles.Management,
        _ => RegisterRoles.None,
    };
}

public static class SubmissionStatus
{
    /// <summary>R55: Verified = the verifier (Section Incharge) recorded "Correct Entry"; the approver (HOD) has not decided yet.
    /// Used only with two approval levels (<see cref="RegisterOptions.ApprovalLevels"/> = 2).</summary>
    public const string Submitted = "Submitted", Verified = "Verified", Returned = "Returned", Approved = "Approved", Voided = "Voided";
    /// <summary>Waiting on a reviewer (verification or approval): not yet a posted fact.</summary>
    public static bool IsAwaitingReview(string? s) => s is Submitted or Verified;
}

/// <summary>Verify = "Correct Entry" (two-level workflow); Return = "Wrong Entry" / returned for correction; Approve = final
/// approval of the exact version; Void = a duplicate.</summary>
public static class Decisions
{
    public const string Verify = "Verify", Approve = "Approve", Return = "Return", Void = "Void";
    /// <summary>R59 revised (plant rule, 7 Dec): the Section Incharge's rework result (PASS or FAIL), one per version of a rework
    /// booking. It records who decided and when; it is NOT a status decision (Correct Entry / Wrong Entry) and changes no figure.</summary>
    public const string ReworkPass = "ReworkPass", ReworkFail = "ReworkFail";
    public static bool IsOutcome(string d) => d is ReworkPass or ReworkFail;
}

/// <summary>R55: why an entry was returned ("Wrong Entry"). The list is the plant's to confirm (docs/register/PLANT_DECISIONS_R55.md, question 11).</summary>
public static class ReturnReasons
{
    public const string WrongDefect = "WrongDefect", WrongQuantity = "WrongQuantity", WrongModel = "WrongModel", WrongStage = "WrongStage", WrongDateShift = "WrongDateShift", Other = "Other";
    public static readonly IReadOnlyList<string> All = [WrongDefect, WrongQuantity, WrongModel, WrongStage, WrongDateShift, Other];
}

/// <summary>Reject categories. CR = warm-up + casting defects. R59 revised (plant rule, 7 Dec): machine setting is an OPERATIONAL
/// count of wheels used to set a machine. It adds ZERO to MR, CR and total rejection (those wheels are already counted among the
/// casting defects), so it is kept apart from every rejection figure and reported only as "setting usage".</summary>
public static class RejectCategory
{
    public const string WarmUp = "WarmUp", Setting = "Setting", Casting = "Casting", MR = "MR", CRAM = "CRAM";
    public static readonly IReadOnlyList<string> All = [WarmUp, Setting, Casting, MR, CRAM];
    public static bool IsCr(string? c) => c is WarmUp or Casting;
    /// <summary>R59 revised: whether a booking of this category counts in rejection figures (every category but setting usage).</summary>
    public static bool CountsAsRejection(string? c) => c is not Setting;
}

/// <summary>Where a defect was FOUND (detection stage) is kept apart from where it was MADE (source stage).</summary>
public static class Stages
{
    public const string Gdc = "GDC", Machining = "MC", PreTreatment = "PT", Final = "FI", Leak = "LEAK", HeatTreatment = "HT";
    /// <summary>R59: Post Operations (booking point 2): casting defects found after casting and before machining; its own list, no warm-up.</summary>
    public const string PostOps = "PO";
    /// <summary>Stages where rejects are punched (each has its own defect sheet). R59: Post Operations added.</summary>
    public static readonly IReadOnlyList<string> Detection = [Gdc, PostOps, Machining, PreTreatment, Final];
    /// <summary>R59: stages where no machine is booked on a reject (the casting date and shift may be recorded instead).</summary>
    public static bool NoMachine(string? s) => s is PostOps or PreTreatment or Final;
    public static readonly IReadOnlyList<string> Rework = [Gdc, Machining, PreTreatment, Final];
    public static readonly IReadOnlyList<string> Source = [Gdc, Machining];
    public static readonly IReadOnlyList<string> Locations = [Gdc, HeatTreatment, Machining, PreTreatment, Final, "STORE", "CUSTOMER"];
    /// <summary>R59: where a rework operation was physically done (kept apart from the booking point that booked it).</summary>
    public static readonly IReadOnlyList<string> WorkLocations = [Gdc, PostOps, HeatTreatment, Machining, PreTreatment, Final, "RCM", "STORE"];
}

/// <summary>One punched fact. Which fields are required depends on the kind (<see cref="RegisterValidation"/>).</summary>
public sealed record RegisterPayload
{
    // Advisory provenance from the client, never an authority for a count or an approval.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SelectionTrace? SelectionTrace { get; init; }
    public int? MachineId { get; init; }
    /// <summary>The model (part) of this production or reject, from the model master.</summary>
    public int? ModelId { get; init; }
    /// <summary>The die (model + cavity no.) that cast the wheel: on casting production, warm-up, casting and CRAM rejects.</summary>
    public int? DieId { get; init; }
    public int? Quantity { get; init; }
    public string? Category { get; init; }
    public string? DetectionStage { get; init; }
    public string? SourceStage { get; init; }
    public string? Defect { get; init; }
    /// <summary>Production: parts made this machine-shift. 0 is a CONFIRMED zero; a missing count is never a zero.</summary>
    public int? Produced { get; init; }
    // Absent on historical net counts. Do not change their signed JSON.
    public bool? GrossMachining { get; init; }
    public string? CastingCell { get; init; }
    public string? ProductionStage { get; init; }
    /// <summary>Production: the operator confirms this machine-shift had no rejects (needed when it ran and nothing was punched).</summary>
    public bool? NoRejectsConfirmed { get; init; }
    public string? WheelId { get; init; }
    public DateOnly? CastingDate { get; init; }
    /// <summary>R55 (plant, 7 Dec): a reject found at PT or FI records when the wheel was cast (date and shift) instead of a machine.</summary>
    public string? CastingShift { get; init; }
    public string? LeakResult { get; init; }
    /// <summary>Rework: the stage where it was done (GDC = RCM stage, MC, PT, FI), as in Detailed Rework Data.</summary>
    public string? ReworkStage { get; init; }
    public string? ReworkOperation { get; init; }
    public int? Operations { get; init; }
    public string? FromLocation { get; init; }
    public string? ToLocation { get; init; }
    public string? Direction { get; init; }
    public string? WipLocation { get; init; }
    /// <summary>Opening or Closing at the production-day boundary. Older and intermediate counts are snapshots.</summary>
    public string? WipBoundary { get; init; }
    public int? CountedQuantity { get; init; }
    public string? HoldTag { get; init; }
    public string? Remarks { get; init; }
    // Preserved in each immutable version, alongside the server's independent CreatedAt.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DeviceCapturedAt { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? DetectionSource { get; init; }
    public string? DetectionShift { get; init; }
    public string? DetectedLocal { get; init; }
    /// <summary>R59: the booking point (1, 2, 3A, 3B, 4, 5) a matrix rework was booked at; on a reject, if sent, it must be the one its
    /// stage and category give. Old bookings have none.</summary>
    public string? BookingPoint { get; init; }
    /// <summary>R59: the catalogue version the maker's screen offered (kept with the booking; a later catalogue never rewrites it).</summary>
    public int? CatalogueVersion { get; init; }
    /// <summary>R59: where a rework operation was physically done, apart from the booking point.</summary>
    public string? WorkLocation { get; init; }
    /// <summary>R59: the cavity number on the wheel could not be read. The reject is booked against the model with no die, and is
    /// reported as "cavity unreadable" (never as a die). Kept apart from the shift.</summary>
    public bool? CavityUnreadable { get; init; }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    public string ToJson() => JsonSerializer.Serialize(this, Json);
    public static RegisterPayload FromJson(string json) => JsonSerializer.Deserialize<RegisterPayload>(json, Json) ?? new();

    /// <summary>Field-by-field differences between two versions (for the reviewer's "what changed").</summary>
    public static IReadOnlyList<FieldChange> Diff(RegisterPayload a, RegisterPayload b)
    {
        var ja = JsonSerializer.SerializeToElement(a, Json); var jb = JsonSerializer.SerializeToElement(b, Json);
        var names = ja.EnumerateObject().Select(p => p.Name).Union(jb.EnumerateObject().Select(p => p.Name)).OrderBy(n => n, StringComparer.Ordinal);
        var list = new List<FieldChange>();
        foreach (var n in names)
        {
            if (n=="selectionTrace") continue; // immutable observation, never a corrected input
            var va = ja.TryGetProperty(n, out var x) ? x.ToString() : null; var vb = jb.TryGetProperty(n, out var y) ? y.ToString() : null;
            if (va != vb) list.Add(new FieldChange(n, va, vb));
        }
        return list;
    }
}

/// <summary>The model master: a model and its dies (cavities), as the die-wise rejection workbook lists them.</summary>
public sealed record DieInfo(int Id, int ModelId, string CavityNo, bool IsActive);
public sealed record ModelInfo(int Id, string ModelName, bool IsActive, IReadOnlyList<DieInfo> Dies);
public sealed record DieMasterRow(string Model, string Cavity);

public sealed record FieldChange(string Field, string? Before, string? After);

/// <summary>A station on the floor: its shop, the operator actions it offers and the machines that work there (empty: none
/// mapped yet, and the shop's machines are used).</summary>
public sealed record Station(string Code, int ShopId, string Name, IReadOnlyList<string> Kinds, bool IsActive = true, string Stage = "", IReadOnlyList<int>? MachineIds = null)
{
    public IReadOnlyList<int> Machines => MachineIds ?? [];
}

/// <summary>One option an operator may punch: a defect column of a DPR stage sheet (Category Casting / MR / Setting / CRAM), or a
/// rework operation or cause of Detailed Rework Data. SourceSheet and SourceColumn say which workbook column it replaces.</summary>
/// <summary>A catalogue option. R59 (db/22): StableKey is the option's id across databases and label changes; OptionNo the number
/// shown to the maker (restarting per rework group and per operation); ExportAlias the plant sheet's heading when it differs from
/// the label; CatalogueVersion the catalogue version that introduced or last changed it. A blank SourceColumn is an option with no
/// column in the DPR workbook (a new rework operation): it is reported as unmapped, never dropped.</summary>
public sealed record DefectOption(int Id, string Stage, string Category, string? Operation, string Name, int SortOrder, string SourceSheet, string SourceColumn, bool RequiresRemark, int? PhenomenonId, bool IsActive = true,
    string? StableKey = null, int? OptionNo = null, string? ExportAlias = null, int? CatalogueVersion = null)
{
    /// <summary>The heading the plant's sheet uses for this option.</summary>
    public string Heading => string.IsNullOrWhiteSpace(ExportAlias) ? Name : ExportAlias;
}

/// <param name="Route">R61 (Astra R60 H4): the route recorded on the version when it was created (db/24), never derived later from
/// anyone's current role. <see cref="VersionRoutes.HodResolution"/>: the HOD's month-end correction of a returned booking, which
/// ANOTHER HOD signs directly (no verification). Null: the ordinary route.</param>
public sealed record SubmissionVersion(int VersionNo, RegisterPayload Payload, int SubmittedBy, DateTime SubmittedAt, string? Note, string? Route = null)
{
    // Server-only envelope, never inferred from a client's register payload.
    [JsonIgnore] public string? ReversalRequestHash { get; init; }
    [JsonIgnore] public long RequestOrder { get; init; }
    [JsonIgnore] public long? ApprovedThrough { get; init; }
}

/// <summary>R61: the routes a version can record (qa.RegisterVersions.Route, db/24).</summary>
public static class VersionRoutes
{
    public const string HodResolution = "HodResolution";
}

/// <summary>R75 (Astra R74 M2): how an approved booking was approved (ReviewEntry.ApprovalRoute).</summary>
public static class ApprovalRoutes
{
    public const string Verified = "verified", HodDirect = "hod_direct", OneLevel = "one_level";
}

/// <summary>R61 (Astra R60 H3): who must act next on an entry, one state for the queues, the counts and the toast.</summary>
public static class Awaiting
{
    public const string Verification = "verification", Approval = "approval", AnotherHod = "another_hod";
    /// <summary>R62 (Astra R61 M7): a HOD's month-end correction that another HOD returned: an HOD corrects it again (the month is
    /// closed, so the maker cannot), and another HOD signs it.</summary>
    public const string HodCorrection = "hod_correction";
}

/// <param name="Seq">R63: the order the decision was recorded in (the row's identity), so decisions stamped at the same instant keep their order.</param>
/// <param name="EffectiveId">R65 (Astra R64 H4, db/25): on a rework result, the booking the Section Incharge recorded it against: the
/// approved amendment in force then, or the rework booking itself. Null on every other decision and on results recorded before db/25.</param>
/// <param name="EffectiveVersion">R65: the version of <paramref name="EffectiveId"/> the result was recorded against.</param>
public sealed record SubmissionDecision(int VersionNo, string Decision, int DecidedBy, DateTime DecidedAt, string? Note, string? Signature, Guid? DuplicateOf, string? ReasonCode = null, long Seq = 0,
    Guid? EffectiveId = null, int? EffectiveVersion = null);

public sealed record Submission
{
    public Guid SubmissionId { get; init; }
    public string Kind { get; init; } = "";
    public string StationCode { get; init; } = "";
    public int ShopId { get; init; }
    public DateOnly ProductionDate { get; init; }
    public string ShiftCode { get; init; } = "";
    public int CreatedBy { get; init; }
    public DateTime CreatedAt { get; init; }
    public string Status { get; init; } = SubmissionStatus.Submitted;
    public int CurrentVersion { get; init; } = 1;
    public int? ApprovedVersion { get; init; }
    public int? ApprovedBy { get; init; }
    public DateTime? ApprovedAt { get; init; }
    public string? Signature { get; init; }
    public Guid? AmendsSubmissionId { get; init; }
    public bool IsReversal { get; init; }
    public string? Reason { get; init; }
    public IReadOnlyList<SubmissionVersion> Versions { get; init; } = [];
    public IReadOnlyList<SubmissionDecision> Decisions { get; init; } = [];
    public RegisterPayload Current => Versions.First(v => v.VersionNo == CurrentVersion).Payload;
    public RegisterPayload? ApprovedPayload => ApprovedVersion is int n ? Versions.First(v => v.VersionNo == n).Payload : null;
    /// <summary>R63: the order of the approval among all decisions (the last Verify or Approve recorded on this row), which breaks a tie
    /// of <see cref="ApprovedAt"/> (two approvals stamped at the same instant).</summary>
    public long ApprovalSeq => Decisions.Where(d => d.Decision is Register.Decisions.Verify or Register.Decisions.Approve).Select(d => d.Seq).DefaultIfEmpty().Max();
}

public static class ShiftCloseStatus
{
    public const string Open = "Open", ExceptionsOpen = "Shift ended — exceptions open", Closed = "Closed";
    /// <summary>B3 (Astra M2): a Quality Manager confirmed that this shop-shift was not worked (no entries, nobody on shift).</summary>
    public const string NotWorked = "Not worked";
    /// <summary>Closed or confirmed as not worked: nothing more is expected from this shop-shift.</summary>
    public static bool IsFinal(string? status) => status is Closed or NotWorked;
}

public sealed record ShiftClose(int ShopId, DateOnly ProductionDate, string ShiftCode, string Status, int? ClosedBy, DateTime? ClosedAt, int? ReopenedBy, DateTime? ReopenedAt, string? ReopenReason, int Version, string? Note = null);

/// <summary>Who worked where: started when a person signs in and starts their shift (station and machines), ended at handover
/// or "Close my shift". The basis for shift-wise attribution; a mid-shift swap starts a new record.
/// B3 (Astra H4): the HANDOVER ACKNOWLEDGEMENT. An operator's stint is handed over when their tablet reported nothing of this
/// shop-shift still waiting on it ("Close my shift" after the outbox drained: HandoverBy = the operator), or when a Quality
/// Manager confirmed the handover with a reason (HandoverBy = the Quality Manager, HandoverNote = the reason). A shop-shift
/// is closed only when every operator stint in it is handed over.</summary>
public sealed record ShiftAttendance(Guid Id, int UserId, int ShopId, string? StationCode, DateOnly ProductionDate, string ShiftCode, IReadOnlyList<int> MachineIds, DateTime StartedAt, DateTime? EndedAt,
    DateTime? HandoverAt = null, int? HandoverBy = null, string? HandoverNote = null)
{
    public bool IsOperatorStint => StationCode is not null;
    public bool HandedOver => HandoverAt is not null;
}

/// <summary>B3 (Astra M1): one change of the station a machine works at, with who made it and from when it applies. The machine's
/// station on a past day is read from these, so moving a machine today never changes yesterday's expected roster.</summary>
public sealed record StationMapChange(int MachineId, string? StationCode, string? PreviousStation, DateTime EffectiveFrom, int ChangedBy, DateTime ChangedAt);

public sealed record ShiftCover(int ShopId, DateOnly ProductionDate, string ShiftCode, int UserId, int AssignedBy, DateTime AssignedAt);

/// <summary>The signature recorded with "Ratify &amp; approve": the exact version, payload, approver and time, hashed.</summary>
public static class ApprovalSignature
{
    public static string Compute(Guid submissionId, int version, RegisterPayload payload, int approverId, DateTime at) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{submissionId:D}|{version}|{payload.ToJson()}|{approverId}|{at:O}")));

    public static string PayloadHash(RegisterPayload p) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(p.ToJson())));
}

/// <summary>B3: another entry or close of the same shop-shift held its lock for too long (the client resends; nothing was written).</summary>
public sealed class RegisterShiftBusyException : Exception
{
    public RegisterShiftBusyException() : base("Another entry or close of this shift is being saved.") { }
}

/// <summary>B5 (Astra M4): a station-map change dated before a machine's latest recorded change, found inside the write
/// transaction (so a change committed between the set-up check and the write is caught too). Nothing is written.</summary>
public sealed class StationMapSequenceException : Exception
{
    public int MachineId { get; }
    public DateTime Latest { get; }
    public DateTime From { get; }
    public StationMapSequenceException(int machineId, DateTime latest, DateTime from)
        : base($"Machine {machineId} already has a station change from {latest:yyyy-MM-dd HH:mm} UTC; a change dated earlier ({from:yyyy-MM-dd HH:mm} UTC) would be out of sequence. Give an effective date on or after it.")
    { MachineId = machineId; Latest = latest; From = from; }
}
