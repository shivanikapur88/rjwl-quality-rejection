using Microsoft.AspNetCore.DataProtection;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using System.Net;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Quality.Api.Infrastructure;
using Quality.Core.Abstractions;
using Quality.Core.Services;
using Quality.Data;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

// ---- Required configuration: fail fast with a clear message, never fall back to a hard-coded secret ----
string Require(string key) => !string.IsNullOrWhiteSpace(cfg[key]) ? cfg[key]! : throw new InvalidOperationException($"Missing configuration value '{key}'. See README (user-secrets / environment variables).");
var masterCs = Require("ConnectionStrings:Master");
// One entry store per shop. PRE and FINAL may point at the same database (entries are separated by ShopId).
var entryStores = new Dictionary<string, string>
{
    ["GDC"] = Require("ConnectionStrings:GdcEntries"), ["CNC"] = Require("ConnectionStrings:CncEntries"),
    ["PRE"] = Require("ConnectionStrings:PreEntries"), ["FINAL"] = Require("ConnectionStrings:FinalEntries"),
};
// Fail at start-up, not on the first request, if the plant time zone is unknown on this host (full review #9).
var plantZone = cfg["Plant:TimeZoneId"] is { Length: > 0 } tz ? tz : "Asia/Kolkata";
try { TimeZoneInfo.FindSystemTimeZoneById(plantZone); }
catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
{ throw new InvalidOperationException($"Plant:TimeZoneId '{plantZone}' is not known on this server (install time-zone data / ICU, or use the Windows id 'India Standard Time').", ex); }
var jwt = cfg.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();
if (Encoding.UTF8.GetByteCount(Require("Jwt:Key")) < 32) throw new InvalidOperationException("Jwt:Key must be at least 32 bytes.");
jwt.Key = cfg["Jwt:Key"]!;

