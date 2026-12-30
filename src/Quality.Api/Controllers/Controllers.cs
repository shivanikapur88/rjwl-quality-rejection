using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Quality.Api.Infrastructure;
using Quality.Core.Common;
using Quality.Core.Entities;
using Quality.Core.Dtos;
using Quality.Core.Services;

namespace Quality.Api.Controllers;

[ApiController, Route("api/health")]
public sealed class HealthController : ControllerBase
{
    /// <summary>Liveness: the API process answers. Used by the app's Settings screen. Says nothing about the databases.</summary>
    [HttpGet, AllowAnonymous]
    public IActionResult Get() => Ok(new { status = "ok" });

    /// <summary>
    /// Readiness: can the API reach the master database and every entry database? 200 when all are reachable, otherwise 503.
    /// Reports only "ok"/"unavailable" per component (no server names, no error text).
    /// Anonymous, so it is rate-limited per address and the result is cached for 10 seconds: a client looping on it cannot
    /// open five database connections per request (second full review).
    /// </summary>
    [HttpGet("ready"), AllowAnonymous, EnableRateLimiting("health")]
    [ProducesResponseType(typeof(ReadinessDto), 200), ProducesResponseType(typeof(ReadinessDto), 503)]
    public async Task<IActionResult> Ready([FromServices] Quality.Data.MasterDbContext master, [FromServices] Quality.Core.Abstractions.IEntryStoreRouter router,
        [FromServices] ReadinessCache cache, CancellationToken ct)
    {
        var (status, dto) = await cache.GetAsync(() => Probe(master, router), ct);
        return StatusCode(status, dto);
    }

