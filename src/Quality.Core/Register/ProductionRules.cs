using System.Globalization;

namespace Quality.Core.Register;

/// R100. Keep the input basis on each count. A historical net count must never lose setting twice.
public static class ProductionRules
{
    public static string? Check(RegisterOptions options, string stage, RegisterPayload p, RegisterPayload? before)
    {
        if (options.ConfirmedRules && stage is Stages.PostOps or Stages.PreTreatment or Stages.Final && before == null)
            return "Production at this stage comes from the upstream stage.";
        bool? expected = before != null ? before.GrossMachining :
            options.ConfirmedRules && stage == Stages.Machining ? true : null;
        if (p.GrossMachining != expected || p.GrossMachining != null && stage != Stages.Machining)
            return "Check the production basis before saving.";
        if (stage != Stages.Gdc || !options.ConfirmedRules)
            return p.CastingCell == null ? null : "Check the casting cell.";
        if (before != null && before.CastingCell == p.CastingCell && before.MachineId == p.MachineId) return null;
        return p.CastingCell != null && options.CastingCells?.Contains(p.CastingCell) == true ? null : "Check the casting cell.";
    }

    public static string UtcStamp(DateTime instant) => instant.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static string MissingCounts(int count) => count == 1 ? "1 missing count" : $"{count} missing counts";

    // Pending the plant's definition, pass only cases inside both possible limits.
    public static bool HoldWindow(DateTime created, DateTime booked, DateOnly start, DateOnly day) =>
        booked >= created && booked - created <= TimeSpan.FromDays(1) && day.DayNumber - start.DayNumber is 0 or 1;

    public static bool LateCandidate(SubmitRequest r, DateOnly today) =>
        today.Day == 1 && r.ProductionDate == today.AddDays(-1) && QueuedRejection(r);

    /// <summary>A rejection held on the tablet: queued, naming its stint, with a device stamp no later than the save.</summary>
    public static bool QueuedRejection(SubmitRequest r) =>
        r.Kind == RegisterKinds.Rejection && r.AmendsSubmissionId == null && !r.IsReversal && r.Queued &&
        r.AttendanceId != null && r.ReplacesSubmissionId == null && r.SavedAtUtc is { } saved &&
        DateTimeOffset.TryParseExact(r.Payload.DeviceCapturedAt, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var stamp) && saved >= stamp &&
        (r.Payload.DetectionSource == "hold" || r.Payload.DetectionSource == "tablet" && saved - stamp <= TimeSpan.FromMinutes(5));

    // Only positive counts determine a period's basis. A zero can still prove
    // that the operator supplied a count. Preserve that distinction from missing.
    public enum Basis { Missing, Idle, Gross, Historical, Mixed }

    public static Basis Classify(IEnumerable<RegisterPayload> counts)
    {
        var basis = Basis.Missing;
        foreach (var p in counts)
        {
            if (p.Produced is null) return Basis.Missing;
            if (p.Produced == 0)
            {
                if (basis == Basis.Missing) basis = Basis.Idle;
                continue;
            }
            var next = p.GrossMachining == true ? Basis.Gross : Basis.Historical;
            if (basis is Basis.Gross or Basis.Historical && basis != next) return Basis.Mixed;
            basis = next;
        }
        return basis;
    }

    public static long? Actual(Basis basis, long? input, long setting)
    {
        if (basis is Basis.Missing or Basis.Mixed) return null;
        var total = basis == Basis.Gross ? input - setting : input;
        return total < 0 ? null : total;
    }

    public static long? Net(IEnumerable<PostedFact> production, IEnumerable<PostedFact> rejects)
    {
        var counts = production.Select(f => f.Payload).ToArray();
        return Actual(Classify(counts), counts.Sum(p => (long)(p.Produced ?? 0)),
            rejects.Where(f => f.Payload.Category == RejectCategory.Setting).Sum(f => (long)(f.Payload.Quantity ?? 0)));
    }
}
