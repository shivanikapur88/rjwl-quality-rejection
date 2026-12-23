using Microsoft.EntityFrameworkCore;
using Quality.Core.Register;
using Quality.Data;

namespace Quality.Api.Infrastructure;

/// <summary>R112 (plant reply B6): a HOLD closes when its rejection booking is approved. The manual Close HOLD action stays for
/// the cases this cannot settle: two open HOLD records with one tag, a booking that no longer matches the confirmed cavity, or a
/// closure lost to a failure after the approval was stored. One matching rule serves both.</summary>
public sealed class HoldClosure(RegisterService register, MasterDbContext db, IRegisterStore store, RegisterOptions options,
    TimeProvider clock, ILogger<HoldClosure> log)
{
    public sealed record Candidate(Guid BookingId, Guid EffectiveId, int EffectiveVersion, string? Machine,
        DateOnly Date, string Shift, string? Defect, DateTime Created);

    public async Task<Candidate?> Match(RegisterIssue item, Guid booking) => (await MatchAllAsync([(item, booking)]))[0];

    /// <summary>R124: the rule for many records at once, in the order given. What it needs is read together, so that the HOLD register
    /// costs the same number of queries for a month of records as for one.</summary>
    public async Task<IReadOnlyList<Candidate?>> MatchAllAsync(IReadOnlyList<(RegisterIssue Item, Guid Booking)> pairs)
    {
        if (pairs.Count == 0) return [];
        var chains = await store.ChainsAsync(pairs.Select(p => p.Booking).Distinct().ToList());
        var models = await store.GetModelsAsync();
        var uses = new Dictionary<int, IReadOnlyDictionary<(string Tag, Guid Root), RegisterHold?>>();
        foreach (var shop in pairs.Where(p => p.Item.Ref != null).GroupBy(p => p.Item.ShopId))
            uses[shop.Key] = await store.FindHoldsAsync(shop.Key, shop.Select(p => (p.Item.Ref!.ToUpperInvariant(), p.Booking)).Distinct().ToList());
        var effective = pairs.Select(p => Effective(p.Item, p.Booking, chains, uses, models)).ToList();
        var machines = await register.MachineCodesForHoldAsync(effective.Select(e => e?.Entry.ApprovedPayload?.MachineId).OfType<int>());
        return effective.Select((e, i) =>
        {
            if (e == null) return null;
            var (root, entry) = e.Value; var p = entry.ApprovedPayload!; var item = pairs[i].Item;
            var machine = p.MachineId is int id ? machines[id] : null;
            return item.Machine != null && item.Machine != machine ? null
                : new Candidate(pairs[i].Booking, entry.SubmissionId, entry.ApprovedVersion!.Value, machine, root.ProductionDate, root.ShiftCode, p.Defect, root.CreatedAt);
        }).ToList();
    }

    private static (Submission Root, Submission Entry)? Effective(RegisterIssue item, Guid booking, IReadOnlyDictionary<Guid, IReadOnlyList<Submission>> chains,
        Dictionary<int, IReadOnlyDictionary<(string Tag, Guid Root), RegisterHold?>> uses, IReadOnlyList<ModelInfo> models)
    {
        var chain = chains.GetValueOrDefault(booking) ?? [];
        var root = chain.FirstOrDefault(x => x.SubmissionId == booking);
        if (root == null || root.AmendsSubmissionId != null || root.IsReversal ||
            root.ShopId != item.ShopId || root.StationCode != item.Station ||
            root.ProductionDate < item.Date || (root.ProductionDate == item.Date && root.ShiftCode != item.Shift && root.Versions.Single(v => v.VersionNo == 1).Payload.DetectionSource != "hold") ||
            root.Kind != RegisterKinds.Rejection || root.Status != SubmissionStatus.Approved ||
            root.CreatedAt < item.Created || item.ModelId == null || item.Ref == null) return null;
        // Never offer a previous use of a recycled tag, even on the same shift.
        if (uses[item.ShopId].GetValueOrDefault((item.Ref.ToUpperInvariant(), booking)) is { } bound && bound.Id != item.Id) return null;
        var effective = chain.Where(x => x.AmendsSubmissionId != null &&
            x.Status == SubmissionStatus.Approved && x.ApprovedAt != null)
            .OrderBy(x => x.ApprovedAt).ThenBy(x => x.ApprovalSeq).LastOrDefault() ?? root;
        var p = effective.ApprovedPayload;
        return p == null || effective.IsReversal || effective.ApprovedVersion is null ||
            p.ModelId != item.ModelId || p.Quantity != 1 ||
            !string.Equals(p.HoldTag?.Trim(), item.Ref, StringComparison.OrdinalIgnoreCase) ||
            !models.Any(m => m.Id == item.ModelId && m.Dies.Any(d => d.Id == p.DieId && d.CavityNo == item.Cavity)) ? null : (root, effective);
    }

    /// <summary>After an approval: close the one open, cavity-confirmed HOLD whose tag the approved rejection carries. Only with the
    /// plant-confirmed rules. Never fails the approval: anything not settled here stays open for the Quality Manager.</summary>
    public async Task AfterApprovalAsync(IEnumerable<Submission> approved, int approver)
    {
        if (!options.ConfirmedRules) return;
        foreach (var s in approved)
        {
            if (s.Kind != RegisterKinds.Rejection || s.Status != SubmissionStatus.Approved || s.AmendsSubmissionId != null || s.IsReversal) continue;
            var tag = s.Versions.Single(v => v.VersionNo == 1).Payload.HoldTag?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(tag)) continue;
            try { await CloseAsync(s, tag, approver); }
            // R112 (reviews M2 and Sonnet L1): any failure here, a busy lock included, leaves the HOLD open; the approval already stands.
            catch (Exception e) when (e is not OperationCanceledException)
            {
                db.ChangeTracker.Clear();
                log.LogWarning(e, "HOLD for booking {Booking} left open for the Quality Manager.", s.SubmissionId);
            }
        }
    }

    private async Task CloseAsync(Submission booking, string tag, int approver)
    {
        var open = await db.RegisterIssues.AsNoTracking().Where(x => x.ShopId == booking.ShopId && x.Issue == 8 &&
            x.Ref != null && x.Ref.ToUpper() == tag && x.FinishedAt == null && x.Resolved != null).ToListAsync();
        if (open.Count != 1) return;
        var item = open[0];
        await using var tx = await db.Database.BeginTransactionAsync();
        await store.HoldKeyAsync(RegisterService.ChainKey(booking.SubmissionId));
        var match = await Match(item, booking.SubmissionId);
        if (match == null) return;
        if (options.StageTraceability)
        {
            await store.HoldKeyAsync(RegisterService.HoldKey(item.Id));
            if (!await register.UniqueHoldOwnerAsync(item.ShopId, item.Date, item.Shift, item.Ref!, booking.SubmissionId, true)) return;
        }
        var now = clock.GetUtcNow().UtcDateTime;
        var count = await db.RegisterIssues.Where(x => x.Id == item.Id && x.FinishedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.FinishedAt, now).SetProperty(x => x.FinishedBy, approver)
                .SetProperty(x => x.EffectiveId, match.EffectiveId).SetProperty(x => x.EffectiveVersion, match.EffectiveVersion)
                .SetProperty(x => x.BookingId, booking.SubmissionId));
        if (count != 1) return;
        db.AuditLog.Add(new Quality.Core.Entities.AuditLogEntry { Action = "REGISTER_HOLD_CLOSED_ON_APPROVAL", UserId = approver, Timestamp = now,
            EntityType = "RegisterIssue", EntityId = item.Id.ToString(), NewValue = System.Text.Json.JsonSerializer.Serialize(
                new { bookingId = booking.SubmissionId, match.EffectiveId, match.EffectiveVersion }) });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