    /// <summary>B7 (Astra M3): every register table and right the API uses (as db/15 grants them); one row per thing missing.
    /// B8 (Astra M4): every column of each column grant (a unit test compares this list with db/15).</summary>
    private const string RegisterGrantsSql = """
        SELECT v.Obj + N' ' + v.Perm + ISNULL(N' (' + v.Col + N')', N'') AS [Value]
        FROM (VALUES
            (N'qa.RegisterIssue', N'SELECT', NULL), (N'qa.RegisterIssue', N'INSERT', NULL),
            (N'qa.RegisterIssue', N'UPDATE', N'Resolved'),
            (N'qa.RegisterIssue', N'UPDATE', N'ResolvedBy'),
            (N'qa.RegisterIssue', N'UPDATE', N'Cavity'),
            (N'qa.RegisterIssue', N'UPDATE', N'ModelId'),
            (N'qa.RegisterIssue', N'UPDATE', N'FinishedAt'),
            (N'qa.RegisterIssue', N'UPDATE', N'FinishedBy'),
            (N'qa.RegisterIssue', N'UPDATE', N'EffectiveId'),
            (N'qa.RegisterIssue', N'UPDATE', N'EffectiveVersion'),
            (N'qa.RegisterIssue', N'UPDATE', N'BookingId'),
            (N'qa.RegisterStations', N'SELECT', NULL), (N'qa.RegisterDefects', N'SELECT', NULL),
            (N'qa.RegisterModels', N'SELECT', NULL), (N'qa.RegisterModels', N'INSERT', NULL), (N'qa.RegisterModels', N'UPDATE', N'IsActive'),
            (N'qa.RegisterDies', N'SELECT', NULL), (N'qa.RegisterDies', N'INSERT', NULL), (N'qa.RegisterDies', N'UPDATE', N'IsActive'),
            (N'qa.UserStations', N'SELECT', NULL), (N'qa.UserStations', N'INSERT', NULL), (N'qa.UserStations', N'DELETE', NULL),
            (N'qa.RegisterStationMachines', N'SELECT', NULL), (N'qa.RegisterStationMachines', N'INSERT', NULL), (N'qa.RegisterStationMachines', N'DELETE', NULL),
            (N'qa.RegisterSubmissions', N'SELECT', NULL), (N'qa.RegisterSubmissions', N'INSERT', NULL), (N'qa.RegisterSubmissions', N'UPDATE', N'Status'),
            (N'qa.RegisterSubmissions', N'UPDATE', N'CurrentVersion'), (N'qa.RegisterSubmissions', N'UPDATE', N'ApprovedVersion'),
            (N'qa.RegisterSubmissions', N'UPDATE', N'ApprovedBy'), (N'qa.RegisterSubmissions', N'UPDATE', N'ApprovedAt'),
            (N'qa.RegisterSubmissions', N'UPDATE', N'Signature'),
            (N'qa.RegisterVersions', N'SELECT', NULL), (N'qa.RegisterVersions', N'INSERT', NULL), (N'qa.RegisterVersions', N'VIEW DEFINITION', NULL),
            (N'qa.RegisterDecisions', N'SELECT', NULL), (N'qa.RegisterDecisions', N'INSERT', NULL), (N'qa.RegisterDecisions', N'VIEW DEFINITION', NULL),
            (N'qa.ShiftCloses', N'SELECT', NULL), (N'qa.ShiftCloses', N'INSERT', NULL), (N'qa.ShiftCloses', N'UPDATE', NULL),
            (N'qa.ShiftCovers', N'SELECT', NULL), (N'qa.ShiftCovers', N'INSERT', NULL),
            (N'qa.ShiftAttendance', N'SELECT', NULL), (N'qa.ShiftAttendance', N'INSERT', NULL), (N'qa.ShiftAttendance', N'UPDATE', N'EndedAt'),
            (N'qa.ShiftAttendance', N'UPDATE', N'HandoverAt'), (N'qa.ShiftAttendance', N'UPDATE', N'HandoverBy'), (N'qa.ShiftAttendance', N'UPDATE', N'HandoverNote'),
            (N'qa.RegisterStationMachineHistory', N'SELECT', NULL), (N'qa.RegisterStationMachineHistory', N'INSERT', NULL),
            (N'qa.RegisterReconciliations', N'SELECT', NULL), (N'qa.RegisterReconciliations', N'INSERT', NULL),
            (N'qa.RegisterRetiredIds', N'SELECT', NULL), (N'qa.RegisterRetiredIds', N'INSERT', NULL), (N'qa.RegisterRetiredIds', N'UPDATE', N'ReplacedBy'),
            (N'qa.RegisterRetiredIds', N'UPDATE', N'ReplacedRole'), (N'qa.RegisterCloseOps', N'SELECT', NULL), (N'qa.RegisterCloseOps', N'INSERT', NULL),
            (N'qa.RegisterDecisionGroups', N'SELECT', NULL), (N'qa.RegisterDecisionGroups', N'INSERT', NULL),
            (N'qa.RegisterReservedGroupIds', N'SELECT', NULL), (N'qa.RegisterReservedGroupIds', N'INSERT', NULL)
        ) v(Obj, Perm, Col)
        WHERE OBJECT_ID(v.Obj, N'U') IS NULL
           OR ISNULL(CASE WHEN v.Col IS NULL THEN HAS_PERMS_BY_NAME(v.Obj, N'OBJECT', v.Perm) ELSE HAS_PERMS_BY_NAME(v.Obj, N'OBJECT', v.Perm, v.Col, N'COLUMN') END, 0) = 0
        UNION ALL
        SELECT N'sys.sp_getapplock EXECUTE' WHERE ISNULL(HAS_PERMS_BY_NAME(N'sys.sp_getapplock', N'OBJECT', N'EXECUTE'), 0) = 0
        UNION ALL
        -- R55: db/20 (two-level review). Its last step adds this column, so the column says every earlier step of db/20 is done.
        SELECT N'qa.RegisterDecisions ReasonCode (db/20)' WHERE OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NOT NULL AND COL_LENGTH(N'qa.RegisterDecisions', N'ReasonCode') IS NULL
        UNION ALL
        -- R59: db/22 (booking points, rework matrix, queue watermark). Its last step adds this column.
        SELECT N'qa.RegisterSubmissions RowVerNum (db/22)' WHERE OBJECT_ID(N'qa.RegisterSubmissions', N'U') IS NOT NULL AND COL_LENGTH(N'qa.RegisterSubmissions', N'RowVerNum') IS NULL
        UNION ALL
        -- R61 (Astra R60 H4): db/24 records the route of each version (the HOD's month-end resolution) and is checked switched on
        SELECT N'qa.RegisterVersions Route CK_RegisterVersions_Route (db/24)' WHERE OBJECT_ID(N'qa.RegisterVersions', N'U') IS NOT NULL
            -- R65 (Astra R64): the column's shape as db/24 checks it (nvarchar(20), 40 bytes, NULL), not only that it exists
            AND (NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterVersions') AND name = N'Route'
                             AND TYPE_NAME(system_type_id) = N'nvarchar' AND max_length = 40 AND is_nullable = 1)
                 OR NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterVersions') AND name = N'CK_RegisterVersions_Route' AND is_disabled = 0 AND is_not_trusted = 0
                     -- R62 (Astra R61 M5): and its rule, compared as db/24 compares it. R63 (Astra R62 M4): exactly as SQL Server keeps it
                     -- (the literal is compared as written; a check of N'Hod Resolution' is reported). R64 (Astra R63 M5): the rule that
                     -- admits the exact value only (binary and by length); R61-R63's rule (case and trailing spaces ignored) is reported
                     AND definition COLLATE Latin1_General_BIN2
                         = N'([Route] IS NULL OR ([Route]) collate Latin1_General_BIN2=N''HodResolution'' AND datalength([Route])=(26))'))
        UNION ALL
        -- R65 (Astra R64): db/24's reserved group table, by the column shapes db/24 checks (GroupId uniqueidentifier NOT NULL, ReservedAt
        -- datetime2 NOT NULL) and its switched-on primary key of exactly (GroupId)
        SELECT N'qa.RegisterReservedGroupIds GroupId ReservedAt PK_RegisterReservedGroupIds (db/24)' WHERE OBJECT_ID(N'qa.RegisterReservedGroupIds', N'U') IS NOT NULL
            AND (NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterReservedGroupIds') AND name = N'GroupId' AND TYPE_NAME(system_type_id) = N'uniqueidentifier' AND is_nullable = 0)
                 OR NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterReservedGroupIds') AND name = N'ReservedAt' AND TYPE_NAME(system_type_id) = N'datetime2' AND is_nullable = 0)
                 OR NOT EXISTS (SELECT 1 FROM sys.indexes i WHERE i.object_id = OBJECT_ID(N'qa.RegisterReservedGroupIds') AND i.is_primary_key = 1 AND i.is_disabled = 0
                     AND ISNULL((SELECT STRING_AGG(c.name, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                                 WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0), N'') = N'GroupId'))
        UNION ALL
        -- R65 (Astra R64 H4): db/25 keeps the booking a rework result was recorded against: the two columns by shape and their check,
        -- switched on, trusted and exactly as db/25 checks it
        SELECT N'qa.RegisterDecisions EffectiveSubmissionId EffectiveVersion CK_RegisterDecisions_Effective (db/25)' WHERE OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NOT NULL
            AND (NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'EffectiveSubmissionId' AND TYPE_NAME(system_type_id) = N'uniqueidentifier' AND is_nullable = 1)
                 OR NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'EffectiveVersion' AND TYPE_NAME(system_type_id) = N'int' AND is_nullable = 1)
                 OR NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'CK_RegisterDecisions_Effective' AND is_disabled = 0 AND is_not_trusted = 0
                     AND definition COLLATE Latin1_General_BIN2
                         = N'([EffectiveSubmissionId] IS NULL AND [EffectiveVersion] IS NULL OR [EffectiveSubmissionId] IS NOT NULL AND [EffectiveVersion] IS NOT NULL AND [EffectiveVersion]>=(1) AND ([Decision]=N''ReworkFail'' OR [Decision]=N''ReworkPass''))'))
        UNION ALL
        -- R66 (Astra R65 M6): db/26's binding trigger on qa.RegisterDecisions, switched on, AFTER INSERT and UPDATE only, and exactly
        -- db/26's text (SHA-256 of the definition SQL Server keeps, carriage returns removed so a CRLF checkout of the script matches)
        -- R67 (Astra R66 M2): db/27's text (the walk over the whole amendment history, no depth limit); db/26's text is reported
        SELECT N'qa.TR_RegisterDecisions_EffectiveBinding (db/27)' WHERE OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM sys.triggers t WHERE t.object_id = OBJECT_ID(N'qa.TR_RegisterDecisions_EffectiveBinding') AND t.parent_id = OBJECT_ID(N'qa.RegisterDecisions')
                AND t.is_disabled = 0 AND t.is_instead_of_trigger = 0
                AND HASHBYTES('SHA2_256', REPLACE(OBJECT_DEFINITION(t.object_id), NCHAR(13), N'')) = 0x1A9B643E1DF1B97121B1D1B008EEF1B74543363082A692A15D2323869D72214A
                AND (SELECT COUNT(*) FROM sys.trigger_events e WHERE e.object_id = t.object_id AND e.type_desc IN (N'INSERT', N'UPDATE')) = 2
                AND (SELECT COUNT(*) FROM sys.trigger_events e WHERE e.object_id = t.object_id) = 2)
        UNION ALL
        -- R124: db/27's listing for the HOD, by its text as above. Only its definition is read (VIEW DEFINITION, db/15); it is never run here.
        -- A login that may not read it does not see it at all, so a missing listing and a missing right give the same line.
        SELECT CASE WHEN OBJECT_ID(N'qa.RegisterUnresolvedBindings', N'P') IS NULL THEN N'qa.RegisterUnresolvedBindings missing or not readable (db/27)'
                    ELSE N'qa.RegisterUnresolvedBindings of another version (db/27)' END
        WHERE OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NOT NULL
            AND ISNULL(HASHBYTES('SHA2_256', REPLACE(OBJECT_DEFINITION(OBJECT_ID(N'qa.RegisterUnresolvedBindings', N'P')), NCHAR(13), N'')), 0x) <> 0x532E0520163E912F0FD2D4E6A34974C894C30D5546C2CB05ADF5769B2205694D
        UNION ALL
        -- R59 revised: db/22 lets a decision be a rework result (the API login reads the definition with VIEW DEFINITION, db/15)
        SELECT N'qa.RegisterDecisions CK_RegisterDecisions_Decision ReworkPass/ReworkFail (db/22)' WHERE OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'qa.RegisterDecisions') AND name = N'CK_RegisterDecisions_Decision'
                AND definition LIKE N'%''ReworkPass''%' AND definition LIKE N'%''ReworkFail''%' AND is_disabled = 0)
        UNION ALL
        -- R60 (Astra R59 H1): db/23 keeps one rework result per version (a unique filtered index), and records group decisions.
        -- R61 (Astra R60 M5): checked for what it holds, as UX_RegisterDecisions_Signer below: keys exactly (SubmissionId, VersionNo),
        -- neither descending; the filter with whitespace and brackets ignored but its quoted values exactly N'ReworkPass' and
        -- N'ReworkFail' as written. The same predicate is in db/23's repair and its check of the result (50042).
        SELECT N'qa.RegisterDecisions UX_RegisterDecisions_OneOutcome (db/23)' WHERE OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM sys.indexes i WHERE i.object_id = OBJECT_ID(N'qa.RegisterDecisions') AND i.name = N'UX_RegisterDecisions_OneOutcome' AND i.is_unique = 1 AND i.has_filter = 1 AND i.is_disabled = 0
                AND (REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(i.filter_definition, N' ', N''), NCHAR(9), N''), NCHAR(10), N''), NCHAR(13), N''), N'[', N''), N']', N'') IN (N'(DecisionIN(N''ReworkPass'',N''ReworkFail''))', N'(DecisionIN(N''ReworkFail'',N''ReworkPass''))', N'(Decision=N''ReworkPass''ORDecision=N''ReworkFail'')', N'(Decision=N''ReworkFail''ORDecision=N''ReworkPass'')') AND LEN(REPLACE(i.filter_definition, N'''', N'''''')) - LEN(i.filter_definition) = 4 AND CHARINDEX(N'N''ReworkPass''', i.filter_definition) > 0 AND CHARINDEX(N'N''ReworkFail''', i.filter_definition) > 0)
                AND ISNULL((SELECT STRING_AGG(c.name + CASE WHEN ic.is_descending_key = 1 THEN N' DESC' ELSE N'' END, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0), N'') = N'SubmissionId,VersionNo')
        UNION ALL
        -- R56 (Astra R55 H5): the database's own distinct-signer rule; a database upgraded with the R55 db/20 lacks it.
        -- R57 (Astra R56 M5): and switched on (a disabled trigger still exists), with the one-signer index and the decision index of
        -- the expected keys, both unique
        SELECT N'qa.TR_RegisterDecisions_Signers (db/20)' WHERE OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM sys.triggers WHERE object_id = OBJECT_ID(N'qa.TR_RegisterDecisions_Signers') AND is_disabled = 0)
        UNION ALL
        -- R58 (Astra R57 M6): the one-signer index is checked for what it holds, not its name: its keys in order (entry, version,
        -- signer), its filter (Verify and Approve only) and that it is switched on; a disabled index enforces nothing. The API login
        -- reads the filter only with VIEW DEFINITION on this table (db/15); without it this line and the grant line above are reported.
        -- R59: formatting is ignored but the quoted values are compared as written (exactly N'Verify' and N'Approve'); a descending
        -- key does not pass. The same predicate is in db/20's repair and its final message.
        SELECT N'qa.RegisterDecisions UX_RegisterDecisions_Signer (db/20)' WHERE OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM sys.indexes i WHERE i.object_id = OBJECT_ID(N'qa.RegisterDecisions') AND i.name = N'UX_RegisterDecisions_Signer' AND i.is_unique = 1 AND i.has_filter = 1 AND i.is_disabled = 0
                AND (REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(i.filter_definition, N' ', N''), NCHAR(9), N''), NCHAR(10), N''), NCHAR(13), N''), N'[', N''), N']', N'') IN (N'(DecisionIN(N''Verify'',N''Approve''))', N'(DecisionIN(N''Approve'',N''Verify''))', N'(Decision=N''Verify''ORDecision=N''Approve'')', N'(Decision=N''Approve''ORDecision=N''Verify'')') AND LEN(REPLACE(i.filter_definition, N'''', N'''''')) - LEN(i.filter_definition) = 4 AND CHARINDEX(N'N''Verify''', i.filter_definition) > 0 AND CHARINDEX(N'N''Approve''', i.filter_definition) > 0)
                AND ISNULL((SELECT STRING_AGG(c.name + CASE WHEN ic.is_descending_key = 1 THEN N' DESC' ELSE N'' END, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0), N'') = N'SubmissionId,VersionNo,DecidedBy')
        UNION ALL
        SELECT N'qa.RegisterDecisions UX_RegisterDecisions_VersionDecision (db/20)' WHERE OBJECT_ID(N'qa.RegisterDecisions', N'U') IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM sys.indexes i WHERE i.object_id = OBJECT_ID(N'qa.RegisterDecisions') AND i.name = N'UX_RegisterDecisions_VersionDecision' AND i.is_unique = 1 AND i.has_filter = 0 AND i.is_disabled = 0
                AND ISNULL((SELECT STRING_AGG(c.name + CASE WHEN ic.is_descending_key = 1 THEN N' DESC' ELSE N'' END, N',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0), N'') = N'SubmissionId,VersionNo,Decision')
        UNION ALL
        -- R124 (db/29): the index that finds a booking's corrections. Without it every decision reads and locks the whole table.
        SELECT N'qa.RegisterSubmissions IX_RegisterSubmissions_Amends (db/29)' WHERE OBJECT_ID(N'qa.RegisterSubmissions', N'U') IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal = 1 JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE i.object_id = OBJECT_ID(N'qa.RegisterSubmissions') AND i.name = N'IX_RegisterSubmissions_Amends' AND i.is_disabled = 0 AND i.has_filter = 0 AND c.name = N'AmendsSubmissionId')
        """;

