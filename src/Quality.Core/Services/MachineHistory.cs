using System.Text.Json;
using Quality.Core.Abstractions;
using Quality.Core.Common;

namespace Quality.Core.Services;

/// <summary>
/// Astra second recheck: a machine's active/inactive history from the audit log, for "which machines were expected to report
/// production on a given day". Each change gives the state AFTER it (from the action or the NewValue snapshot) and, where
/// recorded, BEFORE it (OldValue snapshot); a deletion ends the machine. The snapshot also gives the shop of a deleted machine.
/// </summary>
public sealed class MachineHistory
{
    private readonly List<(DateTime AtUtc, bool After)> _changes = new();
    private bool _initial;
    public int? ShopId { get; private set; }
    /// <summary>Astra third recheck: before this time the state is a GUESS (the first recorded change did not say what it
    /// replaced, e.g. a bulk-loader edit written before db/10 recorded OldValue). The guess is "active" (expected), so a missing
    /// count is shown as missing rather than the shift looking complete; reports flag such days as uncertain.</summary>
    public DateTime? UncertainBefore { get; private set; }
    public bool IsUncertainAt(DateTime instantUtc) => UncertainBefore is DateTime u && instantUtc < u;

    /// <summary>Active at <paramref name="instantUtc"/>: changes AT that instant count as already applied.</summary>
    public bool ActiveAt(DateTime instantUtc)
    {
        var state = _initial;
        foreach (var (at, after) in _changes) { if (at > instantUtc) break; state = after; }
        return state;
    }

    /// <summary>Active at any moment of [<paramref name="fromUtc"/>, <paramref name="toUtc"/>): active at the start, or made
    /// active before the end. A machine added or brought back during a production day counts for that day.</summary>
    public bool ActiveDuring(DateTime fromUtc, DateTime toUtc)
    {
        if (ActiveAt(fromUtc)) return true;
        foreach (var (at, after) in _changes) { if (at >= toUtc) break; if (at > fromUtc && after) return true; }
        return false;
    }

    private static (bool? Active, int? ShopId) Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return (null, null);
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            bool? active = r.TryGetProperty("IsActive", out var a) && (a.ValueKind is JsonValueKind.True or JsonValueKind.False) ? a.GetBoolean() : null;
            int? shop = r.TryGetProperty("ShopId", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : null;
            return (active, shop);
        }
        catch (JsonException) { return (null, null); }
    }

    public static Dictionary<int, MachineHistory> Build(IEnumerable<MachineStatusEvent> events)
    {
        var result = new Dictionary<int, MachineHistory>();
        foreach (var g in events.GroupBy(e => e.MachineId))
        {
            var h = new MachineHistory(); bool? initial = null;
            foreach (var e in g.OrderBy(e => e.AtUtc))
            {
                var (beforeSnap, oldShop) = Read(e.OldValue);
                var (afterSnap, newShop) = Read(e.NewValue);
                h.ShopId = newShop ?? oldShop ?? h.ShopId;
                bool? before = e.Action switch
                {
                    AuditActions.MachineCreated => false,
                    AuditActions.MachineActivated => beforeSnap ?? false,
                    AuditActions.MachineDeactivated => beforeSnap ?? true,
                    _ => beforeSnap,
                };
                bool? after = e.Action switch
                {
                    AuditActions.MachineActivated => true,
                    AuditActions.MachineDeactivated or AuditActions.MachineDeleted => false,
                    _ => afterSnap,
                };
                if (initial is null)
                {
                    if (before is null) h.UncertainBefore = e.AtUtc;   // what was it before? unknown: assume active, flag it
                    initial = before ?? true;
                }
                if (after is bool a) h._changes.Add((e.AtUtc, a));
            }
            h._initial = initial ?? false;
            result[g.Key] = h;
        }
        return result;
    }
}
