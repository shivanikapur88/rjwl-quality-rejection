using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Quality.Core.Analysis;

namespace Quality.Data;

/// <summary>db/18: one complete analysis bundle per row.</summary>
public sealed class AnalysisDatasetRecord
{
    public long Id { get; set; }
    public string Kind { get; set; } = "";
    public Guid Revision { get; set; }
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    public DateOnly DataThrough { get; set; }
    public string Source { get; set; } = "";
    public string TableRows { get; set; } = "{}";
    public string Payload { get; set; } = "{}";
    public bool IsCurrent { get; set; }
    public Guid? BasedOnRevision { get; set; }
    public DateTime PublishedAt { get; set; }
    public int PublishedBy { get; set; }
}

/// <summary>
/// SQL store of analysis datasets. Publishing re-reads the current version under an exclusive app lock in the same transaction as
/// the switch, so two administrators cannot both replace the same version, and readers see the old or the new bundle, never a mix.
/// </summary>
public sealed class EfAnalysisDatasetStore : IAnalysisDatasetStore
{
    private readonly MasterDbContext _db;
    // Bundles are immutable per revision: parsed once per process.
    private static readonly ConcurrentDictionary<Guid, AnalysisBundle> Parsed = new();
    public EfAnalysisDatasetStore(MasterDbContext db) => _db = db;

    private static StoredAnalysisDataset ToStored(AnalysisDatasetRecord r) => new(r.Revision,
        Parsed.GetOrAdd(r.Revision, _ => AnalysisJson.Deserialize(r.Payload)), DateTime.SpecifyKind(r.PublishedAt, DateTimeKind.Utc), r.PublishedBy,
        JsonSerializer.Deserialize<Dictionary<string, int>>(r.TableRows, AnalysisJson.Options) ?? new());

    public async Task<StoredAnalysisDataset?> GetCurrentAsync(string kind, CancellationToken ct = default)
    {
        // Metadata first; the payload is read only when this revision has not been parsed yet.
        var meta = await _db.AnalysisDatasets.AsNoTracking().Where(x => x.Kind == kind && x.IsCurrent)
            .Select(x => new { x.Id, x.Revision, x.PublishedAt, x.PublishedBy, x.TableRows }).FirstOrDefaultAsync(ct);
        if (meta is null) return null;
        if (!Parsed.TryGetValue(meta.Revision, out var bundle))
        {
            var payload = await _db.AnalysisDatasets.AsNoTracking().Where(x => x.Id == meta.Id).Select(x => x.Payload).FirstAsync(ct);
            bundle = Parsed.GetOrAdd(meta.Revision, _ => AnalysisJson.Deserialize(payload));
        }
        return new StoredAnalysisDataset(meta.Revision, bundle, DateTime.SpecifyKind(meta.PublishedAt, DateTimeKind.Utc), meta.PublishedBy,
            JsonSerializer.Deserialize<Dictionary<string, int>>(meta.TableRows, AnalysisJson.Options) ?? new());
    }

    public async Task<(PublishConflict Conflict, StoredAnalysisDataset? Current)> PublishAsync(string kind, StoredAnalysisDataset next, Guid? basedOn, bool confirmPeriodChange, CancellationToken ct = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        var rc = await _db.Database.SqlQueryRaw<int>(
            "DECLARE @rc int; EXEC @rc = sys.sp_getapplock @Resource = N'qa.AnalysisDatasets.publish', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000; SELECT @rc AS [Value];")
            .ToListAsync(ct);
        if (rc.Count == 0 || rc[0] < 0) throw new Quality.Core.Abstractions.AdminWriteBusyException();
        var current = await _db.AnalysisDatasets.Where(x => x.Kind == kind && x.IsCurrent).FirstOrDefaultAsync(ct);
        if (current?.Revision != basedOn) return (PublishConflict.RevisionChanged, current is null ? null : ToStored(current));
        if (current is not null && !confirmPeriodChange && (current.PeriodFrom != next.Bundle.PeriodFrom || current.PeriodTo != next.Bundle.PeriodTo))
            return (PublishConflict.PeriodChanged, ToStored(current));
        if (current is not null) { current.IsCurrent = false; await _db.SaveChangesAsync(ct); }   // the filtered unique index allows one current row
        _db.AnalysisDatasets.Add(new AnalysisDatasetRecord
        {
            Kind = kind, Revision = next.Revision, PeriodFrom = next.Bundle.PeriodFrom, PeriodTo = next.Bundle.PeriodTo, DataThrough = next.Bundle.DataThrough,
            Source = next.Bundle.Source, TableRows = JsonSerializer.Serialize(next.TableRows, AnalysisJson.Options), Payload = AnalysisJson.Serialize(next.Bundle),
            IsCurrent = true, BasedOnRevision = basedOn, PublishedAt = next.PublishedAtUtc, PublishedBy = next.PublishedBy,
        });
        // Fable check: publication is audited like a production-count import (same transaction).
        _db.AuditLog.Add(new Quality.Core.Entities.AuditLogEntry { UserId = next.PublishedBy, Action = Quality.Core.Common.AuditActions.AnalysisDatasetPublished, EntityType = "AnalysisDatasets",
            EntityId = next.Revision.ToString(), OldValue = current?.Revision.ToString(), Timestamp = next.PublishedAtUtc,
            NewValue = JsonSerializer.Serialize(new { next.Bundle.Source, next.Bundle.PeriodFrom, next.Bundle.PeriodTo, next.Bundle.DataThrough, Rows = next.TableRows }, AnalysisJson.Options) });
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        Parsed.TryAdd(next.Revision, next.Bundle);
        return (PublishConflict.None, next);
    }
}