    /// <summary>R124: the scripts to run, in order, for what readiness found missing. The answer is anonymous: it names scripts of this
    /// package only. The objects themselves go to the server log.</summary>
    public static string RegisterAdvice(IReadOnlyCollection<string> missing)
    {
        var issues = missing.Any(m => m.Contains("RegisterIssue", StringComparison.Ordinal));
        if (issues && missing.All(m => m.Contains("RegisterIssue", StringComparison.Ordinal))) return "RegisterIssue is unavailable. Apply db/28 to Master and repeat db/15 with the API login.";
        var scripts = missing.Select(m => System.Text.RegularExpressions.Regex.Match(m, @"\((db/\d+)\)$")).Where(m => m.Success).Select(m => m.Groups[1].Value)
            .Concat(issues ? ["db/28"] : []).Distinct().Order(StringComparer.Ordinal).ToList();
        var rights = missing.Any(m => !m.Contains("RegisterIssue", StringComparison.Ordinal) && (!m.EndsWith(')') || !m.Contains("(db/", StringComparison.Ordinal)));
        var text = rights ? "register: its tables or the API login's rights on them are incomplete; run db/19 and db/20, then db/15 again (see the database runbook)." : "register: the database is not at this release's version.";
        return scripts.Count == 0 ? text : text + (rights ? " If this message stays, run " : " Run ") + string.Join(", ", scripts) + ", then db/15 again" + (rights ? "." : " (see the database runbook).");
    }

    /// <summary>Each check gets its own time limit and is NOT tied to the calling request: a caller that disconnects must not
    /// turn a healthy database into a cached "unavailable" for everybody (third full review).</summary>
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);

    private async Task<(int, ReadinessDto)> Probe(Quality.Data.MasterDbContext master, Quality.Core.Abstractions.IEntryStoreRouter router)
    {
        var components = new Dictionary<string, string>();
        components["master"] = await CanConnect(t => master.Database.CanConnectAsync(t));
        foreach (var key in router.Keys) components["entries:" + key] = await CanConnect(t => router.CanConnectAsync(key, t));
        var connectFailed = components.Values.Any(v => v != "ok");   // a database could not even be reached (not a script/permission problem)
        // Round 2: entries are stamped with shifts from qa.ShiftDefinitions; a fallback calendar means those are not being used.
        var calendarProvider = HttpContext.RequestServices.GetRequiredService<Quality.Core.Services.IShiftCalendarProvider>();
        var calendar = await calendarProvider.GetAsync();
        // "unavailable" also when an older calendar is still in use because the latest read of the shift table failed.
        components["shifts"] = calendar.IsFallback || calendarProvider.LastLoadFailed ? "unavailable" : "ok";
        // Full review #5: entries without a production day are left out of reports; say so instead of silently under-counting.
        var warnings = new List<string>();
        // R60 (Astra M5): after Register:ShiftCutover the active shifts must be S1/S2 as db/21 sets them
        if (components["shifts"] == "ok")
        {
            var shiftCutover = HttpContext.RequestServices.GetRequiredService<Quality.Core.Register.RegisterOptions>().ShiftMap.Cutover;
            // R61 (Astra R60 M4): compared with the instant the S1/S2 day of the cutover starts (06:00 plant time), not with the
            // production date of the calendar in use: a legacy calendar whose day starts at 08:00 is still on the day before at 07:00.
            var nowUtc = HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            if (Quality.Core.Register.PlantShifts.CutoverProblem(calendar, shiftCutover, nowUtc) is { } cutProblem)
            { components["shifts"] = "not_s1_s2"; warnings.Add("shifts: " + cutProblem); }
            else if (Quality.Core.Register.PlantShifts.RanEarly(calendar, shiftCutover, nowUtc))
                warnings.Add($"shifts: S1/S2 are active before Register:ShiftCutover ({shiftCutover:yyyy-MM-dd}); entries are already stamped S1/S2.");
        }
        foreach (var key in router.Keys)
        {
            if (components["entries:" + key] != "ok") continue;
            try
            {
                using var cts = new CancellationTokenSource(ProbeTimeout);
                var n = await router.For(key).CountWithoutProductionDateAsync(cts.Token);
                if (n > 0) warnings.Add($"entries:{key}: some entries have no production day and are not in reports (see the database runbook, script 12).");
            }
            catch (Exception ex) when (ex is OperationCanceledException || Quality.Core.Abstractions.DbErrors.SqlNumber(ex) == -2)
            {
                // A slow count on a large shared table is not a failure of the API: say it could not be checked.
                warnings.Add($"entries:{key}: the check for entries without a production day took too long and was skipped.");
            }
            catch (Exception ex)
            {
                // Fifth review: CanConnectAsync only opens a connection. This query reads qa.QualityRejectionEntries, so a
                // missing column (script 12 not run) or a missing SELECT grant (db/15) shows here instead of every report
                // silently listing the shop as unavailable. Details go to the log; the anonymous answer stays generic.
                components["entries:" + key] = "unavailable";
                warnings.Add($"entries:{key}: connected, but reading the entries table failed; see the server log.");   // anonymous: no error details
                HttpContext.RequestServices.GetRequiredService<ILogger<HealthController>>().LogError(ex,
                    "Readiness: reading the entries table of {Store} failed (SQL error {SqlError}). Check that scripts 08-16 ran in that database and the API permissions (db/15).",
                    key, Quality.Core.Abstractions.DbErrors.SqlNumber(ex));
            }
        }
        // B7 (Astra M3): when the register is switched on, its tables (db/19) and the API login's grants on them (db/15, rerun after
        // 19) are checked under the API's own login, and sp_getapplock can be run: an install that skipped 19 or the rerun of 15
        // is "unavailable" here instead of failing at the first entry. A switched-off register is reported as "off".
        if (!HttpContext.RequestServices.GetRequiredService<Quality.Core.Register.RegisterOptions>().Enabled) components["register"] = "off";
        else if (components["master"] != "ok") components["register"] = "unavailable";
        else
        {
            try
            {
                using var cts = new CancellationTokenSource(ProbeTimeout);
                var missing = await master.Database.SqlQueryRaw<string>(RegisterGrantsSql).ToListAsync(cts.Token);
                components["register"] = missing.Count == 0 ? "ok" : "unavailable";
                if (missing.Count > 0)
                {
                    warnings.Add(RegisterAdvice(missing));
                    HttpContext.RequestServices.GetRequiredService<ILogger<HealthController>>().LogError("Readiness: register schema or grants missing: {Missing}", string.Join(", ", missing));
                }
            }
            catch (Exception ex)
            {
                components["register"] = "unavailable";
                HttpContext.RequestServices.GetRequiredService<ILogger<HealthController>>().LogError(ex, "Readiness: the register check failed.");
            }
        }
        var ok = components.Values.All(v => v is "ok" or "off");
        // Sixth Sonnet review: after a database restart the pools hold dead connections that would otherwise be discarded one
        // per failed use. Clearing them here (at most once per readiness period, 10 s) lets the API recover by itself quickly.
        if (connectFailed) Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
        var reg = HttpContext.RequestServices.GetRequiredService<Quality.Core.Register.RegisterOptions>();
        var profile = reg.Enabled ? $"Automatic detection={reg.AutomaticDetection}, stage traceability={reg.StageTraceability}, HOLD booking days={reg.HoldBookingDays?.ToString() ?? "unset"}, calendar={calendar.Zone.Id}" : null;
        return (ok ? 200 : 503, new ReadinessDto(ok ? "ok" : "unavailable", components, warnings.Distinct().ToList(), profile));

        static async Task<string> CanConnect(Func<CancellationToken, Task<bool>> probe)
        {
            using var cts = new CancellationTokenSource(ProbeTimeout);
            try { return await probe(cts.Token) ? "ok" : "unavailable"; } catch (Exception) { return "unavailable"; }
        }
    }
}

/// <summary>Holds the last readiness result for 10 seconds; concurrent callers share one probe.</summary>
public sealed class ReadinessCache(TimeProvider time)
{
    public static readonly TimeSpan For = TimeSpan.FromSeconds(10);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private sealed record Entry(DateTime At, int Status, ReadinessDto Dto);   // immutable: read without the lock, never torn
    private volatile Entry? _last;

    public async Task<(int Status, ReadinessDto Dto)> GetAsync(Func<Task<(int, ReadinessDto)>> probe, CancellationToken ct = default)
    {
        if (Fresh() is { } hit) return (hit.Status, hit.Dto);
        await _gate.WaitAsync(ct);   // a caller that gives up leaves the queue
        try
        {
            if (Fresh() is { } hit2) return (hit2.Status, hit2.Dto);
            var (status, dto) = await probe();
            _last = new Entry(time.GetUtcNow().UtcDateTime, status, dto);   // stamped when the probe FINISHED
            return (status, dto);
        }
        finally { _gate.Release(); }
    }

    private Entry? Fresh() => _last is { } l && time.GetUtcNow().UtcDateTime - l.At < For ? l : null;
}

[ApiController, Route("api/auth")]
public sealed class AuthController : ApiControllerBase
{
    private readonly AuthService _auth;
    private readonly LoginThrottle _throttle;
    public AuthController(AuthService auth, LoginThrottle throttle) => (_auth, _throttle) = (auth, throttle);

    /// <summary>429 "too_many_attempts" (with Retry-After) after repeated FAILED attempts from this client/for this login (review Q4).</summary>
    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("login"), RequestSizeLimit(8 * 1024)]   // no 30 MB anonymous bodies
    [ProducesResponseType(typeof(LoginResponse), 200), ProducesResponseType(429)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var client = LoginThrottle.ClientKey(HttpContext.Connection.RemoteIpAddress);
        var login = request?.Username ?? "";
        await _throttle.PrepareAsync(client, login, HttpContext.RequestAborted);   // known logins survive restarts (db/16)
        if (_throttle.TryBegin(client, login, out var known) is { } wait)   // checks AND reserves the attempt atomically (full review #2)
        {
            Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return ProblemFor(429, "too_many_attempts", "Too many failed sign-in attempts. Wait a few minutes and try again.");
        }
        ServiceResult<LoginResponse> result;
        try { result = await _auth.LoginAsync(request!); }
        catch
        {
            // Database down, timeout, client gone: not a wrong password, so it must not count (third full review).
            _throttle.Refund(client, login, known);
            throw;
        }
        if (result.IsSuccess) { _throttle.RecordSuccess(client, login, known); await _throttle.RememberAsync(client, login, CancellationToken.None); }
        // R128: a refused sign-in leaves a line in the server's log: when and from where. Never what was typed: people type passwords
        // into the name box, and an account's existence must not be readable from it.
        else if (result.Error!.Kind == ErrorKind.Unauthorized)
            HttpContext.RequestServices.GetRequiredService<ILogger<AuthController>>().LogWarning("A sign-in from {Address} was refused.", HttpContext.Connection.RemoteIpAddress);
        else _throttle.Refund(client, login, known);   // never reached the password check
        return Map(result);
    }
}

