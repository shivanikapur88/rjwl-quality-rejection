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
    ReportService reports, TimeProvider clock) : ApiControllerBase
{
    public record NewIssue(Guid Id, string Station, DateOnly Date, string Shift, int Issue, string? Machine, string? Ref);
    public record Resolution(string? Cavity);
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
        if (ctx == null || ctx.RegisterRole == RegisterRoles.Management) return Forbid();
        var since = clock.GetUtcNow().UtcDateTime.AddDays(-30);
        return Ok(await Visible(ctx).AsNoTracking().Where(x => x.Resolved == null || x.Resolved >= since)
            .OrderBy(x => x.Resolved != null).ThenByDescending(x => x.Created).ToListAsync());
    }

    [HttpPost]
    public async Task<IActionResult> Create(NewIssue request)
    {
        var ctx = await Context();
        var st = ctx?.Stations.FirstOrDefault(s => s.Code == request.Station);
        if (ctx?.RegisterRole != RegisterRoles.Operator || st == null) return Forbid();
        var reference = request.Ref?.Trim();
        if (request.Id == Guid.Empty || request.Issue is < 0 or > 8 || request.Date.Year < 1900 ||
            request.Date > ctx.Date || request.Shift.Length > 20 ||
            !(await reports.CalendarAsync()).Shifts.Any(x => x.ShiftCode == request.Shift) ||
            request.Machine?.Length > 80 || reference?.Length > 80 ||
            (request.Issue == 8 && string.IsNullOrWhiteSpace(reference))) return BadRequest();
        var item = new RegisterIssue { Id = request.Id, Station = st.Code, ShopId = st.ShopId, OwnerId = Me.Id,
            Date = request.Date, Shift = request.Shift, Machine = request.Machine, Ref = reference,
            Issue = request.Issue, Created = clock.GetUtcNow().UtcDateTime };
        db.RegisterIssues.Add(item);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException e) when (e.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            var prior = await Visible(ctx).AsNoTracking().SingleOrDefaultAsync(x => x.Id == item.Id);
            if (prior == null || prior.Station != item.Station || prior.Date != item.Date || prior.Shift != item.Shift ||
                prior.Ref != item.Ref || prior.Issue != item.Issue || prior.Machine != item.Machine) return Conflict();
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
        if (cavity?.Length > 40) return BadRequest();
        var now = clock.GetUtcNow().UtcDateTime;
        var supplied = !string.IsNullOrWhiteSpace(cavity);
        var hold = await Visible(ctx).Where(x => x.Id == id).Select(x => x.Issue == 8).SingleOrDefaultAsync();
        if (!hold) cavity = null;
        var updated = await Visible(ctx).Where(x => x.Id == id && x.Resolved == null && (x.Issue != 8 || supplied))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ResolvedBy, Me.Id).SetProperty(x => x.Resolved, now)
                .SetProperty(x => x.Cavity, cavity));
        return updated == 1 ? Ok(new { id }) : Conflict();
    }
}
