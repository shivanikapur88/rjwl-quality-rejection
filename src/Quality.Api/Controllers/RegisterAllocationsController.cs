using Microsoft.AspNetCore.DataProtection;
using System.Text.Json;
using Quality.Api.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Quality.Core.Abstractions;
using Quality.Core.Register;
using Quality.Core.Services;

namespace Quality.Api.Controllers;

[ApiController, Route("api/register/allocations"), Authorize, RegisterGate]
public sealed class RegisterAllocationsController(RegisterService register, RegisterOptions options,
    IRegisterStore store, IMasterData master, IShiftCalendarProvider calendar, TimeProvider clock, IDataProtectionProvider protection) : ApiControllerBase
{
    public sealed record Change(DateOnly Day, int Version, string Reason, DailyCell[] Rows, int? Restore, bool Publish, string? Preview = null);

    private string Fingerprint(Change change) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new { Me.Id,change.Day,change.Version,change.Reason,change.Rows,change.Restore })));

    // One GDC shop per journal. Covers do not grant publication rights.
    private async Task<Station[]> Scope()
    {
        if (options.Allocations == null ||
            RegisterService.RoleOf(Me) != RegisterRoles.QualityManager) return [];
        var stations = (await store.GetStationsAsync()).Where(s=>s.Stage==Stages.Gdc && s.IsActive).ToArray();
        if (stations.Select(x=>x.ShopId).Distinct().Count()!=1 ||
            !options.CanPublish(Me.Id,stations[0].ShopId) || !(await master.GetUserShopIdsAsync(Me.Id)).Contains(stations[0].ShopId)) return [];
        return stations;
    }

    [HttpGet]
    public async Task<IActionResult> Get(DateOnly day)
    {
        if ((await Scope()).Length==0) return Forbid();
        Response.Headers.CacheControl="no-store";
        var history=options.Allocations!.History;
        var current=history[^1];
        var rows=AllocationJournal.ForDay(history,day);
        // R125: what is still uncovered is shown before any change is prepared. Only published rows count, never yesterday's.
        var inspection=await register.InspectCandidateAsync(day,rows);
        // Each version against the one it replaced, so that a replacement can be read without opening two files.
        var own=history.Where(x=>x.Version==0 || x.Day==day).ToArray();
        DailyCell[] Of(int i) => i<0 ? [] : own[i].Rows.Where(r=>r.Day==day).ToArray();
        return Ok(new { current.Version, rows,
            missing=options.CastingCells!.Except(rows.Select(r=>r.Cell)).ToArray(), uncovered=inspection.MissingMachineIds, gaps=inspection.AssignmentGaps,
            history=own.Select((x,i)=>new {
                x.Version,x.AtUtc,x.Actor,x.Reason,x.Restore,count=Of(i).Length,
                added=Of(i).Except(Of(i-1)).Count(),removed=Of(i-1).Except(Of(i)).Count() }).Reverse() });
    }

    [HttpPost, RequestSizeLimit(1024*1024)]
    public async Task<IActionResult> Update(Change request)
    {
        var stations=await Scope();
        if (stations.Length==0) return Forbid();
        var book=options.Allocations!;
        var versions=book.History;
        IActionResult Refusal(string code, int status=400) =>
            Problem(title:code, statusCode:status, extensions:new Dictionary<string,object?> { ["code"]=code });
        var old=versions[^1];
        if (old.Version!=request.Version) return Refusal("allocation_stale",409);
        var cal=await calendar.GetAsync();
        var day=request.Day;
        if (cal.IsStale || cal.IsFallback || cal.Resolve(clock.GetUtcNow().UtcDateTime).ProductionDate!=day) return Refusal("allocation_day");
        if (string.IsNullOrWhiteSpace(request.Reason) ||
            request.Reason.Length>200 || request.Reason.Any(char.IsControl)) return Refusal("allocation_reason");
        var rows=request.Rows;
        if (rows==null) return Refusal("allocation_rows");
        if (request.Restore is int index)
        {
            if (index<0 || index>=old.Version || index>0 && versions[index].Day!=day || rows.Length!=0) return Refusal("allocation_restore");
            rows=versions[index].Rows.Where(r=>r.Day==day).ToArray();
        }
        if (rows.Length>5000 || rows.Length==0 || rows.Any(x=>x==null || x.Day!=day || !options.CastingCells!.Contains(x.Cell)) ) return Refusal("allocation_rows");
        if (rows.Distinct().Count()!=rows.Length) return Refusal("allocation_duplicate");
        var roster=new HashSet<int>();
        foreach(var station in stations) roster.UnionWith(await register.StationRosterAsync(station,day));
        var pairs=(await store.GetModelsAsync()).Where(m=>m.IsActive)
            .SelectMany(m=>m.Dies.Where(d=>d.IsActive).Select(d=>(m.Id,d.Id))).ToHashSet();


        var prior=AllocationJournal.ForDay(versions,day);
        var updated=rows.Select(r=>r.Cell).ToHashSet();
        if (options.CarryMissingCells && request.Restore==null)
            rows=[..rows,..prior.Where(r=>!updated.Contains(r.Cell))];
        // Zero model AND die declares the machine idle for this day, never an output booking.
        if (rows.GroupBy(x=>x.MachineId).Any(g=>g.Any(x=>x.ModelId==0 && x.DieId==0) && g.Count()!=1))
            return Refusal("allocation_rows");
        var missing=options.CastingCells!.Except(rows.Select(r=>r.Cell)).ToArray();
        if (rows.Length>5000 || missing.Length>0 && !options.CarryMissingCells ||
            rows.Any(x=>!roster.Contains(x.MachineId) || !(x.ModelId==0 && x.DieId==0) && !pairs.Contains((x.ModelId,x.DieId)))) return Refusal("allocation_reference");
        if (options.AllocationHolidays?.Contains(day)==true && rows.Any(r=>r.ModelId!=0 || r.DieId!=0))
            return Refusal("allocation_day");
        var added=rows.Except(prior).ToArray();
        var removed=prior.Except(rows).ToArray();
        // Recomputed on both calls, including restores. Unrelated trial problems
        // (e.g. missing customers) must not prevent repairing allocations.
        var inspection=await register.InspectCandidateAsync(day,rows);
        var uncovered=inspection.MissingMachineIds;
        var gaps=inspection.AssignmentGaps;
        var rosterGaps=inspection.RosterGaps.Where(g=>g.Stage==Stages.Gdc).ToArray();
        var blocked=(options.SupervisedTrial || options.PublishedCarry) && (inspection.InvalidLinks!=0 || uncovered.Length!=0 ||
            gaps.Length!=0 || missing.Length!=0 || rosterGaps.Length!=0);
        if (blocked && request.Publish) return Conflict(new { code="allocation_coverage", uncovered,gaps,rosterGaps,blocked });
        if (added.Length+removed.Length==0 && !blocked) return Refusal("allocation_unchanged",409);
        var protector=protection.CreateProtector("Register.AllocationPreview.v1").ToTimeLimitedDataProtector();
        if (!request.Publish) return Ok(new { added,removed,missing,uncovered,gaps,rosterGaps,blocked,total=rows.Length,
            preview=blocked ? null : protector.Protect(Fingerprint(request),TimeSpan.FromMinutes(10)) });
        try
        {
            if (string.IsNullOrEmpty(request.Preview) || protector.Unprotect(request.Preview)!=Fingerprint(request))
                return Refusal("allocation_preview",409);
        }
        catch (System.Security.Cryptography.CryptographicException) { return Refusal("allocation_preview",409); }

        var at=clock.GetUtcNow().UtcDateTime;
        if (cal.Resolve(at).ProductionDate!=day) return Refusal("allocation_day",409);
        AllocationRevision? next;
        try { next=book.Publish(old.Version,at,Me.Id,day,request.Reason,request.Restore,rows); }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            HttpContext.RequestServices.GetRequiredService<ILogger<RegisterAllocationsController>>()
                .LogError(e,"Allocation publication stopped at revision {Revision}",old.Version);
            return Refusal("allocation_recovery",409);
        }
        return next==null ? Refusal("allocation_stale",409) : Ok(new {next.Version,next.AtUtc});
    }
}