/// <summary>Lists that drive the inspector workflow. Phenomena and machines are always read from the database.</summary>
[ApiController, Route("api"), Authorize]
public sealed class CatalogController : ApiControllerBase
{
    private readonly CatalogService _catalog;
    public CatalogController(CatalogService catalog) => _catalog = catalog;

    [HttpGet("shops")]
    public async Task<IActionResult> Shops() => Map(await _catalog.GetShopsAsync(Me));

    [HttpGet("shops/{shopId:int}/stages")]
    public async Task<IActionResult> Stages(int shopId) => Map(await _catalog.GetStagesAsync(Me, shopId));

    [HttpGet("shops/{shopId:int}/stages/{stageId:int}/machines")]
    public async Task<IActionResult> Machines(int shopId, int stageId) => Map(await _catalog.GetMachinesAsync(Me, shopId, stageId));

    [HttpGet("shops/{shopId:int}/stages/{stageId:int}/phenomena")]
    public async Task<IActionResult> Phenomena(int shopId, int stageId) => Map(await _catalog.GetPhenomenaAsync(Me, shopId, stageId));
}

[ApiController, Route("api/rejection-entries"), Authorize]
public sealed class RejectionEntriesController : ApiControllerBase
{
    private readonly RejectionEntryService _entries;
    public RejectionEntriesController(RejectionEntryService entries) => _entries = entries;

    /// <summary>201 for a new entry, 200 when the same SubmissionId was already saved (safe retry).</summary>
    [HttpPost, Authorize(Roles = RoleNames.QualityInspector)]
    [ProducesResponseType(typeof(CreateEntryResult), 201), ProducesResponseType(typeof(CreateEntryResult), 200)]
    public async Task<IActionResult> Create([FromBody] CreateEntryRequest request) =>
        Map(await _entries.CreateAsync(Me, request), r => r.AlreadySubmitted
            ? Ok(r)
            : Created($"/api/rejection-entries/{r.Entry.ShopId}/{r.Entry.Id}", r));

    /// <summary>Legacy list: newest first, at most `limit` (default 50, max 200), toUtc INCLUSIVE. Not a complete history - use /page.</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int? shopId, [FromQuery] int? stageId, [FromQuery] DateTime? fromUtc, [FromQuery] DateTime? toUtc, [FromQuery] int? limit) =>
        Map(await _entries.ListAsync(Me, new EntryQuery(shopId, stageId, fromUtc, toUtc, limit)));

    /// <summary>
    /// Paged history (stable order, cursor-based). fromUtc inclusive, toUtc EXCLUSIVE; send the previous response's nextCursor
    /// as `cursor` to get the next page. `unavailableShops` lists shops whose database could not be read (page is incomplete).
    /// </summary>
    [HttpGet("page")]
    [ProducesResponseType(typeof(EntryPage), 200)]
    public async Task<IActionResult> Page([FromQuery] int? shopId, [FromQuery] int? stageId, [FromQuery] DateTime? fromUtc, [FromQuery] DateTime? toUtc, [FromQuery] int? limit, [FromQuery] string? cursor) =>
        Map(await _entries.PageAsync(Me, new EntryPageQuery(shopId, stageId, fromUtc, toUtc, limit, cursor)));

    /// <summary>Astra review: whether a save (by its submission id) was recorded: 200 with the entry, or 404. Used by the app to
    /// settle a save whose answer was lost, instead of guessing (no duplicate, no lost entry).</summary>
    [HttpGet("{shopId:int}/by-submission/{submissionId:guid}")]
    public async Task<IActionResult> GetBySubmission(int shopId, Guid submissionId) => Map(await _entries.GetBySubmissionAsync(Me, shopId, submissionId));

    /// <summary>Entry ids are only unique within one shop database, so the shop is part of the route.</summary>
    [HttpGet("{shopId:int}/{id:long}")]
    public async Task<IActionResult> Get(int shopId, long id) => Map(await _entries.GetAsync(Me, shopId, id));
}

[ApiController, Route("api/admin/phenomena"), Authorize(Roles = RoleNames.Administrator)]
public sealed class AdminPhenomenaController : ApiControllerBase
{
    private readonly PhenomenaAdminService _admin;
    public AdminPhenomenaController(PhenomenaAdminService admin) => _admin = admin;

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int? shopId, [FromQuery] int? stageId, [FromQuery] bool? isActive, [FromQuery] string? search) =>
        Map(await _admin.ListAsync(Me, shopId, stageId, isActive, search));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreatePhenomenonRequest request) =>
        Map(await _admin.CreateAsync(Me, request), r => Created($"/api/admin/phenomena/{r.Id}", r));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdatePhenomenonRequest request) => Map(await _admin.UpdateAsync(Me, id, request));

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> SetStatus(int id, [FromBody] SetStatusRequest request) => Map(await _admin.SetStatusAsync(Me, id, request));

    /// <summary>Allowed only for phenomena never used in any entry database; otherwise 409 and the client should deactivate.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id) => Map(await _admin.DeleteAsync(Me, id), _ => NoContent());
}

[ApiController, Route("api/admin/machines"), Authorize(Roles = RoleNames.Administrator)]
public sealed class AdminMachinesController : ApiControllerBase
{
    private readonly MachineAdminService _machines;
    public AdminMachinesController(MachineAdminService machines) => _machines = machines;

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int? shopId, [FromQuery] bool? isActive, [FromQuery] string? search) => Map(await _machines.ListAsync(Me, shopId, isActive, search));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateMachineRequest request) => Map(await _machines.CreateAsync(Me, request), r => Created($"/api/admin/machines/{r.Id}", r));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateMachineRequest request) => Map(await _machines.UpdateAsync(Me, id, request));

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> SetStatus(int id, [FromBody] SetStatusRequest request) => Map(await _machines.SetStatusAsync(Me, id, request));

    /// <summary>Only for machines never used in a rejection entry; otherwise 409 `machine_in_use` and the client should deactivate.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id) => Map(await _machines.DeleteAsync(Me, id), _ => NoContent());
}

[ApiController, Route("api/admin/users"), Authorize(Roles = RoleNames.Administrator)]
public sealed class AdminUsersController : ApiControllerBase
{
    private readonly UserAdminService _users;
    public AdminUsersController(UserAdminService users) => _users = users;

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? search, [FromQuery] bool? isActive) => Map(await _users.ListAsync(Me, search, isActive));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateUserRequest request) => Map(await _users.CreateAsync(Me, request), r => Created($"/api/admin/users/{r.Id}", r));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateUserRequest request) => Map(await _users.UpdateAsync(Me, id, request));

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> SetStatus(int id, [FromBody] SetStatusRequest request) => Map(await _users.SetStatusAsync(Me, id, request));

    [HttpPost("{id:int}/reset-password")]
    public async Task<IActionResult> ResetPassword(int id, [FromBody] ResetPasswordRequest request) => Map(await _users.ResetPasswordAsync(Me, id, request), _ => NoContent());
}

/// <summary>Feature #1: correction requests. Entries are never edited; an approved request reverses the entry (and may add a replacement).</summary>
[ApiController, Route("api"), Authorize]
public sealed class CorrectionsController : ApiControllerBase
{
    private readonly EntryCorrectionService _svc;
    public CorrectionsController(EntryCorrectionService svc) => _svc = svc;

    /// <summary>Inspector asks to correct one of their own entries. No proposed values = remove the entry; any value = corrected entry.</summary>
    [HttpPost("rejection-entries/{shopId:int}/{id:long}/corrections"), Authorize(Roles = RoleNames.QualityInspector)]
    [ProducesResponseType(typeof(CorrectionDto), 201)]
    public async Task<IActionResult> Create(int shopId, long id, [FromBody] CorrectionRequest request) =>
        Map(await _svc.RequestAsync(Me, shopId, id, request), r => Created($"/api/corrections/{r.Id}", r));

    /// <summary>Inspector: own requests. Supervisor: assigned shops. Administrator: all. Default status: Pending.</summary>
    [HttpGet("corrections")]
    public async Task<IActionResult> List([FromQuery] string? status = CorrectionStatus.Pending, [FromQuery] int? shopId = null) =>
        Map(await _svc.ListAsync(Me, string.Equals(status, "all", StringComparison.OrdinalIgnoreCase) ? null : status, shopId));

    /// <summary>Number of requests in the caller's scope (for badges and the dashboard tile); one query, no entry reads.</summary>
    [HttpGet("corrections/count")]
    public async Task<IActionResult> Count([FromQuery] string? status = CorrectionStatus.Pending, [FromQuery] int? shopId = null) =>
        Map(await _svc.CountAsync(Me, string.Equals(status, "all", StringComparison.OrdinalIgnoreCase) ? null : status, shopId));

    [HttpPost("corrections/{id:long}/approve"), Authorize(Roles = RoleNames.Supervisor + "," + RoleNames.Administrator)]
    public async Task<IActionResult> Approve(long id, [FromBody] CorrectionDecisionRequest? request) => Map(await _svc.ApproveAsync(Me, id, request));

    [HttpPost("corrections/{id:long}/reject"), Authorize(Roles = RoleNames.Supervisor + "," + RoleNames.Administrator)]
    public async Task<IActionResult> Reject(long id, [FromBody] CorrectionDecisionRequest? request) => Map(await _svc.RejectAsync(Me, id, request));

    [HttpPost("corrections/{id:long}/withdraw"), Authorize(Roles = RoleNames.QualityInspector)]
    public async Task<IActionResult> Withdraw(long id) => Map(await _svc.WithdrawAsync(Me, id));
}

/// <summary>Features #2, #4, #6: plant calendar and rejection totals.</summary>
[ApiController, Route("api/reports"), Authorize]
public sealed class ReportsController : ApiControllerBase
{
    private readonly ReportService _reports;
    public ReportsController(ReportService reports) => _reports = reports;