builder.Services.Configure<JwtSettings>(cfg.GetSection("Jwt"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDataProtection().SetApplicationName("Quality.Register");
builder.Services.AddDbContext<MasterDbContext>(o => o.UseSqlServer(masterCs));
builder.Services.AddScoped<IMasterData, EfMasterData>();
builder.Services.AddScoped<IEntryStoreRouter>(_ => new EntryStoreRouter(entryStores));
builder.Services.AddScoped<ShopAccessGuard>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<RejectionEntryService>();
builder.Services.AddScoped<PhenomenaAdminService>();
builder.Services.AddScoped<MachineAdminService>();
builder.Services.AddScoped<UserAdminService>();
builder.Services.AddScoped<EntryCorrectionService>();
// R60 (Astra R59 M1): the first production day on which machine-setting usage is not a rejection (plant rule, 7 Dec 2026)
// R61 (Astra R60 reviewer note): absent keeps the plant rule date; a present value that is not yyyy-MM-dd stops start-up
builder.Services.AddSingleton(ReportSettings.Options(builder.Configuration[ReportSettings.SettingNotRejectionFromKey]));
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<MachineLookupService>();
builder.Services.AddScoped<ProductionCountService>();   // round 3
builder.Services.AddScoped<Quality.Core.Analysis.IAnalysisDatasetStore, Quality.Data.EfAnalysisDatasetStore>();   // analysis release (db/18)
builder.Services.AddScoped<Quality.Core.Analysis.AnalysisService>();
builder.Services.AddScoped<Quality.Data.EfRegisterStore>();   // db/19: shop-floor register
builder.Services.AddScoped<Quality.Core.Register.IRegisterStore>(sp => sp.GetRequiredService<Quality.Data.EfRegisterStore>());
// Do not silently clamp malformed approval levels or guess publisher identities.
var approvalText = cfg["Register:ApprovalLevels"] ?? "2";
if (approvalText is not ("1" or "2"))
    throw new InvalidOperationException("Register:ApprovalLevels must be 1 or 2. Confirmed rules require 2.");
static int[] PublisherIds(string? text, string setting = "AllocationPublishers")
{
    if (string.IsNullOrWhiteSpace(text)) return [];
    return text.Split(',',StringSplitOptions.TrimEntries).Select(value =>
        int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) && id>0
            ? id : throw new InvalidOperationException($"Register:{setting} requires positive numeric IDs separated by commas.")).Distinct().ToArray();
}
var registerOptions = new Quality.Core.Register.RegisterOptions(
    DateOnly.TryParse(builder.Configuration["Register:Cutover"], System.Globalization.CultureInfo.InvariantCulture, out var registerCutover) ? registerCutover : null,
    string.Equals(builder.Configuration["Register:SyntheticData"], "true", StringComparison.OrdinalIgnoreCase),
    // B7 (Astra H7): off unless switched on; an optional list of trial participants (employee codes)
    string.Equals(builder.Configuration["Register:Enabled"], "true", StringComparison.OrdinalIgnoreCase),
    Quality.Core.Register.RegisterOptions.ParseParticipants(builder.Configuration["Register:Participants"]),
    // R55: 2 = maker -> verifier (Section Incharge) -> approver (HOD); 1 = a Quality Manager approves directly
    approvalText == "2" ? 2 : 1,
    // R59: the booking points and review groups (the plant's 8 Dec layout when not configured)
    builder.Configuration.GetSection("Register:BookingPoints").GetChildren().Select(c => new Quality.Core.Register.BookingPoint(c["Code"] ?? "", c["Name"] ?? "", c["Stage"] ?? "",
        c.GetSection("Categories").GetChildren().Select(x => x.Value ?? "").ToList(), c["ReviewGroup"] ?? "", c["ReworkGroup"] ?? "")).ToList(),
    builder.Configuration.GetSection("Register:ReviewGroups").GetChildren().Select(c => new Quality.Core.Register.ReviewTeam(c["Code"] ?? "", c["Name"] ?? "",
        c.GetSection("Stages").GetChildren().Select(x => x.Value ?? "").ToList())).ToList(),
    // R59 revised (plant rules, 7 Dec): one wheel per punch and the MR/CRAM cavity follow the plant workflow unless set here
    builder.Configuration.GetValue<bool?>("Register:OneWheelPerPunch"), builder.Configuration.GetValue<bool?>("Register:CavityRequired"),
    builder.Configuration.GetValue("Register:UnreadableCavityAllowed", false),
    builder.Configuration.GetValue<bool?>("Register:LeakNoRetest"),   // R59 revised: a leak-test reject is never retested (plant workflow)
    // R59 revised: the month-end lock point (plant decision 7; off when not set) and the dated GDC <-> Machine Shop verifier cover
    builder.Configuration.GetValue<int?>("Register:MonthEndLockDays"),
    builder.Configuration.GetSection("Register:ReciprocalCover").GetChildren().Select(c => new Quality.Core.Register.ReciprocalCover(c["ShopA"] ?? "", c["ShopB"] ?? "",
        DateOnly.Parse(c["From"] ?? throw new InvalidOperationException("Register:ReciprocalCover needs From (yyyy-MM-dd)."), System.Globalization.CultureInfo.InvariantCulture),
        string.IsNullOrWhiteSpace(c["To"]) ? null : DateOnly.Parse(c["To"]!, System.Globalization.CultureInfo.InvariantCulture))).ToList(),
    // R59 revised: the report mapping of old A/B/C shifts to S1/S2 (plant decision 1; unmapped shifts are reported as Unresolved)
    new Quality.Core.Register.ShiftMapOptions(
        string.IsNullOrWhiteSpace(builder.Configuration["Register:ShiftCutover"]) ? null : DateOnly.Parse(builder.Configuration["Register:ShiftCutover"]!, System.Globalization.CultureInfo.InvariantCulture),
        // R60 (Astra L1): every child is kept, so a blank value or an unsupported key (ShiftMap:AA) stops start-up instead of vanishing
        builder.Configuration.GetSection("Register:ShiftMap").GetChildren().ToDictionary(c => c.Key, c => c.Value?.Trim() ?? "", StringComparer.Ordinal)),
    // R74 (plant rule): one welding operation per booking; the matrix operation codes that are welding (WELD when not set)
    builder.Configuration.GetValue<bool?>("Register:OneWeldPerBooking"),
    builder.Configuration.GetSection("Register:WeldingOperations").GetChildren().Select(c => c.Value?.Trim() ?? "").Where(c => c.Length > 0).ToList(),
    // R75 (Astra R74 H2): the selected-review rows: SQL page, bookings shown per row and page, most bookings one screen counts
    new Quality.Core.Register.ReviewPaging(builder.Configuration.GetValue<int?>("Register:ReviewRows:ReadPage") ?? 2000,
        builder.Configuration.GetValue<int?>("Register:ReviewRows:RowPage") ?? 100, builder.Configuration.GetValue<int?>("Register:ReviewRows:Max") ?? 20000),
    // R83 (plant, 14 Dec): no machine list at Start for Quality makers, the casting date on Machine Shop MR/CRAM (both follow the plant
    // workflow unless set here) and the last day the HOD corrects a closed month (2 = until the 2nd; no end when not set)
    MachinesAtStartSetting: builder.Configuration.GetValue<bool?>("Register:MachinesAtStart"),
    CastingDateAtMachiningSetting: builder.Configuration.GetValue<bool?>("Register:CastingDateAtMachining"),
    MonthEndHodDays: builder.Configuration.GetValue<int?>("Register:MonthEndHodDays"),
    // R83 follow-up (Fable L10): the oldest casting date accepted, in days before the reject was found (366 with the plant workflow)
    CastingDateMaxAgeSetting: builder.Configuration.GetValue<int?>("Register:CastingDateMaxAgeDays"),
    // R84 (Astra R83 follow-up M3): the casting shifts of a casting date before Register:ShiftCutover (comma-separated; the historical
    // schedule, Register:HistoricalShifts, when not set). The plant states its old stock was cast on S1/S2: confirm before installation.
    ConfirmedRules: builder.Configuration.GetValue<bool>("Register:ConfirmedRules"),
    SupervisedTrial: builder.Configuration.GetValue<bool>("Register:SupervisedTrial"),
    TrialCustomer: id => builder.Configuration[$"Register:ModelCustomers:{id}"],
    RequireDailyAssignments: builder.Configuration.GetValue<bool>("Register:RequireDailyAssignments"),
    ApprovedMaker: Quality.Core.Register.MakerFlow.LoadReference(builder.Configuration["Register:ApprovedMakerFlowPath"]),
    Maker: Quality.Core.Register.MakerFlow.Load(builder.Configuration["Register:MakerFlowPath"]),
    CastingCells: builder.Configuration["Register:CastingCells"]?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
    HistoricalFixture: builder.Configuration.GetValue<bool>("Register:HistoricalFixture"),
    HoldBookingDays: builder.Configuration.GetValue<int?>("Register:HoldBookingDays"),
    // R112 (plant reply A3): plant time (HH:mm) by which the Section Incharge has published the day's allocation (10:00 when not set)
    EnableAllocationPublishing: cfg.GetValue<bool>("Register:EnableAllocationPublishing"),
    AllocationShopId: cfg.GetValue<int?>("Register:AllocationShopId"),
    ShopReportManagers: PublisherIds(cfg["Register:ShopReportManagers"], "ShopReportManagers"),
    AllocationPublishers: PublisherIds(cfg["Register:AllocationPublishers"]),
    CarryMissingCells: cfg.GetValue<bool>("Register:CarryMissingCells"),
    AllocationHolidays: (cfg["Register:AllocationHolidays"] ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(x=>DateOnly.ParseExact(x,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)).ToArray(),
    AllowPreviousAllocation: builder.Configuration.GetValue<bool>("Register:AllowPreviousAllocation"),
    DailyAssignmentBy: TimeOnly.TryParseExact(builder.Configuration["Register:DailyAssignmentBy"], "HH:mm", System.Globalization.CultureInfo.InvariantCulture,
        System.Globalization.DateTimeStyles.None, out var dailyBy) ? dailyBy
        : string.IsNullOrWhiteSpace(builder.Configuration["Register:DailyAssignmentBy"]) ? null
        : throw new InvalidOperationException("Register:DailyAssignmentBy must be a plant time as HH:mm."),
    StageTraceabilitySetting: builder.Configuration.GetValue<bool?>("Register:StageTraceability"),
    CastingShiftsBeforeCutover: builder.Configuration["Register:CastingShiftsBeforeCutover"] is { Length: > 0 } csb
        ? csb.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : null);
// R83 follow-up (Astra R83 M4, Fable L6): one rule for both month-end settings (lock days 0 or more; HOD days need lock days and
// are at least as many), so a negative lock (which turned the lock off) cannot pass beside an HOD limit
if (registerOptions.MonthEndProblem() is { } monthEnd) throw new InvalidOperationException(monthEnd);
if (registerOptions.Paging is { ReadPage: < 1 } or { RowPage: < 1 } or { Max: < 1 })
    throw new InvalidOperationException("Register:ReviewRows: ReadPage, RowPage and Max must be at least 1.");
if (registerOptions.ShiftMap.Problems() is { Count: > 0 } mapProblems)
    throw new InvalidOperationException(string.Join(" ", mapProblems));
// R59: a wrong booking-point table stops the API at start-up (a register that books to the wrong point is worse than none)
if (Quality.Core.Register.BookingPointRules.Problems(registerOptions.Points, registerOptions.ReviewTeams) is { Count: > 0 } bpProblems)
    throw new InvalidOperationException("Register:BookingPoints / Register:ReviewGroups: " + string.Join(" ", bpProblems));
if (registerOptions.EnableAllocationPublishing && string.IsNullOrWhiteSpace(cfg["Register:AllocationJournal"]))
    throw new InvalidOperationException("Allocation publishing needs a journal.");
if (cfg["Register:AllocationJournal"] is { Length: > 0 } journalPath)
{
    void RequireAllocation(bool valid,string setting)
    {
        if (!valid) throw new InvalidOperationException($"Allocation journal requires Register:{setting}.");
    }
    if (!registerOptions.Synthetic)
    {
        RequireAllocation(registerOptions.EnableAllocationPublishing,"EnableAllocationPublishing=true");
        RequireAllocation(registerOptions.AllocationShopId is >0,"AllocationShopId (positive)");
        RequireAllocation(registerOptions.AllocationPublishers is {Length:>0},"AllocationPublishers (authorised IDs)");
    }
    RequireAllocation(registerOptions.AllocationPublishers?.Any(id=>id<=0)!=true,"AllocationPublishers (positive IDs)");
    RequireAllocation(registerOptions.ConfirmedRules,"ConfirmedRules=true");
    RequireAllocation(registerOptions.RequireDailyAssignments,"RequireDailyAssignments=true");
    if (registerOptions.Maker==null) throw new InvalidOperationException("Allocation journal requires Register:MakerFlowPath.");
    RequireAllocation(Path.IsPathFullyQualified(journalPath) &&
        !Path.GetFullPath(journalPath).StartsWith(Path.GetFullPath(builder.Environment.ContentRootPath)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),
        "AllocationJournal (absolute private path outside the application)");
    var journal = new Quality.Core.Register.AllocationJournal(journalPath,registerOptions.Maker.Assignments,DateTime.UtcNow);
    foreach (var revision in journal.History)
    {
        // Retired cell names remain audit evidence. No extension to the active catalogue.
        var rows=revision.Rows;
        var cells=rows.Where(x=>x!=null && !string.IsNullOrWhiteSpace(x.Cell) && x.Cell.Length<=40 && !x.Cell.Any(char.IsControl))
            .Select(x=>x.Cell).Distinct().ToArray();
        if (!(registerOptions.Maker with {Assignments=rows}).Valid(registerOptions with {CastingCells=cells}))
        {
            journal.Dispose();
            throw new InvalidDataException($"Invalid allocation rows in revision {revision.Version} on {revision.Day:yyyy-MM-dd}.");
        }

    }
    registerOptions=registerOptions with { Allocations=journal };
}
builder.Services.AddSingleton(sp => registerOptions with {
    CheckSignal=(owner, request, at) => {
        if (!registerOptions.Synthetic || !cfg.GetValue<bool>("Register:EnableMachineAssist") ||
            request.Payload.SelectionTrace?.Proof is not {Length:>0 and <=4096} proof) return false;
        try
        {
            var protector=sp.GetRequiredService<IDataProtectionProvider>().CreateProtector("Register.ProductionObservation.v1");
            var evidence=System.Text.Json.JsonSerializer.Deserialize<Quality.Core.Register.SignalEvidence>(protector.Unprotect(proof));
            return evidence?.Matches(owner,request,at,cfg["Register:AndonSnapshot"])==true;
        }
        catch(Exception ex) when(ex is System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException or FormatException){return false;}
    }
});
builder.Services.AddScoped<Quality.Core.Register.RegisterService>();
builder.Services.AddScoped<Quality.Api.Infrastructure.HoldClosure>();   // R112: close a HOLD on approval
builder.Services.AddScoped<Quality.Core.Register.RegisterSheetsService>();
builder.Services.AddSingleton<Quality.Core.Register.RegisterReadHook>();   // B4 test seam: empty in production
builder.Services.AddSingleton(new CorrectionOptions(cfg.GetValue("Corrections:MaxAgeDays", 30)));
builder.Services.AddSingleton<IShiftCalendarProvider, ShiftCalendarProvider>();
builder.Services.AddSingleton<IdentityPasswordVerifier>();
builder.Services.AddSingleton<IPasswordVerifier>(sp => sp.GetRequiredService<IdentityPasswordVerifier>());
builder.Services.AddSingleton<IPasswordHashService>(sp => sp.GetRequiredService<IdentityPasswordVerifier>());
builder.Services.AddSingleton<ITokenIssuer, JwtTokenIssuer>();
builder.Services.AddSingleton<IKnownLoginStore, EfKnownLoginStore>();
builder.Services.AddSingleton<LoginThrottle>();
builder.Services.AddHostedService<BootstrapAdmin>();   // retries in the background; the API starts even if SQL Server is down

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = jwt.Issuer, ValidateAudience = true, ValidAudience = jwt.Audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30), NameClaimType = "sub", RoleClaimType = "role",
    };
    o.Events = new JwtBearerEvents
    {
        // Deactivation, role change and password reset take effect immediately, not at token expiry (review Q2).
        OnTokenValidated = TokenRevocation.ValidateAsync,
        // Lets the app tell "session expired" from "not allowed".
        OnChallenge = async ctx =>
        {
            ctx.HandleResponse();
            var expired = ctx.AuthenticateFailure is SecurityTokenExpiredException;
            ctx.Response.StatusCode = 401; ctx.Response.ContentType = "application/problem+json";
            await ctx.Response.WriteAsJsonAsync(new ProblemDetails { Status = 401, Title = expired ? "Your session has expired. Please sign in again." : "Authentication required.", Extensions = { ["code"] = expired ? "token_expired" : "unauthenticated" } });
        },
        // Role checks ([Authorize(Roles=...)]) answer with the same problem shape and a stable code (Fable review).
        OnForbidden = async ctx =>
        {
            ctx.Response.StatusCode = 403; ctx.Response.ContentType = "application/problem+json";
            await ctx.Response.WriteAsJsonAsync(new ProblemDetails { Status = 403, Title = "You do not have access to this function.", Extensions = { ["code"] = "forbidden" } });
        },
    };
});
builder.Services.AddAuthorization();
// Review Q4: the old single server-wide "login" window (10/minute for everybody) is gone. Failed attempts are counted per
// client + login, per login and per client by LoginThrottle; this limiter only caps raw request volume PER CLIENT ADDRESS.
// Generous by default: many tablets may sign in through one plant address at shift change.
var loginRequestsPerMinute = cfg.GetValue("LoginThrottle:RequestsPerMinutePerClient", 300);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    // Same problem shape as the throttle's own 429, with Retry-After (Fable review).
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.Response.Headers.RetryAfter = "60";
        ctx.HttpContext.Response.ContentType = "application/problem+json";
        await ctx.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails { Status = 429, Title = "Too many requests. Wait a minute and try again.", Extensions = { ["code"] = "too_many_attempts" } }, ct);
    };
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        LoginThrottle.ClientKey(ctx.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = loginRequestsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    // Anonymous readiness probe: monitoring needs a few calls a minute, not thousands.
    o.AddPolicy("health", ctx => RateLimitPartition.GetFixedWindowLimiter(
        LoginThrottle.ClientKey(ctx.Connection.RemoteIpAddress),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = cfg.GetValue("Health:RequestsPerMinutePerClient", 60), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddSingleton<Quality.Api.Controllers.ReadinessCache>();
// Behind a reverse proxy the client address must come from X-Forwarded-For, or every device would share one throttle bucket.
var knownProxies = cfg.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? Array.Empty<string>();
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var ip in knownProxies) o.KnownProxies.Add(IPAddress.Parse(ip));
});
builder.Services.AddControllers(o => o.Filters.Add<RequestBounds>()).AddJsonOptions(o =>
{
    // Historical versions can still contain a proof. Accept it on input only.
    var resolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver();
    resolver.Modifiers.Add(info =>
    {
        if (info.Type == typeof(Quality.Core.Register.SelectionTrace))
            info.Properties.Single(p => p.Name.Equals("proof", StringComparison.OrdinalIgnoreCase)).ShouldSerialize = (_, _) => false;
    });
    o.JsonSerializerOptions.TypeInfoResolver = resolver;
}).ConfigureApiBehaviorOptions(o =>
    // Model-binding errors (missing body, wrong type) get the same problem shape with a stable "code" as every other error.
    o.InvalidModelStateResponseFactory = ctx =>
    {
        // R128: which field was wrong is said; the reader's own text ("could not be converted to Quality.Core…") is not
        static string Said(Microsoft.AspNetCore.Mvc.ModelBinding.ModelError x, bool body) =>
            System.Text.RegularExpressions.Regex.Match(x.ErrorMessage, "missing required propert[^:]*: (['\\w, ]+)") is { Success: true } m ? $"Missing: {m.Groups[1].Value.Replace("'", "")}."
            : x.Exception is null && !body && x.ErrorMessage.Length > 0 && !x.ErrorMessage.Contains("could not be converted", StringComparison.Ordinal) ? x.ErrorMessage : "This value is not valid.";
        var errors = ctx.ModelState.Where(e => e.Value is { Errors.Count: > 0 }).ToDictionary(e => e.Key, e => e.Value!.Errors.Select(x => Said(x, e.Key.StartsWith('$'))).Distinct().ToArray());
        var problem = new Microsoft.AspNetCore.Mvc.ValidationProblemDetails(errors)
        { Status = 400, Title = "The request was not valid.", Detail = "Check the fields and try again." };
        problem.Extensions["code"] = "validation";
        return new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    });
