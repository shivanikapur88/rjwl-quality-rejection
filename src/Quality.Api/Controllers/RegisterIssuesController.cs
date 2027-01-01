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
    IRegisterStore store, ReportService reports, TimeProvider clock, HoldClosure closure) : ApiControllerBase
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
        var checkedAt = clock.GetUtcNow().UtcDateTime;
        if (ctx.ConfirmedRules)
            foreach (var hold in list.Where(x=>x.Issue==8 && x.FinishedAt==null))
            {
                hold.HoldReviewAtUtc=DateTime.SpecifyKind(hold.Created,DateTimeKind.Utc).AddDays(1);
                hold.HoldCheckedAtUtc=checkedAt;
            }
        // R124: all records in one read. One at a time, a month of closed records cost several queries each.
        var booked = list.Where(x => x.BookingId.HasValue).ToList();
        var revisions = await closure.MatchAllAsync(booked.Select(x => (x, x.BookingId!.Value)).ToList());
        foreach (var (record, revision) in booked.Zip(revisions))
            record.RequiresReconciliation = revision == null || revision.EffectiveId != record.EffectiveId ||
                revision.EffectiveVersion != record.EffectiveVersion;
        // Recover from an interrupted post-approval close without writing on GET.
        // The hint grants no rights. Candidates and Finish repeat all checks.
        if (ctx.ConfirmedRules)
        {
            var waiting = list.Where(x=>x.Issue==8 && x.FinishedAt==null && x.Resolved!=null && x.Ref!=null);
            foreach (var shop in waiting.GroupBy(x=>x.ShopId))
            {
                var approved = await store.HoldFamiliesAsync(shop.Key, shop.Min(x => x.Date), shop.Select(x => x.Ref!));
                var families = approved.ToDictionary(x=>x.SubmissionId);
                Guid Root(Submission entry)
                {
                    var seen = new HashSet<Guid>();
                    while (entry.AmendsSubmissionId is Guid parent && seen.Add(parent) &&
                        families.TryGetValue(parent, out var up)) entry=up;
                    return entry.SubmissionId;
                }
                // Return only a state, never the related booking or another maker's details.
                var pending = approved.Where(s => s.Kind == RegisterKinds.Rejection && s.AmendsSubmissionId == null &&
                    s.Status is SubmissionStatus.Submitted or SubmissionStatus.Verified or SubmissionStatus.Returned)
                    .ToLookup(s => s.Current.HoldTag?.Trim() ?? "", StringComparer.OrdinalIgnoreCase);
                foreach (var item in shop)
                {
                    var owner = pending[item.Ref!.Trim()].FirstOrDefault(s => s.CreatedAt >= item.Created);
                    if (owner != null)
                        item.BookingState = owner.Status == SubmissionStatus.Returned ? "returned" : "waiting";
                }
                // An approved amendment can supply the first tag. Match rechecks
                // the latest effective version, including reversals and recycled tags.
                var byTag = approved.Where(s=>s.Kind==RegisterKinds.Rejection &&
                    s.Status==SubmissionStatus.Approved && !s.IsReversal && s.ApprovedPayload?.HoldTag!=null)
                    .ToLookup(s=>s.ApprovedPayload!.HoldTag!.Trim(),Root,StringComparer.OrdinalIgnoreCase);
                var pairs = shop.SelectMany(item => byTag[item.Ref!.Trim()].Distinct().Select(root => (item, root))).ToList();
                foreach (var ((item, _), match) in pairs.Zip(await closure.MatchAllAsync(pairs)))
                    if (match != null) item.ClosurePending=true;
            }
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
        if (ctx?.RegisterRole != RegisterRoles.Operator) return Forbid();
        var reference = request.Ref?.Trim();
        var machine = request.Machine?.Trim();
        // R124: a report this person already stored is confirmed first. The answer may have been lost, and the station, model or day may no
        // longer be open to them: a HOLD that exists is never answered as refused.
        bool Same(RegisterIssue x) => x.Station == request.Station && x.Date == request.Date && x.Shift == request.Shift && x.Ref == reference &&
            x.Issue == request.Issue && x.Machine == machine && (request.ModelId == null || x.ModelId == request.ModelId);
        if (request.Id != Guid.Empty && await db.RegisterIssues.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.Id && x.OwnerId == Me.Id) is { } stored)
            return Same(stored) ? Ok(stored) : Conflict();
        // Not stored, and this person no longer books here: a definite refusal, so the tablet can release what it kept.
        if (st == null) return StatusCode(403, new { code = "issue_station" });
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
            return prior != null && Same(prior) ? Ok(prior) : Conflict();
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

    // R112: one matching rule for the manual close and the close on approval.
    private Task<HoldClosure.Candidate?> Match(RegisterIssue item, Guid booking) => closure.Match(item, booking);

    [HttpGet("{id:guid}/candidates")]
    public async Task<IActionResult> Candidates(Guid id)
    {
        var ctx = await Context();
        if (ctx?.RegisterRole is not (RegisterRoles.QualityManager or RegisterRoles.PlantQualityManager)) return Forbid();
        var item = await Visible(ctx).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.Issue == 8);
        if (item == null) return NotFound();
        if (item.Resolved == null || item.FinishedAt != null) return Conflict();
        var rows = await store.HoldFamiliesAsync(item.ShopId, item.Date, [item.Ref ?? ""]);
        var eligible = new List<HoldClosure.Candidate>();
        var used = (await db.RegisterIssues.Where(x=>x.ShopId==item.ShopId && x.Date>=item.Date && x.BookingId != null)
            .Select(x=>x.BookingId).ToListAsync()).ToHashSet();
        var tagged = rows.Where(x => x.Status == SubmissionStatus.Approved &&
            string.Equals(x.ApprovedPayload?.HoldTag?.Trim(), item.Ref, StringComparison.OrdinalIgnoreCase));
        var roots = new List<Guid>();
        foreach (var row in tagged)
        {
            var root = row;
            var seen = new HashSet<Guid>();
            while (root.AmendsSubmissionId is Guid parent && seen.Add(parent) &&
                rows.FirstOrDefault(x=>x.SubmissionId == parent) is Submission up) root = up;
            if (used.Add(root.SubmissionId)) roots.Add(root.SubmissionId);
        }
        eligible.AddRange((await closure.MatchAllAsync(roots.Select(r => (item, r)).ToList())).OfType<HoldClosure.Candidate>());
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
            // R112: a HOLD already closed on approval of this same booking answers the Quality Manager's own close.
            return (item.FinishedBy == Me.Id || request.BookingId != null) && item.BookingId == request.BookingId &&
                item.EffectiveId == request.EffectiveId && item.EffectiveVersion == request.EffectiveVersion ? Ok(new { id }) : Conflict();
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