    /// <summary>Today's production date, current shift and the shift list (any signed-in user).</summary>
    [HttpGet("calendar")]
    [ProducesResponseType(typeof(CalendarDto), 200)]
    public async Task<IActionResult> Calendar() => Ok(await _reports.CalendarAsync());

    /// <summary>Totals for production days fromDate..toDate (inclusive; default today), optional shop and shift. Supervisor/administrator.</summary>
    [HttpGet("totals")]
    [ProducesResponseType(typeof(ReportDto), 200)]
    public async Task<IActionResult> Totals([FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate, [FromQuery] int? shopId, [FromQuery] string? shiftCode, [FromQuery] int? top,
        [FromQuery] int? machineId, [FromQuery] int? phenomenonId, [FromQuery] bool compare = false) =>
        Map(await _reports.RangeAsync(Me, new ReportQuery(fromDate, toDate, shopId, shiftCode, top, machineId, phenomenonId, compare)));

    /// <summary>Round 3 drill-down: the entries behind a selection (same filters as totals; reversed excluded), newest first.
    /// R61: <c>settingUsage=true</c> lists the machine-setting usage of the selection instead (not a rejection from 7 Dec 2026).</summary>
    [HttpGet("entries")]
    [ProducesResponseType(typeof(ReportEntriesDto), 200)]
    public async Task<IActionResult> Entries([FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate, [FromQuery] int? shopId, [FromQuery] string? shiftCode,
        [FromQuery] int? machineId, [FromQuery] int? phenomenonId, [FromQuery] int? limit, [FromQuery] string? excludeShops, [FromQuery] bool settingUsage = false) =>
        Map(await _reports.EntriesAsync(Me, new ReportQuery(fromDate, toDate, shopId, shiftCode, null, machineId, phenomenonId), limit,
            excludeShops?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), settingUsage));

    /// <summary>Mobile redesign §4 (observation mode): entries that may be one rejection saved twice: same shop, inspector,
    /// machine, phenomenon and quantity within 10 minutes under different submission ids. Supervisor/administrator; read-only.</summary>
    [HttpGet("possible-duplicates")]
    [ProducesResponseType(typeof(PossibleDuplicatesDto), 200)]
    public async Task<IActionResult> PossibleDuplicates([FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate, [FromQuery] int? shopId, [FromQuery] string? shiftCode,
        [FromQuery] int? machineId, [FromQuery] int? phenomenonId) =>
        Map(await _reports.PossibleDuplicatesAsync(Me, new ReportQuery(fromDate, toDate, shopId, shiftCode, null, machineId, phenomenonId)));
}

/// <summary>Round 3, #8: production counts for the rejection rate (administrators).</summary>
[ApiController, Route("api/admin/production-counts"), Authorize(Roles = RoleNames.Administrator)]
public sealed class ProductionCountsController : ApiControllerBase
{
    /// <summary>Validate (dryRun = true, the default) or apply an upload. All-or-nothing; problems are listed by row.</summary>
    [HttpPost, RequestSizeLimit(2_000_000)]
    [ProducesResponseType(typeof(ProductionCountResult), 200)]
    public async Task<IActionResult> Upload([FromBody] ProductionCountUpload request, [FromServices] ProductionCountService svc) =>
        Map(await svc.UploadAsync(Me, request));
}

/// <summary>Feature #8: machine QR codes.</summary>
[ApiController, Route("api"), Authorize]
public sealed class MachineQrController : ApiControllerBase
{
    /// <summary>Resolves a scanned label (inspector). 409 machine_inactive, 403 shop_not_assigned, 400 qr_invalid.</summary>
    [HttpGet("machines/lookup"), Authorize(Roles = RoleNames.QualityInspector)]
    [ProducesResponseType(typeof(MachineLookupDto), 200)]
    public async Task<IActionResult> Lookup([FromQuery] string code, [FromServices] MachineLookupService svc) => Map(await svc.LookupAsync(Me, code));

    /// <summary>SVG QR code for printing a machine label (administrator). Content: RJWLQR:M:&lt;id&gt;.</summary>
    [HttpGet("admin/machines/{id:int}/qr.svg"), Authorize(Roles = RoleNames.Administrator)]
    public async Task<IActionResult> QrSvg(int id, [FromServices] Quality.Core.Abstractions.IMasterData master)
    {
        if (await master.GetMachineAsync(id) is null) return ProblemFor(404, "machine_not_found", "Machine not found.");
        using var data = new QRCoder.QRCodeGenerator().CreateQrCode(MachineLookupService.LabelPayload(id), QRCoder.QRCodeGenerator.ECCLevel.Q);
        var svg = new QRCoder.SvgQRCode(data).GetGraphic(8);
        return Content(svg, "image/svg+xml");
    }
}

/// <summary>
/// Analysis release (pilot): read-only screens over the published workbook dataset (db/18), kept apart from live entries.
/// Supervisors assigned to every shop the dataset covers, and administrators. Inspectors get 403.
/// </summary>
[ApiController, Route("api/analysis"), Authorize(Roles = RoleNames.Supervisor + "," + RoleNames.Administrator)]
public sealed class AnalysisController : ApiControllerBase
{
    private readonly Quality.Core.Analysis.AnalysisService _svc;
    public AnalysisController(Quality.Core.Analysis.AnalysisService svc) => _svc = svc;

    /// <summary>The visible dataset: revision, period, data-through date and rows per table (zero-row tables included).</summary>
    [HttpGet("dataset")]
    public async Task<IActionResult> Dataset() => Map(await _svc.InfoAsync(Me));

    /// <summary>Model &amp; Defect: rejects by model, stage where found and defect; mode = count | rate.</summary>
    [HttpGet("model-defect")]
    public async Task<IActionResult> ModelDefect([FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate, [FromQuery] string? stage, [FromQuery] string? model, [FromQuery] string? mode) =>
        Map(await _svc.ModelDefectAsync(Me, fromDate, toDate, stage, model, mode));

    /// <summary>Air leakage by die and casting date for one model; the cohort defaults to the dataset period.</summary>
    [HttpGet("air-leakage")]
    public async Task<IActionResult> AirLeakage([FromQuery] string? model, [FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate, [FromQuery] string? die) =>
        Map(await _svc.AirLeakageAsync(Me, model, fromDate, toDate, die));

    /// <summary>Daily reconciliation: register vs independently calculated figures (difference = calculated − register).</summary>
    [HttpGet("reconciliation")]
    public async Task<IActionResult> Reconciliation([FromQuery] DateOnly? date, [FromQuery] string? shiftCode) => Map(await _svc.ReconciliationAsync(Me, date, shiftCode));

    /// <summary>Casting loss: warm-up + casting defects + machine setting = CR.</summary>
    [HttpGet("casting-loss")]
    public async Task<IActionResult> CastingLoss([FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate) => Map(await _svc.CastingLossAsync(Me, fromDate, toDate));

    /// <summary>Rework workload by cause, date and model (operations).</summary>
    [HttpGet("rework")]
    public async Task<IActionResult> Rework([FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate, [FromQuery] string? cause) => Map(await _svc.ReworkAsync(Me, fromDate, toDate, cause));

    /// <summary>Casting WIP stock movement and late detection at PT and final.</summary>
    [HttpGet("wip")]
    public async Task<IActionResult> Wip([FromQuery] DateOnly? fromDate, [FromQuery] DateOnly? toDate, [FromQuery] string? model) => Map(await _svc.WipAsync(Me, fromDate, toDate, model));
}

/// <summary>Analysis release: an administrator validates (dryRun, the default) or publishes a complete analysis dataset.</summary>
[ApiController, Route("api/admin/analysis-datasets"), Authorize(Roles = RoleNames.Administrator)]
public sealed class AdminAnalysisDatasetsController : ApiControllerBase
{
    [HttpPost, RequestSizeLimit(16_000_000)]
    public async Task<IActionResult> Publish([FromBody] Quality.Core.Analysis.AnalysisPublishRequest request, [FromServices] Quality.Core.Analysis.AnalysisService svc) =>
        Map(await svc.PublishAsync(Me, request));
}

/// <summary>
/// db/19: the paperless shop-floor register. Every call is scoped on the server by the account's register role (Operator,
/// Quality Manager, plant Quality Manager, Management) and its shops and stations; nothing relies on the screen hiding a button.
/// </summary>
[ApiController, Route("api/register"), Authorize, RegisterGate]
public sealed class RegisterController : ApiControllerBase
{
    private readonly Quality.Core.Register.RegisterService _svc;
    private readonly Quality.Data.EfRegisterStore _store;
    public RegisterController(Quality.Core.Register.RegisterService svc, Quality.Data.EfRegisterStore store) { _svc = svc; _store = store; }

    public sealed record StartShiftBody(string? StationCode, int? ShopId, DateOnly ProductionDate, string ShiftCode, List<int>? MachineIds, int? App = null, Guid? ExpectedAttendanceId = null, bool Renew = false);
    /// <param name="AttendanceId">B11 (Astra H4): the stint the operator's Close is for (taken when Close was pressed).</param>
    /// <param name="CloseId">B11 (Astra H3): this Close's own number, chosen on the tablet; a repeat is answered, never done twice.</param>
    public sealed record ShiftBody(int ShopId, DateOnly ProductionDate, string ShiftCode, int UnsyncedOnDevice = 0, Guid? AttendanceId = null, Guid? CloseId = null, int? App = null);
    public sealed record SettleCloseBody(bool Cancel);
    public sealed record ReopenBody(int ShopId, DateOnly ProductionDate, string ShiftCode, string Reason);
    public sealed record CoverBody(int ShopId, DateOnly ProductionDate, string ShiftCode, int UserId = 0, string? AlternateLogin = null);
    public sealed record ConfirmHandoverBody(int ShopId, DateOnly ProductionDate, string ShiftCode, Guid AttendanceId, string? Reason);
    public sealed record NotWorkedBody(int ShopId, DateOnly ProductionDate, string ShiftCode, string? Note);

    /// <summary>Who am I in the register: role, stations (operators) and the actions each offers.</summary>
    [HttpGet("me")]
    public async Task<IActionResult> MeInfo()
    {
        var role = Quality.Core.Register.RegisterService.RoleOf(Me);
        var stations = role == Quality.Core.Register.RegisterRoles.Operator ? (await _svc.MyStationsAsync(Me)).Value : null;
        return Ok(new { registerRole = role, stations });
    }

    /// <summary>R58 (Astra R57 M3): the machines a booking at this station may name on that day and shift (the server's own historical
    /// rule); a rebook or backdated booking chooses from these.</summary>
    [HttpGet("stations/{code}/machines")]
    public async Task<IActionResult> StationMachines(string code, [FromQuery] DateOnly date, [FromQuery] string shift) => Map(await _svc.StationMachinesAsync(Me, code, date, shift ?? ""));

    /// <summary>Everything a register screen needs after sign-in, for the given production day (default: today's).</summary>
    [HttpGet("context")]
    public async Task<IActionResult> Context([FromQuery] DateOnly? date, [FromServices] Quality.Core.Services.ReportService reports)
    {
        var cal = await reports.CalendarAsync();
        var r = await _svc.ContextAsync(Me, date ?? cal.ProductionDate);
        var cfg = HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        return Map(r, x => Ok(new {
            context = x, calendar = cal,
            machineAssist = x.Synthetic && cfg.GetValue<bool>("Register:EnableMachineAssist"),
            andonPreview = x.Synthetic && cfg.GetValue<bool>("Register:EnableMachineAssist") && !string.IsNullOrWhiteSpace(cfg["Register:AndonSnapshot"]),
            productionLinks = x.Shops.SelectMany(shop => new[] { "GDC", "LTM", "VMC" }
                .Select(source => new { shop = shop.Id, source, url = cfg[$"Register:Dashboards:{shop.Id}:{source}"] }))
                .Where(link => Uri.TryCreate(link.url, UriKind.Absolute, out var uri) &&
                    uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 &&
                    uri.Query.Length == 0 && uri.Fragment.Length == 0 && !uri.IsLoopback)
                .ToArray()
        }));
    }

    // The station and attendance come from the signed-in user. No caller-supplied upstream URL.
    [HttpGet("production-preview"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> ProductionPreview([FromQuery] int machine, [FromQuery] DateOnly day,
        [FromServices] IConfiguration config, [FromServices] TimeProvider clock)
    {
        var context = await _svc.ContextAsync(Me, day);
        var models = context.Value == null ? null : (await _svc.ModelsAsync(Me)).Value;
        if (context.Value is not { } current) return Map(context);
        var path=config.GetValue<bool>("Register:EnableMachineAssist") ? config["Register:AndonSnapshot"] : null;
        var preview=Quality.Core.Register.ProductionPreview.Read(path, current, machine, clock.GetUtcNow());
        if (preview.Signal is { } reading && current.OpenShift is { } open)
            preview=preview with { CountRecorded=await _svc.CountRecordedAsync(open.ShopId,reading) };
        return Map(context, x => {
            if ((preview.Signal?.ModelId ?? preview.ModelOnly) is int model &&
                models?.Any(m=>m.Id==model && m.IsActive && (preview.Signal?.DieId is not int die ||
                    m.Dies.Any(d=>d.Id==die && d.IsActive && d.ModelId==model)))!=true)
                return Ok(new Quality.Core.Register.ProductionPreview("invalid"));
            if(preview.Signal is { } s && x.OpenShift is {StationCode:not null} shift){
                var protector=HttpContext.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector("Register.ProductionObservation.v1");
                var evidence=new Quality.Core.Register.SignalEvidence(x.UserId,shift.Id,shift.StationCode,s);
                preview=preview with { Proof=protector.Protect(System.Text.Json.JsonSerializer.Serialize(evidence)) };
            }
            return Ok(preview);
        });
    }

    /// <summary>The punch lists by station: the defect columns of each stage's DPR sheet, and the rework operations and causes.</summary>
    [HttpGet("catalogue")]
    public async Task<IActionResult> Catalogue() => Map(await _svc.CatalogueAsync(Me));

    /// <summary>The model and die (cavity) master the operator chooses from.</summary>
    [HttpGet("models")]
    public async Task<IActionResult> Models() => Map(await _svc.ModelsAsync(Me));

    /// <summary>Administrator: add models and dies (model + cavity no.), e.g. the output of tools/die_master_from_workbook.py.
    /// Adds only what is missing; never renames, retires or deletes.</summary>
    [HttpPost("admin/dies"), Authorize(Roles = RoleNames.Administrator)]
    public async Task<IActionResult> AddDies([FromBody] List<Quality.Core.Register.DieMasterRow> rows) =>
        Map(await _svc.AddDiesAsync(Me, rows), x => Ok(new { modelsAdded = x.Models, diesAdded = x.Dies }));

    public sealed record DieActiveBody(bool IsActive);

    [HttpPut("admin/dies/{id:int}/active"), Authorize(Roles = RoleNames.Administrator)]
    public async Task<IActionResult> SetDieActive(int id, [FromBody] DieActiveBody b, [FromServices] TimeProvider time) =>
        await _store.SetDieActiveAsync(id, b.IsActive, Me.Id, time.GetUtcNow().UtcDateTime) ? NoContent() : ProblemFor(404, "not_found", "Die not found.");

    [HttpPost("shift/start")]
    public async Task<IActionResult> StartShift([FromBody] StartShiftBody b) => Map(await _svc.StartShiftAsync(Me, b.StationCode, b.ShopId, b.ProductionDate, b.ShiftCode, b.MachineIds, b.App, b.ExpectedAttendanceId, b.Renew));

    [HttpPost("shift/end")]
    public async Task<IActionResult> EndShift() => Map(await _svc.EndShiftAsync(Me));

    /// <summary>201 for a new submission; 200 with alreadySubmitted when the same id and content arrive again (safe retry).</summary>
    [HttpPost("submissions")]
    public async Task<IActionResult> Submit([FromBody] Quality.Core.Register.SubmitRequest r) =>
        Map(await _svc.SubmitAsync(Me, r), x => x.AlreadySubmitted ? Ok(x) : Created($"/api/register/submissions/{x.Submission.SubmissionId}", x));

    /// <summary>B7 (Astra H1): settle an entry whose send the tablet could not confirm: the stored entry if it arrived, else the
    /// id is retired so that a late send of it is refused.</summary>
    [HttpPost("submissions/{id:guid}/retire")]
    public async Task<IActionResult> Retire(Guid id) => Map(await _svc.RetireAsync(Me, id));

    [HttpPost("submissions/reversal-receipt")]
    public async Task<IActionResult> ReversalReceipt([FromBody] Quality.Core.Register.SubmitRequest r) =>
        Map(await _svc.ReceiptMatchesAsync(Me, r), matches => Ok(new { matches }));

    [HttpGet("submissions/{id:guid}")]
    public async Task<IActionResult> Get(Guid id) => WithRequest(Map(await _svc.GetAsync(Me, id)), new { action = "read", submissionId = id });

    /// <summary>R57: a paging cursor sent back with a "Z" is bound as local time; it is compared with the stored UTC time.</summary>
    static DateTime? AsStored(DateTime? at) => at is DateTime d && d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : at;

    /// <summary>Filters apply before the limit; order=oldest lists the oldest first (the review queue). With the counts below, a
    /// screen shows "showing N of M" when a list reaches its limit (B3, Astra H9).</summary>
    [HttpGet("submissions")]
    public async Task<IActionResult> List([FromQuery] int? shopId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? shift, [FromQuery] string? status, [FromQuery] int? limit, [FromQuery] string? order,
        [FromQuery] bool? amendments, [FromQuery] int? skip, [FromQuery] DateTime? afterAt, [FromQuery] Guid? afterId, [FromQuery] bool? awaitingOutcome, [FromQuery] bool? hodRoute) =>
        Map(await _svc.ListAsync(Me, new Quality.Core.Register.RegisterQuery(shopId is int s ? [s] : null, from, to, shift, status, null, Math.Clamp(limit ?? 200, 1, 1000), order == "oldest", amendments, Math.Max(skip ?? 0, 0),
            afterId is null ? null : AsStored(afterAt), afterAt is null ? null : afterId, AwaitingOutcome: awaitingOutcome == true, HodRoute: hodRoute)));

    /// <summary>Complete counts by shop, day, shift and status (counted in SQL).
    [HttpGet("submissions/counts")]
    /// R58 (Astra R57 M5): with enteredSince and upToAt/upToId (and order=oldest), how many entered or changed since a time at or before
    /// the cursor of a later page: work that arrived behind it.</summary>
    public async Task<IActionResult> Counts([FromQuery] int? shopId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? shift, [FromQuery] string? status, [FromQuery] bool? amendments,
        [FromQuery] string? order, [FromQuery] DateTime? enteredSince, [FromQuery] DateTime? upToAt, [FromQuery] Guid? upToId, [FromQuery] long? changedFrom, [FromQuery] bool? hodRoute) =>
        Map(await _svc.CountsAsync(Me, new Quality.Core.Register.RegisterQuery(shopId is int s ? [s] : null, from, to, shift, status, null, 0, order == "oldest", amendments,
            EnteredSince: AsStored(enteredSince), UpToAt: upToId is null ? null : AsStored(upToAt), UpToId: upToAt is null ? null : upToId, ChangedFromRv: changedFrom, HodRoute: hodRoute)));

    /// <summary>R59: the commit watermark a screen keeps with the first page of a list (taken before that page is read).</summary>
    [HttpGet("submissions/watermark")]
    public async Task<IActionResult> Watermark() => Map(await _svc.WatermarkAsync(Me));

    /// <summary>R59: the entries (number and current version) that changed at or above a watermark at or before a later page's cursor,
    /// at most 200; the screen leaves out those it already showed at that version.</summary>
    [HttpGet("submissions/behind")]
    public async Task<IActionResult> Behind([FromQuery] int? shopId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] string? shift, [FromQuery] string? status, [FromQuery] bool? amendments,
        [FromQuery] string? order, [FromQuery] long changedFrom, [FromQuery] DateTime? upToAt, [FromQuery] Guid? upToId) =>
        Map(await _svc.BehindAsync(Me, new Quality.Core.Register.RegisterQuery(shopId is int s ? [s] : null, from, to, shift, status, null, 0, order == "oldest", amendments,
            UpToAt: upToId is null ? null : AsStored(upToAt), UpToId: upToAt is null ? null : upToId, ChangedFromRv: changedFrom)));

    /// <summary>R55: the verifier's / approver's summary by date, model and defect, each row listing its entries.</summary>
    [HttpGet("review/summary")]
    public async Task<IActionResult> ReviewSummary([FromQuery] int? shopId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] string? status,
        [FromQuery] string? shift, [FromQuery] DateTime? afterAt, [FromQuery] Guid? afterId, [FromQuery] DateTime? since, [FromQuery] long? fromWatermark, [FromQuery] string? reviewGroup) =>
        Map(await _svc.ReviewSummaryAsync(Me, shopId, from, to, status, shift, afterId is null ? null : AsStored(afterAt), afterAt is null ? null : afterId, AsStored(since), fromWatermark, reviewGroup));

    /// <summary>R74: the summary rows with each row's bookings of every status (selected verification and approval).</summary>
    [HttpGet("review/rows")]
    public async Task<IActionResult> ReviewRows([FromQuery] int? shopId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] string? shift, [FromQuery] string? reviewGroup,
        [FromQuery] string? rowKey, [FromQuery] string? after, [FromQuery] string? through) =>
        Map(await _svc.ReviewRowsAsync(Me, shopId, from, to, shift, reviewGroup, rowKey, after, through));   // R79 (Astra R78 M2): through = one read up to a booking   // R75 (Astra R74 H2): one row's next page

    /// <summary>R76 (Astra R75 M3): the chosen bookings as the range holds them now (by number), whatever pages a screen has loaded.</summary>
    [HttpPost("review/rows/resolve")]
    public async Task<IActionResult> ReviewResolve([FromBody] Quality.Core.Register.ReviewResolveRequest r) => Map(await _svc.ReviewResolveAsync(Me, r));

    /// <summary>R56 (Astra R55 H2): book a returned entry again at the right station, day or shift (a new entry, linked).</summary>
    [HttpPost("submissions/{id:guid}/rebook")]
    public async Task<IActionResult> Rebook(Guid id, [FromBody] Quality.Core.Register.RebookRequest r) => Map(await _svc.RebookAsync(Me, id, r));

    [HttpPost("submissions/{id:guid}/versions")]
    public async Task<IActionResult> Correct(Guid id, [FromBody] Quality.Core.Register.CorrectRequest r) => Map(await _svc.CorrectAsync(Me, id, r));

    /// <summary>Ratify &amp; approve, Return for correction, or Void as duplicate: always for the exact version reviewed.</summary>
    [HttpPost("submissions/{id:guid}/decision")]
    public async Task<IActionResult> Decide(Guid id, [FromBody] Quality.Core.Register.DecideRequest r)
    {
        var result = await _svc.DecideAsync(Me, id, r);
        if (result.Value is { } view) await Closure.AfterApprovalAsync([view.Submission], Me.Id);
        return WithRequest(Map(result), new { action = "decision", submissionId = id, version = r.Version, decision = r.Decision });
    }
    // R112 (plant reply B6): after any approval, close the HOLD its rejection carries. A replayed group or settle answer can close it
    // again; a single decision cannot be replayed, so a HOLD left open after it is closed by hand.
    private Quality.Api.Infrastructure.HoldClosure Closure => HttpContext.RequestServices.GetRequiredService<Quality.Api.Infrastructure.HoldClosure>();

    /// <summary>R59 revised: Correct Entry (verify) or approval of a group of entries, each at the exact version shown; all or nothing.</summary>
    [HttpPost("decisions/group")]
    public async Task<IActionResult> GroupDecide([FromBody] Quality.Core.Register.GroupDecideRequest r)
    {
        var result = await _svc.GroupDecideAsync(Me, r);
        if (result.Value is { } group) await Closure.AfterApprovalAsync(group.Entries.Select(e => e.Submission), Me.Id);
        return Map(result);
    }

    /// <summary>R62 (Astra R61 H1, H3): the signer settles a group number kept on a tablet: its receipt, or "not_recorded" (then final).</summary>
    [HttpPost("decisions/group/{groupId:guid}/settle")]
    public async Task<IActionResult> SettleGroup(Guid groupId)
    {
        var result = await _svc.SettleGroupAsync(Me, groupId);
        if (result.Value?.Entries is { } entries) await Closure.AfterApprovalAsync(entries.Select(e => e.Submission), Me.Id);
        return Map(result);
    }

    /// <summary>R63 (Astra R62 H3): the read-only lookup of a group number (for a damaged record the tablet cannot bind to its signer):
    /// the same answers as the settle, but nothing is closed; "open" when nothing is recorded and the number is not closed.</summary>
    [HttpGet("decisions/group/{groupId:guid}")]
    public async Task<IActionResult> LookupGroup(Guid groupId) => Map(await _svc.SettleGroupAsync(Me, groupId, close: false));

    [HttpGet("shifts/handover")]
    public async Task<IActionResult> Handover([FromQuery] int shopId, [FromQuery] DateOnly productionDate, [FromQuery] string shiftCode, [FromQuery] int unsyncedOnDevice = 0) =>
        Map(await _svc.HandoverAsync(Me, shopId, productionDate, shiftCode, unsyncedOnDevice));

    [HttpPost("shifts/close")]
    public async Task<IActionResult> Close([FromBody] ShiftBody b) => Map(await _svc.CloseShiftAsync(Me, b.ShopId, b.ProductionDate, b.ShiftCode, b.UnsyncedOnDevice, b.AttendanceId, b.CloseId, b.App));

    /// <summary>B11 (Astra H3): what became of a Close whose answer the tablet did not get: Closed (with its stint), Unknown (not
    /// seen; it may still arrive), or, with cancel, Cancelled (not seen, and refused if it arrives later).</summary>
    [HttpPost("shifts/close/{id:guid}/settle")]
    public async Task<IActionResult> SettleClose(Guid id, [FromBody] SettleCloseBody b) => Map(await _svc.SettleCloseAsync(Me, id, b.Cancel));

    /// <summary>A Quality Manager confirms an operator's handover, with how it was checked (B3, Astra H4).</summary>
    [HttpPost("shifts/handover/confirm")]
    public async Task<IActionResult> ConfirmHandover([FromBody] ConfirmHandoverBody b) => Map(await _svc.ConfirmHandoverAsync(Me, b.ShopId, b.ProductionDate, b.ShiftCode, b.AttendanceId, b.Reason));

    /// <summary>A Quality Manager records that a shop-shift was not worked (no entries, nobody started it) (B3, Astra M2).</summary>
    [HttpPost("shifts/not-worked")]
    public async Task<IActionResult> NotWorked([FromBody] NotWorkedBody b) => Map(await _svc.MarkNotWorkedAsync(Me, b.ShopId, b.ProductionDate, b.ShiftCode, b.Note));

    [HttpPost("shifts/reopen")]
    public async Task<IActionResult> Reopen([FromBody] ReopenBody b) => Map(await _svc.ReopenShiftAsync(Me, b.ShopId, b.ProductionDate, b.ShiftCode, b.Reason));

    [HttpPost("shifts/cover")]
    public async Task<IActionResult> Cover([FromBody] CoverBody b) => Map(await _svc.AssignCoverAsync(Me, b.ShopId, b.ProductionDate, b.ShiftCode, b.UserId, b.AlternateLogin));

    /// <summary>R59 revised: booked A/B/C and S1/S2 shifts reported as S1/S2, with the Unresolved bucket and the totals check.</summary>
    [HttpGet("reports/shift-map")]
    public async Task<IActionResult> ShiftMap([FromQuery] DateOnly from, [FromQuery] DateOnly to) => Map(await _svc.ShiftMapAsync(Me, from, to));

    [HttpGet("reports/period")]
    public async Task<IActionResult> Period([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] DateTime? asOf) =>
        Map(await _svc.PeriodReportAsync(Me, from, to, asOf is DateTime a ? DateTime.SpecifyKind(a.Kind == DateTimeKind.Local ? a.ToUniversalTime() : a, DateTimeKind.Utc) : null));

    [HttpGet("reports/morning")]
    public async Task<IActionResult> Morning([FromQuery] DateOnly date) => Map(await _svc.MorningAsync(Me, date));

    /// <summary>Administrator: the machines that work at a station (several GDC casting machines at GDC-CAST, machining machines at
    /// MC-LINE, leak testers at LEAK). Replaces the station's list; a machine listed here leaves any earlier station.</summary>
    [HttpPut("admin/stations/{code}/machines"), Authorize(Roles = RoleNames.Administrator)]
    public async Task<IActionResult> SetStationMachines(string code, [FromBody] List<int> machineIds, [FromServices] Quality.Core.Abstractions.IMasterData master, [FromServices] TimeProvider time)
    {
        var station = (await _store.GetStationsAsync()).FirstOrDefault(s => s.Code == code);
        if (station is null) return ProblemFor(404, "station_not_found", "Unknown station.");
        if (machineIds.Count > 500) return ProblemFor(400, "too_many", "At most 500 machines per station.");
        foreach (var id in machineIds.Distinct())
            if (await master.GetMachineAsync(id) is not { } m || m.ShopId != station.ShopId)
                return ProblemFor(400, "machine_not_in_shop", "Every machine must belong to the station's shop.");
        try { await _store.SetStationMachinesAsync(code, machineIds, Me.Id, time.GetUtcNow().UtcDateTime); }   // each change kept with who and when (Astra M1)
        catch (Quality.Core.Register.StationMapSequenceException e) { return ProblemFor(409, "out_of_sequence", e.Message); }   // B5 (Astra M4): checked in the write transaction
        return NoContent();
    }

    /// <summary>Administrator: the recorded changes of the station-machine map (machine, new and earlier station, from when, by whom).</summary>
    [HttpGet("admin/stations/history"), Authorize(Roles = RoleNames.Administrator)]
    public async Task<IActionResult> StationHistory() => Ok(await _store.GetStationMapChangesAsync());

    // ------------------------------------------------------------------ B3: the register beside the plant's sheets
    public sealed record AnalysisDatasetBody(string? Month, bool DryRun = true, Guid? BasedOnRevision = null, bool ConfirmPeriodChange = false, string? Fingerprint = null);

    /// <summary>The register month as a DPR workbook (the plant's layout) that the morning dashboard's "Upload sheets" reads.
    /// Only days whose expected shifts are all closed or confirmed as not worked; the "Register export" sheet names the rest.</summary>
    [HttpGet("export/dpr")]
    public async Task<IActionResult> ExportDpr([FromQuery] string? month, [FromQuery] string? layout, [FromServices] Quality.Core.Register.RegisterSheetsService sheets)
    {
        var r = await sheets.ExportDprAsync(Me, month, layout);
        if (!r.IsSuccess) return Map(r);
        Response.Headers["X-Register-Days"] = string.Join(",", r.Value!.Days.Select(d => d.ToString("yyyy-MM-dd")));
        // B4: shown beside the download (Astra M5: the RCM welding the morning dashboard leaves out; H4: rejects left out of the rate)
        Response.Headers["X-Register-Rcm-Welding"] = r.Value.RcmWelding.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Response.Headers["X-Register-Left-Out"] = r.Value.LeftOut.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Response.Headers["X-Register-Reads"] = r.Value.Attempts.ToString(System.Globalization.CultureInfo.InvariantCulture);   // H9: >1 when the register changed during a read
        // R128 (WS5): which layout it is, and whether the published morning dashboard reads it (decision 35: the earlier one only)
        Response.Headers["X-Register-Layout"] = r.Value.Layout; Response.Headers["X-Register-Dashboard"] = r.Value.DashboardReads ? "reads" : "does-not-read";
        return File(r.Value.File, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", r.Value.FileName);
    }

    /// <summary>Reconciles the plant's DPR workbook with the register (day by day, model by model, defect by defect, rework);
    /// the run is kept. The workbook itself is not stored: only its name, its SHA-256 and the compared figures.</summary>
    [HttpPost("reconcile"), ReconcilerOnly, RequestSizeLimit(42_000_000), RequestFormLimits(MultipartBodyLengthLimit = 42_000_000)]
    public async Task<IActionResult> Reconcile(IFormFile? file, [FromForm] string? month, [FromServices] Quality.Core.Register.RegisterSheetsService sheets)
    {
        if (file is null || file.Length == 0) return ProblemFor(400, "file_required", "Choose the plant's DPR workbook (.xlsx or .xlsm).");
        await using var s = file.OpenReadStream();
        return Map(await sheets.ReconcileAsync(Me, s, file.FileName, month));
    }

    /// <summary>R59: the six revised rejection sheets, the rework report and the bridge, from approved bookings.</summary>
    [HttpGet("sheets/views")]
    public async Task<IActionResult> SheetViews([FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromServices] Quality.Core.Register.RegisterSheetsService sheets) =>
        Map(await sheets.SheetViewsAsync(Me, from, to));

    [HttpGet("reports/trial-check")]
    public async Task<IActionResult> TrialCheck([FromServices] Quality.Core.Services.ReportService reports,
        [FromServices] IConfiguration config)
    {
        Response.Headers.CacheControl = "no-store";
        var cal = await reports.CalendarAsync();
        return Map(await _svc.TrialAsync(Me, cal.ProductionDate, cal.Shifts.Select(s=>s.ShiftCode).ToArray(),
            id=>config[$"Register:ModelCustomers:{id}"]));
    }

    [HttpGet("reports/management")]
    public async Task<IActionResult> ManagementReview([FromQuery] string? month, [FromQuery] string? shift,
        [FromServices] Quality.Core.Register.RegisterSheetsService sheets, [FromServices] IConfiguration config, [FromQuery] bool excel = false, [FromQuery] string? day = null, [FromQuery] string? lists = null)
    {
        Response.Headers.CacheControl = "no-store";
        var configured = config[$"Register:MachiningTargets:{month}"];
        decimal? target = decimal.TryParse(configured, System.Globalization.NumberStyles.AllowDecimalPoint,
            System.Globalization.CultureInfo.InvariantCulture, out var pct) && pct is >= 0 and <= 100 ? pct : null;
        var result = await sheets.ManagementAsync(Me, month, shift, id => config[$"Register:ModelCustomers:{id}"], target, day, excel);
        // R128 (W10 C): lists=on-demand is how the screen opens the report; without it every row is in the answer
        if (result.IsSuccess && !excel && lists == "on-demand") return Ok(result.Value!.ForScreen());
        if (!result.IsSuccess || !excel) return Map(result);
        return File(result.Value!.Workbook(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Management_{(result.Value!.AssignedShops ? "Assigned_shops_only_" : "")}{result.Value!.Day ?? month}_{shift}.xlsx");
    }

    [HttpGet("export/machining-review")]
    public async Task<IActionResult> MachiningReview([FromQuery] string? month, [FromQuery] string? shift,
        [FromServices] Quality.Core.Register.RegisterSheetsService sheets, [FromServices] IConfiguration config)
    {
        var result = await sheets.MachiningReviewAsync(Me, month, shift, id => config[$"Register:ModelCustomers:{id}"]);
        if (!result.IsSuccess) return Map(result);
        Response.Headers.CacheControl = "no-store";
        return File(result.Value!, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Machining_review_{month}_{shift}.xlsx");
    }

    [HttpGet("reconciliations")]
    public async Task<IActionResult> Reconciliations([FromQuery] string? month, [FromServices] Quality.Core.Register.RegisterSheetsService sheets) =>
        Map(await sheets.ListReconciliationsAsync(Me, month));

    [HttpGet("reconciliations/{id:long}")]
    public async Task<IActionResult> Reconciliation(long id, [FromServices] Quality.Core.Register.RegisterSheetsService sheets)
    {
        var r = await sheets.GetReconciliationAsync(Me, id);
        if (!r.IsSuccess) return Map(r);
        var x = r.Value!;
        return Ok(new { x.Id, x.Month, x.RunBy, x.RunAt, x.FileName, x.FileSha256, x.Source, x.Agree, x.Differs, x.RegisterOnly, x.SheetOnly, x.Verdict,
            x.Scope, x.MonthComplete, x.Controls, detail = System.Text.Json.JsonDocument.Parse(x.Lines).RootElement });
    }

    /// <summary>Administrator: publishes the register month as the app's analysis dataset (Analysis screens and Overview card).
    /// Dry run by default; a publish replaces the visible dataset only when the bundle passes every check.</summary>
    [HttpPost("admin/analysis-dataset"), Authorize(Roles = RoleNames.Administrator)]
    public async Task<IActionResult> AnalysisDataset([FromBody] AnalysisDatasetBody body, [FromServices] Quality.Core.Register.RegisterSheetsService sheets)
    {
        var r = await sheets.PublishAnalysisAsync(Me, body.Month, body.DryRun, body.BasedOnRevision, body.ConfirmPeriodChange, body.Fingerprint);
        if (!r.IsSuccess) return Map(r);
        var x = r.Value!.Result;
        // the publish result as before, with the fingerprint a publish must carry (B4, Astra H9)
        return Ok(new { x.Published, x.Revision, x.PeriodFrom, x.PeriodTo, x.DataThrough, x.TableRows, x.Problems, x.CurrentRevision, x.CurrentPeriod, r.Value.Fingerprint, reads = r.Value.Attempts });
    }

    /// <summary>Administrator: plant set-up from one list: operators' stations (by username) and each station's machines (by
    /// machine code). Dry run by default; with any problem nothing is written.</summary>
    [HttpPost("admin/setup"), Authorize(Roles = RoleNames.Administrator)]
    public async Task<IActionResult> Setup([FromBody] Quality.Core.Register.SetupRequest body, [FromServices] Quality.Core.Register.RegisterSheetsService sheets) =>
        Map(await sheets.SetupAsync(Me, body));

    /// <summary>Administrator: the stations an operator may punch at (the operator must also be assigned to the station's shop).</summary>
    [HttpPut("admin/users/{userId:int}/stations"), Authorize(Roles = RoleNames.Administrator)]
    public async Task<IActionResult> SetStations(int userId, [FromBody] List<string> stationCodes, [FromServices] TimeProvider time)
    {
        var known = (await _store.GetStationsAsync()).Select(s => s.Code).ToHashSet();
        if (stationCodes.Any(c => c is null || !known.Contains(c))) return ProblemFor(400, "station_not_found", "Unknown station.");
        await _store.SetUserStationsAsync(userId, stationCodes, Me.Id, time.GetUtcNow().UtcDateTime);
        return NoContent();
    }
}

/// <summary>B7 (Astra H7): every register endpoint is refused (403, with the reason's code) while the register is switched off on
/// this server, or for anyone outside the trial's participant list. The service checks again on submit.</summary>
/// R128: asked before the request's body is read, not after.
public sealed class RegisterGateAttribute : Attribute, Microsoft.AspNetCore.Mvc.Filters.IAuthorizationFilter
{
    public void OnAuthorization(Microsoft.AspNetCore.Mvc.Filters.AuthorizationFilterContext ctx)
    {
        var options = ctx.HttpContext.RequestServices.GetRequiredService<Quality.Core.Register.RegisterOptions>();
        if (ctx.HttpContext.User.Identity?.IsAuthenticated != true) return;
        if (options.Refusal(ctx.HttpContext.User.ToCurrentUser()) is { } off)
            ctx.Result = new ObjectResult(new ProblemDetails { Status = 403, Title = off.Message, Extensions = { ["code"] = off.Code } }) { StatusCode = 403 };
    }
}

/// <summary>R128: a person who may not reconcile is refused before their workbook (up to 42 MB) is read.</summary>
public sealed class ReconcilerOnlyAttribute : Attribute, Microsoft.AspNetCore.Mvc.Filters.IAuthorizationFilter
{
    public void OnAuthorization(Microsoft.AspNetCore.Mvc.Filters.AuthorizationFilterContext ctx)
    {
        if (ctx.Result is null && ctx.HttpContext.User.Identity?.IsAuthenticated == true && Quality.Core.Register.RegisterSheetsService.ReconcileRefusal(ctx.HttpContext.User.ToCurrentUser()) is { } no)
            ctx.Result = new ObjectResult(new ProblemDetails { Status = 403, Title = no.Message, Extensions = { ["code"] = no.Code } }) { StatusCode = 403 };
    }
}