// Request bodies: 64 KB by default (entries, corrections, admin edits are small); the production-count upload raises its
// own limit with [RequestSizeLimit]. Applies to Kestrel and to IIS in-process hosting (third full review).
const long DefaultMaxBody = 64 * 1024;
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = DefaultMaxBody);
builder.Services.Configure<Microsoft.AspNetCore.Builder.IISServerOptions>(o => o.MaxRequestBodySize = DefaultMaxBody);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Quality Rejection API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT", In = ParameterLocation.Header, Description = "Paste the token from POST /api/auth/login" });
    // Swashbuckle 10 / Microsoft.OpenApi 2: schemes are referenced with OpenApiSecuritySchemeReference.
    c.AddSecurityRequirement(doc => new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", doc)] = new List<string>() });
});

var app = builder.Build();
if (registerOptions.Allocations?.RetiredCellWarning(registerOptions.CastingCells ?? []) is string warning)
    app.Logger.LogWarning("{AllocationWarning}", warning);
if (registerOptions.Allocations is { } journalStore) app.Lifetime.ApplicationStopped.Register(journalStore.Dispose);
if (knownProxies.Length > 0) app.UseForwardedHeaders();
else
{
    // Full review #3: behind a proxy without ReverseProxy:KnownProxies every device shares the proxy's address, and one
    // throttle bucket. Warn (once) when requests carry X-Forwarded-For from a non-loopback peer.
    var warned = 0;
    app.Use(async (ctx, next) =>
    {
        // Also for a loopback peer (a proxy on the same server, e.g. IIS ARR or nginx), except in Development (Fable review).
        if (warned == 0 && ctx.Request.Headers.ContainsKey("X-Forwarded-For") && ctx.Connection.RemoteIpAddress is { } ip
            && (!IPAddress.IsLoopback(ip) || !app.Environment.IsDevelopment())
            && Interlocked.Exchange(ref warned, 1) == 0)
            app.Logger.LogWarning("Requests arrive through a proxy ({Proxy}) but ReverseProxy:KnownProxies is not set: all clients share one address for login throttling. See docs/BUILD_AND_DEPLOY.md.", ip);
        await next();
    });
}
app.UseExceptionHandler(ErrorHandling.Configure);
app.UseHttpsRedirection();
// Feature #6: web dashboard (read-only, plus the administrators' production-count upload from round 3) (static files under wwwroot/dashboard) with a strict content-security policy:
// only this site's own scripts/styles, no inline script, no framing. The pages call the same API with the same roles.
app.Use(async (ctx, next) =>
{
    // Stage B2: the shop-floor register screens (wwwroot/register) get the same strict policy.
    if (ctx.Request.Path.StartsWithSegments("/dashboard") || ctx.Request.Path.StartsWithSegments("/register"))
    {
        var h = ctx.Response.Headers;
        h.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: blob:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
        h.XContentTypeOptions = "nosniff";
        h["Referrer-Policy"] = "no-referrer";
        h.CacheControl = "no-cache";
        // B13 (Astra H2): the register's scripts moved to a folder named after their build (register/b13/…). The old names are asked
        // for only by a page of an older build; every one of them is answered with the same guard (register/stale.js), which stops
        // that page before its scripts can open the tablet's queue or send anything, and says the update did not finish.
        // B14: the scripts of B13 (register/b13/…) are older names too; only the current build's folder is served.
        if (ctx.Request.Path.Value is "/register/i18n.js" or "/register/outbox.js" or "/register/register.js"
            or "/register/b13/i18n.js" or "/register/b13/outbox.js" or "/register/b13/register.js")
            ctx.Request.Path = "/register/stale.js";
    }
    await next();
});
// R128: an answer of the API is one person's own: it is never kept by a browser or a proxy, and is read as the type it says it is.
// (The tablet keeps what it needs offline in its own storage, not in the browser's cache.)
app.Use((ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api"))
        ctx.Response.OnStarting(() =>
        {
            var h = ctx.Response.Headers;
            if (string.IsNullOrEmpty(h.CacheControl)) h.CacheControl = "no-store";
            h.XContentTypeOptions = "nosniff";
            return Task.CompletedTask;
        });
    return next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
if (app.Environment.IsDevelopment() || cfg.GetValue<bool>("Swagger:Enabled")) { app.UseSwagger(); app.UseSwaggerUI(); }
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
// A read can be chosen as a deadlock victim when the database runs without READ_COMMITTED_SNAPSHOT (reader/writer
// deadlock with, e.g., a machine delete). Reads change nothing, so GET requests are retried before the caller sees an error
// (Fable review verification run). Round r3: two retries were not enough under parallel writers (a report read lost three times
// in two clean-clone runs with RCSI off), so a read now gets up to six attempts with an exponential, jittered back-off.
app.Use(async (ctx, next) =>
{
    if (!HttpMethods.IsGet(ctx.Request.Method)) { await next(); return; }
    for (var attempt = 1; ; attempt++)
    {
        try { await next(); return; }
        catch (Exception ex) when (attempt < 6 && !ctx.Response.HasStarted && ErrorHandling.IsDeadlock(ex))
        {
            ctx.RequestServices.GetRequiredService<ILogger<Program>>().LogInformation("Read chosen as deadlock victim; retrying ({Attempt}).", attempt);
            ctx.RequestServices.GetService<MasterDbContext>()?.ChangeTracker.Clear();
            await Task.Delay(Random.Shared.Next(20, 120) * (1 << (attempt - 1)), ctx.RequestAborted);   // 20–120, 40–240, … up to 320–1,920 ms
        }
    }
});
app.MapControllers();

app.Run();

public partial class Program { }   // for WebApplicationFactory-based integration tests
