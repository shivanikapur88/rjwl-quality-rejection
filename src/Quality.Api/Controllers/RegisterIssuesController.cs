using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Quality.Api.Infrastructure;
using Quality.Core.Register;
using Quality.Core.Services;
using Quality.Data;

namespace Quality.Api.Controllers;

[ApiController, Route("api/register/issues"), Authorize, RegisterGate]
public sealed class RegisterIssuesController(RegisterService register, MasterDbContext db,
    IRegisterStore store, ReportService reports, TimeProvider clock) : ApiControllerBase
{
    public record NewIssue(Guid Id, string Station, DateOnly Date, string Shift, int Issue, string? Machine, string? Ref, int? ModelId = null);
    public record Resolution(string? Cavity, int? ModelId = null);
    public record Finish(Guid? BookingId, bool Released, Guid? EffectiveId = null, int? EffectiveVersion = null);
    private void Audit(string action, Guid id, DateTime at, object data) =>
        db.AuditLog.Add(new Quality.Core.Entities.AuditLogEntry { Action = action, UserId = Me.Id, Timestamp = at,
            EntityType = "RegisterIssue", EntityId = id.ToString(), NewValue = System.Text.Json.JsonSerializer.Serialize(data) });
    private async Task<RegisterContext?> Context() =>
        (await register.ContextAsync(Me, (await reports.CalendarAsync()).ProductionDate)).Value;

    private IQueryable<RegisterIssue> Visible(RegisterContext ctx)
    {
        var shops = ctx.Shops.Select(x => x.Id).ToArray();
        return ctx.RegisterRole switch
        {
            RegisterRoles.Operator => db.RegisterIssues.Where(x => x.OwnerId == Me.Id),
            RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager =>
                db.RegisterIssues.Where(x => shops.Contains(x.ShopId)),
            _ => db.RegisterIssues.Where(x => false)
        };
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var ctx = await Context();
        if (ctx?.RegisterRole is not (RegisterRoles.Operator or RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Forbid();
        var since = clock.GetUtcNow().UtcDateTime.AddDays(-30);
        var list = await Visible(ctx).AsNoTracking().Where(x => x.Resolved == null || x.Resolved >= since || (x.Issue == 8 && (x.FinishedAt == null || x.FinishedAt >= since)))
            .OrderBy(x => x.Resolved != null).ThenByDescending(x => x.Created).ToListAsync();
        foreach (var record in list.Where(x => x.BookingId.HasValue))
        {
            var revision = await Match(record, record.BookingId!.Value);
            record.RequiresReconciliation = revision == null || revision.EffectiveId != record.EffectiveId ||
                revision.EffectiveVersion != record.EffectiveVersion;
        }
        return Ok(list);
    }

    // A subsequent maker may have the physical tag. Never expose the previous maker's issues.
    public record Lookup(string Station, string Tag);
    [HttpPost("confirmation")]
    public async Task<IActionResult> Confirmation(Lookup request)
    {
        var ctx = await Context();
        if (ctx?.ConfirmedRules != true || ctx.RegisterRole != RegisterRoles.Operator ||
            ctx.OpenShift is not { } shift || shift.StationCode != request.Station) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Tag) || request.Tag.Length>80) return BadRequest();
        var h = await store.FindHoldAsync(shift.ShopId,request.Tag.Trim().ToUpperInvariant(),null);
        if (h?.Station != shift.StationCode || h.BookingId != null || h.Resolved is not DateTime at) return NotFound();
        return Ok(new { resolved = ProductionRules.UtcStamp(at) });
    }

    [HttpPost]
    public async Task<IActionResult> Create(NewIssue request)
    {
        var ctx = await Context();
        var st = ctx?.Stations.FirstOrDefault(s => s.Code == request.Station);
        if (ctx?.RegisterRole != RegisterRoles.Operator || st == null) return Forbid();
        var reference = request.Ref?.Trim();
        var machine = request.Machine?.Trim();
        if (machine != null && (machine.Length == 0 || machine.Any(char.IsControl))) return BadRequest();
        if (reference != null && (reference.Length == 0 || reference.Any(char.IsControl))) return BadRequest();
        if (request.Issue == 8 && !st.Kinds.Contains(RegisterKinds.Rejection)) return BadRequest();
        if (request.Id == Guid.Empty || request.Issue is < 0 or > 8 || request.Date < ctx.Date.AddDays(-30) ||
            request.Date > ctx.Date || string.IsNullOrWhiteSpace(request.Shift) || request.Shift.Length > 20 ||
            !await register.IssuePlaceValidAsync(st, request.Date, request.Shift, machine) ||
            request.Machine?.Length > 80 || reference?.Length > 80 ||
            (request.Issue == 8 && string.IsNullOrWhiteSpace(reference))) return BadRequest();
        if (request.ModelId is int model && (request.Issue != 8 || !(await store.GetModelsAsync()).Any(m => m.Id == model && m.IsActive)))
            return BadRequest();
        var item = new RegisterIssue { Id = request.Id, Station = st.Code, ShopId = st.ShopId, OwnerId = Me.Id,
            Date = request.Date, Shift = request.Shift, Machine = machine, Ref = reference, ModelId = request.ModelId,
            Issue = request.Issue, Created = clock.GetUtcNow().UtcDateTime };
        db.RegisterIssues.Add(item);
        Audit("REGISTER_ISSUE_CREATED", item.Id, item.Created, new { item.ShopId, item.Issue, item.ModelId });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException e) when (e.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            var prior = await Visible(ctx).AsNoTracking().SingleOrDefaultAsync(x => x.Id == item.Id);
            if (prior == null || prior.Station != item.Station || prior.Date != item.Date || prior.Shift != item.Shift ||
                (item.ModelId.HasValue && prior.ModelId != item.ModelId) || prior.Ref != item.Ref || prior.Issue != item.Issue || prior.Machine != item.Machine) return Conflict();
            return Ok(prior);
        }
        return Ok(item);
    }

    [HttpPost("{id:guid}/resolve")]
    public async Task<IActionResult> Resolve(Guid id, Resolution request)
    {
        var ctx = await Context();
        if (ctx?.RegisterRole is not (RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Forbid();
        var cavity = request.Cavity?.Trim();
        if (cavity?.Length > 40 || cavity?.Any(char.IsControl) == true) return BadRequest();
        var now = clock.GetUtcNow().UtcDateTime;
        var item = await Visible(ctx).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        if (item == null) return NotFound();
        if (item.Issue == 8 && ctx.StageTraceability && ctx.RegisterRole != RegisterRoles.QualityManager) return Forbid();
        var hold = item.Issue == 8;
        if (!hold) cavity = null;
        var modelId = item.ModelId ?? request.ModelId;
        if (item.Resolved != null)
            return item.ResolvedBy == Me.Id && item.Cavity == (hold ? cavity : null) &&
                (request.ModelId == null || request.ModelId == item.ModelId) ? Ok(new { id }) : Conflict();
        if (hold)
        {
            if (string.IsNullOrWhiteSpace(cavity) || (request.ModelId != null && request.ModelId != modelId)) return Conflict();
            var candidates = (await store.GetModelsAsync()).Where(m => m.IsActive && (modelId == null || modelId == m.Id))
                .Where(m => m.Dies.Any(d => d.IsActive && d.CavityNo == cavity)).ToList();
            if (candidates.Count != 1) return BadRequest();
            modelId = candidates.Single().Id;
        }
        else modelId = null;
        await using var tx = await db.Database.BeginTransactionAsync();
        var updated = await Visible(ctx).Where(x => x.Id == id && x.Resolved == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ResolvedBy, Me.Id).SetProperty(x => x.Resolved, now)
                .SetProperty(x => x.Cavity, cavity).SetProperty(x => x.ModelId, modelId));
        if (updated == 0)
        {
            var same = await Visible(ctx).AnyAsync(x => x.Id == id && x.ResolvedBy == Me.Id && x.Cavity == cavity && x.ModelId == modelId);
            return same ? Ok(new { id }) : Conflict();
        }
        Audit("REGISTER_ISSUE_RESOLVED", id, now, new { modelId, cavity });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Ok(new { id });
    }

    private sealed record Candidate(Guid BookingId, Guid EffectiveId, int EffectiveVersion, string? Machine,
        DateOnly Date, string Shift, string? Defect, DateTime Created);

    private async Task<Candidate?> Match(RegisterIssue item, Guid booking)
    {
        var root = await store.GetAsync(booking);
        if (root == null || root.AmendsSubmissionId != null || root.IsReversal ||
            root.ShopId != item.ShopId || root.StationCode != item.Station ||
            root.ProductionDate < item.Date || (root.ProductionDate == item.Date && root.ShiftCode != item.Shift && root.Versions.Single(v => v.VersionNo == 1).Payload.DetectionSource != "hold") ||
            root.Kind != RegisterKinds.Rejection || root.Status != SubmissionStatus.Approved ||
            root.CreatedAt < item.Created || item.ModelId == null || item.Ref == null) return null;
        // Never offer a previous use of a recycled tag, even on the same shift.
        if (item.Ref != null && (await store.FindHoldAsync(item.ShopId, item.Ref.ToUpperInvariant(), booking)) is { } bound && bound.Id != item.Id)
            return null;
        var effective = (await store.ChainAsync(booking)).Where(x => x.AmendsSubmissionId != null &&
            x.Status == SubmissionStatus.Approved && x.ApprovedAt != null)
            .OrderBy(x => x.ApprovedAt).ThenBy(x => x.ApprovalSeq).LastOrDefault() ?? root;
        var p = effective.ApprovedPayload;
        if (p == null || effective.IsReversal || effective.ApprovedVersion is not int version ||
            p.ModelId != item.ModelId || p.Quantity != 1 ||
            !string.Equals(p.HoldTag?.Trim(), item.Ref, StringComparison.OrdinalIgnoreCase) ||
            !(await store.GetModelsAsync()).Any(m => m.Id == item.ModelId &&
                m.Dies.Any(d => d.Id == p.DieId && d.CavityNo == item.Cavity))) return null;
        var machine = await register.MachineCodeForHoldAsync(p.MachineId);
        if (item.Machine != null && item.Machine != machine) return null;
        return new(booking, effective.SubmissionId, version, machine, root.ProductionDate, root.ShiftCode, p.Defect, root.CreatedAt);
    }

    [HttpGet("{id:guid}/candidates")]
    public async Task<IActionResult> Candidates(Guid id)
    {
        var ctx = await Context();
        if (ctx?.RegisterRole is not (RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Forbid();
        var item = await Visible(ctx).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.Issue == 8);
        if (item == null) return NotFound();
        if (item.Resolved == null || item.FinishedAt != null) return Conflict();
        var rows = await store.ListAsync(new RegisterQuery([item.ShopId], item.Date, null, null, null, null, 0));
        var eligible = new List<Candidate>();
        var used = (await db.RegisterIssues.Where(x=>x.ShopId==item.ShopId && x.Date>=item.Date && x.BookingId != null)
            .Select(x=>x.BookingId).ToListAsync()).ToHashSet();
        var tagged = rows.Where(x => x.Status == SubmissionStatus.Approved &&
            string.Equals(x.ApprovedPayload?.HoldTag?.Trim(), item.Ref, StringComparison.OrdinalIgnoreCase));
        foreach (var row in tagged)
        {
            var root = row;
            var seen = new HashSet<Guid>();
            while (root.AmendsSubmissionId is Guid parent && seen.Add(parent) &&
                rows.FirstOrDefault(x=>x.SubmissionId == parent) is Submission up) root = up;
            if (used.Add(root.SubmissionId) && await Match(item, root.SubmissionId) is Candidate c) eligible.Add(c);
        }
        if (ctx.StageTraceability && (eligible.Count > 1 || eligible.Count == 1 &&
            (item.Ref == null || !await register.UniqueHoldOwnerAsync(item.ShopId, item.Date, item.Shift,
                item.Ref, eligible[0].BookingId, true))))
            return Conflict(new { code = "hold_mismatch" });
        return Ok(eligible);
    }

    [HttpPost("{id:guid}/finish")]
    public async Task<IActionResult> FinishHold(Guid id, Finish request)
    {
        var ctx = await Context();
        if (ctx?.RegisterRole is not (RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Forbid();
        // Release without a rejection booking awaits a plant decision. Keep it confined to synthetic practice.
        if (request.Released && (ctx.ConfirmedRules || !ctx.Synthetic)) return Forbid();
        var item = await Visible(ctx).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.Issue == 8);
        if (item == null) return NotFound();
        if (item.Resolved == null || request.Released == request.BookingId.HasValue) return Conflict();
        if (item.FinishedAt != null)
            return item.FinishedBy == Me.Id && item.BookingId == request.BookingId && item.EffectiveId == request.EffectiveId && item.EffectiveVersion == request.EffectiveVersion ? Ok(new { id }) : Conflict();
        await using var tx = await db.Database.BeginTransactionAsync();
        if (request.BookingId is Guid booking)
        {
            await store.HoldKeyAsync(RegisterService.ChainKey(booking));
            var match = await Match(item, booking);
            if (match == null || match.EffectiveId != request.EffectiveId ||
                match.EffectiveVersion != request.EffectiveVersion) return Conflict();
        }
        else if (request.EffectiveId.HasValue || request.EffectiveVersion.HasValue) return BadRequest();
        if (ctx.StageTraceability)
        {
            await store.HoldKeyAsync(RegisterService.HoldKey(id));
            if (item.Ref == null || !await register.UniqueHoldOwnerAsync(item.ShopId, item.Date, item.Shift, item.Ref, request.BookingId, true))
                return Conflict(new { code = "hold_mismatch" });
        }
        var now = clock.GetUtcNow().UtcDateTime;
        try
        {
            var count = await Visible(ctx).Where(x => x.Id == id && x.FinishedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.FinishedAt, now).SetProperty(x => x.FinishedBy, Me.Id)
                    .SetProperty(x => x.EffectiveId, request.EffectiveId).SetProperty(x => x.EffectiveVersion, request.EffectiveVersion)
                    .SetProperty(x => x.BookingId, request.BookingId));
            if (count != 1) return Conflict();
            Audit("REGISTER_HOLD_FINISHED", id, now, request);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { id });
        }
        catch (Microsoft.Data.SqlClient.SqlException e) when (e.Number is 2601 or 2627) { return Conflict(); }
    }
}
